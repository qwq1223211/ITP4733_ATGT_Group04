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

[CustomEditor(typeof(StageFourDisplay))]
public sealed class StageFourInspector : Editor
{
    public override void OnInspectorGUI()
    {
        var vehicle=(StageFourDisplay)target;
        EditorGUILayout.LabelField("Ashford inspection",vehicle.CurrentPose.ToString());
        foreach(StageFourDisplay.Pose p in Enum.GetValues(typeof(StageFourDisplay.Pose)))
            if (GUILayout.Button(p.ToString())) {
                Undo.RegisterFullObjectHierarchyUndo(vehicle.gameObject,"Inspect Ashford");
                vehicle.Show(p); EditorUtility.SetDirty(vehicle); SceneView.RepaintAll();
            }
    }
}

public static partial class StageZeroStudio
{
    static StageFourDisplay fourCar;
    static FourRecord fourReport;
    [Serializable] class FourRecord {
        public string unityVersion,graphicsDevice,renderPipeline,fbxSha256,assemblySha256,referenceCameraSha256;
        public int renderers,triangles,submeshes,materials;
        public List<string> detailShadowCastersDisabled=new List<string>();
        public bool reloaded;
        public long desktopVehicleMipBytes,desktopVehicleRuntimeObjectBytes,androidVehicleEstimatedMipBytes;
        public float closedReturnMaxMm;
        public List<FourTexture> textures=new List<FourTexture>();
        public List<ThreePose> poses=new List<ThreePose>();
        public List<FourFocus> closeups=new List<FourFocus>();
        public CameraData[] referenceCameras;
    }
    [Serializable] class FourFocus {
        public string shot,pose,subject,measuredTo,firstOpaque,firstRenderer;
        public Vector3 camera,surface;
        public float focusM,firstSurfaceM,datumOffsetM;
        public List<FourPane> transparentSurfaces=new List<FourPane>();
    }
    [Serializable] class FourPane { public string group,material; public float distanceM; }

    [MenuItem("Car Repair/Stage 4/Open Ashford Finish and Cabin")]
    static void OpenFour() {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(FourName+".unity");
    }
    static void StateFour(StageFourDisplay.Pose state) {
        fourCar.Show(state);
        var active=survey.Values.Where(s=>s.r.enabled).ToArray();
        fourReport.poses.Add(new ThreePose{pose=state.ToString(),rootInstance=fourCar.GetInstanceID(),activeRenderers=active.Length,
            activeTriangles=active.Sum(s=>s.faces.Length/3),activeMaterialSections=active.Sum(s=>s.r.sharedMaterials.Length),
            movingMeshes=survey.Count(p=>p.Value.r.localToWorldMatrix!=threeMatrices[p.Key])});
        foreach(var name in new[]{"DoorFL_Panel","DoorFR_Panel","DoorRL_Panel","DoorRR_Panel"}) {
            var p=threeMatrices[name].MultiplyPoint3x4(survey[name].points[0]);
            var sign=name[5]=='L'?-1:1;
            bool front=name[4]=='F';
            var pivot=V(sign*.798f,.65f,front?.752f:-.347f);
            var target=pivot+Quaternion.AngleAxis(state==StageFourDisplay.Pose.Closed?0:-sign*(front?64:61),Vector3.up)*(p-pivot);
            if(Vector3.Distance(target,survey[name].r.transform.TransformPoint(survey[name].points[0]))>.0001f)
                throw new InvalidDataException("Incorrect four-door pose "+name);
        }
        if(state!=StageFourDisplay.Pose.Closed){
            var pin=ThreePoint("HoodPropRod",Vec(threeSources["Stay_TipCrossPin"].centre));
            var seat=ThreePoint("HoodMoving",V(.620f,.862f,1.610f));
            if(Vector3.Distance(pin,seat)>.0005f)throw new InvalidDataException("Bonnet stay missed saddle");
        }
    }

    static void FourLighting() {
        ThreeLighting();
        cam.backgroundColor=new Color(.70f,.69f,.68f);
        var ground=AssetDatabase.LoadAssetAtPath<Material>(Four+"/Materials/Studio Floor.mat");
        if (!ground) { ground=new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(ground,Four+"/Materials/Studio Floor.mat"); }
        ground.SetColor("_BaseColor",new Color(.78f,.77f,.76f)); ground.SetFloat("_Smoothness",.08f);
        floor.GetComponent<Renderer>().sharedMaterial=ground;
        floor.transform.position=V(0,-.0005f,0);
        var key=GameObject.Find("Softbox key").GetComponent<Light>();
        key.shadowStrength=.65f;key.intensity=.46f;key.transform.rotation=Quaternion.Euler(35,112,0);
        GameObject.Find("Studio fill").GetComponent<Light>().intensity=.11f;
        GameObject.Find("Bounce").GetComponent<Light>().intensity=.04f;
        RenderSettings.ambientSkyColor=new Color(.78f,.77f,.76f);
        RenderSettings.ambientEquatorColor=new Color(.49f,.49f,.49f);
        RenderSettings.ambientGroundColor=new Color(.26f,.25f,.25f);
        var map=AssetDatabase.LoadAssetAtPath<Cubemap>(Four+"/Materials/Studio Reflection.asset");
        if (!map) {
            map=new Cubemap(128,TextureFormat.RGBAHalf,true);
            foreach(CubemapFace face in new[]{CubemapFace.PositiveX,CubemapFace.NegativeX,CubemapFace.PositiveY,
                CubemapFace.NegativeY,CubemapFace.PositiveZ,CubemapFace.NegativeZ}) {
                int w=map.width;var pixels=new Color[w*w];
                for(int y=0;y<w;y++) for(int x=0;x<w;x++){
                    float u=2*(x+.5f)/w-1,v=2*(y+.5f)/w-1;
                    Vector3 d=face==CubemapFace.PositiveX?V(1,-v,-u):face==CubemapFace.NegativeX?V(-1,-v,u):
                        face==CubemapFace.PositiveY?V(u,1,v):face==CubemapFace.NegativeY?V(u,-1,-v):
                        face==CubemapFace.PositiveZ?V(u,-v,1):V(-u,-v,-1);
                    d.Normalize();
                    // Overhead diffusion cloth, side softboxes and darker floor flags.
                    float ceiling=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.30f,.93f,d.y));
                    float wall=Mathf.Exp(-Mathf.Pow((d.y-.20f)/.23f,4))*(.55f+.45f*Mathf.Abs(d.x));
                    float val=.10f+.28f*Mathf.Clamp01(d.y+.17f)+.46f*ceiling+.48f*wall;
                    pixels[y*w+x]=new Color(val*1.02f,val,val*.98f);
                }
                map.SetPixels(pixels,face);
            }
            map.Apply(true);AssetDatabase.CreateAsset(map,Four+"/Materials/Studio Reflection.asset");
        }
        RenderSettings.customReflectionTexture=map;RenderSettings.reflectionIntensity=.83f;
        var probe=Object.FindObjectOfType<ReflectionProbe>();probe.customBakedTexture=map;probe.intensity=.85f;
        EditorUtility.SetDirty(ground);
    }

    static bool SmallEnclosedCaster(string n)
    {
        if(n.StartsWith("Lamp") || n.StartsWith("Harness") || n.StartsWith("Wiper") || n.StartsWith("ValveBolt") ||
           n.StartsWith("AirboxClip") || n.StartsWith("BatteryClamp")) return true;
        if(n.StartsWith("Door") && (n.EndsWith("_InsideRelease") || n.EndsWith("_OuterHandle") || n.EndsWith("_WindowCrank"))) return true;
        return n=="ShieldNut" || n=="BatteryRetainer" || n=="HoodRelease" || n=="RadiatorCap" ||
               n=="RadiatorUpperStays" || n=="RadiatorOverflowHose" || n=="WindscreenGaskets";
    }

    public static void RunStageFour()
    {
        string review=Environment.GetEnvironmentVariable("ASHFORD_FOUR_OUTPUT")??Path.GetFullPath("Screenshots/Workshop/AshfordStageFour");
        output=Path.Combine(review,"Views"); Directory.CreateDirectory(output);
        string art=Environment.GetEnvironmentVariable("ASHFORD_FOUR_ART")??Path.GetFullPath("ArtSource/CarRepair/AshfordStageFour");
        string manifest=Path.Combine(art,"assembly.json");
        string json=File.ReadAllText(manifest);
        var author=JsonUtility.FromJson<AuthorInfo>(json);
        threeSources=JsonUtility.FromJson<ThreeSources>(json).sources.ToDictionary(s=>s.name);
        var recipes=JsonUtility.FromJson<FourRecipeList>("{\"entries\":"+File.ReadAllText(Path.Combine(art,"materials.json"))+"}").entries.ToDictionary(r=>r.name);
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(FourName+".fbx");
        if (!model) throw new FileNotFoundException(FourName+".fbx");
        var body=new GameObject("Ashford64 - Finish and cabin");
        var geo=(GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(geo,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        geo.transform.SetParent(body.transform);geo.name="Geometry";Normalize(geo.transform);
        survey=geo.GetComponentsInChildren<MeshFilter>().ToDictionary(f=>f.name,f=>new SurfaceMesh(f));
        threeRest=survey.ToDictionary(p=>p.Key,p=>p.Value.r.worldToLocalMatrix);
        threeMatrices=survey.ToDictionary(p=>p.Key,p=>p.Value.r.localToWorldMatrix);
        fourCar=body.AddComponent<StageFourDisplay>();fourCar.Bind(geo.transform);
        string cams=Folder+"/Editor/reference-cameras.json";
        fourReport=new FourRecord{unityVersion=Application.unityVersion,graphicsDevice=SystemInfo.graphicsDeviceName,renderPipeline=GraphicsSettings.currentRenderPipeline.name,
            fbxSha256=ThreeDigest(FourName+".fbx"),assemblySha256=ThreeDigest(manifest),referenceCameraSha256=ThreeDigest(cams),
            referenceCameras=JsonUtility.FromJson<CameraList>(File.ReadAllText(cams)).views,
            renderers=survey.Count,triangles=survey.Values.Sum(s=>s.faces.Length/3),submeshes=survey.Values.Sum(s=>s.r.sharedMaterials.Length)};
        if (fourReport.renderers!=author.exportMeshes || fourReport.triangles!=author.exportTriangles || fourReport.submeshes!=author.exportMaterialSections)
            throw new InvalidDataException("FBX import does not match assembly manifest");
        if (!AssetDatabase.IsValidFolder(Four+"/Materials")) AssetDatabase.CreateFolder(Four,"Materials");
        var cache=new Dictionary<string,Material>();
        foreach (var g in author.groups) {
            var r=survey[g.name].r;
            r.sharedMaterials=r.sharedMaterials.Select(m=>{
                string n=m.name;
                if (!g.materials.Contains(n)) throw new InvalidDataException("Material mapping "+n+" in "+g.name);
                if (!cache.TryGetValue(n,out var finish)) cache.Add(n,finish=FourFinish(recipes[n]));
                return finish;
            }).ToArray();
            if(SmallEnclosedCaster(g.name)) {
                r.shadowCastingMode=ShadowCastingMode.Off;
                fourReport.detailShadowCastersDisabled.Add(g.name);
            }
        }
        fourReport.materials=cache.Count;
        if(fourReport.renderers>105 || fourReport.submeshes>130 || fourReport.triangles>260000 || cache.Count>15)
            throw new InvalidDataException("Stage 4 vehicle budget exceeded");
        fourReport.desktopVehicleMipBytes=fourReport.textures.Sum(t=>t.desktopMipBytes);
        fourReport.desktopVehicleRuntimeObjectBytes=fourReport.textures.Sum(t=>t.desktopRuntimeObjectBytes);
        fourReport.androidVehicleEstimatedMipBytes=fourReport.textures.Sum(t=>t.androidEstimatedMipBytes);
        FourLighting();
        var pipe=GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        float scale=pipe?pipe.renderScale:1;
        bool allowAsync=ShaderUtil.allowAsyncCompilation;
        try {if(pipe)pipe.renderScale=1;ShaderUtil.allowAsyncCompilation=false;CaptureFour();}
        finally {if(pipe)pipe.renderScale=scale;ShaderUtil.allowAsyncCompilation=allowAsync;}
        fourCar.Show(StageFourDisplay.Pose.Closed);
        foreach (var p in survey) {
            var v=p.Value.points[0];
            fourReport.closedReturnMaxMm=Mathf.Max(fourReport.closedReturnMaxMm,1000*Vector3.Distance(threeMatrices[p.Key].MultiplyPoint3x4(v),p.Value.r.transform.TransformPoint(v)));
        }
        if (fourReport.closedReturnMaxMm>.025f || fourReport.poses.Select(p=>p.rootInstance).Distinct().Count()!=1)
            throw new InvalidDataException("Pose reset or same-instance test failed");
        floor.SetActive(true);var v0=fourReport.referenceCameras[0];
        Perspective(Vec(v0.target),Vec(v0.position)-Vec(v0.target),v0.fov);cam.aspect=1;
        PrefabUtility.SaveAsPrefabAssetAndConnect(body,FourName+".prefab",InteractionMode.AutomatedAction);
        if(!EditorSceneManager.SaveScene(scene,FourName+".unity"))throw new IOException("Could not save Stage 4 scene");
        AssetDatabase.SaveAssets();EditorSceneManager.OpenScene(FourName+".unity");
        var reloaded=Object.FindObjectOfType<StageFourDisplay>();
        if(!reloaded || reloaded.CurrentPose!=StageFourDisplay.Pose.Closed || reloaded.GetComponentsInChildren<MeshFilter>().Length!=author.exportMeshes ||
            reloaded.GetComponentsInChildren<Renderer>().Any(r=>r.sharedMaterials.Any(m=>!m || m.shader.name!="CarRepair/Ashford Automotive Atlas")))
            throw new InvalidDataException("Reload lost a mesh, material or pose");
        fourReport.reloaded=true;
        File.WriteAllText(Path.Combine(review,"Unity-import.json"),JsonUtility.ToJson(fourReport,true));
        Debug.Log("ASHFORD STAGE FOUR VERIFIED "+fourReport.renderers+" meshes "+fourReport.triangles+" triangles "+fourReport.submeshes+" material sections");
    }
}
