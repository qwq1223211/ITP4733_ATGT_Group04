using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using CarRepair.Models;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using Object=UnityEngine.Object;

// Run in a separate desktop editor process without -quit. The saved Stage 4
// scene supplies one camera, identical lights and floor for both vehicles.
public static class StageFourCounters
{
    const string Pending="Ashford4.CounterRun";
    [Serializable] class Sample {
        public int frame;
        public long batches,drawCalls,setPasses;
        public int editorBatches,editorDrawCalls,editorSetPasses;
    }
    [Serializable] class View { public string vehicle,pose,shadowPolicy; public List<Sample> samples=new List<Sample>(); }
    [Serializable] class Results {
        public string unityVersion,device,method,stage3FbxSha256,stage4FbxSha256;
        public int width=1200,height=800,cameraRenders;
        public List<View> captures=new List<View>();
    }
    static Results report;
    static StageFourDisplay finished;
    static StageThreeDisplay baseline;
    static Camera camera;
    static Renderer[] fineCasters;
    static RenderTexture target;
    static ProfilerRecorder batches,calls,passes;
    static int index,startFrame,lastFrame,renderCount;
    static double deadline;

    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/AshfordStageFour/Ashford64-Stage4.unity");
        var xr=UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
        if(xr) xr.InitManagerOnStart=false;
        SessionState.SetBool(Pending,true);
        Install(); EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod] static void Install()
    {
        if (!SessionState.GetBool(Pending,false)) return;
        deadline=EditorApplication.timeSinceStartup+80;
        EditorApplication.update-=Tick; EditorApplication.update+=Tick;
    }
    static void Rendered(ScriptableRenderContext context,Camera c) { if(c==camera) renderCount++; }
    static string Digest(string path)
    {
        using(var f=File.OpenRead(path))using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    static void Tick()
    {
        try {
            if(EditorApplication.timeSinceStartup>deadline) throw new TimeoutException("Play Mode did not advance");
            if(!EditorApplication.isPlaying || !Application.isPlaying || Time.frameCount<3)return;
            if(report==null) {
                Application.runInBackground=true;
                finished=Object.FindObjectOfType<StageFourDisplay>();
                fineCasters=Array.FindAll(finished.GetComponentsInChildren<Renderer>(),r=>r.shadowCastingMode==ShadowCastingMode.Off);
                var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/AshfordStageThree/Ashford64-Stage3.prefab");
                baseline=Object.Instantiate(source).GetComponent<StageThreeDisplay>();
                camera=Camera.main;
                target=new RenderTexture(1200,800,24);
                target.Create(); camera.targetTexture=target;camera.aspect=1.5f;
                camera.orthographic=true;camera.orthographicSize=1.52f;
                var aim=new Vector3(0,.8f,.07f);
                camera.transform.position=aim+new Vector3(-4,2.25f,4.25f).normalized*9;camera.transform.LookAt(aim);
                RenderPipelineManager.endCameraRendering+=Rendered;
                batches=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Batches Count");
                calls=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count");
                passes=ProfilerRecorder.StartNew(ProfilerCategory.Render,"SetPass Calls Count");
                report=new Results{unityVersion=Application.unityVersion,device=SystemInfo.graphicsDeviceName,
                    stage3FbxSha256=Digest("Assets/AshfordStageThree/Ashford64-Stage3.fbx"),
                    stage4FbxSha256=Digest("Assets/AshfordStageFour/Ashford64-Stage4.fbx"),
                    method="One desktop URP camera, 1200x800 target; shared studio, light/shadow passes and floor. Floor-only control then Stage 3 and Stage 4 on the same camera. Six settled frames per pose. Counters include editor/player rendering overhead."};
                Pose(0);
            }
            int frame=Time.frameCount;
            if(frame==lastFrame)return;lastFrame=frame;
            if(frame-startFrame<8)return;
            var view=report.captures[index];
            view.samples.Add(new Sample{frame=frame,batches=batches.Valid?batches.LastValue:-1,drawCalls=calls.Valid?calls.LastValue:-1,
                setPasses=passes.Valid?passes.LastValue:-1,editorBatches=UnityStats.batches,editorDrawCalls=UnityStats.drawCalls,editorSetPasses=UnityStats.setPassCalls});
            if(view.samples.Count<6)return;
            if(index<9){Pose(index+1);return;}
            report.cameraRenders=renderCount;
            string output=Environment.GetEnvironmentVariable("ASHFORD_FOUR_OUTPUT")??"Screenshots/Workshop/AshfordStageFour";
            File.WriteAllText(Path.Combine(output,"Desktop-render-counters.json"),JsonUtility.ToJson(report,true));
            Debug.Log("ASHFORD STAGE FOUR COUNTERS: "+renderCount+" camera renders");
            Cleanup();EditorApplication.Exit(0);
        } catch(Exception ex) {Debug.LogException(ex);Cleanup();EditorApplication.Exit(1);}
    }
    static void Pose(int next)
    {
        index=next;startFrame=Time.frameCount;
        finished.gameObject.SetActive(index>=4);
        baseline.gameObject.SetActive(index>0 && index<4);
        if(index>0 && index<4) baseline.Show((StageThreeDisplay.Pose)(index-1));
        if(index>=4) {
            foreach(var r in fineCasters) r.shadowCastingMode=index<7?ShadowCastingMode.Off:ShadowCastingMode.On;
            finished.Show((StageFourDisplay.Pose)((index-4)%3));
        }
        report.captures.Add(new View{vehicle=index==0?"Floor":index<4?"Stage 3":"Stage 4",
            pose=index==0?"Control":index<4?baseline.CurrentPose.ToString():finished.CurrentPose.ToString(),
            shadowPolicy=index==0?"Control":index<4?"Stage 3 prefab":index<7?"Stage 4 prefab":"Fine detail casters restored"});
    }
    static void Cleanup()
    {
        EditorApplication.update-=Tick;RenderPipelineManager.endCameraRendering-=Rendered;
        if(batches.Valid)batches.Dispose();if(calls.Valid)calls.Dispose();if(passes.Valid)passes.Dispose();
        SessionState.EraseBool(Pending);
    }
}
