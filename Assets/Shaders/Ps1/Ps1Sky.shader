// Flat banded gradient sky for the PS1 look: zenith -> horizon in a few hard colour steps. Colours set by Ps1Atmosphere.
Shader "Ps1/Sky"
{
    Properties
    {
        _Top("Top", Color) = (0.28,0.45,0.78,1)
        _Horizon("Horizon", Color) = (0.62,0.68,0.78,1)
        _Bands("Bands", Float) = 6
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
            half4 _Top, _Horizon;
            float _Bands;
            struct A { float4 p : POSITION; };
            struct V { float4 cs : SV_POSITION; float3 dir : TEXCOORD0; };
            V Vert(A a) { V v; v.cs = TransformObjectToHClip(a.p.xyz); v.dir = a.p.xyz; return v; }
            half4 Frag(V v) : SV_Target
            {
                float h = saturate(normalize(v.dir).y);          // 0 at horizon, 1 straight up
                float t = saturate(pow(h, 0.55));
                t = floor(t * _Bands) / _Bands;                  // hard bands
                return half4(lerp(_Horizon.rgb, _Top.rgb, t), 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
