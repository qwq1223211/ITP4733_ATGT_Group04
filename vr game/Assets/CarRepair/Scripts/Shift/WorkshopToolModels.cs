using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    /// <summary>
    /// Procedural CAD-style PBR mesh and material builder for workshop hand tools.
    /// Generates smooth lathed grips, forged I-beam shanks, knurled sockets, finned LED housings,
    /// contoured wash guns, fluted drivers, and squeeze bottles while keeping VR draw calls minimal.
    /// </summary>
    internal static class WorkshopToolModels
    {
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCaches()
        {
            materials.Clear();
            meshes.Clear();
        }

        // Tuned satin-PBR metallic values for indoor workshop lighting (keeps chrome/brass gleaming bright
        // instead of darkening to charcoal without an outdoor reflection probe).
        public static Material ChromeSteel => Mat("ChromeSteel", new Color32(232, 238, 244, 255), .42f, .82f);
        public static Material BrushedAlloy => Mat("BrushedAlloy", new Color32(204, 212, 218, 255), .34f, .68f);
        public static Material DarkGunmetal => Mat("DarkGunmetal", new Color32(58, 66, 72, 255), .38f, .54f);
        public static Material MachinedBrass => Mat("MachinedBrass", new Color32(238, 190, 86, 255), .46f, .76f);
        public static Material TitaniumGold => Mat("TitaniumGold", new Color32(255, 218, 96, 255), .50f, .84f);
        public static Material MatteRubber => Mat("MatteRubber", new Color32(34, 40, 44, 255), .04f, .22f);
        public static Material AnodizedTeal => Mat("AnodizedTeal", new Color32(44, 168, 158, 255), .30f, .64f);
        public static Material AnodizedCyan => Mat("AnodizedCyan", new Color32(88, 224, 240, 255), .38f, .76f);
        public static Material SafetyOrange => Mat("SafetyOrange", new Color32(238, 132, 38, 255), .14f, .54f);
        public static Material MechanicRed => Mat("MechanicRed", new Color32(208, 52, 42, 255), .14f, .52f);
        public static Material DialFace => Mat("DialFace", new Color32(238, 242, 240, 255), .02f, .65f);
        public static Material DialNeedle => Mat("DialNeedle", new Color32(214, 58, 48, 255), .10f, .45f);
        public static Material FibreBristle => Mat("FibreBristle", new Color32(236, 234, 218, 255), .0f, .18f);
        public static Material SoapGreen => Mat("SoapGreen", new Color32(94, 210, 148, 255), .06f, .72f);
        public static Material SmokedGlass => Mat("SmokedGlass", new Color32(76, 62, 52, 255), .12f, .42f);
        public static Material CrystalGlass => Mat("CrystalGlass", new Color32(228, 240, 244, 255), .10f, .96f, new Color(.22f, .24f, .22f));
        public static Material UnderHoodFelt => Mat("UnderHoodFelt", new Color32(36, 38, 40, 255), .0f, .10f);
        public static Material CautionYellow => Mat("CautionYellow", new Color32(236, 192, 46, 255), .08f, .48f);

        public static Material LedLens(bool upgraded) => upgraded
            ? Mat("LedLensPro", new Color32(228, 248, 255, 255), .05f, .94f, new Color(.78f, .94f, 1.0f) * 1.45f)
            : Mat("LedLensWarm", new Color32(255, 244, 214, 255), .05f, .90f, new Color(1.0f, .92f, .74f) * 1.05f);

        static Material Mat(string key, Color color, float metallic, float smoothness, Color? emission = null)
        {
            if (materials.TryGetValue(key, out var existing) && existing) return existing;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(shader) { name = "Tool PBR / " + key };
            m.color = color;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
            }
            materials[key] = m;
            return m;
        }

        public static GameObject AttachMesh(Transform parent, string name, Mesh mesh, Material material,
            Vector3 localPos = default, Quaternion? localRot = null, bool castShadows = true)
        {
            var go = WorkshopProps.Node(parent, name, localPos);
            if (localRot.HasValue) go.transform.localRotation = localRot.Value;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Generates a smooth/hard-edged body of revolution along +Z (or +Y when alongY is true).</summary>
        public static Mesh GetOrBuild(string key, System.Func<Mesh> builder)
        {
            if (meshes.TryGetValue(key, out var existing) && existing) return existing;
            var mesh = builder();
            mesh.name = "ToolMesh / " + key;
            mesh.RecalculateBounds();
            meshes[key] = mesh;
            return mesh;
        }

        public struct Ring
        {
            public float a; // axis coordinate (Z or Y)
            public float r; // radius
            public float sx; // optional X oval scale (default 1)
            public float sy; // optional Y oval scale (default 1)
            public bool sharp; // break smooth normal ring here
            public Ring(float axis, float radius, bool sharpEdge = false, float scaleX = 1f, float scaleY = 1f)
            {
                a = axis; r = radius; sharp = sharpEdge; sx = scaleX; sy = scaleY;
            }
        }

        static Mesh Lathe(Ring[] rings, int sides, bool alongY = false, bool capStart = true, bool capEnd = true,
            float fluteDepth = 0f, int fluteCount = 0)
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();

            Vector3 PointOn(Ring ring, float ang)
            {
                float r = ring.r;
                if (fluteDepth > 0f && fluteCount > 0)
                    r -= fluteDepth * (.5f + .5f * Mathf.Cos(ang * fluteCount));
                float u = Mathf.Cos(ang) * r * ring.sx;
                float v = Mathf.Sin(ang) * r * ring.sy;
                return alongY ? new Vector3(u, ring.a, v) : new Vector3(u, v, ring.a);
            }

            // Build quad strips between consecutive rings; duplicate vertices at sharp transitions for crisp specular highlights.
            for (int i = 0; i < rings.Length - 1; i++)
            {
                var r0 = rings[i];
                var r1 = rings[i + 1];
                int baseIndex = verts.Count;
                for (int s = 0; s <= sides; s++)
                {
                    float ang = (s % sides) * (Mathf.PI * 2f / sides);
                    Vector3 p0 = PointOn(r0, ang);
                    Vector3 p1 = PointOn(r1, ang);
                    Vector3 tanA = (p1 - p0);
                    float nextAng = ((s + 1) % sides) * (Mathf.PI * 2f / sides);
                    Vector3 tanB = PointOn(r0, nextAng) - p0;
                    if (tanB.sqrMagnitude < 1e-10f) tanB = PointOn(r1, nextAng) - p1;
                    Vector3 n = alongY ? Vector3.Cross(tanA, tanB) : Vector3.Cross(tanB, tanA);
                    if (n.sqrMagnitude < 1e-10f)
                    {
                        float c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                        n = alongY ? new Vector3(c, 0f, sn) : new Vector3(c, sn, 0f);
                    }
                    else n.Normalize();

                    verts.Add(p0); norms.Add(n);
                    verts.Add(p1); norms.Add(n);
                }
                for (int s = 0; s < sides; s++)
                {
                    int i0 = baseIndex + s * 2;
                    int i1 = i0 + 1;
                    int i2 = i0 + 2;
                    int i3 = i0 + 3;
                    if (alongY)
                    {
                        tris.Add(i0); tris.Add(i1); tris.Add(i3);
                        tris.Add(i0); tris.Add(i3); tris.Add(i2);
                    }
                    else
                    {
                        tris.Add(i0); tris.Add(i3); tris.Add(i1);
                        tris.Add(i0); tris.Add(i2); tris.Add(i3);
                    }
                }
            }

            if (capStart && rings[0].r > 1e-4f)
                AddCap(verts, norms, tris, rings[0], sides, alongY, false, fluteDepth, fluteCount);
            if (capEnd && rings[rings.Length - 1].r > 1e-4f)
                AddCap(verts, norms, tris, rings[rings.Length - 1], sides, alongY, true, fluteDepth, fluteCount);

            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            // Recompute averaged normals cleanly for smooth cylindrical contours.
            mesh.RecalculateNormals();
            return mesh;
        }

        static void AddCap(List<Vector3> verts, List<Vector3> norms, List<int> tris,
            Ring ring, int sides, bool alongY, bool positiveFace, float fluteDepth, int fluteCount)
        {
            Vector3 normal = alongY
                ? (positiveFace ? Vector3.up : Vector3.down)
                : (positiveFace ? Vector3.forward : Vector3.back);
            int centerIdx = verts.Count;
            verts.Add(alongY ? new Vector3(0f, ring.a, 0f) : new Vector3(0f, 0f, ring.a));
            norms.Add(normal);
            for (int s = 0; s < sides; s++)
            {
                float ang = s * (Mathf.PI * 2f / sides);
                float r = ring.r - (fluteDepth > 0f && fluteCount > 0 ? fluteDepth * (.5f + .5f * Mathf.Cos(ang * fluteCount)) : 0f);
                float u = Mathf.Cos(ang) * r * ring.sx;
                float v = Mathf.Sin(ang) * r * ring.sy;
                verts.Add(alongY ? new Vector3(u, ring.a, v) : new Vector3(u, v, ring.a));
                norms.Add(normal);
            }
            for (int s = 0; s < sides; s++)
            {
                int a = centerIdx + 1 + s;
                int b = centerIdx + 1 + ((s + 1) % sides);
                bool flip = alongY ? positiveFace : !positiveFace;
                if (flip) { tris.Add(centerIdx); tris.Add(b); tris.Add(a); }
                else { tris.Add(centerIdx); tris.Add(a); tris.Add(b); }
            }
        }

        static Mesh CombineParts(params (Mesh mesh, Matrix4x4 xform)[] parts)
        {
            var combines = new CombineInstance[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                combines[i] = new CombineInstance { mesh = parts[i].mesh, transform = parts[i].xform };
            var result = new Mesh();
            result.CombineMeshes(combines, true, true, false);
            return result;
        }

        static Mesh BeveledBox(Vector3 size, float bevel = .0025f)
        {
            // Sculpted chamfered block built as an 8-sided beveled prism along Z for crisp specular edges.
            float hx = Mathf.Max(.001f, size.x * .5f);
            float hy = Mathf.Max(.001f, size.y * .5f);
            float hz = Mathf.Max(.001f, size.z * .5f);
            float b = Mathf.Min(bevel, Mathf.Min(hx, Mathf.Min(hy, hz)) * .42f);
            Vector2[] loop =
            {
                new Vector2(-hx + b, -hy), new Vector2(hx - b, -hy),
                new Vector2(hx, -hy + b), new Vector2(hx, hy - b),
                new Vector2(hx - b, hy), new Vector2(-hx + b, hy),
                new Vector2(-hx, hy - b), new Vector2(-hx, -hy + b)
            };
            float[] zs = { -hz, -hz + b, hz - b, hz };
            float[] scales = { (hx - b) / hx, 1f, 1f, (hx - b) / hx };
            return ExtrudeLoop(loop, zs, scales);
        }

        static Mesh ExtrudeLoop(Vector2[] loop, float[] zs, float[] scales)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            int n = loop.Length;
            for (int r = 0; r < zs.Length - 1; r++)
            {
                int start = verts.Count;
                for (int i = 0; i < n; i++)
                {
                    int next = (i + 1) % n;
                    Vector3 a0 = new Vector3(loop[i].x * scales[r], loop[i].y * scales[r], zs[r]);
                    Vector3 b0 = new Vector3(loop[next].x * scales[r], loop[next].y * scales[r], zs[r]);
                    Vector3 a1 = new Vector3(loop[i].x * scales[r + 1], loop[i].y * scales[r + 1], zs[r + 1]);
                    Vector3 b1 = new Vector3(loop[next].x * scales[r + 1], loop[next].y * scales[r + 1], zs[r + 1]);
                    int v = verts.Count;
                    verts.Add(a0); verts.Add(b0); verts.Add(b1); verts.Add(a1);
                    tris.Add(v); tris.Add(v + 1); tris.Add(v + 2);
                    tris.Add(v); tris.Add(v + 2); tris.Add(v + 3);
                }
            }
            // Start cap (-Z, outward normal = -Z)
            int c0 = verts.Count;
            verts.Add(new Vector3(0f, 0f, zs[0]));
            for (int i = 0; i < n; i++) verts.Add(new Vector3(loop[i].x * scales[0], loop[i].y * scales[0], zs[0]));
            for (int i = 0; i < n; i++) { tris.Add(c0); tris.Add(c0 + 1 + (i + 1) % n); tris.Add(c0 + 1 + i); }
            // End cap (+Z, outward normal = +Z)
            int last = zs.Length - 1;
            int c1 = verts.Count;
            verts.Add(new Vector3(0f, 0f, zs[last]));
            for (int i = 0; i < n; i++) verts.Add(new Vector3(loop[i].x * scales[last], loop[i].y * scales[last], zs[last]));
            for (int i = 0; i < n; i++) { tris.Add(c1); tris.Add(c1 + 1 + i); tris.Add(c1 + 1 + (i + 1) % n); }

            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        // =========================================================================
        // 1. REVERSIBLE SOCKET RATCHET (WorkshopBelt — shared by ALL 3 cars!)
        //    Sculpted pro mechanic's teardrop satin-chrome ratchet + ergonomic two-tone grip + deep socket.
        //    Exact physical envelope match for WorkshopToolContact probes & Tip at (0, -.043, .133).
        // =========================================================================
        public static void BuildRatchetVisuals(Transform root, List<Renderer> accentRenderers)
        {
            // Contoured ergonomic vulcanized rubber handle with molded finger swell & front guard bolster (z: -0.056 -> +0.052)
            var gripMesh = GetOrBuild("RatchetGripV2", () => Lathe(new[]
            {
                new Ring(-.054f, .0115f, false, 1.08f, .92f),
                new Ring(-.048f, .0158f, false, 1.08f, .92f),
                new Ring(-.034f, .0164f, false, 1.08f, .92f),
                new Ring(-.012f, .0152f, false, 1.06f, .90f), // Finger waist
                new Ring(.012f, .0168f, false, 1.08f, .92f),  // Palm swell
                new Ring(.036f, .0150f, false, 1.06f, .90f),
                new Ring(.046f, .0182f, false, 1.10f, .94f),  // Front finger bolster
                new Ring(.052f, .0130f, false, 1.04f, .92f),
            }, 20, alongY: false, capStart: true, capEnd: true, fluteDepth: .0008f, fluteCount: 14));
            AttachMesh(root, "Rubber grip", gripMesh, MatteRubber);

            // High-contrast mechanic grip inlay stripes + deep-socket size ID band (turns TitaniumGold with SpeedRatchet upgrade!)
            var ringsMesh = GetOrBuild("RatchetAccentRingsV2", () =>
            {
                var sideInlay = BeveledBox(new Vector3(.0045f, .0115f, .076f), .0016f);
                var bolsterRing = Lathe(new[]
                {
                    new Ring(.0425f, .0170f, false, 1.09f, .93f),
                    new Ring(.0455f, .0186f, false, 1.10f, .95f),
                    new Ring(.0485f, .0172f, false, 1.09f, .93f),
                }, 20);
                var tailRing = Lathe(new[]
                {
                    new Ring(-.0485f, .0156f, false, 1.08f, .92f),
                    new Ring(-.0455f, .0168f, false, 1.08f, .92f),
                    new Ring(-.0425f, .0158f, false, 1.08f, .92f),
                }, 20);
                var socketBand = Lathe(new[]
                {
                    new Ring(-.0285f, .0150f),
                    new Ring(-.0255f, .0166f),
                    new Ring(-.0225f, .0150f),
                }, 20, alongY: true);
                return CombineParts(
                    (sideInlay, Matrix4x4.Translate(new Vector3(.0165f, 0, -.004f))),
                    (sideInlay, Matrix4x4.Translate(new Vector3(-.0165f, 0, -.004f))),
                    (bolsterRing, Matrix4x4.identity),
                    (tailRing, Matrix4x4.identity),
                    (socketBand, Matrix4x4.Translate(new Vector3(0, 0, .133f)))
                );
            });
            var accent = AttachMesh(root, "Knurled accent rings", ringsMesh, SafetyOrange);
            if (accentRenderers != null) accentRenderers.Add(accent.GetComponent<Renderer>());

            // Gleaming satin-chrome drop-forged oval beam shank + sculpted teardrop pear head + fluted deep socket + tail cap
            var chromeMesh = GetOrBuild("RatchetChromeBodyV2", () =>
            {
                // Sculpted tapered oval forged shank (smoothly flares from handle bolster into teardrop head!)
                var ovalShank = Lathe(new[]
                {
                    new Ring(.049f, .0126f, false, 1.06f, .86f), // Bolster collar
                    new Ring(.056f, .0102f, false, 1.08f, .72f), // Neck taper
                    new Ring(.078f, .0094f, false, 1.12f, .64f), // Slim ergonomic waist
                    new Ring(.104f, .0112f, false, 1.24f, .70f), // Teardrop flare
                    new Ring(.118f, .0152f, false, 1.32f, .66f), // Pear shoulder blend
                    new Ring(.128f, .0142f, false, 1.18f, .62f),
                }, 20);
                // Sculpted teardrop pear head (centered at z=0.133, rounded chamfered bevels)
                var head = Lathe(new[]
                {
                    new Ring(-.0108f, .0195f),
                    new Ring(-.0092f, .0242f),
                    new Ring(-.0065f, .0260f),
                    new Ring(.0065f, .0260f),
                    new Ring(.0092f, .0242f),
                    new Ring(.0108f, .0195f),
                }, 24, alongY: true);
                // Chrome tail-cap with lanyard ferrule
                var tailCap = Lathe(new[]
                {
                    new Ring(-.059f, .0075f, false, 1.06f, .92f),
                    new Ring(-.056f, .0118f, false, 1.08f, .92f),
                    new Ring(-.052f, .0132f, false, 1.08f, .92f),
                }, 18);
                // Fluted 12-point deep chrome socket with knurled spin collar & chamfered drive mouth (ascending Y: -0.043 -> -0.010)
                var socket = Lathe(new[]
                {
                    new Ring(-.043f, .0138f),
                    new Ring(-.0415f, .0158f),
                    new Ring(-.0385f, .0160f),
                    new Ring(-.0365f, .0148f),
                    new Ring(-.0230f, .0148f),
                    new Ring(-.0210f, .0162f),
                    new Ring(-.0140f, .0162f),
                    new Ring(-.0100f, .0146f),
                }, 20, alongY: true, capStart: true, capEnd: false, fluteDepth: .0006f, fluteCount: 12);
                return CombineParts(
                    (tailCap, Matrix4x4.identity),
                    (ovalShank, Matrix4x4.identity),
                    (head, Matrix4x4.Translate(new Vector3(0, 0, .133f))),
                    (socket, Matrix4x4.Translate(new Vector3(0, 0, .133f)))
                );
            });
            AttachMesh(root, "Drop forged chrome assembly", chromeMesh, ChromeSteel);

            // Hardened gunmetal gear face plate, recessed quick-release button collar, twin face screws & hex socket bore
            var darkSteelMesh = GetOrBuild("RatchetDarkSteelV2", () =>
            {
                var bottomPlate = Lathe(new[]
                {
                    new Ring(-.0115f, .0185f),
                    new Ring(-.0102f, .0198f),
                }, 18, alongY: true);
                var topRecess = Lathe(new[]
                {
                    new Ring(.0102f, .0188f),
                    new Ring(.0114f, .0176f),
                }, 20, alongY: true);
                var quickRelease = Lathe(new[]
                {
                    new Ring(.0112f, .0092f),
                    new Ring(.0138f, .0084f),
                }, 16, alongY: true);
                var coverScrew = Lathe(new[]
                {
                    new Ring(.0106f, .0028f),
                    new Ring(.0122f, .0024f),
                }, 8, alongY: true);
                var hexRecess = Lathe(new[]
                {
                    new Ring(-.0433f, .0100f),
                    new Ring(-.0420f, .0100f),
                }, 6, alongY: true);
                return CombineParts(
                    (bottomPlate, Matrix4x4.Translate(new Vector3(0, 0, .133f))),
                    (topRecess, Matrix4x4.Translate(new Vector3(0, 0, .133f))),
                    (quickRelease, Matrix4x4.Translate(new Vector3(0, 0, .133f))),
                    (coverScrew, Matrix4x4.Translate(new Vector3(-.0145f, 0, .127f))),
                    (coverScrew, Matrix4x4.Translate(new Vector3(.0145f, 0, .127f))),
                    (hexRecess, Matrix4x4.Translate(new Vector3(0, 0, .133f)))
                );
            });
            AttachMesh(root, "Ratchet drive hardware", darkSteelMesh, DarkGunmetal);
        }

        public static GameObject BuildRatchetLever(Transform pawlParent)
        {
            // Sculpted thumb-wing reversing selector with central pivot boss (not a plain rectangular brick!)
            var leverMesh = GetOrBuild("RatchetPawlLeverV2", () =>
            {
                var pivotBoss = Lathe(new[]
                {
                    new Ring(-.0045f, .0068f),
                    new Ring(.0035f, .0062f),
                    new Ring(.0048f, .0048f),
                }, 14, alongY: true);
                var wing = Lathe(new[]
                {
                    new Ring(-.0125f, .0036f, false, 1.35f, .78f),
                    new Ring(-.0060f, .0048f, false, 1.25f, .82f),
                    new Ring(.0060f, .0046f, false, 1.15f, .82f),
                    new Ring(.0135f, .0028f, false, 1.25f, .72f),
                }, 14);
                return CombineParts(
                    (pivotBoss, Matrix4x4.identity),
                    (wing, Matrix4x4.Translate(new Vector3(0, .0010f, 0)))
                );
            });
            return AttachMesh(pawlParent, "Reversing lever", leverMesh, SafetyOrange, new Vector3(0, -.0045f, 0));
        }

        // =========================================================================
        // 2. PRO LED INSPECTION LAMP (WorkshopBelt)
        //    Exact envelope match: body z: -0.056..0.044, head z: 0.044..0.084, lens at 0.081
        // =========================================================================
        public static void BuildLampVisuals(Transform root, List<Renderer> accentRenderers, out Renderer lensRenderer)
        {
            // Matte knurled rubber grip body + rear tail-cap switch
            var gripMesh = GetOrBuild("LampGrip", () => Lathe(new[]
            {
                new Ring(-.056f, .0115f),
                new Ring(-.053f, .0175f),
                new Ring(-.046f, .0192f),
                new Ring(-.018f, .0182f),
                new Ring(.016f, .0186f),
                new Ring(.038f, .0194f),
                new Ring(.044f, .0180f),
            }, 18, alongY: false, capStart: true, capEnd: true, fluteDepth: .0008f, fluteCount: 16));
            AttachMesh(root, "Lamp body", gripMesh, MatteRubber);

            // Anodized impact seals & tail-cap ring (turns cyan with LedLamp upgrade)
            var sealMesh = GetOrBuild("LampAccentRings", () =>
            {
                var ring = Lathe(new[]
                {
                    new Ring(-.0030f, .0184f),
                    new Ring(-.0018f, .0206f),
                    new Ring(.0018f, .0206f),
                    new Ring(.0030f, .0184f),
                }, 18);
                var headBand = Lathe(new[]
                {
                    new Ring(-.0022f, .0242f),
                    new Ring(0f, .0262f),
                    new Ring(.0022f, .0242f),
                }, 20);
                return CombineParts(
                    (ring, Matrix4x4.Translate(new Vector3(0, 0, -.042f))),
                    (ring, Matrix4x4.Translate(new Vector3(0, 0, 0f))),
                    (ring, Matrix4x4.Translate(new Vector3(0, 0, .038f))),
                    (headBand, Matrix4x4.Translate(new Vector3(0, 0, .072f)))
                );
            });
            var accent = AttachMesh(root, "Lamp impact seals", sealMesh, SafetyOrange);
            if (accentRenderers != null) accentRenderers.Add(accent.GetComponent<Renderer>());

            // Machined finned aluminum head + tapered cooling collar + protective bezel crown
            var headMesh = GetOrBuild("LampFinnedHead", () => Lathe(new[]
            {
                new Ring(.042f, .0182f),
                new Ring(.046f, .0242f), // Cooling fin 1
                new Ring(.049f, .0210f),
                new Ring(.052f, .0255f), // Cooling fin 2
                new Ring(.055f, .0222f),
                new Ring(.058f, .0268f), // Cooling fin 3
                new Ring(.061f, .0240f),
                new Ring(.065f, .0275f), // Main bezel
                new Ring(.081f, .0275f),
                new Ring(.0835f, .0255f), // Bezel lip
                new Ring(.0835f, .0225f), // Inner bezel step
                new Ring(.0765f, .0140f), // Concave parabolic reflector dish!
            }, 22, alongY: false, capStart: true, capEnd: false));
            AttachMesh(root, "Lamp head", headMesh, BrushedAlloy);

            // Recessed glowing COB LED emitter lens
            var lensMesh = GetOrBuild("LampLedLens", () => Lathe(new[]
            {
                new Ring(.0762f, .001f),
                new Ring(.0768f, .0135f),
                new Ring(.0795f, .0218f),
                new Ring(.0805f, .0218f),
            }, 20, alongY: false, capStart: false, capEnd: true));
            lensRenderer = AttachMesh(root, "Reflector lens", lensMesh, LedLens(false), castShadows: false).GetComponent<Renderer>();
        }

        // =========================================================================
        // 3. HIGH-PRESSURE WASH GUN (Shared by SedanWash & FleetWashStation)
        //    Preserves exact "Rubber palm grip" & "Trigger" transforms for CheckGunContact!
        // =========================================================================
        public static void BuildWashGunVisuals(Transform frame, bool fullLengthBarrel,
            out Transform sprayTrigger, out Renderer nozzleRing, out Transform handleTail)
        {
            // 1. Ergonomic rubber palm grip (keeps exact CheckGunContact transform & scale!)
            var handle = WorkshopProps.Node(frame, "Rubber palm grip", Vector3.zero);
            handle.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);
            handle.transform.localScale = new Vector3(.037f, .099f, .051f);
            // Unit-space (-0.5..+0.5) contoured ergonomic pistol grip so world bounds match exact 37x99x51 mm!
            var gripUnitMesh = GetOrBuild("WashGunGripUnit", () => Lathe(new[]
            {
                new Ring(-.50f, .44f, false, 1.0f, 1.0f),
                new Ring(-.44f, .50f, false, 1.0f, 1.0f), // Bottom flange
                new Ring(-.32f, .46f, false, .96f, .96f),
                new Ring(-.08f, .50f, false, 1.0f, 1.0f), // Palm swell
                new Ring(.20f, .47f, false, .96f, .96f),
                new Ring(.42f, .49f, false, 1.0f, .98f),
                new Ring(.50f, .45f, false, .95f, .95f),
            }, 16, alongY: true, capStart: true, capEnd: true, fluteDepth: .028f, fluteCount: 8));
            handle.AddComponent<MeshFilter>().sharedMesh = gripUnitMesh;
            handle.AddComponent<MeshRenderer>().sharedMaterial = MatteRubber;

            // 2. Sculpted trigger blade (keeps exact CheckGunContact transform & scale!)
            var trigger = WorkshopProps.Node(frame, "Trigger", new Vector3(0, .019f, .048f));
            trigger.transform.localScale = new Vector3(.014f, .034f, .014f);
            var triggerUnitMesh = GetOrBuild("WashGunTriggerUnit", () => BeveledBox(Vector3.one, .16f));
            trigger.AddComponent<MeshFilter>().sharedMesh = triggerUnitMesh;
            trigger.AddComponent<MeshRenderer>().sharedMaterial = MachinedBrass;
            sprayTrigger = trigger.transform;

            // 3. Sculpted anodized-teal outer washer housing with chamfered shroud & upper spine
            var housingMesh = GetOrBuild("WashGunHousing", () =>
            {
                var mainBody = BeveledBox(new Vector3(.048f, .046f, .148f), .0085f);
                var upperSpine = BeveledBox(new Vector3(.034f, .014f, .126f), .004f);
                var noseCollar = Lathe(new[]
                {
                    new Ring(.070f, .0225f),
                    new Ring(.088f, .0195f),
                    new Ring(.098f, .0160f),
                }, 16);
                return CombineParts(
                    (mainBody, Matrix4x4.Translate(new Vector3(0, .056f, .026f))),
                    (upperSpine, Matrix4x4.Translate(new Vector3(0, .081f, .022f))),
                    (noseCollar, Matrix4x4.Translate(new Vector3(0, .056f, 0f)))
                );
            });
            AttachMesh(frame, "Teal washer housing", housingMesh, AnodizedTeal);

            // 4. Matte rubber trigger guard bow + rear cap + insulated front lance grip sleeve
            float barrelEnd = fullLengthBarrel ? .265f : .255f;
            var rubberTrimMesh = GetOrBuild(fullLengthBarrel ? "WashGunRubberFull" : "WashGunRubberCompact", () =>
            {
                var guardBottom = BeveledBox(new Vector3(.016f, .010f, .072f), .003f);
                var guardFront = BeveledBox(new Vector3(.016f, .068f, .012f), .003f);
                var rearBumper = BeveledBox(new Vector3(.044f, .040f, .014f), .005f);
                var ventRib = BeveledBox(new Vector3(.051f, .0045f, .058f), .0012f);
                var lanceSleeve = Lathe(new[]
                {
                    new Ring(.122f, .0120f),
                    new Ring(.126f, .0148f),
                    new Ring(.178f, .0148f),
                    new Ring(.182f, .0120f),
                }, 14, alongY: false, capStart: true, capEnd: true, fluteDepth: .0009f, fluteCount: 10);
                return CombineParts(
                    (guardBottom, Matrix4x4.Translate(new Vector3(0, -.024f, .042f))),
                    (guardFront, Matrix4x4.TRS(new Vector3(0, .009f, .079f), Quaternion.Euler(10f, 0, 0), Vector3.one)),
                    (rearBumper, Matrix4x4.Translate(new Vector3(0, .056f, -.049f))),
                    (ventRib, Matrix4x4.Translate(new Vector3(0, .064f, .012f))),
                    (ventRib, Matrix4x4.Translate(new Vector3(0, .054f, .012f))),
                    (ventRib, Matrix4x4.Translate(new Vector3(0, .044f, .012f))),
                    (lanceSleeve, Matrix4x4.Translate(new Vector3(0, .057f, 0f)))
                );
            });
            AttachMesh(frame, "Wash gun rubber trim", rubberTrimMesh, MatteRubber);

            // 5. Chrome-steel pressure lance barrel & gauge bezel
            var chromeLanceMesh = GetOrBuild(fullLengthBarrel ? "WashGunLanceFull" : "WashGunLanceCompact", () =>
            {
                var barrel = Lathe(new[]
                {
                    new Ring(.098f, .0105f),
                    new Ring(barrelEnd - .015f, .0098f),
                    new Ring(barrelEnd - .012f, .0122f),
                    new Ring(barrelEnd, .0118f),
                }, 16);
                var gaugeBezel = Lathe(new[]
                {
                    new Ring(-.005f, .0145f),
                    new Ring(.004f, .0145f),
                    new Ring(.0055f, .0130f),
                }, 16);
                return CombineParts(
                    (barrel, Matrix4x4.Translate(new Vector3(0, .057f, 0f))),
                    (gaugeBezel, Matrix4x4.TRS(new Vector3(.026f, .058f, -.016f), Quaternion.Euler(0, 90f, 0), Vector3.one))
                );
            });
            AttachMesh(frame, "Pressure lance", chromeLanceMesh, ChromeSteel);

            // 6. Side mini pressure gauge face & red indicator needle (classic mechanic's detail visible in VR!)
            var dialMesh = GetOrBuild("WashGunDialFace", () => Lathe(new[]
            {
                new Ring(0f, .0118f),
                new Ring(.0015f, .0118f),
            }, 14));
            AttachMesh(frame, "Pressure gauge face", dialMesh, DialFace,
                new Vector3(.0305f, .058f, -.016f), Quaternion.Euler(0, 90f, 0), castShadows: false);
            var needleMesh = GetOrBuild("WashGunDialNeedle", () => BeveledBox(new Vector3(.0018f, .0092f, .0014f), .0003f));
            AttachMesh(frame, "Pressure gauge needle", needleMesh, DialNeedle,
                new Vector3(.0322f, .060f, -.014f), Quaternion.Euler(34f, 0f, 0f), castShadows: false);

            // 7. Machined brass quick-connect union & bottom swivel hose coupling
            var brassUnionMesh = GetOrBuild("WashGunBrassUnion", () =>
            {
                var hexUnion = Lathe(new[]
                {
                    new Ring(.094f, .0175f),
                    new Ring(.112f, .0175f),
                }, 6); // 6-sided hex wrench flats!
                var swivel = Lathe(new[]
                {
                    new Ring(-.071f, .0115f),
                    new Ring(-.066f, .0148f),
                    new Ring(-.052f, .0148f),
                    new Ring(-.048f, .0125f),
                }, 6, alongY: true);
                return CombineParts(
                    (hexUnion, Matrix4x4.Translate(new Vector3(0, .057f, 0f))),
                    (swivel, Matrix4x4.TRS(new Vector3(0, 0, -.014f), Quaternion.Euler(-12f, 0, 0), Vector3.one))
                );
            });
            AttachMesh(frame, "Brass fittings", brassUnionMesh, MachinedBrass);
            handleTail = WorkshopProps.Node(frame, "Hose coupling", new Vector3(0, -.068f, -.016f)).transform;

            // 8. Quick-change flared flat-fan nozzle (tints to TitaniumGold with TurboWash!)
            var nozzleMesh = GetOrBuild("WashGunFanNozzle", () => Lathe(new[]
            {
                new Ring(-.017f, .0135f),
                new Ring(-.012f, .0172f), // Hex quick-connect collar
                new Ring(.002f, .0172f),
                new Ring(.006f, .0138f),
                new Ring(.014f, .0160f, false, 1.0f, .62f), // Flattened fan-spray nozzle tip!
                new Ring(.017f, .0145f, false, 1.0f, .56f),
            }, 12));
            var nozzleGo = AttachMesh(frame, "Fan nozzle", nozzleMesh, MachinedBrass,
                new Vector3(0, .057f, barrelEnd + .004f));
            nozzleRing = nozzleGo.GetComponent<Renderer>();
        }

        // =========================================================================
        // 4. CAR #2 FIBREGLASS CLEANING PENCIL (CabinJob)
        // =========================================================================
        public static void BuildCleaningPencilVisuals(Transform parent)
        {
            var bodyMesh = GetOrBuild("CleaningPencilBody", () =>
            {
                var hexBarrel = Lathe(new[]
                {
                    new Ring(-.058f, .0095f),
                    new Ring(-.052f, .0130f),
                    new Ring(.044f, .0130f),
                    new Ring(.054f, .0095f),
                }, 6); // Classic hexagonal drafting/mechanic's pencil body
                var clip = BeveledBox(new Vector3(.004f, .0035f, .048f), .0008f);
                return CombineParts(
                    (hexBarrel, Matrix4x4.identity),
                    (clip, Matrix4x4.Translate(new Vector3(0, .0142f, -.022f)))
                );
            });
            AttachMesh(parent, "Pencil anodized barrel", bodyMesh, SafetyOrange);

            var colletMesh = GetOrBuild("CleaningPencilCollet", () => Lathe(new[]
            {
                new Ring(.052f, .0102f),
                new Ring(.058f, .0112f),
                new Ring(.064f, .0086f),
                new Ring(.076f, .0062f),
            }, 14));
            AttachMesh(parent, "Brass collet chuck", colletMesh, MachinedBrass);

            var bristleMesh = GetOrBuild("CleaningPencilBristles", () => Lathe(new[]
            {
                new Ring(.074f, .0054f),
                new Ring(.091f, .0046f),
            }, 12));
            AttachMesh(parent, "Fibreglass bristle tip", bristleMesh, FibreBristle);
        }

        // =========================================================================
        // 5. CAR #3 VALVE CORE DRIVER, LEAK FLUID BOTTLE & REPLACEMENT CORE (WheelJob)
        // =========================================================================
        public static void BuildValveCoreDriverVisuals(Transform parent)
        {
            // Classic 6-flute ergonomic amber mechanic's handle
            var handleMesh = GetOrBuild("ValveDriverHandle", () => Lathe(new[]
            {
                new Ring(-.053f, .0095f),
                new Ring(-.047f, .0168f),
                new Ring(-.010f, .0176f),
                new Ring(.022f, .0164f),
                new Ring(.036f, .0118f), // Thumb neck waist
                new Ring(.046f, .0145f), // Front guard flange
                new Ring(.053f, .0110f),
            }, 18, alongY: false, capStart: true, capEnd: true, fluteDepth: .0022f, fluteCount: 6));
            AttachMesh(parent, "Fluted driver handle", handleMesh, SafetyOrange);

            // Chrome bolster ferrule + slender shaft + authentic slotted V-fork tip (z -> +0.106)
            var shaftMesh = GetOrBuild("ValveDriverShaft", () =>
            {
                var shaft = Lathe(new[]
                {
                    new Ring(.051f, .0095f),
                    new Ring(.057f, .0075f),
                    new Ring(.060f, .0048f),
                    new Ring(.096f, .0046f),
                    new Ring(.100f, .0062f),
                }, 14);
                var prong = BeveledBox(new Vector3(.0030f, .0075f, .011f), .0006f);
                return CombineParts(
                    (shaft, Matrix4x4.identity),
                    (prong, Matrix4x4.Translate(new Vector3(-.0036f, 0, .103f))),
                    (prong, Matrix4x4.Translate(new Vector3(.0036f, 0, .103f)))
                );
            });
            AttachMesh(parent, "Chrome forked shaft", shaftMesh, ChromeSteel);
        }

        public static void BuildLeakBottleVisuals(Transform parent)
        {
            // Contoured squeeze flask body
            var flaskMesh = GetOrBuild("LeakBottleFlask", () => Lathe(new[]
            {
                new Ring(-.053f, .021f, false, 1.08f, .86f),
                new Ring(-.048f, .0265f, false, 1.08f, .86f),
                new Ring(-.006f, .0245f, false, 1.05f, .84f), // Ergonomic squeeze waist
                new Ring(.028f, .0260f, false, 1.08f, .86f),
                new Ring(.046f, .0135f, false, 1.0f, 1.0f), // Bottle shoulder
                new Ring(.054f, .0120f),
            }, 18, alongY: true));
            AttachMesh(parent, "Contoured squeeze flask", flaskMesh, AnodizedTeal);

            // Knurled cap + angled applicator spout reaching (0, .080, .054)
            var capAndSpoutMesh = GetOrBuild("LeakBottleSpout", () =>
            {
                var cap = Lathe(new[]
                {
                    new Ring(.047f, .0142f),
                    new Ring(.060f, .0142f),
                }, 16, alongY: true, fluteDepth: .0009f, fluteCount: 16);
                Vector3 from = new Vector3(0, .056f, 0);
                Vector3 to = new Vector3(0, .080f, .056f);
                Vector3 dir = to - from;
                var tube = Lathe(new[]
                {
                    new Ring(0f, .0068f),
                    new Ring(dir.magnitude, .0048f),
                }, 12);
                return CombineParts(
                    (cap, Matrix4x4.identity),
                    (tube, Matrix4x4.TRS(from, Quaternion.LookRotation(dir.normalized, Vector3.up), Vector3.one))
                );
            });
            AttachMesh(parent, "Cap and applicator spout", capAndSpoutMesh, BrushedAlloy);

            // Green soap-soaked dauber sponge tip at (0, .080, .063)
            var dauberMesh = GetOrBuild("LeakBottleDauber", () => Lathe(new[]
            {
                new Ring(-.012f, .0065f),
                new Ring(-.003f, .0108f),
                new Ring(.008f, .0102f),
                new Ring(.013f, .0055f),
            }, 14));
            AttachMesh(parent, "Fluid wick dauber", dauberMesh, SoapGreen, new Vector3(0, .080f, .063f));
        }

        public static void BuildCoreSleeveVisuals(Transform parent)
        {
            var sleeveMesh = GetOrBuild("CoreInsertionSleeve", () => Lathe(new[]
            {
                new Ring(-.033f, .0145f),
                new Ring(-.028f, .0178f),
                new Ring(.022f, .0178f),
                new Ring(.033f, .0135f),
            }, 16, alongY: false, capStart: true, capEnd: true, fluteDepth: .0011f, fluteCount: 12));
            AttachMesh(parent, "Knurled insertion sleeve", sleeveMesh, AnodizedTeal);

            var coreMesh = GetOrBuild("NewBrassSchraderCore", () => Lathe(new[]
            {
                new Ring(.028f, .0055f),
                new Ring(.038f, .0064f), // Threaded body
                new Ring(.052f, .0048f),
                new Ring(.060f, .0062f), // Seal collar
                new Ring(.066f, .0024f), // Valve stem pin
                new Ring(.070f, .0020f),
            }, 12));
            AttachMesh(parent, "New brass valve core", coreMesh, MachinedBrass);
        }

        // =========================================================================
        // 6. CAR #1 ENGINE BAY PARTS (Bulb Carrier, Hex Bolt, Coolant Petcock, Hood Liner)
        // =========================================================================
        public static void BuildBulbCarrierVisuals(Transform carrier, bool worn)
        {
            // Contoured twist-lock polymer base with ergonomic ribbed grip tab
            var baseMesh = GetOrBuild("BulbCarrierBase", () =>
            {
                var collar = BeveledBox(new Vector3(.051f, .014f, .034f), .0032f);
                var tab = BeveledBox(new Vector3(.018f, .015f, .026f), .0028f);
                var rib = BeveledBox(new Vector3(.020f, .0022f, .020f), .0006f);
                return CombineParts(
                    (collar, Matrix4x4.identity),
                    (tab, Matrix4x4.Translate(new Vector3(.011f, .012f, 0f))),
                    (rib, Matrix4x4.Translate(new Vector3(.011f, .014f, 0f))),
                    (rib, Matrix4x4.Translate(new Vector3(.011f, .010f, 0f)))
                );
            });
            AttachMesh(carrier, "Keyed collar", baseMesh, worn ? MatteRubber : AnodizedTeal, castShadows: false);

            // Machined chrome mounting flange + halogen bulb glare-shield tip
            var chromeMesh = GetOrBuild("BulbCarrierMetal", () =>
            {
                var flange = Lathe(new[]
                {
                    new Ring(-.0105f, .0158f),
                    new Ring(-.0070f, .0168f),
                    new Ring(-.0055f, .0152f),
                }, 16, alongY: true);
                var cap = Lathe(new[]
                {
                    new Ring(-.0345f, .0038f),
                    new Ring(-.0330f, .0062f),
                    new Ring(-.0295f, .0066f),
                }, 14, alongY: true);
                return CombineParts((flange, Matrix4x4.identity), (cap, Matrix4x4.identity));
            });
            AttachMesh(carrier, "Flange collar", chromeMesh, worn ? DarkGunmetal : ChromeSteel, castShadows: false);

            // 3 Brass electrical spade contacts on the carrier rim
            var spadesMesh = GetOrBuild("BulbCarrierSpades", () =>
            {
                var pin = BeveledBox(new Vector3(.004f, .007f, .0025f), .0004f);
                return CombineParts(
                    (pin, Matrix4x4.Translate(new Vector3(-.016f, .010f, -.007f))),
                    (pin, Matrix4x4.Translate(new Vector3(-.016f, .010f, 0f))),
                    (pin, Matrix4x4.Translate(new Vector3(-.016f, .010f, .007f)))
                );
            });
            AttachMesh(carrier, "Spade terminals", spadesMesh, worn ? DarkGunmetal : MachinedBrass, castShadows: false);

            // Lathed halogen glass envelope (smoked blown glass on worn bulb vs crystal gloss on new bulb)
            var glassMesh = GetOrBuild("BulbGlassEnvelope", () => Lathe(new[]
            {
                new Ring(-.0325f, .0058f),
                new Ring(-.0285f, .0088f),
                new Ring(-.0160f, .0088f),
                new Ring(-.0100f, .0076f),
            }, 16, alongY: true));
            AttachMesh(carrier, "Bulb envelope", glassMesh, worn ? SmokedGlass : CrystalGlass, castShadows: false);
        }

        public static void BuildHexRetainerHardware(Transform parent, out Transform swingClamp)
        {
            var bossMesh = GetOrBuild("LampRetainerBoss", () => BeveledBox(new Vector3(.041f, .038f, .045f), .004f));
            AttachMesh(parent, "Retainer boss", bossMesh, DarkGunmetal, new Vector3(0, -.028f, 0), castShadows: false);

            var hexScrewMesh = GetOrBuild("LampRetainerHexBolt", () => Lathe(new[]
            {
                new Ring(-.010f, .0115f),
                new Ring(-.008f, .0115f),
                new Ring(-.008f, .0095f),
                new Ring(.000f, .0095f),
                new Ring(.0015f, .0078f),
            }, 6, alongY: true));
            AttachMesh(parent, "Captive hex screw", hexScrewMesh, ChromeSteel, castShadows: false);

            var washerMesh = GetOrBuild("LampRetainerWasher", () => Lathe(new[]
            {
                new Ring(-.0128f, .0128f),
                new Ring(-.0102f, .0128f),
            }, 16, alongY: true));
            AttachMesh(parent, "Retainer washer", washerMesh, MachinedBrass, castShadows: false);

            var clampMesh = GetOrBuild("LampSwingClamp", () => BeveledBox(new Vector3(.064f, .008f, .017f), .002f));
            // Keep exact child name "Swing clamp" for SedanEngineExercise verification.
            swingClamp = AttachMesh(parent, "Swing clamp", clampMesh, SafetyOrange,
                new Vector3(.020f, -.013f, 0), castShadows: false).transform;
        }

        public static void BuildCoolantPetcockVisuals(Transform drain)
        {
            var manifoldMesh = GetOrBuild("CoolantPetcockBody", () => Lathe(new[]
            {
                new Ring(-.024f, .0125f),
                new Ring(-.016f, .0145f),
                new Ring(.001f, .0145f),
                new Ring(.004f, .0115f),
            }, 14, alongY: true));
            AttachMesh(drain, "Drain valve body", manifoldMesh, DarkGunmetal, castShadows: false);

            // Translucent-style green coolant sight collar
            var sightMesh = GetOrBuild("CoolantSightBand", () => Lathe(new[]
            {
                new Ring(-.013f, .0150f),
                new Ring(-.004f, .0150f),
            }, 14, alongY: true));
            AttachMesh(drain, "Coolant sight ring", sightMesh, SoapGreen, castShadows: false);

            // Machined brass T-handle petcock turn valve
            var tapMesh = GetOrBuild("CoolantPetcockTap", () =>
            {
                var stem = Lathe(new[] { new Ring(.003f, .0065f), new Ring(.014f, .0065f) }, 12, alongY: true);
                var wing = BeveledBox(new Vector3(.034f, .007f, .009f), .0018f);
                return CombineParts(
                    (stem, Matrix4x4.identity),
                    (wing, Matrix4x4.Translate(new Vector3(0, .014f, 0)))
                );
            });
            AttachMesh(drain, "Recovery pump valve", tapMesh, MachinedBrass, castShadows: false);
        }

        public static void BuildHoodUndersideLiner(Transform bonnetLip, Vector3 hoodPivot)
        {
            // All coordinates are in hood-pivot space so the underside liner rotates and slides
            // in exact lockstep with HoodMoving while remaining completely hidden when closed.
            var feltMesh = GetOrBuild("HoodUnderFelt", () =>
            {
                // Slight pitch matching Ashford64 bonnet slope (~-5.5 deg toward front nose)
                var pad = BeveledBox(new Vector3(1.04f, .012f, .80f), .004f);
                return pad;
            });
            Vector3 midLocal = new Vector3(0f, .878f, 1.44f) - hoodPivot;
            Quaternion slope = Quaternion.Euler(4.8f, 0f, 0f);
            AttachMesh(bonnetLip, "Under-hood insulation mat", feltMesh, UnderHoodFelt, midLocal, slope, castShadows: false);

            // Stamped gunmetal structural perimeter + X-bracing reinforcement ribs
            var ribsMesh = GetOrBuild("HoodUnderRibs", () =>
            {
                var railSide = BeveledBox(new Vector3(.036f, .016f, .86f), .004f);
                var railFront = BeveledBox(new Vector3(1.12f, .016f, .038f), .004f);
                var diag = BeveledBox(new Vector3(.028f, .015f, .96f), .003f);
                return CombineParts(
                    (railSide, Matrix4x4.Translate(new Vector3(-.54f, -.002f, 0f))),
                    (railSide, Matrix4x4.Translate(new Vector3(.54f, -.002f, 0f))),
                    (railFront, Matrix4x4.Translate(new Vector3(0f, -.002f, .42f))),
                    (railFront, Matrix4x4.Translate(new Vector3(0f, -.002f, -.42f))),
                    (diag, Matrix4x4.TRS(new Vector3(0f, -.003f, 0f), Quaternion.Euler(0f, 48f, 0f), Vector3.one)),
                    (diag, Matrix4x4.TRS(new Vector3(0f, -.003f, 0f), Quaternion.Euler(0f, -48f, 0f), Vector3.one))
                );
            });
            AttachMesh(bonnetLip, "Under-hood structural ribs", ribsMesh, DarkGunmetal, midLocal, slope, castShadows: false);

            // Chrome center latch striker loop near inner front lip
            var strikerMesh = GetOrBuild("HoodStrikerLoop", () =>
            {
                var plate = BeveledBox(new Vector3(.084f, .008f, .036f), .002f);
                var bar = BeveledBox(new Vector3(.042f, .022f, .009f), .002f);
                return CombineParts(
                    (plate, Matrix4x4.identity),
                    (bar, Matrix4x4.Translate(new Vector3(0f, -.014f, 0f)))
                );
            });
            AttachMesh(bonnetLip, "Hood latch striker", strikerMesh, ChromeSteel,
                new Vector3(0f, .826f, 1.915f) - hoodPivot, slope, castShadows: false);

            // High-visibility under-hood service caution decal placard (visible only when hood is open!)
            var placardBorder = GetOrBuild("HoodCautionBorder", () => BeveledBox(new Vector3(.292f, .004f, .092f), .001f));
            var borderGo = AttachMesh(bonnetLip, "Under-hood caution frame", placardBorder, MatteRubber,
                new Vector3(.27f, .835f, 1.835f) - hoodPivot, slope, castShadows: false);
            var placardMesh = GetOrBuild("HoodCautionPlacard", () => BeveledBox(new Vector3(.276f, .004f, .078f), .001f));
            var placard = AttachMesh(borderGo.transform, "Under-hood caution decal", placardMesh, CautionYellow,
                new Vector3(0f, -.0018f, 0f), castShadows: false);
            var text = WorkshopProps.Label(placard.transform, "[!] HOT COOLANT\n注意高温冷却液", new Vector3(0f, -.0032f, 0f), .022f);
            text.transform.localRotation = Quaternion.Euler(-90f, 180f, 0f);
            text.fontStyle = TMPro.FontStyles.Bold;
            text.color = new Color32(18, 20, 22, 255);
            WorkshopLocale.Apply(text);
        }

        public static Mesh MakeBevelButtonMesh(Vector3 size) =>
            GetOrBuild($"BevelBtn_{size.x:F3}_{size.y:F3}_{size.z:F3}",
                () => BeveledBox(size, Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * .16f));

        public static Mesh BuildKnurledKnobMesh(float diameter, float depth) =>
            GetOrBuild($"KnurledKnob_{diameter:F3}_{depth:F3}", () =>
            {
                float r = diameter * .5f;
                float hz = depth * .5f;
                return Lathe(new[]
                {
                    new Ring(-hz, r * .92f),
                    new Ring(-hz + .003f, r),
                    new Ring(hz - .004f, r),
                    new Ring(hz, r * .88f),
                }, 20, alongY: false, capStart: true, capEnd: true, fluteDepth: r * .055f, fluteCount: 16);
            });

        /// <summary>Chamfered flanged 6-point forged lug nut mesh in unit Cylinder scale (-1..+1 Y, radius 0.5).</summary>
        public static Mesh BuildAcornLugNutMesh() =>
            GetOrBuild("AcornLugNutUnit", () => Lathe(new[]
            {
                new Ring(-1.00f, .62f), // Conical flange base
                new Ring(-.72f, .62f),
                new Ring(-.62f, .52f), // Hex flat body
                new Ring(.62f, .52f),
                new Ring(.88f, .40f),  // Acorn crown chamfer
                new Ring(1.00f, .24f),
            }, 6, alongY: true, capStart: true, capEnd: true));

        /// <summary>Realistic corroded brass Schrader valve core for Car #3 catch tray.</summary>
        public static GameObject BuildRemovedCoreVisuals(Transform parent, Vector3 localPos)
        {
            var root = WorkshopProps.Node(parent, "Removed core in catch tray", localPos);
            var mesh = GetOrBuild("RemovedSchraderCore", () => Lathe(new[]
            {
                new Ring(-.024f, .0022f),
                new Ring(-.018f, .0054f),
                new Ring(-.002f, .0062f),
                new Ring(.008f, .0048f),
                new Ring(.016f, .0060f),
                new Ring(.024f, .0024f),
            }, 12));
            AttachMesh(root.transform, "Corroded brass core", mesh, MachinedBrass, castShadows: false);
            var sealMesh = GetOrBuild("RemovedSchraderSeal", () => Lathe(new[]
            {
                new Ring(-.004f, .0068f),
                new Ring(.004f, .0068f),
            }, 12));
            AttachMesh(root.transform, "Worn elastomer seal", sealMesh, MechanicRed, castShadows: false);
            return root;
        }

        /// <summary>Molded TR413 rubber valve stem + brass barrel + recessed Schrader pin on Car #3 wheel.</summary>
        public static void BuildValveStemVisuals(Transform stem, out Transform visibleCore)
        {
            var rubberMesh = GetOrBuild("TR413RubberStem", () => Lathe(new[]
            {
                new Ring(-.022f, .0165f),
                new Ring(-.010f, .0145f),
                new Ring(.006f, .0120f),
                new Ring(.014f, .0108f),
            }, 16, alongY: true));
            AttachMesh(stem, "Valve stem rubber", rubberMesh, MatteRubber, Vector3.zero, Quaternion.Euler(0, 0, -90), castShadows: false);

            var barrelMesh = GetOrBuild("TR413BrassBarrel", () => Lathe(new[]
            {
                new Ring(.012f, .0096f),
                new Ring(.024f, .0094f),
                new Ring(.026f, .0082f),
            }, 14, alongY: true));
            AttachMesh(stem, "Threaded valve barrel", barrelMesh, ChromeSteel, Vector3.zero, Quaternion.Euler(0, 0, -90), castShadows: false);

            visibleCore = WorkshopProps.Node(stem, "Fitted valve core", new Vector3(.026f, 0, 0)).transform;
            var pinMesh = GetOrBuild("FittedSchraderPin", () => Lathe(new[]
            {
                new Ring(-.008f, .0068f),
                new Ring(.003f, .0068f),
                new Ring(.004f, .0028f),
                new Ring(.011f, .0026f),
            }, 12, alongY: true));
            AttachMesh(visibleCore, "Valve pin", pinMesh, MachinedBrass, Vector3.zero, Quaternion.Euler(0, 0, -90), castShadows: false);
        }

        /// <summary>
        /// Enhances imported fleet vehicle clearcoat, glass, alloy and rubber PBR response on runtime instances
        /// without mutating shared project material assets. Returns cloned materials for clean OnDisable disposal.
        /// </summary>
        public static List<Material> UpgradeFleetVehicleMaterials(Transform vehicleRoot)
        {
            var created = new List<Material>();
            if (!vehicleRoot) return created;
            foreach (var r in vehicleRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                var src = r.sharedMaterials;
                if (src == null || src.Length == 0) continue;
                var upgraded = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    if (!src[i]) continue;
                    var clone = new Material(src[i]) { name = src[i].name + " (PBR)" };
                    string n = src[i].name.ToLowerInvariant();
                    Color col = clone.HasProperty("_BaseColor") ? clone.GetColor("_BaseColor") : clone.color;
                    float lum = col.r * .299f + col.g * .587f + col.b * .114f;
                    if (n.Contains("glass") || n.Contains("window") || n.Contains("windscreen"))
                    {
                        if (clone.HasProperty("_Metallic")) clone.SetFloat("_Metallic", .14f);
                        if (clone.HasProperty("_Smoothness")) clone.SetFloat("_Smoothness", .92f);
                    }
                    else if (n.Contains("tyre") || n.Contains("tire") || n.Contains("rubber") || n.Contains("bumper") || lum < .16f)
                    {
                        if (clone.HasProperty("_Metallic")) clone.SetFloat("_Metallic", .04f);
                        if (clone.HasProperty("_Smoothness")) clone.SetFloat("_Smoothness", .18f);
                    }
                    else if (n.Contains("chrome") || n.Contains("alloy") || n.Contains("rim") || n.Contains("steel") || n.Contains("metal"))
                    {
                        // Satin metallic so silver wheel rims & chrome trim stay bright inside the garage.
                        if (clone.HasProperty("_Metallic")) clone.SetFloat("_Metallic", .44f);
                        if (clone.HasProperty("_Smoothness")) clone.SetFloat("_Smoothness", .74f);
                    }
                    else if (n.Contains("lamp") || n.Contains("lens") || n.Contains("light") || n.Contains("tail"))
                    {
                        if (clone.HasProperty("_Metallic")) clone.SetFloat("_Metallic", .12f);
                        if (clone.HasProperty("_Smoothness")) clone.SetFloat("_Smoothness", .88f);
                    }
                    else
                    {
                        // Automotive clearcoat body paint (preserve white/cream van paint brightness!)
                        if (clone.HasProperty("_Metallic")) clone.SetFloat("_Metallic", .18f);
                        if (clone.HasProperty("_Smoothness")) clone.SetFloat("_Smoothness", .76f);
                    }
                    upgraded[i] = clone;
                    created.Add(clone);
                }
                r.sharedMaterials = upgraded;
            }
            return created;
        }
    }
}
