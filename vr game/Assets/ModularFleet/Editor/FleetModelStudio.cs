using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarRepair.Models;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

[CustomEditor(typeof(FleetAssembly))]
public class FleetAssemblyInspector : Editor
{
    public override void OnInspectorGUI()
    {
        var model=(FleetAssembly)target;
        EditorGUILayout.LabelField(model.Vehicle+"   /   "+model.Current,EditorStyles.boldLabel);
        foreach(FleetAssembly.Display v in Enum.GetValues(typeof(FleetAssembly.Display)))
            if((v!=FleetAssembly.Display.LowPressureTyre || model.Vehicle=="CourierVan") && (v!=FleetAssembly.Display.Replacement || model.Vehicle!="CourierVan"))
            if(GUILayout.Button(ObjectNames.NicifyVariableName(v.ToString()))) {
                Undo.RegisterFullObjectHierarchyUndo(model.gameObject,"Show vehicle assembly");
                model.Show(v); SceneView.RepaintAll();
            }
    }
}

public static class FleetModelStudio
{
    const string Folder="Assets/ModularFleet";
    static readonly string[] Cars={"Ashford64","MarlinHatch","CourierVan"};
    [Serializable] class Node { public string path,node; public bool mesh; }
    [Serializable] class Finish { public string name;public float[] rgb;public float alpha,metal,smooth;public bool paint; }
    [Serializable] class Data { public Node[] nodes; public Finish[] finishes; }
    static Camera camera;
    static string evidence;
    static Color LinearRGB(Finish f) => new Color(f.rgb[0],f.rgb[1],f.rgb[2],f.alpha).gamma;
    static void Materials(string car,Data data,Renderer[] renderers)
    {
        var all=new Dictionary<string,Material>();
        foreach(var f in data.finishes)
        {
            string path=Folder+"/Finishes/"+(f.paint?car+" enamel":f.name)+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
            m.SetColor("_BaseColor",f.paint?Color.white:LinearRGB(f));
            m.SetFloat("_Metallic",f.metal);m.SetFloat("_Smoothness",f.smooth);
            if(f.paint) m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"/Models/"+car+"-enamel.png"));
            if(f.alpha<.99f)
            {
                m.SetFloat("_Surface",1);m.SetFloat("_ZWrite",0);
                m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.SetOverrideTag("RenderType","Transparent");m.renderQueue=3000;
            }
            EditorUtility.SetDirty(m);all.Add(f.name,m);
        }
        foreach(var r in renderers) r.sharedMaterials=r.sharedMaterials.Select(m=>{
            if(!m || !all.TryGetValue(m.name,out var finish)) throw new Exception("Unresolved imported finish: "+(m?m.name:"null")+" on "+r.name);
            return finish;
        }).ToArray();
    }
    static Vector3 Offset(string path,Vector3 pos)
    {
        var s=path.Split('/'); if(s.Length<2)return Vector3.zero;
        if(s.Length>=3)
        {
            string leaf=s[s.Length-1];var dir=new Vector3(Mathf.Sign(pos.x),0,0);
            if(s[0]=="Running gear")return leaf=="Rim"?dir*.17f:leaf=="Fasteners"?dir*.40f:leaf=="Centre cap"?dir*.56f:Vector3.zero;
            if(s[1]=="Airbox")return Vector3.up*(leaf=="Lid"?.41f:leaf=="Cartridge"?.21f:0);
            if(s[0]=="Sides")return leaf=="Glass"?Vector3.up*.34f:leaf=="Trim board"?-dir*.21f:Vector3.zero;
            if(s[1]=="Dashboard" && s.Length==3)return Vector3.back*(leaf.Contains("switch")?.25f:.08f);
            return Vector3.zero;
        }
        switch(s[0])
        {
            case "Sides": return new Vector3(Mathf.Sign(pos.x)*1.05f,.15f,0);
            case "Nose": return s[1].Contains("onnet")?new Vector3(0,1.28f,.20f):
                s[1].Contains("Wing")?new Vector3(Mathf.Sign(pos.x)*.72f,.25f,.26f):new Vector3(pos.x*.3f,.12f,.80f);
            case "Tail": return new Vector3(pos.x*.40f,.36f,-.78f);
            case "Structure":return s[1]=="Roof"?Vector3.up*1.39f:Vector3.zero;
            case "Cabin":return new Vector3(pos.x*.88f,s[1]=="Windscreen"||s[1]=="Backlight"?1.08f:.43f,pos.z*.15f);
            case "Running gear":return new Vector3(Mathf.Sign(pos.x)*.99f,-.06f,0);
            case "Underbody":return new Vector3(pos.x*.30f,-.40f,0);
            case "Engine bay":return new Vector3(pos.x*.70f,.43f,.26f);
        }
        return Vector3.zero;
    }
    static FleetAssembly Build(string car)
    {
        string modelPath=Folder+"/Models/"+car+".fbx";
        var importer=(ModelImporter)AssetImporter.GetAtPath(modelPath);
        importer.preserveHierarchy=true;importer.importCameras=false;importer.importLights=false;importer.importAnimation=false;
        importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;importer.materialLocation=ModelImporterMaterialLocation.InPrefab;
        importer.SaveAndReimport();
        var root=new GameObject(car);
        var instance=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(modelPath),root.transform);
        PrefabUtility.UnpackPrefabInstance(instance,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        var data=JsonUtility.FromJson<Data>(File.ReadAllText(Folder+"/Models/"+car+".json"));
        var nodes=instance.GetComponentsInChildren<Transform>(true).ToDictionary(t=>t.name);
        var parts=data.nodes.ToDictionary(n=>n.path,n=>nodes[n.node]);
        var nose=parts["Nose/Bumper"].position-parts["Tail/Bumper"].position;
        instance.transform.rotation=Quaternion.FromToRotation(Vector3.ProjectOnPlane(nose,Vector3.up).normalized,Vector3.forward)*instance.transform.rotation;
        Materials(car,data,instance.GetComponentsInChildren<Renderer>(true));
        var layers=new List<FleetAssembly.Layer>();
        foreach(var n in data.nodes){
            var t=parts[n.path];
            if(n.mesh && !t.GetComponent<MeshFilter>())throw new Exception("Missing geometry "+n.path);
            layers.Add(new FleetAssembly.Layer{path=n.path,part=t,mount=t.localPosition,rotation=t.localRotation,separation=t.parent.InverseTransformVector(Offset(n.path,t.position))});
            t.name=n.path.Split('/').Last();
        }
        var review=root.AddComponent<FleetAssembly>();review.Bind(car,layers.ToArray());
        var prefab=PrefabUtility.SaveAsPrefabAsset(root,Folder+"/"+car+".prefab");
        Object.DestroyImmediate(root);
        return ((GameObject)PrefabUtility.InstantiatePrefab(prefab)).GetComponent<FleetAssembly>();
    }
    static void Light(string name,Vector3 rotation,float intensity,Color color)
    {
        var l=new GameObject(name).AddComponent<Light>();l.type=LightType.Directional;l.intensity=intensity;l.color=color;l.transform.rotation=Quaternion.Euler(rotation);
    }
    static void Lighting()
    {
        RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.82f,.85f,.90f);
        RenderSettings.ambientEquatorColor=new Color(.56f,.58f,.60f);RenderSettings.ambientGroundColor=new Color(.38f,.35f,.32f);
        RenderSettings.skybox=AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");RenderSettings.reflectionIntensity=.85f;DynamicGI.UpdateEnvironment();
        Light("Softbox",new Vector3(38,145,0),1.26f,new Color(1,.94f,.88f));
        Light("Fill",new Vector3(24,-42,0),.76f,new Color(.86f,.93f,1));
        Light("Overhead",new Vector3(70,31,0),.60f,Color.white);
        Light("Bounced floor light",new Vector3(-55,-10,0),.42f,new Color(.84f,.89f,1));
        camera=new GameObject("Assembly camera").AddComponent<Camera>();camera.tag="MainCamera";camera.orthographic=true;
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.29f,.33f,.36f);camera.nearClipPlane=.01f;camera.farClipPlane=100;
    }
    static Bounds BoundsOf(FleetAssembly m)
    {
        var rs=m.GetComponentsInChildren<Renderer>();var b=rs[0].bounds;
        foreach(var r in rs)b.Encapsulate(r.bounds);return b;
    }
    static void Aim(Vector3 target,Vector3 from,float span,Vector3 up)
    {
        camera.transform.position=target+from.normalized*12;camera.transform.rotation=Quaternion.LookRotation(-from,up);
        camera.orthographicSize=span;
    }
    static void Shot(string name,int width=1080,int height=750)
    {
        var rt=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32);
        var prev=RenderTexture.active;camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();
        File.WriteAllBytes(Path.Combine(evidence,name+".jpg"),tex.EncodeToJPG(93));Object.DestroyImmediate(tex);
        camera.targetTexture=null;RenderTexture.active=prev;RenderTexture.ReleaseTemporary(rt);
    }
    static void Capture(FleetAssembly m)
    {
        var prefix=m.Vehicle+"-";var dir=new Vector3(1.27f,.78f,1.65f);
        var normal=BoundsOf(m);if(normal.size.z<3 || normal.size.z>5 || normal.size.y>2.5f)throw new Exception("Invalid vehicle scale "+normal);
        foreach(var view in new[]{FleetAssembly.Display.Assembled,FleetAssembly.Display.OpenPanels,FleetAssembly.Display.Exploded,FleetAssembly.Display.OuterRemoved,FleetAssembly.Display.Replacement}){
            m.Show(view);var b=BoundsOf(m);var side=dir;
            if(view==FleetAssembly.Display.OuterRemoved)side.x=Mathf.Sign(m.Part("Sides/Front door R").position.x)*Mathf.Abs(side.x);
            Aim(b.center,side,view==FleetAssembly.Display.Exploded?2.49f:view==FleetAssembly.Display.OpenPanels?2.08f:1.66f,Vector3.up);Shot(prefix+view);
        }
        m.Show(FleetAssembly.Display.Assembled);
        var directions=new[]{Vector3.forward,Vector3.back,Vector3.left,Vector3.right,Vector3.up,Vector3.down};
        var names=new[]{"front","rear","left","right","top","bottom"};
        for(int i=0;i<directions.Length;i++){
            Aim(normal.center,directions[i],i<2?1.22f:i<4?normal.extents.z*.77f:normal.extents.z*1.1f,i>=4?Vector3.forward:Vector3.up);
            Shot(prefix+names[i]);
        }
        bool sedan=m.Vehicle==Cars[0],van=m.Vehicle==Cars[2];
        var focus=m.Part(sedan?"Engine bay/Airbox/Lower tray":van?"Running gear/Wheel RR":"Cabin/Dashboard/Fan switch").position;
        var angle=sedan?new Vector3(.60f,1.9f,.79f):van?(focus.x>0?Vector3.right:Vector3.left)+new Vector3(0,.15f,-.21f):new Vector3(.48f,.24f,-1);
        foreach(var v in new[]{FleetAssembly.Display.Assembled,FleetAssembly.Display.ServiceExposed,FleetAssembly.Display.ServiceRemoved}){
            m.Show(v);Aim(focus,angle,sedan?.36f:van?.57f:.21f,Vector3.up);
            // Use a production-distance camera inside the cabin, between the front seats and dashboard.
            if(!sedan&&!van)camera.transform.position=focus+angle.normalized*.64f;
            Shot(prefix+"detail-"+v);
        }
        for(int i=0;i<2;i++){m.Show(FleetAssembly.Display.Exploded);m.Show(FleetAssembly.Display.Assembled);}
        if(m.Layers.Any(l=>l.part.localPosition!=l.mount))throw new Exception("Assembly mount drift");
        File.WriteAllLines(Path.Combine(evidence,prefix+"checks.txt"),new[]{Application.unityVersion,m.Layers.Length+" named assembly nodes",m.GetComponentsInChildren<MeshFilter>().Length+" fitted mesh layers",normal.ToString(),"Two explode/restore cycles passed"});
        if(van){
            m.Show(FleetAssembly.Display.LowPressureTyre);Aim(focus,angle,.49f,Vector3.up);Shot(prefix+"fault-tyre");
            if(!m.Part("Running gear/Wheel RR/Loaded tyre").gameObject.activeInHierarchy || m.Part("Running gear/Wheel RR/Tyre").gameObject.activeInHierarchy)throw new Exception("Fault tyre selection");
        }
        IsolateEach(m);
    }
    static void IsolateEach(FleetAssembly m)
    {
        m.Show(FleetAssembly.Display.Assembled);
        foreach(var l in m.Layers)l.part.gameObject.SetActive(true);
        var renderers=m.GetComponentsInChildren<MeshRenderer>(true);
        foreach(var r in renderers)r.enabled=false;
        var dir=Path.Combine(evidence,m.Vehicle+"-parts");
        Directory.CreateDirectory(dir);
        var index=new List<string>();
        foreach(var l in m.Layers)
        {
            var r=l.part.GetComponent<MeshRenderer>();if(!r)continue;
            var mesh=l.part.GetComponent<MeshFilter>().sharedMesh;
            if(!mesh || mesh.vertexCount<3 || mesh.subMeshCount!=r.sharedMaterials.Length || r.sharedMaterials.Any(mat=>!mat))throw new Exception("Invalid isolated part: "+l.path);
            r.enabled=true;
            var b=r.bounds;var size=b.size;
            var side=b.center.x<0?-1f:1f;
            var from=new Vector3(side*1.28f,.90f,.82f);
            if(size.x<.35f*Mathf.Max(size.y,size.z))from=new Vector3(side*1.85f,.45f,.63f);
            if(size.z<.35f*Mathf.Max(size.x,size.y))from=new Vector3(side*.57f,.46f,b.center.z<0?-1.85f:1.85f);
            if(size.y<.24f*Mathf.Max(size.x,size.z))from=new Vector3(side*.53f,1.74f,.83f);
            Aim(b.center,from,Mathf.Max(.012f,b.extents.magnitude*1.07f),Vector3.up);
            string id=(index.Count+1).ToString("D3");
            Shot(m.Vehicle+"-parts/"+id,400,300);
            if(l.path=="Sides/Front door R/Skin and frame"){
                var inside=new Vector3(-side*1.7f,.42f,-.60f);
                Aim(b.center,inside,b.extents.magnitude*.94f,Vector3.up);Shot(m.Vehicle+"-inner-door");
            }
            index.Add(id+"\t"+l.path+"\t"+mesh.vertexCount);
            r.enabled=false;
        }
        foreach(var r in renderers)r.enabled=true;
        m.Show(FleetAssembly.Display.Assembled);
        File.WriteAllLines(Path.Combine(dir,"index.tsv"),index);
    }
    [MenuItem("Tools/CarRepair/Rebuild modular vehicle study")]
    public static void Run()
    {
        evidence=Environment.GetEnvironmentVariable("FLEET_MODEL_SHOTS") ?? Path.GetFullPath("Screenshots/Workshop/ModularFleet");
        Directory.CreateDirectory(evidence);
        if(!AssetDatabase.IsValidFolder(Folder+"/Finishes"))AssetDatabase.CreateFolder(Folder,"Finishes");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);Lighting();
        var cars=Cars.Select(Build).ToArray();
        foreach(var car in cars){foreach(var other in cars)other.gameObject.SetActive(other==car);Capture(car);}
        for(int i=0;i<cars.Length;i++){cars[i].gameObject.SetActive(true);cars[i].transform.position=new Vector3((i-1)*3.75f,0,0);}
        Aim(new Vector3(0,.75f,0),new Vector3(.42f,.65f,1.80f),5.0f,Vector3.up);Shot("three-models");
        EditorSceneManager.SaveScene(scene,Folder+"/FleetAssemblyStudy.unity");AssetDatabase.SaveAssets();
        Debug.Log("FLEET MODEL STUDIO PASSED");
    }
}
