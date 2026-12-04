Shader "CarRepair/Sedan Wash Mud"
{
    Properties
    {
        _Rinse ("Rinse volume", 3D) = "black" {}
        _DoorRunoff ("Door runoff", 2D) = "black" {}
        _VolumeMin ("Volume origin", Vector) = (0,0,0,0)
        _VolumeInvSize ("Inverse volume size", Vector) = (1,1,1,1)
        _Deposits ("Earth, droplets, runs, grit", 2D) = "gray" {}
        _Film ("Adhesion", Range(0,1)) = 1
        _Residue ("Remaining film", Range(0,1)) = 1
        _FrontArch ("Front arch center and radii", Vector) = (0.8,0.45,0.33,0.33)
        _RearArch ("Rear arch center and radii", Vector) = (3.6,0.45,0.33,0.33)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            Offset -1, -1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE3D(_Rinse);
            SAMPLER(sampler_Rinse);
            TEXTURE2D(_DoorRunoff);
            SAMPLER(sampler_DoorRunoff);
            TEXTURE2D(_Deposits);
            SAMPLER(sampler_Deposits);
            CBUFFER_START(UnityPerMaterial)
                float4 _VolumeMin;
                float4 _VolumeInvSize;
                float4 _FrontArch;
                float4 _RearArch;
                float _Film;
                float _Residue;
                float4x4 _WorldToClosedPanel;
            CBUFFER_END
            struct Attributes
            {
                float4 positionOS : POSITION;
                half3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.world = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.world + o.normalWS * .0012);
                return o;
            }
            half archFan(float z,float y)
            {
                half along=smoothstep(-.25,.04,z)*(1-smoothstep(.48,1.15,z));
                half lift=y-(.42+.38*z);
                return along*exp2(-14*lift*lift);
            }
            half archLip(float2 zy, float4 wheel)
            {
                float2 local=(zy-wheel.xy)/wheel.zw;
                return (1-smoothstep(.09,.67,abs(length(local)-1.16)))
                    *smoothstep(-.75,-.15,local.y);
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 position = mul(_WorldToClosedPanel,float4(i.world,1)).xyz - _VolumeMin.xyz;
                float3 uvw = position * _VolumeInvSize.xyz;
                half2 surface = SAMPLE_TEXTURE3D(_Rinse,sampler_Rinse,saturate(uvw)).rg;
                half clean = surface.r;
                half3 normal=normalize(i.normalWS);
                half3 depositNormal=normalize(mul((float3x3)_WorldToClosedPanel,normal));
                half3 w=abs(depositNormal);
                w=w*w*w*w;
                w/=max(.0001,w.x+w.y+w.z);
                half4 marks=SAMPLE_TEXTURE2D(_Deposits,sampler_Deposits,position.zy*.82)*w.x
                           + SAMPLE_TEXTURE2D(_Deposits,sampler_Deposits,position.xz*float2(1.2,.65)+.29)*w.y
                           + SAMPLE_TEXTURE2D(_Deposits,sampler_Deposits,position.xy*.82+.64)*w.z;
                // The arch plumes climb and trail off behind each wheel. Glass carries
                // a translucent film and small runs, not the dense lower-door crust.
                half vertical=saturate(1-abs(depositNormal.y));
                half low=1-smoothstep(.29,.77,position.y);
                half rocker=vertical*(1-smoothstep(.33,.53,position.y));
                half side=vertical*smoothstep(.25,.45,abs(uvw.x-.5));
                half arch=side*max(archFan(position.z-_FrontArch.x,position.y),
                                   archFan(position.z-_RearArch.x,position.y));
                half4 plume=SAMPLE_TEXTURE2D(_Deposits,sampler_Deposits,
                    float2(position.z*.86,(position.y-position.z*.42)*2.6)+.37);
                half4 rivulets=SAMPLE_TEXTURE2D(_Deposits,sampler_Deposits,
                    float2(position.z+position.x*.24,position.y*.42)*1.34+.13);
                // A continuous silt veil leaves the underlying paint visible.
                // Thick splashes cluster near the tyres instead of camouflaging the roof.
                half veil=.018+.11*low+.022*vertical+.054*(marks.r-.5);
                half grit=saturate((marks.r-.25)*1.5);
                half spray=arch*(.06+.31*smoothstep(.36,.88,plume.r)+.14*plume.g);
                half runs=side*smoothstep(.48,.88,rivulets.b)*(.035+.08*low);
                half thickness=saturate(veil+low*vertical*(.06+.22*grit)+rocker*.12+
                    spray+runs+marks.g*(.027+.18*low+.12*arch));
                half diffuse=.63+.37*saturate(dot(normal,normalize(half3(-.35,.8,-.45))));
                half wet=saturate(rocker*.76+low*vertical*.21+arch*plume.r*.34);
                half dry=saturate(.67+.37*(marks.a-.5)+marks.g*.19-wet*.64);
                half3 dirt=lerp(half3(.043,.034,.027),half3(.235,.190,.144),dry);
                // Moist clay packs against the lip and breaks into clods up the door.
                half lip=max(archLip(position.zy,_FrontArch),archLip(position.zy,_RearArch));
                half brokenEdge=(plume.r-.5)*.23+(marks.g-.3)*.09;
                half skirt=1-smoothstep(.35,.66,position.y-brokenEdge);
                half load=side*saturate(skirt+.98*lip+.52*arch);
                half clay=load*smoothstep(.30,.79,.60*marks.r+.37*plume.r+.29*marks.g+.22*load);
                half relief=smoothstep(.25,.79,marks.r*.60+marks.a*.40);
                // Light the raised edges of the clumps from above. Sample in metres
                // so the ridges stay fixed to the panel when the player moves.
                float2 clayUV=position.zy*1.65+float2(.19,.53);
                half4 grain=SAMPLE_TEXTURE2D(_Deposits,sampler_Deposits,clayUV);
                half4 neighbour=SAMPLE_TEXTURE2D(_Deposits,sampler_Deposits,clayUV+float2(.004,.012));
                half ridge=dot(grain.ra-neighbour.ra,half2(1.25,.62));
                half3 clayColor=lerp(half3(.076,.056,.037),half3(.29,.222,.158),
                    saturate(relief*.75+marks.g*.30+.12-rocker*.18));
                clayColor*=clamp(1+ridge,.64,1.32);
                half crust=saturate(clay*1.38);
                half coating=lerp(thickness,.78,crust);
                // Let clumps break up the spray's feathered edge. A direct hit
                // always clears the paint completely on the first pass.
                half margin=clean*(1-clean);
                half rinsed=saturate(clean+margin*crust*(.5-grain.r)*2.8);
                float flank=step(.5,uvw.x);
                // Small deviations follow the panel texture. The flow map is transported
                // in world vertical, independent of the headset and the door's mesh UVs.
                float wander=(rivulets.r-.5)*.003;
                float2 runoffUV=float2(uvw.z+wander,(clamp(uvw.y,.00625,.99375)+flank)*.5);
                half2 runoff=SAMPLE_TEXTURE2D(_DoorRunoff,sampler_DoorRunoff,runoffUV).rg*side;
                // Running water can change the tint of existing mud, but cannot deposit
                // a new opaque layer on lightly soiled or already rinsed paint.
                half remaining=saturate(coating*_Film*_Residue*(1-rinsed));
                half dirtAlpha=remaining*(1-saturate(runoff.g));
                half slurry=smoothstep(.006,.40,runoff.r)*dirtAlpha;
                half water=smoothstep(.015,.77,surface.g)*rinsed*step(.99,_Film);
                clip(max(dirtAlpha,water)-.004);
                half3 baseColor=lerp(dirt,clayColor,crust)*diffuse;
                half3 liquid=lerp(half3(.103,.079,.056),half3(.257,.199,.133),runoff.r)*diffuse;
                half3 pigment=liquid*slurry+baseColor*(dirtAlpha-slurry);
                half alpha=dirtAlpha;
                if(water>.004)
                {
                    half3 view=GetWorldSpaceNormalizeViewDir(i.world);
                    half3 reflected=reflect(-view,normal);
                    half3 room=GlossyEnvironmentReflection(reflected,i.world,.11h,1.0h,GetNormalizedScreenSpaceUV(i.positionCS));
                    half grazing=1-saturate(dot(view,normal));
                    half specular=.055h+.115h*grazing*grazing*grazing;
                    Light key=GetMainLight();
                    half glint=pow(saturate(dot(reflected,key.direction)),96);
                    half strength=water*(1-dirtAlpha);
                    pigment+=strength*specular*(room+key.color*glint);
                    alpha+=strength*specular;
                }
                return half4(pigment/max(alpha,.0001h),alpha);
            }
            ENDHLSL
        }
    }
}
