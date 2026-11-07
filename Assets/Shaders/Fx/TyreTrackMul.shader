// Tyre marks: multiply blend on the ground (result = ground * (rgb + 1 - a)). Own fog handling: URP Unlit lerps rgb
// to the fog colour, which in a multiply blend lightens the ground to white (and draws the marks through heavy fog).
// Here the marks fade to the neutral value (rgb = a) with the same range as Ps1Lit (_Ps1_Fog) or the scene fog.
Shader "Truck/TyreTrackMul"
{
    Properties
    {
        _BaseMap ("Texture", 2D) = "white" {}
        _BaseColor ("Color", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-10" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "TyreTrack"
            Tags { "LightMode"="UniversalForward" }
            Blend DstColor OneMinusSrcAlpha, Zero One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
            CBUFFER_END
            float4 _Ps1_Fog;   // x = override on, y = start, z = end (pushed by Ps1Style.cs)

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 posWS : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings Vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                o.posWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.uv = i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float dist = length(i.posWS - _WorldSpaceCameraPos);
                half keep = 1.0h;
                if (_Ps1_Fog.x > 0.5)
                    keep = 1.0h - saturate((dist - _Ps1_Fog.y) / max(_Ps1_Fog.z - _Ps1_Fog.y, 0.01));
                else
                {
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                    keep = ComputeFogFactorZ0ToFar(dist);
                #endif
                }
                c.rgb = lerp(c.aaa, c.rgb, keep);
                return c;
            }
            ENDHLSL
        }
    }
}
