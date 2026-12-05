#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace CarRepair.Editor
{
    public static class FleetSceneChecks
    {
        [MenuItem("Tools/CarRepair/Verify active fleet vehicle")]
        public static void VerifyActive()
        {
            var shift=UnityEngine.Object.FindObjectOfType<WorkshopShift>();
            if (!Application.isPlaying || !shift) throw new InvalidOperationException("Open a hatchback or van work order in Play Mode.");
            VerifyActive(shift);
        }

        public static void VerifyActive(WorkshopShift shift)
        {
            bool cabin=shift.ActiveJob is CabinJob;
            Require(cabin || shift.ActiveJob is WheelJob,"Activate the hatchback or the van first.");
            var vehicle=shift.Bay.GetComponentsInChildren<Transform>().Single(t=>t.name==(cabin?"Marlin hatchback":"Courier service van"));
            var body=vehicle.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name==(cabin?"MarlinHatch bodywork":"CourierVan bodywork"));
            var bounds=body.bounds;
            float floor=vehicle.position.y;
            Require(bounds.min.y>=floor-.07f && bounds.min.y<=floor+.07f,"The authored tyres must touch the vehicle floor.");
            Require(bounds.max.y>floor+(cabin?1.35f:1.85f) && bounds.max.y<floor+(cabin?1.6f:2.2f),"Body must be upright and metre-scaled.");
            Require(bounds.size.z>(cabin?3.45f:4.25f) && bounds.size.z<(cabin?3.90f:4.75f),"Long axis must follow the bay.");
            Require(body.sharedMaterials.Length>=8,"The authored multi-finish body must be present.");
            Require(body.sharedMaterials.All(m=>m && m.shader && m.shader.isSupported),"Vehicle materials must support the active render pipeline.");
            var marks=body.transform.parent.GetComponentsInChildren<Transform>(true);
            var top=marks.First(t=>t.name=="DatumUp");
            var front=marks.First(t=>t.name=="DatumNose");
            var side=marks.First(t=>t.name=="DatumSide");
            Require(Vector3.Distance(top.position,vehicle.position+Vector3.up)<.035f,"One metre up datum.");
            Require(Vector3.Distance(front.position,vehicle.position+Vector3.forward)<.035f,"Vehicle nose datum.");
            Require(Vector3.Distance(side.position,vehicle.position+Vector3.right)<.035f,"Passenger side datum.");
            if(cabin)
            {
                var switchRoot=vehicle.GetComponentsInChildren<WorkshopGrab>().Single(g=>g.name=="Original blower switch");
                Physics.SyncTransforms();
                var exterior=body.transform.Find("Tool contact surface").GetComponent<MeshCollider>();
                var face=switchRoot.transform.position;
                var eye=face+Vector3.right*.55f+Vector3.up*.12f;
                Require(!exterior.Raycast(new Ray(eye,face-eye),out _,Vector3.Distance(eye,face)-.015f),
                    "The open passenger doorway must give an unobstructed view of the installed fan switch.");
                Require(!switchRoot.CanGrab(),"Live switch must be physically locked.");
                Require(switchRoot.transform.IsChildOf(shift.ActiveJob.InspectTarget),"Mounted inspection includes the fascia and switch.");
            }
            else
            {
                var rear=vehicle.GetComponentsInChildren<WorkshopGrab>().Single(g=>g.name=="Original rear wheel");
                Require(!rear.CanGrab(),"The original wheel must be locked at delivery height.");
                var axle=rear.transform.parent;
                Require(Vector3.Distance(axle.position,vehicle.TransformPoint(new Vector3(.88f,.36f,-1.25f)))<.015f,"Wheel belongs to the original rear hub.");
                var moving=vehicle.parent;
                Require(moving.GetComponentsInChildren<Transform>().Count(t=>t.name=="Load pad")==4,"Four load pads move with the vehicle.");
                Require(moving.parent.GetComponentsInChildren<Transform>().Count(t=>t.name=="Stationary post" && !t.IsChildOf(moving))==2,"Both lift columns remain fixed.");
            }
        }
        static void Require(bool ok,string message)
        { if(!ok) throw new InvalidOperationException(message); }

        // A deterministic Play Mode scenario for a fresh ticket. Poses are sampled at the mechanism
        // boundary; the actual buttons, drops, docking tolerances, workpiece state and shift gate run.
        public static void ExerciseActive(WorkshopShift shift)
        {
            VerifyActive(shift);
            if(shift.ActiveJob is CabinJob cabin) ExerciseCabin(shift,cabin);
            else ExerciseWheel(shift,(WheelJob)shift.ActiveJob);
            Require(Verified(shift),"A completed scene repair must enable handover.");
        }

        static void ExerciseCabin(WorkshopShift s,CabinJob job)
        {
            var part=Field<WorkshopGrab>(job,"pack");
            var module=part.transform;
            var circuit=Field<CabinCircuit>(job,"circuit");
            var tray=Field<Transform>(job,"tray"); var rig=Field<Transform>(job,"rig"); var fascia=Field<Transform>(job,"fascia");
            var rotor=Field<Transform>(job,"impeller");
            var cabinFan=Field<AudioSource>(job,"blower"); var rigFan=Field<AudioSource>(job,"testBlower");
            var ribbon=Field<Transform[]>(job,"ribbons")[0];
            Require(Field<int>(job,"detent")==2,"The hatchback must arrive on the faulty speed.");
            Call(job,"TurnSelector",26f); Call(job,"TickCircuit",.10f);
            Call(job,"TurnSelector",-26f); Call(job,"TickCircuit",.70f);
            Require(circuit.CarDropout && !circuit.Output,"At detent 2 the original blower must actually cut out.");
            Require(cabinFan.volume<.005f && Quaternion.Angle(ribbon.localRotation,Quaternion.identity)<1f,
                "Loss of accessory output must silence the motor and drop the cabin ribbon.");
            Detail("fan-cutout.png",fascia.parent,new Vector3(.12f,.15f,-.56f),new Vector3(0,.045f,-.07f),38);
            Call(job,"TurnSelector",-26f); Call(job,"TickCircuit",.90f);
            Require(circuit.Output,"Initial high speed should restore airflow.");
            Require(cabinFan.volume>.15f && rigFan.volume<.005f && Quaternion.Angle(ribbon.localRotation,Quaternion.identity)>32f,
                "High speed must produce visible and audible air only at the installed vent.");
            Press(fascia.parent,"Panel release 1");
            Require(!part.CanGrab(),"A live module cannot be released.");
            Press(fascia.parent,"Accessory power"); Press(fascia.parent,"Panel release 1");
            Press(fascia.parent,"Connector latch");
            Require(!part.CanGrab(),"One tab is insufficient.");
            Press(fascia.parent,"Panel release 2"); Press(fascia.parent,"Connector latch");
            MissCarrier(part,tray);
            s.GoTo(ServiceStation.Bench); Drop(part,rig);
            var grille=rig.parent.Find("Known-good blower/Fixed intake guard").GetComponent<BoxCollider>();
            var protectedBounds=grille.bounds;
            protectedBounds.Expand(.009f);
            Require(!protectedBounds.Intersects(part.colliders[0].bounds) &&
                !protectedBounds.Intersects(Field<WorkshopGrab>(job,"brush").colliders[0].bounds),
                "The fixed intake guard must clear both the switch grip and the parked pencil grip.");
            Press(rig.parent,"Test supply");
            var parkedRotor=rotor.localRotation;
            Call(job,"TickCircuit",.55f);
            Require(Quaternion.Angle(parkedRotor,rotor.localRotation)>3f && rigFan.volume>.04f && cabinFan.volume<.005f,
                "The same switch must drive a rotating, audible bench load without powering the cabin.");
            Call(job,"TurnSelector",26f); Call(job,"TickCircuit",.22f);
            var beforeCut=Field<float>(job,"impellerSpeed");
            Call(job,"TickCircuit",.10f);
            float coasting=Field<float>(job,"impellerSpeed");
            Require(!circuit.Output && coasting>0 && coasting<beforeCut,"The real rotor must coast when detent two opens.");
            Call(job,"TickCircuit",.53f);
            Require(circuit.BenchDropout && !circuit.Output,"The known load must reproduce the original dropout.");
            Require(Field<float>(job,"impellerSpeed")<.1f && rigFan.volume<.005f,"The original fault must visibly stop the known load.");
            Press(module,"Inspection cover");
            var track=Field<GameObject[]>(job,"track");
            RubTrack(job,module,track[1].transform.localPosition);
            Require(!circuit.Repaired,"The powered cover must keep the contact inaccessible.");
            Press(rig.parent,"Test supply"); Press(module,"Inspection cover");
            Detail("fan-contact.png",module,new Vector3(.06f,.30f,-.21f),Vector3.up*.045f,36);
            RubTrack(job,module,track[0].transform.localPosition);
            Require(!circuit.Repaired,"Wrong track must stay ineffective.");
            RubTrack(job,module,track[1].transform.localPosition);
            Require(circuit.Repaired,"A stroke on the isolated centre contact must clean it.");
            Press(module,"Inspection cover"); Press(rig.parent,"Test supply");
            Call(job,"TurnSelector",26f); Call(job,"TickCircuit",1f);
            float low=Field<float>(job,"impellerSpeed");
            Call(job,"TurnSelector",-26f); Call(job,"TickCircuit",1f);
            float medium=Field<float>(job,"impellerSpeed");
            var reference=rotor.localRotation;
            Call(job,"TickCircuit",.73f);
            Require(circuit.Output && medium>low && Mathf.Approximately(medium,Field<float>(job,"impellerSpeed")) &&
                Quaternion.Angle(reference,rotor.localRotation)>3f,"The cleaned second track must sustain its distinct rotor speed.");
            Call(job,"TurnSelector",-26f); Call(job,"TickCircuit",1f);
            Require(Field<float>(job,"impellerSpeed")>medium,"The third detent must drive the fan faster than the second.");
            Require(circuit.BenchPassed && !Verified(s),"A passing bench test alone must not allow delivery.");
            Press(rig.parent,"Test supply"); Call(job,"TickCircuit",1f);
            Require(Field<float>(job,"impellerSpeed")<.1f && rigFan.volume<.005f,"The isolated bench must stop after coast-down.");
            Drop(part,tray); s.GoTo(ServiceStation.Cabin); Drop(part,fascia);
            Press(fascia.parent,"Connector latch"); Press(fascia.parent,"Accessory power");
            Call(job,"TickCircuit",1f); Call(job,"TurnSelector",26f); Call(job,"TickCircuit",1f);
            Require(!Verified(s),"An untested car detent must keep the order open.");
            Call(job,"TurnSelector",26f); Call(job,"TickCircuit",1f);
            Require(circuit.Output && circuit.CarPassed,"All installed detents must run the actual blower.");
            Require(Field<Transform[]>(job,"ribbons")[0].localRotation!=Quaternion.identity,"Airflow must lift the physical vent ribbon.");
            var wash=Field<object>(job,"wash");
            if(wash!=null)
            {
                Require(!Verified(s),"Shared exterior wash and wiper must stay required before handover.");
                Call(wash,"CompleteForCheck");
            }
        }
        static void Detail(string file,Transform frame,Vector3 localEye,Vector3 localTarget,float fov)
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WORKSHOP_EVIDENCE")))
                WorkshopShiftSceneAudit.Render(file,frame.TransformPoint(localEye),frame.TransformPoint(localTarget),fov);
        }

        static void RubTrack(CabinJob job,Transform module,Vector3 p)
        {
            for(int i=0;i<19;i++)
            {
                float dz=i<10 ? -.025f+i*.006f : .029f-(i-9)*.006f;
                Call(job,"ApplyBrushTip",module.TransformPoint(p+Vector3.forward*dz));
            }
        }
        static void ExerciseWheel(WorkshopShift s,WheelJob job)
        {
            var tyre=Field<WorkshopGrab>(job,"tyre");
            var test=Field<WheelPressureTest>(job,"test");
            var cart=Field<Transform>(job,"cart"); var rack=Field<Transform>(job,"rack");
            var axle=Field<Transform>(job,"axle"); var pendant=Field<Transform>(job,"control");
            var lugs=Field<SocketFastener[]>(job,"lugs").Select(lug=>lug.Socket).ToArray();
            var fleet=FleetVehicleLibrary.Load();
            var tyreFilter=Field<MeshFilter>(job,"tyreMesh");
            Call(job,"TickPressure",.01f);
            Require(tyreFilter.sharedMesh==fleet.loadedTyre && fleet.roundTyre!=fleet.loadedTyre,"The arrival tyre should show its loaded sidewall.");
            Detail("tyre-arrival.png",axle,new Vector3(1.55f,.32f,-.65f),Vector3.up*.08f,45);
            Press(pendant,"WHEEL lift stop");
            Require(!job.CanTravel && !tyre.CanGrab(),"Access must be locked during lift travel.");
            Call(job,"MoveLift",.9f);
            Require(axle.position.y>s.Bay.position.y+.50f && !tyre.CanGrab(),"The partly lifted van must remain locked.");
            Call(job,"MoveLift",3f); s.GoTo(ServiceStation.Wheel);
            Call(job,"TickPressure",.01f);
            Require(tyreFilter.sharedMesh==fleet.roundTyre,"The unloaded tyre should round out.");
            Require(!tyre.CanGrab(),"The raised wheel still has four tight lugs.");
            var head = lugs[0].Find("Socket head");
            var seated = head.localPosition;
            Require(Vector3.Dot(lugs[0].up,axle.right) > .99f && job.HintRotationDegrees < 0,
                "The removal hint must turn anticlockwise in the wheel plane.");
            Stroke(job,axle,lugs[0],true,.045f);
            Require(Vector3.Distance(head.localPosition,seated) < .0001f,
                "A socket 45 mm in front of the lug must turn freely without loosening the wheel.");
            Stroke(job,axle,lugs[0],true);
            s.GoTo(ServiceStation.Lift); Press(pendant,"LOW lift stop"); Call(job,"MoveLift",3f);
            Require(axle.position.y>s.Bay.position.y+.95f,"An unsecured wheel must block lowering.");
            s.GoTo(ServiceStation.Wheel);
            foreach(var lug in lugs) Stroke(job,axle,lug,true);
            MissCarrier(tyre,cart);
            s.GoTo(ServiceStation.Bench); Drop(tyre,rack);
            VerifyBenchClearance(s,job,rack,cart);
            var stem=Field<Transform>(job,"stem");
            var valve=Field<Transform>(job,"visibleCore");
            Call(job,"TurnSpindle",180f);
            Require(stem.position.y>tyre.transform.position.y+.10f,"Spinning the physical tyre must raise its valve.");
            Call(job,"ApplyFluid",tyre.transform.TransformPoint(Vector3.up*.36f));
            Call(job,"TickPressure",3f);
            Require(test.WetTread && !test.ValveBubbles && !test.Passed,"Wetting the tread cannot diagnose a valve leak.");
            WetValve(job,valve);
            Call(job,"TickPressure",1f);
            Require(test.ValveBubbles && !test.Passed,"The original core must form new bubbles.");
            Detail("tyre-valve.png",tyre.transform,new Vector3(.82f,.32f,-.11f),tyre.transform.InverseTransformPoint(valve.position),36);
            var escapingAir=Field<AudioSource>(job,"escapingAir");
            var bubble=Field<Transform[]>(job,"bubbles")[0];
            var needle=Field<Transform>(job,"pressureNeedle");
            var leakingNeedle=needle.localRotation;
            Require(escapingAir.transform==stem && escapingAir.spatialBlend==1 && escapingAir.volume>.01f &&
                bubble.gameObject.activeSelf,"A wet leaking core must visibly bubble and hiss at its own stem.");
            TurnCore(job,stem,valve);
            Require(!test.EmptyStem,"A pressurised core must remain captive.");
            var console=Field<Transform>(job,"keyRest").parent;
            Press(console,"Bleed pressure");
            Call(job,"TickPressure",.15f);
            Require(escapingAir.volume==0 && !bubble.gameObject.activeSelf &&
                Quaternion.Angle(needle.localRotation,leakingNeedle)>30,"Venting must stop the hiss and bubbles and swing the pressure needle.");
            TurnCore(job,stem,valve);
            Require(test.EmptyStem,"The isolated core must unscrew.");
            var spare=Field<WorkshopGrab>(job,"spare");
            Require(spare.CanGrab(),"The new core should now be available.");
            spare.transform.rotation=Quaternion.LookRotation(-stem.right,stem.up);
            spare.transform.position=valve.position-spare.transform.forward*.068f;
            spare.Released(spare);
            Require(test.Replaced && !test.EmptyStem,"Releasing the insertion sleeve must fit the new core.");
            WetValve(job,valve); Call(job,"TickPressure",3f);
            Require(!test.Passed,"A flat tyre cannot pass after replacement.");
            Press(console,"Regulated fill"); Call(job,"TickPressure",3f);
            Require(test.Pressure==WheelPressureTest.TargetKpa && !test.Passed,"Refilling invalidates the earlier film.");
            WetValve(job,valve); Call(job,"TickPressure",3f);
            Require(test.Passed && !Verified(s),"The completed rack test still requires vehicle assembly.");
            Require(escapingAir.volume==0 && !bubble.gameObject.activeSelf,"A wet repaired valve must be silent at matched test pressure.");
            Drop(tyre,cart); s.GoTo(ServiceStation.Wheel); Drop(tyre,axle);
            foreach(var lug in lugs) Stroke(job,axle,lug,false);
            Require(!Verified(s),"A raised van cannot be handed over.");
            s.GoTo(ServiceStation.Lift); Press(pendant,"LOW lift stop"); Call(job,"MoveLift",3f);
            Require(!Verified(s),"Lowering the van alone cannot sign its fitted pressure check.");
            s.GoTo(ServiceStation.Wheel);
            Call(job,"TickPressure",.01f);
            Require(tyreFilter.sharedMesh==fleet.roundTyre,"The repaired tyre must stay round at delivery height.");
            Press(axle,"Read installed pressure");
            var wash=Field<object>(job,"wash");
            if(wash!=null)
            {
                Require(!Verified(s),"Shared wheel-arch mud rinse must stay required before handover.");
                Call(wash,"CompleteForCheck");
            }
            Require(Verified(s),"The fitted gauge must read the original tested tyre.");
            s.GoTo(ServiceStation.Lift); Press(pendant,"WHEEL lift stop");
            Require(!Verified(s),"Lifting a signed van must invalidate the fitted reading.");
            Call(job,"MoveLift",3f);
            Press(pendant,"LOW lift stop"); Call(job,"MoveLift",3f);
            s.GoTo(ServiceStation.Wheel); Press(axle,"Read installed pressure");
        }
        static void VerifyBenchClearance(WorkshopShift s,WheelJob job,Transform rack,Transform cart)
        {
            // The workshop's table extends 0.425 m toward the landing in bench coordinates.
            // Check mesh corners directly to avoid the extra inflation of a rotated world AABB.
            foreach(var filter in rack.parent.GetComponentsInChildren<MeshFilter>())
            {
                if(!filter.sharedMesh || filter.GetComponent<TMPro.TMP_Text>()) continue;
                var box=filter.sharedMesh.bounds;
                for(int i=0;i<8;i++)
                {
                    Vector3 p=box.center+Vector3.Scale(box.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                    float z=s.Bench.InverseTransformPoint(filter.transform.TransformPoint(p)).z;
                    Require(z<-.43f,"The rack or mounted wheel intersects the workbench: "+filter.name);
                }
            }
            var stance=s.Bench.TransformPoint(new Vector3(0,-.94f,-.64f));
            var handle=Field<Transform>(job,"crankGrip");
            Vector3 toUser=Vector3.ProjectOnPlane(stance-rack.position,Vector3.up);
            Require(Vector3.Dot(rack.right,toUser.normalized)>.85f,"The valve and crank must face the bench landing.");
            Require(Vector3.ProjectOnPlane(stance-handle.position,Vector3.up).magnitude<.74f &&
                Vector3.ProjectOnPlane(stance-cart.position,Vector3.up).magnitude<.74f,"The crank and cart grip must be within horizontal reach.");
        }
        static void WetValve(WheelJob job,Transform valve)
        {
            Call(job,"ApplyFluid",valve.position+Vector3.up);
            Call(job,"ApplyFluid",valve.position);
        }
        static void TurnCore(WheelJob job,Transform stem,Transform valve)
        {
            Call(job,"ApplyDriverPose",valve.position+Vector3.up,-stem.right,stem.up);
            Call(job,"ApplyDriverPose",valve.position,-stem.right,stem.up);
            Call(job,"ApplyDriverPose",valve.position,-stem.right,Quaternion.AngleAxis(-42,stem.right)*stem.up);
        }
        static void Stroke(WheelJob job,Transform axle,Transform lug,bool loosen,float gap=0)
        {
            var tip = new GameObject("Wheel socket test pose").transform;
            var head = lug.Find("Socket head");
            try
            {
                for (int swing=0; swing<8; ++swing)
                    foreach(float degrees in new[]{0f,14f})
                    {
                        var lever = Quaternion.AngleAxis(loosen ? -degrees : degrees,axle.right) * axle.up;
                        tip.SetPositionAndRotation(head.position + axle.right * (.008f + gap),
                            Quaternion.LookRotation(Vector3.Cross(lever,axle.right),axle.right));
                        Call(job,"SampleLugs",tip,loosen);
                    }
            }
            finally { UnityEngine.Object.DestroyImmediate(tip.gameObject); }
        }
        static void MissCarrier(WorkshopGrab part,Transform carrier)
        {
            Require(part.CanGrab(),"The part must first be mechanically free.");
            part.transform.position=carrier.position+Vector3.down*1.5f;
            part.Released(part);
            Require(part.transform.parent==carrier && part.CanGrab(),
                "A missed placement must return the original "+part.name+" to its reachable carrier.");
        }
        static void Drop(WorkshopGrab part,Transform socket)
        {
            Require(part.CanGrab==null || part.CanGrab(),"Part is locked before transfer to "+socket.name);
            part.transform.SetPositionAndRotation(socket.position,socket.rotation);
            part.Released(part);
            Require(part.transform.parent==socket,"Drop missed "+socket.name);
        }
        static void Press(Transform root,string name)
        {
            root.GetComponentsInChildren<WorkshopPushButton>(true).Single(b=>b.name==name).Pressed();
        }
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        static T Field<T>(object o,string name)=>(T)o.GetType().GetField(name,Hidden).GetValue(o);
        static void Call(object o,string name,params object[] args)=>o.GetType().GetMethod(name,Hidden).Invoke(o,args);
        static bool Verified(WorkshopShift shift)=>((ShiftRun)typeof(WorkshopShift).GetProperty("Run",Hidden).GetValue(shift)).Verified;
    }
}
#endif
