Shader "BorrowGravity/OrbitInk"
{
    Properties
    {
        _Strength("Ink strength", Range(0,1)) = 0.43
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Strength;
            CBUFFER_END

            float4 Vert(float3 positionOS : POSITION) : SV_POSITION
            {
                return float4(positionOS.xy * 2.0, 0, 1);
            }

            float Depth(float2 uv)
            {
                float raw = SampleSceneDepth(uv);
                return unity_OrthoParams.w > 0.5 ? LinearDepthToEyeDepth(raw) : LinearEyeDepth(raw, _ZBufferParams);
            }

            half4 Frag(float4 position : SV_POSITION) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(position);
                float2 pixel = _CameraDepthTexture_TexelSize.xy;
                float center = Depth(uv);
                // Draw only the near side of each silhouette. Opposing samples cancel flat slopes.
                float dx = Depth(uv + float2(pixel.x, 0)) + Depth(uv - float2(pixel.x, 0)) - 2 * center;
                float dy = Depth(uv + float2(0, pixel.y)) + Depth(uv - float2(0, pixel.y)) - 2 * center;
                float footprint = lerp(center, 1.0, unity_OrthoParams.w) * pixel.y / abs(UNITY_MATRIX_P._m11);
                half edge = smoothstep(1.6, 8.0, max(dx, dy) / max(footprint, 0.0001));
                return half4(0.013h, 0.009h, 0.028h, edge * _Strength);
            }
            ENDHLSL
        }
    }
}
