using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    /// <summary>A mirrored, articulated work glove. Each hand uses one skinned renderer.</summary>
    internal sealed class WorkshopGlove : MonoBehaviour
    {
        const int Cloth = 0, Rubber = 1, Stitch = 2;
        // The wash handle needs a looser wrap below the trigger and an opposed thumb.
        // XYZ is the curl at each joint. W is the mirrored knuckle splay.
        static readonly Vector4[] WashGripAngles =
        {
            new Vector4(19,53,32,0),   // index
            new Vector4(12,82,22,0),   // middle
            new Vector4(3,69,64,-5),   // ring
            new Vector4(14,47,17,3),   // little
            new Vector4(0,6,19,36),    // thumb
        };
        static readonly Vector4 WashTriggerAngles = new Vector4(25,38,37,0);
        // Ergonomic cylindrical power grip tailored to the 32 mm vulcanized ratchet handle:
        // all 4 fingers wrap cleanly around the barrel without clipping, while the thumb anchors
        // along the upper-side ridge toward the bolster and pawl.
        static readonly Vector4[] RatchetGripAngles =
        {
            new Vector4(40, 58, 42, -2), // index (firm wrap against bolster without tip clipping)
            new Vector4(44, 62, 46,  0), // middle (longest digit wraps snugly around palm swell)
            new Vector4(42, 59, 43,  1), // ring
            new Vector4(26, 68, 52,  2), // little (knuckle sits 7 mm back: shallower MCP avoids clipping handle)
            new Vector4( 6, 20, 24, 20), // thumb (rests cleanly along upper-outer handle surface toward bolster)
        };
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<BoneWeight> weights = new List<BoneWeight>();
        readonly List<int>[] faces = { new List<int>(), new List<int>(), new List<int>() };
        readonly List<Transform> bones = new List<Transform>();
        // Flat arrays preserve the generated rig through Unity's Play-mode assembly reload.
        const int Digits=5, Segments=3;
        Transform[] joints = new Transform[Digits*Segments];
        Quaternion[] rest = new Quaternion[Digits*Segments];
        SkinnedMeshRenderer skin;
        Mesh mesh;
        Material[] materials;
        Color[] colors;
        float side, visibility;
        float[] bend = new float[Digits*Segments];

        public static WorkshopGlove Build(Transform parent, bool left)
        {
            var glove = WorkshopProps.Node(parent, left ? "Left mechanic glove" : "Right mechanic glove", Vector3.zero)
                .AddComponent<WorkshopGlove>();
            glove.side = left ? -1 : 1;
            glove.BuildMesh(left);
            return glove;
        }

        void BuildMesh(bool left)
        {
            bones.Add(transform);
            // Palm cross sections widen towards the knuckles, overlapping each proximal phalanx.
            Tube(0, new Vector3(0,0,-.055f), new Vector3(0,0,.048f), .031f,.021f,.041f,.016f, Cloth);
            Tube(0, new Vector3(0,-.012f,-.038f), new Vector3(0,-.014f,.042f), .031f,.011f,.037f,.009f, Rubber);
            Tube(0, new Vector3(0,0,-.088f), new Vector3(0,0,-.05f), .036f,.028f,.034f,.024f, Rubber);
            Tube(0, new Vector3(0,0,-.067f), new Vector3(0,0,-.061f), .036f,.027f,.035f,.026f, Stitch);
            for (int digit = 0; digit < 4; ++digit)
            {
                float lateral = (-.029f + digit * .019f) * side;
                float length = digit == 1 ? .077f : digit == 2 ? .071f : digit == 3 ? .056f : .069f;
                Vector3 knuckle = new Vector3(lateral, .001f, digit == 3 ? .033f : .040f);
                BuildDigit(digit, knuckle, Quaternion.Euler(0, (digit - 1.4f) * 5f * side, 0), length, digit == 3 ? .0076f : .0092f);
            }
            BuildDigit(4, new Vector3(-.029f * side,-.005f,-.016f),
                Quaternion.Euler(14f, -46f * side, 15f * side), .071f,.0115f);
            mesh = new Mesh { name = left ? "Left stitched glove" : "Right stitched glove", subMeshCount = faces.Length };
            mesh.SetVertices(vertices);
            mesh.boneWeights = weights.ToArray();
            var bind = new Matrix4x4[bones.Count];
            for (int i = 0; i < bind.Length; ++i) bind[i] = bones[i].worldToLocalMatrix * transform.localToWorldMatrix;
            mesh.bindposes = bind;
            for (int i = 0; i < faces.Length; ++i) mesh.SetTriangles(faces[i], i);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            colors = new Color[] { new Color32(81,105,104,255), new Color32(36,47,49,255),
                left ? new Color32(103,207,197,255) : new Color32(242,168,65,255) };
            materials = new Material[colors.Length];
            for (int i = 0; i < materials.Length; ++i)
            {
                var mat = new Material(WorkshopProps.Finish(colors[i]));
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
                materials[i] = mat;
            }
            skin = gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = mesh;
            skin.sharedMaterials = materials;
            skin.bones = bones.ToArray();
            skin.rootBone = transform;
            skin.localBounds = new Bounds(Vector3.zero, Vector3.one * .36f);
            skin.shadowCastingMode = ShadowCastingMode.Off;
            skin.enabled = false;
        }

        void BuildDigit(int digit, Vector3 start, Quaternion baseRotation, float length, float width)
        {
            Transform previous = transform;
            float previousLength = 0;
            for (int segment = 0; segment < Segments; ++segment)
            {
                float span = length * (segment == 0 ? .43f : segment == 1 ? .32f : .25f);
                var pivot = WorkshopProps.Node(previous, "Glove joint", segment == 0 ? start : Vector3.forward * previousLength).transform;
                pivot.localRotation = segment == 0 ? baseRotation : Quaternion.identity;
                int joint=digit*Segments+segment;
                joints[joint] = pivot;
                rest[joint] = pivot.localRotation;
                bones.Add(pivot);
                int bone = bones.Count - 1;
                float radius = width * (1f - .085f * segment);
                Tube(bone, Vector3.back * .003f, Vector3.forward * span, radius, radius * .91f,
                    radius * (segment == 2 ? .65f : .95f), radius * .82f, segment == 2 ? Rubber : Cloth);
                if (digit < 4 && segment < 2)
                    Tube(bone, new Vector3(0,radius * .75f,0), new Vector3(0,radius * .78f,span * .52f),
                        radius * .76f,.0031f,radius * .70f,.0027f,Rubber);
                previous = pivot;
                previousLength = span;
            }
        }

        void Tube(int bone, Vector3 start, Vector3 end, float rx0,float ry0,float rx1,float ry1,int surface)
        {
            const int n = 12;
            int first = vertices.Count;
            var local = transform.worldToLocalMatrix * bones[bone].localToWorldMatrix;
            for (int row = 0; row < 2; ++row)
                for (int i = 0; i < n; ++i)
                {
                    float a = 2f * Mathf.PI * i / n;
                    Vector3 v = row == 0 ? start : end;
                    v.x += Mathf.Cos(a) * (row == 0 ? rx0 : rx1);
                    v.y += Mathf.Sin(a) * (row == 0 ? ry0 : ry1);
                    vertices.Add(local.MultiplyPoint3x4(v));
                    weights.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f });
                }
            var tris = faces[surface];
            for (int i = 0; i < n; ++i)
            {
                int a = first+i, b = first+(i+1)%n;
                tris.Add(a); tris.Add(b); tris.Add(b+n);
                tris.Add(a); tris.Add(b+n); tris.Add(a+n);
                if (i < 1 || i == n-1) continue;
                tris.Add(first); tris.Add(b); tris.Add(a);
                tris.Add(first+n); tris.Add(a+n); tris.Add(b+n);
            }
        }

        public void Pose(bool tracked, bool gripping, bool pinch, bool pointing, bool thumbTouched,bool indexTouched,float dt)
        {
            float next = Mathf.MoveTowards(visibility, tracked ? 1 : 0, dt * 9f);
            if (!Mathf.Approximately(visibility, next))
            {
                visibility = next;
                skin.enabled = next > 0;
                for (int i = 0; i < materials.Length; ++i)
                {
                    Color c = colors[i];
                    c.a = next;
                    materials[i].color = c;
                }
            }
            if (!skin.enabled) return;
            bool holdingWashGun = gripping && SprayGrip;
            bool holdingRatchet = gripping && RatchetGrip;
            for (int d = 0; d < Digits; ++d)
            {
                bool thumb = d == 4;
                var customAngles = holdingWashGun
                    ? (d == 0 && SprayPull ? WashTriggerAngles : WashGripAngles[d])
                    : RatchetGripAngles[d];
                for (int j = 0; j < Segments; ++j)
                {
                    float degrees = 10 + j*5 + (thumb ? 0 : d*3);
                    if (pointing && d == 0) degrees = 2;
                    else if (pointing && d != 4) degrees = 45 + j*8;
                    else if (holdingWashGun || holdingRatchet) degrees = customAngles[j];
                    else if (gripping)
                        degrees = pinch ? (d == 0 || thumb ? 34 + j*8 : 20 + j*7) : (thumb ? 32 + j*4 : 59 + j*7);
                    else if (thumb && thumbTouched || d == 0 && indexTouched) degrees += 12;
                    int joint=d*Segments+j;
                    bend[joint] = Mathf.MoveTowards(bend[joint], degrees, dt*630f);
                    float opposition = j != 0 ? 0 : (holdingWashGun || holdingRatchet) ? customAngles.w * side : thumb && gripping ? 36f * side : 0;
                    joints[joint].localRotation = rest[joint] * Quaternion.Euler(bend[joint],opposition,0);
                }
            }
        }

        internal Transform Tool { get; set; }
        internal bool SprayGrip { get; set; }
        internal bool SprayPull { get; set; }
        internal bool RatchetGrip { get; set; }
        // The fingers curl around a bar across the palm (Glove X axis). Follow the resolved tool pose,
        // including its physical stops, without moving the tracked interactor.
        void LateUpdate() => AlignGrip();
        void OnEnable() => Application.onBeforeRender += AlignGrip;
        void OnDisable() => Application.onBeforeRender -= AlignGrip;
        [BeforeRenderOrder(120)]
        void AlignGrip()
        {
            if (!Tool)
            {
                transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                return;
            }
            // - SprayGrip (wash gun / inflator): vertical pistol handle (-Y) with index finger forward (+Z) -> roll -90*side around Z.
            // - RatchetGrip (socket ratchet): handle runs along Tool Z, top pawl +Y, socket -Y -> yaw +90*side around Y so all 4 fingers
            //   curl coaxially around the rubber grip cylinder and the thumb rests on top pointing toward the bolster/pawl!
            // - Inspection lamp: cylindrical torch held forward (+Z) -> roll -90*side around Z with slight ergonomic grip wrap.
            Quaternion rotation;
            Vector3 gripCenter;
            if (SprayGrip)
            {
                rotation = Tool.rotation * Quaternion.Euler(0f, 0f, -90f * side);
                gripCenter = new Vector3(0f, -.041f, .034f);
            }
            else if (RatchetGrip)
            {
                rotation = Tool.rotation * Quaternion.Euler(0f, 90f * side, 0f);
                gripCenter = new Vector3(0f, -.035f, .035f);
            }
            else
            {
                rotation = Tool.rotation * Quaternion.Euler(0f, 0f, -90f * side);
                gripCenter = new Vector3(0f, -.032f, .034f);
            }
            transform.SetPositionAndRotation(Tool.position - rotation * gripCenter, rotation);
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (materials != null) foreach (var mat in materials) if (mat) Destroy(mat);
        }
    }
}
