Shader "CarRepair/Stage Zero Strip Light" {
 Properties { _Travel("Softbox travel",Float)=0 }
 SubShader {
  Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
  Pass {
   Tags { "LightMode"="SRPDefaultUnlit" }
   HLSLPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   struct App { float4 pos:POSITION; float3 normal:NORMAL; };
   struct Interp { float4 clip:SV_POSITION; float3 pos:TEXCOORD0; float3 normal:TEXCOORD1; };
   float _Travel;
   Interp vert(App v) {
    Interp o; o.pos=TransformObjectToWorld(v.pos.xyz);
    o.clip=TransformWorldToHClip(o.pos); o.normal=TransformObjectToWorldNormal(v.normal); return o;
   }
   half4 frag(Interp i):SV_Target {
    float3 n=normalize(i.normal), v=normalize(GetWorldSpaceViewDir(i.pos));
    float3 r=reflect(-v,n);
    // Intersect the reflected ray with the studio ceiling. The broad panels
    // remain in world space as the surface normal changes across the bonnet.
    float3 hit=i.pos+r*(3.1-i.pos.y)/max(.025,r.y);
    float across=hit.x+.36*hit.z-_Travel;
    float strips=1-smoothstep(.25,.44,abs(across+.90));
    strips+=.75*(1-smoothstep(.32,.57,abs(across-1.10)));
    strips*=smoothstep(.02,.20,r.y)*(1-smoothstep(4.8,6.6,abs(hit.z)));
    float lum=.13+.15*saturate(dot(n,normalize(float3(-.3,.9,.2))))+.39*strips;
    return half4(lum,lum,lum,1);
   }
   ENDHLSL
  }
 }
}