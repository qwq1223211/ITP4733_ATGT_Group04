using System;
using System.IO;
using UnityEditor;
using UnityEngine.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CarRepair.Editor
{
    public static class WorkshopShiftBuild
    {
        public const string ScenePath="Assets/Scenes/VR game.unity";

        [MenuItem("Tools/CarRepair/Build Windows workshop shift")]
        public static void Windows()
        {
            var previous=SceneManager.GetActiveScene();
            var scene=SceneManager.GetSceneByPath(ScenePath);
            bool opened=!scene.IsValid() || !scene.isLoaded;
            try
            {
                if(opened) scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
                WorkshopShift shift=null;
                foreach(var root in scene.GetRootGameObjects())
                {
                    shift=root.GetComponentInChildren<WorkshopShift>(true);
                    if(shift) break;
                }
                if(!shift) throw new InvalidOperationException("The main scene does not contain a workshop shift.");
            }
            finally
            {
                if(opened && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene,true);
                if(previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
            if(!Resources.Load<Material>("WorkshopDisplayInk")) throw new InvalidOperationException("The inspection monitor material is missing.");
            var wash=Resources.Load<AshfordWashGeometry>("AshfordWash");
            if(!wash || wash.zones==null || wash.zones.Length!=7 || wash.panels==null || wash.panels.Length==0)
                throw new InvalidOperationException("Bake the Ashford wash surfaces before building the workshop.");
            FleetVehicleLibrary.Load();
            var contacts=Resources.Load<WorkshopCollisionLibrary>(WorkshopCollisionLibrary.ResourceName);
            if(!contacts) throw new InvalidOperationException("The workshop's baked tool contact surfaces are missing.");
            foreach(string panel in new[]{"BodyShell","HoodPanel","MarlinHatch bodywork","CourierVan bodywork"})
            {
                var data=contacts.Find(panel);
                if(data.positions==null || data.positions.Length<3 || data.triangles==null || data.triangles.Length<3)
                    throw new InvalidOperationException("Empty tool contact geometry for "+panel);
            }
            foreach(string vehicle in new[]{"MarlinHatch","CourierVan","CourierServiceWheel"})
                if(!Resources.Load<GameObject>("ShiftVehicles/"+vehicle)) throw new InvalidOperationException("Missing fleet model "+vehicle);
            string dir=Environment.GetEnvironmentVariable("WORKSHOP_PLAYER_OUTPUT");
            if(string.IsNullOrEmpty(dir)) dir=Path.GetFullPath("Builds/WorkshopShift-Windows-x64");
            Directory.CreateDirectory(dir);
            var group=BuildTargetGroup.Standalone;
            var configured=PlayerSettings.GetScriptingBackend(group);
            bool originalTimings=PlayerSettings.enableFrameTimingStats;
            string fieldEvidence=Environment.GetEnvironmentVariable("WORKSHOP_LINK_BUILD_EVIDENCE");
            string variants=Path.Combine(EditorApplication.applicationContentsPath,"PlaybackEngines/WindowsStandaloneSupport/Variations");
            bool useMono=configured==ScriptingImplementation.IL2CPP
                && !Directory.Exists(Path.Combine(variants,"win64_player_nondevelopment_il2cpp"))
                && Directory.Exists(Path.Combine(variants,"win64_player_nondevelopment_mono"));
            try
            {
                if(useMono)
                {
                    Debug.Log("Using the installed Windows x64 Mono player module for the workshop demo.");
                    PlayerSettings.SetScriptingBackend(group,ScriptingImplementation.Mono2x);
                }
                if(!string.IsNullOrEmpty(fieldEvidence)) {
                    PlayerSettings.enableFrameTimingStats=true;
                    WorkshopLinkBuildEvidence.Capture(fieldEvidence,originalTimings);
                }
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes=new[]{WorkshopMainMenu.ScenePath,ScenePath},locationPathName=Path.Combine(dir,"WorkshopShift.exe"),
                    target=BuildTarget.StandaloneWindows64,options=BuildOptions.None
                });
                if(report.summary.result!=BuildResult.Succeeded)
                    throw new InvalidOperationException("Workshop player build failed: "+report.summary.result+" with "+report.summary.totalErrors+" errors.");
                Debug.Log("Workshop shift Windows build succeeded: "+report.summary.outputPath);
            }
            finally
            {
                if(!string.IsNullOrEmpty(fieldEvidence)) PlayerSettings.enableFrameTimingStats=originalTimings;
                if(useMono) PlayerSettings.SetScriptingBackend(group,configured);
            }
        }
    }
}


