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
            var mesh=new Mesh {name="Forged hex head"};
            var points=new System.Collections.Generic.List<Vector3>();
            var indices=new System.Collections.Generic.List<int>();
            for(int side=0;side<6;side++)
            {
                float a=side*Mathf.PI/3f,b=(side+1)*Mathf.PI/3f;
                var r=new Vector3(Mathf.Cos(a)*.5f,0,Mathf.Sin(a)*.5f);
                var t=new Vector3(Mathf.Cos(b)*.5f,0,Mathf.Sin(b)*.5f);
                int v=points.Count;
                points.AddRange(new[]{r-Vector3.up,r+Vector3.up,t+Vector3.up,t-Vector3.up,Vector3.up,t+Vector3.up,r+Vector3.up});
                indices.AddRange(new[]{v,v+1,v+2,v,v+2,v+3,v+4,v+5,v+6});
            }
            mesh.SetVertices(points); mesh.SetTriangles(indices,0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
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

        public SocketFastener(Transform parent, string name, Vector3 local, MechanicalBolt state)
        {
            this.state = state;
            Socket = MechanicalHardware.Anchor(parent, name, local);
            Cylinder(Socket, "Captive washer", Vector3.zero, new Vector3(.045f,.003f,.045f), MechanicalHardware.Iron);
            Head = Cylinder(Socket, "Socket head", Vector3.up * .012f, new Vector3(.027f,.009f,.027f), MechanicalHardware.Steel).transform;
            // Paint on the head rotates with its two stages of travel.
            Box(Socket, "Witness reference", new Vector3(0,.005f,.020f), new Vector3(.005f,.003f,.008f), MechanicalHardware.Orange);
            Box(Head, "Witness stripe", new Vector3(0,1.06f,.22f), new Vector3(.18f,.10f,.47f), MechanicalHardware.Orange);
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
            float near=.13f, best=.079f;
            foreach(var bolt in fasteners)
            {
                if (!bolt.Enabled || !bolt.Socket.gameObject.activeInHierarchy) continue;
                float distance=Vector3.Distance(tool.position,bolt.Head.position+bolt.Socket.up*.008f);
                if (distance<near) { nearest=bolt; near=distance; }
                bool alreadySeated=bolt==engaged;
                if (bolt.FixedStud || distance>=best || distance>=(alreadySeated ? .079f : .060f) ||
                    Vector3.Dot(tool.up,bolt.Socket.up)<(alreadySeated ? .45f : .55f)) continue;
                candidate=bolt; best=distance;
            }
            if (candidate!=engaged)
            {
                engaged?.Draw();
                engaged=candidate; stroke.Reset();
                if (engaged!=null) { fx?.PlayGrab(); shop.Player.Pulse(engaged.Socket,.23f,.045f); }
            }
            var feedback=shop.Player.SocketFeedback;
            if (engaged==null)
            {
                if(nearest!=null) feedback.Show(nearest.Socket,tool,shop.Player.Head,
                    nearest.FixedStud ? WorkshopLocale.Tr("Fixed stud","固定螺柱") : WorkshopLocale.Tr("Seat socket on bolt","套筒对准螺母"),0);
                return;
            }
            shop.Player.SeatRatchet(engaged.Head);
            float gap=Vector3.Distance(tool.position,engaged.Head.position+engaged.Socket.up*.008f);
            if (gap>.026f || Vector3.Dot(tool.up,engaged.Socket.up)<.77f)
            {
                stroke.Reset();
                engaged.Draw();
                feedback.Show(engaged.Socket,tool,shop.Player.Head,WorkshopLocale.Tr("Seat socket on bolt","套筒对准螺母"),0);
                return;
            }
            var axis=engaged.Socket.InverseTransformDirection(tool.right);
            if(axis.x*axis.x+axis.z*axis.z<.2f) { stroke.Reset(); return; }
            bool drive=stroke.Sample(Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg,loosen);
            float sign=loosen ? -1 : 1;
            bool atLimit=loosen ? engaged.state.Steps==0 : engaged.state.Tight;
            bool returning=stroke.OnReturnStroke;
            bool reverse = engaged.SuggestedLoosen.HasValue && engaged.SuggestedLoosen.Value != loosen;
            string message=reverse ? (loosen ? WorkshopLocale.Tr("Flip pawl to TIGHTEN","拨动换向拨片至「拧紧」") : WorkshopLocale.Tr("Flip pawl to LOOSEN","拨动换向拨片至「松开」")) :
                atLimit ? (loosen ? WorkshopLocale.Tr("Fully loose","已完全松开") : WorkshopLocale.Tr("Fully tight","已完全拧紧")) :
                returning ? WorkshopLocale.Tr("Swing back","反向回摆") : (loosen ? WorkshopLocale.Tr("Loosen","拧松") : WorkshopLocale.Tr("Tighten","拧紧"));
            float sweep=(atLimit || reverse) ? 0 : sign*(returning ? -RatchetStroke.ReturnAngle : RatchetStroke.DriveAngle)*Mathf.Max(.25f,1-stroke.Fraction);
            if (!engaged.HasTorqueGauge || reverse)
                feedback.Show(engaged.Socket,tool,shop.Player.Head,message,sweep,reverse ? shop.Player.RatchetLever : null);
            if (atLimit)
            {
                engaged.Draw();
                return;
            }
            if (!drive)
            {
                engaged.Draw(atLimit || returning ? 0 : sign*stroke.Fraction);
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
