using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CarRepair
{
    /// <summary>
    /// Desktop preview rig. Without a headset the XR Origin never moves and exposes no
    /// tracked controllers, so this component walks the camera with WASD and drives two
    /// hand anchors with the mouse. The simulated XR controllers read their tracking and
    /// grip poses from these anchors, so the whole workshop can be played on a PC.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class WorkshopDesktopRig : MonoBehaviour
    {
        // The hand interactors are sampled by WorkshopPlayer (order -130), so this rig runs first.
        public const float EyeHeight = 1.55f;
        public const float WalkSpeed = 1.6f;
        public const float MouseSensitivity = .16f;
        public const float ReachRange = 1.9f;

        XROrigin rig;
        WorkshopPlayer player;
        Camera view;
        CharacterController body;
        Transform shoulder;
        Transform belt;
        readonly Transform[] hands = new Transform[2];
        readonly bool[] closed = new bool[2];
        Vector2 look;
        Vector3 facing = Vector3.forward;
        Vector3 feet;
        float walkSpeed;
        Transform poseTarget;
        Transform offset;
        int activeHand = -1;
        bool forcedAim;
        bool aimEnabled = true;
        readonly Vector3[] stagedDevice = new Vector3[2];

        public bool Active { get; private set; }
        public Transform Head => rig && rig.Camera ? rig.Camera.transform : null;
        public Transform LeftHand => hands[0];
        public Transform RightHand => hands[1];
        public bool HandClosed(int side) => closed[side];
        /// <summary>True while the selected hand is following the mouse cursor.</summary>
        public bool Aiming { get; private set; }
        /// <summary>The hand the cursor is steering, or -1 for none.</summary>
        public int ActiveHand => activeHand;

        // Automation hook: selects the hand that follows the cursor (0 left, 1 right, -1 none).
        public void AimWith(int side) { activeHand = side < 0 ? -1 : (side > 0 ? 1 : 0); forcedAim = side >= 0; }
        /// <summary>Turns the cursor reach on or off (the F1 key does the same).</summary>
        public void SetAiming(bool value)
        {
            aimEnabled = value;
            forcedAim = false;
            activeHand = value ? 1 : -1;
        }

        /// <summary>Where the staged device hands end up in the world (for automated checks).</summary>
        public Vector3 StagedHandWorld(int side) =>
            hands[side] && hands[side].parent ? hands[side].parent.TransformPoint(stagedDevice[side]) : Vector3.zero;

        /// <summary>Takes a device-space hand pose as the next staged pose.</summary>
        public void StageDevicePose(int side, Vector3 devicePosition) => stagedDevice[side] = devicePosition;
        public Vector3 WalkOrigin => feet + Vector3.up * EyeHeight;
        /// <summary>True once the desktop eye, belt and both hands exist.</summary>
        public bool Ready => Active && belt && hands[0] && hands[1] && Head;

        public void Setup(XROrigin origin, WorkshopPlayer owner)
        {
            rig = origin;
            player = owner;
            view = rig.Camera;
            // The tracked pose drivers would keep snapping the headset camera back to the
            // untracked zero pose, so the desktop camera is driven directly instead.
            foreach (var driver in rig.GetComponentsInChildren<UnityEngine.InputSystem.XR.TrackedPoseDriver>(true))
                driver.enabled = false;
            foreach (var controller in rig.GetComponentsInChildren<CharacterController>(true)) controller.enabled = false;
            body = rig.GetComponent<CharacterController>() ?? rig.gameObject.AddComponent<CharacterController>();
            body.enabled = false;
            body.radius = .22f;
            body.height = 1.75f;
            body.center = new Vector3(0, .875f, 0);
            body.skinWidth = .02f;
            body.stepOffset = .35f;
            feet = new Vector3(rig.transform.position.x, GroundLevel(rig.transform.position), rig.transform.position.z);
            body.transform.position = feet;
            // The walk applies to this node, which sits between the origin and the camera, so
            // the workshop's own scripted moves of the XR Origin still apply on top.
            offset = new GameObject("Desktop walk offset").transform;
            offset.SetParent(view.transform.parent, false);
            view.transform.SetParent(offset, false);
            offset.position = feet;
            SetLook(0f, 0f);
            // A rigid belt keeps the world axes tied to the eye yaw, independent of the
            // tracking space, so the hand offsets always mean the same thing.
            belt = new GameObject("Desktop belt").transform;
            belt.position = Head ? Head.position : rig.transform.position + Vector3.up * EyeHeight;
            belt.rotation = Quaternion.identity;
            for (int side = 0; side < 2; side++)
            {
                var anchor = new GameObject(side == 0 ? "Desktop left hand" : "Desktop right hand").transform;
                anchor.SetParent(belt, true);
                hands[side] = anchor;
            }
            Active = true;
            RestHands();
            Debug.Log("Keyboard test rig ready | eye=" + (Head ? Head.position : Vector3.zero) + " | left=" + (hands[0] ? hands[0].position.ToString() : "-") + " | right=" + (hands[1] ? hands[1].position.ToString() : "-"));
        }

        public void RestHands()
        {
            if (!Head) return;
            // The rest pose is applied straight to the device-space target, which also becomes
            // the first pose the simulated hands report.
            for (int side = 0; side < 2; side++)
            {
                if (!hands[side]) continue;
                hands[side].position = RestWorldPosition(side);
            }
        }

        static float GroundLevel(Vector3 point)
        {
            if (Physics.Raycast(new Vector3(point.x, point.y + 1.6f, point.z), Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return point.y;
        }

        void SetLook(float yaw, float pitch)
        {
            look = new Vector2(yaw, Mathf.Clamp(pitch, -85f, 85f));
            facing = Quaternion.Euler(0, look.x, 0) * Vector3.forward;
            if (Active) ApplyHeadPose();
        }

        // World yaw of the eye. The hand interactors read the controllers against the
        // tracking space around the XR Origin, so the pose is converted into that space.
        float localYaw => rig ? look.x : 0f;

        // The XR trackers keep writing the camera every frame, so the desktop eye height and
        // orientation are restored late, after the XR update has run. The eye sits in the
        // tracking space (Camera Offset), which is also the space the controllers report in.
        void ApplyHeadPose()
        {
            if (!view) return;
            view.transform.position = feet + Vector3.up * EyeHeight;
            view.transform.rotation = Quaternion.Euler(look.y, look.x, 0);
        }

        void LateUpdate()
        {
            ApplyHeadPose();
            FollowHead();
            // Hands are re-seated once the origin has reached the shop floor, because the very
            // first frames run before the workshop places the rig.
            if (Head && Head.position.y > .8f && !seated)
            {
                seated = true;
                RestHands();
            }
            // Hand and body moves only reach the physics world after a transform sync, and the
            // hand interactors pick targets from collider positions.
            if (rig) Physics.SyncTransforms();
        }

        bool seated;

        // The rig stays at the starting point; the eye and the hands carry the movement.
        void FollowHead()
        {
            if (belt) belt.position = Head ? Head.position : belt.position;
        }

        Vector3 HeadLocalInOrigin() => rig.transform.InverseTransformPoint(Head.position);

        public void Tick()
        {
            if (!Active || !Head) return;
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            Look(keyboard, mouse);
            Walk(keyboard);
            FollowHead();
            ReachHands(keyboard, mouse);
            SyncPose();
        }

        /// <summary>Stages the simulated eye pose in the tracking space used by the interactors.</summary>
        public void SyncPose()
        {
            SyncSimulatedPose();
        }

        // The hand interactors read the controllers against the tracking space around the XR
        // Origin, so the eye pose is converted once the origin has been placed.
        void SyncSimulatedPose()
        {
            if (!poseTarget || !Head) return;
            var space = poseTarget.parent;
            if (!space) return;
            poseTarget.SetPositionAndRotation(space.TransformPoint(Head.localPosition),
                Quaternion.Euler(look.y, look.x - space.eulerAngles.y, 0));
        }

        /// <summary>Where the hands hang while they are not reaching.</summary>
        Vector3 RestWorld(int side)
        {
            var head = Head;
            float sign = side == 0 ? -1f : 1f;
            return head.position + head.right * (sign * .16f) - Vector3.up * .18f + head.forward * .30f;
        }

        /// <summary>Eye height and eye yaw in the device space the hand interactors read.</summary>
        public Vector3 EyeLocal => Head && Head.parent ? Head.parent.InverseTransformPoint(Head.position) : Vector3.zero;
        public float EyeYaw => Head ? Head.eulerAngles.y : 0f;

        /// <summary>Device-space position of the hip rest pose for one hand.</summary>
        public Vector3 RestDevicePosition(int side) =>
            TrackSpace.InverseTransformPoint(RestWorldPosition(side));

        /// <summary>World position of a hand at rest: below the eye, ahead of it, to its own side.</summary>
        Vector3 RestWorldPosition(int side)
        {
            Vector3 eye = Head ? Head.position : (rig ? rig.transform.position + Vector3.up * EyeHeight : Vector3.up * EyeHeight);
            // Before the workshop places the rig the eye sits at floor level; the rest pose is
            // then taken from the intended eye height so the hands never start underground.
            if (eye.y < .8f) eye.y = EyeHeight;
            Vector3 forward = Quaternion.Euler(0, look.x, 0) * Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            return eye - Vector3.up * .18f + forward * .30f + right * (side == 0 ? -.16f : .16f);
        }

        /// <summary>Device-space pose of a world-space hand anchor.</summary>
        public Vector3 ToDevicePosition(Vector3 world) => TrackSpace ? TrackSpace.InverseTransformPoint(world) : world;
        public Quaternion ToDeviceRotation(Quaternion world) => TrackSpace ? Quaternion.Inverse(TrackSpace.rotation) * world : world;

        /// <summary>The space the hand devices report in: the camera offset, above the camera.</summary>
        public Transform TrackSpace
        {
            get
            {
                if (rig && rig.CameraFloorOffsetObject) return rig.CameraFloorOffsetObject.transform;
                if (rig && rig.Camera && rig.Camera.transform.parent) return rig.Camera.transform.parent;
                return rig ? rig.transform : transform;
            }
        }

        /// <summary>The device-space hand pose, resting at the hip unless the mouse is aiming it.</summary>
        public Vector3 HandDevicePosition(int side, Vector3 world, bool resting) =>
            resting ? RestDevicePosition(side) : ToDevicePosition(world);

        /// <summary>Moves a hand anchor to the device-space pose a script asks for.</summary>
        public void PlaceHand(int side, Vector3 devicePosition)
        {
            if (hands[side] && Head && Head.parent) hands[side].position = Head.parent.TransformPoint(devicePosition);
        }

        // The rest pose is only taken from a settled eye, so the hands never sink under the floor.
        bool EyeSettled => Head && Head.position.y > .8f;

        /// <summary>Marker transform whose local pose the simulated hands read each frame.</summary>
        public void TrackPose(Transform marker)
        {
            poseTarget = marker;
        }

        void Look(Keyboard keyboard, Mouse mouse)
        {
            float yaw = look.x, pitch = look.y;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                yaw += delta.x * MouseSensitivity;
                pitch -= delta.y * MouseSensitivity;
            }
            if (keyboard != null)
            {
                if (keyboard.qKey.isPressed) yaw -= 110f * Time.unscaledDeltaTime;
                if (keyboard.eKey.isPressed) yaw += 110f * Time.unscaledDeltaTime;
                if (keyboard.f1Key.wasPressedThisFrame) { yaw = Quaternion.LookRotation(facing, Vector3.up).eulerAngles.y; pitch = 0f; }
            }
            SetLook(yaw, pitch);
        }

        void Walk(Keyboard keyboard)
        {
            Vector2 axes = Vector2.zero;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed) axes.y += 1;
                if (keyboard.sKey.isPressed) axes.y -= 1;
                if (keyboard.dKey.isPressed) axes.x += 1;
                if (keyboard.aKey.isPressed) axes.x -= 1;
            }
            WalkAxes(axes, keyboard != null && keyboard.leftShiftKey.isPressed);
        }

        /// <summary>Moves the eye by a local walk axis (right, forward) at the given pace.</summary>
        public void WalkAxes(Vector2 axes, bool run = false)
        {
            if (axes.sqrMagnitude < .01f) { walkSpeed = 0f; return; }
            Vector3 direction = (Quaternion.Euler(0, look.x, 0) * new Vector3(axes.x, 0, axes.y)).normalized;
            float target = WalkSpeed * (run ? 1.9f : 1f);
            walkSpeed = Mathf.MoveTowards(walkSpeed, target, 9f * Time.unscaledDeltaTime);
            StepDirection(direction, walkSpeed * Mathf.Min(Time.unscaledDeltaTime, .05f));
        }

        /// <summary>Takes one collision-checked step, used by the keyboard walk and by checks.</summary>
        public void StepWalk(Vector2 axes, float meters) =>
            StepDirection((Quaternion.Euler(0, look.x, 0) * new Vector3(axes.x, 0, axes.y)).normalized, meters);

        void StepDirection(Vector3 direction, float meters)
        {
            if (direction.sqrMagnitude < 1e-6f || meters <= 0f) return;
            Vector3 move = Blocked(direction.normalized * meters);
            feet += new Vector3(move.x, 0f, move.z);
            if (view) view.transform.position = feet + Vector3.up * EyeHeight;
            if (offset) offset.position = feet;
            if (body) body.transform.position = feet;
            if (rig) rig.transform.position = feet;
        }

        readonly RaycastHit[] walkHits = new RaycastHit[16];

        // A body-height capsule sweep keeps the eye out of cars, benches and walls.
        Vector3 Blocked(Vector3 step)
        {
            if (step.sqrMagnitude < 1e-8f) return step;
            Vector3 lower = feet + Vector3.up * .35f;
            Vector3 upper = feet + Vector3.up * 1.5f;
            Vector3 direction = step.normalized;
            float length = step.magnitude;
            int count = Physics.CapsuleCastNonAlloc(lower, upper, .26f, direction, walkHits, length + .04f,
                ~WorkshopMenuStyle.Mask, QueryTriggerInteraction.Ignore);
            float allowed = length;
            for (int i = 0; i < count; i++)
            {
                var shape = walkHits[i].collider;
                if (!shape || shape.isTrigger) continue;
                if (shape.GetComponentInParent<CarRepair.WorkshopGrab>()) continue;
                if (shape.GetComponentInParent<CarRepair.WorkshopDesktopRig>()) continue;
                // Only faces pointing back at the walker stop the step.
                if (Vector3.Dot(shape.transform.up, Vector3.up) > .7f && walkHits[i].normal.y > .7f) continue;
                allowed = Mathf.Min(allowed, Mathf.Max(0f, walkHits[i].distance - .02f));
            }
            return direction * allowed;
        }

        // Keeps the cursor-driven palm inside a natural arm's reach from the eye.
        public Vector3 ClampReach(Vector3 eye, Vector3 palm)
        {
            Vector3 arm = palm - eye;
            if (arm.magnitude > ReachRange) arm = arm.normalized * ReachRange;
            return eye + arm;
        }

        // The right hand follows the mouse by default; 1 switches to the left, F1 rests it,
        // and U J / B N / Y H nudge the selected hand for fine alignment.
        void ReachHands(Keyboard keyboard, Mouse mouse)
        {
            if (keyboard == null || !Head) return;
            if (keyboard.digit1Key.wasPressedThisFrame) { activeHand = 0; aimEnabled = true; }
            if (keyboard.digit2Key.wasPressedThisFrame) { activeHand = 1; aimEnabled = true; }
            if (keyboard.f1Key.wasPressedThisFrame) { aimEnabled = false; activeHand = -1; }
            if (activeHand < 0 && aimEnabled) activeHand = 1;
            Aiming = (aimEnabled || forcedAim) && activeHand >= 0 && mouse != null;

            for (int side = 0; side < 2; side++)
            {
                var anchor = hands[side];
                if (!anchor) continue;
                bool driven = Aiming && side == activeHand;
                Vector3 wanted = driven && mouse != null ? CursorPalm(mouse) : RestWorldPosition(side);
                // Nudge keys shift the hand a little for fine alignment.
                wanted += Nudge(keyboard) * (driven ? 1f : (side == activeHand ? 1f : 0f));
                if (driven) wanted = ClampReach(Head.position, wanted);
                anchor.position = driven
                    ? Vector3.Lerp(anchor.position, wanted, 1f - Mathf.Exp(-30f * Time.unscaledDeltaTime))
                    : wanted;
                Vector3 aim = Head.position - anchor.position;
                anchor.rotation = aim.sqrMagnitude > .001f ? Quaternion.LookRotation(aim, Vector3.up) : Head.rotation;
            }
        }

        /// <summary>World point the palm should reach for, taken from under the cursor.</summary>
        Vector3 CursorPalm(Mouse mouse)
        {
            var ray = view.ScreenPointToRay(mouse.position.ReadValue());
            Vector3 point = ray.GetPoint(ReachRange);
            if (Physics.Raycast(ray, out var hit, ReachRange, ~WorkshopMenuStyle.Mask, QueryTriggerInteraction.Ignore)) point = hit.point;
            // The palm stops a finger-length short of the surface, measured from the eye so the
            // hand always reaches forwards rather than backwards.
            Vector3 fromEye = point - Head.position;
            if (fromEye.sqrMagnitude < 1e-6f) return Head.position + Head.forward * .3f;
            return point - fromEye.normalized * .11f;
        }

        // U J raise/lower, B N forward/back, Y H left/right, all relative to the eye.
        Vector3 Nudge(Keyboard keyboard)
        {
            Vector3 nudge = Vector3.zero;
            float step = .6f * Time.unscaledDeltaTime * (keyboard.leftCtrlKey.isPressed ? .25f : 1f);
            if (keyboard.uKey.isPressed) nudge += Vector3.up * step;
            if (keyboard.jKey.isPressed) nudge -= Vector3.up * step;
            if (keyboard.bKey.isPressed) nudge += facing * step;
            if (keyboard.nKey.isPressed) nudge -= facing * step;
            if (keyboard.hKey.isPressed) nudge += Head.right * step;
            if (keyboard.yKey.isPressed) nudge -= Head.right * step;
            return nudge;
        }

        public void Close(int side, bool value) => closed[side] = value;

        void OnGUI()
        {
            if (!Active || !view) return;
            float scale = Mathf.Max(1f, Screen.height / 900f);
            var card = new Rect(8, 8, 336 * scale, 128 * scale);
            GUI.color = new Color(0f, 0f, 0f, .6f);
            GUI.DrawTexture(card, Texture2D.whiteTexture);
            GUI.color = Color.white;
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(13f * scale), wordWrap = true };
            style.normal.textColor = Color.white;
            GUI.Label(new Rect(card.x + 8, card.y + 4, card.width - 16, card.height - 8),
                "Desktop test mode  \u00b7  WASD walk  Q/E or RMB look\n1 / 2 pick hand (right by default)  \u00b7  F1 rest the hand\nmouse aims the hand  \u00b7  LMB grip / trigger\nRMB trigger  SPACE trigger  X / C grip\nEsc pause  Shift run  U J B N Y H fine nudge", style);
            var cross = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(18f * scale), alignment = TextAnchor.MiddleCenter };
            cross.normal.textColor = new Color(1f, 1f, 1f, .8f);
            GUI.Label(new Rect(Screen.width * .5f - 12, Screen.height * .5f - 12, 24, 24), "+", cross);
        }
    }
}
