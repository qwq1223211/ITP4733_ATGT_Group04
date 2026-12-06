Shader "CarRepair/SpatialGlassCard"
{
    Properties
    {
        _FillTop ("Fill Top", Color) = (0.09, 0.13, 0.17, 0.92)
        _FillBottom ("Fill Bottom", Color) = (0.05, 0.08, 0.11, 0.96)
        _BorderColor ("Border Color", Color) = (0.78, 0.87, 0.92, 0.22)
        _HighlightColor ("Top Rim Highlight", Color) = (0.95, 0.98, 1.0, 0.18)
        _CardMetrics ("Width, Height, Radius, Border", Vector) = (0.8, 0.5, 0.024, 0.0022)
        _Effect ("ShadowSpread, ShadowAlpha, Sheen, TopBarAlpha", Vector) = (0.014, 0.35, 0.08, 0.0)
        _AccentColor ("Accent Color", Color) = (0.95, 0.68, 0.25, 1.0)
        _ZWriteMode ("ZWrite", Float) = 0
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
        ZWrite [_ZWriteMode]
        ZTest LEqual

        Pass
        {
            Name "SpatialGlassCard"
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

            half4 _FillTop;
            half4 _FillBottom;
            half4 _BorderColor;
            half4 _HighlightColor;
            float4 _CardMetrics;
            float4 _Effect;
            half4 _AccentColor;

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

                float2 fullSize = max(_CardMetrics.xy, float2(0.001, 0.001));
                float shadowSpread = max(_Effect.x, 0.0);
                float2 cardSize = max(fullSize - shadowSpread * 2.0, float2(0.001, 0.001));
                float radius = clamp(_CardMetrics.z, 0.0, min(cardSize.x, cardSize.y) * 0.5);
                float border = max(_CardMetrics.w, 0.0);

                // Local position in meters relative to quad center
                float2 pos = (IN.uv - 0.5) * fullSize;
                float2 halfCard = cardSize * 0.5;
                float d = sdRoundedBox(pos, halfCard, radius);

                float aa = max(fwidth(d), 0.00035);

                // Soft ambient shadow outside card edge (slightly shifted down)
                float2 shadowPos = pos + float2(0.0, shadowSpread * 0.25);
                float ds = sdRoundedBox(shadowPos, halfCard, radius);
                float shadowMask = shadowSpread > 0.0001
                    ? (1.0 - smoothstep(-aa, shadowSpread, ds)) * _Effect.y
                    : 0.0;

                // Card body mask
                float bodyMask = 1.0 - smoothstep(-aa, aa, d);

                // Vertical gradient inside card
                float vGrad = saturate((pos.y + halfCard.y) / max(cardSize.y, 0.0001));
                float uGrad = saturate((pos.x + halfCard.x) / max(cardSize.x, 0.0001));
                half4 fill = lerp(_FillBottom, _FillTop, vGrad);

                // Subtle diagonal glass sheen + top ambient reflection
                float sheen = pow(saturate(1.0 - abs((uGrad * 0.65 + (1.0 - vGrad) * 0.85) - 0.55) * 2.1), 2.5);
                fill.rgb += _HighlightColor.rgb * (sheen * _Effect.z);

                // Crisp top inner bevel specular highlight (automotive glass rim feel)
                float innerEdge = smoothstep(-border * 3.0 - aa, -border * 0.4, d) * bodyMask;
                float topFactor = smoothstep(0.55, 0.98, vGrad);
                fill.rgb += _HighlightColor.rgb * (innerEdge * topFactor * _HighlightColor.a);

                // Optional top accent micro-stripe inside rounded card
                if (_Effect.w > 0.001)
                {
                    float barH = min(0.0038, cardSize.y * 0.05);
                    float barMask = smoothstep(halfCard.y - barH - aa, halfCard.y - barH + aa, pos.y) * bodyMask;
                    fill.rgb = lerp(fill.rgb, _AccentColor.rgb, barMask * _Effect.w);
                }

                // Crisp anti-aliased border inside edge
                float borderBand = (1.0 - smoothstep(-aa, aa, d)) * smoothstep(-border - aa, -border + aa, d);
                float borderGrad = lerp(0.65, 1.25, vGrad);
                half borderAlpha = saturate(_BorderColor.a * borderGrad) * borderBand;
                fill.rgb = lerp(fill.rgb, _BorderColor.rgb, borderAlpha);
                fill.a = max(fill.a, borderAlpha);

                // Composite body over soft drop shadow
                half4 outCol;
                half bodyA = fill.a * bodyMask;
                half shA = shadowMask * (1.0 - bodyMask);
                outCol.a = bodyA + shA * (1.0 - bodyA);
                outCol.rgb = outCol.a > 0.0001
                    ? (fill.rgb * bodyA) / outCol.a
                    : half3(0, 0, 0);

                if (outCol.a < 0.003) discard;
                return outCol;
            }
            ENDHLSL
        }
    }
}
