Shader "CarRepair/Workshop Menu Cover"
{
    Properties
    {
        [MainTexture] _BaseMap ("Workshop photograph", 2D) = "black" {}
        [MainColor] _BaseColor ("Print tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
            CBUFFER_END
            struct Input
            {
                float4 pos : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output Vert(Input i)
            {
                Output o = (Output)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=TransformObjectToHClip(i.pos.xyz);
                o.uv=i.uv;
                return o;
            }
            half4 Frag(Output i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half4 c=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv*_BaseMap_ST.xy+_BaseMap_ST.zw);
                half edge=smoothstep(0.0,0.07,i.uv.x)*(1.0-smoothstep(0.95,1.0,i.uv.x))
                    *smoothstep(0.0,0.04,i.uv.y)*(1.0-smoothstep(0.96,1.0,i.uv.y));
                half3 face=half3(0.013h,0.016h,0.018h);
                return half4(lerp(face,c.rgb*_BaseColor.rgb*.94h,edge),_BaseColor.a);
            }
            ENDHLSL
        }
    }
}
