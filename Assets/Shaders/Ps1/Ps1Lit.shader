// PS1-style shader for URP (works next to the Deferred renderer: UniversalForward pass is drawn after the deferred pass).
// Flat (face-normal) lambert lighting (main + ambient + up to 4 extra lights), point-sampled base map,
// linear fog computed per vertex, low-bit colour quantisation (no dither).
// No vertex snapping and no affine mapping (removed on purpose: no wobble, no texture swim).
// Global controls come from Ps1Style.cs (_Ps1_* globals).
Shader "Ps1/Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Colour", Color) = (1,1,1,1)
        [HDR] _EmissionColor("Emission", Color) = (0,0,0,1)
        _Cutoff("Alpha Cutoff", Range(0,1)) = 0.5
        _Lit("Vertex Lighting Amount", Range(0,1)) = 1
        _TexelRes("Texel Grid (0 = native texture)", Float) = 0
        [Toggle] _VertexColorMul("Multiply Vertex Colour", Float) = 1

        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha Clip", Float) = 0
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
        float _TexelRes;
        half _VertexColorMul;
    CBUFFER_END

    // GPU Resident Drawer / BatchRendererGroup draw path (URP PC asset has it on): the shader must define a
    // DOTS_INSTANCING_ON variant or those draws render as the magenta error shader. Without this the far
    // scenery chunks turned solid magenta (2026-10-17).
    #ifdef UNITY_DOTS_INSTANCING_ENABLED
    UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
        UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
        UNITY_DOTS_INSTANCED_PROP(float4, _EmissionColor)
        UNITY_DOTS_INSTANCED_PROP(float, _Cutoff)
        UNITY_DOTS_INSTANCED_PROP(float, _Lit)
        UNITY_DOTS_INSTANCED_PROP(float, _TexelRes)
        UNITY_DOTS_INSTANCED_PROP(float, _VertexColorMul)
    UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

    static float4 unity_DOTS_Sampled_BaseColor;
    static float4 unity_DOTS_Sampled_EmissionColor;
    static float unity_DOTS_Sampled_Cutoff;
    static float unity_DOTS_Sampled_Lit;
    static float unity_DOTS_Sampled_TexelRes;
    static float unity_DOTS_Sampled_VertexColorMul;

    void SetupDOTSPs1MaterialPropertyCaches()
    {
        unity_DOTS_Sampled_BaseColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor);
        unity_DOTS_Sampled_EmissionColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _EmissionColor);
        unity_DOTS_Sampled_Cutoff = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Cutoff);
        unity_DOTS_Sampled_Lit = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Lit);
        unity_DOTS_Sampled_TexelRes = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _TexelRes);
        unity_DOTS_Sampled_VertexColorMul = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _VertexColorMul);
    }

    #undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
    #define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSPs1MaterialPropertyCaches()

    #define _BaseColor unity_DOTS_Sampled_BaseColor
    #define _EmissionColor unity_DOTS_Sampled_EmissionColor
    #define _Cutoff unity_DOTS_Sampled_Cutoff
    #define _Lit unity_DOTS_Sampled_Lit
    #define _TexelRes unity_DOTS_Sampled_TexelRes
    #define _VertexColorMul unity_DOTS_Sampled_VertexColorMul
    #endif

    // Globals pushed by Ps1Style.cs
    float _Ps1_Enabled;      // 0/1
    float4 _Ps1_Colour;      // x = bits per channel, y = dither strength 0..1
    float4 _Ps1_Fog;         // x = override on, y = start, z = end
    float4 _Ps1_FogColor;
    float4 _Ps1_Light;       // x = main light gain, y = ambient gain, z = saturation, w = dark crush exponent (>1 darkens darks)
    float4 _Ps1_Light2;      // x = ambient floor (minimum light), yzw unused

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
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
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
                float2 uv : TEXCOORD0;
                half3 vcol : TEXCOORD1;    // vertex colour
                float3 nWS : TEXCOORD4;    // smooth normal, only used to orient the face normal
                float3 posWS : TEXCOORD5;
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

                half3 vc = lerp(half3(1,1,1), i.color.rgb, _VertexColorMul);
                o.vcol = vc;
                o.alpha = lerp(1.0h, i.color.a, _VertexColorMul);
                o.nWS = nWS;
                o.posWS = posWS;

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

                o.positionCS = clip;
                o.uv = i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = Ps1Sample(i.uv) * _BaseColor;
                half alpha = tex.a * i.alpha;
            #if defined(_ALPHATEST_ON)
                clip(alpha - _Cutoff);
            #endif
                // flat shading: one lambert value per triangle from the screen-space derivative normal
                float3 fn = normalize(cross(ddy(i.posWS), ddx(i.posWS)));
                if (dot(fn, i.nWS) < 0.0) fn = -fn;
                Light main = GetMainLight();
                half d = saturate(dot(fn, main.direction));
                d = d * d * (3.0h - 2.0h * d);   // contrast: lit faces brighter, terminator darker
                half3 lit = SampleSH(fn) * _Ps1_Light.y + main.color * (d * _Ps1_Light.x);
            #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
                uint n = min(GetAdditionalLightsCount(), 4u);
                for (uint k = 0u; k < n; k++)
                {
                    Light l = GetAdditionalLight(k, i.posWS);
                    // wrapped lambert + per-light cap: lamps and headlights sit low, so a plain N.L leaves the
                    // ground a few metres away black, and an inverse-square lamp would blow out up close
                    half nl = saturate((dot(fn, l.direction) + 0.6h) * 0.625h);
                    lit += min(l.color * (l.distanceAttenuation * nl), half3(1.6h, 1.6h, 1.6h));
                }
            #endif
                // PS1 grade: saturated tint, crushed darks, ambient floor
                half luma = dot(lit, half3(0.299h, 0.587h, 0.114h));
                lit = max(luma + (lit - luma) * _Ps1_Light.z, 0.0h);
                lit = pow(lit, _Ps1_Light.w);
                lit = max(lit, _Ps1_Light2.xxx);
                lit = lerp(half3(1,1,1), lit, _Lit);
                half3 c = tex.rgb * (lit * i.vcol) + _EmissionColor.rgb;
                c = lerp(i.fog.rgb, c, i.fog.a);

                if (_Ps1_Enabled > 0.5)
                {
                    // quantise in gamma space so the banding looks like 15-bit output
                    half3 g = LinearToSRGB(saturate(c));
                    float levels = exp2(_Ps1_Colour.x) - 1.0;
                    // Brightness banding only: quantise the brightest channel and scale the others with it. Per-channel
                    // rounding gave smooth light gradients on neutral ground purple/olive/red bands (channels crossing
                    // their steps at different spots; BASE_GROUND.md, 2026-10-17).
                    float mx = max(g.r, max(g.g, g.b));
                    g *= floor(mx * levels + 0.5) / levels / max(mx, 1e-4);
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
            #pragma target 4.5
            #pragma vertex VertS
            #pragma fragment FragS
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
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
            #pragma target 4.5
            #pragma vertex VertD
            #pragma fragment FragD
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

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
            #pragma target 4.5
            #pragma vertex VertN
            #pragma fragment FragN
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON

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
