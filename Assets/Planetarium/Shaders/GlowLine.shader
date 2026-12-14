// Тонкая светящаяся линия (орбиты, луч контроллера). Аддитивная, полупрозрачная.
// Края сглажены альфа-градиентом поперёк ширины (UV.y у LineRenderer идёт от 0 до 1 поперёк линии),
// поэтому линия постоянной ширины не мерцает и не «лесенкой».
Shader "Planetarium/GlowLine"
{
    Properties
    {
        _Color ("Цвет", Color) = (0.5,0.7,1,0.6)
        _Intensity ("Яркость", Range(0,4)) = 1
        _EdgeSoftness ("Мягкость краёв", Range(0.05,1)) = 0.6
        _Fade ("Затухание", Range(0,1)) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            Name "GlowLine"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha One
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
                half _EdgeSoftness;
                half _Fade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half across = abs(i.uv.y * 2.0 - 1.0);        // 0 по центру линии, 1 на краю
                half edge = 1.0 - smoothstep(1.0 - _EdgeSoftness, 1.0, across);
                half core = 1.0 - smoothstep(0.0, 0.35, across); // яркая сердцевина = «свечение»
                half a = _Color.a * i.color.a * edge * _Fade;
                half3 c = _Color.rgb * i.color.rgb * _Intensity * (1.0 + core * 0.6);
                return half4(c, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
