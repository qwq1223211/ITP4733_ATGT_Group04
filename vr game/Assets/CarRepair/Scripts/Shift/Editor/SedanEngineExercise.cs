#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace CarRepair.Editor
{
    // Exercises the same tracked hand and retained XRI ratchet used by the player.
    public static class SedanEngineExercise
    {
        sealed class Operator
        {
            readonly WorkshopShift shop;
            readonly SedanEngineService service;
            readonly XRSimulatedController controller;
            readonly Transform space;
            readonly bool left;
            internal Vector3 wrist;
            internal Quaternion rotation;
            internal Operator(WorkshopShift owner,SedanEngineService work,XRSimulatedController device,bool leftHand)
            {
                shop=owner; service=work; controller=device; left=leftHand;
                space=shop.Player.LeftHand.parent;
                wrist=shop.Player.Head.position; rotation=Quaternion.identity;
            }

            internal IEnumerator Send(Vector3 p,Quaternion q,bool grip=false,bool trigger=false,float seconds=.08f,Vector2 stick=default,float gripPressure=-1)
            {
                wrist=p; rotation=q;
                float end=Time.realtimeSinceStartup+seconds;
                int frames=0;
                do
                {
                    var state=new XRSimulatedControllerState
                    {
                        isTracked=true,trackingState=3,devicePosition=space.InverseTransformPoint(p),
                        deviceRotation=Quaternion.Inverse(space.rotation)*q,
                        trigger=trigger?1f:0f,grip=gripPressure>=0 ? gripPressure : grip?1f:0f,primary2DAxis=stick,
                        buttons=(ushort)(grip?(1<<(int)ControllerButton.GripButton):0)
                    };
                    InputSystem.QueueStateEvent(controller,state);
                    yield return null;
                    frames++;
                } while(Time.realtimeSinceStartup<end || frames<3);
            }

            internal IEnumerator Aim(Vector3 target,bool grip=false)
            {
                var eye=shop.Player.Head;
                var f=Vector3.ProjectOnPlane(eye.forward,Vector3.up).normalized;
                var origin=eye.position+f*.20f+Vector3.up*(-.22f)+Vector3.Cross(Vector3.up,f)*(left?-.10f:.10f);
                var q=Quaternion.LookRotation(target-origin,Vector3.up);
                var finger=new Vector3(left?.026f:-.026f,-.012f,.111f);
                yield return Send(origin-q*finger,q,grip);
            }

            internal IEnumerator Glide(Vector3 to,Quaternion q,bool grip=false,bool trigger=false,int frames=24)
            {
                Vector3 from=wrist; Quaternion start=rotation;
                for(int i=1;i<=frames;i++)
                {
                    float t=Mathf.SmoothStep(0,1,i/(float)frames);
                    wrist=Vector3.Lerp(from,to,t); rotation=Quaternion.Slerp(start,q,t);
                    var state=new XRSimulatedControllerState
                    {
                        isTracked=true,trackingState=3,devicePosition=space.InverseTransformPoint(wrist),
                        deviceRotation=Quaternion.Inverse(space.rotation)*rotation,
                        trigger=trigger?1f:0f,grip=grip?1f:0f,
                        buttons=(ushort)(grip?(1<<(int)ControllerButton.GripButton):0)
                    };
                    InputSystem.QueueStateEvent(controller,state);
                    yield return null;
                }
            }

            internal IEnumerator Click(string name)
            {
                yield return Aim(service.Point(name).position);
                yield return Send(wrist,rotation,trigger:true);
                yield return Send(wrist,rotation);
            }

            internal IEnumerator Drag(string name,Vector3 delta)
            {
                Vector3 start=service.Point(name).position;
                yield return Aim(start);
                yield return Send(wrist,rotation,grip:true);
                yield return Send(wrist+delta,rotation,grip:true);
                yield return Send(wrist,rotation);
            }

            internal IEnumerator DirectDrag(string name,Vector3 delta,bool interrupt=false)
            {
                var target=service.Point(name);
                var start=target.position;
                var q=Quaternion.LookRotation(Vector3.up,Vector3.forward);
                var p=start+Vector3.up*.018f;
                yield return Send(p,q);
                yield return Send(p,q,grip:true);
                Need(service.BusyHands,"Direct grip did not acquire "+name+" at "+start.ToString("F3"));
                yield return Send(p+delta,q,grip:true);
                Need((target.position-start).sqrMagnitude>.0001f,name+" did not follow the selected hand.");
                if(interrupt){
                    shop.TogglePause();yield return null;yield return null;
                    shop.TogglePause();
                }
                yield return Send(wrist,q);
                Need(!service.BusyHands,"Direct release did not finish "+name);
            }

            internal IEnumerator RefusePart(Transform part,Vector3 move)
            {
                var at=part.position;
                var hand=at+Vector3.up*.020f;
                var q=Quaternion.LookRotation(Vector3.up,Vector3.forward);
                yield return Send(hand,q);
                yield return Send(hand,q,trigger:true);
                yield return Send(hand,q);
                yield return Send(hand,q,grip:true);
                yield return Send(hand+move,q,grip:true);
                Need(!service.BusyHands && Vector3.Distance(part.position,at)<.003f,
                    "Picked up an unavailable part: "+part.name);
                yield return Send(wrist,q);
            }

            internal IEnumerator FitBulb(Transform spare,Transform seat,bool aligned,Func<string,IEnumerator> observe)
            {
                var exit=spare.position;
                var q=Quaternion.LookRotation(Vector3.up,Vector3.forward);
                var at=exit+Vector3.up*.025f;
                yield return Send(at,q);
                yield return Send(at,q,grip:true);
                Need(service.BusyHands,"The replacement did not follow the grip.");
                yield return Send(at+Vector3.up*.18f,q,grip:true);
                if(observe!=null) yield return observe("carrying-new");
                if(aligned) yield return Send(seat.position+Vector3.up*.105f,q,grip:true);
                else yield return Send(seat.position-Vector3.up*.060f,q,grip:true);
                yield return Send(seat.position+Vector3.up*.025f,q,grip:true);
                if(observe!=null && aligned) yield return observe("new-aligned");
                Need(!service.LampTested,"A held carrier prematurely restored the lamp.");
                yield return Send(wrist,q);
                Need(Vector3.Distance(spare.position,aligned?seat.position:exit)<.003f,
                    aligned ? "Correct carrier failed to seat" : "Carrier entered the keyed opening from below");
            }

            internal IEnumerator WorkLampRetainer(Transform fastener,bool loosen,Func<string,IEnumerator> observe)
            {
                var clamp=fastener.Find("Swing clamp");
                var before=clamp.localRotation;
                yield return TakeRatchet();
                yield return Send(wrist+Vector3.up*.28f,rotation,grip:true,seconds:.24f);
                if(observe!=null) yield return observe("ratchet-held");
                yield return SocketAt(fastener);
                Need(service.BusyHands,"The ratchet approached the lamp screw but never seated.");
                yield return Send(wrist,rotation,true,true);
                Need(Quaternion.Angle(before,clamp.localRotation)<1f,"Trigger alone moved the lamp retainer.");
                if(observe!=null) yield return observe(loosen?"loosening":"tightening");
                yield return SwingSocket(fastener.position,rotation,loosen);
                Need(Quaternion.Angle(before,clamp.localRotation)>60f,"Seated short swing did not turn the lamp retainer.");
                yield return Send(wrist,rotation);
            }

            internal IEnumerator RaySeatPlug()
            {
                var target=service.Point("Headlamp plug");
                var socket=service.Point("Headlamp socket");
                var start=target.position;
                var input=(left?shop.Player.LeftHand:shop.Player.RightHand).GetComponent<WorkshopHandInteractor>();
                // First try the original seated eye/hand ray. If the parked car
                // occludes it, a second normal wrist position looks over the tie.
                yield return Aim(start);
                Vector3 original=wrist;
                var handFrame=shop.Player.Head;
                string diagnostics="";
                for(int attempt=0;attempt<3;attempt++) {
                    if(attempt>0){
                        var origin=original+Vector3.up*(attempt*.115f)-handFrame.right*(attempt*.085f);
                        var q=Quaternion.LookRotation(start-origin,Vector3.up);
                        var finger=new Vector3(left?.026f:-.026f,-.012f,.111f);
                        yield return Send(origin-q*finger,q);
                    }
                    var ray=input.AimRay;
                    var along=Vector3.Dot(start-ray.origin,ray.direction);
                    float miss=Vector3.Distance(start,ray.GetPoint(along));
                    string obstruction="clear";
                    if(Physics.Raycast(ray,out var hit,Mathf.Max(0,along-.039f),1<<2,QueryTriggerInteraction.Collide))
                        obstruction=hit.collider.transform.parent.name+"/"+hit.collider.name+" at "+hit.distance.ToString("F3");
                    yield return Send(wrist,rotation,trigger:true);
                    diagnostics+=" try "+attempt+" along="+along.ToString("F3")+" miss="+miss.ToString("F3")+
                                 " path="+obstruction+" selected="+service.BusyHands+" wrist="+wrist.ToString("F3");
                    if(!service.BusyHands){yield return Send(wrist,rotation);continue;}
                    yield return Send(wrist+socket.position-start,rotation,trigger:true);
                    float gap=Vector3.Distance(target.position,socket.position);
                    yield return Send(wrist,rotation);
                    Debug.Log("Ashford ray plug: "+diagnostics+" pre-release gap="+gap.ToString("F4")+" seated="+service.LampConnected);
                    Need(service.LampConnected && gap<.028f,"Plug followed the service ray but failed to seat; gap="+gap.ToString("F4")+diagnostics);
                    yield break;
                }
                Need(false,"No normal seated ray acquired the lamp plug."+diagnostics);
            }

            internal IEnumerator LiftByHand(Transform part,Transform rest)
            {
                // Point away from the part so only the near-grip path can acquire it.
                var start=part.position;
                var hand=start+Vector3.up*.025f;
                var away=Quaternion.LookRotation(Vector3.up,Vector3.forward);
                yield return Send(hand,away);
                yield return Send(hand,away,grip:true);
                yield return Send(hand+Vector3.up*.105f,away,grip:true);
                // The extraction rail now stops at 0.065 m, then the part is free to follow the hand.
                Need(part.position.y-start.y>.060f,"Direct grip did not lift the filter.");
                if(rest!=null) yield return Send(rest.position+Vector3.up*(.025f+.05f),away,grip:true);
                yield return Send(wrist,rotation);
            }

            internal IEnumerator DirectCarryTo(string name,Vector3 lift,Transform rest)
            {
                var target=service.Point(name);
                var start=target.position;
                var q=Quaternion.LookRotation(Vector3.up,Vector3.forward);
                var p=start+Vector3.up*.018f;
                yield return Send(p,q);
                yield return Send(p,q,grip:true);
                Need(service.BusyHands,"Direct grip did not acquire "+name+" at "+start.ToString("F3"));
                yield return Send(p+lift,q,grip:true);
                yield return Send(rest.position+Vector3.up*(.018f+.04f),q,grip:true);
                yield return Send(wrist,q);
                Need(!service.BusyHands,"Direct release did not finish "+name);
            }

            internal IEnumerator Touch(Transform target)
            {
                var p=target.position+Vector3.up*.010f;
                yield return Send(p,Quaternion.identity);
                yield return Send(p,Quaternion.identity,trigger:true);
                yield return Send(p,Quaternion.identity);
            }

            internal IEnumerator TakeRatchet()
            {
                var tool=shop.Player.RatchetTip.GetComponentInParent<WorkshopGrab>();
                var anchor=tool.attachTransform;
                yield return Send(anchor.position,anchor.rotation);
                yield return Send(wrist,rotation,grip:true);
                Need(shop.Player.RatchetHand==(left?shop.Player.LeftHand:shop.Player.RightHand).GetComponent<WorkshopHandInteractor>(),"Controller did not select the physical ratchet.");
            }

            Vector3 PalmForSocket(Vector3 seat,Quaternion orientation)
            {
                var tip=shop.Player.RatchetTip;
                var tool=tip.GetComponentInParent<WorkshopGrab>();
                var attach=tool.GetAttachTransform((left?shop.Player.LeftHand:shop.Player.RightHand).GetComponent<WorkshopHandInteractor>());
                var offset=Quaternion.Inverse(attach.rotation)*(tip.position-attach.position);
                return seat-orientation*offset;
            }

            internal IEnumerator SwingSocket(Vector3 at,Quaternion neutral,bool loosen)
            {
                var up=((FirstSedanJob)shop.ActiveJob).Car.Frame.up;
                var seat=at+up*.008f;
                for(int i=1;i<=6;i++)
                {
                    var q=Quaternion.AngleAxis((loosen?-1f:1f)*7f*i,up)*neutral;
                    yield return Send(PalmForSocket(seat,q),q,grip:true,seconds:.06f);
                }
            }

            internal IEnumerator SocketAt(Transform target,float approachYaw=0,bool require=true)
            {
                var car=((FirstSedanJob)shop.ActiveJob).Car;
                var tip=shop.Player.RatchetTip;
                var tool=tip.GetComponentInParent<WorkshopGrab>();
                var attach=tool.GetAttachTransform((left?shop.Player.LeftHand:shop.Player.RightHand).GetComponent<WorkshopHandInteractor>());
                var attachLocal=Quaternion.Inverse(tool.transform.rotation)*attach.rotation;
                var q=Quaternion.AngleAxis(approachYaw,car.Frame.up)*Quaternion.LookRotation(-car.Frame.forward,car.Frame.up)*attachLocal;
                var at=PalmForSocket(target.position+car.Frame.up*.008f,q);
                yield return Send(at+car.Frame.up*.14f,q,grip:true,seconds:.16f);
                yield return Send(at,q,grip:true,seconds:.15f);
                if(require) Need(Vector3.Distance(tip.position,target.position)<.039f,
                    "Socket failed to reach "+target.name+" at "+target.position+" tip "+tip.position);
            }

            internal IEnumerator RadiatorDrag(Vector3 delta,Vector3 releaseError,bool pause=false,string capture=null)
            {
                var car=((FirstSedanJob)shop.ActiveJob).Car;
                var gripper=service.Point("Radiator grip");
                var p=gripper.position+car.Frame.up*.032f;
                var q=Quaternion.LookRotation(-car.Frame.forward,car.Frame.up);
                yield return Send(p,q);
                yield return Send(p,q,grip:true);
                var xr=gripper.GetComponent<WorkshopGrab>();
                var collider=gripper.GetComponent<BoxCollider>();
                var manager=xr.interactionManager;
                Need(service.HoldingRadiator,"Radiator did not enter XRI selection at "+service.CoolingStep+
                    " enabled="+xr.isActiveAndEnabled+" registered="+(manager && manager.TryGetInteractableForCollider(collider,out var owner) && ReferenceEquals(owner,xr))+
                    " permitted="+xr.CanGrab()+" tracked="+shop.Player.HandOperational(left?shop.Player.LeftHand:shop.Player.RightHand)+
                    " target="+gripper.position.ToString("F3")+" hand="+(left?shop.Player.LeftHand:shop.Player.RightHand).position.ToString("F3"));
                if(capture!=null){
                    yield return Send(p+car.Frame.TransformVector(delta*.5f),q,grip:true);
                    CaptureCooling(capture);
                }
                yield return Send(p+car.Frame.TransformVector(delta),q,grip:true);
                if(pause){
                    shop.TogglePause();
                    yield return null;yield return null;
                    shop.TogglePause();
                    yield return Send(wrist,q);
                    yield break;
                }
                yield return Send(p+car.Frame.TransformVector(delta+releaseError),q,grip:true);
                yield return Send(wrist,q);
                Need(!service.HoldingRadiator,"Radiator was still selected after grip release.");
            }

            internal void CaptureCooling(string filename)
            {
                var c=((FirstSedanJob)shop.ActiveJob).Car;
                if(filename=="radiator-on-stand.png"){
                    AshfordCoolingStorageChecks.Check(shop,service);
                    var deck=shop.Cart.Find("Counter").GetComponent<BoxCollider>().bounds;
                    var aim=new Vector3(deck.center.x,deck.max.y,deck.center.z);
                    WorkshopShiftSceneAudit.Render("cooling-parts-cart.png",aim+shop.Cart.right*.51f-shop.Cart.forward*.60f+Vector3.up*.96f,aim,63);
                }
                Vector3 stage=service.RadiatorTravel;
                var receiver=c.Point(new Vector3(0,.57f,1.85f));
                var core=c.Part("Radiator").GetComponent<Renderer>().bounds.center;
                var target=Vector3.Lerp(receiver,core,.60f);
                var camera=target+c.Frame.TransformVector(new Vector3(.62f,.79f,1.21f));
                WorkshopShiftSceneAudit.Render(filename,camera,target,stage.x>.6f?71:57);
            }

            internal IEnumerator CoolingAction(Operator other)
            {
                var target=service.Point("Cooling action");
                if(service.CoolingNeedsRatchet) {
                    bool loosen=service.CoolingStep=="Disconnect";
                    var contact=target.position;
                    var phase=service.CoolingStep;
                    yield return TakeRatchet();yield return SocketAt(target);
                    var neutral=rotation;
                    yield return Send(wrist,neutral,true,true,.14f);
                    yield return Send(wrist,neutral,true);
                    Need(service.CoolingStep==phase && Vector3.Distance(contact,target.position)<.001f,
                        "Trigger without wrist travel advanced a cooling fastener.");
                    bool Advanced()=>service.CoolingStep!=phase || Vector3.Distance(contact,target.position)>.005f;
                    var tip=shop.Player.RatchetTip;
                    var up=((FirstSedanJob)shop.ActiveJob).Car.Frame.up;
                    var seat=contact+up*.008f;
                    var trace="";
                    yield return SwingSocket(contact,neutral,loosen);
                    if(!Advanced())
                    {
                        // Tight stays can block a wide sweep. Use the game's real pawl backlash
                        // and several at-seat working strokes from an accessible direction.
                        foreach(float yaw in new[]{0f,25f,-25f,47f,-47f})
                        {
                            yield return SocketAt(target,yaw,false);
                            if(Vector3.Distance(tip.position,seat)>.030f)
                            {
                                trace+=$" yaw {yaw}: gap {Vector3.Distance(tip.position,seat):F3};";
                                continue;
                            }
                            neutral=rotation;
                            var finish=Quaternion.AngleAxis(loosen?-15f:15f,up)*neutral;
                            float projected=0;
                            for(int i=0;i<5 && !Advanced();i++)
                            {
                                yield return Send(PalmForSocket(seat,neutral),neutral,true,seconds:.09f);
                                var before=tip.right;
                                yield return Send(PalmForSocket(seat,finish),finish,true,seconds:.09f);
                                var move=Vector3.SignedAngle(before,tip.right,up);
                                projected+=move;
                            }
                            trace+=$" yaw {yaw}: actual {projected:F1} deg; gap {Vector3.Distance(tip.position,seat):F3};";
                            if(Advanced()) break;
                        }
                    }
                    Need(Advanced(),$"A seated wrist stroke did not advance the cooling fitting in {phase} at {contact:F3}.{trace}");
                    yield return Send(wrist,rotation);
                }else yield return other.Touch(target);
            }

            internal IEnumerator HoldAtContact()
            {
                var player=shop.Player;
                var originalMode=player.ToggleGrab;
                player.ToggleGrab=false;
                var obstacle=new GameObject("Ratchet contact fixture");
                try
                {
                    var eye=player.Head;
                    var direction=Vector3.Cross(Vector3.up,eye.forward).normalized;
                    if(direction.sqrMagnitude<.5f) direction=Vector3.right;
                    var start=eye.position+Vector3.up*.36f+eye.forward*.30f;
                    var q=Quaternion.LookRotation(-direction,Vector3.up);
                    yield return TakeRatchet();
                    yield return Send(start,q,grip:true,seconds:.14f);
                    var tip=player.RatchetTip;
                    var tool=tip.GetComponentInParent<WorkshopGrab>();
                    var startTool=tool.transform.position;
                    obstacle.transform.SetPositionAndRotation(startTool+direction*.23f,
                        Quaternion.LookRotation(direction,Vector3.up));
                    WorkshopToolSurface.Box(obstacle.transform,Vector3.zero,new Vector3(.53f,.43f,.045f));
                    Physics.SyncTransforms();
                    var pushed=start+direction*.32f;
                    yield return Send(pushed,q,grip:true,seconds:.17f);
                    var actual=Vector3.Dot(tool.transform.position-startTool,direction);
                    Need(actual<.285f && actual>.04f,"The ratchet contact fixture failed to establish a physical stop: "+actual);
                    Need(tool.Held,"Full grip lost the wrench at physical contact.");
                    yield return Send(pushed,q,seconds:.17f,gripPressure:.45f);
                    Need(tool.Held && player.RatchetHeld,"A held squeeze at the stop undocked the wrench.");
                    yield return Send(start,q,grip:true,seconds:.16f);
                    Need(tool.Held && Vector3.Distance(tool.transform.position,startTool)<.06f,
                        "The wrench could not retreat from the stop while still held.");
                    yield return Send(start,q,seconds:.16f);
                    Need(!tool.Held,"Intentionally letting go did not release the wrench.");
                }
                finally
                {
                    UnityEngine.Object.Destroy(obstacle);
                    player.ToggleGrab=originalMode;
                }
            }

            internal IEnumerator Ratchet()
            {
                var tool=shop.Player.RatchetTip.GetComponentInParent<WorkshopGrab>();
                var anchor=tool.attachTransform;
                yield return Send(anchor.position,anchor.rotation);
                yield return Send(wrist,rotation,grip:true);
                Need(shop.Player.RatchetHand==shop.Player.LeftHand.GetComponent<WorkshopHandInteractor>(),
                    "The left controller did not take the tray ratchet.");
                var target=service.Point("Shield nut");
                var contact=target.position;
                var up=((FirstSedanJob)shop.ActiveJob).Car.Frame.up;
                yield return SocketAt(target);
                var neutral=rotation;
                Need(service.BusyHands,"The aligned socket did not acquire the shield nut.");
                yield return Send(wrist,neutral,true,true,.75f);
                yield return Send(wrist,neutral,true);
                Need(Vector3.Distance(contact,target.position)<.001f && !service.ShieldTight,
                    "A held trigger advanced the shield without wrist travel.");
                yield return Send(wrist+up*.13f,neutral,true,seconds:.18f);
                Need(!service.BusyHands && shop.Player.RatchetHeld,"Withdrawing the socket did not release its seat.");
                yield return SocketAt(target);
                neutral=rotation;
                yield return SwingSocket(contact,neutral,true);
                Need(Vector3.Distance(contact,target.position)<.001f && !service.ShieldTight,
                    "Swinging in the wrong direction advanced the shield.");
                yield return Send(wrist+up*.13f,rotation,true,seconds:.18f);
                yield return SocketAt(target);
                neutral=rotation;
                yield return SwingSocket(contact,neutral,false);
                Need(!service.ShieldTight,"The first drive completed a two-stroke repair.");
                contact=target.position;
                yield return Send(PalmForSocket(contact+up*.008f,neutral),neutral,true,seconds:.13f);
                yield return SwingSocket(contact,neutral,false);
                Need(service.ShieldTight,"Two seated working strokes did not secure the shield.");
                yield return Send(wrist,rotation);
                Need(!shop.Player.RatchetHeld,"Grip release left the wrench in the hand.");
            }
        }

        public static IEnumerator Run(WorkshopShift shop)
        {
            var service=shop.ActiveJob.GetComponentInChildren<SedanEngineService>(true);
            Need(service && service.IsOpen && !service.Complete,"Open a fresh engine service view before its controller check.");
            var left=XRController.leftHand as XRSimulatedController;
            var right=XRController.rightHand as XRSimulatedController;
            bool makeLeft=left==null,makeRight=right==null;
            Need(!makeLeft || XRController.leftHand==null,"A physical left controller is already attached.");
            Need(!makeRight || XRController.rightHand==null,"A physical right controller is already attached.");
            var head=shop.Player.Head;
            var originalHead=head.localPosition;
            try
            {
                if(makeLeft) {left=InputSystem.AddDevice<XRSimulatedController>(); InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand);}
                if(makeRight) {right=InputSystem.AddDevice<XRSimulatedController>(); InputSystem.SetDeviceUsage(right,CommonUsages.RightHand);}
                var l=new Operator(shop,service,left,true);
                var r=new Operator(shop,service,right,false);
                IEnumerator LowerHands()
                {
                    var q=Quaternion.LookRotation(Vector3.down,head.forward);
                    var low=head.position+Vector3.down*.40f;
                    yield return l.Send(low-head.right*.25f,q);
                    yield return r.Send(low+head.right*.25f,q);
                }
                var point=service.Point("Headlamp plug");
                yield return l.Aim(point.position);
                yield return r.Aim(point.position);
                yield return new WaitForSecondsRealtime(.30f);
                var car=((FirstSedanJob)shop.ActiveJob).Car;
                Vector3 lampLeft=car.Part("LampFrontLInner").GetComponent<Renderer>().bounds.center;
                Vector3 lampRight=car.Part("LampFrontRInner").GetComponent<Renderer>().bounds.center;
                var lampCenter=(lampLeft+lampRight)*.5f;
                var outward=car.Frame.forward;
                var frontEye=lampCenter+outward*1.85f+Vector3.up*.38f;
                var workCenter=Vector3.Lerp(service.Point("Airbox seat").position,service.Point("Shield nut").position,.5f);
                yield return LowerHands();
                WorkshopShiftSceneAudit.Render("engine-ready.png",head.position,workCenter,68);
                head.position=new Vector3(head.position.x,1.20f,head.position.z);
                yield return LowerHands();
                WorkshopShiftSceneAudit.Render("seated-engine.png",head.position,workCenter,68);
                Need(!service.LampTested,"An unplugged lamp passed the test.");
                var leftBulb=service.Point("Left energized reflector").GetComponent<MeshRenderer>();
                var rightBulb=service.Point("Right energized reflector").GetComponent<MeshRenderer>();
                Need(!leftBulb.enabled && rightBulb.enabled,"Disconnected left lamp or healthy right lamp had the wrong emitted appearance.");
                // Keep the same player eye and exposure for each repair-state comparison.
                WorkshopShiftSceneAudit.Render("engine-fault-one-lamp.png",head.position,workCenter,68);
                WorkshopShiftSceneAudit.Render("front-fault.png",frontEye,lampCenter,56);
                Vector3 sideEye = head.position + head.right * .17f;
                WorkshopShiftSceneAudit.Render("engine-side-lean.png",sideEye,workCenter,68);
                yield return ReplaceBulb(r,l,service,null);
                var plug=service.Point("Headlamp plug");
                var socket=service.Point("Headlamp socket");
                Vector3 loose=plug.position;
                yield return LowerHands();
                WorkshopShiftSceneAudit.Render("plug-loose.png",head.position,socket.position,28);
                yield return r.DirectDrag("Headlamp plug",car.Frame.up*.095f);
                Need((loose-plug.position).sqrMagnitude<.0001f,"Dropped plug failed to return to its harness.");
                yield return r.DirectDrag("Headlamp plug",socket.position-plug.position,true);
                Need(!service.LampConnected && Vector3.Distance(loose,plug.position)<.003f,"Panel interruption must return plug, latch and harness to the loose socket pose.");
                yield return r.RaySeatPlug();
                Need(service.LampConnected && Vector3.Distance(socket.position,plug.position)<.003f,
                    "Keyed plug failed to seat. Socket "+socket.position.ToString("F4")+" plug "+plug.position.ToString("F4"));
                Need(service.LampTested && leftBulb.enabled && rightBulb.enabled &&
                    leftBulb.sharedMaterial.IsKeywordEnabled("_EMISSION") && leftBulb.sharedMaterial.GetColor("_EmissionColor").maxColorComponent>1,
                    "Fitted lamp test: tested="+service.LampTested+", connected="+service.LampConnected+
                    ", left="+leftBulb.enabled+", right="+rightBulb.enabled+", shader="+leftBulb.sharedMaterial.shader.name+
                    ", emission="+leftBulb.sharedMaterial.GetColor("_EmissionColor")+", keyword="+leftBulb.sharedMaterial.IsKeywordEnabled("_EMISSION"));
                yield return LowerHands();
                WorkshopShiftSceneAudit.Render("plug-seated.png",head.position,socket.position,28);
                WorkshopShiftSceneAudit.Render("front-repaired.png",frontEye,lampCenter,56);
                Need(Mathf.Abs(head.position.y-1.20f)<.015f,"Seated eye height drifted during input.");
                head.position=new Vector3(head.position.x,1.65f,head.position.z);
                yield return LowerHands();
                WorkshopShiftSceneAudit.Render("standing-engine.png",head.position,workCenter,68);
                WorkshopShiftSceneAudit.Render("shield-loose.png",head.position,service.Point("Shield nut").position,23);
                yield return r.Click("Left airbox clip");
                yield return l.Click("Right airbox clip");
                yield return LowerHands();
                WorkshopShiftSceneAudit.Render("engine-used-filter.png",head.position,workCenter,68);
                WorkshopShiftSceneAudit.Render("engine-used-filter-detail.png",head.position,service.Point("Airbox seat").position,32);
                var used=service.Point("Used air filter");
                var seatPoint=service.Point("Airbox seat");
                yield return r.LiftByHand(used,null);
                Need(Vector3.Distance(used.position,seatPoint.position)<.003f,"A dirty filter dropped outside the used tray must return to the airbox.");
                yield return r.LiftByHand(used,service.Point("Used filter rest"));
                var fresh=service.Point("New air filter");
                var seat=service.Point("Airbox seat");
                Need(Vector3.Distance(used.position,seat.position)>.09f,"Used filter stayed in the box.");
                var home=fresh.position;
                yield return r.DirectDrag("New air filter",Vector3.up*.10f,true);
                Need(Vector3.Distance(fresh.position,home)<.003f,"Paused spare did not restore its shelf pose.");
                yield return r.DirectDrag("New air filter",Vector3.up*.15f);
                Need(Vector3.Distance(fresh.position,home)<.004f,"A dropped clean filter did not return to its shelf.");
                var filterGrip=home+Vector3.up*.018f;
                var filterWrist=Quaternion.LookRotation(Vector3.up,Vector3.forward);
                var aboveSeat=seat.position+Vector3.up*.12f;
                yield return r.Send(filterGrip,filterWrist);
                yield return r.Send(filterGrip,filterWrist,true);
                yield return r.Send(aboveSeat,filterWrist,true);
                yield return r.Send(seat.position+Vector3.up*.018f,filterWrist,true);
                yield return r.Send(r.wrist,filterWrist);
                Need(!service.FilterFitted,"Open airbox counted as complete.");
                yield return LowerHands();
                WorkshopShiftSceneAudit.Render("engine-clean-filter.png",head.position,workCenter,68);
                WorkshopShiftSceneAudit.Render("engine-clean-filter-detail.png",head.position,service.Point("Airbox seat").position,32);
                yield return r.Click("Airbox lid");
                Need(service.FilterFitted && !service.Complete,"Closing the fitted filter did not leave only the heat shield.");
                var frontPosition=head.position;
                var frontRotation=head.rotation;
                yield return r.TakeRatchet();
                Need(shop.Player.RatchetHand==shop.Player.RightHand.GetComponent<WorkshopHandInteractor>(),
                    "The right hand must be able to take the ratchet before locomotion.");
                yield return l.Send(head.position-head.right*.24f-Vector3.up*.33f,head.rotation,
                    seconds:.36f,stick:Vector2.down);
                Need(Vector3.Distance(head.position,frontPosition)>.09f && shop.Player.RatchetHeld,
                    "Backing away from the hood interrupted the right-hand tool or stopped the left stick.");
                yield return l.Send(l.wrist,l.rotation);
                yield return r.Send(r.wrist,r.rotation,grip:true,stick:Vector2.right);
                Need(Mathf.Abs(Quaternion.Angle(head.rotation,frontRotation)-30f)<.8f && shop.Player.RatchetHeld,
                    "Snap turn lost the right-hand tool state.");
                yield return r.Send(r.wrist,r.rotation);
                Need(!shop.Player.RatchetHeld,"Right-hand grip release did not stow the ratchet.");
                shop.Player.Travel(new Vector3(frontPosition.x,0,frontPosition.z),Vector3.ProjectOnPlane(frontRotation*Vector3.forward,Vector3.up));
                yield return new WaitForSecondsRealtime(.48f);
                yield return LowerHands();
                head.position=new Vector3(head.position.x,frontPosition.y,head.position.z);
                Debug.Log("VR input passed: back away, 30-degree snap while holding a right-hand ratchet, then release.");
                yield return l.HoldAtContact();
                yield return l.Ratchet();
                Need(service.RepairsComplete && !service.Complete && service.CoolingStep=="Drain","Cooling should be available independently of the electrical and filter repairs.");
                yield return Cooling(l,r,service);
                yield return new WaitForSecondsRealtime(5.1f);
                yield return LowerHands();
                WorkshopShiftSceneAudit.Render("shield-secured.png",head.position,service.Point("Shield nut").position,23);
                WorkshopShiftSceneAudit.Render("engine-repaired.png",head.position,workCenter,68);
                Need(Mathf.Abs(head.position.y-1.65f)<.015f,"Standing eye height drifted during input.");
                Debug.Log("Seated eye 1.20 m lamp input, standing eye 1.65 m filter and ratchet inputs, direct filter lift with ray pointing away: passed.");
                Debug.Log("Engine service passed with two tracked controllers: keyed plug, switched lamps, both clips, dirty element, recovery, refit and two left-hand wrist strokes.");
            }
            finally
            {
                head.localPosition=originalHead;
                if(makeLeft && left!=null && left.added) InputSystem.RemoveDevice(left);
                if(makeRight && right!=null && right.added) InputSystem.RemoveDevice(right);
            }
        }

        static IEnumerator ReplaceBulb(Operator first,Operator second,SedanEngineService service,Func<string,IEnumerator> observe)
        {
            var old=service.Point("Old bulb carrier");
            var spare=service.Point("New bulb carrier");
            var seat=service.Point("Left bulb carrier seat");
            var fastener=service.Point("Lamp retaining screw");
            var plug=service.Point("Headlamp plug");
            Need(old && spare && seat && fastener,"The original plug-only flow has no tool retainer and replaceable bulb carrier.");
            yield return first.RefusePart(old,Vector3.up*.110f);
            yield return first.RefusePart(plug,service.Point("Headlamp socket").position-plug.position);
            if(observe!=null) yield return observe("cart-tool");
            yield return first.WorkLampRetainer(fastener,true,observe);
            if(observe!=null) yield return observe("old-in-car");
            var origin=old.position;
            yield return first.DirectDrag("Old bulb carrier",Vector3.up*.035f);
            Need(Vector3.Distance(origin,old.position)<.003f,"A partial pull removed the old carrier.");
            yield return first.DirectDrag("Old bulb carrier",Vector3.up*.104f);
            Need(Vector3.Distance(origin,old.position)<.003f,"A carrier dropped outside the used slot must return to its seat.");
            yield return first.DirectCarryTo("Old bulb carrier",Vector3.up*.104f,service.Point("Used bulb carrier rest"));
            Need(old.parent.name=="Used bulb carrier rest","The extracted carrier missed its used-parts tray.");
            if(observe!=null) yield return observe("cart-stock");
            yield return second.RefusePart(old,seat.position-old.position);
            yield return second.FitBulb(spare,seat,false,observe);
            if(observe!=null) yield return observe("cart-stock");
            yield return second.FitBulb(spare,seat,true,observe);
            yield return second.RefusePart(plug,service.Point("Headlamp socket").position-plug.position);
            Need(!service.LampTested,"New carrier bypassed retainer and electrical checks.");
            if(observe!=null) yield return observe("cart-tool");
            yield return second.WorkLampRetainer(fastener,false,observe);
            Need(!service.LampTested,"Tightening the retainer bypassed the electrical check.");
            Debug.Log("Lamp carrier passed: locked old carrier, premature plug, trigger-only screw, short pull, wrong carrier, underside insertion and full physical exchange.");
        }

        public static IEnumerator RunHeadlampOnly(WorkshopShift shop,bool useLeft,Func<string,IEnumerator> observe)
        {
            var service=((FirstSedanJob)shop.ActiveJob).Engine;
            Need(service.IsOpen && !service.LampTested && service.CoolingStep=="Drain","Expected a fresh open-hood lamp job.");
            Need(XRController.leftHand==null && XRController.rightHand==null,"Headlamp check requires unused simulated controller slots.");
            var left=InputSystem.AddDevice<XRSimulatedController>();
            var right=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(right,CommonUsages.RightHand);
            try
            {
                var l=new Operator(shop,service,left,true);
                var r=new Operator(shop,service,right,false);
                var first=useLeft?l:r;
                var second=useLeft?r:l;
                var head=shop.Player.Head;
                yield return l.Send(head.position+Vector3.left*.21f,Quaternion.identity);
                yield return r.Send(head.position+Vector3.right*.21f,Quaternion.identity);
                yield return ReplaceBulb(first,second,service,observe);
                yield return observe("plug-loose");
                var plug=service.Point("Headlamp plug");
                var insert=service.Point("Headlamp socket").position-plug.position;
                var original=plug.position;
                yield return first.DirectDrag("Headlamp plug",Vector3.up*.095f);
                Need(Vector3.Distance(plug.position,original)<.003f && !service.LampConnected,"Dropped plug did not return.");
                yield return observe("plug-returned");
                yield return first.DirectDrag("Headlamp plug",insert,true);
                Need(Vector3.Distance(plug.position,original)<.003f && !service.LampConnected,"Pause committed a temporary preview.");
                yield return first.DirectDrag("Headlamp plug",insert);
                Need(service.LampTested && !service.RadiatorRefitted && service.CoolingStep=="Drain",
                    "Correct connection failed, or front lamp unexpectedly advanced cooling.");
                yield return observe("plug-seated");
            }
            finally
            {
                InputSystem.RemoveDevice(left);
                InputSystem.RemoveDevice(right);
            }
        }

        // Slow, readable demonstration of the air filter job for the in-game guide video.
        public static IEnumerator RunAirFilterTutorial(WorkshopShift shop,Action<string,string> stage)
        {
            var service=((FirstSedanJob)shop.ActiveJob).Engine;
            Need(service.IsOpen && !service.FilterFitted,"Expected a fresh open-hood air filter job.");
            Need(XRController.leftHand==null && XRController.rightHand==null,"Tutorial capture needs unused simulated controller slots.");
            var left=InputSystem.AddDevice<XRSimulatedController>();
            var right=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(right,CommonUsages.RightHand);
            try
            {
                var l=new Operator(shop,service,left,true);
                var r=new Operator(shop,service,right,false);
                var head=shop.Player.Head;
                var q=Quaternion.LookRotation(Vector3.Lerp(head.forward,Vector3.down,.55f).normalized,Vector3.up);
                var rest=-Vector3.up*.45f;
                yield return l.Send(head.position-head.right*.24f+rest,q,seconds:.2f);
                yield return r.Send(head.position+head.right*.24f+rest,q,seconds:.2f);
                IEnumerator Press(Transform target)
                {
                    yield return r.Glide(target.position+Vector3.up*.030f,q,frames:30);
                    yield return r.Glide(target.position+Vector3.up*.012f,q,frames:14);
                    yield return r.Glide(r.wrist,q,trigger:true,frames:6);
                    yield return r.Glide(r.wrist,q,frames:8);
                }
                IEnumerator Grab(Transform part)
                {
                    yield return r.Glide(part.position+Vector3.up*.065f,q,frames:34);
                    yield return r.Glide(part.position+Vector3.up*.022f,q,frames:16);
                    yield return r.Glide(r.wrist,q,grip:true,frames:8);
                    Need(service.BusyHands,"The tutorial hand did not pick up "+part.name);
                }

                stage("Release both airbox clips.","松开滤盒两侧卡扣");
                yield return Press(service.Point("Left airbox clip"));
                yield return Press(service.Point("Right airbox clip"));

                stage("Lift the old filter out and set it on the USED tray.","提出旧滤芯，放到工具车旧件位");
                var used=service.Point("Used air filter");
                var tray=service.Point("Used filter rest");
                var seat=service.Point("Airbox seat");
                yield return Grab(used);
                yield return r.Glide(r.wrist+Vector3.up*.11f,q,grip:true,frames:26);
                var offset=used.position-r.wrist;
                yield return r.Glide(tray.position+Vector3.up*.060f-offset,q,grip:true,frames:50);
                yield return r.Glide(r.wrist,q,grip:true,frames:10);
                yield return r.Glide(r.wrist,q,frames:12);
                Need(!service.BusyHands && Vector3.Distance(used.position,seat.position)>.09f,"The old filter did not reach the used tray.");

                stage("Take the new filter from the cart.","从工具车拿起新滤芯");
                var fresh=service.Point("New air filter");
                yield return Grab(fresh);
                yield return r.Glide(r.wrist+Vector3.up*.10f,q,grip:true,frames:22);
                offset=fresh.position-r.wrist;

                stage("Lower it into the box from above.","从上方放进滤盒");
                yield return r.Glide(seat.position+Vector3.up*.12f-offset,q,grip:true,frames:50);
                yield return r.Glide(seat.position+Vector3.up*.018f-offset,q,grip:true,frames:26);
                yield return r.Glide(r.wrist,q,grip:true,frames:8);
                yield return r.Glide(r.wrist,q,frames:12);
                Need(!service.BusyHands && !service.FilterFitted,"The new filter was not left seated in the open box.");

                stage("Trigger the lid to close it.","扳机合上滤盒盖");
                yield return Press(service.Point("Airbox lid"));
                Need(service.FilterFitted,"The lid did not close on the new filter.");

                stage("Air filter replaced.","空气滤芯更换完成");
                yield return r.Glide(r.wrist,q,frames:45);
                yield return r.Glide(head.position+head.right*.24f+rest,q,frames:24);
            }
            finally
            {
                InputSystem.RemoveDevice(left);
                InputSystem.RemoveDevice(right);
            }
        }

        public static IEnumerator RunCoolingOnly(WorkshopShift shop)
        {
            var service=shop.ActiveJob.GetComponentInChildren<SedanEngineService>(true);
            Need(service && service.IsOpen && service.CoolingStep=="Drain","Open the fresh first-ticket engine before testing cooling.");
            var left=XRController.leftHand as XRSimulatedController;
            var right=XRController.rightHand as XRSimulatedController;
            bool makeLeft=left==null,makeRight=right==null;
            Need(!makeLeft || XRController.leftHand==null,"A physical left controller is already attached.");
            Need(!makeRight || XRController.rightHand==null,"A physical right controller is already attached.");
            try
            {
                if(makeLeft) { left=InputSystem.AddDevice<XRSimulatedController>(); InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand); }
                if(makeRight) { right=InputSystem.AddDevice<XRSimulatedController>(); InputSystem.SetDeviceUsage(right,CommonUsages.RightHand); }
                var l=new Operator(shop,service,left,true);
                var r=new Operator(shop,service,right,false);
                yield return l.Send(shop.Player.Head.position-shop.Player.Head.right*.20f,Quaternion.identity);
                yield return r.Send(shop.Player.Head.position+shop.Player.Head.right*.20f,Quaternion.identity);
                yield return l.HoldAtContact();
                yield return Cooling(l,r,service,false);
            }
            finally
            {
                if(makeLeft && left!=null && left.added) InputSystem.RemoveDevice(left);
                if(makeRight && right!=null && right.added) InputSystem.RemoveDevice(right);
            }
        }

        static IEnumerator Cooling(Operator tool,Operator hand,SedanEngineService service,bool requireEngineComplete=true)
        {
            var grip=service.Point("Radiator grip").GetComponent<WorkshopGrab>();
            Need(!grip.isActiveAndEnabled,"Radiator grip unlocked before draining or disconnecting the circuit.");
            yield return tool.CoolingAction(hand);
            for(int i=0;i<5;i++){
                Need(service.CoolingStep=="Disconnect" && !grip.isActiveAndEnabled,"Core freed before all five service actions.");
                yield return tool.CoolingAction(hand);
            }
            Need(service.CoolingStep=="Lift","Radiator readiness failed after all fittings were released.");
            var up=Vector3.up*.600f;
            var sideways=new Vector3(1.22f,0,.030f);
            yield return hand.RadiatorDrag(Vector3.up*.24f,Vector3.zero);
            Need(service.CoolingStep=="Lift" && service.RadiatorTravel.sqrMagnitude<.00001f,"An early release must return to the seats.");
            yield return hand.RadiatorDrag(Vector3.up*.28f,Vector3.zero,true);
            Need(service.CoolingStep=="Lift" && service.RadiatorTravel.sqrMagnitude<.00001f,"An interrupted grip moved the stable stop.");
            yield return hand.RadiatorDrag(up,Vector3.right*.105f);
            Need(service.CoolingStep=="Lift" && service.RadiatorTravel.sqrMagnitude<.00001f,"Off-axis lift was accepted.");
            yield return hand.RadiatorDrag(up,Vector3.zero,capture:"radiator-guided-lift.png");
            Need(service.CoolingStep=="SlideOut" && Vector3.Distance(service.RadiatorTravel,up)<.002f,"600 mm lift did not capture the upper guide.");
            yield return hand.RadiatorDrag(sideways*.50f,Vector3.zero);
            Need(service.CoolingStep=="SlideOut" && Vector3.Distance(service.RadiatorTravel,up+sideways*.5f)<.006f,"Trolley re-grip lost its supported position.");
            yield return hand.RadiatorDrag(sideways*.50f,Vector3.zero);
            Need(service.CoolingStep=="SlideBack","Extracted radiator missing from inspection stand.");
            hand.CaptureCooling("radiator-on-stand.png");
            yield return hand.RadiatorDrag(-sideways,Vector3.zero);
            Need(service.CoolingStep=="Lower","Radiator failed to return above the vertical guide.");
            yield return hand.RadiatorDrag(-up,Vector3.forward*.09f);
            Need(service.CoolingStep=="Lower" && Vector3.Distance(service.RadiatorTravel,up)<.002f,"Off-axis re-seat was accepted.");
            yield return hand.RadiatorDrag(-up+Vector3.up*.017f,Vector3.right*.008f,capture:"radiator-guided-refit.png");
            Need(service.CoolingStep=="Reconnect" && service.RadiatorTravel.sqrMagnitude<.00001f,"Aligned core did not magnetically seat.");
            for(int i=0;i<5;i++){Need(!service.Complete && service.CoolingStep=="Reconnect","Early cooling completion.");yield return tool.CoolingAction(hand);}
            Need(service.CoolingStep=="Fill" && !service.Complete,"Refill must gate completion.");
            yield return tool.CoolingAction(hand);
            Need(service.RadiatorRefitted && (!requireEngineComplete || service.Complete),"Coolant refill failed to clear the first engine ticket.");
            Debug.Log("Ashford XR radiator passed: physical fittings, 600 mm constrained lift, interrupted grip recovery, off-axis rejection, two-grip side stand, magnetic return and refill.");
        }

        static void Need(bool value,string issue) {if(!value) throw new InvalidOperationException(issue);}
    }
}
#endif

