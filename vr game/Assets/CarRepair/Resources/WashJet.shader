Shader "CarRepair/Wash Jet"
{
    Properties { _ImpactMist ("Impact mist", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off
            Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _ImpactMist;
            CBUFFER_END
            struct A { float4 vertex:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 clip:SV_POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A v)
            {
                V o=(V)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.clip=TransformObjectToHClip(v.vertex.xyz); o.color=v.color; o.uv=v.uv;
                return o;
            }
            half4 frag(V i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if(_ImpactMist>.5)
                {
                    float2 disc=i.uv*2-1;
                    half falloff=saturate(1-dot(disc,disc));
                    return half4(i.color.rgb,i.color.a*falloff*falloff);
                }
                half center=saturate(1-abs(i.uv.y*2-1));
                half ripple=.65+.35*sin(i.uv.x*110-i.uv.y*45-_Time.y*95);
                return half4(i.color.rgb,i.color.a*center*ripple);
            }
            ENDHLSL
        }
    }
}
