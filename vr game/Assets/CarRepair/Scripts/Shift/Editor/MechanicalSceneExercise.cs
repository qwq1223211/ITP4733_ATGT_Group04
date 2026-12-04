#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CarRepair.Editor
{
    /// <summary>Run on a fresh guided work order in a Play Mode scene without physical controllers.</summary>
    public static class MechanicalSceneExercise
    {
        public static string Result { get; private set; }

        public static IEnumerator Run(WorkshopShift shift,bool leftHood=false,bool leftRatchet=false) => Exercise(shift,false,leftHood,leftRatchet:leftRatchet);
        public static IEnumerator RunWheel(WorkshopShift shift) => Exercise(shift,false,wheel:true);
        public static IEnumerator RunCombined(WorkshopShift shift) => Exercise(shift,true);

        static IEnumerator Exercise(WorkshopShift shift,bool combined,bool leftHood=false,bool wheel=false,bool leftRatchet=false)
        {
            Result = "Running";
            var steps = new Stack<IEnumerator>();
            var session = new ControllerSession();
            steps.Push(wheel ? session.WheelLug(shift) : combined ? session.CombinedTicket(shift) : session.GuidedTicket(shift,leftHood,leftRatchet));
            try
            {
                while (steps.Count > 0)
                {
                    var current = steps.Peek();
                    bool next;
                    try { next = current.MoveNext(); }
                    catch (Exception ex)
                    {
                        Result = "Failed: " + ex.Message;
                        Debug.LogError("Mechanical scene exercise: " + Result);
                        yield break;
                    }
                    if (!next) { steps.Pop(); continue; }
                    if (current.Current is IEnumerator child) steps.Push(child);
                    else yield return current.Current;
                }
                Result = "Passed";
                Debug.Log("Mechanical scene exercise passed. Input System controllers completed the " +
                    (wheel ? "wheel lug removal and refit." : combined ? "combined oil and rattle challenge." : "installed air-cleaner mount case."));
            }
            finally { session.Dispose(); }
        }

        sealed class ControllerSession : IDisposable
        {
            WorkshopShift shift;
            Transform tracking, hand;
            XRSimulatedController device, leftDevice;
            XRSimulatedController workingDevice;
            Vector3 parked;
            Transform previousSocket;
            float maximumCoverReach;
            IEnumerator Connect(WorkshopShift live,bool useLeft)
            {
                shift=live;
                Require(XRController.rightHand == null && (!useLeft || XRController.leftHand == null),
                    "Detach physical controllers before the scene exercise.");
                device=InputSystem.AddDevice<XRSimulatedController>();
                workingDevice=device;
                InputSystem.SetDeviceUsage(device,UnityEngine.InputSystem.CommonUsages.RightHand);
                hand=live.Player.RightHand;
                tracking=hand.parent;
                parked=live.Player.Head.position+Vector3.up*.55f;
                if (useLeft)
                {
                    leftDevice=InputSystem.AddDevice<XRSimulatedController>();
                    InputSystem.SetDeviceUsage(leftDevice,UnityEngine.InputSystem.CommonUsages.LeftHand);
                    yield return Pose(parked+Vector3.left*.5f,Quaternion.identity,false,.18f,leftDevice);
                }
                float deadline=Time.realtimeSinceStartup+3f;
                do { yield return Pose(parked,Quaternion.identity,false); }
                while (!live.Player.HandOperational(hand) && Time.realtimeSinceStartup<deadline);
                Require(live.Player.HandOperational(hand),"Simulated controller did not become operational.");
            }
            public IEnumerator GuidedTicket(WorkshopShift live,bool leftHood,bool leftRatchet)
            {
                shift=live;
                Require(live && live.Station==ServiceStation.Hood,"The first driver complaint must start at the closed hood.");
                yield return Connect(live,true);
                var root=live.ActiveJob.transform;
                var latch=Find(root,"Release hood latch");
                var lip=Find(root,"Lift hood edge");
                var grip=Find(root,"Rock filter housing");
                var fixedFoot=Find(root,"Fixed mounting pad");
                var looseFoot=Find(root,"Loose mounting pad");
                var basePoint=Find(root,"Loose foot rest");
                var foot=Find(root,"Moving foot");
                Require(!lip.gameObject.activeInHierarchy && !grip.GetComponent<MechanicalGrip>().isActiveAndEnabled,"The shut hood exposes hidden service points.");
                WorkshopShiftSceneAudit.Render("arrival-at-hood.png",live.Player.Head.position,latch.position+Vector3.up*.08f,70);
                var sedan=(SedanMountJob)live.ActiveJob;
                Require(!sedan.HintAnchor && !root.GetComponentsInChildren<TMPro.TextMeshPro>().Any(t=>t.name=="Requested inspection hint"),
                    "An unprompted arrival must leave the inspection to the driver.");
                live.ShowHint();
                Require(!sedan.HintAnchor && sedan.HintTravel==Vector3.zero,"The first hint revealed an interaction point.");
                live.ShowHint();
                Require(sedan.HintAnchor==latch && sedan.HintTravel==Vector3.zero,"Second request should locate the latch without a gesture.");
                live.ShowHint();
                var cue=root.GetComponentsInChildren<TMPro.TextMeshPro>().Single(t=>t.text=="Find the hood release.");
                var openingHand=leftHood ? leftDevice : device;
                yield return Poke(latch,leftHood);
                Require(!cue.gameObject.activeInHierarchy && !live.transform.Find("Grip location").GetComponent<LineRenderer>().enabled,
                    "After unlatching, the text and ring must stop directing the hand to the old latch.");
                var start=lip.position;
                var q=Quaternion.LookRotation(Vector3.up,Vector3.right);
                yield return Pose(start,q,false,.115f,openingHand);
                yield return Pose(start,q,true,.115f,openingHand);
                yield return Pose(start+Vector3.up*.22f,q,true,.115f,openingHand);
                yield return Pose(start+Vector3.up*.22f,q,false,.65f,openingHand);
                Require(grip.GetComponent<MechanicalGrip>().isActiveAndEnabled,"Physical hood lift did not expose the installed housing.");
                yield return Poke(Find(root,"Approach fender surface"));
                yield return Pose(parked,q,false,.45f);
                var center=grip.position;
                var pivot=fixedFoot.position;
                foreach(float eyeHeight in new[]{1.20f,1.65f})
                {
                    var eye=live.Player.Head.position;
                    eye.y=eyeHeight;
                    foreach(var pad in new[]{fixedFoot,looseFoot})
                    {
                        Vector3 delta=pad.position-eye;
                        foreach(var panel in live.Sedan.GetComponentsInChildren<WorkshopToolSurface>())
                            if(panel.GetComponent<Collider>().Raycast(new Ray(eye,delta.normalized),out _,delta.magnitude-.005f))
                                throw new InvalidOperationException($"Sheet metal hides {pad.name} from eye height {eyeHeight:F2} m: {panel.transform.parent.name}");
                    }
                }
                WorkshopShiftSceneAudit.Render("engine-overhead.png",center+new Vector3(.12f,.99f,-.39f),center+Vector3.back*.05f,83);
                WorkshopShiftSceneAudit.Render("inspection-from-fender.png",live.Player.Head.position,center,58);
                yield return Pose(center,q,false);
                yield return Pose(center,q,true);
                yield return Pose(center+grip.right*.057f,q,true);
                WorkshopShiftSceneAudit.Render("raised-foot.png",foot.position+new Vector3(.34f,.23f,-.12f),Vector3.Lerp(pivot,foot.position,.57f),48);
                Require(Vector3.Distance(foot.position,basePoint.position)>.009f && Vector3.Distance(fixedFoot.position,pivot)<.001f,
                    "A loose foot should visibly lift while the sound side stays seated.");
                int beforeKnocks=sedan.Knocks;
                yield return Pose(center+grip.right*.057f,q,false,.2f);
                Require(sedan.Knocks==beforeKnocks+1 && Vector3.Distance(foot.position,basePoint.position)<.001f,
                    "A free-hand release must settle the raised foot with exactly one impact.");
                var brace=looseFoot.position;
                yield return Pose(brace,q,false,.13f,leftDevice);
                yield return Pose(brace,q,true,.13f,leftDevice);
                yield return Pose(center,q,true);
                yield return Pose(center+grip.right*.057f,q,true);
                Require(Vector3.Distance(foot.position,basePoint.position)<.002f && !IsVerified(),"Hand support should silence the fault without clearing it.");
                yield return Pose(center,q,true);
                yield return Pose(center,q,false);
                yield return Pose(brace,q,false,.13f,leftDevice);
                yield return Shake(grip);
                Require(!IsVerified(),"Unfastened foot passed the installed test.");
                live.ShowHint();
                live.ShowHint();
                Require(sedan.HintAnchor == live.Player.RatchetSlot && cue.text.Contains("ratchet"),
                    "A diagnosed moving foot must direct the player to their ratchet.");
                yield return WorkshopToolContactChecks.VerifyFenderPockets(live,device);
                if (leftRatchet)
                {
                    yield return Pose(parked,Quaternion.identity,false);
                    hand=live.Player.LeftHand;
                    workingDevice=leftDevice;
                }
                live.ShowHint();
                var tool=live.Player.RatchetTip.GetComponentInParent<WorkshopGrab>();
                yield return PickUp(tool);
                var socket=Find(root,"Loose mounting bolt");
                var guideRing = live.transform.Find("Grip location").GetComponent<LineRenderer>();
                Require(guideRing.enabled && Vector3.Distance(guideRing.GetPosition(0),socket.position) < .05f,
                    "While help is visible, picking up the ratchet must move its location ring from the belt to the bolt.");
                int epochAtPickup = live.Player.TrackingEpoch;
                live.ShowHint();
                Require(!sedan.RatchetSeated && !sedan.MountTight,"Taking the tool from the belt must not count as seating or tightening.");
                Require(live.Player.RatchetHeld && live.Player.TrackingEpoch == epochAtPickup,
                    "Requesting help while working must preserve the grip and current stroke.");
                Require(sedan.HintAnchor == socket && cue.text.Contains("socket"),
                    "With the ratchet in hand, help must locate the loose bolt and explain seating.");
                if (leftHood)
                {
                    // Keep the socket seated between detents on the second controller run.
                    yield return Tighten(socket,2,triggerGame:true);
                }
                else
                {
                    yield return Tighten(socket,1);
                    live.ShowHint();
                    Require(sedan.HintAnchor == socket && cue.text.Contains("trigger") && live.Player.RatchetHeld,
                        "After the first click, help should explain the trigger action.");
                    yield return Stow(tool);
                    yield return Shake(grip);
                    Require(!IsVerified(),"A partly tightened foot passed the installed test.");
                    yield return PickUp(tool);
                    yield return Tighten(socket,1);
                }
                live.ShowHint();
                Require(sedan.Verified && !sedan.ShakeConfirmed && live.Player.RatchetHeld, "Repair must finish while the tool is still held.");
                yield return Stow(tool);
                live.ShowHint();
                Require(!sedan.RatchetSeated && sedan.MountTight && sedan.Verified,"Releasing the tool must retain the completed repair.");
                Require(sedan.HintAnchor == grip && cue.text.Contains("repaired"), "Recheck must point at the housing and describe the expected result.");
                yield return Shake(grip);
                Require(IsVerified() && sedan.ShakeConfirmed,"The optional shake must confirm the already completed repair.");
            }

            public IEnumerator WheelLug(WorkshopShift live)
            {
                yield return Connect(live,true);
                var axle = Find(live.Bay,"Right rear axle");
                var wheel = Find(axle,"Original rear wheel").GetComponent<WorkshopGrab>();
                var tip = live.Player.RatchetTip;
                var tool = tip.GetComponentInParent<WorkshopGrab>();
                yield return PickUp(tool);
                var neutral = Quaternion.LookRotation(axle.up,axle.right);
                foreach (bool loosen in new[]{true,false})
                {
                    yield return Direction(tool,loosen);
                    for (int i = 1; i <= 4; ++i)
                    {
                        var socket = Find(axle,"Captive lug " + i);
                        var head = Find(socket,"Socket head");
                        var face = head.position + axle.right * .008f;
                        yield return DriveTool(tip,face + axle.right * .16f,neutral);
                        yield return DriveTool(tip,face,neutral);
                        Require(Vector3.Distance(tip.position,face) < .015f,"The socket could not seat on " + socket.name + " from the aisle.");
                        var cue=live.Player.GetComponentsInChildren<TMPro.TextMeshPro>().Single(t=>t.name=="Ratchet contact feedback");
                        Require(!loosen || cue.text=="Loosen","Missing loosen cue at " + socket.name);
                        if (i == 1 && loosen) WorkshopShiftSceneAudit.Render("wheel-lug-seated.png",live.Player.Head.position,head.position,56);
                        for (int swing=0; swing<8 && Mathf.Abs(head.localPosition.y - (loosen ? .026f : .012f)) > .00001f; ++swing)
                        {
                            yield return DriveTool(tip,head.position+axle.right*.008f,Quaternion.AngleAxis(loosen ? -14f : 14f,axle.right)*neutral);
                            yield return DriveTool(tip,head.position+axle.right*.008f,neutral);
                        }
                        Require(BoltStage(head)==(loosen?0:2),"Short wrist sweeps failed to finish both detents at " + socket.name);
                        Require(wheel.CanGrab() == (loosen && i == 4),"The wheel may only lift off with all four lugs loose.");
                        yield return DriveTool(tip,head.position+axle.right*.17f,neutral);
                        Require(Vector3.Distance(tip.position,head.position)>.12f,"The socket remained stuck on " + socket.name);
                    }
                }
                yield return Pose(hand.position,hand.rotation,false,.25f);
                Require(live.Player.ToolsStowed,"The wheel ratchet must return to its belt before travelling.");
            }

            public IEnumerator CombinedTicket(WorkshopShift live)
            {
                Require(live && live.ActiveJob is CoverJob && live.Station==ServiceStation.Hood,
                    "Start the returning sedan's combined order at the front of the car.");
                yield return Connect(live,true);
                var root=live.ActiveJob.transform;
                var latch=Find(root,"Bonnet latch");
                var seat=Find(root,"Cylinder head sealing face");
                var oil=Find(root,"Oil on valve cover seam");
                var old=Find(root,"Cracked valve cover").GetComponent<WorkshopGrab>();
                var spare=Find(root,"Replacement valve cover").GetComponent<WorkshopGrab>();
                var gasket=Find(root,"Fresh valve cover gasket").GetComponent<WorkshopGrab>();
                var carrier=Find(root,"Cover carrier");
                var lamp=Find(root,"Crack inspection tray");
                var cloth=Find(root,"Shop cloth").GetComponent<WorkshopGrab>();
                var tool=live.Player.RatchetTip.GetComponentInParent<WorkshopGrab>();
                var bolts=new Transform[4];
                for (int i=0;i<4;i++) bolts[i]=Find(root,"Captive cover bolt "+(i+1));

                yield return Poke(latch);
                Require(old.gameObject.activeInHierarchy && old.transform.parent==seat,"Open bonnet did not expose the cracked casting.");
                yield return OilCycle(root,cloth,seat,latch);
                Require(oil.gameObject.activeInHierarchy && !IsVerified(),"Old casting did not leak after a cleaned and timed idle.");
                yield return Poke(Find(root,"OIL SEAM surface"));
                yield return new WaitForSecondsRealtime(.40f);
                yield return TurnCoverBolts(tool,bolts,true);
                yield return MovePart(old,carrier);
                Require(old.transform.parent==carrier,"The loose original cover did not reach the cart.");
                yield return Travel(ServiceStation.Bench);
                yield return MovePart(old,lamp);
                Require(old.transform.parent==lamp,"The cracked casting did not reach the inspection lamp.");
                yield return MovePart(gasket,spare.transform);
                Require(gasket.transform.parent==spare.transform,"The new seal did not seat on the new casting.");
                for (int i=1;i<=3;i++) yield return Poke(Find(spare.transform,"Press gasket "+i));
                Require(Find(gasket.transform,"Gasket bead 3").localPosition.y<.03f &&
                    Find(gasket.transform,"Gasket bead 4").localPosition.y>.03f,"Gasket pads did not leave one lifted edge.");
                yield return MovePart(spare,carrier);
                yield return Travel(ServiceStation.Hood);
                yield return MovePart(spare,seat);
                Require(spare.transform.parent==seat,"Replacement casting did not seat on the engine.");
                yield return TurnCoverBolts(tool,bolts,false);
                yield return OilCycle(root,cloth,seat,latch);
                Require(oil.gameObject.activeInHierarchy && !IsVerified(),"A gasket with one raised edge incorrectly passed.");
                yield return TurnCoverBolts(tool,bolts,true);
                yield return MovePart(spare,carrier);
                yield return Poke(Find(spare.transform,"Press gasket 4"));
                Require(Find(gasket.transform,"Gasket bead 4").localPosition.y<.03f,"Fourth lip remained proud after rework.");
                yield return MovePart(spare,seat);
                yield return TurnCoverBolts(tool,bolts,false);
                yield return OilCycle(root,cloth,seat,latch);
                Require(!oil.gameObject.activeInHierarchy && !IsVerified(),"Dry seam alone should leave the filter repair open.");

                var filter=Find(root,"Rock filter housing");
                yield return Shake(filter);
                Require(!IsVerified(),"The dry cover cannot mask an uncorrected filter rattle.");
                var mount1=Find(root,"Bracket bolt 1");
                var mount2=Find(root,"Bracket bolt 2");
                var part=Find(root,"Original filter bracket").GetComponent<WorkshopGrab>();
                var tray=Find(root,"Original bracket tray");
                var vise=Find(root,"Straightening vise");
                var gauge=Find(root,"Twin-pin gauge");
                var originalSeat=Find(root,"Original filter bracket seat");

                yield return Poke(Find(root,"FILTER surface"));
                yield return new WaitForSecondsRealtime(.40f);
                yield return PickUp(tool);
                yield return Direction(tool,true);
                yield return Tighten(mount1);
                yield return Tighten(mount2);
                yield return Stow(tool);
                yield return MovePart(part,tray);
                yield return Travel(ServiceStation.Bench);
                yield return MovePart(part,vise);
                var lever=Find(root,"Pull handle");
                var start=lever.position;
                var rot=Quaternion.LookRotation(vise.right);
                yield return Pose(start,rot,false);
                yield return Pose(start,rot,true);
                yield return Pose(start-vise.forward*.22f,rot,true);
                yield return Pose(start-vise.forward*.22f,rot,false);
                yield return MovePart(part,gauge);
                yield return MovePart(part,tray);
                yield return Travel(ServiceStation.Hood);
                yield return MovePart(part,originalSeat);
                yield return PickUp(tool);
                yield return Direction(tool,false);
                yield return Tighten(mount1);
                yield return Tighten(mount2);
                yield return Stow(tool);
                yield return Shake(filter);
                Require(IsVerified(),"Both repairs passed individually but the combined ticket could not be delivered.");
                yield return Poke(Find(root,"OIL SEAM surface"));
                yield return new WaitForSecondsRealtime(.40f);
                yield return PickUp(tool);
                yield return Direction(tool,true);
                yield return Tighten(bolts[0],1);
                yield return Stow(tool);
                Require(!IsVerified() && !oil.gameObject.activeInHierarchy,
                    "Disturbing a verified cover fastener must revoke handover until a new leak test.");
                yield return PickUp(tool);
                yield return Direction(tool,false);
                yield return Tighten(bolts[0],1);
                yield return Stow(tool);
                yield return OilCycle(root,cloth,seat,latch);
                Require(IsVerified(),"Rechecking the cover should retain the untouched filter's verified result.");
                Debug.Log($"[Mechanical XRI] Maximum horizontal headset-to-palm reach at a captive cover bolt: {maximumCoverReach:F3} m.");
            }

            IEnumerator Travel(ServiceStation station)
            {
                yield return Pose(parked,Quaternion.identity,false);
                shift.GoTo(station);
                Require(shift.Station==station,"Station transfer to "+station+" was blocked.");
                yield return new WaitForSecondsRealtime(.38f);
                yield return Pose(parked,Quaternion.identity,false);
            }

            IEnumerator Direction(WorkshopGrab tool,bool loosen)
            {
                if (shift.Player.Loosen==loosen) yield break;
                // Work the pawl on the aisle side of the painted fender.
                var pose=tool.transform.position;
                pose.x=AisleX;
                yield return DriveTool(tool.transform,pose,tool.transform.rotation);
                pose.y=shift.Bay.position.y+1.05f;
                yield return DriveTool(tool.transform,pose,Quaternion.identity);
                var pawl=Find(tool.transform,"Direction pawl");
                yield return Poke(pawl,true);
                yield return Pose(parked+Vector3.left*.5f,Quaternion.identity,false,.115f,leftDevice);
                Require(shift.Player.Loosen==loosen,"Opposite-hand pawl touch failed to reverse the ratchet.");
            }

            IEnumerator TurnCoverBolts(WorkshopGrab tool,Transform[] bolts,bool loosen)
            {
                yield return Travel(ServiceStation.Hood);
                // Work each row from its own fender; the far row is beyond an adult's seated reach.
                for (int pass=0;pass<2;pass++)
                {
                    for (int row=0;row<2;row++)
                    {
                        if (row>0)
                        {
                            float oldSide=Mathf.Sign(shift.Player.Head.position.x-shift.Bay.position.x);
                            var key=shift.TravelKey;
                            bool visible=false;
                            foreach (var label in key.parent.GetComponentsInChildren<TMPro.TextMeshPro>())
                                if(label.text=="Other fender" && label.isActiveAndEnabled) visible=true;
                            Require(shift.ActiveJob.SuggestOtherFender && key.gameObject.activeInHierarchy &&
                                key.name=="Other fender" && visible && shift.ActiveJob.HintAnchor==key,
                                "Finishing the current row did not expose the other-fender cart key and its physical hint.");
                            yield return Poke(key);
                            yield return new WaitForSecondsRealtime(.40f);
                            Require(oldSide*(shift.Player.Head.position.x-shift.Bay.position.x)<-.55f,
                                "The other-fender station did not move the free-handed operator to the opposite row.");
                        }
                        yield return PickUp(tool);
                        yield return Direction(tool,loosen);
                        float side=Mathf.Sign(shift.Player.Head.position.x-shift.Bay.position.x);
                        foreach (var bolt in bolts)
                        {
                            if ((bolt.position.x-shift.Bay.position.x)*side<0f) continue;
                            if (pass>0 || row>0) Require(shift.ActiveJob.HintAnchor==bolt,
                                "The socket hint chose a different row or a bolt outside the current pass.");
                            yield return Tighten(bolt,1);
                        }
                        yield return Stow(tool);
                    }
                }
            }

            IEnumerator OilCycle(Transform root,WorkshopGrab cloth,Transform seat,Transform latch)
            {
                yield return PickUp(cloth);
                const float edge=-.226f;
                yield return Place(cloth.transform,seat.TransformPoint(new Vector3(edge,.045f,-.09f)),seat.rotation);
                yield return Place(cloth.transform,seat.TransformPoint(new Vector3(edge,.045f,.10f)),seat.rotation);
                yield return Pose(hand.position,hand.rotation,false);
                Require(!Find(root,"Oil on valve cover seam").gameObject.activeInHierarchy,"The cloth failed to wipe the seam.");
                yield return Poke(latch);
                yield return Travel(ServiceStation.Cabin);
                var ignition=Find(root,"Ignition key");
                yield return Poke(ignition);
                var ignitionDisplay=ignition.parent.GetComponentInChildren<TMPro.TextMeshPro>();
                Require(ignitionDisplay.text=="IDLING","The live ignition did not start the five-second engine run.");
                yield return new WaitForSeconds(5.12f);
                Require(ignitionDisplay.text.StartsWith("5 SEC",StringComparison.Ordinal),
                    "Five continuous seconds did not register on the car ignition.");
                yield return Poke(ignition);
                Require(ignitionDisplay.text=="IGNITION OFF","The ignition did not stop the engine.");
                yield return Travel(ServiceStation.Hood);
                yield return Poke(latch);
                yield return Poke(Find(root,"INSPECT SEAM surface"));
            }

            bool IsVerified()
            {
                // The board gates handover on the shift record. Read its actual state without bypassing it.
                var state = typeof(WorkshopShift).GetProperty("Run",System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                return ((ShiftRun)state.GetValue(shift)).Verified;
            }

            IEnumerator Poke(Transform surface,bool left=false)
            {
                var orientation = Quaternion.LookRotation(Vector3.down,Vector3.forward);
                var finger = new Vector3(left ? .026f : -.026f,-.012f,.111f);
                var target = left ? leftDevice : device;
                var point = surface.position;
                yield return Pose(point+Vector3.up*.22f-orientation*finger,orientation,false,.115f,target);
                yield return Pose(point-orientation*finger,orientation,false,.115f,target);
            }

            IEnumerator MovePart(WorkshopGrab part,Transform target)
            {
                yield return PickUp(part);
                yield return Place(part.transform,target.position,target.rotation);
                yield return Pose(hand.position,hand.rotation,false);
            }

            IEnumerator PickUp(WorkshopGrab piece)
            {
                // Keep an empty index fingertip clear of neighboring control pads until grip closes.
                var orientation = Quaternion.LookRotation(Vector3.up,Vector3.right);
                Collider shape = null;
                foreach (var registered in piece.colliders)
                    if (registered && registered.enabled && registered.gameObject.activeInHierarchy) { shape=registered; break; }
                Require(shape,"The XRI grab target has no active registered collider: "+piece.name+".");
                var p = shape.bounds.center;
                bool takingRatchet=shift.Player.RatchetTip.IsChildOf(piece.transform);
                if (takingRatchet)
                {
                    // Match the resting grip before closing the hand, so pickup never spins the head into the car.
                    p=piece.attachTransform.position;
                    orientation=piece.attachTransform.rotation;
                }
                yield return Pose(p,orientation,false);
                yield return Pose(p,orientation,true);
                if (!piece.Held)
                {
                    var candidates = new List<IXRInteractable>();
                    hand.GetComponent<XRBaseInteractor>().GetValidTargets(candidates);
                    throw new InvalidOperationException("Grip missed "+piece.name+" at "+p+
                        ". Actual palm "+hand.position+", target "+
                        (candidates.Count>0 ? candidates[0].transform.name : "none")+
                        ", expected grip center "+shape.bounds.center+".");
                }
                if(takingRatchet && shift.Station==ServiceStation.Hood)
                {
                    var tip=shift.Player.RatchetTip;
                    var direction=tip.rotation;
                    float side=Mathf.Sign(shift.Player.Head.position.x-shift.Bay.position.x);
                    var raised=tip.position+Vector3.up*.22f+Vector3.right*(side*.07f);
                    yield return DriveTool(tip,raised,direction);
                    CheckTool(piece.transform,raised,direction,"raising ratchet out of real hip pocket");
                }
            }

            IEnumerator Place(Transform held, Vector3 p, Quaternion q)
            {
                var gripRotation = Quaternion.Inverse(hand.rotation) * held.rotation;
                var gripOffset = Quaternion.Inverse(hand.rotation) * (held.position-hand.position);
                var handRotation = q * Quaternion.Inverse(gripRotation);
                yield return Pose(p-handRotation*gripOffset,handRotation,true,.22f);
            }

            IEnumerator Tighten(Transform socket,int steps=2,bool triggerGame=false)
            {
                var tip=shift.Player.RatchetTip;
                var head=Find(socket,"Socket head");
                Vector3 position=socket.position+socket.up*.019f;
                float laneHeight=Mathf.Max(shift.Bay.position.y+1.17f,position.y+.34f);
                Require(Mathf.Abs(shift.Player.Head.position.x-shift.Bay.position.x)>.55f,
                    "Pick a real fender stance before working "+socket.name+". Head "+shift.Player.Head.position);
                var approach=SocketFastener.HandleDirection(socket,shift.Bay.position,shift.Player.Head.position);
                float turn=shift.Player.Loosen ? -40f : 40f;
                var neutral=Quaternion.AngleAxis(-turn*.5f,socket.up)*
                    Quaternion.LookRotation(Vector3.Cross(approach,socket.up),socket.up);
                var raised=new Vector3(position.x,laneHeight,position.z);
                var lift=tip.position;
                if (!previousSocket)
                {
                    var heldOrientation=tip.rotation;
                    lift.x=AisleX;
                    yield return DriveTool(tip,lift,heldOrientation);
                    CheckTool(socket,lift,heldOrientation,"lateral withdrawal from holster into aisle");
                    lift.y=laneHeight;
                    yield return DriveTool(tip,lift,neutral);
                    CheckTool(socket,lift,neutral,"lift and turn in aisle");
                    lift.z=position.z;
                    yield return DriveTool(tip,lift,neutral);
                    CheckTool(socket,lift,neutral,"longitudinal approach alongside fender");
                }
                else
                {
                    lift.y=laneHeight;
                    yield return DriveTool(tip,lift,tip.rotation);
                }
                yield return DriveTool(tip,raised,neutral);
                CheckTool(socket,raised,neutral,"fender crossing");
                yield return DriveTool(tip,position,neutral);
                CheckTool(socket,position,neutral,"vertical seating");
                previousSocket=socket;
                if(triggerGame)
                {
                    var sedan=(SedanMountJob)shift.ActiveJob;
                    bool left=hand==shift.Player.LeftHand;
                    var glove=hand.Find(left ? "Left mechanic glove" : "Right mechanic glove");
                    var tool=tip.GetComponentInParent<WorkshopGrab>();
                    Require(tool.firstInteractorSelecting?.transform==hand,"The intended hand must hold the ratchet.");
                    var palmGrip=glove.TransformPoint(new Vector3(0,-.032f,.040f));
                    float gap=Vector3.Distance(palmGrip,tool.transform.Find("Rubber grip").position);
                    Require(gap<.003f && Vector3.Dot(glove.right,tool.transform.forward)*(left ? 1 : -1)>.99f,
                        "The rendered palm must stay on the stopped rubber handle.");
                    Debug.LogFormat("Ratchet grip | {0} | palm center gap {1:F2} mm",left ? "left" : "right",gap*1000f);
                    var eye=shift.Player.Head.position;
                    WorkshopShiftSceneAudit.Render("ratchet-in-hand.png",eye,tool.transform.position,38);
                    yield return Pose(hand.position,hand.rotation,true,.10f,trigger:true);
                    yield return Pose(hand.position,hand.rotation,true);
                    Require(BoltStage(head)==0 && !sedan.Verified,"An early release must allow a retry.");
                    for(int n=0;n<2;n++)
                    {
                        yield return Pose(hand.position,hand.rotation,true,.85f,trigger:true);
                        Require(!sedan.Verified,"Holding the trigger must wait for the release.");
                        yield return Pose(hand.position,hand.rotation,true);
                        Require(BoltStage(head)==n+1 && sedan.Verified==(n==1),"The final release must repair the mount immediately.");
                    }
                    WorkshopShiftSceneAudit.Render("mount-minigame-complete.png",shift.Player.Head.position,socket.position,57);
                    yield break;
                }
                for (int i=0;i<steps;i++)
                {
                    if (i>0) yield return DriveTool(tip,position,neutral);
                    int before=BoltStage(head);
                    if(socket.name=="Loose mounting bolt")
                    {
                        yield return DriveTool(tip,position,Quaternion.AngleAxis(turn*.35f,socket.up)*neutral);
                        Require(Find(shift.ActiveJob.transform,"Mount torque gauge").gameObject.activeInHierarchy,
                            "The seated tool must show the torque gauge at the repair foot.");
                        if (before == 0 && !shift.Player.Loosen)
                        {
                            var partialPose = head.localRotation;
                            int epoch = shift.Player.TrackingEpoch;
                            yield return Pose(hand.position,hand.rotation,true,help:true);
                            Require(shift.Player.RatchetHeld && shift.Player.TrackingEpoch == epoch &&
                                Quaternion.Angle(partialPose,head.localRotation) < 1f,
                                "Pressing A during a partial drive must preserve socket engagement and bolt rotation.");
                        }
                        var sedan = (SedanMountJob)shift.ActiveJob;
                        Require(sedan.RatchetSeated && !sedan.MountTight,"A partial drive must register engagement separately from a finished bolt.");
                        float heading=Quaternion.Angle(Quaternion.identity,head.localRotation);
                        Require(Mathf.Abs(heading-before*29f)>8f && Mathf.Abs(heading-before*29f)<28f,
                            "An incomplete working stroke must visibly turn the bolt before the detent.");
                    }
                    bool shortSweeps=socket.name=="Loose mounting bolt" && !shift.Player.Loosen;
                    var finish=Quaternion.AngleAxis(shortSweeps ? turn*.35f : turn,socket.up)*neutral;
                    if(shortSweeps)
                    {
                        // A seated player can use the same narrow wrist arc several times.
                        var partial=head.localRotation;
                        yield return DriveTool(tip,position,neutral);
                        Require(Quaternion.Angle(partial,head.localRotation)<1.0f,"Return travel undid the partial drive.");
                        yield return DriveTool(tip,position,finish);
                        yield return DriveTool(tip,position,neutral);
                    }
                    yield return DriveTool(tip,position,finish);
                    CheckTool(socket,position,finish,"wrist stroke");
                    int after=BoltStage(head);
                    if(socket.name=="Loose mounting bolt" && !shift.Player.Loosen)
                    {
                        Require(after==2 ? IsVerified() : Find(shift.ActiveJob.transform,"Mount torque gauge").gameObject.activeInHierarchy,
                            "Missing repair completion or torque gauge.");
                        WorkshopShiftSceneAudit.Render(after==2 ? "ratchet-fully-tight.png" : "ratchet-return-stroke.png",
                            shift.Player.Head.position,socket.position+socket.up*.035f,61);
                    }
                    float horizontalReach=Vector3.ProjectOnPlane(hand.position-shift.Player.Head.position,Vector3.up).magnitude;
                    if(socket.name.StartsWith("Captive cover bolt",StringComparison.Ordinal))
                        maximumCoverReach=Mathf.Max(maximumCoverReach,horizontalReach);
                    string observation=$"{socket.name} {before}->{after}; axis {Vector3.Dot(tip.up,socket.up):F2}; "+
                        $"tip {tip.position:F3}; bolt {socket.position:F3}; palm {hand.position:F3}; head {shift.Player.Head.position:F3}; "+
                        $"horizontal eye-to-palm reach {horizontalReach:F3}m.";
                    Require(horizontalReach<.84f,"The bolt required reaching across the far fender. "+observation);
                    Require(after==before+(shift.Player.Loosen ? -1 : 1),"Captive bolt did not take the measured stroke. "+observation);
                    Debug.Log("[Mechanical XRI] "+observation);
                }
            }

            float AisleX => shift.Bay.position.x+1.20f*Mathf.Sign(shift.Player.Head.position.x-shift.Bay.position.x);

            // This reads the physical bolt's two 7 mm detents and its rotating witness stripe.
            static int BoltStage(Transform head)
            {
                int stage=Mathf.RoundToInt(Quaternion.Angle(Quaternion.identity,head.localRotation)/29f);
                float seated=.012f+(2-stage)*.007f;
                Require(stage>=0 && stage<=2 && Mathf.Abs(head.localPosition.y-seated)<.001f,
                    "Painted witness and head height disagree on "+head.parent.name+".");
                return stage;
            }

            void CheckTool(Transform socket,Vector3 wanted,Quaternion rotation,string phase)
            {
                var tip=shift.Player.RatchetTip;
                float error=Vector3.Distance(tip.position,wanted);
                float angle=Quaternion.Angle(tip.rotation,rotation);
                if (error<.025f && angle<6f) return;
                var touching=new List<string>();
                foreach(var hit in Physics.OverlapCapsule(tip.position,tip.position+tip.right*.16f+tip.up*.04f,.05f,
                    ~0,QueryTriggerInteraction.Collide))
                    if (hit.GetComponent<WorkshopToolSurface>()) touching.Add(hit.transform.parent.name);
                var grab=tip.GetComponentInParent<WorkshopGrab>();
                var palm=grab.attachTransform;
                var interactor=grab.firstInteractorSelecting;
                var attach=interactor?.GetAttachTransform(grab);
                var actualGrip=grab.GetAttachTransform(interactor);
                var markerLocal=Quaternion.Inverse(palm.rotation)*(tip.position-palm.position);
                var markerRot=Quaternion.Inverse(palm.rotation)*tip.rotation;
                var expectedHandRotation=rotation*Quaternion.Inverse(markerRot);
                var expectedHand=wanted-expectedHandRotation*markerLocal;
                string attachState=attach ? $"{attach.name} @ {attach.position:F3}, "+
                    $"real tool attach {actualGrip.name} @ {actualGrip.position:F3}, "+
                    $"palm gap {Vector3.Distance(attach.position,actualGrip.position):F3}m / "+
                    $"{Quaternion.Angle(attach.rotation,actualGrip.rotation):F1} deg" : "no current selecting interactor";
                throw new InvalidOperationException($"{socket.name} {phase} stopped. Tip {tip.position:F3}, target {wanted:F3}, "+
                    $"error {error:F3}m / {angle:F1} deg, palm {hand.position:F3}, requested palm {expectedHand:F3}, "+
                    $"grip-to-socket offset {markerLocal:F3}, {attachState}; head {shift.Player.Head.position:F3}, "+
                    $"exterior x {AisleX:F2}, nearby tool surfaces [{string.Join(", ",touching)}].");
            }

            // XRI aligns the marked Palm grip with the tracked controller. These two points share one rigid tool.
            // An interrupted sweep may separate the hand from the tool, but cannot change their authored grip offset.
            IEnumerator DriveTool(Transform marker,Vector3 p,Quaternion q)
            {
                var palm=marker.GetComponentInParent<WorkshopGrab>().attachTransform;
                var gripRotation=Quaternion.Inverse(palm.rotation)*marker.rotation;
                var gripOffset=Quaternion.Inverse(palm.rotation)*(marker.position-palm.position);
                Vector3 start=marker.position;
                Quaternion orientation=marker.rotation;
                float duration=Mathf.Clamp(Vector3.Distance(start,p)*.32f+Quaternion.Angle(orientation,q)*.0012f,.07f,.24f);
                float elapsed=0f;
                do
                {
                    elapsed+=Time.unscaledDeltaTime;
                    float t=Mathf.Clamp01(elapsed/duration);
                    var rotation=Quaternion.Slerp(orientation,q,t)*Quaternion.Inverse(gripRotation);
                    SendPose(Vector3.Lerp(start,p,t)-rotation*gripOffset,rotation,true,workingDevice);
                    yield return null;
                } while (elapsed<duration);
                var end=q*Quaternion.Inverse(gripRotation);
                yield return Pose(p-end*gripOffset,end,true,.045f);
            }

            IEnumerator Stow(WorkshopGrab tool)
            {
                var tip=shift.Player.RatchetTip;
                var clear=tip.position;
                clear.y=Mathf.Max(shift.Bay.position.y+1.17f,clear.y+.34f);
                yield return DriveTool(tip,clear,tip.rotation);
                clear.x=AisleX;
                yield return DriveTool(tip,clear,tip.rotation);
                CheckTool(previousSocket,clear,tip.rotation,"withdrawal over fender");
                var slot=shift.Player.RatchetSlot;
                var pocketApproach=slot.position+Vector3.up*.22f+
                    Vector3.right*(Mathf.Sign(AisleX-shift.Bay.position.x)*.07f);
                var outside=pocketApproach;
                outside.x=AisleX;
                var stowed=slot.rotation*Quaternion.Euler(-74f,0,0);
                yield return DriveTool(tool.transform,outside,stowed);
                yield return DriveTool(tool.transform,pocketApproach,stowed);
                yield return DriveTool(tool.transform,slot.position,stowed);
                yield return Pose(hand.position,hand.rotation,false);
                Require(!shift.Player.BusyHands && tool.transform.parent==slot,"Ratchet failed to return to its belt pocket.");
                previousSocket=null;
            }

            IEnumerator Shake(Transform handle)
            {
                var center = handle.position;
                var orientation = Quaternion.LookRotation(Vector3.up,handle.right);
                yield return Pose(center,orientation,false);
                yield return Pose(center,orientation,true);
                Require(shift.Player.BusyHands,"Filter grip did not select.");
                yield return Pose(center+handle.right*.057f,orientation,true);
                yield return Pose(center,orientation,true);
                yield return Pose(center,orientation,false);
            }

            IEnumerator Pose(Vector3 p,Quaternion q,bool grip,float seconds=.115f,XRSimulatedController target=null,bool help=false,bool trigger=false)
            {
                // Queue tracked hardware state and allow normal Input System, XRI and physics updates to run.
                float until = Time.realtimeSinceStartup + seconds;
                int frames = 0;
                do
                {
                    SendPose(p,q,grip,target ?? workingDevice,help,trigger);
                    frames++;
                    yield return null;
                } while (frames<4 || Time.realtimeSinceStartup<until);
            }

            void SendPose(Vector3 p,Quaternion q,bool grip,XRSimulatedController target,bool help=false,bool trigger=false)
            {
                var state=new XRSimulatedControllerState {
                    isTracked=true,trackingState=(int)(InputTrackingState.Position | InputTrackingState.Rotation),
                    devicePosition=tracking.InverseTransformPoint(p),deviceRotation=Quaternion.Inverse(tracking.rotation)*q,
                    grip=grip?1:0,buttons=(ushort)(grip ? 1 << (int)ControllerButton.GripButton : 0)
                };
                state.trigger=trigger ? 1f : 0f;
                if (help) state.buttons |= (ushort)(1 << (int)ControllerButton.PrimaryButton);
                InputSystem.QueueStateEvent(target,state);
            }

            public void Dispose()
            {
                if (device!=null && device.added) InputSystem.RemoveDevice(device);
                if (leftDevice!=null && leftDevice.added) InputSystem.RemoveDevice(leftDevice);
            }
        }

        static Transform Find(Transform root,string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            throw new InvalidOperationException("Missing mechanical station object "+name);
        }

        static void Require(bool condition,string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
#endif
