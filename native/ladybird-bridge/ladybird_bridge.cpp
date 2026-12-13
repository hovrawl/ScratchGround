#include "ladybird_bridge.h"

#include <AK/ByteString.h>
#include <AK/LexicalPath.h>
#include <AK/Optional.h>
#include <AK/OwnPtr.h>
#include <AK/ScopeGuard.h>
#include <AK/String.h>
#include <AK/StringView.h>
#include <AK/Utf16String.h>
#include <AK/Vector.h>
#include <LibCore/EventLoop.h>
#include <LibGfx/Bitmap.h>
#include <LibGfx/Cursor.h>
#include <LibGfx/SharedImageBuffer.h>
#include <LibGfx/SystemTheme.h>
#include <LibMain/Main.h>
#include <LibURL/Parser.h>
#include <LibURL/URL.h>
#include <LibWebCommon/Clipboard/SystemClipboard.h>
#include <LibWebCommon/Page/InputEvent.h>
#include <LibWebCommon/UIEvents/KeyCode.h>
#include <LibWebCommon/UIEvents/MouseButton.h>
#include <LibWebCommon/WebView/Utilities.h>
#include <LibWebView/Application.h>
#include <LibWebView/HeadlessWebView.h>
#include <LibWebView/PageBackingStores.h>
#include <LibWebView/URL.h>

#include <algorithm>
#include <atomic>
#include <condition_variable>
#include <cstring>
#include <mutex>
#include <string>
#include <thread>
#include <time.h>
#include <vector>

// AK/Windows.h must be included after all other headers.
#include <AK/Windows.h>

namespace {

thread_local std::string g_last_error;

void set_last_error(std::string message)
{
    g_last_error = std::move(message);
}

void clear_last_error()
{
    g_last_error.clear();
}

class BridgeApplication final : public WebView::Application {
    WEB_VIEW_APPLICATION(BridgeApplication)

private:
    explicit BridgeApplication(Optional<ByteString> ladybird_bin_dir)
        : WebView::Application(move(ladybird_bin_dir))
    {
    }

    virtual bool should_coordinate_browser_process() const override { return false; }
    virtual bool captures_browser_crashes() const override { return false; }

    virtual void open_navigation_in_new_tab(
        Web::HTML::PreparedNavigationDescriptor navigation,
        Web::HTML::ActivateTab activate_tab,
        WebView::ViewImplementation const* source_view) const override;

    virtual Web::Clipboard::SystemClipboardItem clipboard_item() const override;
    virtual void insert_clipboard_item(Web::Clipboard::SystemClipboardItem item) override;
};

class BridgeWebView final : public WebView::HeadlessWebView {
public:
    AK_ALLOC_WITH_KMALLOC;

    static ErrorOr<NonnullOwnPtr<BridgeWebView>> try_create(
        Core::AnonymousBuffer theme,
        Web::DevicePixelSize viewport_size,
        double device_pixel_ratio,
        lb_view_t* owner)
    {
        auto view = adopt_own(*new BridgeWebView(move(theme), viewport_size, device_pixel_ratio, owner));
        TRY(view->initialize_tab(Web::HTML::VisibilityState::Visible));
        view->set_presents_from_cpu_memory(true);
        return view;
    }

    void resize_viewport(Web::DevicePixelSize size, double device_pixel_ratio)
    {
        if (device_pixel_ratio > 0.0)
            m_device_pixel_ratio = device_pixel_ratio;
        reset_viewport_size(size);
    }

    void detach_owner()
    {
        m_owner = nullptr;
    }

    lb_view_t* owner() const
    {
        return m_owner;
    }

private:
    BridgeWebView(
        Core::AnonymousBuffer theme,
        Web::DevicePixelSize viewport_size,
        double device_pixel_ratio,
        lb_view_t* owner);

    virtual void did_accept_presented_backing_store(i32 bitmap_id, Gfx::IntRect damage_rect) override;

    void copy_current_frame();

    lb_view_t* m_owner { nullptr };
};

} // namespace

struct lb_engine {
    std::thread thread;
    std::mutex state_mutex;
    std::condition_variable ready_cv;
    bool ready { false };
    bool init_ok { false };
    std::string init_error;

    RefPtr<Core::WeakEventLoopReference> event_loop;
    Core::AnonymousBuffer theme;
    std::atomic<bool> shutting_down { false };
};

struct lb_view {
    lb_engine_t* engine { nullptr };
    OwnPtr<BridgeWebView> web_view;

    std::mutex callback_mutex;
    lb_view_callbacks_t callbacks {};
    bool callbacks_enabled { true };

    struct GpuTextureEntry {
        void const* buffer_ptr { nullptr };
        HANDLE raw_handle { nullptr };
        int32_t width { 0 };
        int32_t height { 0 };
        uint64_t texture_id { 0 };
    };

    std::mutex frame_mutex;
    std::vector<uint8_t> frame_bgra;
    std::vector<uint8_t> staging_bgra;
    HANDLE gpu_shared_handle { nullptr };
    uint64_t gpu_texture_id { 0 };
    bool frame_is_gpu { false };
    int32_t frame_width { 0 };
    int32_t frame_height { 0 };
    uint64_t frame_generation { 0 };

    // Accessed only on the engine thread.
    std::vector<GpuTextureEntry> gpu_texture_entries;
    uint64_t next_gpu_texture_id { 1 };

    std::mutex resize_mutex;
    int32_t pending_resize_width { 0 };
    int32_t pending_resize_height { 0 };
    double pending_resize_dpr { 1.0 };
    bool resize_scheduled { false };

    std::atomic<double> zoom_level { 1.0 };
};

namespace {

void convert_bitmap_to_premultiplied_bgra(Gfx::Bitmap const& bitmap, std::vector<uint8_t>& out_bgra)
{
    int const width = bitmap.width();
    int const height = bitmap.height();
    size_t const row_bytes = static_cast<size_t>(width) * 4u;
    size_t const required_bytes = row_bytes * static_cast<size_t>(height);
    out_bgra.resize(required_bytes);

    auto const format = bitmap.format();
    auto const alpha_type = bitmap.alpha_type();
    uint8_t* dst = out_bgra.data();

    // Fast path 1: already premultiplied BGRA8888.
    if (format == Gfx::BitmapFormat::BGRA8888 && alpha_type == Gfx::AlphaType::Premultiplied) {
        if (bitmap.pitch() == row_bytes) {
            std::memcpy(dst, bitmap.scanline_u8(0), required_bytes);
        } else {
            for (int y = 0; y < height; ++y)
                std::memcpy(dst + static_cast<size_t>(y) * row_bytes, bitmap.scanline_u8(y), row_bytes);
        }
        return;
    }

    // Fast path 2: opaque BGRx8888 — preserve BGR and force alpha to 0xFF.
    if (format == Gfx::BitmapFormat::BGRx8888) {
        for (int y = 0; y < height; ++y) {
            auto const* src = bitmap.scanline(y);
            auto* dst_row = reinterpret_cast<u32*>(dst + static_cast<size_t>(y) * row_bytes);
            for (int x = 0; x < width; ++x)
                dst_row[x] = src[x] | 0xff000000u;
        }
        return;
    }

    // General path: RGBA8888, RGBx8888, or unpremultiplied BGRA8888.
    bool const red_is_low_byte = format == Gfx::BitmapFormat::RGBA8888 || format == Gfx::BitmapFormat::RGBx8888;
    bool const opaque = format == Gfx::BitmapFormat::RGBx8888;
    bool const needs_premultiply = !opaque && alpha_type == Gfx::AlphaType::Unpremultiplied;

    for (int y = 0; y < height; ++y) {
        auto const* src = bitmap.scanline(y);
        uint8_t* dst_row = dst + static_cast<size_t>(y) * row_bytes;
        for (int x = 0; x < width; ++x) {
            u32 const pixel = src[x];
            uint8_t const b0 = static_cast<uint8_t>(pixel & 0xffu);
            uint8_t const b1 = static_cast<uint8_t>((pixel >> 8) & 0xffu);
            uint8_t const b2 = static_cast<uint8_t>((pixel >> 16) & 0xffu);
            uint8_t const a = opaque ? 255u : static_cast<uint8_t>((pixel >> 24) & 0xffu);

            uint8_t b = red_is_low_byte ? b2 : b0;
            uint8_t g = b1;
            uint8_t r = red_is_low_byte ? b0 : b2;

            if (needs_premultiply && a != 255u) {
                if (a == 0u) {
                    b = 0u;
                    g = 0u;
                    r = 0u;
                } else {
                    b = static_cast<uint8_t>((static_cast<uint32_t>(b) * a + 127u) / 255u);
                    g = static_cast<uint8_t>((static_cast<uint32_t>(g) * a + 127u) / 255u);
                    r = static_cast<uint8_t>((static_cast<uint32_t>(r) * a + 127u) / 255u);
                }
            }

            dst_row[x * 4 + 0] = b;
            dst_row[x * 4 + 1] = g;
            dst_row[x * 4 + 2] = r;
            dst_row[x * 4 + 3] = a;
        }
    }
}

BridgeWebView::BridgeWebView(
    Core::AnonymousBuffer theme,
    Web::DevicePixelSize viewport_size,
    double device_pixel_ratio,
    lb_view_t* owner)
    : HeadlessWebView(move(theme), viewport_size)
    , m_owner(owner)
{
    if (device_pixel_ratio > 0.0)
        m_device_pixel_ratio = device_pixel_ratio;

    on_url_change = [this](URL::URL const& url) {
        if (!m_owner)
            return;
        lb_view_callbacks_t cb {};
        {
            std::lock_guard lock(m_owner->callback_mutex);
            if (!m_owner->callbacks_enabled || !m_owner->callbacks.on_url_changed)
                return;
            cb = m_owner->callbacks;
        }
        auto url_bs = url.serialize().to_byte_string();
        cb.on_url_changed(cb.user_data, url_bs.characters());
    };

    on_title_change = [this](Utf16String const& title) {
        if (!m_owner)
            return;
        lb_view_callbacks_t cb {};
        {
            std::lock_guard lock(m_owner->callback_mutex);
            if (!m_owner->callbacks_enabled || !m_owner->callbacks.on_title_changed)
                return;
            cb = m_owner->callbacks;
        }
        auto utf8_bs = title.to_utf8().to_byte_string();
        cb.on_title_changed(cb.user_data, utf8_bs.characters());
    };

    on_loading_state_change = [this](bool is_loading) {
        if (!m_owner)
            return;
        lb_view_callbacks_t cb {};
        {
            std::lock_guard lock(m_owner->callback_mutex);
            if (!m_owner->callbacks_enabled || !m_owner->callbacks.on_loading_changed)
                return;
            cb = m_owner->callbacks;
        }
        cb.on_loading_changed(cb.user_data, is_loading ? 1 : 0);
    };

    on_cursor_change = [this](Gfx::Cursor const& cursor) {
        if (!m_owner)
            return;
        lb_view_callbacks_t cb {};
        {
            std::lock_guard lock(m_owner->callback_mutex);
            if (!m_owner->callbacks_enabled || !m_owner->callbacks.on_cursor_changed)
                return;
            cb = m_owner->callbacks;
        }
        int32_t standard_cursor = static_cast<int32_t>(Gfx::StandardCursor::Arrow);
        if (auto const* std_cursor = cursor.get_pointer<Gfx::StandardCursor>())
            standard_cursor = static_cast<int32_t>(*std_cursor);
        cb.on_cursor_changed(cb.user_data, standard_cursor);
    };

    on_link_hover = [this](URL::URL const& url) {
        if (!m_owner)
            return;
        lb_view_callbacks_t cb {};
        {
            std::lock_guard lock(m_owner->callback_mutex);
            if (!m_owner->callbacks_enabled || !m_owner->callbacks.on_hovered_url_changed)
                return;
            cb = m_owner->callbacks;
        }
        auto url_bs = url.serialize().to_byte_string();
        cb.on_hovered_url_changed(cb.user_data, url_bs.characters());
    };

    on_link_unhover = [this]() {
        if (!m_owner)
            return;
        lb_view_callbacks_t cb {};
        {
            std::lock_guard lock(m_owner->callback_mutex);
            if (!m_owner->callbacks_enabled || !m_owner->callbacks.on_hovered_url_changed)
                return;
            cb = m_owner->callbacks;
        }
        cb.on_hovered_url_changed(cb.user_data, "");
    };
}

void BridgeApplication::open_navigation_in_new_tab(
    Web::HTML::PreparedNavigationDescriptor navigation,
    Web::HTML::ActivateTab activate_tab,
    WebView::ViewImplementation const* source_view) const
{
    auto const* bridge_view = dynamic_cast<BridgeWebView const*>(source_view);
    lb_view_t* owner = bridge_view ? bridge_view->owner() : nullptr;
    if (!owner)
        return;

    lb_view_callbacks_t cb {};
    {
        std::lock_guard lock(owner->callback_mutex);
        if (!owner->callbacks_enabled || !owner->callbacks.on_new_tab_requested)
            return;
        cb = owner->callbacks;
    }

    auto url_bs = navigation.url.serialize().to_byte_string();
    cb.on_new_tab_requested(cb.user_data, url_bs.characters(), activate_tab == Web::HTML::ActivateTab::Yes ? 1 : 0);
}

Web::Clipboard::SystemClipboardItem BridgeApplication::clipboard_item() const
{
    Web::Clipboard::SystemClipboardItem result;
    if (!OpenClipboard(nullptr))
        return WebView::Application::clipboard_item();

    ScopeGuard close_guard([] { CloseClipboard(); });
    HANDLE data = GetClipboardData(CF_UNICODETEXT);
    if (!data)
        return result;

    auto const* wide = static_cast<wchar_t const*>(GlobalLock(data));
    if (!wide)
        return result;

    ScopeGuard unlock_guard([data] { GlobalUnlock(data); });
    int const wide_len = static_cast<int>(wcsnlen(wide, 4u * 1024u * 1024u));
    if (wide_len <= 0)
        return result;

    int const utf8_len = WideCharToMultiByte(CP_UTF8, 0, wide, wide_len, nullptr, 0, nullptr, nullptr);
    if (utf8_len <= 0)
        return result;

    std::string utf8(static_cast<size_t>(utf8_len), '\0');
    WideCharToMultiByte(CP_UTF8, 0, wide, wide_len, utf8.data(), utf8_len, nullptr, nullptr);

    result.system_clipboard_representations.append(Web::Clipboard::SystemClipboardRepresentation {
        .name = "text/plain"_string,
        .data = ByteString { utf8.data(), utf8.size() },
    });
    return result;
}

void BridgeApplication::insert_clipboard_item(Web::Clipboard::SystemClipboardItem item)
{
    ByteString const* plain_text = nullptr;
    for (auto const& rep : item.system_clipboard_representations) {
        if (auto const* text = rep.data.get_pointer<ByteString>()) {
            if (rep.name == "text/plain"sv) {
                plain_text = text;
                break;
            }
            if (!plain_text)
                plain_text = text;
        }
    }

    if (plain_text && OpenClipboard(nullptr)) {
        ScopeGuard close_guard([] { CloseClipboard(); });
        EmptyClipboard();
        int const wide_len = plain_text->is_empty()
            ? 0
            : MultiByteToWideChar(CP_UTF8, 0, plain_text->characters(), static_cast<int>(plain_text->length()), nullptr, 0);
        if (wide_len >= 0) {
            HGLOBAL hmem = GlobalAlloc(GMEM_MOVEABLE, static_cast<size_t>(wide_len + 1) * sizeof(wchar_t));
            if (hmem) {
                if (auto* dst = static_cast<wchar_t*>(GlobalLock(hmem))) {
                    if (wide_len > 0)
                        MultiByteToWideChar(CP_UTF8, 0, plain_text->characters(), static_cast<int>(plain_text->length()), dst, wide_len);
                    dst[wide_len] = L'\0';
                    GlobalUnlock(hmem);
                    if (!SetClipboardData(CF_UNICODETEXT, hmem))
                        GlobalFree(hmem);
                } else {
                    GlobalFree(hmem);
                }
            }
        }
    }

    WebView::Application::insert_clipboard_item(move(item));
}

void BridgeWebView::did_accept_presented_backing_store(i32, Gfx::IntRect)
{
    copy_current_frame();
}

void notify_frame(lb_view_t* owner, int32_t width, int32_t height, uint64_t generation)
{
    lb_view_callbacks_t cb {};
    {
        std::lock_guard lock(owner->callback_mutex);
        if (!owner->callbacks_enabled || !owner->callbacks.on_frame)
            return;
        cb = owner->callbacks;
    }
    cb.on_frame(cb.user_data, width, height, generation);
}

uint64_t resolve_gpu_texture_id(
    lb_view_t* owner,
    void const* buffer_ptr,
    HANDLE raw_handle,
    int32_t width,
    int32_t height)
{
    for (auto const& entry : owner->gpu_texture_entries) {
        if (entry.buffer_ptr == buffer_ptr && entry.raw_handle == raw_handle && entry.width == width && entry.height == height)
            return entry.texture_id;
    }

    // Evict stale entries from previous viewport dimensions to keep the map tiny.
    owner->gpu_texture_entries.erase(
        std::remove_if(owner->gpu_texture_entries.begin(), owner->gpu_texture_entries.end(),
            [width, height](auto const& entry) { return entry.width != width || entry.height != height; }),
        owner->gpu_texture_entries.end());
    if (owner->gpu_texture_entries.size() >= 8)
        owner->gpu_texture_entries.erase(owner->gpu_texture_entries.begin());

    uint64_t const id = owner->next_gpu_texture_id++;
    owner->gpu_texture_entries.push_back({ buffer_ptr, raw_handle, width, height, id });
    return id;
}

void BridgeWebView::copy_current_frame()
{
    if (!m_owner)
        return;

    auto frame = backing_stores().displayed_frame();
    if (!frame.has_value() || !frame->shared_image_buffer)
        return;

#ifdef USE_DIRECTX
    if (auto const* d3d_handle = frame->shared_image_buffer->windows_d3d_handle()) {
        HANDLE src_handle = static_cast<HANDLE>(d3d_handle->shared_handle.native());
        int32_t const tex_width = d3d_handle->size.width();
        int32_t const tex_height = d3d_handle->size.height();
        int32_t const width = frame->size.width() > 0 ? std::min(frame->size.width(), tex_width) : tex_width;
        int32_t const height = frame->size.height() > 0 ? std::min(frame->size.height(), tex_height) : tex_height;
        if (src_handle && width > 0 && height > 0) {
            HANDLE dup_handle = nullptr;
            if (DuplicateHandle(GetCurrentProcess(), src_handle, GetCurrentProcess(), &dup_handle, 0, FALSE, DUPLICATE_SAME_ACCESS) && dup_handle) {
                uint64_t const texture_id = resolve_gpu_texture_id(m_owner, frame->shared_image_buffer, src_handle, tex_width, tex_height);
                uint64_t generation = 0;
                {
                    std::lock_guard lock(m_owner->frame_mutex);
                    if (m_owner->gpu_shared_handle)
                        CloseHandle(m_owner->gpu_shared_handle);
                    m_owner->gpu_shared_handle = dup_handle;
                    m_owner->gpu_texture_id = texture_id;
                    m_owner->frame_is_gpu = true;
                    m_owner->frame_bgra.clear();
                    m_owner->frame_width = width;
                    m_owner->frame_height = height;
                    m_owner->frame_generation += 1;
                    generation = m_owner->frame_generation;
                }
                notify_frame(m_owner, width, height, generation);
                return;
            }
        }
    }
#endif

    auto bitmap = frame->shared_image_buffer->bitmap_if_present();
    if (!bitmap || bitmap->width() <= 0 || bitmap->height() <= 0)
        return;

    // Convert into engine-thread staging buffer outside frame_mutex so UI copies never stall on conversion.
    convert_bitmap_to_premultiplied_bgra(*bitmap, m_owner->staging_bgra);

    int32_t width = bitmap->width();
    int32_t height = bitmap->height();
    uint64_t generation = 0;
    {
        std::lock_guard lock(m_owner->frame_mutex);
        if (m_owner->gpu_shared_handle) {
            CloseHandle(m_owner->gpu_shared_handle);
            m_owner->gpu_shared_handle = nullptr;
        }
        m_owner->gpu_texture_id = 0;
        m_owner->frame_is_gpu = false;
        m_owner->frame_bgra.swap(m_owner->staging_bgra);
        m_owner->frame_width = width;
        m_owner->frame_height = height;
        m_owner->frame_generation += 1;
        generation = m_owner->frame_generation;
    }

    notify_frame(m_owner, width, height, generation);
}

bool dispatch_async(lb_engine_t* engine, Function<void()> task)
{
    if (!engine || engine->shutting_down.load() || !engine->event_loop)
        return false;
    return engine->event_loop->deferred_invoke(move(task));
}

template<typename Fn>
bool dispatch_sync(lb_engine_t* engine, Fn&& fn)
{
    if (!engine || engine->shutting_down.load() || !engine->event_loop)
        return false;

    std::mutex m;
    std::condition_variable cv;
    bool done = false;

    bool queued = engine->event_loop->deferred_invoke([&] {
        fn();
        {
            std::lock_guard lock(m);
            done = true;
        }
        cv.notify_one();
    });

    if (!queued)
        return false;

    std::unique_lock lock(m);
    cv.wait(lock, [&] { return done; });
    return true;
}

} // namespace

extern "C" {

LB_API const char* lb_last_error(void)
{
    return g_last_error.c_str();
}

LB_API lb_engine_t* lb_engine_create(const char* ladybird_bin_dir, int32_t temporary_profile)
{
    clear_last_error();

    if (!ladybird_bin_dir || ladybird_bin_dir[0] == '\0') {
        set_last_error("ladybird_bin_dir must be a non-empty directory path");
        return nullptr;
    }

    std::string bin_dir_str(ladybird_bin_dir);
    auto* engine = new lb_engine();

    engine->thread = std::thread([engine, bin_dir_str = std::move(bin_dir_str), temporary_profile]() {
        _tzset();
        windows_init();
        ScopeGuard shutdown_windows_guard { [] { windows_shutdown(); } };

        OwnPtr<BridgeApplication> app;
        auto startup = [&]() -> ErrorOr<void> {
            std::string exe_arg = bin_dir_str + "\\ladybird.exe";
            std::vector<std::string> arg_storage;
            arg_storage.push_back(exe_arg);
            if (temporary_profile != 0)
                arg_storage.push_back("--temporary-profile");

            std::vector<char*> argv_ptrs;
            Vector<StringView> arg_views;
            argv_ptrs.reserve(arg_storage.size() + 1);
            for (auto& s : arg_storage) {
                argv_ptrs.push_back(s.data());
                arg_views.append(StringView { s.data(), s.size() });
            }
            argv_ptrs.push_back(nullptr);

            Main::Arguments arguments {
                .argc = static_cast<int>(arg_storage.size()),
                .argv = argv_ptrs.data(),
                .strings = arg_views.span(),
            };

            ByteString bin_dir_bs(bin_dir_str.data(), bin_dir_str.size());
            app = TRY(BridgeApplication::create(arguments, Optional<ByteString> { move(bin_dir_bs) }));

            auto theme_path = LexicalPath::join(WebView::s_ladybird_resource_root, "themes"sv, "Default.ini"sv);
            engine->theme = TRY(Gfx::load_system_theme(theme_path.string()));
            engine->event_loop = Core::EventLoop::current_weak();
            return {};
        }();

        if (startup.is_error()) {
            auto formatted = ByteString::formatted("{}", startup.error());
            {
                std::lock_guard lock(engine->state_mutex);
                engine->init_ok = false;
                engine->init_error.assign(formatted.characters(), formatted.length());
                engine->ready = true;
            }
            engine->ready_cv.notify_one();
            return;
        }

        {
            std::lock_guard lock(engine->state_mutex);
            engine->init_ok = true;
            engine->ready = true;
        }
        engine->ready_cv.notify_one();

        (void)app->execute();

        app = nullptr;
    });

    {
        std::unique_lock lock(engine->state_mutex);
        engine->ready_cv.wait(lock, [&] { return engine->ready; });
        if (!engine->init_ok) {
            set_last_error(engine->init_error);
            lock.unlock();
            if (engine->thread.joinable())
                engine->thread.join();
            delete engine;
            return nullptr;
        }
    }

    return engine;
}

LB_API void lb_engine_destroy(lb_engine_t* engine)
{
    if (!engine)
        return;

    bool expected = false;
    if (engine->shutting_down.compare_exchange_strong(expected, true)) {
        if (engine->event_loop) {
            engine->event_loop->deferred_invoke([] {
                Core::EventLoop::current().quit(0);
            });
        }
    }

    if (engine->thread.joinable())
        engine->thread.join();

    delete engine;
}

LB_API lb_view_t* lb_view_create(
    lb_engine_t* engine,
    int32_t width,
    int32_t height,
    double device_pixel_ratio,
    const lb_view_callbacks_t* callbacks)
{
    clear_last_error();

    if (!engine || engine->shutting_down.load()) {
        set_last_error("Invalid or shutting-down engine");
        return nullptr;
    }

    int32_t const clamped_w = std::max<int32_t>(1, width);
    int32_t const clamped_h = std::max<int32_t>(1, height);
    double const clamped_dpr = device_pixel_ratio > 0.0 ? device_pixel_ratio : 1.0;

    auto* view = new lb_view();
    view->engine = engine;
    if (callbacks)
        view->callbacks = *callbacks;

    bool ok = false;
    std::string error_msg;
    bool dispatched = dispatch_sync(engine, [&] {
        auto result = BridgeWebView::try_create(
            engine->theme,
            Web::DevicePixelSize { clamped_w, clamped_h },
            clamped_dpr,
            view);
        if (result.is_error()) {
            auto formatted = ByteString::formatted("{}", result.error());
            error_msg.assign(formatted.characters(), formatted.length());
            ok = false;
            return;
        }
        view->web_view = result.release_value();
        ok = true;
    });

    if (!dispatched || !ok) {
        set_last_error(error_msg.empty() ? "Failed to dispatch view creation" : error_msg);
        delete view;
        return nullptr;
    }

    return view;
}

LB_API void lb_view_destroy(lb_view_t* view)
{
    if (!view)
        return;

    {
        std::lock_guard lock(view->callback_mutex);
        view->callbacks_enabled = false;
        view->callbacks = {};
    }

    if (view->engine && !view->engine->shutting_down.load()) {
        dispatch_sync(view->engine, [&] {
            if (view->web_view) {
                view->web_view->detach_owner();
                view->web_view = nullptr;
            }
        });
    }

    {
        std::lock_guard lock(view->frame_mutex);
        if (view->gpu_shared_handle) {
            CloseHandle(view->gpu_shared_handle);
            view->gpu_shared_handle = nullptr;
        }
    }

    delete view;
}

LB_API void lb_view_load_url(lb_view_t* view, const char* url_utf8)
{
    if (!view || !url_utf8)
        return;
    std::string url_copy(url_utf8);
    dispatch_async(view->engine, [view, url_copy = std::move(url_copy)]() {
        if (!view->web_view)
            return;
        StringView sv { url_copy.data(), url_copy.size() };
        auto parsed = URL::Parser::basic_parse(sv);
        if (!parsed.has_value())
            parsed = WebView::sanitize_url(sv);
        if (parsed.has_value())
            view->web_view->load_from_browser_ui(*parsed);
    });
}

LB_API void lb_view_load_html(lb_view_t* view, const char* html_utf8)
{
    if (!view || !html_utf8)
        return;
    std::string html_copy(html_utf8);
    dispatch_async(view->engine, [view, html_copy = std::move(html_copy)]() {
        if (!view->web_view)
            return;
        view->web_view->load_html(StringView { html_copy.data(), html_copy.size() });
    });
}

LB_API void lb_view_reload(lb_view_t* view)
{
    if (!view)
        return;
    dispatch_async(view->engine, [view]() {
        if (view->web_view)
            view->web_view->reload();
    });
}

LB_API void lb_view_stop(lb_view_t* view)
{
    if (!view)
        return;
    dispatch_async(view->engine, [view]() {
        if (view->web_view)
            view->web_view->stop_loading();
    });
}

LB_API void lb_view_go_back(lb_view_t* view)
{
    if (!view)
        return;
    dispatch_async(view->engine, [view]() {
        if (view->web_view)
            view->web_view->traverse_the_history_by_delta(-1);
    });
}

LB_API void lb_view_go_forward(lb_view_t* view)
{
    if (!view)
        return;
    dispatch_async(view->engine, [view]() {
        if (view->web_view)
            view->web_view->traverse_the_history_by_delta(1);
    });
}

LB_API void lb_view_resize(lb_view_t* view, int32_t width, int32_t height, double device_pixel_ratio)
{
    if (!view)
        return;
    int32_t const clamped_w = std::max<int32_t>(1, width);
    int32_t const clamped_h = std::max<int32_t>(1, height);

    bool should_dispatch = false;
    {
        std::lock_guard lock(view->resize_mutex);
        view->pending_resize_width = clamped_w;
        view->pending_resize_height = clamped_h;
        view->pending_resize_dpr = device_pixel_ratio;
        if (!view->resize_scheduled) {
            view->resize_scheduled = true;
            should_dispatch = true;
        }
    }

    if (!should_dispatch)
        return;

    bool queued = dispatch_async(view->engine, [view]() {
        int32_t target_w = 1;
        int32_t target_h = 1;
        double target_dpr = 1.0;
        {
            std::lock_guard lock(view->resize_mutex);
            target_w = view->pending_resize_width;
            target_h = view->pending_resize_height;
            target_dpr = view->pending_resize_dpr;
            view->resize_scheduled = false;
        }
        if (view->web_view)
            view->web_view->resize_viewport(Web::DevicePixelSize { target_w, target_h }, target_dpr);
    });

    if (!queued) {
        std::lock_guard lock(view->resize_mutex);
        view->resize_scheduled = false;
    }
}

LB_API void lb_view_set_focus(lb_view_t* view, int32_t focused)
{
    if (!view)
        return;
    bool const is_focused = focused != 0;
    dispatch_async(view->engine, [view, is_focused]() {
        if (view->web_view)
            view->web_view->set_has_system_focus(is_focused);
    });
}

LB_API void lb_view_set_gpu_presentation(lb_view_t* view, int32_t enabled)
{
    if (!view)
        return;
    bool const presents_from_cpu = enabled == 0;
    dispatch_async(view->engine, [view, presents_from_cpu]() {
        if (view->web_view)
            view->web_view->set_presents_from_cpu_memory(presents_from_cpu);
    });
}

LB_API void lb_view_zoom_in(lb_view_t* view)
{
    if (!view)
        return;
    dispatch_async(view->engine, [view]() {
        if (view->web_view) {
            view->web_view->zoom_in();
            view->zoom_level.store(view->web_view->zoom_level(), std::memory_order_relaxed);
        }
    });
}

LB_API void lb_view_zoom_out(lb_view_t* view)
{
    if (!view)
        return;
    dispatch_async(view->engine, [view]() {
        if (view->web_view) {
            view->web_view->zoom_out();
            view->zoom_level.store(view->web_view->zoom_level(), std::memory_order_relaxed);
        }
    });
}

LB_API void lb_view_reset_zoom(lb_view_t* view)
{
    if (!view)
        return;
    dispatch_async(view->engine, [view]() {
        if (view->web_view) {
            view->web_view->reset_zoom();
            view->zoom_level.store(view->web_view->zoom_level(), std::memory_order_relaxed);
        }
    });
}

LB_API double lb_view_get_zoom_level(lb_view_t* view)
{
    if (!view)
        return 1.0;
    return view->zoom_level.load(std::memory_order_relaxed);
}

LB_API void lb_view_mouse_event(
    lb_view_t* view,
    int32_t type,
    int32_t x,
    int32_t y,
    int32_t button,
    int32_t buttons,
    int32_t modifiers,
    int32_t click_count)
{
    if (!view)
        return;
    dispatch_async(view->engine, [view, type, x, y, button, buttons, modifiers, click_count]() {
        if (!view->web_view)
            return;
        Web::MouseEvent event {};
        switch (type) {
        case LB_MOUSE_DOWN:
            event.type = Web::MouseEvent::Type::MouseDown;
            break;
        case LB_MOUSE_UP:
            event.type = Web::MouseEvent::Type::MouseUp;
            break;
        case LB_MOUSE_LEAVE:
            event.type = Web::MouseEvent::Type::MouseLeave;
            break;
        case LB_MOUSE_MOVE:
        default:
            event.type = Web::MouseEvent::Type::MouseMove;
            break;
        }
        event.position = Web::DevicePixelPoint { x, y };
        event.screen_position = event.position;
        event.button = static_cast<Web::UIEvents::MouseButton>(button);
        event.buttons = static_cast<Web::UIEvents::MouseButton>(buttons);
        event.modifiers = static_cast<Web::UIEvents::KeyModifier>(modifiers);
        event.click_count = click_count;
        view->web_view->enqueue_input_event(move(event));
    });
}

LB_API void lb_view_wheel_event(
    lb_view_t* view,
    int32_t x,
    int32_t y,
    double delta_x,
    double delta_y,
    int32_t buttons,
    int32_t modifiers)
{
    if (!view)
        return;
    dispatch_async(view->engine, [view, x, y, delta_x, delta_y, buttons, modifiers]() {
        if (!view->web_view)
            return;
        Web::MouseEvent event {};
        event.type = Web::MouseEvent::Type::MouseWheel;
        event.position = Web::DevicePixelPoint { x, y };
        event.screen_position = event.position;
        event.button = Web::UIEvents::MouseButton::None;
        event.buttons = static_cast<Web::UIEvents::MouseButton>(buttons);
        event.modifiers = static_cast<Web::UIEvents::KeyModifier>(modifiers);
        event.wheel_delta_x = delta_x;
        event.wheel_delta_y = delta_y;
        event.wheel_tick_120ths_x = Web::wheel_tick_120ths_from_pixel_delta(delta_x, Web::WheelDeltaPrecision::Discrete);
        event.wheel_tick_120ths_y = Web::wheel_tick_120ths_from_pixel_delta(delta_y, Web::WheelDeltaPrecision::Discrete);
        event.wheel_delta_precision = Web::WheelDeltaPrecision::Discrete;
        view->web_view->enqueue_input_event(move(event));
    });
}

LB_API void lb_view_key_event(
    lb_view_t* view,
    int32_t is_down,
    uint32_t key_code,
    uint32_t code_point,
    int32_t modifiers,
    int32_t repeat,
    int32_t should_insert_text)
{
    if (!view)
        return;
    dispatch_async(view->engine, [view, is_down, key_code, code_point, modifiers, repeat, should_insert_text]() {
        if (!view->web_view)
            return;
        Web::KeyEvent event {};
        event.type = is_down != 0 ? Web::KeyEvent::Type::KeyDown : Web::KeyEvent::Type::KeyUp;
        event.key = static_cast<Web::UIEvents::KeyCode>(key_code);
        event.physical_key = event.key;
        event.unmodified_key = event.key;
        event.code_point = code_point;
        event.modifiers = static_cast<Web::UIEvents::KeyModifier>(modifiers);
        event.repeat = repeat != 0;
        event.should_insert_text = should_insert_text != 0;
        view->web_view->enqueue_input_event(move(event));
    });
}

LB_API int32_t lb_view_get_frame_info(
    lb_view_t* view,
    int32_t* out_width,
    int32_t* out_height,
    uint64_t* out_generation)
{
    if (!view)
        return 0;
    std::lock_guard lock(view->frame_mutex);
    if (view->frame_generation == 0 || view->frame_width <= 0 || view->frame_height <= 0)
        return 0;
    if (out_width)
        *out_width = view->frame_width;
    if (out_height)
        *out_height = view->frame_height;
    if (out_generation)
        *out_generation = view->frame_generation;
    return 1;
}

LB_API int32_t lb_view_get_frame_kind(lb_view_t* view)
{
    if (!view)
        return LB_FRAME_NONE;
    std::lock_guard lock(view->frame_mutex);
    if (view->frame_generation == 0 || view->frame_width <= 0 || view->frame_height <= 0)
        return LB_FRAME_NONE;
    if (view->frame_is_gpu && view->gpu_shared_handle)
        return LB_FRAME_GPU_D3D_HANDLE;
    if (!view->frame_bgra.empty())
        return LB_FRAME_CPU_BGRA;
    return LB_FRAME_NONE;
}

LB_API int32_t lb_view_acquire_gpu_frame(
    lb_view_t* view,
    void** out_shared_handle,
    uint64_t* out_texture_id,
    int32_t* out_width,
    int32_t* out_height,
    uint64_t* out_generation)
{
    if (!view || !out_shared_handle)
        return 0;
    *out_shared_handle = nullptr;

    std::lock_guard lock(view->frame_mutex);
    if (view->frame_generation == 0 || !view->frame_is_gpu || !view->gpu_shared_handle)
        return 0;

    HANDLE dup_handle = nullptr;
    if (!DuplicateHandle(GetCurrentProcess(), view->gpu_shared_handle, GetCurrentProcess(), &dup_handle, 0, FALSE, DUPLICATE_SAME_ACCESS) || !dup_handle)
        return 0;

    *out_shared_handle = dup_handle;
    if (out_texture_id)
        *out_texture_id = view->gpu_texture_id;
    if (out_width)
        *out_width = view->frame_width;
    if (out_height)
        *out_height = view->frame_height;
    if (out_generation)
        *out_generation = view->frame_generation;
    return 1;
}

LB_API int32_t lb_view_copy_frame_bgra(
    lb_view_t* view,
    uint8_t* dst_buffer,
    int32_t dst_capacity_bytes,
    int32_t* out_width,
    int32_t* out_height,
    uint64_t* out_generation)
{
    if (!view || !dst_buffer || dst_capacity_bytes <= 0)
        return 0;
    std::lock_guard lock(view->frame_mutex);
    if (view->frame_generation == 0 || view->frame_is_gpu || view->frame_bgra.empty())
        return 0;
    if (static_cast<size_t>(dst_capacity_bytes) < view->frame_bgra.size())
        return 0;

    std::memcpy(dst_buffer, view->frame_bgra.data(), view->frame_bgra.size());
    if (out_width)
        *out_width = view->frame_width;
    if (out_height)
        *out_height = view->frame_height;
    if (out_generation)
        *out_generation = view->frame_generation;
    return 1;
}

LB_API int32_t lb_view_copy_frame_rgba(
    lb_view_t* view,
    uint8_t* dst_buffer,
    int32_t dst_capacity_bytes,
    int32_t* out_width,
    int32_t* out_height,
    uint64_t* out_generation)
{
    if (!view || !dst_buffer || dst_capacity_bytes <= 0)
        return 0;
    std::lock_guard lock(view->frame_mutex);
    if (view->frame_generation == 0 || view->frame_is_gpu || view->frame_bgra.empty())
        return 0;
    size_t const byte_count = view->frame_bgra.size();
    if (static_cast<size_t>(dst_capacity_bytes) < byte_count)
        return 0;

    uint8_t const* src = view->frame_bgra.data();
    for (size_t i = 0; i < byte_count; i += 4) {
        dst_buffer[i + 0] = src[i + 2];
        dst_buffer[i + 1] = src[i + 1];
        dst_buffer[i + 2] = src[i + 0];
        dst_buffer[i + 3] = src[i + 3];
    }
    if (out_width)
        *out_width = view->frame_width;
    if (out_height)
        *out_height = view->frame_height;
    if (out_generation)
        *out_generation = view->frame_generation;
    return 1;
}

} // extern "C"
