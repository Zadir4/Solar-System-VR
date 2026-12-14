// Планета: текстура модели + освещение от Солнца + мягкое собственное свечение (ночная сторона не уходит в черноту)
// + френелевский ободок цвета атмосферы. _Fade — затухание (прозрачность), _Highlight — усиление ободка при наведении.
// Освещение считается от глобальной позиции Солнца _PlanetariumSunPos (её задаёт SolarSystemRoot), без URP-лайтов:
// дёшево для Quest и одинаково на всех уровнях качества.
Shader "Planetarium/PlanetGlow"
{
    Properties
    {
        _BaseMap ("Текстура", 2D) = "white" {}
        _BaseColor ("Цвет", Color) = (1,1,1,1)
        _GlowColor ("Цвет собственного свечения", Color) = (1,1,1,1)
        _GlowIntensity ("Собственное свечение", Range(0,2)) = 0.25
        _Ambient ("Фоновая подсветка", Range(0,1)) = 0.04
        _SunIntensity ("Яркость солнечного света", Range(0,3)) = 1.15
        _Wrap ("Мягкость терминатора", Range(0,1)) = 0.15
        _RimColor ("Цвет ободка", Color) = (0.5,0.7,1,1)
        _RimIntensity ("Яркость ободка", Range(0,4)) = 1
        _RimPower ("Резкость ободка", Range(0.5,8)) = 3
        _HighlightBoost ("Усиление при наведении", Range(0,4)) = 1.6
        _Fade ("Затухание", Range(0,1)) = 1
        _Highlight ("Наведение", Range(0,1)) = 0
        _FocusLight ("Свет фокуса", Range(0,1)) = 0
        _FocusLightDir ("Направление света фокуса", Vector) = (0,0,-1,0)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "PlanetGlow"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half4 _GlowColor;
                half _GlowIntensity;
                half _Ambient;
                half _SunIntensity;
                half _Wrap;
                half4 _RimColor;
                half _RimIntensity;
                half _RimPower;
                half _HighlightBoost;
                half _Fade;
                half _Highlight;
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
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
                float3 lightDirWS : TEXCOORD3;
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
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewDirWS = GetWorldSpaceViewDir(posWS);
                // Направление на Солнце считаем от центра тела: освещение одинаково по всей сфере
                float3 centerWS = TransformObjectToWorld(float3(0,0,0));
                float3 toSun = _PlanetariumSunPos.xyz - centerWS;
                toSun = dot(toSun, toSun) > 1e-8 ? normalize(toSun) : float3(0,1,0);
                o.lightDirWS = normalize(lerp(toSun, normalize(_FocusLightDir.xyz + 1e-5), _FocusLight));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                float3 n = normalize(i.normalWS);
                float3 vdir = normalize(i.viewDirWS);
                float3 l = normalize(i.lightDirWS);

                // Lambert с небольшим «обёртыванием» — мягкий терминатор
                half ndl = saturate((dot(n, l) + _Wrap) / (1.0 + _Wrap));
                half3 lit = albedo * (ndl * _SunIntensity + _Ambient);
                half3 glow = albedo * _GlowColor.rgb * _GlowIntensity;

                // Френелевский ободок (атмосфера), сильнее на освещённой стороне и при наведении
                half fres = pow(1.0 - saturate(dot(n, vdir)), _RimPower);
                half rimStrength = _RimIntensity * (0.55 + 0.45 * saturate(dot(n, l) + 0.5)) + _Highlight * _HighlightBoost;
                half3 rim = _RimColor.rgb * fres * rimStrength;

                half3 color = lit + glow + rim;
                return half4(color, _Fade * _BaseColor.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
