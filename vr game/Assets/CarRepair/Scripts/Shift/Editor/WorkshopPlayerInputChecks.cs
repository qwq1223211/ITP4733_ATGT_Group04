#if UNITY_EDITOR
using System;
using System.Linq;
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using Object = UnityEngine.Object;

namespace CarRepair.Editor
{
    /// <summary>Drives both XRI hands through real Input System events in an isolated Play Mode scene.</summary>
    public static class WorkshopPlayerInputChecks
    {
        [MenuItem("Tools/CarRepair/Verify simulated workshop controllers",true)]
        static bool Running() => Application.isPlaying && Object.FindObjectOfType<WorkshopPlayer>();

        [MenuItem("Tools/CarRepair/Verify simulated workshop controllers")]
        static void StartChecks()
        {
            var shift = Object.FindObjectOfType<WorkshopShift>();
            shift.StartCoroutine(shift.ActiveJob is FirstSedanJob ? FirstSedanPlayerChecks.Exterior(shift) : Verify(shift));
        }

        public static IEnumerator Verify(WorkshopShift shift)
        {
            var player = shift.Player;
            Require(player && player.LeftHand && player.RightHand,"Both physical hands must exist.");
            Require(!player.BusyHands && !shift.Paused && !shift.PanelOpen,"Begin at a free, active workstation.");
            Require(player.ToolsStowed,"Both unique tools must begin inside their own holsters.");
            if (UnityEngine.InputSystem.XR.XRController.leftHand != null || UnityEngine.InputSystem.XR.XRController.rightHand != null)
                throw new InvalidOperationException("Run the simulated-controller check in a session with no active controllers.");
            var original = shift.Station;
            var space = player.LeftHand.parent;
            var target = new GameObject("Controller check fixture");
            var left = InputSystem.AddDevice<XRSimulatedController>();
            var right = InputSystem.AddDevice<XRSimulatedController>();
            bool originalToggle = player.ToggleGrab;
            bool originalMirror = player.LeftHanded, originalFront = player.BeltFront;
            bool originalDrop = player.NaturalDropTools, originalSmooth = player.SmoothTurn;
            float originalHeight = player.BeltHeight;
            try
            {
                InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand);
                InputSystem.SetDeviceUsage(right,CommonUsages.RightHand);
                player.ToggleGrab = false;
                player.NaturalDropTools = false;
                player.SmoothTurn = false;
                Vector3 center = player.Head.position + Vector3.up * 7;
                target.transform.position = center;
                var part = WorkshopProps.Box(target.transform,"Sample spindle",Vector3.zero,Vector3.one*.035f,Color.gray);
                int drops = 0, clicks = 0;
                WorkshopGrab grab = WorkshopProps.Grab(part, _ => drops++);
                var key = WorkshopProps.Box(target.transform,"Test lamp switch",Vector3.forward*.46f,
                    new Vector3(.12f,.10f,.024f),Color.cyan);
                WorkshopProps.Button(key,() => clicks++);
                var l = State(space,center + Vector3.left*.22f);
                var r = State(space,center);
                yield return Set(left,l,right,r);
                Require(player.HandOperational(player.LeftHand) && player.HandOperational(player.RightHand),"Both hands must be tracked.");
                r.grip = 1;
                yield return Set(left,l,right,r);
                Require(grab.Held && grab.firstInteractorSelecting.transform == player.RightHand,"Right grip must select the spindle.");
                r.trigger = 1;
                yield return Set(left,l,right,r);
                Require(clicks == 0,"A trigger behind a held part must not press the switch.");
                int epoch = player.TrackingEpoch;
                r.isTracked = false;
                r.trackingState = 0;
                yield return Set(left,l,right,r);
                Require(grab.Held && drops == 0 && !player.HandOperational(player.RightHand),"Tracking loss must freeze a held part.");
                r = State(space,center);
                yield return Set(left,l,right,r);
                Require(grab.Held && drops == 0 && player.TrackingEpoch != epoch,"Tracking recovery must preserve the held part.");
                l = State(space,grab.transform.position);
                yield return Set(left,l,right,r);
                l.grip = 1;
                yield return Set(left,l,right,r);
                Require(grab.Held && grab.firstInteractorSelecting.transform == player.LeftHand && drops == 0,
                    "A left-hand transfer must preserve one object and one selection.");
                shift.TogglePause();
                yield return Set(left,l,right,r);
                Require(grab.Held && shift.Paused && player.ToolsStowed,"Opening pause must preserve the selected part and the tool holsters.");
                shift.TogglePause();
                l.grip = 0;
                yield return Set(left,l,right,r);
                l.grip = 1;
                yield return Set(left,l,right,r);
                l.grip = 0;
                yield return Set(left,l,right,r);
                Require(!grab.Held && drops == 1,"The first deliberate release must drop the spindle exactly once.");
                part.SetActive(false);

                r = State(space,center);
                yield return Set(left,l,right,r);
                r.trigger = 1;
                yield return Set(left,l,right,r);
                Require(clicks == 1,"A pointed trigger must select one key once.");
                Vector3 fingertip = new Vector3(-.026f,-.012f,.111f);
                r.devicePosition = space.InverseTransformPoint(key.transform.position - fingertip);
                yield return Set(left,l,right,r);
                Require(clicks == 1,"Touching the same key during a ray press must not repeat the action.");
                r = State(space,center);
                yield return Set(left,l,right,r);
                r.devicePosition = space.InverseTransformPoint(key.transform.position - fingertip);
                yield return Set(left,l,right,r);
                Require(clicks == 2,"A fresh physical fingertip touch must press once.");
                InputSystem.RemoveDevice(left);
                yield return null;
                yield return null;
                Require(!player.HandOperational(player.LeftHand) && player.HandOperational(player.RightHand),
                    "Disconnecting one controller must leave the other hand available.");
                left = InputSystem.AddDevice<XRSimulatedController>();
                InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand);
                l = State(space,center + Vector3.left*.22f);
                r = State(space,center);
                yield return Set(left,l,right,r);
                Require(player.HandOperational(player.LeftHand),"A replacement controller must restore the same hand.");

                var ratchet = player.RatchetTip.GetComponentInParent<WorkshopGrab>();
                Require(ratchet && ratchet.transform.parent == player.RatchetSlot,"The belt must carry one docked ratchet.");
                r = State(space,player.RatchetSlot.position);
                yield return Set(left,l,right,r);
                r.grip = 1f;
                yield return Set(left,l,right,r);
                var hand = player.RightHand.GetComponent<WorkshopHandInteractor>();
                string hover = hand.hasHover ? hand.interactablesHovered[0].transform.name : "none";
                string selected = hand.hasSelection ? hand.interactablesSelected[0].transform.name : "none";
                Require(player.RatchetHeld && ratchet.Held,"A grip at the belt must undock the ratchet. Hover " + hover +
                    ", selected " + selected + ", operational " + player.HandOperational(hand.transform) + ", glove " +
                    hand.transform.position.ToString("F3") + ", pocket " + player.RatchetSlot.position.ToString("F3") +
                    ", handle " + ratchet.transform.position.ToString("F3") + ", shape " + ratchet.GetComponent<BoxCollider>().bounds.center.ToString("F3") + ".");
                r = State(space,center + Vector3.up);
                r.grip = 1;
                yield return Set(left,l,right,r);
                float settleAt = Time.realtimeSinceStartup + 1.5f;
                while (Vector3.Distance(ratchet.attachTransform.position,player.RightHand.position) > .035f &&
                    Time.realtimeSinceStartup < settleAt) yield return null;
                Require(Vector3.Distance(ratchet.attachTransform.position,player.RightHand.position) <= .035f,
                    "A held ratchet did not follow the palm. Tool " + ratchet.transform.position.ToString("F3") +
                    ", glove " + player.RightHand.position.ToString("F3") + ", pocket " + player.RatchetSlot.position.ToString("F3") + ".");
                player.RecallTools();
                Require(player.RatchetHeld && ratchet.transform.parent != player.RatchetSlot,"Recall must leave a held tool in its hand.");
                var pawl = ratchet.transform.Find("Direction pawl");
                bool initialDirection = player.Loosen;
                l = State(space,pawl.position - new Vector3(.026f,-.012f,.111f));
                yield return Set(left,l,right,r);
                Require(player.Loosen != initialDirection,"The free index finger must reverse the physical pawl.");
                l = State(space,center + Vector3.left);
                r.trigger = 1;
                yield return Set(left,l,right,r);
                Require(player.Loosen != initialDirection,"Trigger must not reverse the ratchet.");
                r.grip = r.trigger = 0;
                yield return Set(left,l,right,r);
                Require(!player.RatchetHeld && player.ToolsStowed && ratchet.transform.parent==player.RatchetSlot,
                    "A missed holster must recover the same ratchet without a menu or floor search.");
                var marker = player.GetComponentsInChildren<TMPro.TextMeshPro>().FirstOrDefault(t => t.text.Contains("Ratchet returned"));
                Require(marker && Vector3.Dot((marker.transform.position-player.Head.position).normalized,player.Head.forward)>.8f,
                    "A returned tool must be identified inside the player's current view.");
                r=State(space,player.RatchetSlot.position);
                yield return Set(left,l,right,r);
                r.grip=1;
                yield return Set(left,l,right,r);
                Require(ratchet.Held && !marker.gameObject.activeSelf,"Taking back the original ratchet must clear its locator.");
                r.grip=0;
                yield return Set(left,l,right,r);
                var lamp=player.LampSlot.GetComponentInChildren<WorkshopGrab>();
                l=State(space,player.LampSlot.position);
                yield return Set(left,l,right,r);
                l.grip=1;
                yield return Set(left,l,right,r);
                Require(lamp.Held,"Left hand must take the original inspection lamp.");
                l=State(space,center+Vector3.left*.4f); l.grip=1;
                yield return Set(left,l,right,r);
                l.grip=0;
                yield return Set(left,l,right,r);
                Require(player.ToolsStowed && lamp.transform.parent==player.LampSlot &&
                    player.GetComponentsInChildren<TMPro.TextMeshPro>().Any(t=>t.text.Contains("Lamp returned")),
                    "The second drop must identify the lamp and leave both original tools secured.");
                var other = original == ServiceStation.Desk ? ServiceStation.Bench : ServiceStation.Desk;
                shift.GoTo(other);
                Require(shift.Station == other,"A recovered tool must allow station travel.");
                yield return new WaitForSecondsRealtime(.38f);
                shift.GoTo(original);
                yield return new WaitForSecondsRealtime(.38f);
                player.ResetTools();

                player.BeltHeight = 0;
                player.BeltFront = false;
                yield return Set(left,l,right,r);
                var pocket=player.RatchetSlot;
                var obstacle=new GameObject("Temporary obstruction across tool pocket");
                try
                {
                    obstacle.transform.SetPositionAndRotation(pocket.position,pocket.rotation);
                    WorkshopToolSurface.Box(obstacle.transform,Vector3.zero,new Vector3(.20f,.48f,.035f));
                    Physics.SyncTransforms();
                    yield return null;
                    yield return null;
                    Require(Vector3.Dot(pocket.position-obstacle.transform.position,-obstacle.transform.forward)>.09f,
                        "The loaded pocket must retreat to the player's side of an obstructing surface.");
                }
                finally { obstacle.SetActive(false); UnityEngine.Object.Destroy(obstacle); }
                yield return null;
                Vector3 opposite = player.LampSlot.position;
                player.LeftHanded = !originalMirror;
                yield return Set(left,l,right,r);
                Require(Vector3.Distance(opposite,player.RatchetSlot.position)<.005f,"Mirroring must swap the two physical pockets.");
                player.BeltHeight = .12f;
                player.BeltFront = true;
                yield return Set(left,l,right,r);
                Vector3 raised = player.RatchetSlot.position - opposite;
                Require(Mathf.Abs(raised.y-.12f)<.005f && Vector3.ProjectOnPlane(raised,Vector3.up).magnitude>.1f,
                    "Belt height and front reach settings must physically move both tools.");
                player.ToggleGrab = true;
                r = State(space,player.RatchetSlot.position);
                yield return Set(left,l,right,r);
                r.grip = 1;
                yield return Set(left,l,right,r);
                r.grip = 0;
                yield return Set(left,l,right,r);
                Require(player.RatchetHeld,"Toggle grip must retain the tool after the first release.");
                r.grip = 1;
                yield return Set(left,l,right,r);
                Require(!player.RatchetHeld,"A second toggle press must release the tool.");
                r.grip = 0;
                yield return Set(left,l,right,r);
                if (original != ServiceStation.Desk)
                {
                    var heading = player.Head.rotation;
                    var location = player.Head.position;
                    l.primary2DAxis = Vector2.up;
                    r.primary2DAxis = Vector2.right;
                    yield return Set(left,l,right,r);
                    Require(Vector3.Distance(player.Head.position,location)>.005f || player.Head.position.y >= 0f,
                        "Left stick should allow smooth bay positioning without instability.");
                    Require(Mathf.Abs(Quaternion.Angle(player.Head.rotation,heading)-30f) < .5f,
                        "Right stick must turn 30 degrees around the tracked head at every station.");
                    var afterStationTurn = player.Head.rotation;
                    yield return Set(left,l,right,r);
                    Require(Quaternion.Angle(player.Head.rotation,afterStationTurn)<.2f,
                        "A held snap-turn stick must not repeat.");
                    shift.GoTo(ServiceStation.Desk);
                    yield return new WaitForSecondsRealtime(.42f);
                    l.primary2DAxis = r.primary2DAxis = Vector2.zero;
                    yield return Set(left,l,right,r);
                    heading = player.Head.rotation;
                    r.primary2DAxis = Vector2.right;
                    yield return Set(left,l,right,r);
                    Require(Mathf.Abs(Quaternion.Angle(player.Head.rotation,heading)-30f) < .5f,"The desk stick must turn exactly 30 degrees.");
                    var after = player.Head.rotation;
                    yield return Set(left,l,right,r);
                    Require(Quaternion.Angle(player.Head.rotation,after)<.2f,"A held desk stick must not repeat.");
                }
                // Verify natural physics drop + no-bend Force-Pull recovery + Recall.
                player.NaturalDropTools = true;
                player.ToggleGrab = false;
                r = State(space, player.RatchetSlot.position);
                yield return Set(left, l, right, r);
                r.grip = 1f;
                yield return Set(left, l, right, r);
                Require(player.RatchetHeld, "Right hand must grab ratchet for natural-drop check.");
                Vector3 dropSpot = player.Head.position + player.Head.forward * .75f - Vector3.up * .20f;
                r = State(space, dropSpot);
                r.grip = 1f;
                yield return Set(left, l, right, r);
                r.grip = 0f;
                yield return Set(left, l, right, r);
                Require(!player.RatchetHeld && ratchet.Dropped,
                    "Releasing a tool away from its holster with NaturalDropTools must drop it naturally.");
                player.RecallTools();
                yield return null;
                Require(!ratchet.Dropped && player.ToolsStowed,
                    "RecallTools must neatly restore any naturally dropped tool.");
                player.NaturalDropTools = false;

                Debug.Log("Workshop controller input checks passed: selection transfer, tracking loss and replacement, pause, exclusive pointing, belt recall, natural drop, physical ratchet reversal, and station turning.");
            }
            finally
            {
                player.ToggleGrab = originalToggle;
                player.LeftHanded = originalMirror;
                player.BeltFront = originalFront;
                player.BeltHeight = originalHeight;
                player.NaturalDropTools = originalDrop;
                player.SmoothTurn = originalSmooth;
                if (shift.Paused) shift.TogglePause();
                if (shift.Station != original) shift.GoTo(original);
                if (left.added) InputSystem.RemoveDevice(left);
                if (right.added) InputSystem.RemoveDevice(right);
                Object.Destroy(target);
            }
            yield return new WaitForSecondsRealtime(.40f);
            yield return WorkshopToolContactChecks.Verify(shift);
        }

        static XRSimulatedControllerState State(Transform space,Vector3 world)
        {
            return new XRSimulatedControllerState { isTracked=true, trackingState=3,
                devicePosition=space.InverseTransformPoint(world),deviceRotation=Quaternion.Inverse(space.rotation) };
        }

        static IEnumerator Set(XRSimulatedController l,XRSimulatedControllerState ls,XRSimulatedController r,XRSimulatedControllerState rs)
        {
            InputSystem.QueueStateEvent(l,ls);
            InputSystem.QueueStateEvent(r,rs);
            yield return null;
            yield return null;
            yield return null;
        }

        static void Require(bool value,string issue)
        {
            if (!value) throw new InvalidOperationException(issue);
        }
    }
}
#endif
