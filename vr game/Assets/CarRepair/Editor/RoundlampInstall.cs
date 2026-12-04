using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
namespace CarRepair.Editor
{
    public static class RoundlampInstall
    {
        const string Folder="Assets/CarRepair/Models/RoundlampSedan/";
        const string Car="Assets/CarRepair/Prefabs/Vehicles/ServiceSedan_Salvage.prefab";
        [Serializable] class Part {public string name; public string[] slots;}
        [Serializable] class HingePair { public string lower,upper; public Vector3 @base,elbow,top; }
        [Serializable] class Hinges { public HingePair[] pairs; }
        [Serializable] class PartList {public Part[] parts;}

        static T Save<T>(T value,string name) where T:Object
        {
            var path=Folder+name;
            var old=AssetDatabase.LoadAssetAtPath<T>(path);
            if(!old){AssetDatabase.CreateAsset(value,path);return value;}
            EditorUtility.CopySerialized(value,old);EditorUtility.SetDirty(old);Object.DestroyImmediate(value);
            return old;
        }
        static Texture2D Texture(string file,bool normal=false,bool linear=false)
        {
            var path=Folder+file;var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
            importer.sRGBTexture=!normal && !linear;importer.maxTextureSize=2048;importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
        static Mesh Load(string path,Matrix4x4 local,bool skin)
        {
            using(var rd=new BinaryReader(File.OpenRead(path)))
            {
                int count=rd.ReadInt32(),groups=rd.ReadInt32();
                var points=new Vector3[count];var normals=new Vector3[count];var uv=new Vector2[count];
                var normalMatrix=local.inverse.transpose;
                Vector3 Read()=>new Vector3(rd.ReadSingle(),rd.ReadSingle(),rd.ReadSingle());
                for(int i=0;i<count;i++){points[i]=local.MultiplyPoint3x4(Read());normals[i]=normalMatrix.MultiplyVector(Read()).normalized;uv[i]=new Vector2(rd.ReadSingle(),rd.ReadSingle());}
                var mesh=new Mesh {name="Roundlamp "+Path.GetFileNameWithoutExtension(path),indexFormat=count>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                mesh.vertices=points;mesh.normals=normals;mesh.uv=uv;mesh.subMeshCount=groups;
                for(int s=0;s<groups;s++)
                {
                    var ids=new int[rd.ReadInt32()];for(int j=0;j<ids.Length;j++)ids[j]=rd.ReadInt32();
                    if(local.determinant<0)for(int j=0;j<ids.Length;j+=3){int tmp=ids[j];ids[j]=ids[j+2];ids[j+2]=tmp;}
                    mesh.SetTriangles(ids,s);
                }
                mesh.RecalculateTangents();mesh.RecalculateBounds();
                if(skin){var zero=new Vector3[count];mesh.AddBlendShapeFrame("SalvageDamage",100,zero,null,null);}
                return mesh;
            }
        }
        static void Mark(Object target){EditorUtility.SetDirty(target);PrefabUtility.RecordPrefabInstancePropertyModifications(target);}
        static void Contact(Renderer target,Mesh mesh)
        {
            var child=target.transform.Find("Tool contact surface");
            if(!child){child=new GameObject("Tool contact surface").transform;child.SetParent(target.transform,false);}
            child.gameObject.layer=2;
            if(!child.TryGetComponent<MeshCollider>(out var col))col=child.gameObject.AddComponent<MeshCollider>();
            col.sharedMesh=mesh;Mark(col);
            if(!child.GetComponent<WorkshopToolSurface>())child.gameObject.AddComponent<WorkshopToolSurface>();
        }
        public static void Run()
        {
            var input=Environment.GetEnvironmentVariable("ROUNDLAMP_EXCHANGE");
            var parts=JsonUtility.FromJson<PartList>("{\"parts\":"+File.ReadAllText(Path.Combine(input,"parts.json"))+"}").parts;
            var hingeFile=Path.Combine(input,"hinges.json");
            var hinges=File.Exists(hingeFile)?JsonUtility.FromJson<Hinges>(File.ReadAllText(hingeFile)).pairs:Array.Empty<HingePair>();
            var linkPivots=new Dictionary<string,Vector3>();
            foreach(var pair in hinges){linkPivots.Add(pair.lower,pair.@base);linkPivots.Add(pair.upper,pair.elbow);}
            var finishes=new Dictionary<string,Material>();
            var paint=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="Roundlamp bodywork"};
            paint.SetTexture("_BaseMap",Texture("Enamel.jpg"));paint.SetTexture("_BumpMap",Texture("Normal.png",true));
            paint.SetTexture("_MetallicGlossMap",Texture("Finish.png",false,true));paint.SetFloat("_Smoothness",.78f);
            paint.EnableKeyword("_NORMALMAP");paint.EnableKeyword("_METALLICSPECGLOSSMAP");finishes.Add(paint.name,Save(paint,paint.name+".mat"));
            void Solid(string name,Color color,float metal,float polish)
            {var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name};m.SetColor("_BaseColor",color);m.SetFloat("_Metallic",metal);m.SetFloat("_Smoothness",polish);finishes.Add(name,Save(m,name+".mat"));}
            Solid("Hood inner steel",new Color32(82,72,66,255),.38f,.33f);Solid("Lamp gasket",new Color32(49,46,40,255),.23f,.38f);
            Solid("Rear lamp ruby",new Color32(151,30,22,255),.13f,.65f);Solid("Reverse lens",new Color32(190,180,152,255),.20f,.58f);
            Solid("Underfloor steel",new Color32(80,79,73,255),.48f,.38f);Solid("Axle iron",new Color32(59,56,51,255),.43f,.31f);Solid("Exhaust steel",new Color32(120,107,93,255),.61f,.36f);
            using(var edit=new PrefabUtility.EditPrefabContentsScope(Car))
            {
                var root=edit.prefabContentsRoot.transform;
                var original=root.GetComponentsInChildren<Renderer>(true);
                var byName=original.GroupBy(r=>r.name).ToDictionary(g=>g.Key,g=>g.First());
                var replaced=new HashSet<string>(parts.Select(q=>q.name));
                foreach(var renderer in original)
                {
                    bool oldExterior=renderer.name.StartsWith("JackingPoint_") || renderer.name=="Combined Fixed inner stampings" || renderer.name=="Combined Cabin fixed trim" || renderer.name.StartsWith("Headlamp upper tie panel") || renderer.name=="Radiator duct upper" || renderer.name=="Combined Fixed hinge hardware" || renderer.name=="Combined Moving hinge hardware" || renderer.transform.parent.name=="Exterior fittings" || renderer.name=="Shell_Liner" ||
                        renderer.name.StartsWith("Liner_") || renderer.name.StartsWith("Workshop Door_") || renderer.name=="Workshop Lamp covers";
                    if(oldExterior && !replaced.Contains(renderer.name)){renderer.enabled=false;Mark(renderer);}
                    if(oldExterior && !replaced.Contains(renderer.name) && WorkshopToolSurface.IsSedanPanel(renderer.name))
                    {var stop=renderer.transform.Find("Tool contact surface");if(!stop)stop=new GameObject("Tool contact surface").transform;
                        stop.SetParent(renderer.transform,false);stop.gameObject.SetActive(false);Mark(stop.gameObject);}
                }
                foreach(var spec in parts)
                {
                    if(!byName.TryGetValue(spec.name,out var renderer))
                    {
                        Transform parent;
                        if(spec.name=="Bonnet reinforcement")parent=byName["HoodPanel"].transform.parent;
                        else if(spec.name=="Engine bay inner panels" || linkPivots.ContainsKey(spec.name))parent=root;
                        else throw new InvalidDataException("Unknown sedan part: "+spec.name);
                        var detail=new GameObject(spec.name);
                        detail.transform.SetParent(parent,false);
                        detail.AddComponent<MeshFilter>();
                        renderer=detail.AddComponent<MeshRenderer>();
                        byName.Add(spec.name,renderer);
                    }
                    var tr=renderer.transform;
                    if(linkPivots.TryGetValue(spec.name,out var closedPivot))
                        tr.SetLocalPositionAndRotation(closedPivot,Quaternion.identity);
                    tr.gameObject.SetActive(true);Mark(tr.gameObject);renderer.enabled=true;
                    var skin=renderer as SkinnedMeshRenderer;
                    var mesh=Load(Path.Combine(input,spec.name+".bin"),tr.worldToLocalMatrix*root.localToWorldMatrix,skin);
                    mesh=Save(mesh,spec.name+".asset");
                    if(spec.name=="HoodPanel")
                    {
                        // Use the actual central rolled edge so the grip rises with the visible lid.
                        var lip=tr.Find("Bonnet lift point");
                        if(!lip){lip=new GameObject("Bonnet lift point").transform;lip.SetParent(tr,false);}
                        var frame=root.worldToLocalMatrix*tr.localToWorldMatrix;
                        var tip=mesh.vertices.Select(v=>frame.MultiplyPoint3x4(v))
                            .Where(v=>Mathf.Abs(v.x)<.09f).OrderByDescending(v=>v.z).First();
                        lip.position=root.TransformPoint(new Vector3(0,tip.y-.008f,tip.z));
                        Mark(lip);
                    }
                    if(skin){skin.sharedMesh=mesh;skin.localBounds=mesh.bounds;}
                    else {var mf=tr.GetComponent<MeshFilter>();mf.sharedMesh=mesh;Mark(mf);}
                    renderer.sharedMaterials=spec.slots.Select(name=>finishes[name]).ToArray();Mark(renderer);
                    if(WorkshopToolSurface.IsSedanPanel(spec.name) || spec.name.StartsWith("Door_",StringComparison.Ordinal) ||
                        spec.name=="Engine bay inner panels" || spec.name=="Bonnet reinforcement")Contact(renderer,mesh);
                }
                foreach(var pair in hinges)
                {
                    var lower=byName[pair.lower].transform;
                    if(!lower.TryGetComponent<BonnetHingeLinkage>(out var linkage))linkage=lower.gameObject.AddComponent<BonnetHingeLinkage>();
                    linkage.Configure(byName["HoodPanel"].transform.parent,byName[pair.upper].transform,pair.top);
                    Mark(linkage);
                }
                var cfg=new SerializedObject(root.GetComponent<ServiceVehicle>());
                cfg.FindProperty("intactFinish").objectReferenceValue=finishes["Roundlamp bodywork"];
                cfg.FindProperty("salvageFinish").objectReferenceValue=finishes["Roundlamp bodywork"];cfg.ApplyModifiedPropertiesWithoutUndo();Mark(cfg.targetObject);
            }
            AssetDatabase.SaveAssets();SedanWashPanelBake.Run();
        }
    }
}
