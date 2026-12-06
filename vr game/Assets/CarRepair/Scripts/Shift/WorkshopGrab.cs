using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CarRepair
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    public sealed class WorkshopGrab : XRGrabInteractable
    {
        static readonly HashSet<WorkshopGrab> droppedItems = new HashSet<WorkshopGrab>();
        internal static IEnumerable<WorkshopGrab> DroppedItems => droppedItems;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetDroppedRegistry() => droppedItems.Clear();

        public Func<bool> CanGrab { get; set; }
        public string LockedPrompt { get; set; }
        public Action<WorkshopGrab> Released { get; set; }
        public Action<WorkshopGrab> ReturnHome { get; set; }
        public bool AllowRayGrab { get; set; }
        public float MaxRayGrabDistance { get; set; } = 1.65f;
        public bool Held => isSelected;
        public bool Dropped { get; private set; }
        public bool Pulling { get; private set; }
        internal Transform SprayGrip { get; set; }

        bool pendingRelease;
        Pose releasedPose;
        WorkshopHandInteractor releasingHand;
        Rigidbody partBody;
        WorkshopPlayer cachedPlayer;

        // Smoothed release velocity while held so natural drops carry realistic momentum.
        Vector3 prevWorldPos, smoothVelocity;
        Quaternion prevWorldRot;
        Vector3 smoothAngular;
        bool hasPrevPose;

        // Parabolic no-bend Force-Pull state.
        WorkshopHandInteractor pullHand;
        Vector3 pullStartPos;
        Quaternion pullStartRot;
        float pullElapsed, pullDuration;

        // Drop clank rate limiting, anti-stuck timer, and subtle floor pickup beacon.
        float nextClankTime, trappedTime;
        Transform beacon, beaconDiamond;
        TMPro.TextMeshPro beaconLabel;

        protected override void Awake()
        {
            base.Awake();
            partBody = GetComponent<Rigidbody>();
            movementType = MovementType.Kinematic;
            useDynamicAttach = true;
            trackScale = false;
            throwOnDetach = false;
            retainTransformParent = true;
            selectMode = InteractableSelectMode.Single;
        }

        public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
            !Pulling && (interactorsSelecting.Contains(interactor) || CanGrab == null || CanGrab()) && base.IsSelectableBy(interactor);

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            pendingRelease = false;
            ClearDroppedState();
            CancelForcePull();
            if (!partBody) partBody = GetComponent<Rigidbody>();
            if (partBody)
            {
                if (!partBody.isKinematic)
                {
                    partBody.velocity = Vector3.zero;
                    partBody.angularVelocity = Vector3.zero;
                }
                partBody.isKinematic = true;
                partBody.useGravity = false;
            }
            hasPrevPose = false;
            smoothVelocity = Vector3.zero;
            smoothAngular = Vector3.zero;
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            if (args.isCanceled || !isActiveAndEnabled || isSelected) return;
            releasingHand = args.interactorObject as WorkshopHandInteractor;
            releasedPose = new Pose(transform.position, transform.rotation);
            pendingRelease = true;
        }

        public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase phase)
        {
            base.ProcessInteractable(phase);
            if (phase == XRInteractionUpdateOrder.UpdatePhase.Dynamic && isSelected)
            {
                float dt = Time.deltaTime;
                if (dt > 1e-4f)
                {
                    if (hasPrevPose)
                    {
                        Vector3 v = (transform.position - prevWorldPos) / dt;
                        smoothVelocity = Vector3.Lerp(smoothVelocity, Vector3.ClampMagnitude(v, 3.2f), .42f);
                        Quaternion dq = transform.rotation * Quaternion.Inverse(prevWorldRot);
                        dq.ToAngleAxis(out float angleDeg, out Vector3 axis);
                        if (angleDeg > 180f) angleDeg -= 360f;
                        Vector3 av = float.IsNaN(axis.x) || axis.sqrMagnitude < .001f
                            ? Vector3.zero
                            : axis.normalized * (angleDeg * Mathf.Deg2Rad / dt);
                        smoothAngular = Vector3.Lerp(smoothAngular, Vector3.ClampMagnitude(av, 7.5f), .38f);
                    }
                    prevWorldPos = transform.position;
                    prevWorldRot = transform.rotation;
                    hasPrevPose = true;
                }
                return;
            }
            if (phase != XRInteractionUpdateOrder.UpdatePhase.Late || !pendingRelease || isSelected) return;
            pendingRelease = false;
            MoveTo(releasedPose);
            Released?.Invoke(this);
            if (!Dropped && !Pulling && releasingHand && isActiveAndEnabled && transform.parent && partBody.isKinematic &&
                (transform.position - releasedPose.position).sqrMagnitude > .19f * .19f)
                releasingHand.ShowReturn(this);
            releasingHand = null;
        }

        public void DropFreely(WorkshopPlayer player = null)
        {
            if (isSelected) return;
            if (player) cachedPlayer = player;
            CancelForcePull();
            pendingRelease = false;
            if (!partBody) partBody = GetComponent<Rigidbody>();
            transform.SetParent(null, true);
            Dropped = true;
            trappedTime = 0f;
            droppedItems.Add(this);
            partBody.isKinematic = false;
            partBody.useGravity = true;
            partBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            partBody.drag = .45f;
            partBody.angularDrag = 2.4f;
            partBody.velocity = Vector3.ClampMagnitude(smoothVelocity * .78f, 3.0f);
            partBody.angularVelocity = Vector3.ClampMagnitude(smoothAngular * .65f, 6.5f);
            ShowBeacon(true);
        }

        internal bool BeginForcePull(WorkshopHandInteractor hand, WorkshopPlayer player = null)
        {
            if (!hand || (!Dropped && !AllowRayGrab) || isSelected || Pulling || !isActiveAndEnabled) return false;
            if (player) cachedPlayer = player;
            ClearDroppedState();
            Pulling = true;
            pullHand = hand;
            pullStartPos = transform.position;
            pullStartRot = transform.rotation;
            pullElapsed = 0f;
            float dist = Vector3.Distance(pullStartPos, hand.transform.position);
            pullDuration = Mathf.Clamp(.14f + dist * .045f, .16f, .28f);
            if (!partBody) partBody = GetComponent<Rigidbody>();
            if (!partBody.isKinematic)
            {
                partBody.velocity = Vector3.zero;
                partBody.angularVelocity = Vector3.zero;
            }
            partBody.isKinematic = true;
            partBody.useGravity = false;
            WorkshopAtmosphere.PlayForcePull();
            hand.Pulse(.18f, .04f);
            return true;
        }

        void CancelForcePull()
        {
            Pulling = false;
            pullHand = null;
        }

        public static void RecallAllDropped()
        {
            if (droppedItems.Count == 0) return;
            var snapshot = new List<WorkshopGrab>(droppedItems);
            for (int i = 0; i < snapshot.Count; i++)
            {
                var item = snapshot[i];
                if (!item || item.Held) continue;
                item.CancelForcePull();
                item.ClearDroppedState();
                item.ReturnHome?.Invoke(item);
            }
        }

        void Update()
        {
            if (Pulling)
            {
                UpdateForcePull();
                return;
            }
            if (!Dropped) return;
            if (beacon)
            {
                float bob = .155f + Mathf.Sin(Time.unscaledTime * 4.5f) * .022f;
                beacon.position = transform.position + Vector3.up * bob;
                if (beaconLabel)
                {
                    string pullTxt = WorkshopLocale.Tr("Grip · Pull", "侧握键 · 隔空吸回");
                    if (beaconLabel.text != pullTxt) beaconLabel.text = pullTxt;
                    if (!cachedPlayer) cachedPlayer = FindObjectOfType<WorkshopPlayer>();
                    if (cachedPlayer && cachedPlayer.Head)
                    {
                        var away = beaconLabel.transform.position - cachedPlayer.Head.position;
                        if (away.sqrMagnitude > .001f)
                            beaconLabel.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
                    }
                }
                if (beaconDiamond) beaconDiamond.localRotation = Quaternion.Euler(45f, Time.unscaledTime * 110f, 45f);
            }
            if (!cachedPlayer) cachedPlayer = FindObjectOfType<WorkshopPlayer>();
            if (cachedPlayer && cachedPlayer.TryKeepDroppedToolSafe(transform.position, out var safePos))
            {
                transform.position = safePos;
                if (partBody && !partBody.isKinematic)
                {
                    partBody.position = safePos;
                    var v = partBody.velocity;
                    if (v.y < 0f) v.y = 0f;
                    partBody.velocity = new Vector3(v.x * .55f, Mathf.Max(v.y, .35f), v.z * .55f);
                }
                trappedTime += Time.unscaledDeltaTime;
                if (trappedTime > 1.25f && ReturnHome != null)
                {
                    ClearDroppedState();
                    ReturnHome(this);
                }
            }
            else trappedTime = 0f;
        }

        void UpdateForcePull()
        {
            if (!pullHand || !pullHand.Tracked || pullHand.HoldsPart ||
                (cachedPlayer && (cachedPlayer.PanelOpen || cachedPlayer.Suspended)))
            {
                CancelForcePull();
                DropFreely(cachedPlayer);
                return;
            }
            pullElapsed += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(pullElapsed / pullDuration);
            float eased = u * u * (3f - 2f * u);
            var handAttach = pullHand.GetAttachTransform(this);
            Vector3 targetPos = handAttach ? handAttach.position : pullHand.transform.position;
            Quaternion targetRot = handAttach ? handAttach.rotation : pullHand.transform.rotation;
            if (attachTransform)
            {
                targetRot = targetRot * Quaternion.Inverse(attachTransform.localRotation);
                targetPos -= targetRot * attachTransform.localPosition;
            }
            float dist = Vector3.Distance(pullStartPos, targetPos);
            float arcHeight = Mathf.Clamp(dist * .20f, .07f, .38f);
            Vector3 pos = Vector3.Lerp(pullStartPos, targetPos, eased) + Vector3.up * (Mathf.Sin(u * Mathf.PI) * arcHeight);
            Quaternion rot = Quaternion.Slerp(pullStartRot, targetRot, eased);
            MoveTo(new Pose(pos, rot));

            if (u >= 1f)
            {
                var catcher = pullHand;
                CancelForcePull();
                MoveTo(new Pose(targetPos, targetRot));
                catcher.AcceptForcePulled(this);
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!Dropped || Time.unscaledTime < nextClankTime) return;
            float speed = collision.relativeVelocity.magnitude;
            if (speed < .32f) return;
            nextClankTime = Time.unscaledTime + .18f;
            WorkshopAtmosphere.PlayToolDrop(speed);
        }

        void ShowBeacon(bool show)
        {
            if (show && !beacon)
            {
                var host = WorkshopProps.Node(null, "Dropped tool beacon", transform.position + Vector3.up * .16f);
                host.layer = 2;
                var ring = WorkshopProps.Box(host.transform, "Beacon diamond", Vector3.zero, new Vector3(.036f, .036f, .036f), WorkshopMenuStyle.TealAccent);
                ring.layer = 2;
                var col = ring.GetComponent<Collider>();
                if (col) { col.enabled = false; Destroy(col); }
                ring.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
                beaconDiamond = ring.transform;
                var r = ring.GetComponent<Renderer>();
                r.sharedMaterial = WorkshopToolModels.LedLens(true);
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                var stem = WorkshopProps.Box(host.transform, "Beacon stem", new Vector3(0f, -.058f, 0f), new Vector3(.004f, .085f, .004f), WorkshopMenuStyle.TealAccent);
                stem.layer = 2;
                var scol = stem.GetComponent<Collider>();
                if (scol) { scol.enabled = false; Destroy(scol); }
                var sr = stem.GetComponent<Renderer>();
                sr.sharedMaterial = WorkshopToolModels.AnodizedCyan;
                sr.shadowCastingMode = ShadowCastingMode.Off;
                sr.receiveShadows = false;
                beaconLabel = WorkshopProps.Label(host.transform, WorkshopLocale.Tr("Grip · Pull", "侧握键 · 隔空吸回"), new Vector3(0f, .046f, 0f), .017f);
                beaconLabel.fontStyle = TMPro.FontStyles.Bold;
                beaconLabel.color = new Color32(158, 242, 232, 255);
                WorkshopLocale.Apply(beaconLabel);
                beacon = host.transform;
            }
            if (beacon) beacon.gameObject.SetActive(show);
        }

        void ClearDroppedState()
        {
            Dropped = false;
            trappedTime = 0f;
            droppedItems.Remove(this);
            ShowBeacon(false);
        }

        public void Dock(Transform parent, Vector3 localPos, Quaternion localRotation)
        {
            pendingRelease = false;
            CancelForcePull();
            ClearDroppedState();
            if (!partBody) partBody = GetComponent<Rigidbody>();
            if (!partBody.isKinematic)
            {
                partBody.velocity = Vector3.zero;
                partBody.angularVelocity = Vector3.zero;
            }
            partBody.isKinematic = true;
            partBody.useGravity = false;
            transform.SetParent(parent, false);
            transform.SetLocalPositionAndRotation(localPos, localRotation);
        }

        void MoveTo(Pose pose)
        {
            if (!partBody) partBody = GetComponent<Rigidbody>();
            if (!partBody.isKinematic)
            {
                partBody.velocity = Vector3.zero;
                partBody.angularVelocity = Vector3.zero;
            }
            partBody.isKinematic = true;
            partBody.useGravity = false;
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            partBody.position = pose.position;
            partBody.rotation = pose.rotation;
            SetTargetPose(pose);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            CancelForcePull();
            ClearDroppedState();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            droppedItems.Remove(this);
            if (beacon) Destroy(beacon.gameObject);
        }
    }
}
