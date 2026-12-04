using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarRepair.Models;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class StageZeroStudio
{
    // The desired datum is in the closed vehicle frame. Probe adjacent faces when
    // it falls inside a slot, or when another installed component occludes it.
    static void ThreeNear(string label, string group, Vector3 closedDatum, Vector3 direction, float fov, float tolerance = .040f)
    {
        var mesh = survey[group];
        if (!mesh.r.enabled) throw new InvalidDataException(group + " is hidden in " + stageThree.CurrentPose);
        var datum = mesh.r.localToWorldMatrix.MultiplyPoint3x4(threeRest[group].MultiplyPoint3x4(closedDatum));
        var preferred = direction.normalized;
        var lateral = Vector3.Cross(preferred, Mathf.Abs(preferred.y) > .9f ? Vector3.forward : Vector3.up).normalized;
        var vertical = Vector3.Cross(lateral,preferred).normalized;
        var aims = new List<Vector3>{ datum };
        var centroids = new List<Vector3>();
        var matrix = mesh.r.localToWorldMatrix;
        for (int k=0; k<mesh.faces.Length; k+=3) {
            var a = mesh.points[mesh.faces[k]]; var b = mesh.points[mesh.faces[k+1]]; var c = mesh.points[mesh.faces[k+2]];
            var p = matrix.MultiplyPoint3x4((a+b+c)/3);
            if ((p-datum).sqrMagnitude < tolerance*tolerance) centroids.Add(p);
        }
        foreach (var p in centroids.OrderBy(v => (v-datum).sqrMagnitude)) {
            if (aims.All(old => (old-p).sqrMagnitude > .000008f)) aims.Add(p);
            if (aims.Count == 20) break;
        }
        var directions = new List<Vector3>{ preferred };
        foreach (float slope in new[]{.22f,.5f,.85f})
            for (int i=0; i<8; i++) {
                float a = i*Mathf.PI/4;
                directions.Add((preferred+slope*(Mathf.Cos(a)*vertical + Mathf.Sin(a)*lateral)).normalized);
            }
        string blocker = "";
        foreach (var dir in directions) foreach (var aim in aims) {
            var start = aim+dir*.30f;
            float h = mesh.Hit(start,-dir);
            if (float.IsInfinity(h)) continue;
            var surface = start-dir*h;
            if ((surface-datum).magnitude > tolerance) continue;
            var camera = surface+dir*.30f;
            float near = mesh.Hit(camera,-dir);
            if (Mathf.Abs(near-.30f)>.0004f) continue;
            string first = group;
            foreach (var other in survey) {
                if (other.Key == group || !other.Value.r.enabled) continue;
                float t = other.Value.Hit(camera,-dir);
                if (t < near) { first = other.Key; near = t; }
            }
            if (first != group) { blocker = first; continue; }
            Perspective(surface,dir*.30f,fov);
            threeReport.closeups.Add(new ThreeFocus {
                shot=label,pose=stageThree.CurrentPose.ToString(),group=group,firstVisible=first,focusM=Vector3.Distance(camera,surface),
                firstVisibleM=near,distanceToDatumM=Vector3.Distance(surface,datum),surface=surface,camera=camera
            });
            Shot(label,1152,768); return;
        }
        throw new InvalidDataException(label + " has no unobstructed 300 mm sightline near " + datum.ToString("F3") + "; blocker " + blocker);
    }

    static void CaptureThree()
    {
        ThreeState(StageThreeDisplay.Pose.Closed);
        floor.SetActive(false);
        string[] names = {"front","rear","left","right","top","bottom"};
        Vector3[] dirs = {Vector3.forward,Vector3.back,Vector3.left,Vector3.right,Vector3.up,Vector3.down};
        for (int i=0; i<6; i++) { Ortho(Focus,dirs[i],i>=4?Vector3.right:Vector3.up,1.37f); Shot(names[i]); }
        floor.SetActive(true);
        var overview = V(.80f,.66f,1.08f);
        Ortho(V(0,.78f,.21f),overview,Vector3.up,1.44f); Shot("state-Closed",1400,860);
        floor.SetActive(false);
        var fill = new GameObject("Inspection fill").AddComponent<Light>(); fill.type=LightType.Directional;
        fill.transform.SetParent(cam.transform,false); fill.transform.localRotation=Quaternion.Euler(16,-23,0); fill.intensity=.40f;
        var errors = new List<string>();
        void NearView(string label,string group,Vector3 anchor,Vector3 dir,float fov,float tol=.040f) {
            try { ThreeNear(label,group,anchor,dir,fov,tol); }
            catch (Exception ex) { Debug.LogWarning("Stage 3 sightline: "+ex.Message); errors.Add(ex.Message); }
        }
        void SourceView(string label, string source, Vector3 dir, float fov, float tol=.040f) {
            var s = threeSources[source]; NearView(label,s.group,Vec(s.centre),dir,fov,tol);
        }
        NearView("wiper-pivot","Wiper16Arm",V(.169f,1.022f,.865f),V(-.2f,1,.48f),32);
        stageThree.Sweep(1);
        Perspective(V(.02f,1.15f,.61f),V(.08f,.78f,.97f),50); Shot("wipers-swept",1152,768);
        stageThree.Sweep(0);
        ThreeState(StageThreeDisplay.Pose.Supported);
        floor.SetActive(true);
        Ortho(V(0,.78f,.21f),overview,Vector3.up,1.44f); Shot("state-Supported",1400,860);
        floor.SetActive(false);
        var bay = V(0,.72f,1.40f);
        Perspective(bay,V(0,.88f,1.29f),54); Shot("bay-front",1400,930);
        Perspective(bay,V(-1.08f,.90f,.46f),56); Shot("bay-left",1400,930);
        Perspective(bay,V(1.08f,.90f,.46f),56); Shot("bay-right",1400,930);
        NearView("valve-cover","ValveCover",V(.025f,.847f,1.432f),V(-.50f,1,.64f),69);
        NearView("cover-fastener","ValveBolt1",V(.194f,.825f,1.669f),V(.4f,1,.2f),35);
        NearView("shield-installed","HeatShield",V(.065f,.804f,1.786f),V(.3f,1,.45f),62,.09f);
        NearView("shield-nut","ShieldNut",V(-.022f,.853f,1.758f),V(.15f,1,.33f),40);
        NearView("airbox-clip","AirboxClipLeft",V(-.324f,.704f,1.398f),V(.30f,.9f,.8f),47);
        NearView("airbox-lid","AirboxLid",V(-.42f,.718f,1.29f),V(-.28f,1,.48f),62,.08f);
        NearView("battery-installed","Battery",V(.425f,.779f,1.551f),V(.12f,1,.41f),60);
        NearView("battery-clamp","BatteryClamps",V(.339f,.791f,1.427f),V(-.2f,1,.15f),42);
        NearView("lamp-plug-installed","LampPlug",V(-.445f,.807f,1.895f),V(.32f,1,-.60f),32);
        stageThree.ReleaseLampLatch(true);
        SourceView("lamp-latch-release","LampPlug_ThumbPad",V(.21f,1,-.32f),25);
        stageThree.ReleaseLampLatch(false);
        SourceView("stay-base","Stay_PivotPin",V(-.58f,.61f,.63f),41);
        fill.intensity=.65f;
        NearView("stay-receiver","HoodMoving",V(.620f,.862f,1.610f),V(-.9f,.1f,.65f),23);
        fill.intensity=.40f;
        SourceView("brake-fluid","BrakeMaster_FluidLegend",V(.1f,1,.6f),54);
        NearView("coolant-bottle","CoolantBottleGlass",V(.477f,.714f,1.804f),V(.22f,1,.21f),51);
        SourceView("radiator-cap","Radiator_CapStamp",V(.26f,1,-.45f),52);
        SourceView("upper-hose","Coolant_UpperMouldedHose",V(-.28f,1,.12f),63,.060f);
        ThreeState(StageThreeDisplay.Pose.Removed);
        floor.SetActive(true);
        Ortho(V(0,.78f,.21f),overview,Vector3.up,1.44f); Shot("state-Removed",1400,860);
        floor.SetActive(false);
        Perspective(V(0,.78f,1.4f),V(.0f,1.45f,1.42f),64); Shot("service-layout",1400,930);
        NearView("rocker-gear","EngineFixed",V(0,.759f,1.415f),V(.21f,1,.33f),60);
        NearView("exhaust-runners","EngineFixed",V(.060f,.745f,1.754f),V(.31f,1,.47f),64,.085f);
        NearView("valve-cover-back","ValveCover",V(.117f,.758f,1.45f),V(.40f,-.67f,.86f),99,.075f);
        NearView("heat-shield-back","HeatShield",V(.065f,.804f,1.786f),V(.2f,-.4f,.97f),65,.09f);
        NearView("airbox-tray","AirboxLower",V(-.420f,.635f,1.295f),V(-.18f,1,.48f),62,.06f);
        NearView("airbox-lid-back","AirboxLid",V(-.420f,.730f,1.27f),V(.32f,.48f,.88f),68,.049f);
        NearView("filter-back","AirFilter",V(-.420f,.67f,1.295f),V(.16f,-.64f,-.78f),65,.07f);
        NearView("battery-tray","BayFixed",V(.425f,.591f,1.505f),V(.3f,1,.38f),64);
        NearView("battery-back","Battery",V(.425f,.68f,1.398f),V(.30f,.15f,-1),61);
        NearView("lamp-plug-back","LampPlug",V(-.469f,.791f,1.897f),V(-.58f,.43f,-.12f),26);
        NearView("lamp-receiver","LampFrontLReceiver",V(-.457f,.791f,1.897f),V(.9f,.50f,.05f),34);
        fill.intensity=.65f;
        NearView("wiper-blade-back","Wiper16Blade",V(.410f,1.0425f,.792f),V(.62f,-.42f,.74f),13,.0045f);
        SourceView("wiper-blade-receiver","Wiper16_LockSpring",V(.60f,1,-.14f),10,.009f);
        fill.intensity=.40f;
        ThreeState(StageThreeDisplay.Pose.CoolingInspection);
        Perspective(V(1.08f,1.13f,1.87f),V(.55f,.59f,-1.04f),52); Shot("cooling-assembly",1152,768);
        var fan = Vec(threeSources["Fan_CentreMotor"].centre);
        Perspective(fan,V(-.50f,.66f,-.49f),60); Shot("cooling-slot",1152,768);
        NearView("radiator-core","Radiator",V(.06f,.55f,1.872f),V(.20f,.27f,1),73);
        NearView("radiator-back","Radiator",V(-.08f,.56f,1.83f),V(-.27f,.18f,-1),78);
        SourceView("radiator-fan-back","Fan_CentreMotor",V(-.72f,.86f,-.68f),72,.065f);
        SourceView("radiator-filler-neck","Radiator_BayonetFillerNeck",V(.31f,1,.46f),40);
        NearView("radiator-cap-back","RadiatorCap",V(.255f,.755f,1.850f),V(-.48f,-.55f,-.68f),33);
        SourceView("radiator-receiver","Radiator_CradleCushion",V(.48f,.75f,.13f),48,.023f);
        SourceView("accessory-drive","Alternator_NoseBearing",V(-.47f,.66f,.81f),68,.055f);
        SourceView("underbody-exhaust","Exhaust_Muffler",V(-.37f,-1,-.32f),73,.09f);
        ThreeNear("brake-wheel-vent","ChassisRails",V(-.818f,.440f,1.34f),Vector3.left,58,.005f);
        var wheel = survey["WheelFL"].r;
        wheel.enabled = false;
        try {
            SourceView("brake-caliper","BrakeCaliper_Jaw",V(-1,.19f,-.18f),66,.025f);
            var shot = threeReport.closeups.Find(s => s.shot == "brake-caliper");
            if (shot != null) shot.hiddenForInspection = wheel.name;
        } finally { wheel.enabled = true; }
        Object.DestroyImmediate(fill.gameObject);
        if (errors.Count > 0) throw new InvalidDataException("Stage 3 closeup checks: " + string.Join(" / ",errors));
    }
}
