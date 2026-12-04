using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
namespace CarRepair.Editor
{
    public static class FleetArtImport
    {
        public static void Run()
        {
            string dir=Path.Combine(Environment.GetEnvironmentVariable("WORKSHOP_EVIDENCE"),"Exchange");
            var catalog=WorkshopFleetArt.Catalog();
            foreach(var spec in catalog.meshes)
            {
                using(var reader=new BinaryReader(File.OpenRead(Path.Combine(dir,spec.name+".bin"))))
                {
                    int count=reader.ReadInt32(), sub=reader.ReadInt32();
                    var pos=new Vector3[count];var normals=new Vector3[count];var uv=new Vector2[count];
                    Vector3 ReadVector()=>new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    for(int i=0;i<count;i++)
                    {pos[i]=ReadVector();normals[i]=ReadVector();uv[i]=new Vector2(reader.ReadSingle(),reader.ReadSingle());}
                    var mesh=new Mesh {name=spec.name,indexFormat=count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                    mesh.vertices=pos;mesh.normals=normals;mesh.uv=uv;mesh.subMeshCount=sub;
                    for(int s=0;s<sub;s++)
                    {var indices=new int[reader.ReadInt32()];for(int j=0;j<indices.Length;j++)indices[j]=reader.ReadInt32();mesh.SetTriangles(indices,s);}
                    mesh.RecalculateBounds();mesh.RecalculateTangents();
                    WorkshopFleetArt.SaveAsset(mesh,spec.name+".asset");
                }
            }
            foreach(var spec in catalog.materials)
            {
                var m=new Material(Shader.Find("Universal Render Pipeline/Lit"));
                m.name=spec.name;
                Color color=new Color(spec.color[0],spec.color[1],spec.color[2],spec.color[3]);
                m.SetColor("_BaseColor",color);m.SetFloat("_Metallic",spec.metal);m.SetFloat("_Smoothness",1-spec.rough);
                if(color.a<.95f)
                {
                    m.SetOverrideTag("RenderType","Transparent");m.SetFloat("_Surface",1);m.SetFloat("_SrcBlend",5);m.SetFloat("_DstBlend",10);
                    m.SetFloat("_ZWrite",0);m.SetFloat("_Cull",0);m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.renderQueue=3000;
                }
                if(!string.IsNullOrEmpty(spec.atlas))
                {
                    Texture2D Texture(string name,bool srgb,bool normal)
                    {
                        string path=WorkshopFleetArt.Root+spec.atlas+name;
                        var importer=(TextureImporter)AssetImporter.GetAtPath(path);
                        importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
                        importer.sRGBTexture=srgb;importer.maxTextureSize=2048;importer.SaveAndReimport();
                        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                    }
                    m.SetColor("_BaseColor",Color.white);m.SetTexture("_BaseMap",Texture("-Paint.jpg",true,false));
                    m.SetTexture("_BumpMap",Texture("-Normal.png",false,true));m.EnableKeyword("_NORMALMAP");
                    m.SetTexture("_MetallicGlossMap",Texture("-Finish.png",false,false));m.EnableKeyword("_METALLICSPECGLOSSMAP");m.SetFloat("_Smoothness",1);
                }
                WorkshopFleetArt.SaveAsset(m,spec.name+".mat");
            }
            AssetDatabase.SaveAssets();WorkshopFleetArt.Install();
        }
    }
}
