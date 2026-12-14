// Солнце: яркое собственное свечение по текстуре, лёгкое потемнение к краю диска и горячий ободок.
// _Dim снижает яркость в режиме фокуса (чтобы не слепило), _Fade — затухание.
Shader "Planetarium/Sun"
{
    Properties
    {
        _BaseMap ("Текстура", 2D) = "white" {}
        _Tint ("Оттенок", Color) = (1,0.92,0.75,1)
        _Intensity ("Яркость", Range(0,4)) = 1.6
        _LimbDarkening ("Потемнение к краю", Range(0,1)) = 0.35
        _RimColor ("Цвет короны у края", Color) = (1,0.65,0.25,1)
        _RimIntensity ("Яркость края", Range(0,4)) = 1.2
        _Highlight ("Наведение", Range(0,1)) = 0
        _Dim ("Приглушение", Range(0,1)) = 0
        _Fade ("Затухание", Range(0,1)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "Sun"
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
                half4 _Tint;
                half _Intensity;
                half _LimbDarkening;
                half4 _RimColor;
                half _RimIntensity;
                half _Highlight;
                half _Dim;
                half _Fade;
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
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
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
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                float3 n = normalize(i.normalWS);
                float3 vdir = normalize(i.viewDirWS);
                half mu = saturate(dot(n, vdir));
                half limb = lerp(1.0 - _LimbDarkening, 1.0, mu);
                half fres = pow(1.0 - mu, 2.5);
                half brightness = _Intensity * (1.0 - _Dim);
                half3 color = tex * _Tint.rgb * brightness * limb + _RimColor.rgb * fres * (_RimIntensity * (1.0 - 0.5 * _Dim) + _Highlight * 1.2);
                return half4(color, _Fade);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
