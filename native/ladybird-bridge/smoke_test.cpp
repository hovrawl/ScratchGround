#include "ladybird_bridge.h"

#ifdef _WIN32
#    include <windows.h>
#endif

#include <chrono>
#include <condition_variable>
#include <cstdio>
#include <mutex>
#include <string>
#include <vector>

struct SmokeState {
    std::mutex mutex;
    std::condition_variable cv;
    int32_t width = 0;
    int32_t height = 0;
    uint64_t generation = 0;
    std::string last_url;
    std::string last_title;
    int32_t is_loading = 0;
    int32_t load_finished_count = 0;
};

int main(int argc, char** argv)
{
    std::setvbuf(stdout, nullptr, _IONBF, 0);
    std::setvbuf(stderr, nullptr, _IONBF, 0);

    if (argc < 2) {
        std::fprintf(stderr, "Usage: ladybird_bridge_smoke <ladybird_bin_dir>\n");
        return 2;
    }

    const char* bin_dir = argv[1];
    std::printf("[smoke] Creating engine with bin_dir=%s\n", bin_dir);
    lb_engine_t* engine = lb_engine_create(bin_dir, 1);
    if (!engine) {
        std::fprintf(stderr, "[smoke] lb_engine_create failed: %s\n", lb_last_error());
        return 1;
    }
    std::printf("[smoke] Engine created successfully.\n");

    SmokeState state;
    lb_view_callbacks_t callbacks {};
    callbacks.user_data = &state;
    callbacks.on_frame = [](void* ud, int32_t w, int32_t h, uint64_t gen) {
        auto* s = static_cast<SmokeState*>(ud);
        {
            std::lock_guard lock(s->mutex);
            s->width = w;
            s->height = h;
            s->generation = gen;
        }
        s->cv.notify_all();
    };
    callbacks.on_url_changed = [](void* ud, const char* url) {
        auto* s = static_cast<SmokeState*>(ud);
        std::lock_guard lock(s->mutex);
        s->last_url = url ? url : "";
    };
    callbacks.on_title_changed = [](void* ud, const char* title) {
        auto* s = static_cast<SmokeState*>(ud);
        std::lock_guard lock(s->mutex);
        s->last_title = title ? title : "";
    };
    callbacks.on_loading_changed = [](void* ud, int32_t loading) {
        auto* s = static_cast<SmokeState*>(ud);
        {
            std::lock_guard lock(s->mutex);
            s->is_loading = loading;
            if (!loading)
                s->load_finished_count += 1;
        }
        s->cv.notify_all();
    };

    lb_view_t* view = lb_view_create(engine, 640, 480, 1.0, &callbacks);
    if (!view) {
        std::fprintf(stderr, "[smoke] lb_view_create failed: %s\n", lb_last_error());
        lb_engine_destroy(engine);
        return 1;
    }
    std::printf("[smoke] View created (640x480). Loading HTML...\n");

    lb_view_load_html(
        view,
        "<!doctype html><html><head><title>Bridge OK</title></head>"
        "<body style='margin:0;background:#1e40af;color:#ffffff;font-family:sans-serif'>"
        "<h1 style='padding:24px'>Hello from Ladybird Bridge</h1></body></html>");

    // Wait for a 640x480 frame containing #1e40af (30, 64, 175)
    bool got_initial_frame = false;
    std::vector<uint8_t> pixels;
    int32_t fw = 0, fh = 0;
    uint64_t fgen = 0;
    uint64_t seen_gen = 0;
    auto deadline = std::chrono::steady_clock::now() + std::chrono::seconds(20);
    while (std::chrono::steady_clock::now() < deadline) {
        {
            std::unique_lock lock(state.mutex);
            state.cv.wait_until(lock, deadline, [&] { return state.generation > seen_gen; });
            seen_gen = state.generation;
        }

        if (lb_view_get_frame_info(view, &fw, &fh, &fgen) && fw == 640 && fh == 480) {
            pixels.resize(static_cast<size_t>(fw) * static_cast<size_t>(fh) * 4u);
            if (lb_view_copy_frame_rgba(view, pixels.data(), static_cast<int32_t>(pixels.size()), &fw, &fh, &fgen)) {
                // Sample bottom-right corner pixel (away from text) to verify #1e40af background
                size_t idx = (static_cast<size_t>(fh - 10) * static_cast<size_t>(fw) + static_cast<size_t>(fw - 10)) * 4u;
                uint8_t r = pixels[idx + 0];
                uint8_t g = pixels[idx + 1];
                uint8_t b = pixels[idx + 2];
                uint8_t a = pixels[idx + 3];
                if (b > 140 && r < 60 && a == 255) {
                    std::printf("[smoke] Initial frame #%llu: %dx%d pixel=(%u,%u,%u,%u)\n",
                        static_cast<unsigned long long>(fgen), fw, fh, r, g, b, a);
                    got_initial_frame = true;
                    break;
                }
            }
        }
    }

    if (!got_initial_frame) {
        std::fprintf(stderr, "[smoke] Timed out waiting for #1e40af 640x480 frame (last=%dx%d gen=%llu)\n",
            fw, fh, static_cast<unsigned long long>(fgen));
        lb_view_destroy(view);
        lb_engine_destroy(engine);
        return 1;
    }

    // Test resize to 800x600
    std::printf("[smoke] Resizing to 800x600...\n");
    lb_view_resize(view, 800, 600, 1.0);
    bool got_resized_frame = false;
    auto resize_deadline = std::chrono::steady_clock::now() + std::chrono::seconds(10);
    while (std::chrono::steady_clock::now() < resize_deadline) {
        std::unique_lock lock(state.mutex);
        state.cv.wait_until(lock, resize_deadline, [&] { return state.width == 800 && state.height == 600; });
        if (state.width == 800 && state.height == 600) {
            std::printf("[smoke] Resized frame #%llu: %dx%d title='%s'\n",
                static_cast<unsigned long long>(state.generation),
                state.width,
                state.height,
                state.last_title.c_str());
            got_resized_frame = true;
            break;
        }
    }

    if (!got_resized_frame) {
        std::fprintf(stderr, "[smoke] Timed out waiting for 800x600 resized frame\n");
        lb_view_destroy(view);
        lb_engine_destroy(engine);
        return 1;
    }

    // Test GPU shared-handle presentation
    std::printf("[smoke] Enabling GPU shared-texture presentation...\n");
    uint64_t pre_gpu_gen = 0;
    {
        std::lock_guard lock(state.mutex);
        pre_gpu_gen = state.generation;
    }
    lb_view_set_gpu_presentation(view, 1);
    lb_view_resize(view, 804, 604, 1.0);
    bool got_gpu_frame = false;
    auto gpu_deadline = std::chrono::steady_clock::now() + std::chrono::seconds(10);
    while (std::chrono::steady_clock::now() < gpu_deadline) {
        {
            std::unique_lock lock(state.mutex);
            state.cv.wait_until(lock, gpu_deadline, [&] { return state.generation > pre_gpu_gen; });
            pre_gpu_gen = state.generation;
        }
        if (lb_view_get_frame_kind(view) == LB_FRAME_GPU_D3D_HANDLE) {
            void* shared_handle = nullptr;
            uint64_t texture_id = 0;
            int32_t gw = 0, gh = 0;
            uint64_t ggen = 0;
            if (lb_view_acquire_gpu_frame(view, &shared_handle, &texture_id, &gw, &gh, &ggen) && shared_handle != nullptr) {
                std::printf("[smoke] GPU frame #%llu: %dx%d texture_id=%llu handle=%p\n",
                    static_cast<unsigned long long>(ggen), gw, gh,
                    static_cast<unsigned long long>(texture_id), shared_handle);
#ifdef _WIN32
                CloseHandle(static_cast<HANDLE>(shared_handle));
#endif
                got_gpu_frame = true;
                break;
            }
        }
    }

    if (!got_gpu_frame) {
        std::fprintf(stderr, "[smoke] Warning: did not receive GPU shared handle (kind=%d); CPU fallback still works.\n",
            lb_view_get_frame_kind(view));
    }

    std::printf("[smoke] Shutting down cleanly...\n");
    lb_view_destroy(view);
    lb_engine_destroy(engine);
    std::printf("[smoke] PASS!\n");
    return 0;
}
