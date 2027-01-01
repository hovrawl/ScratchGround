namespace ScratchGround;

/// <summary>The host's one shader pair, compiled when the first view appears. In step with <see cref="MetalQuad"/> and
/// <see cref="MetalQuadKind"/>.</summary>
internal static class MetalShaders
{
    internal const string Source = """
        #include <metal_stdlib>
        using namespace metal;

        struct Quad { float4 bounds; float4 source; float4 color; float4 clip; float4 shape; };

        struct Point
        {
            float4 position [[position]];
            uint quad [[flat]];
        };

        vertex Point quad_vertex(uint corner [[vertex_id]], uint index [[instance_id]],
            constant Quad *quads [[buffer(0)]], constant float2 &surface [[buffer(1)]])
        {
            Quad q = quads[index];
            // One pixel more on each side for the soft edge, outlines reach past by half-width, and shadows by 3*sigma.
            float reach = q.shape.x == 7 ? q.shape.z * 3.0 + 2.0 : 1 + (q.shape.x == 3 || q.shape.x == 6 ? q.shape.z / 2 : 0);
            float2 low = max(q.bounds.xy - reach, q.clip.xy - 1);
            float2 high = min(q.bounds.zw + reach, q.clip.zw + 1);
            float2 at = float2(corner & 1 ? high.x : low.x, corner & 2 ? high.y : low.y);
            return { float4(at.x / surface.x * 2 - 1, 1 - at.y / surface.y * 2, 0, 1), index };
        }

        // How much of the pixel around p the rectangle covers.
        static float covered(float2 p, float4 r)
        {
            float2 c = clamp(min(p + 0.5, r.zw) - max(p - 0.5, r.xy), 0.0, 1.0);
            return c.x * c.y;
        }

        static float rounded(float2 p, float4 r, float radius)
        {
            float2 half_size = (r.zw - r.xy) / 2;
            if (half_size.x <= 0 || half_size.y <= 0) return 0;
            radius = min(radius, min(half_size.x, half_size.y));
            if (radius <= 0) return covered(p, r);
            float2 q = abs(p - (r.xy + r.zw) / 2) - (half_size - radius);
            float d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
            return clamp(0.5 - d, 0.0, 1.0);
        }

        // About how far p is from the ellipse's edge, below 0 inside.
        static float from_ellipse(float2 p, float4 r)
        {
            float2 radii = (r.zw - r.xy) / 2, q = (p - (r.xy + r.zw) / 2) / radii;
            float k0 = length(q), k1 = length(q / radii);
            return k1 < 1e-6 ? -min(radii.x, radii.y) : k0 * (k0 - 1) / k1;
        }

        static float on_line(float2 p, float4 ends, float width)
        {
            float2 along = ends.zw - ends.xy;
            float len = length(along);
            if (len <= 0) return 0;
            along /= len;
            float2 q = p - ends.xy;
            return covered(float2(dot(q, along), q.y * along.x - q.x * along.y), float4(0, -width / 2, len, width / 2));
        }

        // Part of a circle's outline, cut straight across at both ends.
        static float on_arc(float2 p, float4 r, float2 turn, float width)
        {
            float radius = (r.z - r.x) / 2;
            float2 q = p - (r.xy + r.zw) / 2;
            float d = abs(length(q) - radius);
            // Turned so that the middle of the arc points right; then only how far round p is matters.
            float middle = turn.x + turn.y / 2, half_turn = turn.y / 2;
            float2 m = float2(q.x * cos(middle) + q.y * sin(middle), abs(q.y * cos(middle) - q.x * sin(middle)));
            // Distance past the end's own line, which only counts on the end's side.
            float2 end = float2(cos(half_turn), sin(half_turn));
            float past = m.y * end.x - m.x * end.y;
            bool near_end = dot(m, end) > 0;
            float inside = near_end ? clamp(0.5 - past, 0.0, 1.0) : (atan2(m.y, m.x) <= half_turn ? 1.0 : 0.0);
            return clamp(width / 2 + 0.5 - d, 0.0, 1.0) * inside;
        }

        fragment float4 quad_fragment(Point in [[stage_in]], constant Quad *quads [[buffer(0)]],
            texture2d<float> page [[texture(0)]])
        {
            constexpr sampler smooth(coord::pixel, filter::linear, address::clamp_to_edge);
            Quad q = quads[in.quad];
            float2 p = in.position.xy;
            float shown = covered(p, q.clip);
            float4 color = q.color;
            if ((int(q.shape.x) == 0 || int(q.shape.x) == 1) && q.shape.w > 0.5)
            {
                float h = max(q.bounds.w - q.bounds.y, 1.0);
                float t = clamp((p.y - q.bounds.y) / h, 0.0, 1.0);
                color = mix(q.color, q.source, t);
            }
            switch (int(q.shape.x))
            {
                case 0:
                    shown *= rounded(p, q.bounds, q.shape.y);
                    break;
                case 1:
                {
                    float w = q.shape.z;
                    float4 inside = q.bounds + float4(w, w, -w, -w);
                    shown *= max(0.0, rounded(p, q.bounds, q.shape.y) - rounded(p, inside, max(0.0, q.shape.y - w)));
                    break;
                }
                case 2:
                    shown *= clamp(0.5 - from_ellipse(p, q.bounds), 0.0, 1.0);
                    break;
                case 3:
                {
                    float d = from_ellipse(p, q.bounds), half_width = q.shape.z / 2;
                    shown *= clamp(min(d + 0.5, half_width) - max(d - 0.5, -half_width), 0.0, 1.0);
                    break;
                }
                case 4:
                    shown *= on_line(p, q.source, q.shape.z);
                    break;
                case 6:
                    shown *= on_arc(p, q.bounds, q.source.xy, q.shape.z);
                    break;
                case 7:
                {
                    float2 half_size = (q.bounds.zw - q.bounds.xy) / 2;
                    float radius = min(q.shape.y, min(half_size.x, half_size.y));
                    float2 u = abs(p - (q.bounds.xy + q.bounds.zw) / 2) - (half_size - radius);
                    float d = length(max(u, 0.0)) + min(max(u.x, u.y), 0.0) - radius;
                    float sigma = max(q.shape.z, 0.5);
                    float t = clamp((d / (sigma * 1.41421356)) * 1.12837917, -4.0, 4.0);
                    shown *= 0.5 * (1.0 - tanh(t));
                    break;
                }
                default:
                {
                    shown *= covered(p, q.bounds);
                    float2 at = mix(q.source.xy, q.source.zw, (p - q.bounds.xy) / (q.bounds.zw - q.bounds.xy));
                    // Half a pixel in from the edge, so a neighbour on the same page never bleeds in.
                    color *= page.sample(smooth, clamp(at, q.source.xy + 0.5, q.source.zw - 0.5));
                    break;
                }
            }
            return color * shown;
        }
        """;
}
