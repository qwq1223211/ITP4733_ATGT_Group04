using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarRepair.Models;
using UnityEngine;
using Object=UnityEngine.Object;

public static partial class StageZeroStudio
{
    sealed class FourHit {
        public string group,material;
        public float t;
        public bool glass;
    }

    // Read individual submesh material slots for mixed-use meshes. The return
    // list includes distinct front/rear pane surfaces before the first opaque part.
    static List<FourHit> FourTrace(Vector3 from,Vector3 direction,float max)
    {
        var hits=new List<FourHit>();
        foreach (var pair in survey) {
            var mesh=pair.Value;
            if (!mesh.r.enabled || !mesh.r.bounds.IntersectRay(new Ray(from,direction),out float entry) || entry>max) continue;
            var mats=mesh.r.sharedMaterials;
            if (mats.All(m=>m.renderQueue<(int)UnityEngine.Rendering.RenderQueue.Transparent)) {
                float t=mesh.Hit(from,direction);
                if(t<=max) hits.Add(new FourHit{group=pair.Key,t=t});
                continue;
            }
            var mtx=mesh.r.worldToLocalMatrix;var o=mtx.MultiplyPoint3x4(from);var d=mtx.MultiplyVector(direction);
            var shared=mesh.r.GetComponent<MeshFilter>().sharedMesh;
            int offset=0;
            for(int sub=0;sub<mats.Length;sub++) {
                int end=offset+(int)shared.GetIndexCount(sub);
                bool transparent=mats[sub].renderQueue>=(int)UnityEngine.Rendering.RenderQueue.Transparent;
                for (int j=offset;j<end;j+=3) {
                    var a=mesh.points[mesh.faces[j]];var e=mesh.points[mesh.faces[j+1]]-a;var f=mesh.points[mesh.faces[j+2]]-a;
                    var p=Vector3.Cross(d,f);float det=Vector3.Dot(e,p);
                    if(Mathf.Abs(det)<1e-11f)continue;
                    var off=o-a;float u=Vector3.Dot(off,p)/det;if(u<0||u>1)continue;
                    var q=Vector3.Cross(off,e);float v=Vector3.Dot(d,q)/det;if(v<0||u+v>1)continue;
                    float t=Vector3.Dot(f,q)/det;if(t<=0||t>max)continue;
                    if(!hits.Any(h=>h.group==pair.Key && h.material==mats[sub].name && Mathf.Abs(h.t-t)<.0001f))
                        hits.Add(new FourHit{group=pair.Key,t=t,material=mats[sub].name,glass=transparent});
                }
                offset=end;
            }
        }
        return hits.OrderBy(h=>h.t).ToList();
    }

    static void FourNear(string label,string group,Vector3 rest,Vector3 preferred,float fov,float tolerance=.045f,string pane=null)
    {
        var mesh=survey[group];var datum=ThreePoint(group,rest);preferred.Normalize();
        var lateral=Vector3.Cross(preferred,Mathf.Abs(preferred.y)>.9f?Vector3.forward:Vector3.up).normalized;
        var vertical=Vector3.Cross(lateral,preferred).normalized;
        var aims=new List<Vector3>{datum};
        var candidates=new List<Vector3>();
        var mat=mesh.r.localToWorldMatrix;
        for(int i=0;i<mesh.faces.Length;i+=3) {
            var p=mat.MultiplyPoint3x4((mesh.points[mesh.faces[i]]+mesh.points[mesh.faces[i+1]]+mesh.points[mesh.faces[i+2]])/3);
            if((p-datum).sqrMagnitude<tolerance*tolerance)candidates.Add(p);
        }
        foreach(var p in candidates.OrderBy(p=>(p-datum).sqrMagnitude)) {
            if(aims.All(q=>(q-p).sqrMagnitude>.000014f))aims.Add(p);
            if(aims.Count==12)break;
        }
        var dirs=new List<Vector3>{preferred};
        foreach(float slope in new[]{.24f,.54f,.92f})
            for(int i=0;i<8;i++){float a=i*Mathf.PI*.25f;dirs.Add((preferred+slope*(Mathf.Cos(a)*vertical+Mathf.Sin(a)*lateral)).normalized);}
        string blocker="";
        foreach(var dir in dirs)foreach(var aim in aims) {
            var probe=aim+dir*.30f;float h=mesh.Hit(probe,-dir);
            if(float.IsInfinity(h))continue;
            var point=probe-dir*h;
            if((point-datum).magnitude>tolerance)continue;
            var camera=point+dir*.30f;
            if(pane!=null) {
                var far=point+dir*2;
                float outer=survey[pane].Hit(far,-dir);
                if(float.IsInfinity(outer) || outer>2)continue;
                camera=far+dir*(.30f-outer);
            }
            float targetDist=Vector3.Distance(camera,point);
            var hits=FourTrace(camera,-dir,targetDist+.001f);
            if(hits.Count==0)continue;
            var first=hits[0];var opaque=hits.FirstOrDefault(x=>!x.glass);
            var surface=hits.FirstOrDefault(x=>x.group==group);
            if(surface==null||Mathf.Abs(surface.t-targetDist)>.0005f) {blocker=first.group;continue;}
            bool authorized=pane==null?first.group==group:(first.group==pane && Mathf.Abs(first.t-.30f)<.0005f && opaque?.group==group);
            if(!authorized){blocker=first.group+"/"+opaque?.group;continue;}
            Perspective(point,camera-point,fov);
            fourReport.closeups.Add(new FourFocus{shot=label,pose=fourCar.CurrentPose.ToString(),subject=group,measuredTo=pane??group,
                firstOpaque=opaque?.group??"",firstRenderer=first.group,camera=camera,surface=point,focusM=surface.t,firstSurfaceM=first.t,
                datumOffsetM=(point-datum).magnitude,transparentSurfaces=hits.Where(t=>t.glass && t.t<=(opaque?.t??targetDist)+.0001f)
                .Select(t=>new FourPane{group=t.group,material=t.material,distanceM=t.t}).ToList()});
            Shot(label,1280,840);return;
        }
        throw new InvalidDataException(label+" missing sightline toward "+group+" near "+datum.ToString("F3")+"; blocker "+blocker);
    }

    static void CaptureFour()
    {
        StateFour(StageFourDisplay.Pose.Closed);
        floor.SetActive(true);
        var oblique=V(-4.0f,2.25f,4.25f);
        var overview=V(0,.80f,.07f);
        Ortho(overview,oblique,Vector3.up,1.52f);
        var warm=RenderTexture.GetTemporary(256,160,24);cam.targetTexture=warm;
        cam.Render();cam.Render();cam.targetTexture=null;RenderTexture.ReleaseTemporary(warm);
        Shot("state-Closed",1500,960);
        floor.SetActive(false);
        var dirs=new[]{Vector3.forward,Vector3.back,Vector3.left,Vector3.right,Vector3.up,Vector3.down};
        var names=new[]{"front","rear","left","right","top","bottom"};
        for(int i=0;i<names.Length;i++){Ortho(Focus,dirs[i],i>=4?Vector3.right:Vector3.up,1.37f);Shot(names[i]);}
        var errors=new List<string>();
        void Detail(string n,string group,Vector3 pt,Vector3 dir,float fov,float tol=.045f,string pane=null) {
            try{FourNear(n,group,pt,dir,fov,tol,pane);}
            catch(Exception ex){errors.Add(n+" "+ex.Message);Debug.LogWarning("Stage 4 shot "+ex.Message);}
        }
        void Source(string n,string part,Vector3 dir,float fov,float tol=.045f,string pane=null){
            if(!threeSources.TryGetValue(part,out var s)){errors.Add("Missing source "+part);return;}
            Detail(n,s.group,Vec(s.centre),dir,fov,tol,pane);
        }
        var fill=new GameObject("Close inspection fill").AddComponent<Light>();
        fill.type=LightType.Directional;fill.transform.SetParent(cam.transform,false);fill.transform.localRotation=Quaternion.Euler(32,-44,0);fill.intensity=.055f;
        Detail("paint-front-wing","FrontWingLeft",V(-.816f,.80f,1.32f),V(-1,.53f,.28f),70,.085f);
        Detail("paint-hood","HoodMoving",V(-.34f,.94f,1.40f),V(-.65f,.78f,.63f),83,.10f);
        Detail("headlamp-lens","LampFrontLInnerGlass",V(-.457f,.731f,2.005f),V(-.26f,.13f,1),62);
        Source("headlamp-bowl","LampFrontLInner_ReflectorAlloy",V(-.25f,.13f,1),41,.085f,"LampFrontLInnerGlass");
        Source("wiper-spindle","Wiper16_SpindleCap",V(-.30f,1,.42f),27);
        Detail("trunk-finish","BootMoving",V(.26f,1.0f,-2.03f),V(.4f,.82f,-.72f),77,.07f);
        Source("windscreen-dashboard","Dash_DemisterGrille",V(.20f,.55f,1),76,.040f,"Glass_Windscreen");
        Source("side-glass-seat","SeatDriver_HeadRest",V(-1,.11f,.04f),65,.090f,"DoorFL_Glass");
        StateFour(StageFourDisplay.Pose.Open);
        floor.SetActive(true);Ortho(overview,oblique,Vector3.up,1.52f);Shot("state-Open",1500,960);
        Perspective(V(-.02f,.79f,-.13f),V(-1.56f,.26f,-.40f),61);Shot("open-cabin",1440,900);
        Perspective(V(-.17f,.91f,.55f),V(-.24f,.33f,-.83f),78);Shot("driver-eye",1440,900);
        Perspective(V(-.04f,.77f,-.96f),V(-1.32f,.39f,-.13f),61);Shot("rear-cabin",1440,900);
        Perspective(V(0,.73f,1.4f),V(-.90f,.95f,.79f),58);Shot("engine-bay",1440,900);
        floor.SetActive(false);
        Source("gauge-faces","Dial_SpeedometerFace",V(.08f,.75f,-1),45,.040f);
        Source("instrument-cluster","Dial_TachometerFace",V(.04f,.60f,-1),63,.032f);
        Source("radio-controls","Radio_TuningScale",V(-.12f,.21f,-1),69,.024f);
        Detail("door-card-trim","DoorFL_Panel",V(-.744f,.74f,.31f),Quaternion.AngleAxis(64,Vector3.up)*V(1,.19f,-.17f),84,.065f);
        Detail("steering-wheel","SteeringWheel",V(-.393f,1.04f,.29f),V(-.45f,.2f,-1),75,.07f);
        Source("seat-upholstery","SeatDriver_HeadRest",V(-.75f,.14f,.65f),70,.12f);
        Source("rear-cushion","Bench_Cushion",V(-.29f,.95f,.52f),81,.17f);
        Detail("valve-cover","ValveCover",V(.03f,.848f,1.43f),V(-.45f,1,.65f),74);
        Source("battery-label","Battery_RatingPlate",V(.19f,1,.43f),59);
        Source("radiator-cap","Radiator_CapStamp",V(.28f,1,-.45f),44);
        Source("trunk-tub","Body_TubFloorRib-185",V(.2f,1,-.12f),75,.15f);
        Detail("hood-underside","HoodMoving",V(-.255f,.865f,1.53f),V(.22f,-.27f,.93f),69);
        Source("underbody-exhaust","Exhaust_Muffler",V(-.37f,-1,-.32f),71,.09f);
        StateFour(StageFourDisplay.Pose.Removed);
        floor.SetActive(true);Ortho(overview,oblique,Vector3.up,1.52f);Shot("state-Removed",1500,960);
        Perspective(V(0,.77f,1.40f),V(0,1.45f,1.42f),64);Shot("service-layout",1440,900);
        floor.SetActive(false);Detail("exhaust-manifold","EngineFixed",V(.06f,.745f,1.754f),V(.31f,1,.47f),61,.065f);
        Detail("shield-back","HeatShield",V(.065f,.804f,1.786f),V(.2f,-.4f,.97f),65,.09f);
        Object.DestroyImmediate(fill.gameObject);
        fourCar.Show(StageFourDisplay.Pose.Closed);floor.SetActive(true);
        foreach(var v in fourReport.referenceCameras){
            if(v.orthographicSize>0) Ortho(Vec(v.target),Vec(v.position)-Vec(v.target),Vector3.up,v.orthographicSize);
            else Perspective(Vec(v.target),Vec(v.position)-Vec(v.target),v.fov);
            Shot(v.name,627,627);
        }
        if(errors.Count>0)throw new InvalidDataException(string.Join(" / ",errors));
    }
}
