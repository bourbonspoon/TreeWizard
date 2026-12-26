// Ground for the standalone designer. The unlit stage rolls off to the
// camera clear colour, with a metric grid and the tree's real-time shadow.
Shader "TreeWizard/StudioGround"
{
    Properties
    {
        _BaseColor("Horizon", Color) = (0.72,0.77,0.76,1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex StageVertex
            #pragma fragment StageFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            float _TreeWizardStudioRadius;

            struct Stage
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screen : TEXCOORD1;
            };

            Stage StageVertex(float3 positionOS : POSITION)
            {
                Stage output;
                VertexPositionInputs v = GetVertexPositionInputs(positionOS);
                output.positionCS = v.positionCS;
                output.positionWS = v.positionWS;
                output.screen = v.positionNDC;
                return output;
            }

            half Grid(float2 p)
            {
                float2 width = max(fwidth(p), 0.00001);
                float2 d = abs(frac(p - 0.5) - 0.5) / width;
                float2 stroke = (1.0 - smoothstep(0.5, 1.6, d)) * (1.0 - smoothstep(0.02, 0.09, width));
                return max(stroke.x, stroke.y);
            }

            half4 StageFragment(Stage input) : SV_Target
            {
                float2 p = input.positionWS.xz;
                float radius = max(3.0, length(_WorldSpaceCameraPos) * 0.62);
                float fade = 1.0 - smoothstep(radius * 0.15, radius * 2.2, length(p));
                half lines = 0.13h * Grid(p) + 0.15h * Grid(p * 0.1);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 coord = input.screen;
                #else
                    float4 coord = TransformWorldToShadowCoord(input.positionWS);
                #endif
                half shadow = SampleMainLightRealtimeShadow(coord, false);
                half3 stage = half3(0.52, 0.53, 0.45) * (1.0h - lines) * lerp(0.48h, 1.0h, shadow);
                // Keep the tree planted when whole-tree framing puts the
                // ground beyond the last shadow cascade on tall specimens.
                float r = length(p) / max(0.01, _TreeWizardStudioRadius);
                stage *= 0.60h + 0.40h * smoothstep(0.8, 4.5, r);
                return half4(lerp(_BaseColor.rgb, stage, fade), 1);
            }
            ENDHLSL
        }
    }
}
