// World-tiled texture shader for URP (name kept as "Ps1/Lit" so existing materials and build lists keep working).
// Look (ported from the Godot version): a small point-sampled tile mapped in WORLD space by the dominant axis of the flat
// face normal, multiplied by the material colour and a chunky world-space grunge. Materials that carry a real texture
// (_WorldMap = 0) use the mesh UVs instead. Flat (face-normal) lambert lighting (main + ambient + up to 4 extra lights),
// per-pixel linear fog. Works next to the Deferred renderer: UniversalForward is drawn after the deferred pass.
// Tile choice + tiling per material: Ps1Style.Convert / StyleTiles.cs. Globals pushed by Ps1Style.cs (_Ps1_Fog, _Ps1_Light).
Shader "Ps1/Lit"
{
    Properties
    {
        [MainTexture] _BaseMap("Tile / Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Colour", Color) = (1,1,1,1)
        [HDR] _EmissionColor("Emission", Color) = (0,0,0,1)
        _Cutoff("Alpha Cutoff", Range(0,1)) = 0.5
        _Lit("Lighting Amount", Range(0,1)) = 1
        [Toggle] _VertexColorMul("Multiply Vertex Colour", Float) = 1
        [Toggle] _WorldMap("Map _BaseMap in world space", Float) = 0
        [Toggle] _ObjectSpace("Map in object space (moving things)", Float) = 0
        _Tiling("Tiles per metre (world map)", Float) = 0.2
        _Grunge("Grunge strength", Range(0,1)) = 0.35
        _GrungeCell("Grunge cell size (m)", Float) = 0.5
        // Evolution stripes (set per renderer by AntManager): rgb = stripe colour, a = coverage 0..1 (0 = off).
        _StripeColor("Stripe colour (a = coverage)", Vector) = (0,0,0,0)
        _StripeParam("Stripe x = frequency per mesh unit, y = phase", Vector) = (0.9,0,0,0)

        [Toggle(_ALPHATEST_ON)] _AlphaClip("Alpha Clip", Float) = 0
        [HideInInspector] _Surface("Surface (0 opaque, 1 transparent)", Float) = 0
        [HideInInspector] _SrcBlend("Src", Float) = 1
        [HideInInspector] _DstBlend("Dst", Float) = 0
        [HideInInspector] _ZWrite("ZWrite", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
        [HideInInspector] _OffsetFactor("Depth Offset Factor", Float) = 0
        [HideInInspector] _OffsetUnits("Depth Offset Units", Float) = 0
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
        half _VertexColorMul;
        half _WorldMap;
        half _ObjectSpace;
        float _Tiling;
        half _Grunge;
        float _GrungeCell;
        float4 _StripeColor;
        float4 _StripeParam;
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
        UNITY_DOTS_INSTANCED_PROP(float, _VertexColorMul)
        UNITY_DOTS_INSTANCED_PROP(float, _WorldMap)
        UNITY_DOTS_INSTANCED_PROP(float, _ObjectSpace)
        UNITY_DOTS_INSTANCED_PROP(float, _Tiling)
        UNITY_DOTS_INSTANCED_PROP(float, _Grunge)
        UNITY_DOTS_INSTANCED_PROP(float, _GrungeCell)
        UNITY_DOTS_INSTANCED_PROP(float4, _StripeColor)
        UNITY_DOTS_INSTANCED_PROP(float4, _StripeParam)
    UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

    static float4 unity_DOTS_Sampled_BaseColor;
    static float4 unity_DOTS_Sampled_EmissionColor;
    static float unity_DOTS_Sampled_Cutoff;
    static float unity_DOTS_Sampled_Lit;
    static float unity_DOTS_Sampled_VertexColorMul;
    static float unity_DOTS_Sampled_WorldMap;
    static float unity_DOTS_Sampled_ObjectSpace;
    static float unity_DOTS_Sampled_Tiling;
    static float unity_DOTS_Sampled_Grunge;
    static float unity_DOTS_Sampled_GrungeCell;
    static float4 unity_DOTS_Sampled_StripeColor;
    static float4 unity_DOTS_Sampled_StripeParam;

    void SetupDOTSPs1MaterialPropertyCaches()
    {
        unity_DOTS_Sampled_BaseColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _BaseColor);
        unity_DOTS_Sampled_EmissionColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _EmissionColor);
        unity_DOTS_Sampled_Cutoff = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Cutoff);
        unity_DOTS_Sampled_Lit = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Lit);
        unity_DOTS_Sampled_VertexColorMul = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _VertexColorMul);
        unity_DOTS_Sampled_WorldMap = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _WorldMap);
        unity_DOTS_Sampled_ObjectSpace = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _ObjectSpace);
        unity_DOTS_Sampled_Tiling = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Tiling);
        unity_DOTS_Sampled_Grunge = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _Grunge);
        unity_DOTS_Sampled_GrungeCell = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float, _GrungeCell);
        unity_DOTS_Sampled_StripeColor = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _StripeColor);
        unity_DOTS_Sampled_StripeParam = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _StripeParam);
    }

    #undef UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES
    #define UNITY_SETUP_DOTS_MATERIAL_PROPERTY_CACHES() SetupDOTSPs1MaterialPropertyCaches()

    #define _BaseColor unity_DOTS_Sampled_BaseColor
    #define _EmissionColor unity_DOTS_Sampled_EmissionColor
    #define _Cutoff unity_DOTS_Sampled_Cutoff
    #define _Lit unity_DOTS_Sampled_Lit
    #define _VertexColorMul unity_DOTS_Sampled_VertexColorMul
    #define _WorldMap unity_DOTS_Sampled_WorldMap
    #define _ObjectSpace unity_DOTS_Sampled_ObjectSpace
    #define _Tiling unity_DOTS_Sampled_Tiling
    #define _Grunge unity_DOTS_Sampled_Grunge
    #define _GrungeCell unity_DOTS_Sampled_GrungeCell
    #define _StripeColor unity_DOTS_Sampled_StripeColor
    #define _StripeParam unity_DOTS_Sampled_StripeParam
    #endif

    // Globals pushed by Ps1Style.cs
    float4 _Ps1_Fog;         // x = override on, y = start, z = end
    float4 _Ps1_FogColor;
    float4 _Ps1_Light;       // x = main light gain, y = ambient gain, z = saturation, w = dark crush exponent (>1 darkens darks)
    float4 _Ps1_Light2;      // x = ambient floor (minimum light), yzw unused

    // Mesh-UV sample (used by the depth / shadow passes for alpha clip, and by the forward pass when _WorldMap = 0).
    half4 Ps1Sample(float2 uv)
    {
        return SAMPLE_TEXTURE2D(_BaseMap, sampler_point_repeat, uv);
    }

    float TileHash(float3 p)
    {
        p = frac(p * 0.3183099 + 0.1);
        p *= 17.0;
        return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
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
            Offset [_OffsetFactor], [_OffsetUnits]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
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
                float3 posOS : TEXCOORD6;
                half alpha : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);

                float3 posWS = TransformObjectToWorld(i.positionOS.xyz);
                o.vcol = lerp(half3(1,1,1), i.color.rgb, _VertexColorMul);
                o.alpha = lerp(1.0h, i.color.a, _VertexColorMul);
                o.nWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(i.normalOS));
                o.posWS = posWS;
                o.posOS = i.positionOS.xyz;
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                // flat shading: one value per triangle from the screen-space derivative normal
                float3 fn = normalize(cross(ddy(i.posWS), ddx(i.posWS)));
                if (dot(fn, i.nWS) < 0.0) fn = -fn;

                half4 tex;
                if (_WorldMap > 0.5)
                {
                    // tile mapped by the dominant face axis (world space, or object space for moving things so the
                    // texture rides with the object), plus a chunky per-cell brightness grunge
                    float3 p = i.posWS;
                    float3 a = abs(fn);
                    if (_ObjectSpace > 0.5)
                    {
                        p = i.posOS;
                        a = abs(TransformWorldToObjectNormal(fn));
                    }
                    float2 uvw = (a.y >= a.x && a.y >= a.z) ? p.xz : (a.x >= a.z ? p.zy : p.xy);
                    tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_point_repeat, uvw * _Tiling);
                    float g = TileHash(floor(p / _GrungeCell) + floor(a * 3.0)) - 0.5;
                    tex.rgb *= 1.0 + g * 2.0 * _Grunge;
                }
                else tex = Ps1Sample(i.uv);
                tex *= _BaseColor;
                // evolution stripes (zebra / tiger): hard-edged bands across the body axis (object z), wobbled by x
                if (_StripeColor.a > 0.001)
                {
                    float sv = i.posOS.z * _StripeParam.x + sin(i.posOS.x * 1.3 + i.posOS.y) * 0.3 + _StripeParam.y;
                    half sm = step(frac(sv), _StripeColor.a);
                    // paint keeps the texture's light/dark detail (a flat colour read as a glow)
                    half sl = dot(tex.rgb, half3(0.299h, 0.587h, 0.114h));
                    tex.rgb = lerp(tex.rgb, (half3)_StripeColor.rgb * (0.3h + sl * 1.2h), sm * 0.85h);
                }
                half alpha = tex.a * i.alpha;
            #if defined(_ALPHATEST_ON)
                clip(alpha - _Cutoff);
            #endif
                // main light with shadow reception (cascades / screen-space, faded at the shadow distance)
                Light main = GetMainLight(TransformWorldToShadowCoord(i.posWS), i.posWS, half4(1, 1, 1, 1));
                half d = saturate(dot(fn, main.direction));
                d = d * d * (3.0h - 2.0h * d);   // contrast: lit faces brighter, terminator darker
                half3 lit = SampleSH(fn) * _Ps1_Light.y + main.color * (d * main.shadowAttenuation * _Ps1_Light.x);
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
                // grade: saturated tint, crushed darks, ambient floor
                half luma = dot(lit, half3(0.299h, 0.587h, 0.114h));
                lit = max(luma + (lit - luma) * _Ps1_Light.z, 0.0h);
                lit = pow(lit, _Ps1_Light.w);
                lit = max(lit, _Ps1_Light2.xxx);
                lit = lerp(half3(1,1,1), lit, _Lit);
                half3 c = tex.rgb * (lit * i.vcol) + _EmissionColor.rgb;

                // linear fog per pixel (own range when Ps1Atmosphere / menu override it, else the scene's fog settings)
                float dist = length(i.posWS - _WorldSpaceCameraPos);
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
                    keep = ComputeFogFactorZ0ToFar(dist);
                #endif
                }
                c = lerp(fogCol, c, keep);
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
            Offset [_OffsetFactor], [_OffsetUnits]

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
            Offset [_OffsetFactor], [_OffsetUnits]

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
