using System;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    /// <summary>
    /// Declarative two-state mechanical latch, harness connector, drain valve, or hinged assembly trigger.
    /// Encapsulates XRI trigger collider registration, prerequisite gating, bilingual prompts, and pose interpolation.
    /// </summary>
    public sealed class LatchConnectorNode
    {
        readonly WorkshopShift shift;
        public readonly GameObject Root;
        public readonly WorkshopPushButton ButtonControl;
        public Transform HingeTarget { get; set; }

        Pose engagedLocalPose;
        Pose releasedLocalPose;
        bool usePoseSwap;

        public bool Engaged { get; private set; }
        public Func<bool, bool> AllowsToggle { get; set; }
        public Func<bool, string> BlockedReason { get; set; }
        public Func<bool, string> PromptSelector { get; set; }
        public Action<bool> StateChanged { get; set; }
        public Func<bool> ShouldGlow { get; set; }

        sealed class LatchBreathingHalo : MonoBehaviour
        {
            public LatchConnectorNode Owner;
            public LineRenderer Ring;
            void LateUpdate()
            {
                if (Owner == null || !Ring) return;
                bool show = Owner.ButtonControl && Owner.ButtonControl.enabled &&
                    Owner.ShouldGlow != null && Owner.ShouldGlow() &&
                    (Owner.AllowsToggle == null || Owner.AllowsToggle(!Owner.Engaged));
                if (Ring.enabled != show) Ring.enabled = show;
                if (show)
                {
                    float w = .0026f + .0018f * (.5f + .5f * Mathf.Sin(Time.unscaledTime * 4.8f));
                    Ring.startWidth = Ring.endWidth = w;
                    Ring.sharedMaterial = Owner.Engaged ? SocketFastener.AmberGlow : OverhaulPartLibrary.DashGreenGlow;
                }
            }
        }

        public LatchConnectorNode(WorkshopShift owner, GameObject buttonHost, bool startEngaged, float maxRayDistance = 1.85f)
        {
            shift = owner;
            Root = buttonHost;
            Engaged = startEngaged;

            bool wasActive = buttonHost.activeSelf;
            buttonHost.SetActive(false);
            var col = buttonHost.GetComponent<Collider>();
            if (!col)
            {
                var box = buttonHost.AddComponent<BoxCollider>();
                box.size = new Vector3(.055f, .045f, .055f);
                box.isTrigger = true;
                col = box;
            }
            else
            {
                col.isTrigger = true;
            }

            ButtonControl = Button(buttonHost, HandleClick);
            ButtonControl.MaxRayDistance = maxRayDistance;
            ButtonControl.PromptProvider = ResolvePrompt;
            ButtonControl.colliders.Clear();
            ButtonControl.colliders.Add(col);

            var haloGo = new GameObject("Latch breathing halo") { layer = 2 };
            haloGo.transform.SetParent(buttonHost.transform, false);
            haloGo.transform.localPosition = Vector3.up * .008f;
            var lr = haloGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 18;
            lr.positionCount = segs;
            lr.startWidth = lr.endWidth = .0030f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = SocketFastener.AmberGlow;
            for (int i = 0; i < segs; i++)
            {
                float a = i * Mathf.PI * 2f / segs;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * .034f, 0f, Mathf.Sin(a) * .034f));
            }
            lr.enabled = false;
            var driver = haloGo.AddComponent<LatchBreathingHalo>();
            driver.Owner = this;
            driver.Ring = lr;

            buttonHost.SetActive(wasActive);
        }

        public static LatchConnectorNode CreateBevelKey(WorkshopShift owner, Transform parent, string name,
            Vector3 localPos, Quaternion localRot, Vector3 size, Material material, bool startEngaged, float maxRayDistance = 2.1f)
        {
            var go = Box(parent, name, localPos, size, Color.white);
            go.transform.localRotation = localRot;
            go.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            if (material) go.GetComponent<Renderer>().sharedMaterial = material;
            go.GetComponent<BoxCollider>().isTrigger = true;
            return new LatchConnectorNode(owner, go, startEngaged, maxRayDistance);
        }

        public LatchConnectorNode BindLocalPoseSwap(Transform movingTarget, Pose whenEngaged, Pose whenReleased)
        {
            HingeTarget = movingTarget;
            engagedLocalPose = whenEngaged;
            releasedLocalPose = whenReleased;
            usePoseSwap = true;
            ApplyVisualPose();
            return this;
        }

        public void SetEngagedImmediate(bool engaged, bool notify = false)
        {
            Engaged = engaged;
            ApplyVisualPose();
            if (notify) StateChanged?.Invoke(Engaged);
        }

        public bool Toggle()
        {
            bool next = !Engaged;
            if (AllowsToggle != null && !AllowsToggle(next))
            {
                string reason = BlockedReason != null ? BlockedReason(next) : null;
                if (!string.IsNullOrEmpty(reason))
                    shift?.Inform(reason);
                return false;
            }
            Engaged = next;
            ApplyVisualPose();
            if (shift && shift.Player)
                shift.Player.Pulse(Root.transform, .25f, .04f);
            WorkshopAtmosphere.PlayHoodClunk();
            StateChanged?.Invoke(Engaged);
            return true;
        }

        void HandleClick() => Toggle();

        string ResolvePrompt()
        {
            if (AllowsToggle != null && !AllowsToggle(!Engaged) && BlockedReason != null)
            {
                string locked = BlockedReason(!Engaged);
                if (!string.IsNullOrEmpty(locked)) return locked;
            }
            return PromptSelector != null ? PromptSelector(Engaged) : null;
        }

        void ApplyVisualPose()
        {
            if (!usePoseSwap || !HingeTarget) return;
            var p = Engaged ? engagedLocalPose : releasedLocalPose;
            HingeTarget.SetLocalPositionAndRotation(p.position, p.rotation);
        }
    }
}
