#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace CarRepair.Editor
{
    public static class WorkshopToolContactChecks
    {
        static void Require(bool ok,string issue) { if (!ok) throw new InvalidOperationException(issue); }

        public static IEnumerator VerifyFenderPockets(WorkshopShift shift,XRSimulatedController controller)
        {
            var p=shift.Player;
            Require(shift.Station==ServiceStation.Hood && p.ToolsStowed && !p.BusyHands,
                "Check the fender holsters before taking the first bolt tool.");
            var space=p.RightHand.parent;
            var footprint=shift.Sedan.GetComponent<BoxCollider>().bounds;
            float sign=p.RatchetSlot.position.x>footprint.center.x ? 1 : -1;
            float edge=sign>0 ? footprint.max.x : footprint.min.x;
            bool originalFront=p.BeltFront,originalMirror=p.LeftHanded,originalToggle=p.ToggleGrab;
            float originalHeight=p.BeltHeight;
            p.ToggleGrab=false;
            try
            {
                for (int arrangement=0;arrangement<3;arrangement++)
                {
                    p.BeltFront=arrangement>0;
                    p.LeftHanded=arrangement==2;
                    p.BeltHeight=arrangement==1 ? .24f : 0;
                    yield return null;
                    yield return null;
                    foreach(var slot in new[]{p.LampSlot,p.RatchetSlot})
                    {
                        Require((slot.position.x-edge)*sign>.045f,"A fender pocket put its tool inside the car.");
                        var item=slot.GetComponentInChildren<WorkshopGrab>();
                        Vector3 grip=item.attachTransform.position;
                        Quaternion q=item.attachTransform.rotation;
                        yield return Pose(controller,space,grip,q,false);
                        yield return Pose(controller,space,grip,q,true);
                        Require(item.Held,"The fender hand could not reach "+item.name);
                        Vector3 aisle=grip+Vector3.up*.23f+Vector3.right*(sign*.12f);
                        yield return Pose(controller,space,aisle,q,true);
                        Require(Vector3.Distance(item.attachTransform.position,aisle)<.018f,
                            "The fender trapped "+item.name+" between its pocket and the aisle, layout "+arrangement+
                            ", start "+grip.ToString("F3")+", tool "+item.attachTransform.position.ToString("F3")+
                            ", aim "+aisle.ToString("F3")+", hand "+p.RightHand.position.ToString("F3")+
                            ", side edge "+edge.ToString("F3")+".");
                        yield return Pose(controller,space,grip,q,true);
                        yield return Pose(controller,space,grip,q,false);
                        Require(p.ToolsStowed,"The tool failed to return to its fender holster.");
                    }
                }
                Debug.Log("Fender holster checks passed for both tools in hip, front-raised and mirrored-front positions.");
            }
            finally
            {
                p.BeltFront=originalFront;
                p.LeftHanded=originalMirror;
                p.BeltHeight=originalHeight;
                p.ToggleGrab=originalToggle;
                p.ResetTools();
            }
            // The normal player update applies the restored belt geometry before the next user's reach.
            yield return null;
            yield return null;
        }

        public static IEnumerator Verify(WorkshopShift shift)
        {
            var player=shift.Player;
            var rig=player.RightHand.parent;
            var bench=shift.Bench;
            var ratchet=player.RatchetTip.GetComponentInParent<WorkshopGrab>();
            var d=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(d,CommonUsages.RightHand);
            bool toggle=player.ToggleGrab;
            player.ToggleGrab=false;
            try
            {
                // Position this geometry-only fixture independently of the active job's travel permissions.
                Vector3 stance=player.Head.position;
                stance.y=0;
                Vector3 heading=Vector3.ProjectOnPlane(player.Head.forward,Vector3.up);
                Vector3 benchStance=bench.position+Vector3.right*.64f;
                benchStance.y=0;
                player.Travel(benchStance,Vector3.left);
                yield return new WaitForSecondsRealtime(.45f);
                var worktop=bench.Find("Tool contact surface").GetComponent<BoxCollider>();
                var head=player.Head;
                Vector3 beforeLean=head.localPosition;
                bool front=player.BeltFront;
                try
                {
                    player.BeltFront=true;
                    Vector3 lean=head.position+player.RatchetSlot.forward*.38f;
                    lean.y=worktop.bounds.center.y+.55f;
                    head.position=lean;
                    yield return null;
                    yield return null;
                    foreach(var slot in new[]{player.RatchetSlot,player.LampSlot})
                    {
                        foreach(var shape in slot.GetComponentsInChildren<BoxCollider>())
                            Require(!Physics.ComputePenetration(shape,shape.transform.position,shape.transform.rotation,
                                worktop,worktop.transform.position,worktop.transform.rotation,out _,out _),
                                "Leaning into the real workbench buried "+shape.name+" on "+slot.name);
                        Require(Vector3.ProjectOnPlane(slot.position-head.position,Vector3.up).magnitude<.60f,
                            "Clearing the worktop put the loaded pocket beyond seated reach.");
                    }
                }
                finally { head.localPosition=beforeLean; player.BeltFront=front; }
                player.Travel(stance,heading);
                yield return new WaitForSecondsRealtime(.45f);
                yield return Pose(d,rig,player.RatchetSlot.position,Quaternion.identity,false);
                yield return Pose(d,rig,player.RatchetSlot.position,Quaternion.identity,true);
                Require(player.RatchetHeld,"Collision check could not take the ratchet from its real holster.");

                IEnumerator Set(Vector3 world,Quaternion q) =>
                    Pose(d,rig,world + q*ratchet.attachTransform.localPosition,q*ratchet.attachTransform.localRotation,true);
                IEnumerator At(float x,float y,float z) => Set(bench.TransformPoint(new Vector3(x,y,z)),bench.rotation);
                var tabletop=bench.GetComponentInChildren<WorkshopToolSurface>().GetComponent<BoxCollider>();
                float Top(Vector3 point) => point.y-tabletop.bounds.max.y;

                yield return At(.84f,.29f,-.70f);
                yield return At(.84f,.22f,-.50f);
                yield return At(.84f,-.25f,-.50f);
                float socket=Top(player.RatchetTip.position);
                Require(socket>=-.004f && socket<.018f && bench.InverseTransformPoint(ratchet.transform.position).z<-.43f,
                    "The socket must stop against the tabletop while the grip is outside its edge. Socket height "+socket);
                yield return At(.84f,.22f,-.50f);
                Require(Top(player.RatchetTip.position)>.15f,"Withdrawing the hand must immediately clear tabletop contact.");
                yield return At(.84f,.12f,-.73f);
                yield return At(.84f,-.031f,-.73f);
                yield return At(.84f,-.031f,.73f);
                float leading=bench.InverseTransformPoint(ratchet.transform.TransformPoint(0,0,.158f)).z;
                Require(leading<-.41f && leading>-.46f,"A fast sideways stroke must stop at the actual front lip. Leading edge "+leading);
                yield return At(.84f,-.16f,-.77f);
                yield return At(.84f,-.16f,-.1f);
                yield return At(.84f,.19f,-.1f);
                float topOfPawl=Top(ratchet.transform.TransformPoint(0,.029f,.123f));
                Require(topOfPawl<=-.069f && topOfPawl>-.105f,"The ratchet passed into the underside of the worktop. Pawl height "+topOfPawl);
                yield return At(.84f,-.17f,-.10f);
                yield return At(.84f,-.17f,-.75f);
                yield return At(.84f,.19f,-.75f);
                yield return At(.84f,.082f,-.12f);
                var pivot=bench.TransformPoint(new Vector3(.84f,.082f,-.12f));
                yield return Set(pivot,bench.rotation*Quaternion.Euler(85,0,0));
                Require(Top(player.RatchetTip.position)>=-.004f && Top(player.RatchetTip.position)<.025f,
                    "Wrist rotation alone drove the socket through the tabletop.");
                yield return At(.84f,.30f,-.12f);
                // The board corner touches the middle of the shaft; the handle and head both clear it.
                Quaternion diagonal=bench.rotation*Quaternion.Euler(0,45,0);
                var corner=bench.TransformPoint(new Vector3(1.355f,.22f,-.483f));
                yield return Set(corner,diagonal);
                yield return Set(corner-Vector3.up*.44f,diagonal);
                float shaft=Top(ratchet.transform.TransformPoint(0,0,.083f));
                Require(shaft>=.003f && shaft<.022f,"An edge passed between the tool head and grip through the shank. Height "+shaft);
                yield return Set(corner,diagonal);

                if (shift.Sedan.gameObject.activeInHierarchy)
                {
                    MeshCollider skin=null;
                    foreach(var candidate in shift.Sedan.GetComponentsInChildren<WorkshopToolSurface>())
                        if(candidate.transform.parent.name=="BodyShell") { skin=candidate.GetComponent<MeshCollider>(); break; }
                    Require(skin,"The rendered sedan body is missing its physical skin.");
                    var latch=shift.Sedan.GetComponentInChildren<HoodLatch>(true);
                    Require(latch,"The sedan is missing its front reference.");
                    foreach(bool fender in new[]{false,true})
                    foreach(float side in new[]{-1f,1f})
                    {
                        Vector3 direction=Vector3.right*side;
                        var bounds=skin.bounds;
                        Vector3 mid=new Vector3(bounds.center.x,Mathf.Lerp(bounds.min.y,bounds.max.y,.50f),bounds.center.z);
                        if (fender)
                        {
                            mid.z=Mathf.Lerp(bounds.center.z,latch.transform.position.z,.60f);
                            mid.y=shift.Sedan.position.y+.83f;
                        }
                        Require(skin.Raycast(new Ray(mid+direction*(bounds.extents.x+1),-direction),out var hit,4f),
                            "Could not locate the painted "+(fender?"fender":"door")+" skin on side "+side);
                        Vector3 n=hit.normal.normalized;
                        Quaternion rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.forward,n),n);
                        Vector3 offset=rotation*player.RatchetTip.localPosition;
                        Vector3 outside=hit.point+n*.25f-offset;
                        yield return Set(new Vector3(outside.x,bench.position.y+1.6f,outside.z),rotation);
                        yield return Set(outside,rotation);
                        yield return Set(hit.point-n*.38f-offset,rotation);
                        float distance=Vector3.Dot(player.RatchetTip.position-hit.point,n);
                        Require(distance>=-.008f && distance<.055f,"The socket crossed the painted sedan panel on side "+side+"; clearance "+distance);
                        yield return Set(outside,rotation);
                        Require(Vector3.Distance(player.RatchetTip.position,hit.point+n*.25f)<.018f,
                            "The tool failed to recover after leaving the car body.");
                        yield return Set(new Vector3(outside.x,bench.position.y+1.6f,outside.z),rotation);
                    }
                }
                player.ResetTools();
                var lamp=player.LampSlot.GetComponentInChildren<WorkshopGrab>();
                Require(lamp,"The inspection lamp is missing from its pocket.");
                yield return Pose(d,rig,player.LampSlot.position,Quaternion.identity,false);
                yield return Pose(d,rig,player.LampSlot.position,Quaternion.identity,true);
                Require(lamp.Held,"Collision check could not take the inspection lamp.");
                Quaternion down=bench.rotation*Quaternion.Euler(90,0,0);
                IEnumerator Lamp(float y,float z) => Pose(d,rig,bench.TransformPoint(new Vector3(.79f,y,z))+
                    down*lamp.attachTransform.localPosition,down,true);
                yield return Lamp(.40f,-.76f);
                yield return Lamp(.29f,-.17f);
                Require(Vector3.Distance(lamp.transform.position,bench.TransformPoint(new Vector3(.79f,.29f,-.17f)))<.012f,
                    "The lamp did not clear the tabletop on its outside approach. Held "+lamp.Held+
                    ", local lamp "+bench.InverseTransformPoint(lamp.transform.position).ToString("F3")+
                    ", hand "+bench.InverseTransformPoint(player.RightHand.position).ToString("F3")+
                    ", slot "+bench.InverseTransformPoint(player.LampSlot.position).ToString("F3")+".");
                yield return Lamp(-.20f,-.17f);
                float lens=Top(lamp.transform.TransformPoint(0,0,.0835f));
                Require(lens>=-.004f && lens<.029f,"The inspection lamp lens crossed the tabletop. Lens height "+lens);
                yield return Lamp(.30f,-.17f);
                Require(Top(lamp.transform.position)>.25f,"The inspection lamp did not withdraw from the worktop.");
                // A moving holster/cart can put the socket a few millimeters into a panel before pickup.
                // Seed that bad contact, then move it only via Input System and XRI.
                player.ResetTools();
                Vector3 initial=bench.TransformPoint(new Vector3(.82f,0,-.17f));
                initial.y=tabletop.bounds.max.y+.038f;
                ratchet.Dock(shift.transform,shift.transform.InverseTransformPoint(initial),
                    Quaternion.Inverse(shift.transform.rotation)*bench.rotation);
                var palm=ratchet.attachTransform;
                yield return Pose(d,rig,palm.position,palm.rotation,false);
                yield return Pose(d,rig,palm.position,palm.rotation,true);
                Require(player.RatchetHeld,"The partially overlapping ratchet was not selected.");
                float beforePush=Top(player.RatchetTip.position);
                yield return Set(initial-Vector3.up*.30f,bench.rotation);
                Require(Top(player.RatchetTip.position)>=-.003f,"Starting overlap let the socket tunnel to the other face. Initial tip "+
                    beforePush.ToString("F4")+", final "+Top(player.RatchetTip.position).ToString("F4")+", root "+
                    bench.InverseTransformPoint(ratchet.transform.position).ToString("F3")+", normal "+player.RatchetTip.up.ToString("F3")+".");
                yield return Set(initial+Vector3.up*.18f,bench.rotation);
                Require(Top(player.RatchetTip.position)>.14f,"Starting overlap trapped a tool that the hand withdrew.");
                Debug.Log("Held tool collision checks passed: socket and shaft edge contact, fast sweep, underside, wrist arc, sedan doors and fenders, lamp lens, initial overlap, and free withdrawal.");
            }
            finally
            {
                player.ResetTools();
                player.ToggleGrab=toggle;
                if(d.added) InputSystem.RemoveDevice(d);
            }
        }

        static IEnumerator Pose(XRSimulatedController controller,Transform rig,Vector3 world,Quaternion rotation,bool grip)
        {
            var state=new XRSimulatedControllerState { isTracked=true,trackingState=3,devicePosition=rig.InverseTransformPoint(world),
                deviceRotation=Quaternion.Inverse(rig.rotation)*rotation,grip=grip ? 1 : 0 };
            InputSystem.QueueStateEvent(controller,state);
            float until=Time.realtimeSinceStartup+.045f;
            for(int frames=0;frames<3 || Time.realtimeSinceStartup<until;frames++) yield return null;
        }
    }
}
#endif
