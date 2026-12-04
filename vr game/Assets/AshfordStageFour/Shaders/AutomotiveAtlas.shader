Shader "CarRepair/Ashford Automotive Atlas"
{
    Properties
    {
        [MainTexture] _BaseMap("Base colour", 2D) = "white" {}
        [MainColor] _BaseColor("Tint and face opacity", Color) = (1,1,1,1)
        [NoScaleOffset] _MetallicGlossMap("Metal / occlusion / clear coat / smoothness", 2D) = "white" {}
        [Normal][NoScaleOffset] _BumpMap("Tangent-space normal", 2D) = "bump" {}
        _BumpScale("Normal strength",Range(0,1)) = 1
        _Metallic("Metallic scale",Range(0,1)) = 1
        _Smoothness("Smoothness scale",Range(0,1)) = 1
        _ClearCoatMask("Coat scale",Range(0,1)) = 1
        _ClearCoatSmoothness("Coat smoothness",Range(0,1)) = .94
        _Cutoff("Grazing-angle opacity",Range(0,1)) = .68
        [HideInInspector] _Surface("Surface type",Float)=0
        [HideInInspector] _SrcBlend("Source blend",Float)=1
        [HideInInspector] _DstBlend("Destination blend",Float)=0
        [HideInInspector] _ZWrite("Depth write",Float)=1
        [HideInInspector] _Cull("Cull",Float)=2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "UniversalMaterialType"="ComplexLit" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForwardOnly" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LitPassVertex
            #pragma fragment AtlasFragment
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ASHFORD_FLUTED
            #pragma shader_feature_local_fragment _CLEARCOAT
            #pragma shader_feature_local_fragment _ALPHAPREMULTIPLY_ON
            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            half4 AtlasFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 base = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.uv)*_BaseColor;
                half4 mask = SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_MetallicGlossMap,input.uv);
                SurfaceData surface = (SurfaceData)0;
                surface.albedo=base.rgb;
                surface.metallic=mask.r*_Metallic;
                surface.occlusion=mask.g;
                surface.smoothness=mask.a*_Smoothness;
                float2 normalUV=input.uv;
                #if defined(_ASHFORD_FLUTED)
                    normalUV=saturate((frac(input.uv*2)-.0625)/.875);
                #endif
                surface.normalTS=SampleNormal(normalUV,TEXTURE2D_ARGS(_BumpMap,sampler_BumpMap),_BumpScale);
                surface.clearCoatMask=mask.b*_ClearCoatMask;
                surface.clearCoatSmoothness=_ClearCoatSmoothness;
                InputData data;
                InitializeInputData(input,surface.normalTS,data);
                surface.alpha=base.a;
                #if defined(_ALPHAPREMULTIPLY_ON)
                    half ndv=saturate(dot(data.normalWS,data.viewDirectionWS));
                    surface.alpha=lerp(base.a,_Cutoff,Pow4(1-ndv)*(1-ndv));
                #endif
                half4 color=UniversalFragmentPBR(data,surface);
                color.rgb=MixFog(color.rgb,data.fogCoord);
                return color;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
