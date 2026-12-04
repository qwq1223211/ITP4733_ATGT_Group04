using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class StageZeroStudio
{
    const string Two="Assets/AshfordStageTwo";
    [Serializable] class FinishRecipe { public string name; public float[] rgba; public float roughness,metallic; }
    [Serializable] class GroupInfo { public string name; public int triangles,sourceMeshes; public string[] materials; }
    [Serializable] class AuthorInfo { public FinishRecipe[] recipes; public GroupInfo[] groups; public int authorMeshes,authorTriangles,exportMeshes,exportTriangles,authorMaterialSections,exportMaterialSections; }

    static Color Html(string hex){ColorUtility.TryParseHtmlString("#"+hex,out var c);return c;}
    static Material SurveyFinish(FinishRecipe r,Texture2D normal)
    {
        string path=Two+"/Materials/"+r.name+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
        Color c=new Color(r.rgba[0],r.rgba[1],r.rgba[2]).gamma;
        float metal=r.metallic,smooth=1-r.roughness,alpha=1;
        switch(r.name){
            case "clay": c=Html("6c3f40");metal=.12f;smooth=.47f;break;
            case "structure": c=Html("5f4947");metal=.16f;smooth=.36f;break;
            case "inside": c=Html("3f4242");metal=.28f;smooth=.32f;break;
            case "trim": c=Html("383637");metal=.04f;smooth=.38f;break;
            case "rubber": c=Html("302f2d");metal=0;smooth=.26f;break;
            case "rim": c=Html("a4a29f");metal=.70f;smooth=.62f;break;
            case "glass": c=Html("505e60");metal=.12f;smooth=.83f;alpha=.75f;break;
            case "LampClearFlutedGlass":c=Html("c7e1e8");metal=0;smooth=.91f;alpha=.17f;break;
            case "LampAmberFlutedGlass":c=Html("ff700d");metal=0;smooth=.84f;alpha=.45f;break;
            case "LampRedFlutedGlass":c=Html("cc1221");metal=0;smooth=.87f;alpha=.48f;break;
            case "LampReverseFlutedGlass":c=Html("e1ebe3");metal=0;smooth=.89f;alpha=.23f;break;
            case "LampReflectorAlloy":c=Html("d8dcde");metal=.86f;smooth=.82f;break;
            case "LampBrightBezel":c=Html("9a9c9e");metal=.78f;smooth=.73f;break;
            case "LampBlackHousing":c=Html("292d2e");metal=.08f;smooth=.39f;break;
            case "LampSealRubber":c=Html("201f20");metal=0;smooth=.24f;break;
            case "LampBulbCapsule":c=Html("f0dbb1");metal=.24f;smooth=.78f;break;
            case "LampContactBrass":c=Html("b08b4c");metal=.70f;smooth=.61f;break;
            case "LampAmberBacking":c=Html("c1540b");metal=.60f;smooth=.66f;break;
            case "LampRedBacking":c=Html("932331");metal=.53f;smooth=.65f;break;
            case "Door Petrol vinyl":c=Html("564945");metal=0;smooth=.42f;break;
            case "Door Woven teal cloth":c=Html("77665b");metal=0;smooth=.17f;break;
            case "Door Deep teal welting":c=Html("463a34");metal=0;smooth=.35f;break;
            case "Door Grained kick vinyl":c=Html("3b3330");metal=0;smooth=.28f;break;
        }
        c.a=alpha;m.SetColor("_BaseColor",c);m.SetFloat("_Metallic",metal);m.SetFloat("_Smoothness",smooth);
        if(alpha<1){
            m.SetFloat("_Surface",1);m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType","Transparent");m.renderQueue=(int)RenderQueue.Transparent;
            m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite",0);m.SetShaderPassEnabled("ShadowCaster",false);
        }
        if(r.name.StartsWith("Door ") && (r.name.Contains("vinyl") || r.name.Contains("cloth"))){
            var swatch=AssetDatabase.LoadAssetAtPath<Texture2D>(Two+"/Textures/"+(r.name.Contains("cloth")?"Door-weave.png":"Door-grain.png"));
            if(!swatch)throw new InvalidDataException("Missing upholstery swatch");
            m.SetTexture("_BumpMap",swatch);m.SetFloat("_BumpScale",r.name.Contains("cloth")?.47f:.27f);m.EnableKeyword("_NORMALMAP");
        } else if(r.name.Contains("FlutedGlass")){
            if(!normal)throw new InvalidDataException("Missing imported optical normal.");
            m.SetTexture("_BumpMap",normal);m.SetFloat("_BumpScale",.7f);m.EnableKeyword("_NORMALMAP");
        }
        EditorUtility.SetDirty(m);return m;
    }

    // A small mipmapped inspection environment lets lamp bowls reflect broad ceiling strips.
    static Cubemap StudioReflection()
    {
        string path=Two+"/Materials/Inspection-reflection.asset";
        var map=AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        if(map)return map;
        map=new Cubemap(128,TextureFormat.RGBAHalf,true);
        foreach(CubemapFace face in new[]{CubemapFace.PositiveX,CubemapFace.NegativeX,CubemapFace.PositiveY,
            CubemapFace.NegativeY,CubemapFace.PositiveZ,CubemapFace.NegativeZ}){
            int w=map.width;var pixels=new Color[w*w];
            for(int y=0;y<w;y++)for(int x=0;x<w;x++){
                float u=2*(x+.5f)/w-1,v=2*(y+.5f)/w-1;
                Vector3 d;
                switch(face){
                    case CubemapFace.PositiveX:d=new Vector3(1,-v,-u);break;
                    case CubemapFace.NegativeX:d=new Vector3(-1,-v,u);break;
                    case CubemapFace.PositiveY:d=new Vector3(u,1,v);break;
                    case CubemapFace.NegativeY:d=new Vector3(u,-1,-v);break;
                    case CubemapFace.PositiveZ:d=new Vector3(u,-v,1);break;
                    default:d=new Vector3(-u,-v,-1);break;
                }
                d.Normalize();
                float strip(float h,float w0)=>Mathf.Exp(-Mathf.Pow((d.y-h)/w0,4));
                float val=.06f+.16f*Mathf.Max(d.y,0)+.9f*strip(.29f,.048f)*Mathf.SmoothStep(.1f,1,Mathf.Abs(d.x))+
                    .61f*strip(.62f,.10f)*Mathf.Clamp01(d.z+1)+.07f*strip(-.2f,.09f);
                pixels[y*w+x]=new Color(val*.99f,val,val*1.02f);
            }
            map.SetPixels(pixels,face);
        }
        map.Apply(true);AssetDatabase.CreateAsset(map,path);return map;
    }
}
