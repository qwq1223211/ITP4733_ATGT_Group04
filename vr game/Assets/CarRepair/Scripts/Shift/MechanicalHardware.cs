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
        internal int Steps => state.Steps;
        readonly Vector3 start;
        public bool Enabled = true;
        public bool FixedStud;
        public bool? SuggestedLoosen;
        public Func<bool,bool> AllowsTurn;
        public bool HasTorqueGauge;
        float triggerDriveTimer;

        public SocketFastener(Transform parent, string name, Vector3 local, MechanicalBolt state)
        {
            this.state = state;
            Socket = MechanicalHardware.Anchor(parent, name, local);
            var washer = Cylinder(Socket, "Captive washer", Vector3.zero, new Vector3(.042f,.003f,.042f), MechanicalHardware.Iron);
            washer.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;
            Head = Cylinder(Socket, "Socket head", Vector3.up * .012f, new Vector3(.028f,.010f,.028f), MechanicalHardware.Steel).transform;
            Head.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.ChromeSteel;
            // Subtle flush mechanic's torque-seal witness marks that rotate cleanly with bolt travel.
            var wRef = Box(Socket, "Witness reference", new Vector3(0,.0035f,.0165f), new Vector3(.0032f,.0016f,.0055f), MechanicalHardware.Orange);
            wRef.GetComponent<Collider>().enabled = false;
            var wStripe = Box(Head, "Witness stripe", new Vector3(0,1.02f,.14f), new Vector3(.11f,.06f,.28f), MechanicalHardware.Orange);
            wStripe.GetComponent<Collider>().enabled = false;
            start = Head.localPosition;
            Draw();
        }

        public bool Turn(bool loosen)
        {
            if (FixedStud || (AllowsTurn != null && !AllowsTurn(loosen))) return false;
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
            float near=.17f, best=.108f;
            foreach(var bolt in fasteners)
            {
                if (!bolt.Enabled || !bolt.Socket.gameObject.activeInHierarchy) continue;
                float distance=Vector3.Distance(tool.position,bolt.Head.position+bolt.Socket.up*.008f);
                if (distance<near) { nearest=bolt; near=distance; }
                bool alreadySeated=bolt==engaged;
                if (bolt.FixedStud || distance>=best || distance>=(alreadySeated ? .108f : .090f) ||
                    Vector3.Dot(tool.up,bolt.Socket.up)<(alreadySeated ? .24f : .30f)) continue;
                candidate=bolt; best=distance;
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
            // so the player is never blocked by forgetting the tiny thumb pawl!
            if (engaged.SuggestedLoosen.HasValue)
                loosen = engaged.SuggestedLoosen.Value;
            shop.Player.SeatRatchet(engaged.Head);
            float gap=Vector3.Distance(tool.position,engaged.Head.position+engaged.Socket.up*.008f);
            if (gap>.068f || Vector3.Dot(tool.up,engaged.Socket.up)<.28f)
            {
                stroke.Reset();
                engaged.triggerDriveTimer=0f;
                engaged.Draw();
                feedback.Show(engaged.Socket,tool,shop.Player.Head,WorkshopLocale.Tr("Seat socket on bolt","套筒对准螺母"),0);
                return;
            }
            var axis=engaged.Socket.InverseTransformDirection(tool.right);
            bool drive=false;
            if(axis.x*axis.x+axis.z*axis.z>=.06f)
                drive=stroke.Sample(Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg,loosen);
            float sign=loosen ? -1 : 1;
            bool atLimit=loosen ? engaged.state.Steps==0 : engaged.state.Tight;
            // Tight footwell / wheel-arch ergonomic assist: while seated on a bolt, holding Trigger ALSO drives a smooth ratchet detent!
            if (!atLimit && !drive && shop.Player.RatchetTrigger)
            {
                engaged.triggerDriveTimer += Time.deltaTime;
                if (engaged.triggerDriveTimer >= .24f)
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
            string message=reverse ? (loosen ? WorkshopLocale.Tr("Flip pawl to TIGHTEN","拨动换向拨片至「拧紧」") : WorkshopLocale.Tr("Flip pawl to LOOSEN","拨动换向拨片至「松开」")) :
                atLimit ? (loosen ? WorkshopLocale.Tr("Fully loose","已完全松开") : WorkshopLocale.Tr("Fully tight","已完全拧紧")) :
                returning ? WorkshopLocale.Tr("Swing back / Hold Trigger","回摆 或 按扳机") : (loosen ? WorkshopLocale.Tr("Twist / Hold Trigger to loosen","摆手 或 按扳机松开") : WorkshopLocale.Tr("Twist / Hold Trigger to tighten","摆手 或 按扳机拧紧"));
            float partialFrac = Mathf.Max(stroke.Fraction, Mathf.Clamp01(engaged.triggerDriveTimer / .24f));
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
            float position=Mathf.Clamp(state.Steps+partial,0,2);
            Head.localPosition = start + Vector3.up * ((2 - position) * .007f);
            Head.localRotation = Quaternion.Euler(0, position * 29f, 0);
        }
    }
}
