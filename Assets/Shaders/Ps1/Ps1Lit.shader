// PS1-style shader for URP (works next to the Deferred renderer: UniversalForward pass is drawn after the deferred pass).
// Per-vertex lambert lighting (main + ambient + up to 4 extra lights), point-sampled base map, vertex snapping,
// optional affine texture mapping, linear fog computed per vertex, 15-bit colour quantisation with Bayer dither.
// Global controls come from Ps1Style.cs (_Ps1_* globals). _Ps1_Enabled = 0 turns snapping/dither/banding off.
Shader "Ps1/Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Colour", Color) = (1,1,1,1)
        [HDR] _EmissionColor("Emission", Color) = (0,0,0,1)
        _Cutoff("Alpha Cutoff", Range(0,1)) = 0.5
        _Lit("Vertex Lighting Amount", Range(0,1)) = 1
        _Snap("Vertex Snap Strength", Range(0,1)) = 1
        _TexelRes("Texel Grid (0 = native texture)", Float) = 0
        [Toggle] _VertexColorMul("Multiply Vertex Colour", Float) = 1

        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha Clip", Float) = 0
        [Toggle(_PS1_AFFINE)] _Affine("Affine Texture Mapping", Float) = 0
        [HideInInspector] _Surface("Surface (0 opaque, 1 transparent)", Float) = 0
        [HideInInspector] _SrcBlend("Src", Float) = 1
        [HideInInspector] _DstBlend("Dst", Float) = 0
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

    TEXTURE2D(_BaseMap);
    SamplerState sampler_point_repeat;

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor;
        half4 _EmissionColor;
        half _Cutoff;
        half _Lit;
        half _Snap;
        float _TexelRes;
        half _VertexColorMul;
    CBUFFER_END

    // Globals pushed by Ps1Style.cs
    float _Ps1_Enabled;      // 0/1
    float4 _Ps1_Snap;        // xy = virtual grid resolution (screen pixels), z = strength 0..1
    float4 _Ps1_Colour;      // x = bits per channel, y = dither strength 0..1
    float4 _Ps1_Fog;         // x = override on, y = start, z = end
    float4 _Ps1_FogColor;
    float _Ps1_Affine;       // global affine multiplier 0..1 (stage 2 may use); 1 default
    float4 _Ps1_Light;       // x = main light gain, y = ambient gain, z = saturation, w = dark crush exponent (>1 darkens darks)
    float4 _Ps1_Light2;      // x = ambient floor (minimum light), yzw unused

    float4 Ps1Snap(float4 clip, half strength)
    {
        float s = _Ps1_Enabled * _Ps1_Snap.z * strength;
        float2 grid = max(_Ps1_Snap.xy, 1.0);
        float2 ndc = clip.xy / clip.w;
        float2 snapped = (round((ndc * 0.5 + 0.5) * grid) / grid - 0.5) * 2.0;
        clip.xy = lerp(ndc, snapped, s) * clip.w;
        return clip;
    }

    float2 Ps1Texel(float2 uv)
    {
        return _TexelRes > 0.5 ? (floor(uv * _TexelRes) + 0.5) / _TexelRes : uv;
    }

    half4 Ps1Sample(float2 uv)
    {
        return SAMPLE_TEXTURE2D(_BaseMap, sampler_point_repeat, Ps1Texel(uv));
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "UniversalMaterialType"="SimpleLit" "IgnoreProjector"="True" }
        LOD 100

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_local _ _PS1_AFFINE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            #if defined(_PS1_AFFINE)
                noperspective float2 uv : TEXCOORD0;
            #else
                float2 uv : TEXCOORD0;
            #endif
                half3 light : TEXCOORD1;   // Gouraud: vertex lighting * vertex colour
                half4 fog : TEXCOORD2;     // rgb = fog colour, a = keep factor (1 = no fog)
                half alpha : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);

                float3 posWS = TransformObjectToWorld(i.positionOS.xyz);
                float3 nWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(i.normalOS));
                float4 clip = TransformWorldToHClip(posWS);

                // lighting (lambert only)
                Light main = GetMainLight();
                half d = saturate(dot(nWS, main.direction));
                d = d * d * (3.0h - 2.0h * d);   // contrast: lit faces brighter, terminator darker
                half3 lit = SampleSH(nWS) * _Ps1_Light.y + main.color * (d * _Ps1_Light.x);
            #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
                uint n = min(GetAdditionalLightsCount(), 4u);
                for (uint k = 0u; k < n; k++)
                {
                    Light l = GetAdditionalLight(k, posWS);
                    lit += l.color * (l.distanceAttenuation * saturate(dot(nWS, l.direction)));
                }
            #endif
                // PS1 grade: saturated tint, crushed darks, ambient floor
                half luma = dot(lit, half3(0.299h, 0.587h, 0.114h));
                lit = max(luma + (lit - luma) * _Ps1_Light.z, 0.0h);
                lit = pow(lit, _Ps1_Light.w);
                lit = max(lit, _Ps1_Light2.xxx);
                lit = lerp(half3(1,1,1), lit, _Lit);
                half3 vc = lerp(half3(1,1,1), i.color.rgb, _VertexColorMul);
                o.light = lit * vc;
                o.alpha = lerp(1.0h, i.color.a, _VertexColorMul);

                // fog per vertex (own params when overridden, else the scene's fog settings)
                float dist = clip.w;
                half keep = 1.0h;
                half3 fogCol = unity_FogColor.rgb;
                if (_Ps1_Fog.x > 0.5)
                {
                    keep = 1.0h - saturate((dist - _Ps1_Fog.y) / max(_Ps1_Fog.z - _Ps1_Fog.y, 0.01));
                    fogCol = _Ps1_FogColor.rgb;
                }
                else
                {
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                    keep = ComputeFogFactor(clip.z);
                #endif
                }
                o.fog = half4(fogCol, keep);

                o.positionCS = Ps1Snap(clip, _Snap);
                o.uv = i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                return o;
            }

            static const float bayer4[16] = {
                 0.0,  8.0,  2.0, 10.0,
                12.0,  4.0, 14.0,  6.0,
                 3.0, 11.0,  1.0,  9.0,
                15.0,  7.0, 13.0,  5.0 };

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = Ps1Sample(i.uv) * _BaseColor;
                half alpha = tex.a * i.alpha;
            #if defined(_ALPHATEST_ON)
                clip(alpha - _Cutoff);
            #endif
                half3 c = tex.rgb * i.light + _EmissionColor.rgb;
                c = lerp(i.fog.rgb, c, i.fog.a);

                if (_Ps1_Enabled > 0.5)
                {
                    // quantise in gamma space so the banding looks like 15-bit output
                    half3 g = LinearToSRGB(saturate(c));
                    float levels = exp2(_Ps1_Colour.x) - 1.0;
                    uint2 px = (uint2)i.positionCS.xy;
                    float b = (bayer4[(px.y & 3u) * 4u + (px.x & 3u)] + 0.5) / 16.0 - 0.5;
                    g = floor(g * levels + 0.5 + b * _Ps1_Colour.y) / levels;
                    c = SRGBToLinear(saturate(g));
                }
                return half4(c, saturate(alpha));
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertS
            #pragma fragment FragS
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            float3 _LightDirection;
            float3 _LightPosition;

            struct AttrS { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VarS { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            VarS VertS(AttrS i)
            {
                VarS o;
                UNITY_SETUP_INSTANCE_ID(i);
                float3 posWS = TransformObjectToWorld(i.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(i.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 ldir = normalize(_LightPosition - posWS);
            #else
                float3 ldir = _LightDirection;
            #endif
                float4 clip = TransformWorldToHClip(ApplyShadowBias(posWS, nWS, ldir));
            #if UNITY_REVERSED_Z
                clip.z = min(clip.z, UNITY_NEAR_CLIP_VALUE);
            #else
                clip.z = max(clip.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = clip;
                o.uv = i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                return o;
            }

            half4 FragS(VarS i) : SV_Target
            {
            #if defined(_ALPHATEST_ON)
                clip(Ps1Sample(i.uv).a * _BaseColor.a - _Cutoff);
            #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertD
            #pragma fragment FragD
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing

            struct AttrD { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VarD { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            VarD VertD(AttrD i)
            {
                VarD o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                return o;
            }

            half FragD(VarD i) : SV_Target
            {
            #if defined(_ALPHATEST_ON)
                clip(Ps1Sample(i.uv).a * _BaseColor.a - _Cutoff);
            #endif
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex VertN
            #pragma fragment FragN
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing

            struct AttrN { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VarN { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half3 nWS : TEXCOORD1; };

            VarN VertN(AttrN i)
            {
                VarN o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                o.nWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(i.normalOS));
                return o;
            }

            half4 FragN(VarN i) : SV_Target
            {
            #if defined(_ALPHATEST_ON)
                clip(Ps1Sample(i.uv).a * _BaseColor.a - _Cutoff);
            #endif
                return half4(NormalizeNormalPerPixel(i.nWS), 0.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
