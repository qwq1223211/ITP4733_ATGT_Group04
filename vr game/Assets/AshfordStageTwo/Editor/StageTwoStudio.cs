using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using CarRepair.Models;
using Object=UnityEngine.Object;

[CustomEditor(typeof(StageTwoDisplay))]
public class StageTwoInspector : Editor
{
    public override void OnInspectorGUI()
    {
        var body=(StageTwoDisplay)target;
        foreach(StageTwoDisplay.Pose p in Enum.GetValues(typeof(StageTwoDisplay.Pose)))
            if(GUILayout.Button(ObjectNames.NicifyVariableName(p.ToString())))Change(()=>body.Show(p));
        if(GUILayout.Button("Release safety catch (25 mm)"))Change(()=>body.ShowRelease(1));
        float t=EditorGUILayout.Slider("Opening travel",body.Travel,0,1);
        if(Mathf.Abs(body.Travel-t)>.0001f)Change(()=>body.ShowTravel(t));
        void Change(Action action){
            Undo.RecordObjects(body.GetComponentsInChildren<Transform>(true),"Inspect Ashford closure");
            Undo.RecordObject(body,"Inspect Ashford closure");action();EditorUtility.SetDirty(body);SceneView.RepaintAll();
        }
    }
}

public static partial class StageZeroStudio
{
    const string TwoScene=Two+"/Ashford64-Stage2.unity";
    static StageTwoDisplay display;
    static Dictionary<string,SurfaceMesh> survey;
    static GameObject floor;
    [Serializable] class FocusRecord { public string shot,group,firstVisible;public float focusM,firstVisibleM;public Vector3 surface,camera; }
    [Serializable] class ImportRecord { public int renderers,triangles,submeshes,normalMappedSlots,travelSamples; public float maxImportedPoseErrorMm;
        public List<FocusRecord> closeups=new List<FocusRecord>(); }
    static ImportRecord evidence;
    class SurfaceMesh
    {
        public Renderer r; public Vector3[] points;public int[] faces;
        public SurfaceMesh(MeshFilter f)
        {
            r=f.GetComponent<Renderer>();
            using(var data=MeshUtility.AcquireReadOnlyMeshData(f.sharedMesh)){
                var g=data[0];using(var p=new NativeArray<Vector3>(g.vertexCount,Allocator.Temp)){
                    g.GetVertices(p);points=p.ToArray();}
                var all=new List<int>();
                for(int i=0;i<g.subMeshCount;i++)using(var idx=new NativeArray<int>(g.GetSubMesh(i).indexCount,Allocator.Temp)){
                    g.GetIndices(idx,i);all.AddRange(idx.ToArray());}
                faces=all.ToArray();
            }
        }
        public float Hit(Vector3 from,Vector3 direction)
        {
            if(!r.bounds.IntersectRay(new Ray(from,direction)))return float.PositiveInfinity;
            var m=r.transform.worldToLocalMatrix;var o=m.MultiplyPoint3x4(from);var d=m.MultiplyVector(direction);
            float best=float.PositiveInfinity;
            for(int j=0;j<faces.Length;j+=3){
                var a=points[faces[j]];var edge=points[faces[j+1]]-a;var end=points[faces[j+2]]-a;
                var p=Vector3.Cross(d,end);float det=Vector3.Dot(edge,p);
                if(Mathf.Abs(det)<1e-11f)continue;
                var off=o-a;float u=Vector3.Dot(off,p)/det;if(u<0||u>1)continue;
                var q=Vector3.Cross(off,edge);float v=Vector3.Dot(d,q)/det;if(v<0||u+v>1)continue;
                float t=Vector3.Dot(end,q)/det;if(t>0 && t<best)best=t;
            }
            return best;
        }
    }
    [MenuItem("Car Repair/Stage 2/Open Ashford Assembly")]
    static void OpenTwo(){if(EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())EditorSceneManager.OpenScene(TwoScene);}
    static void Near(string label,string group,Vector3 rest,Vector3 direction,float fov=48)
    {
        var target=display.PosedPoint(group,rest);
        var dir=direction.normalized;
        var start=target+dir*.30f;
        float h=survey[group].Hit(start,-dir);
        if(float.IsInfinity(h)){
            // Aim at the nearest authored vertex if the nominal datum lies in an opening.
            var s=survey[group];
            var v=s.points.Select(p=>s.r.transform.TransformPoint(p)).OrderBy(p=>(p-target).sqrMagnitude).First();
            start=v+dir*.30f;
            h=s.Hit(start,-dir);
            if(float.IsInfinity(h)){target=v;}else target=start-dir*h;
        } else target=start-dir*h;
        Perspective(target,dir*.30f,fov);
        var rayFrom=cam.transform.position;
        string seen="";float near=float.PositiveInfinity;
        foreach(var item in survey.Where(p=>p.Value.r.enabled)){
            float dist=item.Value.Hit(rayFrom,-dir);
            if(dist<near){seen=item.Key;near=dist;}
        }
        evidence.closeups.Add(new FocusRecord{shot=label,group=group,firstVisible=seen,focusM=Vector3.Distance(rayFrom,target),
            firstVisibleM=float.IsInfinity(near)?-1:near,surface=target,camera=rayFrom});
        if(seen!=group || Mathf.Abs(near-.30f)>.001f)
            throw new InvalidDataException("Obstructed 30 cm shot "+label+" saw "+seen+" at "+near);
        Shot(label,1152,768);
    }
    static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
    static void CheckImportedMotion()
    {
        display.Show(StageTwoDisplay.Pose.Closed);
        string[] names={"HoodMoving","BootMoving","DoorFL_Card","DoorFR_Card","DoorRL_Card","DoorRR_Card"};
        var starts=names.ToDictionary(n=>n,n=>survey[n].points.Where((v,i)=>i%71==0).Select(v=>survey[n].r.transform.TransformPoint(v)).ToArray());
        for(int step=0;step<=248;step++){
            float t=step/248f;display.ShowTravel(t);
            foreach(var n in names){
                Vector3 axis,pivot,delta=Vector3.zero;float deg;
                if(n=="HoodMoving"){axis=Vector3.right;pivot=V(0,.9398296f,.869f);delta=V(0,.008f,.100f);deg=-62;}
                else if(n=="BootMoving"){axis=Vector3.right;pivot=V(0,.9709911f,-1.716689f);delta=V(0,.012f,-.100f);deg=65;}
                else {bool left=n[5]=='L',front=n[4]=='F';
                    axis=Vector3.up;pivot=V(left?-.798f:.798f,.65f,front?.752f:-.347f);deg=(left?1:-1)*(front?64:61);}
                var rot=Quaternion.AngleAxis(t*deg,axis);
                for(int i=0;i<starts[n].Length;i++){
                    var wanted=pivot+t*delta+rot*(starts[n][i]-pivot);
                    var actual=survey[n].r.transform.TransformPoint(survey[n].points[71*i]);
                    evidence.maxImportedPoseErrorMm=Mathf.Max(evidence.maxImportedPoseErrorMm,1000*Vector3.Distance(actual,wanted));
                }
            }
            evidence.travelSamples++;
        }
        display.Show(StageTwoDisplay.Pose.Closed);
        if(evidence.maxImportedPoseErrorMm>.025f)throw new InvalidDataException("FBX pose mismatch in millimetres: "+evidence.maxImportedPoseErrorMm);
    }
    static void CaptureTwo()
    {
        floor.SetActive(false);
        string[] labels={"front","rear","left","right","top","bottom"};
        Vector3[] dirs={Vector3.forward,Vector3.back,Vector3.left,Vector3.right,Vector3.up,Vector3.down};
        for(int i=0;i<6;i++){Ortho(Focus,dirs[i],i>=4?Vector3.right:Vector3.up,1.37f);Shot(labels[i]);}
        floor.SetActive(true);
        foreach(var state in new[]{StageTwoDisplay.Pose.Closed,StageTwoDisplay.Pose.Open,StageTwoDisplay.Pose.Removed}){
            display.Show(state);
            var focus=state==StageTwoDisplay.Pose.Removed?V(-.37f,.91f,0):V(-.12f,.86f,0);
            Ortho(focus,V(-4.1f,2.00f,3.7f),Vector3.up,state==StageTwoDisplay.Pose.Removed?1.76f:1.48f);
            Shot("state-"+state,1400,860);
        }
        floor.SetActive(false);display.Show(StageTwoDisplay.Pose.Closed);
        var inspection=new GameObject("Inspection fill").AddComponent<Light>();inspection.type=LightType.Directional;
        inspection.transform.SetParent(cam.transform,false);inspection.transform.localRotation=Quaternion.Euler(14,-19,0);
        inspection.intensity=.33f;inspection.shadows=LightShadows.None;
        Near("headlamps","LampFrontLInnerGlass",V(-.46f,.73f,2f),V(-.12f,.17f,1),73);
        Near("amber-corner","LampFrontLCornerGlass",survey["LampFrontLCornerGlass"].r.bounds.center,V(-.68f,.18f,1),52);
        Near("tail-light","LampRearLGlass",V(-.61f,.754f,-2.27f),V(-.16f,.13f,-1),78);
        Near("boot-key","BootMoving",V(0,.905f,-2.269f),V(.16f,.08f,-1),44);
        Near("closed-b-pillar","DoorFL_Panel",V(-.85f,.837f,-.305f),V(-1,.05f,.10f),51);
        Near("closed-sill","DoorFL_Panel",V(-.8f,.353f,.08f),V(-1,.12f,.08f),57);
        Near("closed-rear-arch","DoorRL_Panel",V(-.84f,.767f,-1.26f),V(-1,.13f,-.10f),55);
        survey["LampFrontLInnerGlass"].r.enabled=false;
        Near("headlamp-reflector","LampFrontLInner",V(-.457f,.73f,1.97f),V(.21f,.14f,1),52);
        survey["LampFrontLInnerGlass"].r.enabled=true;
        survey["LampRearLGlass"].r.enabled=false;
        Near("tail-chambers","LampRearL",V(-.61f,.76f,-2.258f),V(.08f,.17f,-1),78);
        survey["LampRearLGlass"].r.enabled=true;
        display.Show(StageTwoDisplay.Pose.Open);
        Near("hood-latch","HoodFixed",V(-.016f,.769f,1.932f),V(.30f,.90f,-.73f),45);
        Near("hood-hinge","HoodFixed",V(-.54f,.949f,.952f),V(.80f,.59f,.57f),48);
        Near("hood-pressing","HoodMoving",V(-.255f,.865f,1.53f),V(.22f,-.27f,.93f),65);
        Near("boot-pressing","BootMoving",V(.26f,.97f,-2.03f),V(-.18f,-.33f,-.92f),63);
        Near("boot-latch","BootFixed",V(-.016f,.944f,-2.193f),V(.42f,.84f,.76f),52);
        Near("luggage-tub","LuggageTub",V(-.15f,.47f,-1.95f),V(.20f,1,-.12f),77);
        Near("door-card","DoorFL_Card",V(-.744f,.74f,.31f),Quaternion.AngleAxis(64,Vector3.up)*V(1,.15f,-.12f),90);
        Near("door-controls","DoorFL_InsideRelease",V(-.741f,.815f,.468f),Quaternion.AngleAxis(64,Vector3.up)*V(1,.05f,-.13f),54);
        Near("door-latch","DoorFL_Latch",V(-.809f,.829f,-.276f),Quaternion.AngleAxis(64,Vector3.up)*V(.08f,.08f,-1),44);
        Near("door-striker","Body_DoorFL_Striker",V(-.781f,.808f,-.283f),V(-1,.18f,.34f),48);
        Near("door-rear-card","DoorRR_Card",V(.744f,.715f,-.71f),Quaternion.AngleAxis(-61,Vector3.up)*V(-1,.10f,-.08f),85);
        Near("door-card-fr","DoorFR_Card",V(.744f,.74f,.31f),Quaternion.AngleAxis(-64,Vector3.up)*V(-1,.15f,-.12f),90);
        Near("door-card-rl","DoorRL_Card",V(-.744f,.715f,-.71f),Quaternion.AngleAxis(61,Vector3.up)*V(1,.10f,-.08f),85);
        Ortho(V(0,1.26f,1.19f),V(.21f,.70f,1.12f),Vector3.up,1.0f);Shot("hood-underside",1152,768);
        Ortho(V(0,1.08f,-1.92f),V(-.35f,.79f,-1.3f),Vector3.up,.91f);Shot("boot-underside",1152,768);
        display.Show(StageTwoDisplay.Pose.Removed);
        Near("lamp-back","LampFrontLInner",V(-.457f,.73f,1.927f),Quaternion.AngleAxis(142,Vector3.up)*V(.20f,.12f,-1),51);
        Near("lamp-receiver","LampFrontLReceiver",V(-.457f,.791f,1.897f),V(1,.50f,.06f),48);
        display.ShowRelease(1);
        Near("safety-tab","HoodRelease",V(.036f,.744f,2.013f),V(.15f,.05f,1),35);
        // Expose the shut mechanism to see the captured bar and opposing receiver jaws.
        foreach(var pair in survey)pair.Value.r.enabled=pair.Key=="HoodFixed"||pair.Key=="HoodMoving"||pair.Key=="HoodRelease";
        display.Show(StageTwoDisplay.Pose.Closed);
        Near("striker-seated","HoodMoving",V(0,.7683f,1.92714f),V(.01f,.015f,-1),29);
        foreach(var s in survey.Values)s.r.enabled=true;
        Object.DestroyImmediate(inspection.gameObject);
        display.Show(StageTwoDisplay.Pose.Closed);floor.SetActive(true);
        Ortho(V(0,.75f,-.06f),V(-4.1f,1.63f,4.1f),Vector3.up,1.29f);cam.aspect=1.72f;
    }
    public static void RunStageTwo()
    {
        output=Environment.GetEnvironmentVariable("ASHFORD_TWO_OUTPUT")??Path.GetFullPath("Screenshots/Workshop/AshfordStageTwo/Views");
        Directory.CreateDirectory(output);
        var author=JsonUtility.FromJson<AuthorInfo>(File.ReadAllText(Environment.GetEnvironmentVariable("ASHFORD_TWO_MANIFEST")??
            "ArtSource/CarRepair/AshfordStageTwo/assembly.json"));
        if(!AssetDatabase.IsValidFolder(Two+"/Materials"))AssetDatabase.CreateFolder(Two,"Materials");
        string tex=Two+"/Textures/AshfordLampFlutes.png";
        var importer=(TextureImporter)AssetImporter.GetAtPath(tex);
        foreach(string file in new[]{tex,Two+"/Textures/Door-weave.png",Two+"/Textures/Door-grain.png"}){
            importer=(TextureImporter)AssetImporter.GetAtPath(file);
            var wrap=file==tex?TextureWrapMode.Clamp:TextureWrapMode.Repeat;
            if(importer.textureType!=TextureImporterType.NormalMap || importer.sRGBTexture || importer.wrapMode!=wrap){
                importer.textureType=TextureImporterType.NormalMap;importer.sRGBTexture=false;
                importer.wrapMode=wrap;importer.SaveAndReimport();
            }
        }
        var normal=AssetDatabase.LoadAssetAtPath<Texture2D>(tex);
        var recipes=author.recipes.ToDictionary(r=>r.name);
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(Two+"/Ashford64-Stage2.fbx");
        var body=new GameObject("Ashford64 - Stage 2 assembly");
        var geo=(GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(geo,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        geo.transform.SetParent(body.transform);geo.name="Geometry";Normalize(geo.transform);
        display=body.AddComponent<StageTwoDisplay>();
        display.Bind(geo.transform,Find(geo.transform,"HoodMoving").position,Find(geo.transform,"BootMoving").position);
        survey=geo.GetComponentsInChildren<MeshFilter>().ToDictionary(f=>f.name,f=>new SurfaceMesh(f));
        var cache=new Dictionary<string,Material>();
        foreach(var spec in author.groups){
            var r=survey[spec.name].r;
            r.sharedMaterials=r.sharedMaterials.Select(imported=>{
                string name=imported.name;
                if(!spec.materials.Contains(name))throw new InvalidDataException("Material mapping: "+name+" on "+r.name);
                if(!cache.TryGetValue(name,out var finish)){finish=SurveyFinish(recipes[name],normal);cache.Add(name,finish);}
                return finish;
            }).ToArray();
        }
        cam=new GameObject("Inspection camera").AddComponent<Camera>();cam.tag="MainCamera";cam.nearClipPlane=.009f;cam.farClipPlane=80;
        cam.backgroundColor=new Color(.205f,.222f,.235f);cam.clearFlags=CameraClearFlags.SolidColor;
        RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.80f,.83f,.85f);
        RenderSettings.ambientEquatorColor=new Color(.58f,.58f,.58f);RenderSettings.ambientGroundColor=new Color(.42f,.41f,.40f);
        var reflection=StudioReflection();RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture=reflection;RenderSettings.reflectionIntensity=.90f;
        var probe=new GameObject("Inspection reflection").AddComponent<ReflectionProbe>();probe.mode=ReflectionProbeMode.Custom;
        probe.customBakedTexture=reflection;probe.size=V(18,10,18);probe.intensity=.95f;
        Light("Softbox key",V(48,146,0),1.15f);var key=GameObject.Find("Softbox key").GetComponent<Light>();
        key.shadows=LightShadows.Soft;key.shadowStrength=.53f;key.shadowBias=.015f;key.shadowNormalBias=.025f;
        Light("Studio fill",V(27,-39,0),.62f);Light("Bounce",V(-45,55,0),.32f);
        floor=GameObject.CreatePrimitive(PrimitiveType.Plane);floor.name="Studio floor";Object.DestroyImmediate(floor.GetComponent<Collider>());
        floor.transform.position=V(0,-.013f,0);floor.transform.localScale=Vector3.one*8;
        var ground=SurveyFinish(new FinishRecipe{name="Studio floor",rgba=new[]{.104f,.117f,.122f,1f},roughness=.9f},null);
        floor.GetComponent<Renderer>().sharedMaterial=ground;
        var pipeline=GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        float scale=pipeline?pipeline.renderScale:1;
        evidence=new ImportRecord{renderers=survey.Count,triangles=survey.Values.Sum(s=>s.faces.Length/3),
            submeshes=survey.Values.Sum(s=>s.r.sharedMaterials.Length),normalMappedSlots=survey.Values.Sum(s=>s.r.sharedMaterials.Count(m=>m.IsKeywordEnabled("_NORMALMAP")))};
        if(evidence.renderers!=author.exportMeshes || evidence.triangles!=author.exportTriangles)
            throw new InvalidDataException("Import differs from FBX manifest: "+evidence.renderers+" meshes / "+evidence.triangles+" triangles");
        try{if(pipeline)pipeline.renderScale=1;CheckImportedMotion();CaptureTwo();}finally{if(pipeline)pipeline.renderScale=scale;}
        File.WriteAllText(Path.Combine(output,"Unity-import.json"),JsonUtility.ToJson(evidence,true));
        PrefabUtility.SaveAsPrefabAssetAndConnect(body,Two+"/Ashford64-Stage2.prefab",InteractionMode.AutomatedAction);
        EditorSceneManager.SaveScene(scene,TwoScene);AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene(TwoScene);
        var check=Object.FindObjectOfType<StageTwoDisplay>();
        if(!check||check.CurrentPose!=StageTwoDisplay.Pose.Closed||check.GetComponentsInChildren<MeshFilter>().Length!=author.exportMeshes)
            throw new InvalidDataException("Stage 2 reload");
        if(check.GetComponentsInChildren<Renderer>().Any(r=>r.sharedMaterials.Any(m=>!m || !AssetDatabase.GetAssetPath(m).StartsWith(Two+"/Materials/"))))
            throw new InvalidDataException("Stage 2 finish lost on save");
        Debug.Log("ASHFORD STAGE TWO VERIFIED: "+evidence.renderers+" renderers, "+evidence.triangles+" triangles, "+evidence.submeshes+" submeshes");
    }
}
