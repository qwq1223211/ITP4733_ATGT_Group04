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
        readonly Collider[] nearby = new Collider[64];
        WorkshopPlayer player;
        Transform source;
        NearFarInteractor canvasPointer;
        HapticImpulsePlayer haptics;
        WorkshopGlove glove;
        Transform pip;
        Transform gripDiagram;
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
            if(player.ServicingFirstSedan) return;
            if (!returnLabel)
            {
                returnLabel=WorkshopProps.Label(player.transform,"",Vector3.zero,.014f);
                returnLabel.name=left ? "Left hand return cue" : "Right hand return cue";
                returnLine=returnLabel.gameObject.AddComponent<LineRenderer>();
                returnLine.sharedMaterial=outline.sharedMaterial;
                returnLine.useWorldSpace=true;
                returnLine.positionCount=2;
                returnLine.startWidth=.0025f;
                returnLine.endWidth=.005f;
            }
            returnedItem=item;
            returnUntil=Time.unscaledTime+5f;
            bool tool=player.IsBeltTool(item);
            bool atBelt=item.transform.parent==player.RatchetSlot || item.transform.parent==player.LampSlot;
            returnLabel.text=tool ? (player.RatchetTip.IsChildOf(item.transform) ? "Ratchet returned" : "Lamp returned")
                +"\n"+(atBelt ? "On your belt" : "On the tray") : item.name+"\nBack here";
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
            Vector3 start=head.TransformPoint(new Vector3(side*.11f,Mathf.Clamp(local.y,-.11f,.09f),.39f));
            returnLabel.transform.SetPositionAndRotation(start,head.rotation);
            returnLine.SetPosition(0,start-head.up*.023f);
            returnLine.SetPosition(1,returnedItem.transform.position);
        }

        LineRenderer ray, outline, menuRay;
        Collider candidateShape;
        TextMeshPro prompt;
        IXRInteractable candidate;
        IXRInteractable lastContact;
        IXRInteractable lastPrompt;
        IXRInteractable pressedButton;
        Vector3 contact, previousFinger;
        bool remote, touched, blocked, wantSelect, gated = true, suppressTouch = true, awaitGrip, oldGrip, oldTrigger;
        float ratchetReleaseStart=float.NegativeInfinity;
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
        internal bool EngineGripLatched { get; set; }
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

        internal void Setup(WorkshopPlayer owner, Transform trackedSource, bool isLeft, NearFarInteractor canvasRay)
        {
            player = owner;
            left = isLeft;
            source = trackedSource;
            canvasPointer = canvasRay;
            handedness = isLeft ? InteractorHandedness.Left : InteractorHandedness.Right;
            attachTransform = transform;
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
            allowTrackedHold = false;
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
            // A desktop session drives the hands itself; the simulated controller's tracking
            // flag is cleared by the XR pipeline, so the hand is treated as present instead.
            if (WorkshopDesktopInput.DrivesHands) tracked = connected != null && connected.added;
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
            bool grip=tracked && (gripPress || gripPressure>.6f);
            if(tracked && HoldsPart && player.RatchetTip && player.RatchetTip.IsChildOf(interactablesSelected[0].transform))
            {
                // The pickup threshold should not be the release threshold. Turning
                // against a stop can briefly ease the squeeze without letting go.
                // A bent wrist at the Ashford's tight stays can ease the grip without opening the hand.
                float releasePressure=player.ServicingFirstSedan ? .20f : .34f;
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
            if (tracked && !player.Suspended && (!grip || allowTrackedHold) && !trigger && !h && !b && !m && Stick.sqrMagnitude < .09f)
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
                // Use the grip pose, independently of the controller prefab's choice of aim pose.
                var trackingSpace = source.parent;
                transform.SetPositionAndRotation(trackingSpace.TransformPoint(connected.devicePosition.ReadValue()),
                    trackingSpace.rotation * connected.deviceRotation.ReadValue());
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
                        Pulse(.10f,.035f);
                        button.Pressed?.Invoke();
                        hold=HoldsPart;
                    }
                }
            }
            else if (!accept || hold || EngineGripLatched)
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
                bool press = candidate is WorkshopPushButton;
                if (!touched) suppressTouch = false;
                bool touchEdge = touched && !suppressTouch && !ReferenceEquals(lastContact, candidate);
                // A moving wrench can sweep its pawl past the resting opposite hand.
                if(touchEdge && player.IsToolSwitch(candidate))
                    touchEdge=Vector3.Dot(finger-previousFinger,(candidate.transform.position-previousFinger).normalized)>.0005f;
                lastContact = touched ? candidate : null;
                if (!trigger && (!touched || !ReferenceEquals(candidate,pressedButton))) pressedButton = null;
                bool fire = press ? (triggerDown || touchEdge) && !ReferenceEquals(pressedButton,candidate) : gripDown;
                wantSelect = !hasSelection && candidate != null && fire;
                if (wantSelect && press) pressedButton = candidate;
                if (blocked && gripDown) Pulse(.12f,.085f);
                if (!press && wantSelect) awaitGrip = false;
                UpdateCue();
            }
            previousFinger=finger;
            if (canvasPointer) canvasPointer.enableUIInteraction = !menuVisible && accept && !hold && !EngineGripLatched && candidate == null;
            var held = hold ? interactablesSelected[0] : null;
            var sprayGrip=(held as WorkshopGrab)?.SprayGrip;
            bool beltTool = held!=null && player.IsBeltTool(held);
            bool tool=beltTool || sprayGrip;
            bool handle = held!=null && !(held is XRGrabInteractable);
            glove.Tool = sprayGrip ? sprayGrip : beltTool ? held.transform : null;
            glove.SprayGrip = sprayGrip;
            glove.SprayPull = sprayGrip && TriggerHeld;
            glove.Pose(tracked, grip || hold, hold && !tool && !handle,
                !hold && candidate is WorkshopPushButton, tracked && Down(thumbTouch), tracked && Down(indexTouch), Time.unscaledDeltaTime);
            if (!tracked && hasEverTracked && (!player.ServicingFirstSedan || (device!=null && HoldsPart))) ShowTrackingHint();
            else if (tracked && !player.ServicingFirstSedan && Time.unscaledTime < helpUntil)
                PutPrompt(left ? "X  •  Help" : "A  •  Help",transform.position + Vector3.up * .07f);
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
            int count = Physics.OverlapSphereNonAlloc((palm + finger) * .5f, .144f, nearby,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; ++i)
            {
                Collider col = nearby[i];
                if (!interactionManager.TryGetInteractableForCollider(col, out var target) || !player.Accepts(target)) continue;
                bool button = target is WorkshopPushButton;
                if (!(target is IXRSelectInteractable selectable)) continue;
                Vector3 probe = button ? finger : palm;
                Vector3 point = col.ClosestPoint(probe);
                float distance = Vector3.Distance(point, probe);
                if (distance > (button ? .055f : .083f)) continue;
                if(player.IsBeltTool(selectable) && !ClearGripPath(target.transform.position,palm)) continue;
                float score = distance;
                bool locked = !selectable.IsSelectableBy(this);
                if (locked) score += 1f;
                // The small thumb lever overlaps the ratchet body. Approach it with the opposite index finger.
                if (button && distance <= .011f) score -= .02f;
                if (score >= best) continue;
                best = score;
                candidate = target;
                candidateShape = col;
                contact = point;
                touched = button && distance <= .011f;
                blocked = locked;
            }
            if (candidate != null) return;
            if (!Physics.Raycast(AimRay,out var hit,1.75f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide)) return;
            if (!interactionManager.TryGetInteractableForCollider(hit.collider, out var pointed) ||
                !(pointed is WorkshopPushButton) || !player.Accepts(pointed) || player.IsToolSwitch(pointed)) return;
            candidate = pointed;
            contact = hit.point;
            remote = true;
            ray.SetPosition(0, finger);
            ray.SetPosition(1, contact);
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
            if (candidate == null || player.ServicingFirstSedan)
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
                cueUntil = Time.unscaledTime + 1.8f;
            }
            if (Time.unscaledTime > cueUntil) { prompt.gameObject.SetActive(false); gripDiagram.gameObject.SetActive(false); return; }
            bool button = candidate is WorkshopPushButton;
            PutPrompt(button ? (remote ? "Trigger" : "Touch") : (left ? "L  •  Grip" : "Grip  •  R"),
                transform.position + Vector3.up * .073f);
            gripDiagram.gameObject.SetActive(!button);
            if (!button)
            {
                gripDiagram.position = prompt.transform.position + prompt.transform.right * (left ? -.052f : .052f);
                gripDiagram.rotation = prompt.transform.rotation * Quaternion.Euler(-5,left ? 70 : -70,0);
            }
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
            PutPrompt(left ? "Bring left hand forward" : "Bring right hand forward",
                player.Head.TransformPoint(new Vector3(left ? -.14f : .14f, -.16f, .54f)));
        }

        void ClearCue()
        {
            if (pip) pip.gameObject.SetActive(false);
            if (ray) ray.enabled = false;
            if (outline) outline.enabled = false;
            if (prompt) prompt.gameObject.SetActive(false);
            if (gripDiagram) gripDiagram.gameObject.SetActive(false);
            lastPrompt = null;
        }
    }
}
