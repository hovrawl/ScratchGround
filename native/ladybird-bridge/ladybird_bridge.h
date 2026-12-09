#pragma once

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#if defined(_WIN32)
#    if defined(LADYBIRD_BRIDGE_EXPORTS)
#        define LB_API __declspec(dllexport)
#    else
#        define LB_API __declspec(dllimport)
#    endif
#else
#    define LB_API
#endif

typedef struct lb_engine lb_engine_t;
typedef struct lb_view lb_view_t;

typedef enum lb_mouse_event_type {
    LB_MOUSE_MOVE = 0,
    LB_MOUSE_DOWN = 1,
    LB_MOUSE_UP = 2,
    LB_MOUSE_LEAVE = 3,
} lb_mouse_event_type_t;

typedef enum lb_mouse_button {
    LB_BUTTON_NONE = 0,
    LB_BUTTON_PRIMARY = 1,
    LB_BUTTON_SECONDARY = 2,
    LB_BUTTON_MIDDLE = 4,
    LB_BUTTON_BACKWARD = 8,
    LB_BUTTON_FORWARD = 16,
} lb_mouse_button_t;

typedef enum lb_key_modifier {
    LB_MOD_NONE = 0,
    LB_MOD_ALT = 1 << 0,
    LB_MOD_CTRL = 1 << 1,
    LB_MOD_SHIFT = 1 << 2,
    LB_MOD_SUPER = 1 << 3,
    LB_MOD_KEYPAD = 1 << 4,
} lb_key_modifier_t;

typedef enum lb_frame_kind {
    LB_FRAME_NONE = 0,
    LB_FRAME_CPU_BGRA = 1,
    LB_FRAME_GPU_D3D_HANDLE = 2,
} lb_frame_kind_t;

typedef struct lb_view_callbacks {
    void* user_data;
    void (*on_frame)(void* user_data, int32_t width, int32_t height, uint64_t frame_generation);
    void (*on_url_changed)(void* user_data, const char* url_utf8);
    void (*on_title_changed)(void* user_data, const char* title_utf8);
    void (*on_loading_changed)(void* user_data, int32_t is_loading);
    void (*on_cursor_changed)(void* user_data, int32_t standard_cursor);
    void (*on_hovered_url_changed)(void* user_data, const char* url_utf8);
    void (*on_new_tab_requested)(void* user_data, const char* url_utf8, int32_t activate);
} lb_view_callbacks_t;

// Returns the last error message on the calling thread, or an empty string if none.
LB_API const char* lb_last_error(void);

// Starts Ladybird's WebView::Application and Core::EventLoop on a dedicated background thread.
// ladybird_bin_dir must point to the directory containing ladybird-render.exe, ladybird-gpu.exe, etc.
// Returns NULL on failure (call lb_last_error() for details).
LB_API lb_engine_t* lb_engine_create(const char* ladybird_bin_dir, int32_t temporary_profile);

// Destroys any remaining views, stops the event loop, joins the engine thread, and frees the engine.
LB_API void lb_engine_destroy(lb_engine_t* engine);

// Creates a new browser view backed by CPU-shared backing stores.
// Width and height are in device pixels.
LB_API lb_view_t* lb_view_create(
    lb_engine_t* engine,
    int32_t width,
    int32_t height,
    double device_pixel_ratio,
    const lb_view_callbacks_t* callbacks);

// Destroys a view and detaches its callbacks synchronously.
LB_API void lb_view_destroy(lb_view_t* view);

// Navigation & lifecycle
LB_API void lb_view_load_url(lb_view_t* view, const char* url_utf8);
LB_API void lb_view_load_html(lb_view_t* view, const char* html_utf8);
LB_API void lb_view_reload(lb_view_t* view);
LB_API void lb_view_stop(lb_view_t* view);
LB_API void lb_view_go_back(lb_view_t* view);
LB_API void lb_view_go_forward(lb_view_t* view);

// Viewport & focus
LB_API void lb_view_resize(lb_view_t* view, int32_t width, int32_t height, double device_pixel_ratio);
LB_API void lb_view_set_focus(lb_view_t* view, int32_t focused);

// Switches between GPU shared-texture presentation (enabled != 0) and CPU shared-memory presentation (enabled == 0).
// When GPU presentation is enabled on Windows, frames are exposed as DXGI_FORMAT_R8G8B8A8_UNORM premultiplied
// shared NT handles via lb_view_acquire_gpu_frame().
LB_API void lb_view_set_gpu_presentation(lb_view_t* view, int32_t enabled);

// Zoom controls
LB_API void lb_view_zoom_in(lb_view_t* view);
LB_API void lb_view_zoom_out(lb_view_t* view);
LB_API void lb_view_reset_zoom(lb_view_t* view);
LB_API double lb_view_get_zoom_level(lb_view_t* view);

// Input
LB_API void lb_view_mouse_event(
    lb_view_t* view,
    int32_t type,
    int32_t x,
    int32_t y,
    int32_t button,
    int32_t buttons,
    int32_t modifiers,
    int32_t click_count);

LB_API void lb_view_wheel_event(
    lb_view_t* view,
    int32_t x,
    int32_t y,
    double delta_x,
    double delta_y,
    int32_t buttons,
    int32_t modifiers);

LB_API void lb_view_key_event(
    lb_view_t* view,
    int32_t is_down,
    uint32_t key_code,
    uint32_t code_point,
    int32_t modifiers,
    int32_t repeat,
    int32_t should_insert_text);

// Thread-safe frame snapshot retrieval.
// Returns 1 if a frame is available, 0 otherwise.
LB_API int32_t lb_view_get_frame_info(
    lb_view_t* view,
    int32_t* out_width,
    int32_t* out_height,
    uint64_t* out_generation);

// Returns the kind of the latest presented frame (lb_frame_kind_t).
LB_API int32_t lb_view_get_frame_kind(lb_view_t* view);

// Acquires a duplicated Windows NT HANDLE to the latest D3D12/D3D11 shared texture
// (DXGI_FORMAT_R8G8B8A8_UNORM, premultiplied alpha).
// Caller owns *out_shared_handle and MUST close it with CloseHandle() when done.
// Returns 1 on success, 0 if no GPU frame is currently available.
LB_API int32_t lb_view_acquire_gpu_frame(
    lb_view_t* view,
    void** out_shared_handle,
    uint64_t* out_texture_id,
    int32_t* out_width,
    int32_t* out_height,
    uint64_t* out_generation);

// Copies the latest premultiplied BGRA8888 frame into dst_buffer (requires width * height * 4 bytes).
// Matches Direct2D DXGI_FORMAT_B8G8R8A8_UNORM + D2D1_ALPHA_MODE_PREMULTIPLIED directly without swizzling.
// Returns 1 on success, 0 if no frame is available or dst_capacity_bytes is too small.
LB_API int32_t lb_view_copy_frame_bgra(
    lb_view_t* view,
    uint8_t* dst_buffer,
    int32_t dst_capacity_bytes,
    int32_t* out_width,
    int32_t* out_height,
    uint64_t* out_generation);

// Copies the latest RGBA8888 frame into dst_buffer (requires width * height * 4 bytes).
// Returns 1 on success, 0 if no frame is available or dst_capacity_bytes is too small.
LB_API int32_t lb_view_copy_frame_rgba(
    lb_view_t* view,
    uint8_t* dst_buffer,
    int32_t dst_capacity_bytes,
    int32_t* out_width,
    int32_t* out_height,
    uint64_t* out_generation);

#ifdef __cplusplus
}
#endif
