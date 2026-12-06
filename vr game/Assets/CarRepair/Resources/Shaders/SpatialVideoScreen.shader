Shader "CarRepair/SpatialVideoScreen"
{
    Properties
    {
        _MainTex ("Video Feed", 2D) = "black" {}
        _CardMetrics ("Width, Height, Radius, Border", Vector) = (0.72, 0.405, 0.016, 0.002)
        _BorderColor ("Border Color", Color) = (0.82, 0.90, 0.95, 0.24)
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Vignette ("Vignette Strength", Float) = 0.22
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        ZTest LEqual

        Pass
        {
            Name "SpatialVideoScreen"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _CardMetrics;
            half4 _BorderColor;
            half4 _Tint;
            float _Vignette;

            float sdRoundedBox(float2 p, float2 b, float r)
            {
                float2 q = abs(p) - b + r;
                return min(max(q.x, q.y), 0.0) + length(max(q, 0.0)) - r;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 size = max(_CardMetrics.xy, float2(0.001, 0.001));
                float radius = clamp(_CardMetrics.z, 0.0, min(size.x, size.y) * 0.5);
                float border = max(_CardMetrics.w, 0.0);

                float2 pos = (IN.uv - 0.5) * size;
                float d = sdRoundedBox(pos, size * 0.5, radius);
                float aa = max(fwidth(d), 0.00035);
                float mask = 1.0 - smoothstep(-aa, aa, d);
                if (mask < 0.003) discard;

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv) * _Tint;

                // Very subtle vignette without darkening the video feed
                float2 centered = (IN.uv - 0.5) * 2.0;
                float vig = 1.0 - dot(centered, centered) * _Vignette * 0.16;
                tex.rgb *= saturate(vig);

                // Crisp inner frame border
                float borderBand = mask * smoothstep(-border - aa, -border + aa, d);
                tex.rgb = lerp(tex.rgb, _BorderColor.rgb, borderBand * _BorderColor.a);

                return half4(tex.rgb, mask * _Tint.a);
            }
            ENDHLSL
        }
    }
}
