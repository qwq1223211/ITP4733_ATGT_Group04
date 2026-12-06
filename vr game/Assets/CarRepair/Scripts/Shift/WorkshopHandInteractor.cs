using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using XRController = UnityEngine.InputSystem.XR.XRController;

namespace CarRepair
{
    /// <summary>One selection and one hover candidate per hand, shared by touch, grip and pointing.</summary>
    public sealed class WorkshopHandInteractor : XRBaseInteractor
    {
        readonly RaycastHit[] gripPath=new RaycastHit[24];
        readonly RaycastHit[] rayHits=new RaycastHit[16];
        readonly Collider[] nearby = new Collider[64];
        WorkshopPlayer player;
        Transform source;
        NearFarInteractor canvasPointer;
        HapticImpulsePlayer haptics;
        WorkshopGlove glove;
        Transform pip;
        Transform gripDiagram;
        Transform toolAttach;
        Transform ratchetAttach;
        TextMeshPro returnLabel;
        LineRenderer returnLine;
        WorkshopGrab returnedItem;
        float returnUntil;

        bool ClearGripPath(Vector3 grip,Vector3 palm)
        {
            Vector3 path=palm-grip;
            float distance=path.magnitude;
            if(distance<.002f) return true;
            bool backfaces=Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces=true;
            try
            {
                int n=Physics.RaycastNonAlloc(grip,path/distance,gripPath,distance,
                    WorkshopToolSurface.Mask,QueryTriggerInteraction.Collide);
                for(int i=0;i<n;i++) if(WorkshopToolSurface.Contains(gripPath[i].collider)) return false;
                return true;
            }
            finally { Physics.queriesHitBackfaces=backfaces; }
        }

        internal void ShowReturn(WorkshopGrab item)
        {
            if (!returnLabel)
            {
                returnLabel=WorkshopProps.Label(player.transform,"",Vector3.zero,.014f);
                returnLabel.name=left ? "Left hand return cue" : "Right hand return cue";
                WorkshopLocale.Apply(returnLabel);
                returnLine=returnLabel.gameObject.AddComponent<LineRenderer>();
                returnLine.sharedMaterial=outline.sharedMaterial;
                returnLine.useWorldSpace=true;
                returnLine.positionCount=2;
                returnLine.startWidth=.0025f;
                returnLine.endWidth=.005f;
            }
            returnedItem=item;
            returnUntil=Time.unscaledTime+1.8f;
            bool tool=player.IsBeltTool(item);
            bool atBelt=item.transform.parent==player.RatchetSlot || item.transform.parent==player.LampSlot;
            WorkshopLocale.Apply(returnLabel);
            returnLabel.text=tool
                ? (player.RatchetTip.IsChildOf(item.transform) ? WorkshopLocale.Tr("Ratchet holstered","棘轮已归位") : WorkshopLocale.Tr("Lamp holstered","检修灯已归位"))
                    +" · "+(atBelt ? WorkshopLocale.Tr("Belt","腰带") : WorkshopLocale.Tr("Tray","托盘"))
                : WorkshopMenuText.Display(item.name)+" · "+WorkshopLocale.Tr("Returned","已归位");
            if (returnLine) returnLine.enabled = false;
            UpdateReturnCue();
        }

        void UpdateReturnCue()
        {
            if (!returnLabel) return;
            bool visible=returnedItem && returnedItem.isActiveAndEnabled && !returnedItem.Held && Time.unscaledTime<returnUntil &&
                !player.Suspended && !player.PanelOpen;
            returnLabel.gameObject.SetActive(visible);
            if(!visible) { returnedItem=null; return; }
            var head=player.Head;
            Vector3 local=head.InverseTransformPoint(returnedItem.transform.position);
            float side=Mathf.Abs(local.x)>.02f ? Mathf.Sign(local.x) : (left ? -1f : 1f);
            Vector3 start=head.TransformPoint(new Vector3(side*.13f,-.13f,.46f));
            returnLabel.transform.SetPositionAndRotation(start,head.rotation);
            if (returnLine) returnLine.enabled = false;
        }

        LineRenderer ray, outline, menuRay;
        Collider candidateShape;
        TextMeshPro prompt;
        IXRInteractable candidate;
        IXRInteractable lastContact;
        IXRInteractable lastPrompt;
        IXRInteractable pressedButton;
        WorkshopPushButton hoveredRayButton;
        Vector3 contact, previousFinger;
        bool remote, touched, blocked, wantSelect, gated = true, suppressTouch = true, awaitGrip, oldGrip, oldTrigger;
        float ratchetReleaseStart=float.NegativeInfinity;
        float gatedSince;
        float autoReleaseCooldownUntil;
        bool suppressGrabUntilGripUp;
        IXRInteractable lastAutoReleasedItem;

        /// <summary>Called when a held part auto-snaps into its target seat (prevents ghost-regrabbing that same part while allowing instant tool switch!).</summary>
        internal void NotifyAutoReleased(IXRInteractable item = null)
        {
            lastAutoReleasedItem = item;
            autoReleaseCooldownUntil = Time.unscaledTime + .42f;
            suppressGrabUntilGripUp = GripHeld;
            wantSelect = false;
            awaitGrip = false;
            oldGrip = GripHeld;
        }
        bool oldHelp, oldPanel, oldMenu, left, hasEverTracked;
        bool allowTrackedHold, menuInputArmed;
        float cueUntil, helpUntil;
        XRController device;
        AxisControl squeeze, pull;
        ButtonControl gripButton, triggerButton, help, panel, menu, thumbTouch, indexTouch;
        Vector2Control stick;
        QuaternionControl pointerRotation;
        Vector3Control pointerPosition;
        public bool Tracked { get; private set; }
        internal bool TriggerHeld { get; private set; }
        public bool GripHeld { get; private set; }
        internal bool GripPressed { get; private set; }
        public Ray AimRay
        {
            get
            {
                var space=transform.parent;
                var rotation=pointerRotation!=null ? pointerRotation.ReadValue() : default;
                // Simulated and newly connected devices can advertise an uninitialised aim pose.
                if (pointerPosition!=null && Quaternion.Dot(rotation,rotation)>.9f)
                    return new Ray(space.TransformPoint(pointerPosition.ReadValue()),space.rotation*rotation*Vector3.forward);
                var finger=transform.TransformPoint(new Vector3(left ? .026f : -.026f,-.012f,.111f));
                return new Ray(finger,transform.forward);
            }
        }
        public bool Gated => gated;
        public bool HoldsPart => hasSelection && !(interactablesSelected[0] is WorkshopPushButton);
        public bool HelpPressed { get; private set; }
        public bool PanelPressed { get; private set; }
        public bool MenuPressed { get; private set; }
        public Vector2 Stick { get; private set; }
        public bool Holds(IXRSelectInteractable item) => item != null && interactablesSelected.Contains(item);
        public override bool isSelectActive => wantSelect;

        public override Transform GetAttachTransform(IXRInteractable interactable)
        {
            if (ratchetAttach && player && player.RatchetTip && interactable is Component comp &&
                player.RatchetTip.IsChildOf(comp.transform))
                return ratchetAttach;
            if (toolAttach && (interactable is WorkshopGrab grab && (grab.SprayGrip || grab.UseAimAttach) ||
                player && interactable is IXRSelectInteractable selectable && player.IsBeltTool(selectable)))
                return toolAttach;
            return base.GetAttachTransform(interactable);
        }

        internal void Setup(WorkshopPlayer owner, Transform trackedSource, bool isLeft, NearFarInteractor canvasRay)
        {
            player = owner;
            left = isLeft;
            source = trackedSource;
            canvasPointer = canvasRay;
            handedness = isLeft ? InteractorHandedness.Left : InteractorHandedness.Right;
            attachTransform = transform;
            toolAttach = WorkshopProps.Node(transform, "Tool aim attach", Vector3.zero).transform;
            // Align the ratchet on the exact same OpenXR aim basis (toolAttach) that works naturally for the wash gun:
            // - A subtle +12 deg forward ergonomic tool pitch matches the real Quest controller's ~102 deg physical handle angle,
            // - The rubber handle (+Z) runs straight along the real controller grip axis (+Y of toolAttach, out of the thumb web),
            // - The deep socket (-Y) faces the palm (-X * side) and the reversing pawl (+Y) faces the back of the hand (+X * side),
            // - Combined with WorkshopGlove's Euler(0, 90*side, 0), the virtual glove lands within 12 deg of the wash gun's wrist pose
            //   — completely eliminating wrist twist or hand teleport!
            float handSide = isLeft ? -1f : 1f;
            ratchetAttach = WorkshopProps.Node(toolAttach, "Ratchet palm attach", Vector3.zero).transform;
            ratchetAttach.localRotation = Quaternion.Euler(12f, 0f, 0f) *
                Quaternion.Euler(0f, 0f, -90f * handSide) * Quaternion.Euler(0f, -90f * handSide, 0f);
            haptics = source.GetComponent<HapticImpulsePlayer>();
            keepSelectedTargetValid = true;
            glove = WorkshopGlove.Build(transform, left);
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var shape = marker.GetComponent<Collider>();
            shape.enabled = false;
            Destroy(shape);
            marker.name = "Active contact";
            pip = marker.transform;
            pip.SetParent(transform, false);
            pip.localScale = Vector3.one * .012f;
            var cueMaterial = WorkshopProps.Finish(left ? new Color32(93,236,225,255) : new Color32(255,192,67,255));
            marker.GetComponent<Renderer>().sharedMaterial = cueMaterial;
            ray = gameObject.AddComponent<LineRenderer>();
            ray.sharedMaterial = cueMaterial;
            ray.startWidth = .0016f;
            ray.endWidth = .0028f;
            ray.positionCount = 2;
            ray.useWorldSpace = true;
            ray.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ray.receiveShadows = false;
            outline = WorkshopProps.Node(transform,"Selected grip outline",Vector3.zero).AddComponent<LineRenderer>();
            outline.sharedMaterial = cueMaterial;
            outline.startWidth = outline.endWidth = .0015f;
            outline.positionCount = 4;
            outline.loop = true;
            outline.useWorldSpace = true;
            outline.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            outline.enabled = false;
            prompt = WorkshopProps.Label(transform, "", Vector3.zero, .012f);
            WorkshopLocale.Apply(prompt);
            gripDiagram = WorkshopControllerGuide.BuildHand(transform,left,false);
            gripDiagram.localScale = Vector3.one * .31f;
            gripDiagram.gameObject.SetActive(false);
            prompt.gameObject.SetActive(false);
            marker.SetActive(false);
            ray.enabled = false;
            menuRay=WorkshopMenuStyle.NewRay(transform,left ? WorkshopMenuStyle.Paper : WorkshopMenuStyle.Amber);
        }

        void Bind(XRController next)
        {
            device = next;
            menuInputArmed = false;
            if (device == null)
            {
                squeeze = pull = null;
                gripButton = triggerButton = help = panel = menu = thumbTouch = indexTouch = null;
                stick = null;
                pointerRotation = null;
                pointerPosition = null;
                return;
            }
            squeeze = device.TryGetChildControl<AxisControl>("grip");
            pull = device.TryGetChildControl<AxisControl>("trigger");
            gripButton = Button("gripPressed") ?? Button("gripButton");
            triggerButton = Button("triggerPressed") ?? Button("triggerButton");
            help = Button("primaryButton");
            panel = Button("secondaryButton");
            menu = Button("menu") ?? Button("menuButton");
            thumbTouch = Button("thumbstickTouched") ?? Button("primary2DAxisTouch");
            indexTouch = Button("triggerTouched") ?? Button("triggerTouch");
            stick = device.TryGetChildControl<Vector2Control>("thumbstick") ?? device.TryGetChildControl<Vector2Control>("primary2DAxis");
            pointerRotation = device.TryGetChildControl<QuaternionControl>("pointerRotation");
            pointerPosition = device.TryGetChildControl<Vector3Control>("pointerPosition");
        }

        ButtonControl Button(string control) => device.TryGetChildControl<ButtonControl>(control);
        static bool Down(ButtonControl button) => button != null && button.device.added && button.isPressed;

        internal void Gate()
        {
            gated = true;
            gatedSince = Time.unscaledTime;
            // Preserve tracked grip across pause/resume so Hold-mode players who kept gripping never get locked by awaitGrip on release.
            allowTrackedHold = Tracked && HoldsPart;
            suppressTouch = true;
            awaitGrip = HoldsPart;
            if (canvasPointer) canvasPointer.enableUIInteraction = false;
            wantSelect = HoldsPart;
            lastContact = candidate;
            ClearCue();
        }

        internal void Sample()
        {
            UpdateReturnCue();
            var connected = left ? XRController.leftHand : XRController.rightHand;
            if (connected != device || device != null && !device.added)
            {
                if (device != null && Tracked)
                {
                    Tracked = false;
                    player.TrackingChanged();
                    Gate();
                }
                Bind(connected != null && connected.added ? connected : null);
            }
            bool tracked = connected != null && connected.added && connected.isTracked.isPressed &&
                (connected.trackingState.ReadValue() & 3) == 3;
            if (tracked != Tracked)
            {
                Tracked = tracked;
                hasEverTracked |= tracked;
                player.TrackingChanged();
                Gate();
                allowTrackedHold = tracked && HoldsPart && !player.PanelOpen && !player.Suspended;
            }
            float gripPressure=squeeze?.ReadValue() ?? 0;
            bool gripPress=Down(gripButton);
            bool holdingRatchet = tracked && HoldsPart && player.RatchetTip && player.RatchetTip.IsChildOf(interactablesSelected[0].transform);
            bool grip=tracked && (gripPress || gripPressure>(oldGrip && HoldsPart ? .26f : .60f));
            if(holdingRatchet)
            {
                // The pickup threshold should not be the release threshold. Turning
                // against a stop can briefly ease the squeeze without letting go.
                // A bent wrist at the Ashford's tight stays can ease the grip without opening the hand.
                const float releasePressure = .34f;
                grip=gripPress || gripPressure>(oldGrip ? releasePressure : .60f);
                if(grip || !oldGrip) ratchetReleaseStart=float.NegativeInfinity;
                else
                {
                    var contact=interactablesSelected[0].transform.GetComponent<WorkshopToolContact>();
                    if(float.IsNegativeInfinity(ratchetReleaseStart) && contact && contact.RecentPhysicalContact)
                        ratchetReleaseStart=Time.unscaledTime;
                    grip=Time.unscaledTime-ratchetReleaseStart<.075f;
                }
            }
            else ratchetReleaseStart=float.NegativeInfinity;
            bool trigger = tracked && (Down(triggerButton) || (pull?.ReadValue() ?? 0) > .65f);
            bool h = tracked && Down(help), b = tracked && Down(panel), m = tracked && left && Down(menu);
            Stick = tracked && stick != null ? stick.ReadValue() : Vector2.zero;
            // Menus still work while gripping a tool. A tracking loss must re-arm
            // this hand from neutral before a held control can confirm a choice.
            bool menuInputAvailable = tracked && !player.Suspended;
            bool acceptMenu = menuInputAvailable && menuInputArmed;
            if (!menuInputAvailable) menuInputArmed = false;
            else if (!trigger && !h && !b && !m) menuInputArmed = true;
            bool wasGated = gated;
            // Do not lock hand interactions just because of thumbstick drift or resting thumb;
            // also auto-unblock after 0.35s so brief tracking hiccups never leave a hand "dead".
            bool buttonsClear = (!grip || allowTrackedHold) && !trigger && !h && !b && !m;
            if (tracked && !player.Suspended && (buttonsClear || Time.unscaledTime - gatedSince >= .35f))
            {
                gated = false;
                if (grip && allowTrackedHold) awaitGrip = false;
                allowTrackedHold = false;
            }
            bool accept = tracked && !wasGated && !player.Suspended;
            TriggerHeld = accept && trigger;
            GripHeld = accept && grip;
            HelpPressed = accept && h && !oldHelp;
            PanelPressed = accept && b && !oldPanel;
            MenuPressed = acceptMenu && m && !oldMenu;
            bool gripDown = accept && grip && !oldGrip;
            GripPressed = gripDown;
            bool menuClick = acceptMenu && trigger && !oldTrigger;
            bool triggerDown = accept && trigger && !oldTrigger;
            oldGrip = grip;
            oldTrigger = trigger;
            oldHelp = h;
            oldPanel = b;
            oldMenu = m;
            if (tracked)
            {
                // Use the grip pose for the palm itself, while tools align to the hardware aim/pistol pose
                // when the XR runtime supplies pointerRotation (real Quest/OpenXR controllers).
                var trackingSpace = source.parent;
                transform.SetPositionAndRotation(trackingSpace.TransformPoint(connected.devicePosition.ReadValue()),
                    trackingSpace.rotation * connected.deviceRotation.ReadValue());
                var aimRot = pointerRotation != null ? pointerRotation.ReadValue() : default;
                if (toolAttach)
                {
                    if (Quaternion.Dot(aimRot, aimRot) > .9f)
                        toolAttach.SetPositionAndRotation(transform.position, trackingSpace.rotation * aimRot);
                    else
                        toolAttach.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                }
            }
            var finger=transform.TransformPoint(new Vector3(left ? .026f : -.026f,-.012f,.111f));
            bool hold = HoldsPart;
            bool menuVisible=player.MenuVisible;
            WorkshopMenuStyle.HideRay(menuRay);
            if(menuVisible)
            {
                candidate=null;
                lastContact=null;
                wantSelect=hold;
                ClearCue();
                if(tracked && !player.Suspended)
                {
                    var aim=AimRay;
                    bool hit=WorkshopMenuStyle.Pick(aim,out var button,out var end);
                    WorkshopMenuStyle.DrawRay(menuRay,aim,end,hit);
                    if(hit) button.PointAt(trigger);
                    if(hit && menuClick)
                    {
                        WorkshopAtmosphere.PlayUiClick();
                        Pulse(.10f,.035f);
                        button.Pressed?.Invoke();
                        hold=HoldsPart;
                    }
                }
            }
            else if (!accept || hold)
            {
                candidate = null;
                lastContact = null;
                wantSelect = hold;
                if (accept && hold && !player.PanelOpen)
                {
                    if (player.ToggleGrab)
                    {
                        if (gripDown) wantSelect = false;
                    }
                    else
                    {
                        if (gripDown) awaitGrip = false;
                        wantSelect = awaitGrip || grip;
                    }
                }
                ClearCue();
            }
            else
            {
                FindTarget();
                var nextRayBtn = remote ? candidate as WorkshopPushButton : null;
                if (!ReferenceEquals(hoveredRayButton, nextRayBtn))
                {
                    hoveredRayButton?.RayHovered?.Invoke(false);
                    hoveredRayButton = nextRayBtn;
                    hoveredRayButton?.RayHovered?.Invoke(true);
                }
                var pushBtn = candidate as WorkshopPushButton;
                bool press = pushBtn != null;
                bool remoteForceGrab = remote && !blocked && candidate is WorkshopGrab droppedGrab && (droppedGrab.Dropped || droppedGrab.AllowRayGrab);
                if (!touched) suppressTouch = false;
                bool touchAllowed = press && pushBtn.AllowTouchActivate;
                bool touchEdge = touchAllowed && touched && !suppressTouch && !ReferenceEquals(lastContact, candidate);
                // Require intentional inward finger motion to prevent accidental brush-by presses.
                if (touchEdge)
                {
                    float minApproach = player.IsToolSwitch(candidate) ? .0018f : .0012f;
                    Vector3 move = finger - previousFinger;
                    Vector3 toTarget = (candidate.transform.position - previousFinger);
                    if (toTarget.sqrMagnitude > 1e-6f && Vector3.Dot(move, toTarget.normalized) <= minApproach)
                        touchEdge = false;
                }
                lastContact = touched ? candidate : null;
                if (!trigger && (!press || !pushBtn.AllowGripActivate || !grip) && (!touched || !ReferenceEquals(candidate,pressedButton))) pressedButton = null;
                if (!grip) suppressGrabUntilGripUp = false;
                bool coolingSameItem = Time.unscaledTime < autoReleaseCooldownUntil &&
                    (lastAutoReleasedItem == null || ReferenceEquals(candidate, lastAutoReleasedItem));
                bool gripAllowed = !suppressGrabUntilGripUp && !coolingSameItem;
                if (remoteForceGrab && gripDown && gripAllowed)
                {
                    ((WorkshopGrab)candidate).BeginForcePull(this, player);
                    wantSelect = false;
                }
                else
                {
                    bool buttonInput = triggerDown || touchEdge || (press && pushBtn.AllowGripActivate && gripDown);
                    bool fire = press ? buttonInput && !ReferenceEquals(pressedButton,candidate) : (gripDown && gripAllowed);
                    wantSelect = !hasSelection && candidate != null && fire;
                    if (wantSelect && press) pressedButton = candidate;
                    if (blocked && gripDown) Pulse(.12f,.085f);
                    if (!press && wantSelect) awaitGrip = false;
                }
                UpdateCue();
            }
            previousFinger=finger;
            if (canvasPointer) canvasPointer.enableUIInteraction = !menuVisible && accept && !hold && candidate == null;
            var held = hold ? interactablesSelected[0] : null;
            var sprayGrip=(held as WorkshopGrab)?.SprayGrip;
            bool beltTool = held!=null && player.IsBeltTool(held);
            bool holdingRatchetTool = beltTool && player.RatchetTip && player.RatchetTip.IsChildOf(held.transform);
            bool tool=beltTool || sprayGrip;
            bool handle = held!=null && !(held is XRGrabInteractable);
            glove.Tool = sprayGrip ? sprayGrip : beltTool ? held.transform : null;
            glove.SprayGrip = sprayGrip;
            glove.RatchetGrip = holdingRatchetTool;
            glove.SprayPull = sprayGrip && TriggerHeld;
            glove.Pose(tracked, grip || hold, hold && !tool && !handle,
                !hold && candidate is WorkshopPushButton, tracked && Down(thumbTouch), tracked && Down(indexTouch), Time.unscaledDeltaTime);
            if (!tracked && hasEverTracked) ShowTrackingHint();
            else if (tracked && Time.unscaledTime < helpUntil)
            {
                WorkshopLocale.Apply(prompt);
                PutPrompt(left ? WorkshopLocale.Tr("X  •  Help", "X 键 • 提示") : WorkshopLocale.Tr("A  •  Help", "A 键 • 提示"),
                    transform.position + Vector3.up * .07f);
            }
        }

        void FindTarget()
        {
            candidate = null;
            candidateShape = null;
            remote = false;
            touched = false;
            blocked = false;
            Vector3 palm = transform.position;
            Vector3 finger = transform.TransformPoint(new Vector3(left ? .026f : -.026f, -.012f, .111f));
            float best = float.PositiveInfinity;
            int count = Physics.OverlapSphereNonAlloc((palm + finger) * .5f, .185f, nearby,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; ++i)
            {
                Collider col = nearby[i];
                if (!interactionManager.TryGetInteractableForCollider(col, out var target) || !player.Accepts(target)) continue;
                var pushBtn = target as WorkshopPushButton;
                bool button = pushBtn != null;
                if (!(target is IXRSelectInteractable selectable)) continue;
                Vector3 probe = button ? finger : palm;
                bool supportsClosest = !(col is MeshCollider meshCol) || meshCol.convex;
                Vector3 point = supportsClosest ? col.ClosestPoint(probe) : col.bounds.ClosestPoint(probe);
                float distance = Vector3.Distance(point, probe);
                if (distance > (button ? .075f : .115f)) continue;
                bool isStowedBelt = player.IsBeltTool(selectable) &&
                    (target.transform.parent == player.RatchetSlot || target.transform.parent == player.LampSlot);
                // Only guard dropped/tabletop belt tools against grabbing through solid car/table surfaces;
                // tools holstered on the player's own waist belt must always remain grabbable even when leaning near the car.
                if (player.IsBeltTool(selectable) && !isStowedBelt && !ClearGripPath(target.transform.position, palm)) continue;
                float score = distance;
                // Prefer car parts/wash gun/buttons slightly over waist-stowed belt tools when reaching near waist height.
                if (isStowedBelt) score += .032f;
                bool locked = !selectable.IsSelectableBy(this);
                if (locked) score += 1f;
                // The small thumb lever overlaps the ratchet body. Approach it with the opposite index finger.
                if (button && pushBtn.AllowTouchActivate && distance <= .014f) score -= .02f;
                if (score >= best) continue;
                best = score;
                candidate = target;
                candidateShape = col;
                contact = point;
                touched = button && pushBtn.AllowTouchActivate && distance <= .014f;
                blocked = locked;
            }
            Collider blockedFallbackShape = null;
            IXRInteractable blockedFallback = null;
            Vector3 blockedFallbackContact = Vector3.zero;
            if (candidate != null)
            {
                if (!blocked) return;
                // Keep a nearby locked part as fallback, but still allow rays to pick unlocked latches/buttons/parts past it.
                blockedFallback = candidate;
                blockedFallbackShape = candidateShape;
                blockedFallbackContact = contact;
                candidate = null;
                candidateShape = null;
                blocked = false;
                touched = false;
            }
            var aim = AimRay;
            int rayCount = Physics.RaycastNonAlloc(aim, rayHits, 4.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (rayCount > 0)
            {
                // Sort by distance so closest physical blocker wins while skipping non-ray MechanicalGrip shells
                // and the invisible AshfordServiceCar walk-only chassis proxy box.
                for (int i = 1; i < rayCount; i++)
                {
                    var key = rayHits[i];
                    int j = i - 1;
                    while (j >= 0 && rayHits[j].distance > key.distance) { rayHits[j + 1] = rayHits[j]; j--; }
                    rayHits[j + 1] = key;
                }
                for (int i = 0; i < rayCount; i++)
                {
                    var hit = rayHits[i];
                    if (interactionManager.TryGetInteractableForCollider(hit.collider, out var pointed))
                    {
                        if (pointed is MechanicalGrip) continue;
                        if (player.Accepts(pointed) && !player.IsToolSwitch(pointed))
                        {
                            bool isButton = pointed is WorkshopPushButton pb && hit.distance <= pb.MaxRayDistance;
                            if (isButton)
                            {
                                candidate = pointed;
                                contact = hit.point;
                                remote = true;
                                ray.SetPosition(0, finger);
                                ray.SetPosition(1, contact);
                                return;
                            }
                            if (pointed is WorkshopGrab grabHit &&
                                (grabHit.Dropped || (grabHit.AllowRayGrab && hit.distance <= grabHit.MaxRayGrabDistance)))
                            {
                                if (grabHit.IsSelectableBy((IXRSelectInteractor)this))
                                {
                                    candidate = pointed;
                                    contact = hit.point;
                                    remote = true;
                                    ray.SetPosition(0, finger);
                                    ray.SetPosition(1, contact);
                                    return;
                                }
                                if (!string.IsNullOrEmpty(grabHit.LockedPrompt) && blockedFallback == null)
                                {
                                    blockedFallback = pointed;
                                    blockedFallbackContact = hit.point;
                                }
                            }
                        }
                    }
                    // Solid colliders on AshfordServiceCar or its body shell children are walk/visual proxies; never let them block rays into the bay/cabin/wheel-well/trunk.
                    if (!hit.collider.isTrigger && !hit.collider.GetComponentInParent<AshfordServiceCar>()) break;
                }
            }
            // Magnetic aim-assist for dropped tools on the floor/bench (up to 4.5 m, no bending over!).
            WorkshopGrab bestDrop = null;
            float bestPerp = .24f;
            foreach (var dropped in WorkshopGrab.DroppedItems)
            {
                if (!dropped || !dropped.Dropped || !dropped.isActiveAndEnabled ||
                    !player.Accepts(dropped) || !dropped.IsSelectableBy((IXRSelectInteractor)this)) continue;
                Vector3 toDrop = dropped.transform.position - aim.origin;
                float along = Vector3.Dot(toDrop, aim.direction);
                if (along < .18f || along > 4.5f) continue;
                float perp = Vector3.Distance(dropped.transform.position, aim.GetPoint(along));
                if (perp < bestPerp)
                {
                    bestPerp = perp;
                    bestDrop = dropped;
                }
            }
            if (bestDrop != null)
            {
                candidate = bestDrop;
                contact = bestDrop.transform.position;
                remote = true;
                ray.SetPosition(0, finger);
                ray.SetPosition(1, contact);
                return;
            }
            if (blockedFallback != null)
            {
                candidate = blockedFallback;
                candidateShape = blockedFallbackShape;
                contact = blockedFallbackContact;
                remote = blockedFallbackShape == null;
                blocked = true;
            }
        }

        internal void AcceptForcePulled(WorkshopGrab item)
        {
            if (!item || !interactionManager || HoldsPart || !Tracked || !player || player.PanelOpen || player.Suspended)
            {
                if (item && !item.Held) item.DropFreely(player);
                return;
            }
            candidate = item;
            wantSelect = true;
            // If the user tapped Grip quickly to summon from afar, latch until their next Grip squeeze/release.
            awaitGrip = !GripHeld;
            interactionManager.SelectEnter((IXRSelectInteractor)this, (IXRSelectInteractable)item);
            Pulse(.28f, .05f);
        }

        public override void GetValidTargets(List<IXRInteractable> targets)
        {
            targets.Clear();
            if (HoldsPart) targets.Add(interactablesSelected[0]);
            else if (candidate is Object obj && obj) targets.Add(candidate);
        }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            if (!(args.interactableObject is WorkshopPushButton)) Pulse(.20f, .042f);
        }

        internal void Pulse(float amplitude, float seconds)
        {
            if (player && player.Haptics && Tracked && haptics) haptics.SendHapticImpulse(Mathf.Clamp01(amplitude), seconds);
        }

        internal void ShowButtonHint() => helpUntil = Time.unscaledTime + 1.7f;

        void UpdateCue()
        {
            if (blocked)
            {
                string lockedMsg = candidate is WorkshopGrab lg ? lg.LockedPrompt : null;
                if (!string.IsNullOrEmpty(lockedMsg))
                {
                    if (pip) pip.gameObject.SetActive(false);
                    if (ray) ray.enabled = false;
                    if (outline) outline.enabled = false;
                    if (gripDiagram) gripDiagram.gameObject.SetActive(false);
                    WorkshopLocale.Apply(prompt);
                    PutPrompt(lockedMsg, transform.position + Vector3.up * .073f);
                }
                else ClearCue();
                return;
            }
            bool remoteForcePull = remote && candidate is WorkshopGrab g && (g.Dropped || g.AllowRayGrab);
            string customBtnPrompt = candidate is WorkshopPushButton pbPrompt ? pbPrompt.PromptProvider?.Invoke() : null;
            bool hasCustomPrompt = !string.IsNullOrEmpty(customBtnPrompt);
            if (candidate == null)
            {
                ClearCue();
                return;
            }
            pip.gameObject.SetActive(true);
            pip.position = Vector3.MoveTowards(contact, transform.position, .005f);
            ray.enabled = remote;
            OutlineGrip();
            if (!ReferenceEquals(candidate, lastPrompt))
            {
                lastPrompt = candidate;
                cueUntil = Time.unscaledTime + (remoteForcePull || hasCustomPrompt ? 4f : 2.6f);
            }
            else if (hasCustomPrompt && remote)
            {
                cueUntil = Time.unscaledTime + .5f;
            }
            if (!remoteForcePull && !hasCustomPrompt && Time.unscaledTime > cueUntil) { prompt.gameObject.SetActive(false); gripDiagram.gameObject.SetActive(false); return; }
            var pushPromptBtn = candidate as WorkshopPushButton;
            bool button = pushPromptBtn != null;
            string label = hasCustomPrompt ? customBtnPrompt
                : remoteForcePull
                    ? WorkshopLocale.Tr("Grip · Pull", "侧握键 · 隔空拿取")
                    : button ? (pushPromptBtn.AllowGripActivate
                        ? WorkshopLocale.Tr("Grip / Trigger", "侧握 / 扳机")
                        : (remote || !pushPromptBtn.AllowTouchActivate ? WorkshopLocale.Tr("Trigger", "扳机") : WorkshopLocale.Tr("Touch / Trigger", "轻触 / 扳机")))
                    : WorkshopLocale.Tr("Grip", "侧握键抓取");
            WorkshopLocale.Apply(prompt);
            PutPrompt(label, transform.position + Vector3.up * .068f);
            // Keep view uncluttered: hide the bulky 3D floating controller diagram during normal gameplay.
            gripDiagram.gameObject.SetActive(false);
        }

        void OutlineGrip()
        {
            var box = candidateShape as BoxCollider;
            outline.enabled = box && !remote && player.Head;
            if (!outline.enabled) return;
            Transform t = box.transform;
            Vector3 towardsEye = (player.Head.position - box.bounds.center).normalized;
            Vector3 view = t.InverseTransformDirection(towardsEye);
            int face = Mathf.Abs(view.x) > Mathf.Abs(view.y) ? 0 : 1;
            if (Mathf.Abs(view.z) > Mathf.Abs(view[face])) face = 2;
            int u = (face+1)%3, v = (face+2)%3;
            var half = box.size*.5f;
            for (int i=0;i<4;++i)
            {
                Vector3 p = box.center;
                p[face] += Mathf.Sign(view[face])*half[face];
                p[u] += i == 0 || i == 3 ? -half[u] : half[u];
                p[v] += i < 2 ? -half[v] : half[v];
                outline.SetPosition(i,t.TransformPoint(p)+towardsEye*.0018f);
            }
        }

        void PutPrompt(string label, Vector3 pos)
        {
            if (!player.Head) return;
            prompt.gameObject.SetActive(true);
            if (prompt.text != label) prompt.text = label;
            prompt.transform.position = pos;
            Vector3 away = pos - player.Head.position;
            if (away.sqrMagnitude > .00001f) prompt.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
        }

        void ShowTrackingHint()
        {
            if (!player.Head || player.Suspended) return;
            WorkshopLocale.Apply(prompt);
            PutPrompt(left
                ? WorkshopLocale.Tr("Bring left hand forward", "请将左手移至视野前方")
                : WorkshopLocale.Tr("Bring right hand forward", "请将右手移至视野前方"),
                player.Head.TransformPoint(new Vector3(left ? -.14f : .14f, -.16f, .54f)));
        }

        void ClearCue()
        {
            if (hoveredRayButton) { hoveredRayButton.RayHovered?.Invoke(false); hoveredRayButton = null; }
            if (pip) pip.gameObject.SetActive(false);
            if (ray) ray.enabled = false;
            if (outline) outline.enabled = false;
            if (prompt) prompt.gameObject.SetActive(false);
            if (gripDiagram) gripDiagram.gameObject.SetActive(false);
            lastPrompt = null;
        }
    }
}
