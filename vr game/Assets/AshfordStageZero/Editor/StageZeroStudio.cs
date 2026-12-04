using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarRepair.Models;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

[CustomEditor(typeof(StageZeroDisplay))]
public class StageZeroDisplayEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var model = (StageZeroDisplay)target;
        foreach(StageZeroDisplay.Configuration mode in Enum.GetValues(typeof(StageZeroDisplay.Configuration)))
        {
            if (GUILayout.Button(ObjectNames.NicifyVariableName(mode.ToString()))) {
                Undo.RecordObjects(model.GetComponentsInChildren<Renderer>(true),"Change body inspection view");
                Undo.RecordObjects(model.Geometry.GetComponentsInChildren<Transform>(true),"Change bonnet and boot pose");
                model.Show(mode);
                SceneView.RepaintAll();
            }
        }
    }
}

public static partial class StageZeroStudio
{
    const string Folder="Assets/AshfordStageZero";
    const string Scene=Folder+"/Ashford64-Stage0.unity";
    static readonly Vector3 Focus=new Vector3(0,.75f,-.105f);
    static string output;
    static Camera cam;
    static StageZeroDisplay car;
    static Renderer[] meshes;
    static Material[] finishes;
    [Serializable] public class CameraData { public string name; public float[] position,target; public float fov,orthographicSize; }
    [Serializable] public class CameraList { public CameraData[] views; }
    static Vector3 Vec(float[] coords)=>new Vector3(coords[0],coords[1],coords[2]);
    static Transform Find(Transform root,string name)=>root.GetComponentsInChildren<Transform>(true).Single(t=>t.name==name);
    static void Normalize(Transform model)
    {
        Vector3 f=Find(model,"Axis_Nose").position-Find(model,"Axis_Origin").position;
        Vector3 up=Find(model,"Axis_Up").position-Find(model,"Axis_Origin").position;
        model.rotation=Quaternion.Inverse(Quaternion.LookRotation(f,up))*model.rotation;
        float unit=(Find(model,"Axis_Nose").position-Find(model,"Axis_Origin").position).magnitude;
        model.localScale/=unit;
        if ((Find(model,"Axis_X").position-Find(model,"Axis_Origin").position).x<0)
            model.localScale=Vector3.Scale(model.localScale,new Vector3(-1,1,1));
        model.position-=Find(model,"Axis_Origin").position;
        foreach(var pair in new[]{("Axis_Nose",Vector3.forward),("Axis_X",Vector3.right),("Axis_Up",Vector3.up)})
            if ((Find(model,pair.Item1).position-pair.Item2).magnitude>.001f)
                throw new Exception("Axis or units mismatch "+pair.Item1+" "+Find(model,pair.Item1).position);
    }
    static readonly Dictionary<string,string> Palette=new Dictionary<string,string>{
        {"clay","#ADB0AF"},{"trim","#656B6B"},{"glass","#74878A"},{"rubber","#414548"},
        {"rim","#94989A"},{"lamp","#DBDEDA"},{"structure","#99A4A5"},{"inside","#657174"}};
    static Material Finish(string name)
    {
        string path=Folder+"/Materials/"+name+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) {
            m=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m,path);
        }
        if(!ColorUtility.TryParseHtmlString(Palette[name],out var color)) throw new Exception(name);
        m.SetColor("_BaseColor",color);m.SetFloat("_Smoothness",name=="glass"?.30f:.21f);m.SetFloat("_Metallic",0);
        EditorUtility.SetDirty(m);return m;
    }
    static void Light(string name,Vector3 rotation,float intensity)
    {
        var l=new GameObject(name).AddComponent<Light>();
        l.type=LightType.Directional;l.transform.rotation=Quaternion.Euler(rotation);l.intensity=intensity;
        l.color=Color.white;
    }
    static void Ortho(Vector3 target,Vector3 from,Vector3 up,float halfHeight)
    {
        cam.orthographic=true;cam.orthographicSize=halfHeight;
        cam.transform.position=target+from.normalized*9;
        cam.transform.rotation=Quaternion.LookRotation(-from,up);
    }
    static void Perspective(Vector3 target,Vector3 offset,float degrees)
    {
        cam.orthographic=false;cam.fieldOfView=degrees;cam.transform.position=target+offset;
        cam.transform.LookAt(target,Vector3.up);
    }
    static void Shot(string title,int w=1152,int h=640)
    {
        var rt=RenderTexture.GetTemporary(w*2,h*2,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB,1);
        var prev=RenderTexture.active;cam.aspect=(float)w/h;cam.targetTexture=rt;cam.Render();
        var resolved=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32);
        rt.filterMode=FilterMode.Bilinear;Graphics.Blit(rt,resolved);RenderTexture.active=resolved;
        var image=new Texture2D(w,h,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,w,h),0,0);image.Apply();
        File.WriteAllBytes(Path.Combine(output,title+".png"),image.EncodeToPNG());
        Object.DestroyImmediate(image);cam.targetTexture=null;RenderTexture.active=prev;RenderTexture.ReleaseTemporary(rt);RenderTexture.ReleaseTemporary(resolved);
    }
    static void Restore()
    {
        for(int i=0;i<meshes.Length;i++) meshes[i].sharedMaterial=finishes[i];
        car.Show(StageZeroDisplay.Configuration.Complete);
    }
    static void Capture()
    {
        var dirs=new[]{Vector3.forward,Vector3.back,Vector3.left,Vector3.right,Vector3.up,Vector3.down};
        var names=new[]{"front","rear","left","right","top","bottom"};
        for(int i=0;i<dirs.Length;i++){
            Ortho(Focus,dirs[i],i>=4?Vector3.right:Vector3.up,1.36f);Shot(names[i]);
        }
        var three=new Vector3(-3.65f,1.05f,5.5f);
        Ortho(Focus,three,Vector3.up,1.20f);Shot("complete");
        var hood=Find(car.Geometry,"Hood_OuterPressing").GetComponent<MeshFilter>();
        var boot=Find(car.Geometry,"Deck_OuterPressing").GetComponent<MeshFilter>();
        Vector3 Sample(MeshFilter f)=>f.transform.TransformPoint(f.sharedMesh.bounds.center+f.sharedMesh.bounds.extents*.62f);
        var hp=Sample(hood);var bp=Sample(boot);
        var ha=Find(car.Geometry,"Ref_HoodHinge").position;
        var ba=(Find(car.Geometry,"Deck_HingeAxisL").GetComponent<Renderer>().bounds.center+
                Find(car.Geometry,"Deck_HingeAxisR").GetComponent<Renderer>().bounds.center)*.5f;
        car.Show(StageZeroDisplay.Configuration.PanelsOpen);
        if(Vector3.Distance(Sample(hood),ha+Quaternion.AngleAxis(-62,car.transform.right)*(hp-ha))>.001f ||
           Vector3.Distance(Sample(boot),ba+Quaternion.AngleAxis(65,car.transform.right)*(bp-ba))>.001f)
            throw new Exception("Open inspection pose does not rotate about its authored pin line.");
        Ortho(new Vector3(0,.94f,-.09f),new Vector3(-4.4f,1.4f,3.4f),Vector3.up,1.39f);Shot("panels-open");
        car.Show(StageZeroDisplay.Configuration.Complete);
        if(Vector3.Distance(hp,Sample(hood))>.0001f || Vector3.Distance(bp,Sample(boot))>.0001f)
            throw new Exception("Inspection pose did not return to the closed hardpoints.");
        Ortho(Focus,three,Vector3.up,1.20f);
        car.Show(StageZeroDisplay.Configuration.DoorsRemoved);Shot("doors-off");
        car.Show(StageZeroDisplay.Configuration.BodyInWhite);
        Ortho(Focus,new Vector3(-4,1.65f,2.2f),Vector3.up,1.28f);Shot("body-in-white");
        Ortho(Focus,Vector3.left,Vector3.up,1.37f);Shot("body-in-white-side");
        car.Show(StageZeroDisplay.Configuration.Complete);
        foreach(var r in meshes)
            if(r.name.StartsWith("Hood_") || r.name.StartsWith("Deck_"))r.enabled=false;
        Perspective(new Vector3(0,.59f,1.35f),new Vector3(-.60f,1.35f,1.30f),56);
        Shot("front-structure",900,640);
        Perspective(new Vector3(0,.72f,-1.85f),new Vector3(.62f,1.11f,-1.34f),52);
        Shot("luggage-well",900,640);
        Restore();
        Ortho(new Vector3(0,.72f,2.0f),new Vector3(0,.03f,1),Vector3.up,.44f);
        Shot("front-lamp-band",1080,480);
        Ortho(new Vector3(-.72f,1.17f,-.89f),Vector3.left,Vector3.up,.40f);
        Shot("door-quarter-window",960,640);
        Perspective(new Vector3(0,.78f,-2.22f),new Vector3(-.71f,.29f,-2.15f),42);
        Shot("tail-panel",1050,600);
        car.Show(StageZeroDisplay.Configuration.BodyInWhite);
        Ortho(new Vector3(-.68f,1.45f,-.35f),Vector3.left,Vector3.up,.13f);
        Shot("roof-rail-side",1080,420);
        var stations=new[]{new Vector3(-.751f,1.22f,.545f),new Vector3(-.76f,1.19f,-.32f),
              new Vector3(-.745f,1.24f,-1.24f),new Vector3(-.831f,.334f,.16f)};
        var labels=new[]{"A","B","C","Sill"};
        for (int i=0;i<labels.Length;i++) {
            car.Show(StageZeroDisplay.Configuration.BodyInWhite);
            Perspective(stations[i],new Vector3(-.255f,.084f,.134f).normalized*.30f,60);
            Shot("close-"+labels[i],800,640);
            var samples=meshes.Where(r=>r.name.StartsWith("Cut_"+labels[i]+"_",StringComparison.Ordinal)).ToArray();
            if(samples.Length!=2)throw new Exception("Section tool/inner missing "+labels[i]);
            foreach(var r in meshes)r.enabled=samples.Contains(r);
            Bounds bounds=samples[0].bounds;bounds.Encapsulate(samples[1].bounds);
            Perspective(bounds.center,new Vector3(-.07f,.04f,.30f).normalized*.30f,Mathf.Max(38f,2f*Mathf.Rad2Deg*Mathf.Atan2(bounds.extents.magnitude*1.24f,.27f)));
            Shot("section-"+labels[i],800,640);
        }
        Restore();
        Perspective(new Vector3(0,.91f,1.34f),new Vector3(-1.12f,1.19f,1.87f),49);
        Shot("hood-diffuse",1080,720);
        var strip=new Material(Shader.Find("CarRepair/Stage Zero Strip Light"));
        for(int i=0;i<meshes.Length;i++)
            if(finishes[i].name=="clay")meshes[i].sharedMaterial=strip;
        foreach(var pass in new[]{("a",-.60f),("b",.58f)}) {
            strip.SetFloat("_Travel",pass.Item2);Shot("hood-strip-"+pass.Item1,1080,720);
        }
        Restore();Object.DestroyImmediate(strip);
        var views=JsonUtility.FromJson<CameraList>(File.ReadAllText(Folder+"/Editor/reference-cameras.json"));
        var flat=new Material(Shader.Find("Universal Render Pipeline/Unlit"));flat.SetColor("_BaseColor",Color.white);
        var bg=cam.backgroundColor;
        foreach(var v in views.views){
            if(v.orthographicSize>0) Ortho(Vec(v.target),Vec(v.position)-Vec(v.target),Vector3.up,v.orthographicSize);
            else Perspective(Vec(v.target),Vec(v.position)-Vec(v.target),v.fov);
            Shot(v.name,627,627);
            cam.backgroundColor=Color.black;
            foreach(var r in meshes)r.sharedMaterial=flat;
            Shot(v.name+"-mask",627,627);Restore();cam.backgroundColor=bg;
        }
        Object.DestroyImmediate(flat);
        Ortho(Focus,three,Vector3.up,1.20f);cam.aspect=1.8f;
    }
    [MenuItem("Car Repair/Stage 0/Open Ashford Proportion Study")]
    public static void Open()
    {
        if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            EditorSceneManager.OpenScene(Scene);
    }
    public static void Run()
    {
        output=Environment.GetEnvironmentVariable("ASHFORD_ZERO_OUTPUT")??Path.GetFullPath("Screenshots/Workshop/AshfordStageZero");
        Directory.CreateDirectory(output);
        if(!AssetDatabase.IsValidFolder(Folder+"/Materials"))AssetDatabase.CreateFolder(Folder,"Materials");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var fbx=AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"/Ashford64-Stage0.fbx");
        var root=new GameObject("Ashford64 - proportion and body-in-white study");
        var assembly=(GameObject)PrefabUtility.InstantiatePrefab(fbx);
        PrefabUtility.UnpackPrefabInstance(assembly,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        assembly.transform.SetParent(root.transform);assembly.name="Geometry";Normalize(assembly.transform);
        car=root.AddComponent<StageZeroDisplay>();car.Bind(assembly.transform);
        meshes=assembly.GetComponentsInChildren<Renderer>(true);
        var mats=Palette.Keys.ToDictionary(key=>key,key=>Finish(key));
        foreach(var r in meshes) {
            string key=r.sharedMaterial.name.Split(' ')[0];
            if(!mats.ContainsKey(key))throw new Exception("Unknown finish "+key+" on "+r.name);
            r.sharedMaterial=mats[key];
        }
        finishes=meshes.Select(r=>r.sharedMaterial).ToArray();
        car.Show(StageZeroDisplay.Configuration.Complete);
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.83f,.85f,.87f);
        RenderSettings.ambientEquatorColor=new Color(.65f,.66f,.67f);RenderSettings.ambientGroundColor=new Color(.42f,.44f,.45f);
        cam=new GameObject("Inspection camera").AddComponent<Camera>();cam.tag="MainCamera";
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.21f,.24f,.26f);
        cam.nearClipPlane=.015f;cam.farClipPlane=100;
        Light("Broad key",new Vector3(48,145,0),.91f);Light("Front fill",new Vector3(28,-35,0),.44f);
        Light("Underbody bounce",new Vector3(-50,15,0),.25f);
        var pipeline=GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        float oldScale=pipeline ? pipeline.renderScale : 1f;
        try { if(pipeline)pipeline.renderScale=1f; Capture(); }
        finally { if(pipeline)pipeline.renderScale=oldScale; }
        StageZeroMounts.Measure(root,output);
        PrefabUtility.SaveAsPrefabAssetAndConnect(root,Folder+"/Ashford64-Stage0.prefab",InteractionMode.AutomatedAction);
        EditorSceneManager.SaveScene(scene,Scene);AssetDatabase.SaveAssets();
        var reopened=EditorSceneManager.OpenScene(Scene);var display=Object.FindObjectOfType<StageZeroDisplay>();
        if(!display || !display.Geometry || display.Geometry.GetComponentsInChildren<MeshFilter>(true).Any(q=>!q.sharedMesh))
            throw new Exception("Broken mesh references after scene reload");
        var loaded=display.Geometry.GetComponentsInChildren<Renderer>(true);
        if(loaded.Any(r=>r.name.StartsWith("Cut_") && r.enabled) ||
           loaded.Any(r=>!AssetDatabase.GetAssetPath(r.sharedMaterial).StartsWith(Folder+"/Materials/")))
            throw new Exception("Inspection finish or staged section isolation was lost on reload.");
        Debug.Log("ASHFORD STAGE ZERO VERIFIED "+meshes.Length+" mesh renderers, saved "+reopened.path);
    }
}
