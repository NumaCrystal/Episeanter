// Подводная стена статичного грида. Меш строит GridAbyssMesher: одна полоса на весь прямой участок берега.
// Рисунок бока повторяется на каждый тайл и с глубиной тонет в цвете бездны.
Shader "Episeanter/Grid Abyss"
{
    Properties
    {
        _AbyssColor ("Abyss", Color) = (0.020, 0.060, 0.160, 1)
        // 1 - темнеет ровно, меньше - почти сразу, больше - ближе ко дну.
        _FadeCurve ("Fade Curve", Range(0.2, 4)) = 1

        // Эти свойства на каждую стену берутся из материала бока тайла.
        [HideInInspector] _BaseMap ("Atlas", 2D) = "white" {}
        [HideInInspector] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _Smoothness ("Smoothness", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_TexelSize;
            half4 _AbyssColor, _BaseColor;
            half _FadeCurve, _Smoothness;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;   // тайлов от начала полосы, высота от низа грида
                float4 strip : TEXCOORD1; // край слева, край справа, длина, глубина
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                nointerpolation float4 strip : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.strip = input.strip;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // Клетки атласа 4x4, как у GridRenderer: сплошная, а на концах полосы - с краем слева или справа.
                float2 cell = float2(3, 3);
                if (input.strip.x > 0.5 && input.uv.x < 0.5)
                    cell = float2(2, 2);
                else if (input.strip.y > 0.5 && input.uv.x > input.strip.z - 0.5)
                    cell = float2(1, 1);
                float2 inset = 0.2 * _BaseMap_TexelSize.xy;
                float2 atlasUV = (cell + clamp(frac(input.uv), inset, 1.0 - inset)) * 0.25;
                half3 albedo = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, atlasUV, ddx(input.uv) * 0.25, ddy(input.uv) * 0.25).rgb * _BaseColor.rgb;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalize(input.normalWS);
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = _Smoothness;
                surface.occlusion = 1;
                surface.alpha = 1;
                half3 color = UniversalFragmentPBR(inputData, surface).rgb;

                float fade = pow(saturate(-input.uv.y / input.strip.w), _FadeCurve);
                // Ночью бездна темнеет вместе с фоновым светом.
                half3 abyss = _AbyssColor.rgb * saturate(Max3(inputData.bakedGI.r, inputData.bakedGI.g, inputData.bakedGI.b) * 2.0);
                return half4(lerp(color, abyss, smoothstep(0.0, 1.0, fade)), 1);
            }
            ENDHLSL
        }

        // Воде нужна глубина сцены.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            float4 Vert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                return positionCS.z;
            }
            ENDHLSL
        }

        // Если в рендерере включён SSAO, глубину пишет этот проход, и без него вода стену не увидит.
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            Varyings Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(normalize(input.normalWS), 0);
            }
            ENDHLSL
        }
    }
}
