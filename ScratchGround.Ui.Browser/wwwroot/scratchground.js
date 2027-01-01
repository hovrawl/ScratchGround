// ScratchGround browser host: the JavaScript half of ScratchGround.Ui.Browser.
//
// It owns nothing on the page. The app's own page places a <canvas> and starts the .NET runtime; the C# host
// (BrowserUiHost) imports this module and calls mount() with that canvas's id and two callbacks. This module then
// forwards the canvas's input to C# through those callbacks, schedules frames with requestAnimationFrame only when C#
// asks for one, measures text with the canvas's own text metrics, and replays each frame's draw list on the Canvas 2D
// context, or, when the app chose WebGL, hands it to scratchground-webgl.js.
//
// C# is reached only through the callbacks, never through assembly exports, so the module works the same on .NET's
// own WebAssembly runtime and on NetWasm. An event's numbers wait in eventArgs; C# copies them out with readEvent()
// while it handles the event. Keep the EVENT_ constants in step with BrowserEvents.cs.
//
// Text input goes through a hidden <textarea> placed next to the canvas while the scene reports a focused text editor,
// so typing, IME composition, emoji pickers, dictation, mobile keyboards and paste all work as they do in any text
// field. Otherwise the canvas itself holds focus and receives keys.
//
// The draw list arrives as one Float64Array of opcodes and arguments plus one string table per frame, so a frame is
// one call from C# into JavaScript, not one call per draw command. Keep the opcodes in step with
// BrowserCommandEncoder.cs.

const OP_FILL_ROUND_RECT = 1;
const OP_ROUND_BORDER = 2;
const OP_LINE = 3;
const OP_ELLIPSE = 4;
const OP_PATH = 5;
const OP_PUSH_CLIP = 6;
const OP_POP_CLIP = 7;
const OP_IMAGE = 8;
const OP_TEXT = 9;
const OP_FILL_RECT = 10;
const OP_PUSH_TRANSFORM = 11;
const OP_POP_TRANSFORM = 12;
const OP_LINEAR_GRADIENT_RECT = 13;
const OP_GRADIENT_BORDER = 14;
const OP_BOX_SHADOW = 15;
const OP_PUSH_ROUNDED_CLIP = 16;
const OP_SURFACE = 17;

const EVENT_RESIZE = 0, EVENT_POINTER = 1, EVENT_LOST_CAPTURE = 2, EVENT_WHEEL = 3, EVENT_KEY = 4, EVENT_TEXT = 5,
    EVENT_FOCUS = 6, EVENT_CARET = 7, EVENT_PINCH = 8, EVENT_APPEARANCE = 9, EVENT_REDRAW = 10;

const MOD_SHIFT = 1, MOD_CONTROL = 2, MOD_ALT = 4, MOD_META = 8;
const POINTER_MOVE = 0, POINTER_DOWN = 1, POINTER_UP = 2, POINTER_LEAVE = 3, POINTER_CANCEL = 4;

const hosts = new Map();
const eventArgs = new Float64Array(8);
let measureContext = null;

// Sends one event to C#: the numbers go in eventArgs, the text (a key code, typed text) as the callback's argument.
function emit(host, kind, text, ...numbers) {
    eventArgs.fill(0);
    for (let i = 0; i < numbers.length; i++) {
        eventArgs[i] = numbers[i];
    }
    return host.onEvent(kind, text ?? null) === true;
}

// Copies the numbers of the event C# is handling into its buffer (a typed array on NetWasm, a memory view on .NET).
export function readEvent(into) {
    into.set(eventArgs);
}

function modifiers(e) {
    return (e.shiftKey ? MOD_SHIFT : 0) | (e.ctrlKey ? MOD_CONTROL : 0) | (e.altKey ? MOD_ALT : 0) |
        (e.metaKey ? MOD_META : 0);
}

function pointerKind(e) {
    return e.pointerType === "touch" ? 1 : e.pointerType === "pen" ? 2 : 0;
}

function offset(canvas, e) {
    const rect = canvas.getBoundingClientRect();
    return [e.clientX - rect.left, e.clientY - rect.top];
}

// Text that a key types: one character (a surrogate pair counts as one), not a shortcut. Ctrl+Alt is AltGr on
// Windows keyboards, which types text.
function typedText(e) {
    if (e.isComposing || e.keyCode === 229) {
        return null;
    }
    const shortcut = (e.ctrlKey && !e.altKey) || e.metaKey;
    if (shortcut || typeof e.key !== "string" || [...e.key].length !== 1) {
        return null;
    }
    return e.key;
}

// Clipboard shortcuts keep the browser's default action, so copy, cut and paste events still fire.
function isClipboardShortcut(e) {
    return (e.ctrlKey || e.metaKey) && !e.altKey && (e.code === "KeyC" || e.code === "KeyX" || e.code === "KeyV");
}

// Mounts a host on the page's canvas. renderer is "webgl" to draw with WebGL 2 (scratchground-webgl.js, loaded only
// then) or anything else for Canvas 2D; resolves to the renderer actually used, since a browser without WebGL 2 falls
// back to Canvas 2D.
export async function mount(hostId, canvasId, onEvent, onFrame, renderer) {
    const canvas = document.getElementById(canvasId);
    if (!(canvas instanceof HTMLCanvasElement)) {
        throw new Error(`ScratchGround: no <canvas> with id '${canvasId}' on the page.`);
    }
    if (hosts.has(hostId)) {
        throw new Error(`ScratchGround: host ${hostId} is already mounted.`);
    }

    // A canvas has one kind of context for its life, so WebGL is tried before any 2D context is asked for.
    let gl = null;
    if (renderer === "webgl") {
        const module = await import("./scratchground-webgl.js");
        gl = module.createRenderer(canvas, () => {
            // The GPU came back after losing the context: the C# host draws everything again.
            const h = hosts.get(hostId);
            if (h) {
                emit(h, EVENT_REDRAW);
            }
        });
    }
    const context = gl ? null : canvas.getContext("2d", { alpha: true });
    const input = createTextInput(canvas);
    const host = {
        canvas, context, gl, input, stats: { frames: 0, drawMs: 0, lastMs: 0 }, frameRequest: 0, caretTimer: 0, images: new Map(), listeners: [], observer: null,
        dprQuery: null, dpr: window.devicePixelRatio || 1, cssWidth: 0, cssHeight: 0, cursor: "", focused: false,
        textInput: false, composing: false, inputX: 0, inputY: 0, multiTouch: false, onEvent, onFrame
    };
    hosts.set(hostId, host);

    if (canvas.tabIndex < 0) {
        canvas.tabIndex = 0;
    }
    canvas.style.touchAction = "none";
    canvas.insertAdjacentElement("afterend", input);

    const listen = (target, type, handler, options) => {
        target.addEventListener(type, handler, options);
        host.listeners.push([target, type, handler, options]);
    };

    const resize = () => {
        const rect = canvas.getBoundingClientRect();
        host.cssWidth = rect.width;
        host.cssHeight = rect.height;
        host.dpr = window.devicePixelRatio || 1;
        const width = Math.max(0, Math.round(rect.width * host.dpr));
        const height = Math.max(0, Math.round(rect.height * host.dpr));
        if (canvas.width !== width || canvas.height !== height) {
            canvas.width = width;
            canvas.height = height;
        }
        // An on-screen keyboard shrinks the visual viewport but not the canvas: report how much of the canvas's
        // bottom it covers.
        const visual = window.visualViewport;
        const inset = visual ? Math.max(0, Math.min(rect.height, rect.bottom - (visual.offsetTop + visual.height))) : 0;
        emit(host, EVENT_RESIZE, null, rect.width, rect.height, host.dpr, inset);
    };

    host.observer = new ResizeObserver(resize);
    host.observer.observe(canvas);
    if (window.visualViewport) {
        listen(window.visualViewport, "resize", resize);
        listen(window.visualViewport, "scroll", resize);
    }
    const watchScale = () => {
        host.dprQuery = window.matchMedia(`(resolution: ${window.devicePixelRatio}dppx)`);
        const changed = () => {
            host.dprQuery.removeEventListener("change", changed);
            resize();
            watchScale();
        };
        host.dprQuery.addEventListener("change", changed);
        host.dprQueryHandler = changed;
    };
    watchScale();

    // Fingers on the canvas, by pointer id. A second finger turns the touch into a pinch: the first finger's press is
    // cancelled, the pair sends pinch events, and neither sends pointer events again until both have lifted.
    const touches = new Map();
    // With MultiTouch, the fingers down (pinch tracking is off then, so `touches` stays empty).
    const fingersDown = new Set();
    let pinch = null;
    const pinchState = () => {
        const [a, b] = [...touches.values()];
        return { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2, distance: Math.max(1, Math.hypot(a.x - b.x, a.y - b.y)) };
    };
    const inPinch = e => pinch !== null && touches.has(e.pointerId);
    listen(canvas, "pointerdown", e => {
        const [x, y] = offset(canvas, e);
        if (e.pointerType === "touch" && host.multiTouch) {
            fingersDown.add(e.pointerId);
        }
        if (e.pointerType === "touch" && !host.multiTouch) {
            if (pinch !== null || touches.size >= 2) {
                e.preventDefault();
                return;
            }
            touches.set(e.pointerId, { x, y });
            if (touches.size === 2) {
                emit(host, EVENT_POINTER, null, POINTER_CANCEL, -1, -1, 0, pointerKind(e), e.pointerId, modifiers(e));
                const state = pinchState();
                pinch = { distance: state.distance };
                emit(host, EVENT_PINCH, null, 0, state.x, state.y, 1, modifiers(e));
                e.preventDefault();
                return;
            }
        }
        host.inputX = x;
        host.inputY = y;
        focusTarget(host);
        emit(host, EVENT_POINTER, null, POINTER_DOWN, x, y, e.button, pointerKind(e), e.pointerId, modifiers(e));
        e.preventDefault();
    });
    listen(canvas, "pointermove", e => {
        const [x, y] = offset(canvas, e);
        if (touches.has(e.pointerId)) {
            touches.set(e.pointerId, { x, y });
        }
        if (inPinch(e)) {
            if (touches.size === 2) {
                const state = pinchState();
                const scale = state.distance / pinch.distance;
                pinch.distance = state.distance;
                emit(host, EVENT_PINCH, null, 1, state.x, state.y, scale, modifiers(e));
            }
            return;
        }
        emit(host, EVENT_POINTER, null, POINTER_MOVE, x, y, -1, pointerKind(e), e.pointerId, modifiers(e));
    });
    const endTouch = e => {
        fingersDown.delete(e.pointerId);
        const pinched = inPinch(e) || (pinch !== null && e.pointerType === "touch");
        touches.delete(e.pointerId);
        if (pinch !== null && touches.size === 0) {
            pinch = null;
        }
        return pinched;
    };
    listen(canvas, "pointerup", e => {
        if (endTouch(e)) {
            return;
        }
        const [x, y] = offset(canvas, e);
        emit(host, EVENT_POINTER, null, POINTER_UP, x, y, e.button, pointerKind(e), e.pointerId, modifiers(e));
    });
    // iOS ends a tap by moving focus as it would for a page: a tap on the canvas takes focus from the hidden text
    // field, so its keyboard comes up on the press and goes away again when the finger lifts (tapping from one text
    // editor to another, most of all). While an editor is focused, the tap's own ending is cancelled and the field
    // focused again inside the gesture, which is when iOS lets a keyboard stay.
    listen(canvas, "touchend", e => {
        if (host.textInput) {
            if (e.cancelable) {
                e.preventDefault();
            }
            focusTarget(host);
        }
    }, { passive: false });
    listen(canvas, "pointercancel", e => {
        if (endTouch(e)) {
            return;
        }
        emit(host, EVENT_POINTER, null, POINTER_CANCEL, -1, -1, e.button, pointerKind(e), e.pointerId, modifiers(e));
    });
    // Safari reports a trackpad pinch as gesture events (other browsers send Ctrl+wheel). On a touch screen it sends
    // them alongside the pointer events above, which already cover the pinch.
    let gestureScale = 1;
    listen(canvas, "gesturestart", e => {
        e.preventDefault();
        if (touches.size > 0 || fingersDown.size > 0) {
            return;
        }
        const [x, y] = offset(canvas, e);
        gestureScale = 1;
        emit(host, EVENT_PINCH, null, 0, x, y, 1, modifiers(e));
    });
    listen(canvas, "gesturechange", e => {
        e.preventDefault();
        if (touches.size > 0 || fingersDown.size > 0 || !(e.scale > 0)) {
            return;
        }
        const [x, y] = offset(canvas, e);
        emit(host, EVENT_PINCH, null, 1, x, y, e.scale / gestureScale, modifiers(e));
        gestureScale = e.scale;
    });
    listen(canvas, "gestureend", e => e.preventDefault());
    listen(canvas, "pointerleave", e => {
        // With separate fingers, a finger leaves only by lifting, which its up or cancel already reports.
        if (host.multiTouch && e.pointerType === "touch") {
            return;
        }
        if (!canvas.hasPointerCapture(e.pointerId)) {
            emit(host, EVENT_POINTER, null, POINTER_LEAVE, -1, -1, -1, pointerKind(e), e.pointerId, modifiers(e));
        }
    });
    listen(canvas, "lostpointercapture", e => emit(host, EVENT_LOST_CAPTURE, null, e.pointerId));
    listen(canvas, "contextmenu", e => e.preventDefault());
    listen(canvas, "wheel", e => {
        const [x, y] = offset(canvas, e);
        if (emit(host, EVENT_WHEEL, null, x, y, e.deltaX, e.deltaY, e.deltaMode, modifiers(e))) {
            e.preventDefault();
        }
    }, { passive: false });
    const keydown = e => {
        if (e.isComposing || e.keyCode === 229) {
            return;
        }
        let handled = emit(host, EVENT_KEY, e.code, 1, e.repeat ? 1 : 0, modifiers(e));
        const text = typedText(e);
        // The canvas gets no input events, so a key's text is sent from here. In the text field the input event
        // sends it, which also covers IME, dead keys and on-screen keyboards, so the key is never cancelled.
        if (e.target === canvas && text !== null) {
            handled = emit(host, EVENT_TEXT, text) || handled;
        }
        if (handled && !isClipboardShortcut(e) && !(e.target === input && text !== null)) {
            e.preventDefault();
        }
    };
    const keyup = e => {
        if (emit(host, EVENT_KEY, e.code, 0, 0, modifiers(e))) {
            e.preventDefault();
        }
    };
    const flushInput = () => {
        const text = input.value.replace(/\r\n?/g, "\n");
        input.value = "";
        if (text) {
            emit(host, EVENT_TEXT, text);
        }
    };
    listen(canvas, "keydown", keydown);
    listen(canvas, "keyup", keyup);
    listen(input, "keydown", keydown);
    listen(input, "keyup", keyup);
    listen(input, "compositionstart", () => { host.composing = true; });
    listen(input, "compositionend", () => { host.composing = false; flushInput(); });
    listen(input, "input", e => {
        if (host.composing || e.isComposing) {
            return;
        }
        // Enter and the delete keys already arrived as keys; only inserted text is sent.
        if (e.inputType === "insertLineBreak" || e.inputType === "insertParagraph" ||
            e.inputType.startsWith("delete")) {
            input.value = "";
            return;
        }
        flushInput();
    });
    listen(canvas, "paste", e => {
        const text = e.clipboardData ? e.clipboardData.getData("text/plain") : "";
        if (text && emit(host, EVENT_TEXT, text.replace(/\r\n?/g, "\n"))) {
            e.preventDefault();
        }
    });
    const focusIn = () => {
        if (!host.focused) {
            host.focused = true;
            emit(host, EVENT_FOCUS, null, 1);
        }
    };
    const focusOut = e => {
        if (e.relatedTarget === canvas || e.relatedTarget === input) {
            return;
        }
        host.focused = false;
        emit(host, EVENT_FOCUS, null, 0);
    };
    listen(canvas, "focus", focusIn);
    listen(input, "focus", focusIn);
    listen(canvas, "blur", focusOut);
    listen(input, "blur", focusOut);

    // The system's light or dark choice: 1 light, 2 dark, 0 when the browser doesn't say.
    const darkQuery = window.matchMedia ? window.matchMedia("(prefers-color-scheme: dark)") : null;
    const lightQuery = window.matchMedia ? window.matchMedia("(prefers-color-scheme: light)") : null;
    const appearance = () => emit(host, EVENT_APPEARANCE, null, darkQuery?.matches ? 2 : lightQuery?.matches ? 1 : 0);
    if (darkQuery) {
        listen(darkQuery, "change", appearance);
    }
    appearance();
    resize();
    return gl ? "webgl" : "canvas";
}

// Frames drawn so far and the time spent in draw() (JavaScript only: the GPU's own time isn't included), for
// comparing renderers.
export function drawStats(hostId) {
    const host = hosts.get(hostId);
    if (!host) {
        return [0, 0, 0];
    }
    const stats = host.gl ? host.gl.stats : host.stats;
    return [stats.frames, stats.drawMs, stats.lastMs];
}

export function unmount(hostId) {
    const host = hosts.get(hostId);
    if (!host) {
        return;
    }
    hosts.delete(hostId);
    if (host.frameRequest) {
        cancelAnimationFrame(host.frameRequest);
    }
    if (host.caretTimer) {
        clearInterval(host.caretTimer);
    }
    host.observer?.disconnect();
    if (host.dprQuery && host.dprQueryHandler) {
        host.dprQuery.removeEventListener("change", host.dprQueryHandler);
    }
    for (const [target, type, handler, options] of host.listeners) {
        target.removeEventListener(type, handler, options);
    }
    host.images.clear();
    host.gl?.dispose();
    host.input.remove();
    host.canvas.style.cursor = "";
}

function createTextInput(canvas) {
    const input = document.createElement("textarea");
    input.setAttribute("aria-label", canvas.getAttribute("aria-label") || "Text input");
    input.setAttribute("autocomplete", "off");
    input.setAttribute("autocapitalize", "off");
    input.setAttribute("autocorrect", "off");
    input.setAttribute("spellcheck", "false");
    input.tabIndex = -1;
    // Invisible and out of the page's flow, but focusable and placed at the canvas so the input method's candidate
    // window opens nearby. 16px text stops mobile browsers from zooming the page when it takes focus.
    Object.assign(input.style, {
        position: "fixed", left: "0px", top: "0px", width: "1px", height: "1px", padding: "0", border: "0",
        margin: "0", opacity: "0", resize: "none", overflow: "hidden", whiteSpace: "pre", fontSize: "16px",
        pointerEvents: "none", caretColor: "transparent", background: "transparent", color: "transparent"
    });
    return input;
}

// Focuses the element that should take keys: the hidden text field while a text editor is focused, else the canvas.
function focusTarget(host) {
    const target = host.textInput ? host.input : host.canvas;
    if (host.textInput) {
        const rect = host.canvas.getBoundingClientRect();
        host.input.style.left = `${Math.round(rect.left + host.inputX)}px`;
        host.input.style.top = `${Math.round(rect.top + host.inputY)}px`;
    }
    if (document.activeElement !== target) {
        target.focus({ preventScroll: true });
    }
}

// Called when the scene's text editor gains or loses focus.
export function setTextInput(hostId, active) {
    const host = hosts.get(hostId);
    if (!host || host.textInput === active) {
        return;
    }
    host.textInput = active;
    if (host.focused) {
        focusTarget(host);
    }
}

export function requestFrame(hostId) {
    const host = hosts.get(hostId);
    if (!host || host.frameRequest) {
        return;
    }
    host.frameRequest = requestAnimationFrame(time => {
        host.frameRequest = 0;
        if (hosts.has(hostId)) {
            host.onFrame(time);
        }
    });
}

export function now() {
    return performance.now();
}

export function setCaretTimer(hostId, intervalMs) {
    const host = hosts.get(hostId);
    if (!host) {
        return;
    }
    if (host.caretTimer) {
        clearInterval(host.caretTimer);
        host.caretTimer = 0;
    }
    if (intervalMs > 0) {
        host.caretTimer = setInterval(() => emit(host, EVENT_CARET), intervalMs);
    }
}

export function setCursor(hostId, cursor) {
    const host = hosts.get(hostId);
    if (host && host.cursor !== cursor) {
        host.cursor = cursor;
        host.canvas.style.cursor = cursor;
    }
}

// Each finger as its own pointer (BrowserUiHostOptions.MultiTouch) instead of two fingers making a pinch.
export function setMultiTouch(hostId, on) {
    const host = hosts.get(hostId);
    if (host) {
        host.multiTouch = on;
    }
}

export function setPointerCapture(hostId, pointerId, capture) {
    const host = hosts.get(hostId);
    if (!host) {
        return;
    }
    try {
        if (capture) {
            host.canvas.setPointerCapture(pointerId);
        } else if (host.canvas.hasPointerCapture(pointerId)) {
            host.canvas.releasePointerCapture(pointerId);
        }
    } catch {
        // The pointer is already gone (lifted or cancelled); there is nothing to capture or release.
    }
}

export function focus(hostId) {
    const host = hosts.get(hostId);
    if (host) {
        focusTarget(host);
    }
}

export function writeClipboard(text) {
    if (!navigator.clipboard) {
        return false;
    }
    navigator.clipboard.writeText(text).catch(() => { });
    return true;
}

function measureCtx() {
    if (!measureContext) {
        measureContext = new OffscreenCanvas(1, 1).getContext("2d");
    }
    return measureContext;
}

export function measureText(font, text) {
    const ctx = measureCtx();
    ctx.font = font;
    return ctx.measureText(text).width;
}

export function fontMetrics(font) {
    const ctx = measureCtx();
    ctx.font = font;
    const m = ctx.measureText("Mg");
    return [m.fontBoundingBoxAscent ?? m.actualBoundingBoxAscent, m.fontBoundingBoxDescent ?? m.actualBoundingBoxDescent];
}

export async function loadFont(family, weight, bytes) {
    if (typeof FontFace === "undefined" || !document.fonts) {
        return;
    }
    const copy = new Uint8Array(bytes.length);
    copy.set(bytes);
    const face = new FontFace(family, copy.buffer, { weight: weight || "100 900" });
    await face.load();
    document.fonts.add(face);
}

export function uploadImage(hostId, imageId, width, height, pixels) {
    const host = hosts.get(hostId);
    if (!host) {
        return;
    }
    if (host.gl) {
        host.gl.uploadImage(imageId, width, height, pixels.slice());
        return;
    }
    const bytes = new Uint8ClampedArray(pixels.slice().buffer);
    const surface = new OffscreenCanvas(width, height);
    surface.getContext("2d").putImageData(new ImageData(bytes, width, height), 0, 0);
    host.images.set(imageId, surface);
}

export function releaseImage(hostId, imageId) {
    const host = hosts.get(hostId);
    host?.gl?.releaseImage(imageId);
    host?.images.delete(imageId);
}

function color(ops, i) {
    return `rgba(${Math.round(ops[i] * 255)},${Math.round(ops[i + 1] * 255)},${Math.round(ops[i + 2] * 255)},${ops[i + 3]})`;
}

function roundRectPath(ctx, x, y, w, h, r) {
    ctx.beginPath();
    const radius = Math.max(0, Math.min(r, w / 2, h / 2));
    if (radius > 0) {
        ctx.roundRect(x, y, w, h, radius);
    } else {
        ctx.rect(x, y, w, h);
    }
}

function roundRectCornersPath(ctx, x, y, w, h, tl, tr, br, bl) {
    ctx.beginPath();
    const cap = Math.max(0, Math.min(w / 2, h / 2));
    const r = [Math.max(0, Math.min(tl, cap)), Math.max(0, Math.min(tr, cap)),
               Math.max(0, Math.min(br, cap)), Math.max(0, Math.min(bl, cap))];
    if (r[0] > 0 || r[1] > 0 || r[2] > 0 || r[3] > 0) {
        ctx.roundRect(x, y, w, h, r);
    } else {
        ctx.rect(x, y, w, h);
    }
}

function brushStyle(ctx, x, y, w, h, ops, offset) {
    const kind = ops[offset];
    if (kind === 0) {
        return color(ops, offset + 5);
    }
    const g = ctx.createLinearGradient(
        x + w * ops[offset + 1], y + h * ops[offset + 2],
        x + w * ops[offset + 3], y + h * ops[offset + 4]);
    g.addColorStop(0, color(ops, offset + 5));
    g.addColorStop(1, color(ops, offset + 9));
    return g;
}

// Draws one frame. ops is a view of the C# op buffer; dirty is [x, y, width, height] in CSS pixels, or empty for the
// whole canvas.
export function draw(hostId, opsView, strings, full, dirtyX, dirtyY, dirtyWidth, dirtyHeight, clearRgba) {
    const host = hosts.get(hostId);
    if (!host) {
        return;
    }
    const ops = opsView.slice();
    const dpr = host.dpr;
    if (host.gl) {
        // WebGL redraws the whole canvas every frame; the dirty rectangle only saves work on Canvas 2D.
        host.gl.draw(ops, strings, dpr, clearRgba);
        return;
    }
    const started = performance.now();
    const ctx = host.context;
    ctx.save();
    // Clear and clip in whole device pixels, so a partial redraw at a fractional pixel ratio leaves no seam.
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    let left = 0, top = 0, right = host.canvas.width, bottom = host.canvas.height;
    if (!full) {
        left = Math.max(0, Math.floor(dirtyX * dpr));
        top = Math.max(0, Math.floor(dirtyY * dpr));
        right = Math.min(host.canvas.width, Math.ceil((dirtyX + dirtyWidth) * dpr));
        bottom = Math.min(host.canvas.height, Math.ceil((dirtyY + dirtyHeight) * dpr));
        ctx.beginPath();
        ctx.rect(left, top, right - left, bottom - top);
        ctx.clip();
    }
    ctx.clearRect(left, top, right - left, bottom - top);
    if (clearRgba && clearRgba.length === 4 && clearRgba[3] > 0) {
        ctx.fillStyle = color(clearRgba, 0);
        ctx.fillRect(left, top, right - left, bottom - top);
    }
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

    let clips = 0;
    let i = 0;
    while (i < ops.length) {
        switch (ops[i]) {
            case OP_FILL_ROUND_RECT: {
                ctx.fillStyle = color(ops, i + 6);
                roundRectPath(ctx, ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4], ops[i + 5]);
                ctx.fill();
                i += 10;
                break;
            }
            case OP_ROUND_BORDER: {
                // The border lies inside the bounds, as Direct2D draws it on Windows.
                const width = ops[i + 6];
                const half = width / 2;
                ctx.strokeStyle = color(ops, i + 7);
                ctx.lineWidth = width;
                roundRectPath(ctx, ops[i + 1] + half, ops[i + 2] + half, ops[i + 3] - width, ops[i + 4] - width,
                    Math.max(0, ops[i + 5] - half));
                ctx.stroke();
                i += 11;
                break;
            }
            case OP_LINE: {
                ctx.strokeStyle = color(ops, i + 6);
                ctx.lineWidth = ops[i + 5];
                ctx.beginPath();
                ctx.moveTo(ops[i + 1], ops[i + 2]);
                ctx.lineTo(ops[i + 3], ops[i + 4]);
                ctx.stroke();
                i += 10;
                break;
            }
            case OP_ELLIPSE: {
                const x = ops[i + 1], y = ops[i + 2], w = ops[i + 3], h = ops[i + 4];
                ctx.beginPath();
                ctx.ellipse(x + w / 2, y + h / 2, Math.max(0, w / 2), Math.max(0, h / 2), 0, 0, Math.PI * 2);
                if (ops[i + 5]) {
                    ctx.fillStyle = color(ops, i + 6);
                    ctx.fill();
                }
                if (ops[i + 10]) {
                    ctx.strokeStyle = color(ops, i + 11);
                    ctx.lineWidth = ops[i + 15];
                    ctx.stroke();
                }
                i += 16;
                break;
            }
            case OP_PATH: {
                const path = new Path2D(strings[ops[i + 1]]);
                if (ops[i + 3]) {
                    ctx.fillStyle = color(ops, i + 4);
                    ctx.fill(path, ops[i + 2] ? "nonzero" : "evenodd");
                }
                if (ops[i + 8]) {
                    ctx.strokeStyle = color(ops, i + 9);
                    ctx.lineWidth = ops[i + 13];
                    ctx.stroke(path);
                }
                i += 14;
                break;
            }
            case OP_PUSH_CLIP: {
                ctx.save();
                ctx.beginPath();
                ctx.rect(ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4]);
                ctx.clip();
                clips++;
                i += 5;
                break;
            }
            case OP_PUSH_ROUNDED_CLIP: {
                ctx.save();
                roundRectCornersPath(ctx, ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4],
                    ops[i + 5], ops[i + 6], ops[i + 7], ops[i + 8]);
                ctx.clip();
                clips++;
                i += 9;
                break;
            }
            case OP_LINEAR_GRADIENT_RECT: {
                const x = ops[i + 1], y = ops[i + 2], w = ops[i + 3], h = ops[i + 4];
                ctx.fillStyle = brushStyle(ctx, x, y, w, h, ops, i + 9);
                roundRectCornersPath(ctx, x, y, w, h, ops[i + 5], ops[i + 6], ops[i + 7], ops[i + 8]);
                ctx.fill();
                i += 22;
                break;
            }
            case OP_GRADIENT_BORDER: {
                const x = ops[i + 1], y = ops[i + 2], w = ops[i + 3], h = ops[i + 4];
                const bw = ops[i + 9], half = bw / 2;
                ctx.strokeStyle = brushStyle(ctx, x, y, w, h, ops, i + 10);
                ctx.lineWidth = bw;
                roundRectCornersPath(ctx, x + half, y + half, Math.max(0, w - bw), Math.max(0, h - bw),
                    Math.max(0, ops[i + 5] - half), Math.max(0, ops[i + 6] - half),
                    Math.max(0, ops[i + 7] - half), Math.max(0, ops[i + 8] - half));
                ctx.stroke();
                i += 23;
                break;
            }
            case OP_BOX_SHADOW: {
                const x = ops[i + 1], y = ops[i + 2], w = ops[i + 3], h = ops[i + 4];
                const spread = ops[i + 12];
                const sx = x - spread, sy = y - spread, sw = Math.max(0, w + spread * 2), sh = Math.max(0, h + spread * 2);
                const ox = ops[i + 9], oy = ops[i + 10], blur = Math.max(0, ops[i + 11]);
                if (sw > 0 && sh > 0) {
                    // Draw an opaque caster far off-canvas so Canvas 2D renders the shadow at the true
                    // shadowColor alpha (avoiding fillAlpha * shadowAlpha double-multiplication) and
                    // scale shadow offset/blur by dpr because Canvas 2D shadow metrics are in device pixels.
                    const off = 100000;
                    ctx.save();
                    ctx.shadowColor = color(ops, i + 13);
                    ctx.shadowBlur = blur * dpr;
                    ctx.shadowOffsetX = (ox + off) * dpr;
                    ctx.shadowOffsetY = oy * dpr;
                    ctx.fillStyle = "#000";
                    roundRectCornersPath(ctx, sx - off, sy, sw, sh,
                        Math.max(0, ops[i + 5] + spread), Math.max(0, ops[i + 6] + spread),
                        Math.max(0, ops[i + 7] + spread), Math.max(0, ops[i + 8] + spread));
                    ctx.fill();
                    ctx.restore();
                }
                i += 17;
                break;
            }
            case OP_POP_CLIP:
            case OP_POP_TRANSFORM: {
                // Clips and transforms nest as one stack of saved states, so either pop restores the last one.
                if (clips > 0) {
                    ctx.restore();
                    clips--;
                }
                i += 1;
                break;
            }
            case OP_PUSH_TRANSFORM: {
                // Row-vector matrix [M11 M12; M21 M22; M31 M32] is the canvas's (a, b, c, d, e, f).
                ctx.save();
                ctx.transform(ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4], ops[i + 5], ops[i + 6]);
                clips++;
                i += 7;
                break;
            }
            case OP_IMAGE: {
                const image = host.images.get(ops[i + 5]);
                if (image) {
                    ctx.imageSmoothingEnabled = true;
                    ctx.drawImage(image, ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4]);
                }
                i += 6;
                break;
            }
            case OP_TEXT: {
                const x = ops[i + 1], baseline = ops[i + 2];
                ctx.font = strings[ops[i + 3]];
                ctx.fillStyle = color(ops, i + 5);
                ctx.textBaseline = "alphabetic";
                ctx.fillText(strings[ops[i + 4]], x, baseline);
                const flags = ops[i + 9];
                if (flags) {
                    const width = ops[i + 10];
                    const size = ops[i + 11];
                    const thickness = Math.max(1, size / 14);
                    if (flags & 1) {
                        ctx.fillRect(x, baseline + size * 0.12, width, thickness);
                    }
                    if (flags & 2) {
                        ctx.fillRect(x, baseline - size * 0.3, width, thickness);
                    }
                }
                i += 12;
                break;
            }
            case OP_FILL_RECT: {
                ctx.fillStyle = color(ops, i + 5);
                ctx.fillRect(ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4]);
                i += 9;
                break;
            }
            case OP_SURFACE: {
                drawSurface2D(ctx, ops, i, dpr);
                i += 58;
                break;
            }
            default:
                throw new Error(`ScratchGround: unknown draw op ${ops[i]} at ${i}.`);
        }
    }
    while (clips-- > 0) {
        ctx.restore();
    }
    ctx.restore();
    const elapsed = performance.now() - started;
    host.stats.frames++;
    host.stats.drawMs += elapsed;
    host.stats.lastMs = elapsed;
}

function surfacePath2D(ctx, x, y, w, h, shape, tl, tr, br, bl, chamfer, slantDeg, inset) {
    const rx = x + inset, ry = y + inset;
    const rw = Math.max(1, w - inset * 2), rh = Math.max(1, h - inset * 2);
    if (shape === 1) {
        const r = Math.min(rw, rh) * 0.5;
        roundRectPath(ctx, rx, ry, rw, rh, r);
        return;
    }
    if (shape === 2) {
        const c = Math.max(0, Math.min(chamfer - inset * 0.414, Math.min(rw, rh) * 0.5));
        ctx.beginPath();
        ctx.moveTo(rx + c, ry);
        ctx.lineTo(rx + rw - c, ry);
        ctx.lineTo(rx + rw, ry + c);
        ctx.lineTo(rx + rw, ry + rh - c);
        ctx.lineTo(rx + rw - c, ry + rh);
        ctx.lineTo(rx + c, ry + rh);
        ctx.lineTo(rx, ry + rh - c);
        ctx.lineTo(rx, ry + c);
        ctx.closePath();
        return;
    }
    if (shape === 3) {
        const skew = Math.max(-rw * 0.45, Math.min(rw * 0.45, Math.tan(slantDeg * Math.PI / 180) * rh));
        const a = Math.max(skew, 0), b = Math.max(-skew, 0);
        ctx.beginPath();
        ctx.moveTo(rx + a, ry);
        ctx.lineTo(rx + rw - b, ry);
        ctx.lineTo(rx + rw - a, ry + rh);
        ctx.lineTo(rx + b, ry + rh);
        ctx.closePath();
        return;
    }
    roundRectCornersPath(ctx, rx, ry, rw, rh,
        Math.max(0, tl - inset), Math.max(0, tr - inset), Math.max(0, br - inset), Math.max(0, bl - inset));
}

function drawSurface2D(ctx, ops, i, dpr = 1) {
    const x = ops[i + 1], y = ops[i + 2], w = ops[i + 3], h = ops[i + 4];
    if (w <= 0 || h <= 0) return;
    const shape = ops[i + 5];
    const tl = ops[i + 6], tr = ops[i + 7], br = ops[i + 8], bl = ops[i + 9];
    const chamfer = ops[i + 10], slantDeg = ops[i + 11];
    const outlineA = ops[i + 28], outlineW = Math.max(0, ops[i + 29]);
    const rimA = ops[i + 33], rimW = ops[i + 34], rimFade = ops[i + 35];
    const glossA = ops[i + 39], glossHFrac = ops[i + 40], glossSide = ops[i + 41];
    const patternKind = ops[i + 42], patA = ops[i + 46];
    const patSpacing = Math.max(3, ops[i + 47]), patRadius = Math.max(0.5, ops[i + 48]);
    const patFadeFrom = ops[i + 49], patFadeTo = ops[i + 50];
    const shOx = ops[i + 51], shOy = ops[i + 52], shBlur = Math.max(0, ops[i + 53]), shA = ops[i + 57];

    // 1. Soft drop shadow matching surface shape (off-canvas opaque caster avoids double-alpha and scales by dpr).
    if (shA > 0 && (shBlur > 0 || shOx !== 0 || shOy !== 0)) {
        const off = 100000;
        ctx.save();
        ctx.shadowColor = color(ops, i + 54);
        ctx.shadowBlur = shBlur * dpr;
        ctx.shadowOffsetX = (shOx + off) * dpr;
        ctx.shadowOffsetY = shOy * dpr;
        ctx.fillStyle = "#000";
        surfacePath2D(ctx, x - off, y, w, h, shape, tl, tr, br, bl, chamfer, slantDeg, 0);
        ctx.fill();
        ctx.restore();
    }

    const hasOutline = outlineW > 0 && outlineA > 0;
    const inset = hasOutline ? outlineW : 0;
    const ix = x + inset, iy = y + inset, iw = Math.max(1, w - inset * 2), ih = Math.max(1, h - inset * 2);

    // 2. Crisp outline shell underneath inset body.
    if (hasOutline) {
        ctx.fillStyle = color(ops, i + 25);
        surfacePath2D(ctx, x, y, w, h, shape, tl, tr, br, bl, chamfer, slantDeg, 0);
        ctx.fill();
    }

    // 3. Body fill.
    ctx.fillStyle = brushStyle(ctx, ix, iy, iw, ih, ops, i + 12);
    surfacePath2D(ctx, x, y, w, h, shape, tl, tr, br, bl, chamfer, slantDeg, inset);
    ctx.fill();

    const hasPattern = patternKind > 0 && patA > 0;
    const hasGloss = glossA > 0 && glossHFrac > 0;
    const hasRim = rimA > 0 && rimW > 0;
    if (!hasPattern && !hasGloss && !hasRim) return;

    ctx.save();
    surfacePath2D(ctx, x, y, w, h, shape, tl, tr, br, bl, chamfer, slantDeg, inset);
    ctx.clip();

    // 4. Procedural pattern (halftone dots or micro-grain).
    if (hasPattern) {
        ctx.fillStyle = color(ops, i + 43);
        if (patternKind === 1) {
            const fadeSpan = patFadeTo - patFadeFrom;
            const rows = Math.min(Math.ceil(ih / patSpacing) + 1, 96);
            const cols = Math.min(Math.ceil(iw / patSpacing) + 1, 128);
            for (let r = 0; r < rows; r++) {
                const cy = iy + (r + 0.5) * patSpacing;
                const ny = Math.max(0, Math.min(1, (cy - iy) / ih));
                const factor = Math.abs(fadeSpan) < 1e-4 ? 1 : Math.max(0, Math.min(1, (ny - patFadeFrom) / fadeSpan));
                const rad = patRadius * factor;
                if (rad < 0.25) continue;
                const xOff = (r & 1) ? patSpacing * 0.5 : 0;
                for (let c = 0; c < cols; c++) {
                    ctx.beginPath();
                    ctx.arc(ix + c * patSpacing + xOff, cy, rad, 0, Math.PI * 2);
                    ctx.fill();
                }
            }
        } else if (patternKind === 2) {
            const cell = Math.max(3, patSpacing * 0.5);
            const rows = Math.min(Math.ceil(ih / cell), 64);
            const cols = Math.min(Math.ceil(iw / cell), 96);
            for (let r = 0; r < rows; r++) {
                for (let c = 0; c < cols; c++) {
                    let hval = Math.imul(r * 73856093 ^ c * 19349663, 1274126177) >>> 0;
                    if ((hval & 3) !== 0) continue;
                    ctx.fillRect(ix + c * cell + ((hval >>> 8) & 3) * 0.5, iy + r * cell + ((hval >>> 10) & 3) * 0.5, 1.25, 1.25);
                }
            }
        }
    }

    // 5. Specular gloss pill.
    if (hasGloss) {
        const insetX = ih * Math.max(0, Math.min(0.45, glossSide));
        const gw = iw - insetX * 2, gh = ih * Math.max(0.05, Math.min(0.85, glossHFrac));
        if (gw > 2 && gh > 1) {
            const gGrad = ctx.createLinearGradient(0, iy + 1.5, 0, iy + 1.5 + gh);
            gGrad.addColorStop(0, color(ops, i + 36));
            gGrad.addColorStop(1, `rgba(${Math.round(ops[i + 36] * 255)}, ${Math.round(ops[i + 37] * 255)}, ${Math.round(ops[i + 38] * 255)}, ${glossA * 0.15})`);
            ctx.fillStyle = gGrad;
            roundRectPath(ctx, ix + insetX, iy + 1.5, gw, gh, gh * 0.5);
            ctx.fill();
        }
    }

    // 6. Inner rim bevel highlight.
    if (hasRim) {
        if (rimFade >= 0.99) {
            ctx.strokeStyle = color(ops, i + 30);
        } else {
            const rGrad = ctx.createLinearGradient(0, y, 0, y + h * Math.max(0.05, rimFade));
            rGrad.addColorStop(0, color(ops, i + 30));
            rGrad.addColorStop(1, `rgba(${Math.round(ops[i + 30] * 255)}, ${Math.round(ops[i + 31] * 255)}, ${Math.round(ops[i + 32] * 255)}, 0)`);
            ctx.strokeStyle = rGrad;
        }
        ctx.lineWidth = Math.max(0.5, rimW) * 2;
        surfacePath2D(ctx, x, y, w, h, shape, tl, tr, br, bl, chamfer, slantDeg, inset);
        ctx.stroke();
    }

    ctx.restore();
}
