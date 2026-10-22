// Night-vision goggles (NVG.md): luminance boosted (gain from DayNightCycle.Night), tinted, grain, tube mask.
// Level 1 = one circular tube (green), level 2 = four overlapping tubes (green-blue). Driven by _Nvg_* globals (NightVision.cs).
Shader "Ps1/Nvg"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "Ps1Nvg"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _Nvg_P;      // x intensity, y gain, z time, w level (1 or 2)
            float4 _Nvg_Tint;

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // x: 1 inside the tube (hard edge), y: brightness falloff toward the tube rim
            float2 Tube(float2 p, float2 centre, float r)
            {
                float d = length(p - centre) / r;
                return float2(1.0 - smoothstep(0.985, 1.0, d), 1.0 - 0.6 * smoothstep(0.55, 1.0, d));
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float3 orig = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv).rgb;
                float lum = dot(orig, float3(0.2126, 0.7152, 0.0722));
                float v = 1.0 - exp(-lum * _Nvg_P.y * 0.4);
                v = 0.04 + 0.96 * v;

                float2 res = _ScreenParams.xy;
                float2 p = (uv - 0.5) * float2(res.x / res.y, 1.0);
                float2 m;
                if (_Nvg_P.w < 1.5)
                {
                    m = Tube(p, float2(0, 0), 0.47);
                }
                else
                {
                    float2 a = Tube(p, float2(-0.62, -0.04), 0.27);
                    float2 b = Tube(p, float2(-0.21, 0.0), 0.29);
                    float2 c = Tube(p, float2(0.21, 0.0), 0.29);
                    float2 d = Tube(p, float2(0.62, -0.04), 0.27);
                    m.x = max(max(a.x, b.x), max(c.x, d.x));
                    m.y = max(max(a.y, b.y), max(c.y, d.y));
                }
                // grain, re-rolled ~24 times a second, in screen pixels of the (reduced) internal resolution
                float n = Hash(floor(uv * res) + floor(_Nvg_P.z * 24.0));
                v = saturate(v * (0.82 + 0.36 * n) * m.y);
                float3 nv = _Nvg_Tint.rgb * v * 1.4 * m.x;
                return half4(lerp(orig, nv, _Nvg_P.x), 1);
            }
            ENDHLSL
        }
    }
}
