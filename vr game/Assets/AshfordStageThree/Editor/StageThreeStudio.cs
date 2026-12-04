using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using CarRepair.Models;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

[CustomEditor(typeof(StageThreeDisplay))]
public sealed class StageThreeInspector : Editor
{
    public override void OnInspectorGUI()
    {
        var car = (StageThreeDisplay)target;
        EditorGUILayout.LabelField("Engine bay inspection", car.CurrentPose.ToString());
        foreach (StageThreeDisplay.Pose pose in Enum.GetValues(typeof(StageThreeDisplay.Pose)))
            if (GUILayout.Button(pose.ToString())) Change(() => car.Show(pose));
        float fraction = EditorGUILayout.Slider("Wiper sweep", car.WiperSweep, 0, 1);
        if (fraction != car.WiperSweep) Change(() => car.Sweep(fraction));
        if (car.CurrentPose == StageThreeDisplay.Pose.Supported) {
            bool lifted = EditorGUILayout.Toggle("Release lamp plug latch",car.LampLatchReleased);
            if (lifted != car.LampLatchReleased) Change(() => car.ReleaseLampLatch(lifted));
        }
        void Change(Action apply)
        {
            Undo.RegisterFullObjectHierarchyUndo(car.gameObject, "Inspect Ashford engine bay");
            apply(); EditorUtility.SetDirty(car); SceneView.RepaintAll();
        }
    }
}

public static partial class StageZeroStudio
{
    const string Three = "Assets/AshfordStageThree";
    const string ThreeName = Three + "/Ashford64-Stage3";
    static StageThreeDisplay stageThree;
    static Dictionary<string, Matrix4x4> threeRest;
    static Dictionary<string, Matrix4x4> threeMatrices;
    static Dictionary<string, ThreeSource> threeSources;
    static ThreeRecord threeReport;

    [Serializable] class ThreeRecord
    {
        public string unityVersion, graphicsDevice, renderPipeline, importedFbxSha256, assemblyManifestSha256;
        public int renderers, triangles, submeshes, materials, reusedMaterials;
        public bool prefabSceneReloaded;
        public float propPinToReceiverMm, closedReturnMaxMm;
        public Vector3 radiatorInspectionTranslationM;
        public List<ThreePose> poses = new List<ThreePose>();
        public List<ThreeFocus> closeups = new List<ThreeFocus>();
    }
    [Serializable] class ThreeSource { public string name, group; public float[] centre; }
    [Serializable] class ThreeSources { public ThreeSource[] sources; }
    [Serializable] class ThreePose
    {
        public string pose;
        public int rootInstance, activeRenderers, activeTriangles, activeMaterialSections;
        public int movingMeshes;
    }
    [Serializable] class ThreeFocus
    {
        public string shot, pose, group, firstVisible, hiddenForInspection;
        public float focusM, firstVisibleM, distanceToDatumM;
        public Vector3 surface, camera;
    }

    [MenuItem("Car Repair/Stage 3/Open Ashford Engine Bay")]
    static void OpenThree()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ThreeName + ".unity");
    }

    static Material ThreeFinish(FinishRecipe recipe)
    {
        var shared = AssetDatabase.LoadAssetAtPath<Material>(Two + "/Materials/" + recipe.name + ".mat");
        if (shared) { threeReport.reusedMaterials++; return shared; }
        string path = Three + "/Materials/" + recipe.name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        var c = new Color(recipe.rgba[0], recipe.rgba[1], recipe.rgba[2]).gamma;
        c.a = recipe.name == "Bay Coolant Polymer" ? .48f : 1;
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Metallic", recipe.metallic);
        m.SetFloat("_Smoothness", 1 - recipe.roughness);
        if (c.a < 1) {
            m.SetFloat("_Surface", 1); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = (int)RenderQueue.Transparent;
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0); m.SetShaderPassEnabled("ShadowCaster", false);
        }
        if (recipe.name == "Bay Service Decals") {
            string tex = Three + "/Textures/ServiceDecals.png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(tex);
            if (importer == null) throw new FileNotFoundException(tex);
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; importer.SaveAndReimport(); }
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex));
            m.SetColor("_BaseColor", Color.white);
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static void ThreeLighting()
    {
        cam = new GameObject("Inspection camera").AddComponent<Camera>();
        cam.tag = "MainCamera"; cam.nearClipPlane = .009f; cam.farClipPlane = 80;
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.205f,.222f,.235f);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.80f,.83f,.85f);
        RenderSettings.ambientEquatorColor = new Color(.58f,.58f,.58f);
        RenderSettings.ambientGroundColor = new Color(.42f,.41f,.40f);
        var reflection = AssetDatabase.LoadAssetAtPath<Cubemap>(Two+"/Materials/Inspection-reflection.asset");
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = reflection; RenderSettings.reflectionIntensity = .90f;
        var probe = new GameObject("Inspection reflection").AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Custom; probe.customBakedTexture = reflection; probe.size = V(18,10,18);
        Light("Softbox key",V(48,146,0),1.15f); Light("Studio fill",V(27,-39,0),.62f); Light("Bounce",V(-45,55,0),.32f);
        var key = GameObject.Find("Softbox key").GetComponent<Light>();
        key.shadows = LightShadows.Soft; key.shadowStrength = .53f; key.shadowBias = .015f; key.shadowNormalBias = .025f;
        floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.name = "Studio floor";
        Object.DestroyImmediate(floor.GetComponent<Collider>());
        floor.transform.position = V(0,-.013f,0); floor.transform.localScale = Vector3.one * 8;
        floor.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Two+"/Materials/Studio floor.mat");
    }

    static void ThreeState(StageThreeDisplay.Pose state)
    {
        stageThree.Show(state);
        var active = survey.Values.Where(s => s.r.enabled).ToArray();
        threeReport.poses.Add(new ThreePose {
            pose = state.ToString(), rootInstance = stageThree.GetInstanceID(), activeRenderers = active.Length,
            activeTriangles = active.Sum(s => s.faces.Length/3), activeMaterialSections = active.Sum(s => s.r.sharedMaterials.Length),
            movingMeshes = survey.Count(p => p.Value.r.localToWorldMatrix != threeMatrices[p.Key])
        });
        if (state == StageThreeDisplay.Pose.Supported) {
            var pin = ThreePoint("HoodPropRod", Vec(threeSources["Stay_TipCrossPin"].centre));
            var seat = ThreePoint("HoodMoving", V(.620f,.862f,1.610f));
            threeReport.propPinToReceiverMm = 1000 * Vector3.Distance(pin,seat);
            if (threeReport.propPinToReceiverMm > .5f) throw new InvalidDataException("Prop pin missed bonnet receiver by " + threeReport.propPinToReceiverMm + " mm");
        }
        if (state == StageThreeDisplay.Pose.CoolingInspection) {
            var rest = threeMatrices["Radiator"].MultiplyPoint3x4(Vector3.zero);
            threeReport.radiatorInspectionTranslationM = survey["Radiator"].r.transform.position - rest;
            if (Vector3.Distance(threeReport.radiatorInspectionTranslationM,V(1.22f,.60f,.03f)) > .0001f)
                throw new InvalidDataException("Cooling inspection does not end at the audited radiator park");
        }
        bool removed = state == StageThreeDisplay.Pose.Removed;
        if (survey["HarnessLoose"].r.enabled != removed || survey["HarnessConnected"].r.enabled == removed ||
            survey["BatteryClampsLoose"].r.enabled != removed || survey["BatteryClamps"].r.enabled == removed)
            throw new InvalidDataException("Loom or battery clamp visibility disagrees with pose");
    }

    static Vector3 ThreePoint(string group, Vector3 closed) =>
        survey[group].r.localToWorldMatrix.MultiplyPoint3x4(threeRest[group].MultiplyPoint3x4(closed));

    static string ThreeDigest(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var digest = SHA256.Create()) return BitConverter.ToString(digest.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }

    public static void RunStageThree()
    {
        string review = Environment.GetEnvironmentVariable("ASHFORD_THREE_OUTPUT") ?? Path.GetFullPath("Screenshots/Workshop/AshfordStageThree");
        output = Path.Combine(review, "Views"); Directory.CreateDirectory(output);
        string manifest = Environment.GetEnvironmentVariable("ASHFORD_THREE_MANIFEST") ?? "ArtSource/CarRepair/AshfordStageThree/assembly.json";
        string json = File.ReadAllText(manifest);
        var author = JsonUtility.FromJson<AuthorInfo>(json);
        threeSources = JsonUtility.FromJson<ThreeSources>(json).sources.ToDictionary(s => s.name);
        var recipes = author.recipes.ToDictionary(r => r.name);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ThreeName + ".fbx");
        if (!model) throw new FileNotFoundException(ThreeName + ".fbx");
        var body = new GameObject("Ashford64 - Stage 3 engine bay");
        var geometry = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(geometry, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        geometry.transform.SetParent(body.transform); geometry.name = "Geometry"; Normalize(geometry.transform);
        survey = geometry.GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name, f => new SurfaceMesh(f));
        threeRest = survey.ToDictionary(p => p.Key, p => p.Value.r.worldToLocalMatrix);
        threeMatrices = survey.ToDictionary(p => p.Key, p => p.Value.r.localToWorldMatrix);
        stageThree = body.AddComponent<StageThreeDisplay>(); stageThree.Bind(geometry.transform);
        threeReport = new ThreeRecord {
            unityVersion = Application.unityVersion, graphicsDevice = SystemInfo.graphicsDeviceName,
            importedFbxSha256 = ThreeDigest(ThreeName + ".fbx"), assemblyManifestSha256 = ThreeDigest(manifest),
            renderPipeline = GraphicsSettings.currentRenderPipeline.name, renderers = survey.Count,
            triangles = survey.Values.Sum(s => s.faces.Length/3),
            submeshes = survey.Values.Sum(s => s.r.sharedMaterials.Length)
        };
        if (threeReport.renderers != author.exportMeshes || threeReport.triangles != author.exportTriangles ||
            threeReport.submeshes != author.exportMaterialSections) throw new InvalidDataException("FBX counts differ from assembly.json");
        if (!AssetDatabase.IsValidFolder(Three + "/Materials")) AssetDatabase.CreateFolder(Three, "Materials");
        var cache = new Dictionary<string, Material>();
        foreach (var spec in author.groups) {
            var r = survey[spec.name].r;
            r.sharedMaterials = r.sharedMaterials.Select(imported => {
                string n = imported.name;
                if (!spec.materials.Contains(n)) throw new InvalidDataException("Unexpected material " + n + " on " + spec.name);
                if (!cache.TryGetValue(n, out var finish)) cache.Add(n, finish = ThreeFinish(recipes[n]));
                return finish;
            }).ToArray();
        }
        threeReport.materials = cache.Count;
        ThreeLighting();
        var pipeline = GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        float originalScale = pipeline ? pipeline.renderScale : 1;
        try { if (pipeline) pipeline.renderScale = 1; CaptureThree(); }
        finally { if (pipeline) pipeline.renderScale = originalScale; }
        stageThree.Sweep(0); stageThree.Show(StageThreeDisplay.Pose.Closed);
        foreach (var item in survey) {
            var point = item.Value.points[0];
            float drift = Vector3.Distance(threeMatrices[item.Key].MultiplyPoint3x4(point),item.Value.r.transform.TransformPoint(point));
            threeReport.closedReturnMaxMm = Mathf.Max(threeReport.closedReturnMaxMm,1000*drift);
        }
        if (threeReport.closedReturnMaxMm > .025f || threeReport.poses.Select(p => p.rootInstance).Distinct().Count() != 1)
            throw new InvalidDataException("Closed return or same-instance inspection failed");
        floor.SetActive(true); Ortho(Focus,V(-4.1f,2.0f,3.9f),Vector3.up,1.35f); cam.aspect = 1.75f;
        PrefabUtility.SaveAsPrefabAssetAndConnect(body, ThreeName + ".prefab", InteractionMode.AutomatedAction);
        if (!EditorSceneManager.SaveScene(scene, ThreeName + ".unity")) throw new IOException("Could not save inspection scene");
        AssetDatabase.SaveAssets(); EditorSceneManager.OpenScene(ThreeName + ".unity");
        var reloaded = Object.FindObjectOfType<StageThreeDisplay>();
        if (!reloaded || reloaded.CurrentPose != StageThreeDisplay.Pose.Closed ||
            reloaded.GetComponentsInChildren<MeshFilter>().Length != author.exportMeshes ||
            reloaded.GetComponentsInChildren<Renderer>().Any(r => r.sharedMaterials.Any(m => !m || !AssetDatabase.Contains(m))))
            throw new InvalidDataException("Saved assembly failed to reload");
        threeReport.prefabSceneReloaded = true;
        File.WriteAllText(Path.Combine(review, "Unity-import.json"), JsonUtility.ToJson(threeReport,true));
        Debug.Log("ASHFORD STAGE THREE VERIFIED " + threeReport.renderers + " meshes; " + threeReport.triangles + " triangles");
    }
}
