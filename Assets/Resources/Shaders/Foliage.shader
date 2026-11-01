// Ground foliage (MapGrass terrain details): point-sampled palette colour from mesh UVs, URP main light with received
// shadows + SH ambient + fog, like the terrain under it. Two vertex effects shared by every pass (the depth passes
// must match the colour pass, or the deferred G-buffer gets holes where the depth prepass drew the full-size plant):
//  - distance fade: each plant shrinks to nothing between _FoliageFade.x and .y metres from the camera, so the
//    terrain's detail distance cut never pops (MapGrass pushes the range from Terrain.detailObjectDistance);
//  - wind: tops sway with height (local y), phase from the instance position, strength _FoliageWind.x.
// No shadow caster on purpose (thousands of tufts in the shadow pass). Loaded via Resources (ships in builds).
// Docs/Design/FOLIAGE.md.
Shader "AnTruck/Foliage"
{
    Properties
    {
        [MainTexture] _BaseMap("Palette", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 0
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    TEXTURE2D(_BaseMap);
    SamplerState sampler_point_clamp;

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _BaseColor;
    CBUFFER_END

    // Globals pushed by MapGrass.
    float4 _FoliageFade;   // x = fade start (m), y = fade end (m)
    float4 _FoliageWind;   // x = strength (m at 1 m height), y = speed, z = gust strength
    // Globals pushed by Ps1Style.cs (same fog as the Ps1/Lit world).
    float4 _Ps1_Fog;       // x = override on, y = start, z = end
    float4 _Ps1_FogColor;

    // Distance fade + wind, applied in object space around the instance origin (works with instancing).
    float3 FoliageWorldPos(float3 posOS)
    {
        float3 origin = TransformObjectToWorld(float3(0, 0, 0));
        float3 posWS = TransformObjectToWorld(posOS);
        float d = distance(origin, _WorldSpaceCameraPos);
        float span = max(_FoliageFade.y - _FoliageFade.x, 0.01);
        float grow = (_FoliageFade.y > 0.0) ? saturate((_FoliageFade.y - d) / span) : 1.0;
        grow = grow * grow * (3.0 - 2.0 * grow);
        posWS = origin + (posWS - origin) * grow;

        float h = max(posOS.y, 0.0);
        float bend = h * sqrt(h);   // the stem base stays put, tops move most
        float t = _Time.y * _FoliageWind.y;
        float phase = origin.x * 0.13 + origin.z * 0.09;
        float gust = 0.5 + 0.5 * sin(t * 0.23 + origin.x * 0.011 + origin.z * 0.007);   // slow waves rolling over the field
        float2 sway = float2(sin(t + phase), cos(t * 0.83 + phase * 1.3) * 0.6);
        posWS.xz += sway * bend * grow * (_FoliageWind.x + _FoliageWind.z * gust);
        return posWS;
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
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 posWS : TEXCOORD1;
                half3 nWS : TEXCOORD2;
                half fog : TEXCOORD3;
                float4 shadowCoord : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes i)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                float3 posWS = FoliageWorldPos(i.positionOS.xyz);
                o.posWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.nWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(i.normalOS));
                o.uv = i.uv * _BaseMap_ST.xy + _BaseMap_ST.zw;
                o.fog = ComputeFogFactor(o.positionCS.z);
                // Screen-space shadows (deferred / depth prepass) need the screen position, like URP Lit does.
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                o.shadowCoord = ComputeScreenPos(o.positionCS);
            #else
                o.shadowCoord = TransformWorldToShadowCoord(posWS);
            #endif
                return o;
            }

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 n = normalize(i.nWS);
                // Up-facing blades light the same from both sides; other faces (petals, stones) flip to the viewer.
                if (!front && n.y < 0.95h) n = -n;
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_point_clamp, i.uv) * _BaseColor;
                Light main = GetMainLight(i.shadowCoord);
                half nl = saturate(dot(n, main.direction) * 0.7h + 0.3h);   // wrapped: grass never goes black
                // No main.distanceAttenuation: it comes from per-object light data (unity_LightData.z), which the
                // terrain's instanced detail draws leave at 0, so the sun vanished and the grass went dark.
                half3 lit = SampleSH(n) + main.color * (nl * lerp(0.35h, 1.0h, main.shadowAttenuation));
                half3 c = tex.rgb * lit;
                // Fog like Ps1/Lit: its own linear range when Ps1Atmosphere overrides it, else the scene fog.
                float dist = length(i.posWS - _WorldSpaceCameraPos);
                if (_Ps1_Fog.x > 0.5)
                {
                    half keep = 1.0h - saturate((dist - _Ps1_Fog.y) / max(_Ps1_Fog.z - _Ps1_Fog.y, 0.01));
                    c = lerp(_Ps1_FogColor.rgb, c, keep);
                }
                else c = MixFog(c, i.fog);
                return half4(c, 1.0h);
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
            #pragma multi_compile_instancing

            struct AttrD { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VarD { float4 positionCS : SV_POSITION; };

            VarD VertD(AttrD i)
            {
                VarD o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.positionCS = TransformWorldToHClip(FoliageWorldPos(i.positionOS.xyz));
                return o;
            }

            half FragD(VarD i) : SV_Target { return i.positionCS.z; }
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
            #pragma multi_compile_instancing

            struct AttrN { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct VarN { float4 positionCS : SV_POSITION; half3 nWS : TEXCOORD0; };

            VarN VertN(AttrN i)
            {
                VarN o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.positionCS = TransformWorldToHClip(FoliageWorldPos(i.positionOS.xyz));
                o.nWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(i.normalOS));
                return o;
            }

            half4 FragN(VarN i) : SV_Target { return half4(NormalizeNormalPerPixel(i.nWS), 0.0); }
            ENDHLSL
        }
    }
    FallBack Off
}
