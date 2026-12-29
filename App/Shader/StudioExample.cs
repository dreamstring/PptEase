namespace PptEase.Shader;

using PptEase.Localization;

// Keep the two backends in step. These starters are independent of saved slide components.
internal static class StudioExample
{
    internal const string Hlsl = """
        // @param speed 0 3 0.8
        // @param amplitude 0 0.4 0.16
        // @param frequency 1 12 5
        // @param glow 0 2 1
        cbuffer Preview : register(b0) { float time, roughness; float2 resolution; };

        float4 main(float4 pos : SV_POSITION) : SV_TARGET {
            float2 uv = pos.xy / resolution;
            float3 ink = float3(0.035, 0.055, 0.15);
            for (int i = 0; i < 9; ++i) {
                float phase = uv.x * frequency + time * speed + i * 0.17;
                float y = 0.44 + amplitude * sin(phase) + i * 0.018;
                float d = abs(uv.y - y);
                float3 tint = lerp(float3(0.04, 0.65, 1), float3(1, 0.21, 0.08), i / 8.0);
                ink += tint * glow * (0.78 * exp(-350*d) + 0.11 * exp(-14*d));
            }
            return float4(ink, 1);
        }
        """;

    internal const string Glsl = """
        #version 300 es
        precision highp float;
        // @param speed 0 3 0.8
        // @param amplitude 0 0.4 0.16
        // @param frequency 1 12 5
        // @param glow 0 2 1
        uniform float time;
        uniform vec2 resolution;
        uniform float speed;
        uniform float amplitude;
        uniform float frequency;
        uniform float glow;
        out vec4 color;

        void main() {
            vec2 uv = gl_FragCoord.xy / resolution;
            vec3 ink = vec3(0.035, 0.055, 0.15);
            for (int i = 0; i < 9; ++i) {
                float phase = uv.x * frequency + time * speed + float(i) * 0.17;
                float y = 0.44 + amplitude * sin(phase) + float(i) * 0.018;
                float d = abs(1.0 - uv.y - y);
                vec3 tint = mix(vec3(0.04, 0.65, 1), vec3(1, 0.21, 0.08), float(i) / 8.0);
                ink += tint * glow * (0.78 * exp(-350.0*d) + 0.11 * exp(-14.0*d));
            }
            color = vec4(ink, 1);
        }
        """;

    private const string LightHlsl = """
        // @param centerX 0 1 0.62
        // @param centerY 0 1 0.58
        // @param radius 0.05 0.7 0.32
        // @param gain 0 2 1
        cbuffer Preview : register(b0) { float time, roughness; float2 resolution; };

        float4 main(float4 pos : SV_POSITION) : SV_TARGET {
            float2 p = pos.xy / resolution - float2(centerX, 1.0 - centerY);
            p.x *= resolution.x / resolution.y;
            float d = length(p) / radius;
            float3 ink = float3(0.045, 0.055, 0.16);
            ink += gain * float3(1.00, 0.31, 0.14) * exp(-2.5 * d * d);
            ink += gain * float3(0.45, 0.53, 0.29) * exp(-16.0 * d * d);
            return float4(ink, 1.0);
        }
        """;

    private const string LightGlsl = """
        #version 300 es
        precision highp float;
        // @param centerX 0 1 0.62
        // @param centerY 0 1 0.58
        // @param radius 0.05 0.7 0.32
        // @param gain 0 2 1
        uniform vec2 resolution;
        uniform float centerX;
        uniform float centerY;
        uniform float radius;
        uniform float gain;
        out vec4 color;

        void main() {
            vec2 p = gl_FragCoord.xy / resolution - vec2(centerX, centerY);
            p.x *= resolution.x / resolution.y;
            float d = length(p) / radius;
            vec3 ink = vec3(0.045, 0.055, 0.16);
            ink += gain * vec3(1.00, 0.31, 0.14) * exp(-2.5 * d * d);
            ink += gain * vec3(0.45, 0.53, 0.29) * exp(-16.0 * d * d);
            color = vec4(ink, 1.0);
        }
        """;

    private const string GradientHlsl = """
        // @param blend 0 1 0.5
        cbuffer Preview : register(b0) { float time, roughness; float2 resolution; };

        float4 main(float4 pos : SV_POSITION) : SV_TARGET {
            float2 uv = pos.xy / resolution;
            float3 sky = float3(0.12, 0.24, 0.57);
            float3 sand = float3(1.0, 0.77, 0.61);
            float t = smoothstep(blend - 0.5, blend + 0.5, uv.y);
            return float4(lerp(sky, sand, t), 1);
        }
        """;

    private const string GradientGlsl = """
        #version 300 es
        precision highp float;
        // @param blend 0 1 0.5
        uniform vec2 resolution;
        uniform float blend;
        out vec4 color;

        void main() {
            vec2 uv = gl_FragCoord.xy / resolution;
            vec3 sky = vec3(0.12, 0.24, 0.57);
            vec3 sand = vec3(1.0, 0.77, 0.61);
            float t = smoothstep(blend - 0.5, blend + 0.5, 1.0 - uv.y);
            color = vec4(mix(sky, sand, t), 1.0);
        }
        """;

    internal sealed record Starter(string Title, string Hint, string DirectX, string WebGl)
    {
        public string Source(string backend) => backend=="GLSL" ? WebGl : DirectX;
    }

    internal static Starter[] All() =>
    [
        new(L.T("流动波形"), L.T("调整波幅、频率和速度。"), Hlsl, Glsl),
        new(L.T("柔光"), L.T("用圆盘控制光点的位置。"), LightHlsl, LightGlsl),
        new(L.T("双色渐变"), L.T("用一个滑块移动渐变的分界。"), GradientHlsl, GradientGlsl)
    ];
}
