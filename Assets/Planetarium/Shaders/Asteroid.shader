// Камни пояса астероидов: GPU instancing (Graphics.RenderMeshInstanced), плоское освещение от Солнца
// + слабое собственное свечение для читаемости на чёрном фоне. _Fade — затухание в режиме фокуса.
Shader "Planetarium/Asteroid"
{
    Properties
    {
        _Color ("Цвет", Color) = (0.62,0.56,0.5,1)
        _Glow ("Собственное свечение", Range(0,1)) = 0.22
        _SunIntensity ("Яркость солнечного света", Range(0,3)) = 1.1
        _Fade ("Затухание", Range(0,1)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-110" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "Asteroid"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Glow;
                half _SunIntensity;
                half _Fade;
            CBUFFER_END

            float4 _PlanetariumSunPos;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float3 l = normalize(_PlanetariumSunPos.xyz - posWS + 1e-5);
                half ndl = saturate(dot(n, l) * 0.8 + 0.2);
                // Небольшой разброс оттенка по экземплярам — от позиции, без доп. данных
                half var = frac(sin(dot(floor(posWS * 211.0), float3(12.9898, 78.233, 45.164))) * 43758.5453);
                o.color = _Color.rgb * (0.8 + 0.4 * var) * (ndl * _SunIntensity + _Glow);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                return half4(i.color, _Fade);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
