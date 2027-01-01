// ScratchGround browser host: the WebGL 2 renderer.
//
// scratchground.js imports this module only when the app asks for BrowserRenderer.WebGL. It replays the same op
// buffer as the Canvas 2D renderer (keep the opcodes in step with BrowserCommandEncoder.cs and scratchground.js), but
// draws everything with WebGL 2: there is no 2D context on the canvas, and flat UI goes through the same pipeline as
// anything turned or skewed.
//
// How it draws:
// - Rectangles, rounded rectangles, borders, ellipses, lines and filled rectangles are quads whose fragment shader
//   measures the distance to the shape's edge in the shape's own coordinates, so edges are smooth at any transform.
// - Paths are flattened to polygons and filled by stencil and cover (even-odd or non-zero), strokes the same way, so
//   overlapping parts of a translucent stroke are not drawn twice. Their edges rely on the canvas's multisampling.
// - Text is drawn from a text atlas: each string, in its font and at its drawn scale, is rasterized once by a 2D
//   canvas (so shaping, kerning and fallback fonts match the Canvas 2D renderer) and then drawn as a tinted quad.
// - Images are textures, uploaded once per version.
// - Clips are tested in the fragment shader: an upright clip is a rectangle in device pixels, and one turned or
//   skewed by a transform adds its four edges as half-planes, so clips turn with their element.
// - Every vertex position is a homogeneous vec4 in device pixels. Today w is 1 and the transform stack is 2D; a
//   later perspective transform only has to write w, and the shader already divides by it.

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

// Shape kinds, read by the fragment shader.
const KIND_ROUND_RECT = 0, KIND_ROUND_BORDER = 1, KIND_ELLIPSE = 2, KIND_ELLIPSE_STROKE = 3, KIND_SOLID = 4,
    KIND_BOX = 5, KIND_TEXT = 6, KIND_IMAGE = 7, KIND_SHADOW = 8;

const MAX_PLANES = 8;
const FLOATS_PER_VERTEX = 18; // pos 4, local 2, half 2, shape 4, uv 2, color 4
const MAX_VERTICES = 65536 * 4;
const ATLAS_SIZE = 2048;
const MITER_LIMIT = 10;

const QUAD_VERTEX = `#version 300 es
in vec4 aPos;
in vec2 aLocal;
in vec2 aHalf;
in vec4 aShape;
in vec2 aUv;
in vec4 aColor;
uniform vec2 uViewport;
out vec2 vLocal;
out vec2 vHalf;
out vec4 vShape;
out vec2 vUv;
out vec4 vColor;
void main() {
    vLocal = aLocal;
    vHalf = aHalf;
    vShape = aShape;
    vUv = aUv;
    vColor = aColor;
    // Device pixels (top-left origin) to clip space, keeping w so a projective transform can come later.
    gl_Position = vec4(aPos.x / uViewport.x * 2.0 - aPos.w, aPos.w - aPos.y / uViewport.y * 2.0, 0.0, aPos.w);
}`;

const QUAD_FRAGMENT = `#version 300 es
precision highp float;
in vec2 vLocal;
in vec2 vHalf;
in vec4 vShape;
in vec2 vUv;
in vec4 vColor;
uniform sampler2D uTexture;
uniform vec2 uViewport;
uniform vec4 uClipRect;
uniform vec3 uPlanes[${MAX_PLANES}];
uniform int uPlaneCount;
out vec4 outColor;

float coverage(float distance) {
    float width = max(fwidth(distance), 1e-4);
    return clamp(0.5 - distance / width, 0.0, 1.0);
}

float roundRect(vec2 p, vec2 half_, float radius) {
    vec2 q = abs(p) - half_ + radius;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
}

float ellipse(vec2 p, vec2 radii) {
    radii = max(radii, vec2(1e-3));
    float k0 = length(p / radii);
    float k1 = length(p / (radii * radii));
    return k0 < 1e-4 ? -min(radii.x, radii.y) : k0 * (k0 - 1.0) / k1;
}

void main() {
    vec2 device = vec2(gl_FragCoord.x, uViewport.y - gl_FragCoord.y);
    if (device.x < uClipRect.x || device.y < uClipRect.y || device.x >= uClipRect.z || device.y >= uClipRect.w) {
        discard;
    }
    float clip = 1.0;
    for (int i = 0; i < ${MAX_PLANES}; i++) {
        if (i >= uPlaneCount) {
            break;
        }
        clip *= clamp(dot(uPlanes[i], vec3(device, 1.0)) + 0.5, 0.0, 1.0);
    }
    if (clip <= 0.0) {
        discard;
    }

    int kind = int(vShape.z + 0.5);
    float radius = vShape.x;
    float width = vShape.y;
    float alpha = 1.0;
    if (kind == ${KIND_ROUND_RECT}) {
        alpha = coverage(roundRect(vLocal, vHalf, radius));
    } else if (kind == ${KIND_ROUND_BORDER}) {
        float outer = roundRect(vLocal, vHalf, radius);
        vec2 innerHalf = vHalf - width;
        if (innerHalf.x <= 0.0 || innerHalf.y <= 0.0) {
            alpha = coverage(outer);
        } else {
            alpha = coverage(outer) * (1.0 - coverage(roundRect(vLocal, innerHalf, max(radius - width, 0.0))));
        }
    } else if (kind == ${KIND_ELLIPSE}) {
        alpha = coverage(ellipse(vLocal, vHalf));
    } else if (kind == ${KIND_ELLIPSE_STROKE}) {
        alpha = coverage(abs(ellipse(vLocal, vHalf)) - width * 0.5);
    } else if (kind == ${KIND_BOX}) {
        alpha = coverage(max(abs(vLocal.x) - vHalf.x, abs(vLocal.y) - vHalf.y));
    } else if (kind == ${KIND_TEXT}) {
        alpha = texture(uTexture, vUv).a;
    } else if (kind == ${KIND_IMAGE}) {
        outColor = texture(uTexture, vUv) * vColor.a * clip;
        return;
    } else if (kind == ${KIND_SHADOW}) {
        float d = roundRect(vLocal, vHalf, radius);
        float sigma = max(width, 0.5);
        float t = clamp((d / (sigma * 1.41421356)) * 1.12837917, -4.0, 4.0);
        alpha = 0.5 * (1.0 - tanh(t));
    }
    outColor = vColor * (alpha * clip);
}`;

const STENCIL_VERTEX = `#version 300 es
in vec4 aPos;
uniform vec2 uViewport;
void main() {
    gl_Position = vec4(aPos.x / uViewport.x * 2.0 - aPos.w, aPos.w - aPos.y / uViewport.y * 2.0, 0.0, aPos.w);
}`;

const STENCIL_FRAGMENT = `#version 300 es
precision mediump float;
out vec4 outColor;
void main() {
    outColor = vec4(0.0);
}`;

const SURFACE_VERTEX = `#version 300 es
in vec4 aPos;
in vec2 aLocal;
uniform vec2 uViewport;
out vec2 vLocal;
void main() {
    vLocal = aLocal;
    gl_Position = vec4(aPos.x / uViewport.x * 2.0 - aPos.w, aPos.w - aPos.y / uViewport.y * 2.0, 0.0, aPos.w);
}`;

const SURFACE_FRAGMENT = `#version 300 es
precision highp float;
in vec2 vLocal;
uniform vec2 uViewport;
uniform vec4 uClipRect;
uniform vec3 uPlanes[${MAX_PLANES}];
uniform int uPlaneCount;
uniform vec2 uHalf;
uniform int uShape;
uniform vec4 uCorners;
uniform vec2 uShapeParams; // x = chamfer, y = tan(slant)
uniform vec4 uFillAxis; // sx, sy, ex, ey
uniform vec4 uFillStart;
uniform vec4 uFillEnd;
uniform vec4 uOutlineColor;
uniform float uOutlineWidth;
uniform vec4 uRimColor;
uniform vec2 uRimParams; // x = width, y = fadeFraction
uniform vec4 uGlossColor;
uniform vec2 uGlossParams; // x = heightFrac, y = sideInset
uniform int uPatternKind;
uniform vec4 uPatternColor;
uniform vec4 uPatternParams; // spacing, radius, fadeFrom, fadeTo
uniform vec4 uShadowColor;
uniform vec3 uShadowParams; // ox, oy, blur
out vec4 outColor;

float sdRoundBox(vec2 p, vec2 b, vec4 r) {
    vec2 rr = (p.x > 0.0) ? vec2(r.y, r.z) : vec2(r.x, r.w);
    float rad = (p.y > 0.0) ? rr.y : rr.x;
    rad = min(rad, min(b.x, b.y));
    vec2 q = abs(p) - b + rad;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - rad;
}

float sdChamferBox(vec2 p, vec2 b, float c) {
    c = clamp(c, 0.0, min(b.x, b.y));
    vec2 q = abs(p) - b;
    float dBox = max(q.x, q.y);
    float dDiag = (q.x + q.y + c) * 0.70710678;
    return max(dBox, dDiag);
}

float sdSlantBox(vec2 p, vec2 b, float tanSlant) {
    float skew = clamp(tanSlant * (b.y * 2.0), -b.x * 0.9, b.x * 0.9);
    float shiftedX = p.x + (p.y / max(b.y, 1.0)) * (skew * 0.5);
    float halfW = max(1.0, b.x - abs(skew) * 0.5);
    float dx = (abs(shiftedX) - halfW) / sqrt(1.0 + (skew / max(b.y * 2.0, 1.0)) * (skew / max(b.y * 2.0, 1.0)));
    float dy = abs(p.y) - b.y;
    return max(dx, dy);
}

float sdSurface(vec2 p, vec2 b) {
    if (uShape == 1) {
        float r = min(b.x, b.y);
        return sdRoundBox(p, b, vec4(r));
    }
    if (uShape == 2) {
        return sdChamferBox(p, b, uShapeParams.x);
    }
    if (uShape == 3) {
        return sdSlantBox(p, b, uShapeParams.y);
    }
    return sdRoundBox(p, b, uCorners);
}

float aaCov(float d) {
    float w = max(fwidth(d), 1e-4);
    return clamp(0.5 - d / w, 0.0, 1.0);
}

vec4 over(vec4 top, vec4 bot) {
    return top + bot * (1.0 - top.a);
}

void main() {
    vec2 device = vec2(gl_FragCoord.x, uViewport.y - gl_FragCoord.y);
    if (device.x < uClipRect.x || device.y < uClipRect.y || device.x >= uClipRect.z || device.y >= uClipRect.w) {
        discard;
    }
    float clip = 1.0;
    for (int i = 0; i < ${MAX_PLANES}; i++) {
        if (i >= uPlaneCount) break;
        clip *= clamp(dot(uPlanes[i], vec3(device, 1.0)) + 0.5, 0.0, 1.0);
    }
    if (clip <= 0.0) discard;

    vec4 acc = vec4(0.0);

    // 1. Analytic drop shadow
    if (uShadowColor.a > 0.0) {
        float ds = sdSurface(vLocal - uShadowParams.xy, uHalf);
        float sigma = max(uShadowParams.z * 0.55, 0.5);
        float t = clamp((ds / (sigma * 1.41421356)) * 1.12837917, -4.0, 4.0);
        float sa = uShadowColor.a * (0.5 * (1.0 - tanh(t)));
        acc = vec4(uShadowColor.rgb * sa, sa);
    }

    float dOuter = sdSurface(vLocal, uHalf);
    float outerCov = aaCov(dOuter);
    if (outerCov > 0.0) {
        float ow = max(0.0, uOutlineWidth);
        float dInner = dOuter + ow;
        float innerCov = (ow > 0.0 && uOutlineColor.a > 0.0) ? aaCov(dInner) : outerCov;

        // 2. Outline shell
        if (ow > 0.0 && uOutlineColor.a > 0.0) {
            float oa = uOutlineColor.a * outerCov;
            acc = over(vec4(uOutlineColor.rgb * oa, oa), acc);
        }

        // 3. Body fill (linear gradient)
        vec2 uv = clamp((vLocal + uHalf) / max(uHalf * 2.0, vec2(1.0)), 0.0, 1.0);
        vec2 axis = uFillAxis.zw - uFillAxis.xy;
        float lenSq = dot(axis, axis);
        float gt = lenSq > 1e-6 ? clamp(dot(uv - uFillAxis.xy, axis) / lenSq, 0.0, 1.0) : 0.0;
        vec4 fillCol = mix(uFillStart, uFillEnd, gt);
        float fa = fillCol.a * innerCov;
        acc = over(vec4(fillCol.rgb * fa, fa), acc);

        // 4. Procedural pattern (halftone dots or micro-grain)
        if (uPatternKind == 1 && uPatternColor.a > 0.0 && innerCov > 0.0) {
            float sp = max(3.0, uPatternParams.x);
            vec2 pos = vLocal + uHalf;
            float row = floor(pos.y / sp);
            vec2 cell = vec2(mod(pos.x + mod(row, 2.0) * (sp * 0.5), sp) - sp * 0.5, mod(pos.y, sp) - sp * 0.5);
            float fadeSpan = uPatternParams.w - uPatternParams.z;
            float fac = abs(fadeSpan) < 1e-4 ? 1.0 : clamp((uv.y - uPatternParams.z) / fadeSpan, 0.0, 1.0);
            float rad = uPatternParams.y * fac;
            if (rad > 0.2) {
                float dDot = length(cell) - rad;
                float da = uPatternColor.a * aaCov(dDot) * innerCov;
                acc = over(vec4(uPatternColor.rgb * da, da), acc);
            }
        } else if (uPatternKind == 2 && uPatternColor.a > 0.0 && innerCov > 0.0) {
            vec2 cell = floor((vLocal + uHalf) * 0.5);
            float n = fract(sin(dot(cell, vec2(12.9898, 78.233))) * 43758.5453);
            if (n > 0.72) {
                float ga = uPatternColor.a * innerCov;
                acc = over(vec4(uPatternColor.rgb * ga, ga), acc);
            }
        }

        // 5. Specular gloss pill
        if (uGlossColor.a > 0.0 && uGlossParams.x > 0.0 && innerCov > 0.0) {
            vec2 innerHalf = max(vec2(1.0), uHalf - ow);
            float insetX = (innerHalf.y * 2.0) * clamp(uGlossParams.y, 0.0, 0.45);
            float gh = innerHalf.y * clamp(uGlossParams.x, 0.05, 0.85);
            float gw = innerHalf.x - insetX;
            if (gw > 1.0 && gh > 0.5) {
                vec2 gCenter = vec2(0.0, -innerHalf.y + 1.5 + gh);
                float dg = sdRoundBox(vLocal - gCenter, vec2(gw, gh), vec4(gh));
                float gFade = clamp((vLocal.y - (gCenter.y - gh)) / max(gh * 2.0, 1.0), 0.0, 1.0);
                float ga = uGlossColor.a * mix(1.0, 0.15, gFade) * aaCov(dg) * innerCov;
                acc = over(vec4(uGlossColor.rgb * ga, ga), acc);
            }
        }

        // 6. Inner rim highlight
        if (uRimColor.a > 0.0 && uRimParams.x > 0.0 && innerCov > 0.0) {
            float rimMask = innerCov * (1.0 - aaCov(dInner + uRimParams.x));
            float rimV = uRimParams.y >= 0.99 ? 1.0 : clamp(1.0 - uv.y / max(uRimParams.y, 0.05), 0.0, 1.0);
            float ra = uRimColor.a * rimMask * rimV;
            acc = over(vec4(uRimColor.rgb * ra, ra), acc);
        }
    }

    outColor = acc * clip;
}`;

// Applies b first, then a: points go through b, then a. Matrices are [a, b, c, d, e, f] as Canvas 2D uses them.
function multiply(a, b) {
    return [
        a[0] * b[0] + a[2] * b[1],
        a[1] * b[0] + a[3] * b[1],
        a[0] * b[2] + a[2] * b[3],
        a[1] * b[2] + a[3] * b[3],
        a[0] * b[4] + a[2] * b[5] + a[4],
        a[1] * b[4] + a[3] * b[5] + a[5]
    ];
}

function apply(m, x, y) {
    return [m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5]];
}

// The smallest stretch of a matrix, in device pixels per logical unit (used for the anti-aliasing margin).
function minScale(m) {
    return Math.max(1e-3, Math.min(Math.hypot(m[0], m[1]), Math.hypot(m[2], m[3])));
}

function maxScale(m) {
    return Math.max(Math.hypot(m[0], m[1]), Math.hypot(m[2], m[3]));
}

function compile(gl, vertexSource, fragmentSource) {
    const shader = (type, source) => {
        const s = gl.createShader(type);
        gl.shaderSource(s, source);
        gl.compileShader(s);
        if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) {
            throw new Error(`ScratchGround WebGL: ${gl.getShaderInfoLog(s)}`);
        }
        return s;
    };
    const program = gl.createProgram();
    gl.attachShader(program, shader(gl.VERTEX_SHADER, vertexSource));
    gl.attachShader(program, shader(gl.FRAGMENT_SHADER, fragmentSource));
    gl.linkProgram(program);
    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
        throw new Error(`ScratchGround WebGL: ${gl.getProgramInfoLog(program)}`);
    }
    return program;
}

// Returns a renderer for the canvas, or null when the browser has no WebGL 2 (the caller then uses Canvas 2D).
export function createRenderer(canvas, onRestored) {
    const options = { alpha: true, antialias: true, premultipliedAlpha: true, stencil: true, depth: false };
    const gl = canvas.getContext("webgl2", options);
    if (!gl) {
        return null;
    }
    const renderer = new WebGLRenderer(canvas, gl);
    canvas.addEventListener("webglcontextlost", e => {
        e.preventDefault();
        renderer.lost = true;
    });
    canvas.addEventListener("webglcontextrestored", () => {
        renderer.restore();
        onRestored();
    });
    return renderer;
}

class WebGLRenderer {
    constructor(canvas, gl) {
        this.canvas = canvas;
        this.gl = gl;
        this.lost = false;
        this.images = new Map(); // id -> { width, height, pixels, texture }
        this.vertices = new Float32Array(FLOATS_PER_VERTEX * 4 * 1024);
        this.indices = new Uint32Array(6 * 1024);
        this.vertexCount = 0;
        this.indexCount = 0;
        this.batchTexture = null;
        this.stencilVertices = new Float32Array(4 * 3 * 1024);
        this.textMeasure = new OffscreenCanvas(1, 1).getContext("2d");
        this.textScratch = new OffscreenCanvas(64, 64);
        this.textScratchContext = this.textScratch.getContext("2d");
        this.fontMetricsCache = new Map();
        this.stats = { frames: 0, drawMs: 0, lastMs: 0, quads: 0, flushes: 0, atlasResets: 0 };
        this.setup();
    }

    setup() {
        const gl = this.gl;
        this.quadProgram = compile(gl, QUAD_VERTEX, QUAD_FRAGMENT);
        this.stencilProgram = compile(gl, STENCIL_VERTEX, STENCIL_FRAGMENT);
        this.surfaceProgram = compile(gl, SURFACE_VERTEX, SURFACE_FRAGMENT);
        const q = this.quadProgram;
        const s = this.surfaceProgram;
        this.u = {
            viewport: gl.getUniformLocation(q, "uViewport"),
            texture: gl.getUniformLocation(q, "uTexture"),
            clipRect: gl.getUniformLocation(q, "uClipRect"),
            planes: gl.getUniformLocation(q, "uPlanes"),
            planeCount: gl.getUniformLocation(q, "uPlaneCount"),
            stencilViewport: gl.getUniformLocation(this.stencilProgram, "uViewport")
        };
        this.su = {
            viewport: gl.getUniformLocation(s, "uViewport"),
            clipRect: gl.getUniformLocation(s, "uClipRect"),
            planes: gl.getUniformLocation(s, "uPlanes"),
            planeCount: gl.getUniformLocation(s, "uPlaneCount"),
            half: gl.getUniformLocation(s, "uHalf"),
            shape: gl.getUniformLocation(s, "uShape"),
            corners: gl.getUniformLocation(s, "uCorners"),
            shapeParams: gl.getUniformLocation(s, "uShapeParams"),
            fillAxis: gl.getUniformLocation(s, "uFillAxis"),
            fillStart: gl.getUniformLocation(s, "uFillStart"),
            fillEnd: gl.getUniformLocation(s, "uFillEnd"),
            outlineColor: gl.getUniformLocation(s, "uOutlineColor"),
            outlineWidth: gl.getUniformLocation(s, "uOutlineWidth"),
            rimColor: gl.getUniformLocation(s, "uRimColor"),
            rimParams: gl.getUniformLocation(s, "uRimParams"),
            glossColor: gl.getUniformLocation(s, "uGlossColor"),
            glossParams: gl.getUniformLocation(s, "uGlossParams"),
            patternKind: gl.getUniformLocation(s, "uPatternKind"),
            patternColor: gl.getUniformLocation(s, "uPatternColor"),
            patternParams: gl.getUniformLocation(s, "uPatternParams"),
            shadowColor: gl.getUniformLocation(s, "uShadowColor"),
            shadowParams: gl.getUniformLocation(s, "uShadowParams")
        };

        this.quadVao = gl.createVertexArray();
        gl.bindVertexArray(this.quadVao);
        this.quadBuffer = gl.createBuffer();
        gl.bindBuffer(gl.ARRAY_BUFFER, this.quadBuffer);
        const stride = FLOATS_PER_VERTEX * 4;
        const attribute = (name, size, offset) => {
            const location = gl.getAttribLocation(q, name);
            if (location >= 0) {
                gl.enableVertexAttribArray(location);
                gl.vertexAttribPointer(location, size, gl.FLOAT, false, stride, offset * 4);
            }
        };
        attribute("aPos", 4, 0);
        attribute("aLocal", 2, 4);
        attribute("aHalf", 2, 6);
        attribute("aShape", 4, 8);
        attribute("aUv", 2, 12);
        attribute("aColor", 4, 14);
        this.indexBuffer = gl.createBuffer();
        gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.indexBuffer);

        this.stencilVao = gl.createVertexArray();
        gl.bindVertexArray(this.stencilVao);
        this.stencilBuffer = gl.createBuffer();
        gl.bindBuffer(gl.ARRAY_BUFFER, this.stencilBuffer);
        const position = gl.getAttribLocation(this.stencilProgram, "aPos");
        gl.enableVertexAttribArray(position);
        gl.vertexAttribPointer(position, 4, gl.FLOAT, false, 16, 0);

        this.surfaceVao = gl.createVertexArray();
        gl.bindVertexArray(this.surfaceVao);
        this.surfaceBuffer = gl.createBuffer();
        gl.bindBuffer(gl.ARRAY_BUFFER, this.surfaceBuffer);
        this.surfaceVerts = new Float32Array(24);
        const sPos = gl.getAttribLocation(this.surfaceProgram, "aPos");
        const sLocal = gl.getAttribLocation(this.surfaceProgram, "aLocal");
        gl.enableVertexAttribArray(sPos);
        gl.vertexAttribPointer(sPos, 4, gl.FLOAT, false, 24, 0);
        gl.enableVertexAttribArray(sLocal);
        gl.vertexAttribPointer(sLocal, 2, gl.FLOAT, false, 24, 16);
        gl.bindVertexArray(null);

        // A 1x1 white texture stands in when a batch has no texture.
        this.whiteTexture = this.makeTexture(1, 1, new Uint8Array([255, 255, 255, 255]));
        this.atlasTexture = this.makeTexture(ATLAS_SIZE, ATLAS_SIZE, null);
        this.resetAtlas();
        for (const image of this.images.values()) {
            image.texture = this.makeTexture(image.width, image.height, image.pixels);
        }
    }

    restore() {
        this.lost = false;
        this.setup();
    }

    makeTexture(width, height, pixels) {
        const gl = this.gl;
        const texture = gl.createTexture();
        gl.bindTexture(gl.TEXTURE_2D, texture);
        gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true);
        gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, width, height, 0, gl.RGBA, gl.UNSIGNED_BYTE, pixels);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
        gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
        return texture;
    }

    uploadImage(imageId, width, height, pixels) {
        const old = this.images.get(imageId);
        if (old?.texture && !this.lost) {
            this.gl.deleteTexture(old.texture);
        }
        const copy = new Uint8Array(pixels);
        this.images.set(imageId, {
            width, height, pixels: copy, texture: this.lost ? null : this.makeTexture(width, height, copy)
        });
    }

    releaseImage(imageId) {
        const image = this.images.get(imageId);
        if (image?.texture && !this.lost) {
            this.gl.deleteTexture(image.texture);
        }
        this.images.delete(imageId);
    }

    dispose() {
        const gl = this.gl;
        if (!this.lost) {
            for (const image of this.images.values()) {
                gl.deleteTexture(image.texture);
            }
            gl.deleteTexture(this.atlasTexture);
            gl.deleteTexture(this.whiteTexture);
        }
        this.images.clear();
        gl.getExtension("WEBGL_lose_context")?.loseContext();
    }

    // ---- Frame ----

    draw(ops, strings, dpr, clearRgba) {
        if (this.lost) {
            return;
        }
        const started = performance.now();
        const gl = this.gl;
        const width = this.canvas.width, height = this.canvas.height;
        this.viewport = [width, height];
        gl.viewport(0, 0, width, height);
        gl.disable(gl.DEPTH_TEST);
        gl.disable(gl.CULL_FACE);
        gl.disable(gl.STENCIL_TEST);
        gl.enable(gl.BLEND);
        gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
        gl.colorMask(true, true, true, true);
        gl.stencilMask(0xff);
        if (clearRgba && clearRgba.length === 4 && clearRgba[3] > 0) {
            const a = clearRgba[3];
            gl.clearColor(clearRgba[0] * a, clearRgba[1] * a, clearRgba[2] * a, a);
        } else {
            gl.clearColor(0, 0, 0, 0);
        }
        gl.clearStencil(0);
        gl.clear(gl.COLOR_BUFFER_BIT | gl.STENCIL_BUFFER_BIT);

        this.matrix = [dpr, 0, 0, dpr, 0, 0];
        this.clipRect = [0, 0, width, height];
        this.planes = [];
        this.stack = [];
        this.vertexCount = 0;
        this.indexCount = 0;
        this.batchTexture = null;
        this.uniformsDirty = true;
        this.frameQuads = 0;
        this.frameFlushes = 0;

        let i = 0;
        while (i < ops.length) {
            switch (ops[i]) {
                case OP_FILL_ROUND_RECT:
                    this.roundRect(ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4], ops[i + 5], color(ops, i + 6));
                    i += 10;
                    break;
                case OP_ROUND_BORDER:
                    this.roundBorder(ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4], ops[i + 5], ops[i + 6],
                        color(ops, i + 7));
                    i += 11;
                    break;
                case OP_LINE:
                    this.line(ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4], ops[i + 5], color(ops, i + 6));
                    i += 10;
                    break;
                case OP_ELLIPSE: {
                    const x = ops[i + 1], y = ops[i + 2], w = ops[i + 3], h = ops[i + 4];
                    if (ops[i + 5]) {
                        this.ellipse(x, y, w, h, color(ops, i + 6), 0, false);
                    }
                    if (ops[i + 10] && ops[i + 15] > 0) {
                        this.ellipse(x, y, w, h, color(ops, i + 11), ops[i + 15], true);
                    }
                    i += 16;
                    break;
                }
                case OP_PATH:
                    this.path(strings[ops[i + 1]], ops[i + 2] ? "nonzero" : "evenodd",
                        ops[i + 3] ? color(ops, i + 4) : null, ops[i + 8] ? color(ops, i + 9) : null, ops[i + 13]);
                    i += 14;
                    break;
                case OP_PUSH_CLIP:
                    this.pushClip(ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4]);
                    i += 5;
                    break;
                case OP_PUSH_ROUNDED_CLIP:
                    this.pushClip(ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4]);
                    i += 9;
                    break;
                case OP_LINEAR_GRADIENT_RECT: {
                    const x = ops[i + 1], y = ops[i + 2], w = ops[i + 3], h = ops[i + 4];
                    const r = Math.max(ops[i + 5], ops[i + 6], ops[i + 7], ops[i + 8]);
                    this.gradientQuad(x, y, w, h, KIND_ROUND_RECT, r, 0, ops, i + 9);
                    i += 22;
                    break;
                }
                case OP_GRADIENT_BORDER: {
                    const x = ops[i + 1], y = ops[i + 2], w = ops[i + 3], h = ops[i + 4];
                    const r = Math.max(ops[i + 5], ops[i + 6], ops[i + 7], ops[i + 8]);
                    this.gradientQuad(x, y, w, h, KIND_ROUND_BORDER, r, ops[i + 9], ops, i + 10);
                    i += 23;
                    break;
                }
                case OP_BOX_SHADOW: {
                    const x = ops[i + 1], y = ops[i + 2], w = ops[i + 3], h = ops[i + 4];
                    const r = Math.max(ops[i + 5], ops[i + 6], ops[i + 7], ops[i + 8]);
                    const ox = ops[i + 9], oy = ops[i + 10], blur = Math.max(0, ops[i + 11]), spread = ops[i + 12];
                    const sw = Math.max(0, w + spread * 2), sh = Math.max(0, h + spread * 2);
                    if (sw > 0 && sh > 0) {
                        const pad = blur * 2.2 + 2;
                        this.useTexture(null);
                        this.quad(x + ox + w / 2, y + oy + h / 2, sw / 2, sh / 2, pad, pad,
                            KIND_SHADOW, Math.max(0, r + spread), Math.max(0.5, blur * 0.55), color(ops, i + 13));
                    }
                    i += 17;
                    break;
                }
                case OP_POP_CLIP:
                case OP_POP_TRANSFORM:
                    this.pop();
                    i += 1;
                    break;
                case OP_PUSH_TRANSFORM:
                    this.stack.push(this.save());
                    this.matrix = multiply(this.matrix,
                        [ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4], ops[i + 5], ops[i + 6]]);
                    i += 7;
                    break;
                case OP_IMAGE: {
                    const image = this.images.get(ops[i + 5]);
                    if (image?.texture) {
                        this.image(ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4], image.texture);
                    }
                    i += 6;
                    break;
                }
                case OP_TEXT: {
                    const x = ops[i + 1], baseline = ops[i + 2];
                    const c = color(ops, i + 5);
                    this.text(strings[ops[i + 3]], strings[ops[i + 4]], x, baseline, c);
                    const flags = ops[i + 9];
                    if (flags) {
                        const width = ops[i + 10];
                        const size = ops[i + 11];
                        const thickness = Math.max(1, size / 14);
                        if (flags & 1) {
                            this.box(x, baseline + size * 0.12, width, thickness, c);
                        }
                        if (flags & 2) {
                            this.box(x, baseline - size * 0.3, width, thickness, c);
                        }
                    }
                    i += 12;
                    break;
                }
                case OP_FILL_RECT:
                    this.box(ops[i + 1], ops[i + 2], ops[i + 3], ops[i + 4], color(ops, i + 5));
                    i += 9;
                    break;
                case OP_SURFACE:
                    this.drawSurface(ops, i);
                    i += 58;
                    break;
                default:
                    throw new Error(`ScratchGround WebGL: unknown draw op ${ops[i]} at ${i}.`);
            }
        }
        this.flush();
        const elapsed = performance.now() - started;
        this.stats.frames++;
        this.stats.drawMs += elapsed;
        this.stats.lastMs = elapsed;
        this.stats.quads = this.frameQuads;
        this.stats.flushes = this.frameFlushes;
    }

    save() {
        return { matrix: this.matrix, clipRect: this.clipRect, planes: this.planes };
    }

    pop() {
        const state = this.stack.pop();
        if (!state) {
            return;
        }
        if (state.clipRect !== this.clipRect || state.planes !== this.planes) {
            this.flush();
            this.uniformsDirty = true;
        }
        this.matrix = state.matrix;
        this.clipRect = state.clipRect;
        this.planes = state.planes;
    }

    pushClip(x, y, w, h) {
        this.stack.push(this.save());
        this.flush();
        this.uniformsDirty = true;
        const m = this.matrix;
        const p0 = apply(m, x, y), p1 = apply(m, x + w, y), p2 = apply(m, x + w, y + h), p3 = apply(m, x, y + h);
        if (m[1] === 0 && m[2] === 0) {
            // Upright: narrow the clip rectangle.
            const left = Math.min(p0[0], p2[0]), right = Math.max(p0[0], p2[0]);
            const top = Math.min(p0[1], p2[1]), bottom = Math.max(p0[1], p2[1]);
            const r = this.clipRect;
            this.clipRect = [Math.max(r[0], left), Math.max(r[1], top), Math.min(r[2], right), Math.min(r[3], bottom)];
            return;
        }
        // Turned or skewed: four half-planes facing inwards, each scaled so it measures pixels.
        const corners = [p0, p1, p2, p3];
        const area = (p1[0] - p0[0]) * (p3[1] - p0[1]) - (p1[1] - p0[1]) * (p3[0] - p0[0]);
        const sign = area >= 0 ? 1 : -1;
        if (this.planes.length + 4 > MAX_PLANES) {
            // Too many turned clips at once: keep the upright box around this one instead.
            const xs = corners.map(p => p[0]), ys = corners.map(p => p[1]);
            const r = this.clipRect;
            this.clipRect = [Math.max(r[0], Math.min(...xs)), Math.max(r[1], Math.min(...ys)),
                Math.min(r[2], Math.max(...xs)), Math.min(r[3], Math.max(...ys))];
            return;
        }
        const planes = [...this.planes];
        for (let k = 0; k < 4; k++) {
            const a = corners[k], b = corners[(k + 1) % 4];
            let nx = -(b[1] - a[1]) * sign, ny = (b[0] - a[0]) * sign;
            const length = Math.hypot(nx, ny);
            if (length < 1e-6) {
                continue;
            }
            nx /= length;
            ny /= length;
            planes.push([nx, ny, -(nx * a[0] + ny * a[1])]);
        }
        this.planes = planes;
    }

    // ---- Quads ----

    // Makes room for more vertices and indices in the batch, drawing what is there when the batch is full.
    reserve(vertexCount, indexCount) {
        if (this.vertexCount + vertexCount > MAX_VERTICES) {
            const texture = this.batchTexture;
            this.flush();
            this.batchTexture = texture;
        }
        const neededVertices = (this.vertexCount + vertexCount) * FLOATS_PER_VERTEX;
        if (this.vertices.length < neededVertices) {
            const grown = new Float32Array(Math.max(this.vertices.length * 2, neededVertices));
            grown.set(this.vertices.subarray(0, this.vertexCount * FLOATS_PER_VERTEX));
            this.vertices = grown;
        }
        if (this.indices.length < this.indexCount + indexCount) {
            const grown = new Uint32Array(Math.max(this.indices.length * 2, this.indexCount + indexCount));
            grown.set(this.indices.subarray(0, this.indexCount));
            this.indices = grown;
        }
        return this.vertexCount;
    }

    // Writes one vertex: a logical point (x, y) mapped through the current matrix, and what the shader needs.
    vertex(x, y, lx, ly, hx, hy, kind, radius, width, u, v, color) {
        const m = this.matrix;
        const f = this.vertices;
        const o = this.vertexCount * FLOATS_PER_VERTEX;
        const a = color[3];
        f[o] = m[0] * x + m[2] * y + m[4];
        f[o + 1] = m[1] * x + m[3] * y + m[5];
        f[o + 2] = 0;
        f[o + 3] = 1;
        f[o + 4] = lx;
        f[o + 5] = ly;
        f[o + 6] = hx;
        f[o + 7] = hy;
        f[o + 8] = radius;
        f[o + 9] = width;
        f[o + 10] = kind;
        f[o + 11] = 0;
        f[o + 12] = u;
        f[o + 13] = v;
        // Premultiplied colour.
        f[o + 14] = color[0] * a;
        f[o + 15] = color[1] * a;
        f[o + 16] = color[2] * a;
        f[o + 17] = a;
        this.vertexCount++;
    }

    // Adds one quad: the corners of a rectangle in the shape's own logical coordinates around its centre (cx, cy),
    // grown by the padding, mapped through the current matrix.
    quad(cx, cy, halfX, halfY, padX, padY, kind, radius, width, color, uv) {
        const base = this.reserve(4, 6);
        const ex = halfX + padX, ey = halfY + padY;
        for (let corner = 0; corner < 4; corner++) {
            const lx = corner === 0 || corner === 3 ? -ex : ex;
            const ly = corner < 2 ? -ey : ey;
            const u = uv ? (corner === 0 || corner === 3 ? uv[0] : uv[2]) : 0;
            const v = uv ? (corner < 2 ? uv[1] : uv[3]) : 0;
            this.vertex(cx + lx, cy + ly, lx, ly, halfX, halfY, kind, radius, width, u, v, color);
        }
        this.indices.set([base, base + 1, base + 2, base, base + 2, base + 3], this.indexCount);
        this.indexCount += 6;
        this.frameQuads++;
    }

    drawSurface(ops, i) {
        const x = ops[i + 1], y = ops[i + 2], w = ops[i + 3], h = ops[i + 4];
        if (w <= 0 || h <= 0) return;
        this.flush();
        const gl = this.gl;
        const su = this.su;
        gl.useProgram(this.surfaceProgram);
        this.program = this.surfaceProgram;
        this.uniformsDirty = true;

        const shOx = ops[i + 51], shOy = ops[i + 52], shBlur = Math.max(0, ops[i + 53]), shA = ops[i + 57];
        const pad = shA > 0 ? shBlur * 2.4 + 2 : 2;
        const padLeft = pad + Math.max(0, -shOx);
        const padRight = pad + Math.max(0, shOx);
        const padTop = pad + Math.max(0, -shOy);
        const padBottom = pad + Math.max(0, shOy);

        const cx = x + w * 0.5, cy = y + h * 0.5;
        const hx = w * 0.5, hy = h * 0.5;
        const x0 = -hx - padLeft, x1 = hx + padRight, y0 = -hy - padTop, y1 = hy + padBottom;
        const m = this.matrix;
        const v = this.surfaceVerts;
        const corners = [[x0, y0], [x1, y0], [x0, y1], [x1, y1]];
        for (let k = 0; k < 4; k++) {
            const lx = corners[k][0], ly = corners[k][1];
            const wx = cx + lx, wy = cy + ly;
            const o = k * 6;
            v[o] = m[0] * wx + m[2] * wy + m[4];
            v[o + 1] = m[1] * wx + m[3] * wy + m[5];
            v[o + 2] = 0;
            v[o + 3] = 1;
            v[o + 4] = lx;
            v[o + 5] = ly;
        }

        gl.uniform2f(su.viewport, this.viewport[0], this.viewport[1]);
        gl.uniform4f(su.clipRect, this.clipRect[0], this.clipRect[1], this.clipRect[2], this.clipRect[3]);
        gl.uniform1i(su.planeCount, this.planes.length);
        if (this.planes.length > 0) {
            const flat = new Float32Array(MAX_PLANES * 3);
            for (let k = 0; k < this.planes.length; k++) {
                flat[k * 3] = this.planes[k][0];
                flat[k * 3 + 1] = this.planes[k][1];
                flat[k * 3 + 2] = this.planes[k][2];
            }
            gl.uniform3fv(su.planes, flat);
        }

        gl.uniform2f(su.half, hx, hy);
        gl.uniform1i(su.shape, ops[i + 5]);
        gl.uniform4f(su.corners, ops[i + 6], ops[i + 7], ops[i + 8], ops[i + 9]);
        gl.uniform2f(su.shapeParams, ops[i + 10], Math.tan(ops[i + 11] * Math.PI / 180));
        const isGrad = ops[i + 12] !== 0;
        gl.uniform4f(su.fillAxis, ops[i + 13], ops[i + 14], ops[i + 15], ops[i + 16]);
        gl.uniform4f(su.fillStart, ops[i + 17], ops[i + 18], ops[i + 19], ops[i + 20]);
        if (isGrad) {
            gl.uniform4f(su.fillEnd, ops[i + 21], ops[i + 22], ops[i + 23], ops[i + 24]);
        } else {
            gl.uniform4f(su.fillEnd, ops[i + 17], ops[i + 18], ops[i + 19], ops[i + 20]);
        }
        gl.uniform4f(su.outlineColor, ops[i + 25], ops[i + 26], ops[i + 27], ops[i + 28]);
        gl.uniform1f(su.outlineWidth, ops[i + 29]);
        gl.uniform4f(su.rimColor, ops[i + 30], ops[i + 31], ops[i + 32], ops[i + 33]);
        gl.uniform2f(su.rimParams, ops[i + 34], ops[i + 35]);
        gl.uniform4f(su.glossColor, ops[i + 36], ops[i + 37], ops[i + 38], ops[i + 39]);
        gl.uniform2f(su.glossParams, ops[i + 40], ops[i + 41]);
        gl.uniform1i(su.patternKind, ops[i + 42]);
        gl.uniform4f(su.patternColor, ops[i + 43], ops[i + 44], ops[i + 45], ops[i + 46]);
        gl.uniform4f(su.patternParams, ops[i + 47], ops[i + 48], ops[i + 49], ops[i + 50]);
        gl.uniform4f(su.shadowColor, ops[i + 54], ops[i + 55], ops[i + 56], shA);
        gl.uniform3f(su.shadowParams, shOx, shOy, shBlur);

        gl.bindVertexArray(this.surfaceVao);
        gl.bindBuffer(gl.ARRAY_BUFFER, this.surfaceBuffer);
        gl.bufferData(gl.ARRAY_BUFFER, v, gl.STREAM_DRAW);
        gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
        this.frameQuads++;
        this.frameFlushes++;
    }

    gradientQuad(x, y, w, h, kind, radius, width, ops, offset) {
        if (w <= 0 || h <= 0) {
            return;
        }
        const isGrad = ops[offset] !== 0;
        const c1 = color(ops, offset + 5);
        const c2 = isGrad ? color(ops, offset + 9) : c1;
        const sx = ops[offset + 1], sy = ops[offset + 2], ex = ops[offset + 3], ey = ops[offset + 4];
        const dx = ex - sx, dy = ey - sy, lenSq = dx * dx + dy * dy;
        const sample = (ux, uy) => {
            if (!isGrad || lenSq < 1e-6) return c1;
            const t = Math.max(0, Math.min(1, ((ux - sx) * dx + (uy - sy) * dy) / lenSq));
            return [c1[0] + (c2[0] - c1[0]) * t, c1[1] + (c2[1] - c1[1]) * t,
                    c1[2] + (c2[2] - c1[2]) * t, c1[3] + (c2[3] - c1[3]) * t];
        };
        const cornerColors = [sample(0, 0), sample(1, 0), sample(1, 1), sample(0, 1)];
        this.useTexture(null);
        const base = this.reserve(4, 6);
        const halfX = w / 2, halfY = h / 2, cx = x + halfX, cy = y + halfY;
        const pad = 1.5;
        const ex_ = halfX + pad, ey_ = halfY + pad;
        for (let corner = 0; corner < 4; corner++) {
            const lx = corner === 0 || corner === 3 ? -ex_ : ex_;
            const ly = corner < 2 ? -ey_ : ey_;
            this.vertex(cx + lx, cy + ly, lx, ly, halfX, halfY, kind, radius, width, 0, 0, cornerColors[corner]);
        }
        this.indices.set([base, base + 1, base + 2, base, base + 2, base + 3], this.indexCount);
        this.indexCount += 6;
        this.frameQuads++;
    }

    // Adds solid triangles (x, y pairs, three points each) in one colour; their edges rely on multisampling.
    triangles(points, color) {
        const count = points.length / 2;
        const base = this.reserve(count, count);
        for (let k = 0; k < count; k++) {
            this.vertex(points[k * 2], points[k * 2 + 1], 0, 0, 0, 0, KIND_SOLID, 0, 0, 0, 0, color);
            this.indices[this.indexCount++] = base + k;
        }
    }

    useTexture(texture) {
        if (this.batchTexture !== texture) {
            if (this.indexCount > 0 && this.batchTexture !== null) {
                this.flush();
            }
            this.batchTexture = texture;
        }
    }

    flush() {
        if (this.indexCount === 0) {
            this.vertexCount = 0;
            return;
        }
        const gl = this.gl;
        gl.useProgram(this.quadProgram);
        gl.bindVertexArray(this.quadVao);
        if (this.uniformsDirty || this.program !== this.quadProgram) {
            gl.uniform2f(this.u.viewport, this.viewport[0], this.viewport[1]);
            gl.uniform1i(this.u.texture, 0);
            const r = this.clipRect;
            gl.uniform4f(this.u.clipRect, r[0], r[1], r[2], r[3]);
            const planes = new Float32Array(MAX_PLANES * 3);
            this.planes.forEach((p, k) => planes.set(p, k * 3));
            gl.uniform3fv(this.u.planes, planes);
            gl.uniform1i(this.u.planeCount, this.planes.length);
            this.uniformsDirty = false;
            this.program = this.quadProgram;
        }
        gl.activeTexture(gl.TEXTURE0);
        gl.bindTexture(gl.TEXTURE_2D, this.batchTexture ?? this.whiteTexture);
        gl.bindBuffer(gl.ARRAY_BUFFER, this.quadBuffer);
        gl.bufferData(gl.ARRAY_BUFFER, this.vertices.subarray(0, this.vertexCount * FLOATS_PER_VERTEX), gl.STREAM_DRAW);
        gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.indexBuffer);
        gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, this.indices.subarray(0, this.indexCount), gl.STREAM_DRAW);
        gl.drawElements(gl.TRIANGLES, this.indexCount, gl.UNSIGNED_INT, 0);
        this.frameFlushes++;
        this.vertexCount = 0;
        this.indexCount = 0;
        this.batchTexture = null;
    }

    pad() {
        return 1.5 / minScale(this.matrix);
    }

    roundRect(x, y, w, h, r, c) {
        if (!(w > 0 && h > 0)) {
            return;
        }
        const radius = Math.max(0, Math.min(r, w / 2, h / 2));
        const p = this.pad();
        this.quad(x + w / 2, y + h / 2, w / 2, h / 2, p, p, KIND_ROUND_RECT, radius, 0, c);
    }

    roundBorder(x, y, w, h, r, width, c) {
        if (!(w > 0 && h > 0 && width > 0)) {
            return;
        }
        const radius = Math.max(0, Math.min(r, w / 2, h / 2));
        const p = this.pad();
        this.quad(x + w / 2, y + h / 2, w / 2, h / 2, p, p, KIND_ROUND_BORDER, radius, width, c);
    }

    box(x, y, w, h, c) {
        if (!(w > 0 && h > 0)) {
            return;
        }
        const p = this.pad();
        this.quad(x + w / 2, y + h / 2, w / 2, h / 2, p, p, KIND_BOX, 0, 0, c);
    }

    ellipse(x, y, w, h, c, strokeWidth, stroke) {
        if (!(w > 0 && h > 0)) {
            return;
        }
        const p = this.pad() + (stroke ? strokeWidth / 2 : 0);
        this.quad(x + w / 2, y + h / 2, w / 2, h / 2, p, p, stroke ? KIND_ELLIPSE_STROKE : KIND_ELLIPSE, 0,
            strokeWidth, c);
    }

    // A straight line with flat ends: a box along the line, drawn through a matrix that turns it into place.
    line(x0, y0, x1, y1, width, c) {
        const length = Math.hypot(x1 - x0, y1 - y0);
        if (!(length > 0 && width > 0)) {
            return;
        }
        const cos = (x1 - x0) / length, sin = (y1 - y0) / length;
        const saved = this.matrix;
        this.matrix = multiply(saved, [cos, sin, -sin, cos, (x0 + x1) / 2, (y0 + y1) / 2]);
        const p = this.pad();
        this.quad(0, 0, length / 2, width / 2, p, p, KIND_BOX, 0, 0, c);
        this.matrix = saved;
    }

    image(x, y, w, h, texture) {
        if (!(w > 0 && h > 0)) {
            return;
        }
        this.useTexture(texture);
        this.quad(x + w / 2, y + h / 2, w / 2, h / 2, 0, 0, KIND_IMAGE, 0, 0, [1, 1, 1, 1], [0, 0, 1, 1]);
    }

    // ---- Text ----

    resetAtlas() {
        this.atlas = new Map();
        this.shelfX = 0;
        this.shelfY = 0;
        this.shelfHeight = 0;
    }

    metrics(font) {
        let m = this.fontMetricsCache.get(font);
        if (!m) {
            const ctx = this.textMeasure;
            ctx.font = font;
            const t = ctx.measureText("Mg");
            m = {
                ascent: t.fontBoundingBoxAscent ?? t.actualBoundingBoxAscent,
                descent: t.fontBoundingBoxDescent ?? t.actualBoundingBoxDescent
            };
            this.fontMetricsCache.set(font, m);
        }
        return m;
    }

    // Finds or rasterizes a string at a scale. The atlas holds white text; the quad's colour tints it.
    glyphRun(font, content, scale) {
        const key = `${scale}\u0001${font}\u0001${content}`;
        let entry = this.atlas.get(key);
        if (entry) {
            return entry;
        }
        const m = this.metrics(font);
        const ctx = this.textMeasure;
        ctx.font = font;
        const measured = ctx.measureText(content);
        const left = Math.max(0, measured.actualBoundingBoxLeft ?? 0);
        const right = Math.max(measured.width, measured.actualBoundingBoxRight ?? measured.width);
        const ascent = Math.max(m.ascent, measured.actualBoundingBoxAscent ?? 0);
        const descent = Math.max(m.descent, measured.actualBoundingBoxDescent ?? 0);
        const padding = 2;
        let s = scale;
        let pixelWidth = Math.ceil((left + right) * s) + padding * 2;
        let pixelHeight = Math.ceil((ascent + descent) * s) + padding * 2;
        if (pixelWidth > ATLAS_SIZE || pixelHeight > ATLAS_SIZE) {
            // Too big for the atlas at this scale: rasterize smaller and let the quad stretch it.
            s = s * Math.min((ATLAS_SIZE - padding * 2) / pixelWidth, (ATLAS_SIZE - padding * 2) / pixelHeight);
            pixelWidth = Math.min(ATLAS_SIZE, Math.ceil((left + right) * s) + padding * 2);
            pixelHeight = Math.min(ATLAS_SIZE, Math.ceil((ascent + descent) * s) + padding * 2);
        }
        if (this.shelfX + pixelWidth > ATLAS_SIZE) {
            this.shelfX = 0;
            this.shelfY += this.shelfHeight;
            this.shelfHeight = 0;
        }
        if (this.shelfY + pixelHeight > ATLAS_SIZE) {
            // Full: start again. Quads already batched use the old contents, so draw them first.
            this.flush();
            this.resetAtlas();
            this.stats.atlasResets++;
        }
        // The scratch canvas is sized to the entry, so uploading the whole canvas fills exactly its slot, with no
        // read back to the CPU.
        const scratch = this.textScratch;
        scratch.width = pixelWidth;
        scratch.height = pixelHeight;
        const tc = this.textScratchContext;
        tc.setTransform(s, 0, 0, s, padding + left * s, padding + ascent * s);
        tc.font = font;
        tc.fillStyle = "#fff";
        tc.textBaseline = "alphabetic";
        tc.fillText(content, 0, 0);
        const gl = this.gl;
        gl.bindTexture(gl.TEXTURE_2D, this.atlasTexture);
        gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, true);
        gl.texSubImage2D(gl.TEXTURE_2D, 0, this.shelfX, this.shelfY, gl.RGBA, gl.UNSIGNED_BYTE, scratch);
        entry = {
            u0: this.shelfX / ATLAS_SIZE, v0: this.shelfY / ATLAS_SIZE,
            u1: (this.shelfX + pixelWidth) / ATLAS_SIZE, v1: (this.shelfY + pixelHeight) / ATLAS_SIZE,
            // Where the bitmap sits relative to the pen position, in logical units.
            offsetX: -(padding / s + left), offsetY: -(padding / s + ascent),
            width: pixelWidth / s, height: pixelHeight / s
        };
        this.atlas.set(key, entry);
        this.shelfX += pixelWidth;
        this.shelfHeight = Math.max(this.shelfHeight, pixelHeight);
        return entry;
    }

    text(font, content, x, baseline, c) {
        if (!content) {
            return;
        }
        // Rasterize at the pixels this text covers, in quarter steps so a running animation reuses entries.
        const scale = Math.min(8, Math.max(0.5, Math.ceil(maxScale(this.matrix) * 4) / 4));
        const entry = this.glyphRun(font, content, scale);
        this.useTexture(this.atlasTexture);
        const w = entry.width, h = entry.height;
        let left = x + entry.offsetX, top = baseline + entry.offsetY;
        const m = this.matrix;
        if (m[1] === 0 && m[2] === 0 && Math.abs(m[0] - scale) < 1e-3 && Math.abs(m[3] - scale) < 1e-3) {
            // Upright at the scale it was rasterized at: land on whole pixels, so the atlas copies 1:1 and stays sharp.
            const deviceX = m[0] * left + m[4], deviceY = m[3] * top + m[5];
            left += (Math.round(deviceX) - deviceX) / scale;
            top += (Math.round(deviceY) - deviceY) / scale;
        }
        this.quad(left + w / 2, top + h / 2, w / 2, h / 2, 0, 0, KIND_TEXT, 0, 0, c,
            [entry.u0, entry.v0, entry.u1, entry.v1]);
    }

    // ---- Paths ----

    path(data, fillRule, fill, stroke, strokeWidth) {
        const figures = parsePath(data, 0.25 / maxScale(this.matrix));
        if (figures.length === 0) {
            return;
        }
        if (fill) {
            const triangles = [];
            for (const figure of figures) {
                const points = figure.points;
                for (let k = 2; k < points.length / 2; k++) {
                    triangles.push(points[0], points[1], points[(k - 1) * 2], points[(k - 1) * 2 + 1],
                        points[k * 2], points[k * 2 + 1]);
                }
            }
            if (figures.length === 1 && isConvex(figures[0].points)) {
                // One convex outline: its fan covers each point once, so it joins the batch with no stencil.
                this.triangles(triangles, fill);
            } else {
                this.stencilAndCover(triangles, fillRule, fill);
            }
        }
        if (stroke && strokeWidth > 0) {
            const triangles = strokeTriangles(figures, strokeWidth / 2);
            if (stroke[3] >= 1) {
                // Opaque: drawing the overlaps twice looks the same, so the stroke joins the batch.
                this.triangles(triangles, stroke);
            } else {
                this.stencilAndCover(triangles, "stroke", stroke);
            }
        }
    }

    // Marks the triangles in the stencil buffer, then draws one quad over their bounds where the stencil is set,
    // clearing it again.
    stencilAndCover(triangles, rule, c) {
        if (triangles.length < 6) {
            return;
        }
        this.flush();
        const gl = this.gl;
        const m = this.matrix;
        const count = triangles.length / 2;
        if (this.stencilVertices.length < count * 4) {
            this.stencilVertices = new Float32Array(count * 4 * 2);
        }
        const v = this.stencilVertices;
        for (let k = 0; k < count; k++) {
            const x = triangles[k * 2], y = triangles[k * 2 + 1];
            v[k * 4] = m[0] * x + m[2] * y + m[4];
            v[k * 4 + 1] = m[1] * x + m[3] * y + m[5];
            v[k * 4 + 2] = 0;
            v[k * 4 + 3] = 1;
        }
        gl.useProgram(this.stencilProgram);
        this.program = this.stencilProgram;
        this.uniformsDirty = true;
        gl.uniform2f(this.u.stencilViewport, this.viewport[0], this.viewport[1]);
        gl.bindVertexArray(this.stencilVao);
        gl.bindBuffer(gl.ARRAY_BUFFER, this.stencilBuffer);
        gl.bufferData(gl.ARRAY_BUFFER, v.subarray(0, count * 4), gl.STREAM_DRAW);
        gl.enable(gl.STENCIL_TEST);
        gl.colorMask(false, false, false, false);
        gl.stencilFunc(gl.ALWAYS, 0, 0xff);
        if (rule === "nonzero") {
            gl.stencilOpSeparate(gl.FRONT, gl.KEEP, gl.KEEP, gl.INCR_WRAP);
            gl.stencilOpSeparate(gl.BACK, gl.KEEP, gl.KEEP, gl.DECR_WRAP);
        } else if (rule === "evenodd") {
            gl.stencilOp(gl.KEEP, gl.KEEP, gl.INVERT);
        } else {
            gl.stencilFunc(gl.ALWAYS, 1, 0xff);
            gl.stencilOp(gl.KEEP, gl.KEEP, gl.REPLACE);
        }
        gl.drawArrays(gl.TRIANGLES, 0, count);
        gl.colorMask(true, true, true, true);

        // Cover: the figures' bounds, drawn where the stencil is set, which clears it.
        let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
        for (let k = 0; k < triangles.length; k += 2) {
            minX = Math.min(minX, triangles[k]);
            maxX = Math.max(maxX, triangles[k]);
            minY = Math.min(minY, triangles[k + 1]);
            maxY = Math.max(maxY, triangles[k + 1]);
        }
        gl.stencilFunc(gl.NOTEQUAL, 0, 0xff);
        gl.stencilOp(gl.ZERO, gl.ZERO, gl.ZERO);
        const p = this.pad();
        this.quad((minX + maxX) / 2, (minY + maxY) / 2, (maxX - minX) / 2, (maxY - minY) / 2, p, p, KIND_SOLID, 0, 0, c);
        this.flush();
        gl.disable(gl.STENCIL_TEST);
    }
}

function color(ops, i) {
    return [ops[i], ops[i + 1], ops[i + 2], ops[i + 3]];
}

// ---- Path data ----

// Reads the SVG path data that BrowserCommandEncoder writes (M, L, Q, C, A and Z with absolute numbers) into
// polygons, flattening curves to within a tolerance in logical units.
export function parsePath(data, tolerance) {
    const tokens = data.match(/[MLQCAZ]|-?(?:\d+\.?\d*|\.\d+)(?:e[-+]?\d+)?/gi) ?? [];
    const figures = [];
    let figure = null;
    let x = 0, y = 0, startX = 0, startY = 0;
    let i = 0;
    const num = () => parseFloat(tokens[i++]);
    const add = (px, py) => {
        figure.points.push(px, py);
        x = px;
        y = py;
    };
    while (i < tokens.length) {
        const command = tokens[i++].toUpperCase();
        switch (command) {
            case "M":
                if (figure && figure.points.length >= 4) {
                    figures.push(figure);
                }
                figure = { points: [], closed: false };
                startX = num();
                startY = num();
                add(startX, startY);
                break;
            case "L":
                add(num(), num());
                break;
            case "Q": {
                const cx = num(), cy = num(), ex = num(), ey = num();
                const x0 = x, y0 = y;
                const steps = curveSteps(Math.hypot(cx - x0, cy - y0) + Math.hypot(ex - cx, ey - cy), tolerance);
                for (let s = 1; s <= steps; s++) {
                    const t = s / steps, u = 1 - t;
                    add(u * u * x0 + 2 * u * t * cx + t * t * ex, u * u * y0 + 2 * u * t * cy + t * t * ey);
                }
                break;
            }
            case "C": {
                const c1x = num(), c1y = num(), c2x = num(), c2y = num(), ex = num(), ey = num();
                const x0 = x, y0 = y;
                const steps = curveSteps(Math.hypot(c1x - x0, c1y - y0) + Math.hypot(c2x - c1x, c2y - c1y) +
                    Math.hypot(ex - c2x, ey - c2y), tolerance);
                for (let s = 1; s <= steps; s++) {
                    const t = s / steps, u = 1 - t;
                    add(u * u * u * x0 + 3 * u * u * t * c1x + 3 * u * t * t * c2x + t * t * t * ex,
                        u * u * u * y0 + 3 * u * u * t * c1y + 3 * u * t * t * c2y + t * t * t * ey);
                }
                break;
            }
            case "A": {
                const rx = num(), ry = num(), rotation = num(), large = num(), sweep = num(), ex = num(), ey = num();
                for (const [px, py] of arcPoints(x, y, rx, ry, rotation, large !== 0, sweep !== 0, ex, ey, tolerance)) {
                    add(px, py);
                }
                break;
            }
            case "Z":
                if (figure) {
                    figure.closed = true;
                    x = startX;
                    y = startY;
                }
                break;
            default:
                // A number where a command was expected: skip it.
                break;
        }
    }
    if (figure && figure.points.length >= 4) {
        figures.push(figure);
    }
    return figures;
}

// Whether a polygon (x, y pairs) turns the same way at every corner, so a fan from its first point covers it once.
function isConvex(points) {
    const n = points.length / 2;
    if (n < 3) {
        return false;
    }
    let sign = 0;
    for (let k = 0; k < n; k++) {
        const ax = points[k * 2], ay = points[k * 2 + 1];
        const bx = points[((k + 1) % n) * 2], by = points[((k + 1) % n) * 2 + 1];
        const cx = points[((k + 2) % n) * 2], cy = points[((k + 2) % n) * 2 + 1];
        const cross = (bx - ax) * (cy - by) - (by - ay) * (cx - bx);
        if (Math.abs(cross) < 1e-9) {
            continue;
        }
        const s = cross > 0 ? 1 : -1;
        if (sign === 0) {
            sign = s;
        } else if (s !== sign) {
            return false;
        }
    }
    // A star traced twice round turns one way throughout too; its total turning gives it away.
    let turning = 0;
    for (let k = 0; k < n; k++) {
        const ax = points[k * 2], ay = points[k * 2 + 1];
        const bx = points[((k + 1) % n) * 2], by = points[((k + 1) % n) * 2 + 1];
        const cx = points[((k + 2) % n) * 2], cy = points[((k + 2) % n) * 2 + 1];
        turning += Math.atan2((bx - ax) * (cy - by) - (by - ay) * (cx - bx), (bx - ax) * (cx - bx) + (by - ay) * (cy - by));
    }
    return sign !== 0 && Math.abs(Math.abs(turning) - 2 * Math.PI) < 0.01;
}

function curveSteps(length, tolerance) {
    return Math.max(1, Math.min(64, Math.ceil(Math.sqrt(length / Math.max(tolerance, 1e-3)) / 2)));
}

// SVG's endpoint arc, as the centre form (SVG 1.1 implementation notes, F.6.5), sampled along the ellipse.
function arcPoints(x1, y1, rx, ry, rotationDegrees, large, sweep, x2, y2, tolerance) {
    if (rx === 0 || ry === 0 || (x1 === x2 && y1 === y2)) {
        return [[x2, y2]];
    }
    rx = Math.abs(rx);
    ry = Math.abs(ry);
    const phi = rotationDegrees * Math.PI / 180;
    const cos = Math.cos(phi), sin = Math.sin(phi);
    const dx = (x1 - x2) / 2, dy = (y1 - y2) / 2;
    const x1p = cos * dx + sin * dy, y1p = -sin * dx + cos * dy;
    const lambda = (x1p * x1p) / (rx * rx) + (y1p * y1p) / (ry * ry);
    if (lambda > 1) {
        const s = Math.sqrt(lambda);
        rx *= s;
        ry *= s;
    }
    const numerator = rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p;
    const denominator = rx * rx * y1p * y1p + ry * ry * x1p * x1p;
    let factor = Math.sqrt(Math.max(0, numerator / denominator));
    if (large === sweep) {
        factor = -factor;
    }
    const cxp = factor * rx * y1p / ry, cyp = -factor * ry * x1p / rx;
    const cx = cos * cxp - sin * cyp + (x1 + x2) / 2, cy = sin * cxp + cos * cyp + (y1 + y2) / 2;
    const angle = (ux, uy, vx, vy) => {
        const a = Math.atan2(ux * vy - uy * vx, ux * vx + uy * vy);
        return a;
    };
    const start = angle(1, 0, (x1p - cxp) / rx, (y1p - cyp) / ry);
    let delta = angle((x1p - cxp) / rx, (y1p - cyp) / ry, (-x1p - cxp) / rx, (-y1p - cyp) / ry);
    if (!sweep && delta > 0) {
        delta -= 2 * Math.PI;
    } else if (sweep && delta < 0) {
        delta += 2 * Math.PI;
    }
    const steps = curveSteps(Math.abs(delta) * Math.max(rx, ry) * 2, tolerance);
    const points = [];
    for (let s = 1; s <= steps; s++) {
        const t = start + delta * s / steps;
        const ex = rx * Math.cos(t), ey = ry * Math.sin(t);
        points.push(s === steps ? [x2, y2] : [cos * ex - sin * ey + cx, sin * ex + cos * ey + cy]);
    }
    return points;
}

// Triangles covering a stroke of half-width h along each figure: a quad per segment, and a bevel or miter at each
// joint. Ends are flat, as Canvas 2D and Direct2D draw them by default.
export function strokeTriangles(figures, h) {
    const out = [];
    for (const figure of figures) {
        const p = figure.points;
        let n = p.length / 2;
        // Drop repeated points, and the closing point when it repeats the first.
        const xs = [], ys = [];
        for (let k = 0; k < n; k++) {
            const px = p[k * 2], py = p[k * 2 + 1];
            if (xs.length && Math.abs(px - xs[xs.length - 1]) < 1e-6 && Math.abs(py - ys[ys.length - 1]) < 1e-6) {
                continue;
            }
            xs.push(px);
            ys.push(py);
        }
        if (figure.closed && xs.length > 2 && Math.abs(xs[0] - xs[xs.length - 1]) < 1e-6 &&
            Math.abs(ys[0] - ys[ys.length - 1]) < 1e-6) {
            xs.pop();
            ys.pop();
        }
        n = xs.length;
        if (n < 2) {
            continue;
        }
        const segments = figure.closed ? n : n - 1;
        const normals = [];
        for (let k = 0; k < segments; k++) {
            const ax = xs[k], ay = ys[k], bx = xs[(k + 1) % n], by = ys[(k + 1) % n];
            const length = Math.hypot(bx - ax, by - ay) || 1;
            const nx = -(by - ay) / length * h, ny = (bx - ax) / length * h;
            normals.push([nx, ny]);
            out.push(ax + nx, ay + ny, bx + nx, by + ny, bx - nx, by - ny);
            out.push(ax + nx, ay + ny, bx - nx, by - ny, ax - nx, ay - ny);
        }
        const joints = figure.closed ? segments : segments - 1;
        for (let k = 0; k < joints; k++) {
            const vertex = (k + 1) % n;
            const vx = xs[vertex], vy = ys[vertex];
            const [n0x, n0y] = normals[k];
            const [n1x, n1y] = normals[(k + 1) % segments];
            // Bevel on both sides (only the outer one shows; the inner one lies under the segments).
            out.push(vx, vy, vx + n0x, vy + n0y, vx + n1x, vy + n1y);
            out.push(vx, vy, vx - n0x, vy - n0y, vx - n1x, vy - n1y);
            // Miter tip on the outer side of the turn, while it stays within the limit. The normals are the
            // directions turned a quarter, so a turn towards them (positive cross product) has its outside opposite.
            const cross = n0x * n1y - n0y * n1x;
            const side = cross > 0 ? -1 : 1;
            const mx = n0x + n1x, my = n0y + n1y;
            const mLength = Math.hypot(mx, my);
            if (mLength > 1e-6 && Math.abs(cross) > 1e-9) {
                const cosHalf = mLength / (2 * h);
                const miter = h / Math.max(cosHalf, 1e-6);
                if (miter / h <= MITER_LIMIT) {
                    const tx = mx / mLength * miter, ty = my / mLength * miter;
                    out.push(vx + side * n0x, vy + side * n0y, vx + side * tx, vy + side * ty, vx + side * n1x,
                        vy + side * n1y);
                }
            }
        }
    }
    return out;
}
