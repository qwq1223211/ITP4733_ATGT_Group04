using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace CarRepair.Editor
{
    internal static class AshfordWorkshopChecks
    {
        const string Source="Assets/AshfordStageFour/Ashford64-Stage4.prefab";
        [Serializable] sealed class ParkedEvidence {public string scene,hierarchy,source,adapterId,playModeAdapterId;public int parkedCount,visibleSealedMeshes;
            public bool legacyActive,consumedByFirstTicket;public Vector3 scale,position;}
        internal static void ParkedBeforePlay() {
            var scene=SceneManager.GetActiveScene();
            var parked=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<AshfordServiceCar>(true)).Single();
            var legacy=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<ServiceVehicle>(true)).Single();
            string path=parked.name;for(var p=parked.transform.parent;p;p=p.parent)path=p.name+"/"+path;
            var source=PrefabUtility.GetCorrespondingObjectFromOriginalSource(parked.gameObject);
            var id=GlobalObjectId.GetGlobalObjectIdSlow(parked).ToString();
            var report=new ParkedEvidence{scene=scene.path,hierarchy=path,source=AssetDatabase.GetAssetPath(source),
                adapterId=id,parkedCount=Object.FindObjectsOfType<AshfordServiceCar>().Length,
                visibleSealedMeshes=parked.GetComponentsInChildren<MeshRenderer>().Count(r=>r.enabled),
                legacyActive=legacy.gameObject.activeInHierarchy,position=parked.transform.position,scale=parked.transform.lossyScale};
            File.WriteAllText(Path.Combine(Output,"Edit-mode-parked.json"),JsonUtility.ToJson(report,true));
            if(report.source!=Source || report.parkedCount!=1 || report.legacyActive || report.visibleSealedMeshes!=101)
                throw new InvalidDataException("Edit Mode workshop parked car or legacy visibility incorrect");
            var eye=parked.transform.TransformPoint(new Vector3(-3.7f,1.8f,3.8f));
            var target=parked.transform.TransformPoint(new Vector3(0,.74f,.05f));
            WorkshopShiftSceneAudit.Render("edit-mode-parked.png",eye,target,50);
        }
        internal static void FirstTicketUsesParked(WorkshopShift shop) {
            string path=Path.Combine(Output,"Edit-mode-parked.json");
            var report=JsonUtility.FromJson<ParkedEvidence>(File.ReadAllText(path));
            var car=((FirstSedanJob)shop.ActiveJob).Car;
            var actual=GlobalObjectId.GetGlobalObjectIdSlow(car);
            if(!GlobalObjectId.TryParse(report.adapterId,out var original))throw new InvalidDataException("Could not resolve edit-mode parked adapter ID.");
            report.playModeAdapterId=actual.ToString();
            // Unity serializes a nested prefab's scene-local ID as the source ID XOR
            // instance ID when it flattens the scene for Play Mode.
            report.consumedByFirstTicket=report.adapterId==report.playModeAdapterId ||
                (original.assetGUID==actual.assetGUID && original.targetPrefabId!=0 && actual.targetPrefabId==0 &&
                 (original.targetObjectId ^ original.targetPrefabId)==actual.targetObjectId);
            File.WriteAllText(path,JsonUtility.ToJson(report,true));
            if(!report.consumedByFirstTicket)throw new InvalidDataException("First job did not bind the parked adapter. Edit "+report.adapterId+"; Play "+report.playModeAdapterId);
        }
        [Serializable] sealed class LiveBinding {public string scene,controller,libraryAsset,referenceAsset,guid,visibleParkedCar;
            public long fileId;public bool dirtyBefore,dirtyAfter,legacyActive;public int enabledCarMeshes;}
        [MenuItem("Tools/CarRepair/Verify active Ashford ticket binding")]
        public static void VerifyActiveBinding() {
            var scene=SceneManager.GetActiveScene();
            if(scene.path!=WorkshopShiftBuild.ScenePath)throw new InvalidOperationException("First open the actual workshop scene.");
            var owner=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<WorkshopShift>(true)).Single();
            var library=FleetVehicleLibrary.Load();var asset=library.firstSedan;
            var record=new LiveBinding{scene=scene.path,controller=owner.name,libraryAsset=AssetDatabase.GetAssetPath(library),dirtyBefore=scene.isDirty};
            if(!asset || AssetDatabase.GetAssetPath(asset)!=Source)
                throw new InvalidDataException("The active workshop fleet has an unresolved Ashford prefab.");
            record.referenceAsset=AssetDatabase.GetAssetPath(asset);
            if(!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset,out record.guid,out record.fileId))
                throw new InvalidDataException("Prefab identity unavailable");
            var parked=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<AshfordServiceCar>(true)).Single();
            var legacy=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<ServiceVehicle>(true)).Single();
            if(!parked.gameObject.activeInHierarchy || PrefabUtility.GetCorrespondingObjectFromOriginalSource(parked.gameObject)!=asset ||
                legacy.gameObject.activeInHierarchy)throw new InvalidDataException("The open editor does not show the sealed parked car.");
            record.visibleParkedCar=parked.name;record.enabledCarMeshes=parked.GetComponentsInChildren<MeshRenderer>().Count(r=>r.enabled);
            record.legacyActive=legacy.gameObject.activeInHierarchy;
            record.dirtyAfter=scene.isDirty;
            string dest=Path.GetFullPath("Screenshots/Workshop/AshfordGameplay/Main-editor.json");
            Directory.CreateDirectory(Path.GetDirectoryName(dest));File.WriteAllText(dest,JsonUtility.ToJson(record,true));
            Debug.Log("Active Ashford ticket binding verified "+record.referenceAsset);
        }
        [Serializable] sealed class Clearance {public string part,support;public float treadY,supportY,gapM;}
        [Serializable] sealed class Pad {public string pad,underside;public float padTopY,gapM;}
        [Serializable] sealed class StowedArm {public string part; public float railClearanceM;}
        [Serializable] sealed class Vehicle {
            public string prefab,scene;public int boundMeshes;public Vector3 scale,position,rotation;
            public List<Clearance> tires=new List<Clearance>();public List<Pad> liftPads=new List<Pad>();
            public List<StowedArm> stowedArms=new List<StowedArm>();
        }
        [Serializable] sealed class Eye {
            public string view,eye,firstPane,firstOpaque,paneMaterial;public Vector3 origin,direction;
            public Vector3 vehicleOrigin,vehicleDirection,opaqueVehicleHit;
            public int queue,sortingOrder;public bool depthWrite;
            public float paneM,opaqueM;
        }
        [Serializable] sealed class Stereo {public string mode="Desktop parallel stereo inspection cameras; symmetric 64 mm IPD, not physical Quest tracking.";public List<Eye> eyes=new List<Eye>();}
        [Serializable] sealed class DrawWindow {public string label;public Vector3 camera;public int renderedCameraFrames;
            public long[] drawCalls,batches,setPasses;public float[] updateIntervalsMs;}
        [Serializable] sealed class DesktopPerf {public string device,pipeline,unity;public int targetWidth=1200,targetHeight=800;public float renderScale;
            public List<DrawWindow> windows=new List<DrawWindow>();}
        static DesktopPerf desktop;
        static string Output => Environment.GetEnvironmentVariable("WORKSHOP_EVIDENCE")??Path.GetFullPath("Temp/WorkshopAudit");

        sealed class Surface {
            public Renderer renderer;readonly Vector3[] vertices;readonly int[] triangles;
            public Surface(MeshFilter f) {
                renderer=f.GetComponent<Renderer>();
                using(var data=MeshUtility.AcquireReadOnlyMeshData(f.sharedMesh)){
                    var mesh=data[0];
                    using(var array=new NativeArray<Vector3>(mesh.vertexCount,Allocator.Temp)){mesh.GetVertices(array);vertices=array.ToArray();}
                    var faces=new List<int>();
                    for(int n=0;n<mesh.subMeshCount;n++)using(var indices=new NativeArray<int>(mesh.GetSubMesh(n).indexCount,Allocator.Temp)){
                        mesh.GetIndices(indices,n);faces.AddRange(indices.ToArray());
                    }
                    triangles=faces.ToArray();
                }
            }
            public float MinimumY() {
                var m=renderer.localToWorldMatrix;return vertices.Min(p=>m.MultiplyPoint3x4(p).y);
            }
            public float Hit(Vector3 from,Vector3 dir){
                if(!renderer.bounds.IntersectRay(new Ray(from,dir)))return float.PositiveInfinity;
                var m=renderer.worldToLocalMatrix;var o=m.MultiplyPoint3x4(from);var d=m.MultiplyVector(dir);
                float first=float.PositiveInfinity;
                for(int j=0;j<triangles.Length;j+=3){
                    var a=vertices[triangles[j]];var ab=vertices[triangles[j+1]]-a;var ac=vertices[triangles[j+2]]-a;
                    var p=Vector3.Cross(d,ac);float det=Vector3.Dot(ab,p);if(Mathf.Abs(det)<1e-11f)continue;
                    var off=o-a;float u=Vector3.Dot(off,p)/det;if(u<0||u>1)continue;
                    var q=Vector3.Cross(off,ab);float v=Vector3.Dot(d,q)/det;if(v<0||u+v>1)continue;
                    float t=Vector3.Dot(ac,q)/det;if(t>0 && t<first)first=t;
                }
                return first;
            }
        }
        static Dictionary<string,Surface> surfaces;
        static AshfordServiceCar current;
        static Stereo stereo;
        internal static void CheckAssembly(WorkshopShift shop) {
            var job=(FirstSedanJob)shop.ActiveJob;current=job.Car;
            if(!current||shop.Sedan!=current.Frame)throw new InvalidDataException("First ticket does not own the Ashford instance.");
            var vehicle=new Vehicle{prefab=Source,scene=shop.gameObject.scene.path,position=current.Frame.position,
                scale=current.Frame.lossyScale,rotation=current.Frame.eulerAngles};
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            surfaces=new Dictionary<string,Surface>();
            foreach(var src in prefab.GetComponentsInChildren<MeshFilter>(true)){
                var live=current.Part(src.name);var r=live.GetComponent<Renderer>();
                if(live.GetComponent<MeshFilter>().sharedMesh!=src.sharedMesh ||
                   !src.GetComponent<Renderer>().sharedMaterials.SequenceEqual(r.sharedMaterials))
                    throw new InvalidDataException("Workshop binding lost sealed mesh or materials: "+src.name);
                surfaces.Add(src.name,new Surface(live.GetComponent<MeshFilter>()));
            }
            vehicle.boundMeshes=surfaces.Count;
            if(vehicle.boundMeshes!=103 || (vehicle.scale-Vector3.one).magnitude>.001f)throw new InvalidDataException("Asset count or unit scale incorrect.");
            Physics.SyncTransforms();
            foreach(string wheel in new[]{"WheelFL","WheelFR","WheelRL","WheelRR"}){
                var s=surfaces[wheel];float bottom=s.MinimumY();
                var from=s.renderer.bounds.center;from.y=bottom+.32f;
                var hit=Physics.RaycastAll(from,Vector3.down,2f,Physics.AllLayers,QueryTriggerInteraction.Ignore)
                    .Where(h=>!h.transform.IsChildOf(current.Frame) && h.normal.y>.60f).OrderBy(h=>h.distance).FirstOrDefault();
                vehicle.tires.Add(new Clearance{part=wheel,treadY=bottom,support=hit.collider?hit.collider.name:"unavailable",
                    supportY=hit.point.y,gapM=hit.collider?bottom-hit.point.y:-999});
            }
            foreach(var pad in Object.FindObjectsOfType<MeshCollider>().Where(c=>c.enabled && c.name.StartsWith("Lift pad",StringComparison.Ordinal))){
                var pos=pad.bounds.center;float top=pad.bounds.max.y;pos.y=top-.35f;
                var hits=surfaces.Where(p=>p.Value.renderer.enabled).Select(p=>(p.Key,depth:p.Value.Hit(pos,Vector3.up))).OrderBy(h=>h.depth).First();
                vehicle.liftPads.Add(new Pad{pad=pad.name,padTopY=top,underside=float.IsInfinity(hits.depth)?"":hits.Key,
                    gapM=float.IsInfinity(hits.depth)?-999:hits.depth-.35f});
            }
            var lift=shop.Cart.parent.Find("VehicleLift");
            var rail=lift.GetComponentsInChildren<MeshCollider>().Where(c=>c.name.StartsWith("Wheel track",StringComparison.Ordinal)).ToArray();
            foreach(var part in lift.GetComponentsInChildren<MeshCollider>().Where(c=>
                c.name.StartsWith("Arm sleeve",StringComparison.Ordinal) || c.name.StartsWith("Telescoping arm",StringComparison.Ordinal) ||
                c.name.StartsWith("Lift pad",StringComparison.Ordinal)))
            {
                var bound=part.bounds;
                var track=rail.OrderBy(c=>Mathf.Abs(c.bounds.center.x-bound.center.x)).First().bounds;
                float clearance=bound.center.x<track.center.x ? track.min.x-bound.max.x : bound.min.x-track.max.x;
                vehicle.stowedArms.Add(new StowedArm{part=part.name,railClearanceM=clearance});
            }
            File.WriteAllText(Path.Combine(Output,"Workshop-assembly.json"),JsonUtility.ToJson(vehicle,true));
            if(vehicle.tires.Any(t=>!t.support.StartsWith("Wheel track",StringComparison.Ordinal) || Mathf.Abs(t.gapM)>.001f))
                throw new InvalidDataException("Tire must meet wheel track within 1 mm; see Workshop-assembly.json");
            if(vehicle.stowedArms.Count!=0 || lift.GetComponentsInChildren<Renderer>().Any(r=>r.enabled && !FirstSedanJob.IsWheelTrack(r.name)) ||
                lift.GetComponentsInChildren<Collider>().Any(c=>c.enabled && !FirstSedanJob.IsWheelTrack(c.name)))
                throw new InvalidDataException("Only the two floor tracks may remain visible or solid in the first ticket.");
            var note=shop.Cart.Find("Handwritten service note");
            if(!note || note.GetComponentsInChildren<TMPro.TextMeshPro>().Length!=5)
                throw new InvalidDataException("The first-ticket checklist must be on the physical cart.");
            WorkshopShiftSceneAudit.Render("cart-note.png",note.position+Vector3.up*.55f-shop.Cart.forward*.25f,note.position,50);
            Picture("first-dirty",new Vector3(-3.7f,1.8f,3.8f),new Vector3(0,.74f,.05f),50);
            Picture("first-on-lift",new Vector3(-2.7f,.36f,2.68f),new Vector3(0,.25f,.16f),59);
        }
        static void Picture(string name,Vector3 from,Vector3 to,float fov) =>
            WorkshopShiftSceneAudit.Render(name+".png",current.Point(from),current.Point(to),fov);

        internal static IEnumerator DesktopWindow(WorkshopShift shop,string label) {
            const int count=30;
            var cam=shop.Player.Head.GetComponent<Camera>();
            if(!cam || UnityEngine.XR.XRSettings.isDeviceActive)throw new InvalidDataException("Desktop benchmark needs one non-XR head camera.");
            if(desktop==null || label=="Wash arrival") desktop=new DesktopPerf{device=SystemInfo.graphicsDeviceName,
                pipeline=GraphicsSettings.currentRenderPipeline.name,unity=Application.unityVersion,
                renderScale=(GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)?.renderScale??1};
            var w=new DrawWindow{label=label,camera=cam.transform.position,drawCalls=new long[count],batches=new long[count],
                setPasses=new long[count],updateIntervalsMs=new float[count]};
            var previous=cam.targetTexture;float aspect=cam.aspect;
            var rt=RenderTexture.GetTemporary(desktop.targetWidth,desktop.targetHeight,24);
            var calls=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count");
            var batches=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Batches Count");
            var passes=ProfilerRecorder.StartNew(ProfilerCategory.Render,"SetPass Calls Count");
            void Rendered(ScriptableRenderContext context,Camera c){if(c==cam)w.renderedCameraFrames++;}
            try {
                cam.targetTexture=rt;cam.aspect=(float)rt.width/rt.height;RenderPipelineManager.endCameraRendering+=Rendered;
                for(int i=0;i<8;i++)yield return null;
                w.renderedCameraFrames=0;
                for(int i=0;i<count;i++){
                    yield return null;
                    w.drawCalls[i]=calls.Valid?calls.LastValue:-1;w.batches[i]=batches.Valid?batches.LastValue:-1;
                    w.setPasses[i]=passes.Valid?passes.LastValue:-1;w.updateIntervalsMs[i]=Time.unscaledDeltaTime*1000f;
                }
                if(w.renderedCameraFrames<count-1 || w.drawCalls.Min()<=0)throw new InvalidDataException("Workshop camera did not render the requested desktop sample.");
                desktop.windows.Add(w);
                File.WriteAllText(Path.Combine(Output,"Desktop-workshop.json"),JsonUtility.ToJson(desktop,true));
            }finally{
                RenderPipelineManager.endCameraRendering-=Rendered;cam.targetTexture=previous;cam.aspect=aspect;
                RenderTexture.ReleaseTemporary(rt);calls.Dispose();batches.Dispose();passes.Dispose();
            }
        }

        internal static void StereoPairChecks(WorkshopShift shop,bool hoodSupported) {
            if(current!=((FirstSedanJob)shop.ActiveJob).Car)CheckAssembly(shop);
            if(!hoodSupported) {
                Picture("first-clean",new Vector3(-3.7f,1.8f,3.8f),new Vector3(0,.74f,.05f),50);
                stereo=new Stereo();
            }
            var report=stereo;
            void Pair(string name,string pane,string subject,Vector3 camera,Vector3 aim,float fov) {
                var center=current.Point(camera);var direction=(current.Point(aim)-center).normalized;
                var right=Vector3.Cross(Vector3.up,direction).normalized;
                // Keep both eyes clear of the scuttle wipers and door pillars.
                // Select one common head position before rendering either eye.
                bool clear=false;
                foreach(float lift in new[]{0,.06f,.12f,.20f,.30f}) {
                    foreach(float lateral in new[]{0,.045f,-.045f,.09f,-.09f}) {
                        center=current.Point(camera+new Vector3(lateral,lift,0));direction=(current.Point(aim)-center).normalized;
                        right=Vector3.Cross(Vector3.up,direction).normalized;
                        clear=true;
                        foreach(int side in new[]{-1,1}) {
                            var eye=center+side*.032f*right;
                            var ray=surfaces.Where(p=>p.Value.renderer.enabled).Select(p=>(p.Key,t:p.Value.Hit(eye,direction)))
                                .Where(h=>!float.IsInfinity(h.t)).OrderBy(h=>h.t).ToArray();
                            if(ray.Length==0 || ray[0].Key!=pane || ray.FirstOrDefault(h=>surfaces[h.Key].renderer.sharedMaterials.Any(m=>m.renderQueue<3000)).Key!=subject){clear=false;break;}
                        }
                        if(clear)break;
                    }
                    if(clear)break;
                }
                if(!clear)throw new InvalidDataException("Both inspection eyes cannot see "+subject+" through "+pane);
                foreach(int side in new[]{-1,1}){
                    var eye=center+side*.032f*right;
                    var ray=surfaces.Where(p=>p.Value.renderer.enabled).Select(p=>(p.Key,t:p.Value.Hit(eye,direction)))
                        .Where(h=>!float.IsInfinity(h.t)).OrderBy(h=>h.t).ToArray();
                    var head=ray.First();var solid=ray.First(h=>surfaces[h.Key].renderer.sharedMaterials.Any(m=>m.renderQueue<3000));
                    var r=surfaces[head.Key].renderer;var material=r.sharedMaterial;
                    string label=side<0?"left":"right";
                    report.eyes.Add(new Eye{view=name,eye=label,origin=eye,direction=direction,firstPane=head.Key,firstOpaque=solid.Key,
                        vehicleOrigin=current.Frame.InverseTransformPoint(eye),vehicleDirection=current.Frame.InverseTransformDirection(direction),
                        opaqueVehicleHit=current.Frame.InverseTransformPoint(eye+direction*solid.t),
                        paneM=head.t,opaqueM=solid.t,paneMaterial=material.name,queue=material.renderQueue,
                        sortingOrder=r.sortingOrder,depthWrite=material.GetFloat("_ZWrite")>.5f});
                    WorkshopShiftSceneAudit.Render(name+"-"+label+".png",eye,eye+direction,fov);
                    if(head.Key!=pane || solid.Key!=subject || material.renderQueue<3000 || material.GetFloat("_ZWrite")!=0)
                        throw new InvalidDataException(name+" "+label+" first pane/opaque was "+head.Key+"/"+solid.Key);
                }
            }
            if(hoodSupported) Pair("coolant","CoolantBottleGlass","BayFixed",new Vector3(.74f,.87f,1.79f),new Vector3(.47f,.63f,1.763f),51);
            else {
                Pair("windscreen","Glass_Windscreen","CabinDashboard",new Vector3(-.332f,1.155f,1.077f),new Vector3(-.399f,.969f,.739f),72);
                Pair("left-glass","DoorFL_Glass","CabinSeats",new Vector3(-.999f,1.251f,-.029f),new Vector3(-.370f,1.180f,-.404f),63);
                Pair("headlamp","LampFrontLInnerGlass","LampFrontLInner",new Vector3(-.539f,.773f,2.292f),new Vector3(-.454f,.729f,1.951f),40);
            }
            File.WriteAllText(Path.Combine(Output,"Glass-stereo.json"),JsonUtility.ToJson(report,true));
        }
    }
}
