// PS1 sky: hard-banded gradient (horizon == fog colour, so fogged terrain meets it seamlessly), blocky drifting
// pixel clouds, square sun / moon discs and night stars. One draw, no textures. Everything is driven by
// Ps1Atmosphere (colours, sun/moon direction, night/cloud amounts). Doc: Docs/Design/PS1_STYLE.md "Skybox".
Shader "Ps1/Sky"
{
    Properties
    {
        _Top("Top", Color) = (0.28,0.45,0.78,1)
        _Horizon("Horizon", Color) = (0.62,0.68,0.78,1)
        _Bands("Bands", Float) = 6
        _CloudCol("Cloud colour", Color) = (0.5,0.5,0.5,1)
        _SunCol("Sun colour", Color) = (1,0.9,0.6,1)
        _MoonCol("Moon colour", Color) = (0.7,0.8,0.95,1)
        _SunDir("Sun dir", Vector) = (0,1,0,0)
        _MoonDir("Moon dir", Vector) = (0,-1,0,0)
        _Night("Night", Float) = 0
        _Cloud("Cloud cover", Float) = 0.3
        _Clear("Disc/star visibility", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            half4 _Top, _Horizon, _CloudCol, _SunCol, _MoonCol;
            float4 _SunDir, _MoonDir;
            float _Bands, _Night, _Cloud, _Clear;
            struct A { float4 p : POSITION; };
            struct V { float4 cs : SV_POSITION; float3 dir : TEXCOORD0; };
            V Vert(A a) { V v; v.cs = TransformObjectToHClip(a.p.xyz); v.dir = a.p.xyz; return v; }

            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

            // square disc around direction c, half-size s (in direction units): 1 inside
            float Square(float3 d, float3 c, float s)
            {
                if (dot(d, c) < 0.0) return 0.0;
                float3 r = normalize(cross(float3(0, 1, 0), c + float3(0, 0, 1e-4)));
                float3 u = cross(c, r);
                float2 q = float2(dot(d, r), dot(d, u));
                return step(max(abs(q.x), abs(q.y)), s);
            }

            half4 Frag(V v) : SV_Target
            {
                float3 d = normalize(v.dir);
                float h = saturate(d.y);                          // 0 at horizon, 1 straight up
                float t = saturate(pow(h, 0.55));
                t = floor(t * _Bands) / _Bands;                   // hard bands
                float3 col = lerp(_Horizon.rgb, _Top.rgb, t);
                float above = smoothstep(0.02, 0.14, d.y);        // everything extra fades into the fog colour at the horizon

                // stars: one-cell points on a coarse direction grid
                float2 sg = floor(float2(atan2(d.x, d.z) * 90.0 * sqrt(saturate(1.0 - d.y * d.y)), d.y * 90.0));
                float star = step(0.99, Hash(sg)) * (0.5 + 0.5 * Hash(sg + 7.0));
                col += star * _Night * _Clear * (1.0 - _Cloud) * above * 0.9;

                // sun / moon discs (square, hard edged)
                float sun = Square(d, normalize(_SunDir.xyz), 0.055);
                float moon = Square(d, normalize(_MoonDir.xyz), 0.04);
                col = lerp(col, _SunCol.rgb, sun * _Clear * smoothstep(0.0, 0.1, d.y));
                col = lerp(col, _MoonCol.rgb, moon * _Clear * smoothstep(0.0, 0.1, d.y));

                // clouds: blocky cells on a flat deck, drifting slowly
                float2 uv = d.xz / (d.y + 0.12) * 1.6;
                uv.x += _Time.y * 0.012;
                float n = Hash(floor(uv * 3.0)) * 0.6 + Hash(floor(uv * 7.0 + 17.0)) * 0.4;
                float cover = lerp(0.80, 0.52, _Cloud);           // cell value above this is cloud
                float cloud = step(cover, n) * above;
                float shade = Hash(floor(uv * 7.0 + 3.0)) > 0.55 ? 1.0 : 0.82;   // two tones: lit tops, dim bellies
                col = lerp(col, _CloudCol.rgb * shade, cloud * 0.7);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
