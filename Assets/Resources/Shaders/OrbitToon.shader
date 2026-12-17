Shader "BorrowGravity/OrbitToon"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _EmissionMap("Glow", 2D) = "white" {}
        [HDR] _EmissionColor("Emission", Color) = (0,0,0,0)
        _Smoothness("Gloss", Range(0,1)) = 0.45
        _Metallic("Metal", Range(0,1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2
        _Cutoff("Cutoff", Range(0,1)) = 0.5
        _Rim("Edge light", Range(0,1)) = 0.24
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Orbit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_EmissionMap);
            SAMPLER(sampler_EmissionMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _EmissionColor;
                half _Smoothness, _Metallic, _Rim;
            CBUFFER_END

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
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fog : TEXCOORD3;
                half3 localLight : TEXCOORD4;
            };

            Varyings Vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fog = ComputeFogFactor(p.positionCS.z);
                o.localLight = VertexLighting(p.positionWS, o.normalWS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 v = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half3 albedo = max(0, lerp(Luminance(base).xxx, base, 1.16h));
                Light key = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half diffuse = dot(n, key.direction) * 0.5h + 0.5h;
                half sun = diffuse * lerp(0.36h, 1.0h, key.shadowAttenuation);
                half mid = smoothstep(0.35h, 0.42h, sun);
                half bright = smoothstep(0.69h, 0.75h, sun);
                half3 shade = lerp(half3(0.31,0.34,0.55), half3(0.60,0.66,0.84), mid);
                shade = lerp(shade, half3(1.06,1.0,0.95), bright);
                half3 fill = i.localLight;
                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                    uint count = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(count)
                        Light lamp = GetAdditionalLight(lightIndex, i.positionWS);
                        half facing = saturate(dot(n,lamp.direction));
                        fill += lamp.color * lamp.distanceAttenuation * facing;
                    LIGHT_LOOP_END
                #endif
                half3 color = albedo * (shade * lerp(1.0h, min(key.color, 1.5h), 0.55h)
                    + max(0, SampleSH(n)) * 0.36h + fill / (1.0h + fill * 0.6h));
                half edge = smoothstep(0.66h, 0.92h, 1 - saturate(dot(n,v)));
                half spec = smoothstep(0.965h, 0.985h, dot(n, SafeNormalize(v + key.direction)));
                color += edge * _Rim * half3(0.46,0.79,1.0) * (0.35h + sun);
                color += spec * bright * _Smoothness * (0.12h + _Metallic * 0.32h);
                half3 glow = SAMPLE_TEXTURE2D(_EmissionMap,sampler_EmissionMap,i.uv).rgb * _EmissionColor.rgb;
                color += glow / (1.0h + 0.18h * glow);
                return half4(MixFog(color, i.fog), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
