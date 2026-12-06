using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarRepair
{
    /// <summary>Workshop bindings on an instance of the signed-off car. All service coordinates are vehicle metres.</summary>
    [ExecuteAlways]
    public sealed class AshfordServiceCar : MonoBehaviour
    {
        struct Binding
        {
            public MeshRenderer renderer;
            public Vector3 localPosition, vehiclePosition;
            public Quaternion localRotation;
        }

        // Height difference between the legacy registration and the tyre contact plane.
        public const float TrackOffset = .010f;
        public static readonly Vector3 HoodPivot = new Vector3(0, .9398296f, .869f);
        public static readonly Vector3 HoodSlide = new Vector3(0, .008f, .100f);
        public static readonly Vector3 LiftGrip = new Vector3(0, .847f, 1.980f);
        public static readonly Vector3 CatchTab = new Vector3(.036f, .744f, 2.013f);
        public static readonly Vector3 BootPivot = new Vector3(0f, 1.028f, -1.715f);
        public static readonly Vector3 BootGrip = new Vector3(0f, .885f, -2.265f);
        static readonly Vector3 StayPivot = new Vector3(.620f, .848f, 1.060f);
        readonly Dictionary<string, Binding> bindings = new Dictionary<string, Binding>(StringComparer.Ordinal);
        readonly List<Material> variantMaterials = new List<Material>();
        Transform bonnetLip;
        Mesh bonnetLipMesh,bonnetSealMesh;
        public Transform Frame => transform;
        public float HoodDegrees { get; private set; }
        public float BootDegrees { get; private set; }
        public bool HasPart(string group) => bindings.ContainsKey(group);

        internal void Bind(PartAudio sample)
        {
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                var t = r.transform;
                bindings.Add(t.name, new Binding {
                    renderer = r, localPosition = t.localPosition, localRotation = t.localRotation,
                    vehiclePosition = Frame.InverseTransformPoint(t.position)
                });
            }
            // The walk capsule should stop at the shell. Tool and spray queries use separate panel surfaces.
            var chassis = gameObject.AddComponent<BoxCollider>();
            var footprint = new Bounds();
            bool hasCorner = false;
            foreach (var group in new[] { "FrontBumper", "RearBumper", "FrontWingLeft", "FrontWingRight" })
            {
                var renderer = bindings[group].renderer;
                Bounds bounds = renderer.localBounds;
                var toCar = Frame.worldToLocalMatrix * renderer.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var signs = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
                    var point = toCar.MultiplyPoint3x4(bounds.center + Vector3.Scale(signs, bounds.extents));
                    if (hasCorner) footprint.Encapsulate(point);
                    else { footprint = new Bounds(point, Vector3.zero); hasCorner = true; }
                }
            }
            chassis.center = new Vector3(footprint.center.x, .64f, footprint.center.z);
            chassis.size = new Vector3(footprint.size.x, .78f, footprint.size.z);
            if (sample)
            {
                var sound = gameObject.AddComponent<PartAudio>();
                sound.grab = sample.grab; sound.release = sample.release;
                sound.socketIn = sample.socketIn; sound.socketOut = sample.socketOut;
                sound.error = sample.error; sound.complete = sample.complete;
                var source = sound.GetComponent<AudioSource>();
                source.playOnAwake = false; source.spatialBlend = 1; source.dopplerLevel = 0;
            }
        }

        public Transform Part(string group) => bindings[group].renderer.transform;
        public Vector3 Point(Vector3 vehicle) => Frame.TransformPoint(vehicle);
        public void Visible(string group, bool visible) => bindings[group].renderer.enabled = visible;

        internal static Vector3 DoorPivot(string door) =>
            new Vector3(door[5]=='L'?-.798f:.798f,.65f,door[4]=='F'?.752f:-.347f);
        internal static float DoorAngle(string door,float open) =>
            (door[5]=='L'?1:-1)*(door[4]=='F'?64f:61f)*open;

        internal void SetDoor(string door, float open)
        {
            var pivot=DoorPivot(door);
            float angle=DoorAngle(door,open);
            foreach(var name in bindings.Keys)
                if(name.StartsWith(door+"_",StringComparison.Ordinal)) Pose(name,pivot,Vector3.up,angle,Vector3.zero);
        }

        // The FBX Geometry node has a mirrored authoring frame. Transform the axial vector
        // with its handedness before composing rotations, as in the approved inspection poses.
        public void Pose(string group, Vector3 pivot, Vector3 axis, float degrees, Vector3 delta)
        {
            var part = bindings[group];
            var t = part.renderer.transform;
            if (degrees == 0 && delta == Vector3.zero)
            {
                t.SetLocalPositionAndRotation(part.localPosition, part.localRotation);
                return;
            }
            var parent = t.parent;
            var spin = Quaternion.AngleAxis(degrees, axis);
            var world = Point(pivot + spin * (part.vehiclePosition - pivot) + delta);
            var localAxis = parent.InverseTransformVector(Frame.TransformDirection(axis)).normalized *
                            Mathf.Sign(parent.localToWorldMatrix.determinant);
            t.SetLocalPositionAndRotation(parent.InverseTransformPoint(world),
                Quaternion.AngleAxis(degrees, localAxis) * part.localRotation);
        }

        // Replacement parts share the sealed mesh and atlas. Keep the FBX reflection
        // when moving the mesh into a neutral, metre-scaled XR grab frame.
        public MeshRenderer CopyVisual(string group, Transform parent)
        {
            var source = bindings[group].renderer;
            var item = WorkshopProps.Node(parent, group + " service mesh", Vector3.zero);
            var m = parent.worldToLocalMatrix * source.localToWorldMatrix;
            Vector3 x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2);
            item.transform.SetLocalPositionAndRotation(m.GetColumn(3), Quaternion.LookRotation(z, y));
            item.transform.localScale = new Vector3(Mathf.Sign(m.determinant) * x.magnitude, y.magnitude, z.magnitude);
            item.AddComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            var renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = source.sharedMaterials;
            renderer.shadowCastingMode = source.shadowCastingMode;
            renderer.receiveShadows = source.receiveShadows;
            return renderer;
        }

        // Folded front return, fitted to the sealed bonnet edge in vehicle coordinates.
        // The fascia is approximately 826 mm above the track, leaving a real ~4 mm shut line.
        public void FitBonnetLip()
        {
            if(bonnetLip) return;
            var half=new[]{
                new Vector3(0f,.84575f,1.98001f),new Vector3(.10f,.84550f,1.97911f),
                new Vector3(.20f,.84650f,1.97820f),new Vector3(.30f,.84525f,1.97729f),
                new Vector3(.40f,.84500f,1.97638f),new Vector3(.50f,.84375f,1.97548f),
                new Vector3(.55f,.84225f,1.97503f),new Vector3(.60f,.83975f,1.97297f),
                new Vector3(.625f,.83800f,1.97155f),new Vector3(.65f,.83650f,1.97013f),
                new Vector3(.675f,.83500f,1.96871f),new Vector3(.695f,.83300f,1.96729f),
                new Vector3(.710f,.83000f,1.96505f)
            };
            var vertices=new Vector3[(half.Length*2-1)*4];
            var uv=new Vector2[vertices.Length];
            const float bottom=.8295f;
            for(int i=1-half.Length;i<half.Length;i++)
            {
                var profile=half[Mathf.Abs(i)];
                float x=i<0?-profile.x:profile.x;
                int j=(i+half.Length-1)*4;
                vertices[j]=new Vector3(x,bottom,profile.z-.004f)-HoodPivot;
                vertices[j+1]=new Vector3(x,profile.y+.0015f,profile.z-.0015f)-HoodPivot;
                vertices[j+2]=new Vector3(x,profile.y+.0015f,profile.z-.006f)-HoodPivot;
                vertices[j+3]=new Vector3(x,bottom,profile.z-.0085f)-HoodPivot;
                // Sample the existing painted edge of the coachwork atlas.
                for(int k=0;k<4;k++) uv[j+k]=new Vector2(.126953f+.131065f*profile.x,.08190f);
            }
            bonnetLip=FitBonnetTrim("Bonnet edge return",HoodPivot,vertices,uv,bindings["HoodMoving"].renderer.sharedMaterial);
            bonnetLipMesh=bonnetLip.GetComponent<MeshFilter>().sharedMesh;
            WorkshopToolModels.BuildHoodUndersideLiner(bonnetLip,HoodPivot);
            FitBonnetSeal();
        }

        // A shallow stationary seal masks the sightline behind the 4 mm shut line.
        // It lies below the swept bonnet and does not change any panel or collision mesh.
        void FitBonnetSeal()
        {
            var half=new[]{
                new Vector4(0,1.961f,.813f,.834f),new Vector4(.36f,1.959f,.813f,.834f),
                new Vector4(.55f,1.955f,.821f,.834f),new Vector4(.64f,1.951f,.820f,.832f),
                new Vector4(.698f,1.947f,.818f,.830f),new Vector4(.714f,1.943f,.816f,.828f)
            };
            var vertices=new Vector3[(half.Length*2-1)*4];
            for(int i=1-half.Length;i<half.Length;i++)
            {
                var row=half[Mathf.Abs(i)];
                float x=i<0?-row.x:row.x;
                int j=(i+half.Length-1)*4;
                vertices[j]=new Vector3(x,row.z,row.y+.002f);
                vertices[j+1]=new Vector3(x,row.w,row.y+.002f);
                vertices[j+2]=new Vector3(x,row.w,row.y-.002f);
                vertices[j+3]=new Vector3(x,row.z,row.y-.002f);
            }
            var finish=WorkshopProps.Finish(new Color32(25,23,24,255));
            var seal=FitBonnetTrim("Bonnet seal",Vector3.zero,vertices,null,finish);
            bonnetSealMesh=seal.GetComponent<MeshFilter>().sharedMesh;
        }

        Transform FitBonnetTrim(string title,Vector3 pivot,Vector3[] vertices,Vector2[] uv,Material finish)
        {
            var faces=new List<int>();
            void Quad(int a,int b,int c,int d) { faces.Add(a); faces.Add(b); faces.Add(c); faces.Add(a); faces.Add(c); faces.Add(d); }
            for(int i=0;i<vertices.Length-4;i+=4)
                for(int face=0;face<4;face++)
                {
                    int a=i+face, b=i+(face+1)%4;
                    Quad(a,a+4,b+4,b);
                }
            Quad(0,1,2,3);
            int end=vertices.Length-4;
            Quad(end+3,end+2,end+1,end);
            var mesh=new Mesh {name=title,vertices=vertices,triangles=faces.ToArray()};
            if(uv!=null) mesh.uv=uv;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var part=WorkshopProps.Node(Frame,title,pivot);
            part.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=finish;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return part.transform;
        }

        /// <summary>
        /// Clones runtime AutomotiveAtlas coachwork/cabin finishes so Car #2 (Deep Emerald Executive)
        /// and Car #3 (Pearl White Commercial Service) look unmistakably distinct while keeping full 255K-poly quality.
        /// </summary>
        public void ApplyTrimVariant(int ticketIndex)
        {
            if (ticketIndex <= 0) return;
            // Coachwork_Base.png is classic burgundy red (~0.38, 0.15, 0.16); channel-balanced
            // multipliers shift painted sheetmetal cleanly into British Racing Emerald (#2) and
            // Commercial Fleet Glacier-Silver (#3) while keeping tyres, steel rims, bumpers,
            // chrome handles, and mirrors 100% authentic (never neon-tinted!).
            Color coachTint = ticketIndex == 1
                ? new Color(.42f, 1.62f, 1.32f, 1f)   // Car #2: Rich British Racing Emerald Clearcoat
                : new Color(.72f, 1.88f, 2.02f, 1f);  // Car #3: Commercial Fleet Metallic Glacier-Silver Finish
            Color cabinTint = ticketIndex == 1
                ? new Color(.92f, .94f, .96f, 1f)
                : new Color(.86f, .88f, .90f, 1f);
            var map = new Dictionary<Material, Material>();
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
            {
                var src = r.sharedMaterials;
                if (src == null || src.Length == 0) continue;
                string rn = r.name;
                bool keepOriginalTrim = rn.StartsWith("Wheel", StringComparison.Ordinal) ||
                    rn.Contains("Bumper") || rn.Contains("Handle") || rn.Contains("Mirror") ||
                    rn.Contains("Grille") || rn.Contains("Wiper") || rn.Contains("Exhaust") ||
                    rn.Contains("Plate") || rn.Contains("Lamp") || rn.Contains("Light");
                bool touched = false;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    var m = src[i];
                    if (!m) continue;
                    bool isCoach = !keepOriginalTrim && m.name.Contains("Coachwork");
                    bool isCabin = m.name.Contains("Cabin");
                    if (!isCoach && !isCabin) { dst[i] = m; continue; }
                    if (!map.TryGetValue(m, out var clone))
                    {
                        clone = new Material(m) { name = m.name + $" (Ticket {ticketIndex + 1})" };
                        if (clone.HasProperty("_BaseColor"))
                            clone.SetColor("_BaseColor", isCoach ? coachTint : cabinTint);
                        if (isCoach && clone.HasProperty("_ClearCoatSmoothness"))
                            clone.SetFloat("_ClearCoatSmoothness", .96f);
                        map[m] = clone;
                        variantMaterials.Add(clone);
                    }
                    dst[i] = clone;
                    touched = true;
                }
                if (touched) r.sharedMaterials = dst;
            }
        }

        void OnDestroy()
        {
            if(!Application.isPlaying) return;
            if(bonnetLipMesh) Destroy(bonnetLipMesh);
            if(bonnetSealMesh) Destroy(bonnetSealMesh);
            for (int i = 0; i < variantMaterials.Count; i++)
                if (variantMaterials[i]) Destroy(variantMaterials[i]);
            variantMaterials.Clear();
        }

#if UNITY_EDITOR
        void OnEnable()
        {
            if(!Application.isPlaying) HideHoodRelease();
        }
        void OnValidate()
        {
            if(!Application.isPlaying) HideHoodRelease();
        }
        void HideHoodRelease()
        {
            foreach(var r in GetComponentsInChildren<MeshRenderer>(true))
                if(r.name=="HoodRelease" && r.enabled) r.enabled=false;
        }
#endif


        public Vector3 HoodPoint(Vector3 closed) =>
            Point(HoodPivot + HoodSlide * (HoodDegrees / 62f) +
                  Quaternion.AngleAxis(-HoodDegrees, Vector3.right) * (closed - HoodPivot));

        internal void SetHood(float degrees)
        {
            HoodDegrees = Mathf.Clamp(degrees, 0, 62);
            var slide=HoodSlide*(HoodDegrees/62f);
            Pose("HoodMoving",HoodPivot,Vector3.right,-HoodDegrees,slide);
            if(bonnetLip) bonnetLip.SetLocalPositionAndRotation(HoodPivot+slide,Quaternion.AngleAxis(-HoodDegrees,Vector3.right));
        }
        internal void ReleaseCatch(float fraction) =>
            Pose("HoodRelease", CatchTab, Vector3.right, 0, Vector3.forward * (.025f * Mathf.Clamp01(fraction)));
        internal void SetStay(float fraction) =>
            Pose("HoodPropRod", StayPivot, Vector3.left, 69.3771433f * Mathf.Clamp01(fraction), Vector3.zero);

        public Vector3 BootPoint(Vector3 closed) =>
            Point(BootPivot + Quaternion.AngleAxis(BootDegrees, Vector3.right) * (closed - BootPivot));

        internal void SetBoot(float degrees)
        {
            BootDegrees = Mathf.Clamp(degrees, 0f, 56f);
            if (bindings.ContainsKey("BootMoving"))
                Pose("BootMoving", BootPivot, Vector3.right, BootDegrees, Vector3.zero);
        }
    }
}




