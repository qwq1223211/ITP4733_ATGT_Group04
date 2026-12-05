#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using XRController=UnityEngine.InputSystem.XR.XRController;

namespace CarRepair.Editor
{
    public static class FirstSedanPlayerChecks
    {
        public static IEnumerator Exterior(WorkshopShift shift)
        {
            var player=shift.Player;
            var first=shift.ActiveJob as FirstSedanJob;
            Require(first && !first.HoodOpen,"Start in the first sedan wash bay.");
            Require(XRController.leftHand==null && XRController.rightHand==null,"Run with no other controllers connected.");
            Require(player.ToolsStowed && !first.Wash.GunHeld &&
                first.Wash.Hook.GetComponentInChildren<WorkshopGrab>() &&
                !player.LampSlot.GetComponentInChildren<WorkshopGrab>(),
                "The wash gun must be docked on arrival and the first-ticket tools not already held.");
            var original=player.Head.position;
            var heading=Vector3.ProjectOnPlane(player.Head.forward,Vector3.up).normalized;
            var left=InputSystem.AddDevice<XRSimulatedController>();
            var right=InputSystem.AddDevice<XRSimulatedController>();
            try
            {
                InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand);
                InputSystem.SetDeviceUsage(right,CommonUsages.RightHand);
                var l=Neutral(new Vector3(-.18f,1f,.22f));
                var r=Neutral(new Vector3(.18f,1f,.22f));
                yield return Set(left,l,right,r);
                yield return new WaitForSecondsRealtime(.35f);
                yield return Set(left,l,right,r);
                var start=player.Head.position;
                l.primary2DAxis=Vector2.up;
                yield return Set(left,l,right,r);
                yield return new WaitForSecondsRealtime(.30f);
                l.primary2DAxis=Vector2.zero;
                yield return Set(left,l,right,r);
                Require(Vector3.Dot(player.Head.position-start,heading)>.08f,"Left stick did not move toward the view heading.");
                player.Travel(new Vector3(0,0,-4.75f),Vector3.forward);
                yield return new WaitForSecondsRealtime(.48f);
                yield return Set(left,l,right,r);
                var preciseFrom=player.Head.position;
                l.primary2DAxis=new Vector2(0,.58f);
                yield return Set(left,l,right,r);
                yield return new WaitForSecondsRealtime(.42f);
                l.primary2DAxis=Vector2.zero;
                yield return Set(left,l,right,r);
                var precisionTravel=Vector3.Dot(player.Head.position-preciseFrom,Vector3.forward);
                Require(precisionTravel>.058f && precisionTravel<.17f,
                    $"Light stick pressure must give precise, usable motion. Actual: {precisionTravel:F3} m.");
                Debug.Log($"Precision movement passed: {precisionTravel*100:F1} cm at partial stick.");
                var stoppedAt=player.Head.position;
                yield return new WaitForSecondsRealtime(.22f);
                Require(Vector3.Distance(stoppedAt,player.Head.position)<.004f,"Releasing the stick left locomotion drift.");
                var before=player.Head.rotation;
                var atTurn=player.Head.position;
                r.primary2DAxis=Vector2.right;
                yield return Set(left,l,right,r);
                Require(Mathf.Abs(Quaternion.Angle(before,player.Head.rotation)-30f)<.5f &&
                    Vector3.Distance(atTurn,player.Head.position)<.01f,"Snap turn should rotate around the tracked eye.");
                r.primary2DAxis=Vector2.zero;
                yield return Set(left,l,right,r);
                shift.ToggleMenu();
                l.primary2DAxis=Vector2.up;
                yield return Set(left,l,right,r);
                yield return new WaitForSecondsRealtime(.2f);
                Require(Vector3.Distance(atTurn,player.Head.position)<.01f,"Opening Stations must suspend walking.");
                shift.ToggleMenu();
                l.primary2DAxis=Vector2.zero;
                yield return Set(left,l,right,r);

                var body=shift.Sedan.GetComponent<BoxCollider>().bounds;
                var side=new Vector3(body.max.x+.30f,0,body.center.z+body.extents.z*.55f);
                player.Travel(side,Vector3.left);
                yield return new WaitForSecondsRealtime(.40f);
                yield return Set(left,l,right,r);
                l.primary2DAxis=Vector2.up;
                yield return Set(left,l,right,r);
                yield return new WaitForSecondsRealtime(.65f);
                Require(player.Head.position.x>=body.max.x+.145f,"The walking capsule entered the sedan.");
                Require(player.Head.position.x<side.x-.03f,"The test approach never reached the vehicle.");
                var leanIn=new Vector3(body.max.x-.025f,0,side.z);
                l.primary2DAxis=Vector2.zero;
                yield return Set(left,l,right,r);
                player.Travel(leanIn,Vector3.left);
                yield return new WaitForSecondsRealtime(.45f);
                yield return Set(left,l,right,r);
                var overlap=player.Head.position.x;
                l.primary2DAxis=Vector2.up;
                yield return Set(left,l,right,r);
                yield return new WaitForSecondsRealtime(.26f);
                Require(player.Head.position.x>=overlap-.02f,"The stick pushed the tracked capsule deeper into the car.");
                l.primary2DAxis=Vector2.down;
                yield return Set(left,l,right,r);
                yield return new WaitForSecondsRealtime(.53f);
                Require(player.Head.position.x>body.max.x+.18f,$"Backing out of a tracked overlap got stuck: initial {overlap:F3}, final {player.Head.position.x:F3}, edge {body.max.x:F3}.");
                Debug.Log("First sedan exterior input passed: menu lock, chassis stop and retreat after a tracked overlap.");
            }
            finally
            {
                if (left.added) InputSystem.RemoveDevice(left);
                if (right.added) InputSystem.RemoveDevice(right);
                if (shift.PanelOpen) shift.ToggleMenu();
                player.Travel(new Vector3(original.x,0,original.z),heading);
            }
            yield return new WaitForSecondsRealtime(.42f);
        }

        public static IEnumerator OpenHoodAtCar(WorkshopShift shift,bool closeAfter=false,bool useLeftHand=false,bool verifyMovement=true)
        {
            var job=(FirstSedanJob)shift.ActiveJob;
            var catchPoint=job.HoodTarget;
            var car=job.Car;
            var hood=car.Part("HoodMoving");
            var rest=new[]{new Vector3(0,.9398296f,.869f),new Vector3(0,.76830f,1.92714f),new Vector3(0,.847f,1.980f)};
            var hoodLocal=Array.ConvertAll(rest,p=>hood.InverseTransformPoint(car.Point(p)));
            var stay=car.Part("HoodPropRod");
            var stayTip=stay.InverseTransformPoint(car.Point(new Vector3(.620f,.796f,1.84625f)));
            var initialTip=stay.TransformPoint(stayTip);
            float greatestError=0;
            bool closing=false;
            var angles=new System.Collections.Generic.HashSet<float>();
            void CheckLiveHood()
            {
                float deg=car.HoodDegrees;
                angles.Add(deg);
                for(int i=0;i<rest.Length;i++)
                {
                    var expected=rest[0]+Quaternion.AngleAxis(-deg,Vector3.right)*(rest[i]-rest[0])+
                        new Vector3(0,.008f,.100f)*(deg/62f);
                    greatestError=Mathf.Max(greatestError,Vector3.Distance(car.Point(expected),hood.TransformPoint(hoodLocal[i])));
                }
                if(deg<62f) Require(Vector3.Distance(stay.TransformPoint(stayTip),initialTip)<.0002f,"Stay moved before the bonnet reached its support angle.");
            }
            var space=(useLeftHand?shift.Player.LeftHand:shift.Player.RightHand).parent;
            var left=InputSystem.AddDevice<XRSimulatedController>();
            var right=InputSystem.AddDevice<XRSimulatedController>();
            try
            {
                InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand);
                InputSystem.SetDeviceUsage(right,CommonUsages.RightHand);
                var l=Neutral(new Vector3(-.22f,1f,.16f));
                IEnumerator Hand(Vector3 world,bool held,float seconds=.14f)
                {
                    var selected=Neutral(space.InverseTransformPoint(world));
                    selected.grip=held?1:0;
                    selected.buttons=(ushort)(held?(1<<(int)ControllerButton.GripButton):0);
                    var restHand=Neutral(new Vector3(.22f,1f,.16f));
                    float end=Time.realtimeSinceStartup+seconds;
                    do
                    {
                        if(useLeftHand) yield return Set(left,selected,right,restHand);
                        else yield return Set(left,l,right,selected);
                        if(!closing) CheckLiveHood();
                    } while(Time.realtimeSinceStartup<end);
                }
                var eye=shift.Player.Head.position;
                var prompt=job.transform.Find("Contextual service tag");
                if(closeAfter)
                {
                    Require(prompt && !prompt.gameObject.activeInHierarchy,"An unsolicited tag obscured arrival.");
                    shift.ShowHint();
                    yield return new WaitForSecondsRealtime(.28f);
                    CheckPrompt(WorkshopLocale.Tr("driver's door handle","驾驶侧门把手"));
                }
                void CheckPrompt(string text)
                {
                    Require(prompt && prompt.gameObject.activeInHierarchy &&
                        Array.Exists(prompt.GetComponentsInChildren<TMPro.TextMeshPro>(),item=>item.text.Contains(text)),
                        "Missing first-hood instruction: "+text);
                }
                var closed=catchPoint.position;
                yield return Hand(closed,false,.36f);
                yield return Hand(closed,true);
                yield return Hand(closed-catchPoint.forward*.057f,true);
                Require(car.HoodDegrees<=.25f && !catchPoint.gameObject.activeInHierarchy && !job.HoodOpen,"The grille catch bypassed the locked hood's visual rattle.");
                yield return Hand(closed,false);

                var cabin=job.transform.Find("Cabin hood release");
                Require(cabin && !cabin.gameObject.activeInHierarchy,"A shut driver's door must deny access to the cabin release.");
                var door=job.transform.Find("DoorFL door pull");
                var facing=Vector3.ProjectOnPlane(shift.Player.Head.forward,Vector3.up);
                var side=car.Point(new Vector3(-1.19f,0,.14f));
                side.y=0;
                shift.Player.Travel(side,car.Frame.right);
                yield return new WaitForSecondsRealtime(.45f);
                yield return Hand(door.position,false);
                yield return Hand(door.position,true,.45f);
                yield return Hand(door.position,false);
                Require(cabin.gameObject.activeInHierarchy,"Opening the driver's door did not expose the cabin release.");
                if(closeAfter)
                {
                    shift.ShowHint();
                    yield return new WaitForSecondsRealtime(.28f);
                    CheckPrompt(WorkshopLocale.Tr("lever above the pedals","踏板上方的拉手"));
                }
                var restLip=car.HoodPoint(rest[2]);
                WorkshopShiftSceneAudit.Render("hood-cabin-release.png",car.Point(new Vector3(-1.08f,1.13f,.20f)),cabin.position,48);
                yield return Hand(cabin.position,false);
                yield return Hand(cabin.position,true);
                Require(car.HoodDegrees<.001f,"A stationary cabin grip popped the hood.");
                yield return Hand(cabin.position-car.Frame.forward*.055f,true,.28f);
                yield return Hand(cabin.position,false);
                float pop=Vector3.Dot(car.HoodPoint(rest[2])-restLip,car.Frame.up)*1000f;
                Require(pop>=20f && pop<=25f && !job.HoodOpen && catchPoint.gameObject.activeInHierarchy,
                    $"Cabin release must raise the lip 20–25 mm and expose the safety catch: {pop:F2} mm.");
                Debug.Log($"Ashford primary release: {pop:F2} mm at the leading edge.");
                WorkshopShiftSceneAudit.Render("hood-primary-pop.png",car.Point(new Vector3(0,1.10f,2.54f)),car.HoodPoint(rest[2]),48);

                yield return Hand(door.position,false);
                yield return Hand(door.position,true,.45f);
                yield return Hand(door.position,false);
                shift.Player.Travel(new Vector3(eye.x,0,eye.z),facing);
                yield return new WaitForSecondsRealtime(.45f);
                eye=shift.Player.Head.position;
                yield return Hand(closed,false);
                yield return Hand(closed,true);
                Require(job.HoodTarget==catchPoint && !job.HoodOpen,"A stationary hand released the safety catch.");
                yield return Hand(closed-catchPoint.forward*.057f,true);
                Require(job.HoodTarget!=catchPoint && !job.HoodOpen && Mathf.Abs(car.HoodDegrees-1.15f)<.02f,
                    "The safety catch must unlock the front edge without jumping the hood.");
                yield return Hand(closed,false);
                var lip=job.HoodTarget.position;
                yield return Hand(lip,false);
                yield return Hand(lip,true);
                yield return Hand(lip+Vector3.up*.16f,true,.58f);
                yield return Hand(lip+Vector3.up*.16f,false);
                Require(job.HoodOpen && shift.Sedan.gameObject.activeInHierarchy,"The raised hood must expose the live vehicle.");
                Require(Vector3.Distance(eye,shift.Player.Head.position)<.015f,"Lifting the hood moved the player.");
                Require(angles.Count>=3 && Mathf.Abs(car.HoodDegrees-62)<.001f && greatestError<.00015f,
                    "Installed bonnet left the sliding-pin trajectory.");
                float pinError=Vector3.Distance(stay.TransformPoint(stayTip),car.HoodPoint(new Vector3(.620f,.862f,1.610f)));
                Require(pinError<.0003f,"Installed bonnet stay missed its receiver.");
                Debug.Log($"Ashford hood registration | {angles.Count} distinct tracked angles | max locator error {greatestError*1000:F4} mm | supported pin error {pinError*1000:F4} mm");
                if(closeAfter)
                {
                    var patch=car.HoodPoint(new Vector3(-.20f,.92f,1.42f));
                    Vector3 high=car.Frame.TransformDirection(Quaternion.AngleAxis(-62f,Vector3.right)*Vector3.up);
                    Require(job.Wash.TraceSpray(new Ray(patch+high*.70f,-high),out var hit) && job.Wash.PaintContact(hit) &&
                        hit.collider.name=="Ashford wash paint: HoodMoving","The raised bonnet must remain sprayable.");
                    closing=true;
                    var handle=job.HoodTarget.position;
                    yield return Hand(handle,false);
                    yield return Hand(handle,true);
                    yield return Hand(handle-Vector3.up*.16f,true,1.22f);
                    yield return Hand(handle,false);
                    Require(!job.HoodOpen && car.HoodDegrees<.001f,"The supported hood did not close using the leading edge.");
                    Require(job.HoodTarget==catchPoint && !catchPoint.gameObject.activeInHierarchy,"Closing did not re-engage the primary latch.");
                    var at=car.HoodPoint(rest[2]);
                    WorkshopShiftSceneAudit.Render("hood-closed-low.png",car.Point(new Vector3(0,.82f,2.57f)),at,54);
                    WorkshopShiftSceneAudit.Render("hood-closed-quarter.png",car.Point(new Vector3(.69f,.94f,2.53f)),at,54);
                    WorkshopShiftSceneAudit.Render("hood-closed-left.png",car.Point(new Vector3(-.69f,.94f,2.53f)),at,54);
                    WorkshopShiftSceneAudit.Render("hood-closed-near.png",car.Point(new Vector3(0,.80f,2.28f)),at,67);
                    WorkshopShiftSceneAudit.Render("hood-closed-high.png",car.Point(new Vector3(0,1.12f,2.51f)),at,54);
                    yield break;
                }
                if(!verifyMovement) yield break;
                var nut=job.Engine.Point("Shield nut").position;
                var start=shift.Player.Head.position;
                l.primary2DAxis=Vector2.down;
                yield return Hand(lip,false,.22f);
                l.primary2DAxis=Vector2.zero;
                yield return Hand(lip,false);
                Require(Vector3.Distance(start,shift.Player.Head.position)>.06f,"Walking stopped at the open hood.");
                var r=Neutral(space.InverseTransformPoint(lip));
                var heading=shift.Player.Head.forward;
                r.primary2DAxis=Vector2.right;
                yield return Set(left,l,right,r);
                Require(Vector3.Angle(heading,shift.Player.Head.forward)>25f,"Turning stopped at the open hood.");
                Require(Vector3.Distance(nut,job.Engine.Point("Shield nut").position)<.001f,"Engine parts followed the player's movement.");
                Debug.Log("Physical catch, hand lift, open-hood walking and turning passed.");
            }
            finally
            {
                if(left.added) InputSystem.RemoveDevice(left);
                if(right.added) InputSystem.RemoveDevice(right);
            }
        }

        public static IEnumerator DoorBeforeWash(WorkshopShift shop)
        {
            var job=(FirstSedanJob)shop.ActiveJob;
            var handle=job.transform.Find("DoorFL door pull");
            var panel=job.Car.Part("DoorFL_Panel");
            var closed=panel.rotation;
            var controller=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(controller,CommonUsages.LeftHand);
            var space=shop.Player.LeftHand.parent;
            IEnumerator Grip(bool held,float seconds)
            {
                float end=Time.realtimeSinceStartup+seconds;
                do
                {
                    var state=Neutral(space.InverseTransformPoint(handle.position));
                    state.grip=held?1f:0f;
                    state.buttons=(ushort)(held?1<<(int)ControllerButton.GripButton:0);
                    InputSystem.QueueStateEvent(controller,state);
                    yield return null;
                } while(Time.realtimeSinceStartup<end);
            }
            try
            {
                yield return Grip(false,.3f);
                yield return Grip(true,.46f);
                yield return Grip(false,.12f);
                Require(!job.Wash.Clean && Quaternion.Angle(panel.rotation,closed)>62f,"The dirty driver's door did not open using its outer handle.");
                var eye=shop.Player.Head.position;
                var facing=Vector3.ProjectOnPlane(shop.Player.Head.forward,Vector3.up);
                var swivel=Quaternion.AngleAxis(64f,Vector3.up);
                var hinge=new Vector3(-.798f,.65f,.752f);
                var midpoint=job.Car.Point(hinge+swivel*(new Vector3(-.82f,.69f,-.060f)-hinge));
                var outside=job.Car.Frame.TransformDirection(swivel*Vector3.left);
                var start=midpoint+outside*.43f;
                start.y=0;
                shop.Player.Travel(start,-outside);
                yield return new WaitForSecondsRealtime(.45f);
                yield return Grip(false,.38f);
                var steer=Neutral(new Vector3(-.20f,1f,.16f));
                steer.primary2DAxis=Vector2.up;
                float until=Time.realtimeSinceStartup+.74f;
                do { InputSystem.QueueStateEvent(controller,steer); yield return null; } while(Time.realtimeSinceStartup<until);
                steer.primary2DAxis=Vector2.zero;
                InputSystem.QueueStateEvent(controller,steer);
                yield return null;
                float fromDoor=Vector3.Dot(shop.Player.Head.position-midpoint,outside);
                Require(fromDoor>=.195f && fromDoor<.38f,
                    $"Stick movement entered the open driver's door or never approached it. Clearance: {fromDoor:F3} m.");
                Debug.Log($"Driver door walk clearance passed at {fromDoor*100:F1} cm.");
                shop.Player.Travel(new Vector3(eye.x,0,eye.z),facing);
                yield return new WaitForSecondsRealtime(.42f);
                yield return Grip(false,.35f);
                yield return Grip(true,.46f);
                yield return Grip(false,.12f);
                Require(Quaternion.Angle(panel.rotation,closed)<.1f,"The driver's door did not close from its open handle.");
                Debug.Log("Ashford driver door opened and closed through tracked grips before washing.");
            }
            finally { if(controller.added) InputSystem.RemoveDevice(controller); }
        }

        static XRSimulatedControllerState Neutral(Vector3 position) => new XRSimulatedControllerState
        {
            isTracked=true,trackingState=3,devicePosition=position,deviceRotation=Quaternion.identity
        };

        static IEnumerator Set(XRSimulatedController left,XRSimulatedControllerState l,
            XRSimulatedController right,XRSimulatedControllerState r)
        {
            InputSystem.QueueStateEvent(left,l);
            InputSystem.QueueStateEvent(right,r);
            yield return null;
            yield return null;
            yield return null;
        }

        static void Require(bool ok,string text)
        {
            if (!ok) throw new InvalidOperationException(text);
        }
    }
}
#endif

