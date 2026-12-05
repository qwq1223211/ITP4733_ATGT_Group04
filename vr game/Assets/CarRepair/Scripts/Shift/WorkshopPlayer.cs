using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Samples.StarterAssets;

namespace CarRepair
{
    [DefaultExecutionOrder(-130)]
    public sealed class WorkshopPlayer : MonoBehaviour
    {
        WorkshopShift shift;
        XROrigin rig;
        WorkshopHandInteractor left, right;
        WorkshopBelt belt;
        internal WorkshopRatchetFeedback SocketFeedback { get; private set; }
        Transform socketHead;
        int seatFrame=-10;
        internal Transform SeatedHead => !Suspended && !PanelOpen && Time.frameCount-seatFrame<=1 ? socketHead : null;
        internal void SeatRatchet(Transform head) { socketHead=head; seatFrame=Time.frameCount; }
        WorkshopJob surfaceJob;
        BoxCollider sedanFootprint;
        BoxCollider partsCartCounter;
        Collider workshopFloor;
        readonly RaycastHit[] walkHits=new RaycastHit[48];
        float walkSpeed;
        const float MinimumWalkStepSquared=1e-12f;
        Quaternion torso;
        Vector3 landing, facing;
        bool landed, alignedTrackedHead, focused = true, appPaused, headsetOff, snapReady;
        Coroutine transit;
        Material fade;
        GameObject curtain;
        Transform guide, guideLeft, guideRight;
        XRHMD headset;
        ButtonControl presence;
        readonly List<UnityEngine.XR.XRDisplaySubsystem> displays = new List<UnityEngine.XR.XRDisplaySubsystem>();
        bool displayFocused = true;
        WorkshopDesktopRig desktop;
        WorkshopDesktopInput desktopInput;
        bool desktopHandsArmed;

        public bool LeftHanded { get; set; }
        public bool ToggleGrab { get; set; }
        public float BeltHeight { get; set; }
        public bool BeltFront { get; set; }
        public bool Haptics { get; set; } = true;
        public Transform Head => rig && rig.Camera ? rig.Camera.transform : null;
        public Transform RatchetTip => belt ? belt.Tip : null;
        public Transform RatchetSlot => belt ? belt.RatchetSlot : null;
        public Transform LampSlot => belt ? belt.LampSlot : null;
        public bool RatchetHeld => belt && belt.RatchetHeld && shift && !shift.Paused && !shift.PanelOpen;
        internal bool RatchetTrigger => belt && belt.TriggerHeld;
        internal Transform RatchetLever => belt ? belt.Lever : null;
        public bool Loosen => belt && belt.Loosen;
        public bool ToolsStowed => belt && belt.Stowed;
        public bool BusyHands => (left && left.HoldsPart) || (right && right.HoldsPart);
        public int TrackingEpoch { get; private set; }
        public Transform LeftHand => left ? left.transform : null;
        public Transform RightHand => right ? right.transform : null;
        public WorkshopHandInteractor RatchetHand => belt ? belt.RatchetHand : null;
        public void SetFirstSedanTools(bool enabled) { if (belt) belt.SetFirstSedanTools(enabled); }
        public void PlaceFirstRatchet(Transform tray) { if (belt) belt.PlaceFirstRatchet(tray); }
        internal bool Suspended => !displayFocused || appPaused || (!focused && !desktop) || headsetOff || transit != null;
        internal bool PanelOpen => shift.PanelOpen || shift.Paused;
        internal bool MenuVisible => shift.MenuVisible;
        internal bool ServicingFirstSedan => shift.ActiveJob is FirstSedanJob;
        internal bool ViewingStation => alignedTrackedHead && !Suspended && headset != null &&
            headset.isTracked.isPressed && (headset.trackingState.ReadValue() & 3) == 3;

        public void Initialize(WorkshopShift owner)
        {
            shift = owner;
            WorkshopToolSurface.Stationary(owner);
            sedanFootprint=owner.Sedan.GetComponent<BoxCollider>();
            var counter=owner.Cart.Find("Counter");
            if(counter) partsCartCounter=counter.GetComponent<BoxCollider>();
            foreach (var box in owner.Cart.root.GetComponentsInChildren<BoxCollider>())
                if (box.name=="Floor_Main") { workshopFloor=box; break; }
            rig = FindObjectOfType<XROrigin>();
            if (!rig || !rig.Camera) { Debug.LogError("Workshop player needs the scene XR Origin and its camera."); return; }
            var locomotion = rig.transform.Find("Locomotion");
            if (locomotion) locomotion.gameObject.SetActive(false);
            var cc = rig.GetComponent<CharacterController>();
            if (cc) cc.enabled = false;
            foreach (var manager in rig.GetComponentsInChildren<ControllerInputActionManager>(true)) manager.enabled = false;
            foreach (var other in rig.GetComponentsInChildren<XRBaseInteractor>(true))
            {
                if (other is NearFarInteractor pointer)
                {
                    pointer.interactionLayers = 0;
                    pointer.enableNearCasting = false;
                    pointer.enableUIInteraction = false;
                    var visual = pointer.transform.Find("LineVisual");
                    if (visual) visual.gameObject.SetActive(false);
                }
                else other.enabled = false;
            }
            var space = rig.CameraFloorOffsetObject.transform;
            left = MakeHand(space,"Left Controller",true);
            right = MakeHand(space,"Right Controller",false);
            belt = WorkshopProps.Node(transform,"Tool holsters",Vector3.zero).AddComponent<WorkshopBelt>();
            belt.Setup(this);
            SocketFeedback=gameObject.AddComponent<WorkshopRatchetFeedback>();
            CreateCurtain();
            SubsystemManager.GetInstances(displays);
            foreach (var display in displays) display.displayFocusChanged += DisplayFocus;
            SetupDesktopPreview();
        }

        // Without a headset the rig supplies no eye pose and no controllers. A desktop
        // rig walks the camera with the keyboard and simulated controllers feed the same
        // hands, so the workshop can be tested on a plain PC.
        void SetupDesktopPreview()
        {
            if (UnityEngine.XR.XRSettings.isDeviceActive || headset != null) return;
            desktop = gameObject.AddComponent<WorkshopDesktopRig>();
            desktop.Setup(rig,this);
            desktopInput = gameObject.AddComponent<WorkshopDesktopInput>();
            desktopInput.Setup(desktop);
            headset = InputSystem.GetDevice<XRHMD>();
            // The workshop pauses on focus loss; a desktop session runs unpaused regardless.
            Time.timeScale = 1f;
            focused = true;
        }

        WorkshopHandInteractor MakeHand(Transform space,string controllerName,bool isLeft)
        {
            var source = space.Find(controllerName);
            if (!source) { Debug.LogError("Workshop player requires " + controllerName + " inside the XR Origin."); return null; }
            foreach (var child in source.GetComponentsInChildren<Transform>(true))
                if (child.name == controllerName + " Visual" || child.name == "Poke Point Affordances" || child.name == "Teleport Interactor")
                    child.gameObject.SetActive(false);
            var hand = WorkshopProps.Node(space,isLeft ? "Left workshop hand" : "Right workshop hand",Vector3.zero)
                .AddComponent<WorkshopHandInteractor>();
            hand.Setup(this,source,isLeft,source.GetComponentInChildren<NearFarInteractor>(true));
            return hand;
        }

        void CreateCurtain()
        {
            curtain = GameObject.CreatePrimitive(PrimitiveType.Quad);
            curtain.name = "Station transition fade";
            var collider = curtain.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            curtain.transform.SetParent(Head,false);
            float z = Mathf.Max(.22f,rig.Camera.nearClipPlane + .06f);
            curtain.transform.localPosition = Vector3.forward * z;
            curtain.transform.localScale = Vector3.one * Mathf.Max(2f,9f*z);
            fade = new Material(Shader.Find("UI/Default"));
            fade.renderQueue = 3995;
            var renderer = curtain.GetComponent<Renderer>();
            renderer.sharedMaterial = fade;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            curtain.SetActive(false);
        }

        public void Travel(Vector3 floorPoint,Vector3 horizontalForward) =>
            Travel(floorPoint,horizontalForward,null);

        internal void Travel(Vector3 floorPoint,Vector3 horizontalForward,System.Action onAligned)
        {
            if (!Head) return;
            landing = floorPoint;
            facing = Vector3.ProjectOnPlane(horizontalForward,Vector3.up).normalized;
            if (facing.sqrMagnitude < .001f) facing = Vector3.forward;
            if (transit != null) StopCoroutine(transit);
            GateInputs();
            if (!landed)
            {
                landed = true;
                Align();
                onAligned?.Invoke();
            }
            else transit = StartCoroutine(Transition(onAligned));
        }

        IEnumerator Transition(System.Action onAligned)
        {
            curtain.SetActive(true);
            for (float t = 0; t < .10f; t += Time.unscaledDeltaTime)
            {
                fade.color = new Color(0,0,0,Mathf.Clamp01(t/.10f));
                yield return null;
            }
            fade.color = Color.black;
            Align();
            onAligned?.Invoke();
            yield return null;
            for (float t = 0; t < .14f; t += Time.unscaledDeltaTime)
            {
                fade.color = new Color(0,0,0,1f-Mathf.Clamp01(t/.14f));
                yield return null;
            }
            curtain.SetActive(false);
            transit = null;
            GateInputs();
        }

        void Align()
        {
            // Rotate around the head and keep physical eye height, including in a chair.
            float physicalHeight = rig.CameraInOriginSpaceHeight;
            // Before a floor-tracked pose arrives, keep the desktop preview at eye level.
            // Moving the origin leaves the camera offset at its authored zero.
            bool hasHeadPose = headset != null && headset.isTracked.isPressed &&
                (headset.trackingState.ReadValue() & 3) == 3;
            if (!hasHeadPose && physicalHeight < .05f) physicalHeight = rig.CameraYOffset;
            if (Vector3.ProjectOnPlane(Head.forward,Vector3.up).sqrMagnitude > .0001f)
                rig.MatchOriginUpCameraForward(Vector3.up,facing);
            rig.MoveCameraToWorldLocation(landing + Vector3.up * physicalHeight);
            if (!hasHeadPose && !UnityEngine.XR.XRSettings.isDeviceActive)
            {
                // The desktop camera has no player to look down at the grille. Tracked eyes keep their own pitch.
                var sedan=shift.ActiveJob as SedanMountJob;
                Vector3 look=facing;
                if (shift.Station==ServiceStation.Hood && sedan && !sedan.Opened && sedan.HoodTarget)
                    look=sedan.HoodTarget.position+facing*.29f+Vector3.up*.08f-Head.position;
                Head.rotation=Quaternion.LookRotation(look,Vector3.up);
            }
            torso = Quaternion.LookRotation(facing,Vector3.up);
            if (belt) belt.Follow(Head,landing.y,torso);
        }

        void Update()
        {
            if (!shift || !left || !right) return;
            if (surfaceJob!=shift.ActiveJob)
            {
                surfaceJob=shift.ActiveJob;
                WorkshopToolSurface.Fleet(shift);
            }
            FollowDesktopWalk();
            CheckPresence();
            bool trackedHead = headset != null && headset.isTracked.isPressed &&
                (headset.trackingState.ReadValue() & 3) == 3;
            if (landed && !alignedTrackedHead && trackedHead)
            {
                alignedTrackedHead = true;
                Align();
                GateInputs();
            }
            // Desktop hands start exposed before their first simulated pose arrives. Reopen
            // the hands once so the player does not have to release and press again.
            if (desktop != null && desktopInput != null && !desktopHandsArmed && desktopInput.HeadTracking)
            {
                desktopHandsArmed = true;
                GateInputs();
            }
            belt.Follow(Head,landing.y,torso);
            // World-space menu keys also move when the pause menu freezes FixedUpdate.
            Physics.SyncTransforms();
            left.Sample();
            right.Sample();
            if (Suspended) { walkSpeed=0; return; }
            if (left.MenuPressed || (Keyboard.current?.escapeKey.wasPressedThisFrame ?? false))
            { shift.TogglePause(); return; }
            if(MenuVisible && Mouse.current!=null)
            {
                var mouseRay=Head.GetComponent<Camera>().ScreenPointToRay(Mouse.current.position.ReadValue());
                if(WorkshopMenuStyle.Pick(mouseRay,out var button,out _))
                {
                    button.PointAt(Mouse.current.leftButton.isPressed);
                    if(Mouse.current.leftButton.wasPressedThisFrame) { button.Pressed?.Invoke(); return; }
                }
            }
            if (left.PanelPressed || right.PanelPressed)
            {
                if (!shift.CloseInspect()) shift.ToggleMenu();
                return;
            }
            if (left.HelpPressed || right.HelpPressed)
            {
                if (right.HelpPressed && shift.View==WorkshopShift.Page.Receipt) { shift.ReplayReceipt(); return; }
                shift.ShowHint();
                (left.HelpPressed ? left : right).ShowButtonHint();
                return;
            }
            Vector2 axes = right.Stick;
            bool aroundSedan=shift.ActiveJob is FirstSedanJob &&
                shift.Station==ServiceStation.Hood && shift.View==WorkshopShift.Page.Work;
            if (aroundSedan && left.Tracked && !left.Gated && !PanelOpen)
                WalkAroundCar(left.Stick);
            else walkSpeed=0;
            if (!right.Tracked || right.Gated || (!aroundSedan && shift.Station!=ServiceStation.Desk) || PanelOpen)
            { snapReady=false; return; }
            if (axes.sqrMagnitude < .09f) snapReady = true;
            if (!snapReady || Mathf.Abs(axes.x) < .73f || Mathf.Abs(axes.y) > .48f) return;
            snapReady = false;
            float turn = 30f * Mathf.Sign(axes.x);
            rig.RotateAroundCameraUsingOriginUp(turn);
            torso = Quaternion.AngleAxis(turn,Vector3.up) * torso;
        }

        void WalkAroundCar(Vector2 stick)
        {
            const float deadZone=.18f;
            float strength=Mathf.Min(stick.magnitude,1f);
            if (strength<=deadZone) { walkSpeed=0; return; }
            var forward=Vector3.ProjectOnPlane(Head.forward,Vector3.up);
            forward=forward.sqrMagnitude<.04f ? torso*Vector3.forward : forward.normalized;
            Vector3 side=Vector3.Cross(Vector3.up,forward);
            Vector2 axis=stick.normalized;
            float dt=Mathf.Min(.05f,Time.unscaledDeltaTime);
            float targetSpeed=1.15f*Mathf.Pow(Mathf.InverseLerp(deadZone,1f,strength),1.45f);
            // Ramp into locomotion, but respond immediately to easing or releasing the stick.
            walkSpeed=Mathf.Min(targetSpeed,walkSpeed+7.5f*dt);
            Vector3 step=(forward*axis.y+side*axis.x)*walkSpeed*dt;
            Vector3 eye=Head.position;
            Vector3 displacement=AllowedWalk(eye,step);
            if (displacement.sqrMagnitude<MinimumWalkStepSquared) return;
            rig.MoveCameraToWorldLocation(eye+displacement);
            landing+=displacement;
            torso=Quaternion.LookRotation(forward,Vector3.up);
        }

        // The sweep starts underneath the tracked head, so seated and room-scale players
        // have the same physical clearance. Tangential travel remains possible at a fender.
        Vector3 AllowedWalk(Vector3 eye,Vector3 step)
        {
            const float radius=.16f, skin=.008f;
            if (workshopFloor)
            {
                var room=workshopFloor.bounds;
                step.x=Mathf.Clamp(step.x,Mathf.Min(0,room.min.x+radius-eye.x),Mathf.Max(0,room.max.x-radius-eye.x));
                step.z=Mathf.Clamp(step.z,Mathf.Min(0,room.min.z+radius-eye.z),Mathf.Max(0,room.max.z-radius-eye.z));
            }
            var lower=new Vector3(eye.x,landing.y+.37f,eye.z);
            var upper=new Vector3(eye.x,Mathf.Max(lower.y,eye.y-.10f),eye.z);
            var moved=Vector3.zero;
            for (int pass=0;pass<2 && step.sqrMagnitude>MinimumWalkStepSquared;pass++)
            {
                var first=shift.ActiveJob as FirstSedanJob;
                var feet=lower+moved;
                var head=upper+moved;
                if(first) step=first.AllowWalkEscape(feet,head,radius,step);
                if(step.sqrMagnitude<=MinimumWalkStepSquared) break;
                // The tracked head can enter the solid countertop between stick steps.
                // Reject deeper input and let the sweeps continue against every other shape.
                var cartExit=Vector3.zero;
                bool overlapsCounter=first && TryWalkEscape(partsCartCounter,feet,head,radius,out cartExit);
                if(overlapsCounter && Vector3.Dot(step,cartExit)<-.000001f) break;
                float length=step.magnitude;
                Vector3 direction=step/length;
                float allowed=length;
                Vector3 normal=Vector3.zero;
                void Sweep(int layers,QueryTriggerInteraction triggerMode,bool doorsOnly)
                {
                    int count=Physics.CapsuleCastNonAlloc(lower+moved,upper+moved,radius,direction,walkHits,length+skin,
                        layers,triggerMode);
                    for (int i=0;i<count;i++)
                    {
                        var hit=walkHits[i];
                        var shape=hit.collider;
                        if (!shape || shape.transform.IsChildOf(rig.transform) || shape.transform.IsChildOf(shift.transform)) continue;
                        if (doorsOnly && !first.IsDoorWalkProxy(shape)) continue;
                        if(overlapsCounter && shape==partsCartCounter) continue;
                        // A real sidestep or a moving door can put the tracked capsule inside a
                        // proxy. The escape constraint above handles this contact, not the cast.
                        if(first && (doorsOnly || shape==first.ChassisWalkProxy) &&
                            TryWalkEscape((BoxCollider)shape,feet,head,radius,out _)) continue;
                        if (shape.attachedRigidbody && shape.attachedRigidbody.TryGetComponent<WorkshopGrab>(out _)) continue;
                        var horizontal=Vector3.ProjectOnPlane(hit.normal,Vector3.up).normalized;
                        if (horizontal.sqrMagnitude<.01f || Vector3.Dot(horizontal,direction)>-.001f) continue;
                        float safeDistance=Mathf.Max(0,hit.distance-skin);
                        if (safeDistance>=allowed) continue;
                        allowed=safeDistance;
                        normal=horizontal;
                    }
                }
                // Detailed wash/tool meshes must not trap walking; the chassis and
                // swinging door proxies define player clearance independently.
                Sweep(first ? ~WorkshopToolSurface.Mask : Physics.AllLayers,QueryTriggerInteraction.Ignore,false);
                if(first) Sweep(1<<WorkshopToolSurface.Layer,QueryTriggerInteraction.Collide,true);
                moved+=direction*allowed;
                if (normal==Vector3.zero) break;
                step=Vector3.ProjectOnPlane(direction*(length-allowed),normal);
            }
            return moved;
        }

        // The chassis and hinged door proxies are upright boxes. Limit only horizontal
        // input into an existing overlap: no forced displacement of the tracked camera.
        internal static bool TryWalkEscape(BoxCollider shape,Vector3 lower,Vector3 upper,float radius,out Vector3 exit)
        {
            exit=Vector3.zero;
            if(!shape || !shape.enabled || !shape.gameObject.activeInHierarchy) return false;
            var bounds=shape.bounds;
            float verticalGap=Mathf.Max(lower.y-bounds.max.y,bounds.min.y-upper.y,0);
            if(verticalGap>=radius) return false;
            var basis=shape.transform;
            var offset=lower-basis.TransformPoint(shape.center);
            var scale=basis.lossyScale;
            var half=shape.size*.5f;
            float x=Vector3.Dot(offset,basis.right), z=Vector3.Dot(offset,basis.forward);
            float width=Mathf.Abs(half.x*scale.x), length=Mathf.Abs(half.z*scale.z);
            float dx=x-Mathf.Clamp(x,-width,width), dz=z-Mathf.Clamp(z,-length,length);
            float separation=dx*dx+dz*dz+verticalGap*verticalGap;
            if(separation>=radius*radius) return false;
            if(dx*dx+dz*dz>1e-8f)
                exit=(basis.right*dx+basis.forward*dz).normalized;
            else
                exit=width-Mathf.Abs(x)<=length-Mathf.Abs(z) ? basis.right*Mathf.Sign(x) : basis.forward*Mathf.Sign(z);
            return true;
        }

        // The eye follows the desktop camera, so the room-scale landing point follows it too.
        void FollowDesktopWalk()
        {
            if (!desktop) return;
            desktop.Tick();
            landing = new Vector3(Head.position.x, landing.y, Head.position.z);
            // The torso follows the view, which the belt and the walk sweeps rely on.
            torso = Quaternion.LookRotation(Vector3.ProjectOnPlane(Head.forward, Vector3.up).normalized, Vector3.up);
            FollowDesktopHands();
        }

        // The tracked pose drivers and the XR input processors write the hands late in the
        // frame, so the desktop pose is applied again after they have run.
        void LateUpdate()
        {
            if (desktop) FollowDesktopHands();
        }

        // Mirror the exact pose staged for the device, so the hands always match the
        // keyboard and mouse even if the Input System stops sampling the devices.
        void FollowDesktopHands()
        {
            if (!desktop || !desktopInput || !desktop.Ready) return;
            Transform space = RightHand ? RightHand.parent : null;
            if (!space) return;
            if (LeftHand) LeftHand.position = space.TransformPoint(desktopInput.DeviceHandPoses[0].position);
            if (RightHand) RightHand.position = space.TransformPoint(desktopInput.DeviceHandPoses[1].position);
            // Interactors may carry their own physics body; it has to land on the hand too.
            SyncHandBodies();
        }

        void SyncHandBodies()
        {
            if (LeftHand && LeftHand.TryGetComponent(out Rigidbody leftBody))
            {
                leftBody.position = LeftHand.position;
                leftBody.transform.rotation = LeftHand.rotation;
            }
            if (RightHand && RightHand.TryGetComponent(out Rigidbody rightBody))
            {
                rightBody.position = RightHand.position;
                rightBody.transform.rotation = RightHand.rotation;
            }
        }

        static Vector3 mirror(Transform space, Vector3 local) =>
            space.position + space.rotation * Vector3.Scale(local, space.lossyScale);

        void CheckPresence()
        {
            if (desktop) { headsetOff = false; headset = InputSystem.GetDevice<XRHMD>(); return; }
            var current = InputSystem.GetDevice<XRHMD>();
            if (headset != current)
            {
                headset = current;
                presence = current?.TryGetChildControl<ButtonControl>("userPresence");
            }
            // OpenXR runtimes without a presence control report removal via XR subsystem focus / tracking.
            bool off = alignedTrackedHead && (current == null || !current.isTracked.isPressed || (presence != null && !presence.isPressed));
            var physical = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
            if (alignedTrackedHead && physical.TryGetFeatureValue(UnityEngine.XR.CommonUsages.userPresence,out bool worn))
                off |= !worn;
            if (headsetOff == off) return;
            headsetOff = off;
            SystemTransition();
        }

        void OnApplicationFocus(bool value)
        {
            if (focused == value) return;
            focused = value;
            // The desktop preview must keep running when the editor window is not focused,
            // otherwise every interaction is suspended while testing with the mouse.
            if (desktop) return;
            SystemTransition();
        }

        void DisplayFocus(bool value)
        {
            if (displayFocused == value) return;
            displayFocused = value;
            SystemTransition();
        }

        void OnApplicationPause(bool value)
        {
            if (appPaused == value) return;
            appPaused = value;
            SystemTransition();
        }

        void SystemTransition()
        {
            if (desktop) { GateInputs(); return; }
            if (shift && (!focused || !displayFocused || appPaused || headsetOff) && !shift.Paused) shift.TogglePause();
            GateInputs();
        }

        public void GateInputs()
        {
            TrackingEpoch++;
            snapReady = false;
            walkSpeed=0;
            if (left) left.Gate();
            if (right) right.Gate();
        }

        internal void TrackingChanged() => TrackingEpoch++;
        public bool HandOperational(Transform hand)
        {
            if (!hand || !shift || shift.Paused || PanelOpen || Suspended) return false;
            var interactor = hand.GetComponentInParent<WorkshopHandInteractor>();
            return interactor && interactor.Tracked && !interactor.Gated;
        }

        internal bool Accepts(IXRInteractable candidate)
        {
            if (!(candidate is Behaviour behaviour) || !behaviour.isActiveAndEnabled) return false;
            if (PanelOpen) return candidate is WorkshopPushButton && shift.IsPanelControl(candidate.transform);
            // At the holster the handle is the only target. Reverse a held tool with the free index finger.
            if (IsToolSwitch(candidate) && !RatchetHeld) return false;
            return candidate is XRSimpleInteractable || candidate is XRGrabInteractable;
        }

        internal bool IsBeltTool(IXRSelectInteractable target) => belt && belt.IsTool(target);
        internal bool IsToolSwitch(IXRInteractable target) => belt && belt.IsSwitch(target);
        public void RecallTools() { if (belt) belt.Recall(); }
        public void CueRatchet() { if (belt) belt.CueRatchet(); }
        public void ResetTools() { if (belt) belt.ResetTools(); GateInputs(); }

        internal Vector3 WaistPosition(float height)
        {
            if (shift.ActiveJob is FirstSedanJob)
                return new Vector3(Head.position.x,height,Head.position.z);
            // Leaning over the hood moves the head much farther than the hips.
            Vector3 lean=Vector3.ProjectOnPlane(Head.position-landing,Vector3.up);
            return new Vector3(landing.x,height,landing.z)+Vector3.ClampMagnitude(lean,.10f);
        }

        readonly RaycastHit[] pocketHits=new RaycastHit[48];
        readonly Collider[] pocketContacts=new Collider[48];
        // Encloses the webbing below the grip and the socket of the upright stowed ratchet.
        static readonly Vector3 PocketHalfSize=new Vector3(.044f,.135f,.086f);
        internal Vector3 FitPocket(Vector3 desired)
        {
            desired=FitFenderPocket(desired);
            Vector3 forward=torso*Vector3.forward;
            Vector3 centerOffset=Vector3.up*.05f+forward*.018f;
            Vector3 center=desired+centerOffset;
            const float run=.42f;
            Vector3 from=center-forward*run;
            bool backfaces=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            try
            {
                int n=Physics.BoxCastNonAlloc(from,PocketHalfSize,forward,pocketHits,torso,run,
                    WorkshopToolSurface.Mask,QueryTriggerInteraction.Collide);
                float clearance=run;
                for(int i=0;i<n;i++)
                {
                    var hit=pocketHits[i];
                    if(WorkshopToolSurface.Contains(hit.collider) && hit.distance>.0001f)
                        clearance=Mathf.Min(clearance,Mathf.Max(0,hit.distance-.004f));
                }
                Vector3 safe=desired-forward*(run-clearance);
                // A cast can start inside a surface when the hood or the lift has moved.
                for(int i=0;i<=8;i++)
                {
                    Vector3 candidate=safe-forward*(.05f*i);
                    int count=Physics.OverlapBoxNonAlloc(candidate+centerOffset,PocketHalfSize,pocketContacts,
                        torso,WorkshopToolSurface.Mask,QueryTriggerInteraction.Collide);
                    bool blocked=false;
                    for(int j=0;j<count;j++) if(WorkshopToolSurface.Contains(pocketContacts[j])) { blocked=true; break; }
                    if(!blocked) return candidate;
                }
                return safe;
            }
            finally { Physics.queriesHitBackfaces=backfaces; }
        }

        Vector3 FitFenderPocket(Vector3 pocket)
        {
            if (shift.ActiveJob is FirstSedanJob || !sedanFootprint || !shift.Sedan.gameObject.activeInHierarchy || shift.Station!=ServiceStation.Hood ||
                Mathf.Abs(facing.x)<.65f) return pocket;
            var bounds=sedanFootprint.bounds;
            bool rightSide=landing.x>bounds.center.x;
            // A high or front-mounted holster must still clear the sheet metal. Only the pocket moves.
            float safeX=rightSide ? bounds.max.x+.078f : bounds.min.x-.078f;
            pocket.x=rightSide ? Mathf.Max(pocket.x,safeX) : Mathf.Min(pocket.x,safeX);
            return pocket;
        }

        /// <summary>A pair of Touch controllers, centered on a unit-scale anchor, facing its local -Z.</summary>
        public void ShowControllerGuide(Transform parent,bool innerFace)
        {
            if (!parent) { HideControllerGuide(); return; }
            if (!guide)
            {
                guide = WorkshopProps.Node(parent,"Quest Touch control guide",Vector3.zero).transform;
                guideLeft = WorkshopControllerGuide.BuildHand(guide,true,true);
                guideRight = WorkshopControllerGuide.BuildHand(guide,false,true);
            }
            if (guide.parent != parent) guide.SetParent(parent,false);
            guide.localPosition = Vector3.zero;
            guide.localRotation = Quaternion.identity;
            guideLeft.localPosition = new Vector3(-.040f,0,0);
            guideRight.localPosition = new Vector3(.040f,0,0);
            float yaw = innerFace ? 70 : 4;
            guideLeft.localRotation = Quaternion.Euler(-5,yaw,0);
            guideRight.localRotation = Quaternion.Euler(-5,-yaw,0);
            WorkshopMenuStyle.MarkLayer(guide);
            guide.gameObject.SetActive(true);
        }

        public void HideControllerGuide() { if (guide) guide.gameObject.SetActive(false); }

        public void Pulse(Transform at,float amplitude,float seconds)
        {
            if (!Haptics || !at || !right || !left) return;
            var hand = at.GetComponentInParent<WorkshopHandInteractor>();
            if (!hand)
            {
                float l = left.Tracked ? Vector3.SqrMagnitude(left.transform.position-at.position) : float.MaxValue;
                float r = right.Tracked ? Vector3.SqrMagnitude(right.transform.position-at.position) : float.MaxValue;
                hand = l < r ? left : right;
            }
            hand.Pulse(amplitude,seconds);
        }

        void OnDestroy()
        {
            foreach (var display in displays) display.displayFocusChanged -= DisplayFocus;
            if (desktopInput) desktopInput.Remove();
            if (left) Destroy(left.gameObject);
            if (right) Destroy(right.gameObject);
            if (curtain) Destroy(curtain);
            if (fade) Destroy(fade);
            if (guide) Destroy(guide.gameObject);
        }
    }
}
