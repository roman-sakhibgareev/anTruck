// PS1 full-screen post: barrel distortion + vignette, edge chroma split, 15-bit quantise with ordered dither,
// faint grain/scanline, contrast/saturation push. Runs at the (reduced) internal resolution, point-sampled, no blur. Driven by _Ps1_Post* globals (Ps1Style).
Shader "Ps1/Post"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "Ps1Post"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _Ps1_Post;    // x intensity, y barrel, z vignette, w chroma
            float4 _Ps1_Post2;   // x grain+scanline, y contrast, z saturation, w unused
            float4 _Ps1_Colour;  // x bits, y dither strength

            float Bayer4(uint2 p)
            {
                const float m[16] = { 0,8,2,10, 12,4,14,6, 3,11,1,9, 15,7,13,5 };
                return (m[(p.y & 3) * 4 + (p.x & 3)] + 0.5) / 16.0 - 0.5;
            }
            float Hash(float2 p) { return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453); }

            half4 Frag(Varyings i) : SV_Target
            {
                float k = _Ps1_Post.x;
                float2 uv = i.texcoord;
                float2 c = uv - 0.5;
                float r2 = dot(c, c);
                float2 duv = 0.5 + c * (1.0 - 0.05 * saturate(_Ps1_Post.y * k * 16.0)) * (1.0 + _Ps1_Post.y * k * r2 * 2.0);   // barrel (0 by default = exact pixels)
                float2 dir = c * r2 * _Ps1_Post.w * k;                         // chroma grows toward edges
                float3 col;
                col.r = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, duv + dir).r;
                col.g = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, duv).g;
                col.b = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, duv - dir).b;
                float3 orig = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv).rgb;

                // contrast / saturation (in gamma space)
                float3 g = LinearToSRGB(saturate(col));
                float l = dot(g, float3(0.299, 0.587, 0.114));
                g = lerp(l.xxx, g, lerp(1.0, _Ps1_Post2.z, k));
                g = (g - 0.5) * lerp(1.0, _Ps1_Post2.y, k) + 0.5;

                // faint scanline + grain
                float2 px = i.positionCS.xy;
                float scan = 1.0 - _Ps1_Post2.x * k * 0.6 * (0.5 + 0.5 * sin(px.y * 3.14159));
                float grain = (Hash(px + frac(_Time.y * 7.0) * 100.0) - 0.5) * _Ps1_Post2.x * k * 0.5;
                g = g * scan + grain;

                // vignette
                float vig = 1.0 - saturate(r2 * 4.0) * _Ps1_Post.z * k;
                g *= vig;

                // 5-bit quantise with ordered dither
                float levels = exp2(_Ps1_Colour.x) - 1.0;
                g = floor(saturate(g) * levels + 0.5 + Bayer4((uint2)px) * _Ps1_Colour.y) / levels;
                g = saturate(g);
                float3 outc = SRGBToLinear(g);

                // black outside the curved frame
                float2 inside = step(0.0, duv) * step(duv, 1.0);
                outc *= inside.x * inside.y;
                return half4(lerp(orig, outc, saturate(k * 4.0)), 1);
            }
            ENDHLSL
        }
    }
}
