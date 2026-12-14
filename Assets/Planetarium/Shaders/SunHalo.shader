// Мягкий аддитивный ореол Солнца. Квад разворачивается к камере в вершинном шейдере (billboard),
// размер — масштаб объекта. Градиент процедурный, без текстуры.
Shader "Planetarium/SunHalo"
{
    Properties
    {
        _Color ("Цвет", Color) = (1,0.7,0.35,1)
        _Intensity ("Яркость", Range(0,4)) = 0.9
        _Falloff ("Спад", Range(0.5,8)) = 2.6
        _CoreSize ("Размер диска (доля)", Range(0,1)) = 0.22
        _Dim ("Приглушение", Range(0,1)) = 0
        _Fade ("Затухание", Range(0,1)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "SunHalo"
            Tags { "LightMode"="UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
                half _Falloff;
                half _CoreSize;
                half _Dim;
                half _Fade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 centerWS = TransformObjectToWorld(float3(0,0,0));
                float size = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
                // Оси камеры из матрицы вида (строки 0 и 1 — right и up в мировых координатах)
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                float3 posWS = centerWS + (v.positionOS.x * right + v.positionOS.y * up) * size;
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float d = length(i.uv - 0.5) * 2.0;           // 0 в центре, 1 на краю квада
                float outer = saturate((d - _CoreSize) / (1.0 - _CoreSize));
                half glow = pow(saturate(1.0 - outer), _Falloff) * step(d, 1.0);
                half3 c = _Color.rgb * glow * _Intensity * (1.0 - _Dim) * _Fade;
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
