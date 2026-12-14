// Кольца Сатурна: плоский меш-кольцо с планарной UV под текстуру-«вид сверху» из модели.
// Прозрачность из яркости текстуры (чёрные промежутки прозрачны), освещение от Солнца с обеих сторон.
Shader "Planetarium/PlanetRing"
{
    Properties
    {
        _BaseMap ("Текстура (вид сверху)", 2D) = "white" {}
        _Tint ("Оттенок", Color) = (1,0.96,0.88,1)
        _Opacity ("Непрозрачность", Range(0,3)) = 1.6
        _Glow ("Собственное свечение", Range(0,1)) = 0.3
        _SunIntensity ("Яркость солнечного света", Range(0,3)) = 1.0
        _Highlight ("Наведение", Range(0,1)) = 0
        _Fade ("Затухание", Range(0,1)) = 1
        _FocusLight ("Свет фокуса", Range(0,1)) = 0
        _FocusLightDir ("Направление света фокуса", Vector) = (0,0,-1,0)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "PlanetRing"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _Tint;
                half _Opacity;
                half _Glow;
                half _SunIntensity;
                half _Highlight;
                half _Fade;
                half _FocusLight;
                float4 _FocusLightDir;
            CBUFFER_END

            float4 _PlanetariumSunPos;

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
                half ndl : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 posWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float3 centerWS = TransformObjectToWorld(float3(0,0,0));
                float3 toSun = normalize(_PlanetariumSunPos.xyz - centerWS + 1e-5);
                float3 l = normalize(lerp(toSun, normalize(_FocusLightDir.xyz + 1e-5), _FocusLight));
                // Кольцо тонкое: освещено с обеих сторон, но слабее при скользящем свете
                o.ndl = 0.35 + 0.65 * abs(dot(n, l));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                half lum = max(tex.r, max(tex.g, tex.b));
                half a = saturate(lum * _Opacity) * _Fade;
                half3 c = tex * _Tint.rgb * (i.ndl * _SunIntensity + _Glow) * (1.0 + _Highlight * 0.4);
                return half4(c, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
