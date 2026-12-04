Shader "Workshop/Engine Service Art"
{
    Properties
    {
        _MainTex ("Engine bay", 2D) = "white" {}
        _Beams ("Low beams",Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Beams;
            CBUFFER_END
            struct Attributes { float4 pos:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=TransformObjectToHClip(v.pos.xyz); o.uv=v.uv;
                return o;
            }
            float Lens(float2 uv)
            {
                float2 d=uv-float2(.088,.137);
                float2 p=float2(dot(d,float2(.61,-.79))/.134,dot(d,float2(.79,.61))/.045);
                return 1-smoothstep(.36,1,dot(p,p));
            }
            half4 Frag(Varyings i):SV_Target
            {
                half4 color=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                // Match the service sedan's navy enamel using the source paint hue.
                // Neutral aluminium, rubber, lens reflectors and red terminals retain their colour.
                half peak=max(color.g,color.b);
                half chroma=(min(color.g,color.b)-color.r)/max(peak,.001h);
                half teal=smoothstep(.13h,.34h,chroma) *
                    (1-smoothstep(.19h,.43h,abs(color.g-color.b)/max(peak,.001h)));
                #if defined(UNITY_COLORSPACE_GAMMA)
                    half3 enamel=peak*half3(.32h,.37h,.55h);
                #else
                    half3 enamel=peak*half3(.13h,.17h,.37h);
                #endif
                color.rgb=lerp(color.rgb,enamel,teal);
                float lamp=Lens(i.uv)*_Beams.x+Lens(float2(1-i.uv.x,i.uv.y))*_Beams.y;
                color.rgb+=lamp*half3(1.1,.81,.39);
                return color;
            }
            ENDHLSL
        }
    }
}

