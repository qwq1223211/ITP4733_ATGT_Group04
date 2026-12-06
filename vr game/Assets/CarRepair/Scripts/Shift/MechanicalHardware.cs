using System;
using TMPro;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    internal static class MechanicalHardware
    {
        internal static Mesh MakeHexHead()
        {
            return UnityEngine.Object.Instantiate(WorkshopToolModels.BuildAcornLugNutMesh());
        }

        public static readonly Color Steel = new Color32(155, 167, 174, 255);
        public static readonly Color Iron = new Color32(54, 64, 69, 255);
        public static readonly Color Enamel = new Color32(45, 102, 108, 255);
        public static readonly Color Orange = new Color32(245, 155, 53, 255);
        public static readonly Color Aqua = new Color32(63, 210, 182, 255);
        public static readonly Color Rubber = new Color32(34, 40, 43, 255);

        public static Transform Anchor(Transform parent, string name, Vector3 local)
            => Node(parent, name, local).transform;

        public static GameObject Pad(Transform parent, string name, Vector3 pos, Vector3 size, Color color, Action click)
        {
            var root = Anchor(parent, name, pos);
            var face = Box(root, name + " surface", Vector3.zero, size, color);
            Button(face, click);
            var label = Label(root, name, Vector3.up * (size.y / 2 + .001f), .022f);
            label.transform.localRotation = Quaternion.Euler(70, 0, 0);
            return root.gameObject;
        }

        public static Transform Find(Transform root, string name)
        {
            if (root)
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t;
            return null;
        }

        public static Bounds VisualBounds(Transform source)
        {
            bool any = false;
            var bounds = new Bounds(source.position, Vector3.zero);
            foreach (var renderer in source.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!IsVisual(renderer, source)) continue;
                var mesh = renderer.GetComponent<MeshFilter>();
                if (!mesh || !mesh.sharedMesh) continue;
                var local = mesh.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = local.center + Vector3.Scale(local.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var point = renderer.transform.TransformPoint(corner);
                    if (any) bounds.Encapsulate(point);
                    else { any = true; bounds = new Bounds(point, Vector3.zero); }
                }
            }
            return bounds;
        }

        static bool IsVisual(MeshRenderer renderer, Transform source)
        {
            if (!renderer.enabled) return false;
            for (var t = renderer.transform; t && t != source; t = t.parent)
                if (!t.gameObject.activeSelf) return false;
            return true;
        }

        // Reuse the detailed optimized FBX geometry without cloning its old task or colliders.
        public static void CopyVisuals(Transform source, Transform container)
        {
            foreach (var renderer in source.GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh || !IsVisual(renderer, source)) continue;
                var part = new GameObject(renderer.name, typeof(MeshFilter), typeof(MeshRenderer));
                part.transform.SetPositionAndRotation(renderer.transform.position, renderer.transform.rotation);
                part.transform.localScale = renderer.transform.lossyScale;
                part.transform.SetParent(container, true);
                part.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                part.GetComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            }
        }

        public static void OutlineHole(Transform parent, Vector3 center)
        {
            const int sides = 10;
            const float radius = .022f;
            for (int i = 0; i < sides; i++)
            {
                float a = i * 360f / sides;
                var radial = Quaternion.Euler(0, a, 0) * Vector3.forward;
                var segment = Box(parent, "Stamped eye", center + radial * radius,
                    new Vector3(.016f, .011f, .012f), Steel);
                segment.transform.localRotation = Quaternion.Euler(0, a, 0);
                segment.GetComponent<Collider>().enabled = false;
            }
        }
    }

    public sealed class SocketFastener
    {
        // The handle on the outer filter mount runs lengthwise inside the fender lip.
        public static Vector3 HandleDirection(Transform socket, Vector3 bay, Vector3 viewer)
        {
            float side = viewer.x >= bay.x ? 1f : -1f;
            var direction = Vector3.right * side;
            if ((socket.position.x - bay.x) * side > .46f)
            {
                float along = viewer.z >= socket.position.z ? 1f : -1f;
                direction = Vector3.forward * (along * .94f) - direction * .34f;
            }
            return Vector3.ProjectOnPlane(direction,socket.up).normalized;
        }

        readonly MechanicalBolt state;
        public readonly Transform Socket;
        internal readonly Transform Head;
        public int Steps => state.Steps;
        public int MaxSteps => state.MaxSteps;
        public bool IsTight => state.Tight;
        public bool IsLoose => state.Loose;
        readonly Vector3 start;
        readonly Quaternion startRot;
        readonly bool hideHeadWhenLoose;
        public bool Enabled = true;
        public bool FixedStud;
        public bool? SuggestedLoosen;
        public Func<bool,bool> AllowsTurn;
        public Action<bool> BlockedTurn;
        public bool HasTorqueGauge;
        readonly LineRenderer guideHalo;
        float triggerDriveTimer;

        public SocketFastener(Transform parent, string name, Vector3 local, MechanicalBolt state)
        {
            this.state = state;
            Socket = MechanicalHardware.Anchor(parent, name, local);
            var washer = Cylinder(Socket, "Captive washer", Vector3.zero, new Vector3(.042f,.003f,.042f), MechanicalHardware.Iron);
            var washerCol = washer.GetComponent<Collider>();
            if (washerCol) washerCol.enabled = false;
            washer.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;
            Head = Cylinder(Socket, "Socket head", Vector3.up * .012f, new Vector3(.028f,.010f,.028f), MechanicalHardware.Steel).transform;
            var headCol = Head.GetComponent<Collider>();
            if (headCol) headCol.enabled = false;
            Head.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.ChromeSteel;
            var wRef = Box(Socket, "Witness reference", new Vector3(0,.0035f,.0165f), new Vector3(.0032f,.0016f,.0055f), MechanicalHardware.Orange);
            wRef.GetComponent<Collider>().enabled = false;
            var wStripe = Box(Head, "Witness stripe", new Vector3(0,1.02f,.14f), new Vector3(.11f,.06f,.28f), MechanicalHardware.Orange);
            wStripe.GetComponent<Collider>().enabled = false;
            start = Head.localPosition;
            startRot = Quaternion.identity;
            guideHalo = BuildBoltHalo(Socket);
            Draw();
        }

        /// <summary>Wraps an existing vehicle/FBX bolt or nut visual at a socket anchor without duplicating geometry.</summary>
        public SocketFastener(Transform socketAnchor, Transform existingHeadVisual, MechanicalBolt state, bool hideWhenFullyLoose = false)
        {
            this.state = state;
            Socket = socketAnchor;
            Head = existingHeadVisual ? existingHeadVisual : MechanicalHardware.Anchor(socketAnchor, "Socket head", Vector3.up * .010f);
            if (Head.parent != Socket) Head.SetParent(Socket, true);
            start = Head.localPosition;
            startRot = Head.localRotation;
            hideHeadWhenLoose = hideWhenFullyLoose;
            guideHalo = BuildBoltHalo(Socket);
            Draw();
        }

        static Material sharedAmberGlow;
        internal static Material AmberGlow
        {
            get
            {
                if (!sharedAmberGlow)
                {
                    var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
                    sharedAmberGlow = new Material(sh) { name = "BreathingAmberGlow" };
                    Color c = new Color(1f, .68f, .16f, 1f);
                    if (sharedAmberGlow.HasProperty("_BaseColor")) sharedAmberGlow.SetColor("_BaseColor", c);
                    if (sharedAmberGlow.HasProperty("_Color")) sharedAmberGlow.SetColor("_Color", c);
                }
                return sharedAmberGlow;
            }
        }

        static LineRenderer BuildBoltHalo(Transform socket)
        {
            if (!socket) return null;
            var go = new GameObject("Bolt breathing halo") { layer = 2 };
            go.transform.SetParent(socket, false);
            go.transform.localPosition = Vector3.up * .005f;
            go.transform.localRotation = Quaternion.identity;
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 18;
            lr.positionCount = segs;
            lr.startWidth = lr.endWidth = .0030f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = AmberGlow;
            for (int i = 0; i < segs; i++)
            {
                float a = i * Mathf.PI * 2f / segs;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * .026f, 0f, Mathf.Sin(a) * .026f));
            }
            lr.enabled = false;
            return lr;
        }

        public void RefreshBreathingHalo()
        {
            if (!guideHalo) return;
            bool active = Enabled && !FixedStud && Socket && Socket.gameObject.activeInHierarchy && SuggestedLoosen.HasValue;
            if (active)
            {
                bool wantLoose = SuggestedLoosen.Value;
                bool incomplete = wantLoose ? !IsLoose : !IsTight;
                if (incomplete && AllowsTurn != null && !AllowsTurn(wantLoose)) incomplete = false;
                active = incomplete;
                if (active)
                {
                    float w = .0026f + .0018f * (.5f + .5f * Mathf.Sin(Time.unscaledTime * 4.8f));
                    guideHalo.startWidth = guideHalo.endWidth = w;
                    guideHalo.sharedMaterial = wantLoose ? AmberGlow : OverhaulPartLibrary.DashGreenGlow;
                }
            }
            if (guideHalo.enabled != active) guideHalo.enabled = active;
        }

        public void SetTightImmediate(bool tight)
        {
            state.SetTightImmediate(tight);
            Draw();
        }

        public bool Turn(bool loosen)
        {
            if (FixedStud) return false;
            if (AllowsTurn != null && !AllowsTurn(loosen))
            {
                BlockedTurn?.Invoke(loosen);
                return false;
            }
            bool changed = state.Turn(loosen);
            Draw();
            return changed;
        }

        internal static void Disengage(ref SocketFastener engaged,RatchetStroke stroke)
        {
            engaged?.Draw();
            engaged=null;
            stroke.Reset();
        }

        internal static void SampleTool(WorkshopShift shop, System.Collections.Generic.IReadOnlyList<SocketFastener> fasteners,
            ref SocketFastener engaged, RatchetStroke stroke, PartAudio fx, Action<SocketFastener> changed)
        {
            var tool = shop.Player.RatchetTip;
            if (!shop.Player.RatchetHeld || !tool) { Disengage(ref engaged,stroke); return; }
            SamplePose(shop,fasteners,ref engaged,stroke,fx,changed,tool,shop.Player.Loosen);
        }

        internal static void SamplePose(WorkshopShift shop, System.Collections.Generic.IReadOnlyList<SocketFastener> fasteners,
            ref SocketFastener engaged, RatchetStroke stroke, PartAudio fx, Action<SocketFastener> changed,
            Transform tool, bool loosen)
        {
            SocketFastener nearest=null, candidate=null;
            float near=.19f, best=.148f;
            bool triggerHeld = shop.Player.RatchetTrigger;
            // Wrench-grade sticky bolt lock: if the player already seated on a bolt and is actively holding Trigger
            // (and the bolt has not yet reached its limit), NEVER let an adjacent bolt steal the lock while within 14.5cm!
            if (engaged != null && engaged.Enabled && !engaged.FixedStud && engaged.Socket && engaged.Socket.gameObject.activeInHierarchy)
            {
                bool engLoosen = engaged.SuggestedLoosen ?? loosen;
                bool engAtLimit = engLoosen ? engaged.state.Steps == 0 : engaged.state.Tight;
                float engDist = Vector3.Distance(tool.position, engaged.Head.position + engaged.Socket.up * .008f);
                float engDot = Vector3.Dot(tool.up, engaged.Socket.up);
                if (triggerHeld && !engAtLimit && engDist < .145f && engDot >= -.08f)
                {
                    candidate = engaged;
                    best = engDist;
                }
            }
            if (candidate == null)
            {
                foreach(var bolt in fasteners)
                {
                    if (!bolt.Enabled || !bolt.Socket.gameObject.activeInHierarchy) continue;
                    float distance=Vector3.Distance(tool.position,bolt.Head.position+bolt.Socket.up*.008f);
                    if (distance<near) { nearest=bolt; near=distance; }
                    bool alreadySeated=bolt==engaged;
                    // Generous hysteresis: engage at <=10.5cm, stay magnetically locked up to 14.5cm & wide wrist tilt
                    // with -4.5cm sticky bias on the currently seated bolt so dense lug/valve-cover clusters never chatter!
                    float limitDist = alreadySeated ? .145f : .105f;
                    float limitDot  = alreadySeated ? -.08f : .16f;
                    float scoreDist = alreadySeated ? Mathf.Max(0f, distance - .045f) : distance;
                    if (bolt.FixedStud || scoreDist>=best || distance>=limitDist ||
                        Vector3.Dot(tool.up,bolt.Socket.up)<limitDot) continue;
                    candidate=bolt; best=scoreDist;
                }
            }
            if (candidate!=engaged)
            {
                if (engaged!=null) { engaged.triggerDriveTimer=0f; engaged.Draw(); }
                engaged=candidate; stroke.Reset();
                if (engaged!=null) { engaged.triggerDriveTimer=0f; fx?.PlayGrab(); shop.Player.Pulse(engaged.Socket,.23f,.045f); }
            }
            var feedback=shop.Player.SocketFeedback;
            if (engaged==null)
            {
                if(nearest!=null) feedback.Show(nearest.Socket,tool,shop.Player.Head,
                    nearest.FixedStud ? WorkshopLocale.Tr("Fixed stud","固定螺柱") : WorkshopLocale.Tr("Seat socket on bolt","套筒对准螺母"),0);
                return;
            }
            // Match Car #1's intuitive ratchet UX: automatically drive in the active disassembly/reassembly direction
            // and keep the physical reversing pawl & handle label in sync so visuals never contradict action.
            if (engaged.SuggestedLoosen.HasValue)
            {
                loosen = engaged.SuggestedLoosen.Value;
                shop.Player.SyncRatchetDirection(loosen);
            }
            shop.Player.SeatRatchet(engaged.Head);
            var axis=engaged.Socket.InverseTransformDirection(tool.right);
            bool drive=false;
            if(axis.x*axis.x+axis.z*axis.z>=.04f)
                drive=stroke.Sample(Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg,loosen);
            float sign=loosen ? -1 : 1;
            bool atLimit=loosen ? engaged.state.Steps==0 : engaged.state.Tight;
            // Smooth continuous Trigger drive while seated (snappy 0.13s per detent) in addition to natural wrist swinging!
            if (!atLimit && !drive && shop.Player.RatchetTrigger)
            {
                engaged.triggerDriveTimer += Time.deltaTime;
                if (engaged.triggerDriveTimer >= .13f)
                {
                    engaged.triggerDriveTimer = 0f;
                    drive = true;
                }
            }
            else if (!shop.Player.RatchetTrigger)
            {
                engaged.triggerDriveTimer = 0f;
            }
            bool returning=stroke.OnReturnStroke;
            bool reverse = engaged.SuggestedLoosen.HasValue && engaged.SuggestedLoosen.Value != loosen;
            string message=reverse ? (loosen ? WorkshopLocale.Tr("Flip pawl → TIGHTEN","拨片切至「拧紧」") : WorkshopLocale.Tr("Flip pawl → LOOSEN","拨片切至「松开」")) :
                atLimit ? (loosen ? WorkshopLocale.Tr("Loose ✓","已松开 ✓") : WorkshopLocale.Tr("Tight ✓","已拧紧 ✓")) :
                returning ? WorkshopLocale.Tr("Swing back / Trigger","回摆 / 按扳机") : (loosen ? WorkshopLocale.Tr("Twist / Hold Trigger","摆手 / 按住扳机") : WorkshopLocale.Tr("Twist / Hold Trigger","摆手 / 按住扳机"));
            float partialFrac = Mathf.Max(stroke.Fraction, Mathf.Clamp01(engaged.triggerDriveTimer / .13f));
            float sweep=(atLimit || reverse) ? 0 : sign*(returning ? -RatchetStroke.ReturnAngle : RatchetStroke.DriveAngle)*Mathf.Max(.25f,1-partialFrac);
            if (!engaged.HasTorqueGauge || reverse)
                feedback.Show(engaged.Socket,tool,shop.Player.Head,message,sweep,reverse ? shop.Player.RatchetLever : null);
            if (atLimit)
            {
                engaged.triggerDriveTimer=0f;
                engaged.Draw();
                return;
            }
            if (!drive)
            {
                engaged.Draw(atLimit || returning ? 0 : sign*partialFrac);
                if (stroke.Returned) { fx?.PlayRelease(); WorkshopAtmosphere.PlayRatchetClick(); }
                return;
            }
            if (engaged.Turn(loosen))
            {
                if (shop.Run.HasUpgrade(ToolUpgrade.SpeedRatchet)) engaged.Turn(loosen);
                WorkshopAtmosphere.PlayRatchetClick();
                fx?.PlaySocketIn(); shop.Player.Pulse(engaged.Socket,.35f,.05f);
                changed?.Invoke(engaged);
            }
            else { fx?.PlayError(); shop.Player.Pulse(engaged.Socket,.13f,.035f); }
        }

        void Draw(float partial=0)
        {
            if (!Head || !Socket) return;
            float max = state.MaxSteps;
            float position = Mathf.Clamp(state.Steps + partial, 0f, max);
            Head.localPosition = start + Vector3.up * ((max - position) * .007f);
            Head.localRotation = startRot * Quaternion.Euler(0f, position * 29f, 0f);
            if (hideHeadWhenLoose)
                Head.gameObject.SetActive(state.Steps > 0 || Mathf.Abs(partial) > .01f);
        }
    }
}
