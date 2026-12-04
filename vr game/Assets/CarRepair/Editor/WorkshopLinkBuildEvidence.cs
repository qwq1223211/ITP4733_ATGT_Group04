using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace CarRepair.Editor
{
    static class WorkshopLinkBuildEvidence
    {
        [Serializable] sealed class Configuration {
            public string unityVersion,target,backend,stereoMode;
            public bool initManagerOnStart,oculusTouch,originalFrameTimingStats,buildFrameTimingStats,automaticGraphicsApi;
            public string[] loaders,features,graphicsApis;
        }
        public static void Capture(string destination,bool originalTimings) {
            var group=BuildTargetGroup.Standalone;
            var xr=XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(group);
            var open=OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            var touch=open?open.GetFeature<OculusTouchControllerProfile>():null;
            var snapshot=new Configuration{unityVersion=Application.unityVersion,target=BuildTarget.StandaloneWindows64.ToString(),
                backend=PlayerSettings.GetScriptingBackend(group).ToString(),
                initManagerOnStart=xr && xr.InitManagerOnStart,
                loaders=xr && xr.Manager?xr.Manager.activeLoaders.Select(l=>l.GetType().FullName).ToArray():Array.Empty<string>(),
                features=open?open.GetFeatures<OpenXRFeature>().Where(f=>f.enabled).Select(f=>f.GetType().Name).ToArray():Array.Empty<string>(),
                stereoMode=open?open.renderMode.ToString():"unavailable",oculusTouch=touch && touch.enabled,
                graphicsApis=PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64).Select(x=>x.ToString()).ToArray(),
                automaticGraphicsApi=PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64),
                originalFrameTimingStats=originalTimings,buildFrameTimingStats=PlayerSettings.enableFrameTimingStats};
            File.WriteAllText(destination,JsonUtility.ToJson(snapshot,true));
            if(!snapshot.initManagerOnStart || !snapshot.loaders.Contains(typeof(OpenXRLoader).FullName) || !snapshot.oculusTouch ||
                !snapshot.graphicsApis.Contains("Direct3D11") || !snapshot.buildFrameTimingStats)
                throw new InvalidDataException("Quest Link diagnostic configuration incomplete. See "+destination);
        }
    }
}
