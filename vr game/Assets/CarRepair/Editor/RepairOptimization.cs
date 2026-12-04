using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CarRepair.Editor
{
    public static class RepairOptimization
    {
        const string Folder = "Assets/CarRepair/Optimization";
        const string Geometry = Folder + "/Geometry";
        const string Baked = Folder + "/Baked";
        const string OriginalModels = "Assets/CarRepair/Models/";
        const string Combined = "Combined ";
        static readonly HashSet<string> CabinSurfaces = new HashSet<string>
            { "Driver seat", "Passenger seat", "Instruments", "Centre stack" };
        // These small open sheets meet adjacent panels edge-to-edge. Keep
        // their original vertices when baking the combined inner stampings.
        static readonly string[] SealingSurfaces = { "Engine bay side apron", "Floor stamping",
            "Luggage compartment side", "Engine lower splash tray", "Passenger compartment firewall",
            "Radiator side seal" };

        public static void Configure(GameObject vehicle)
        {
            EnsureFolders();
            var transforms = vehicle.GetComponentsInChildren<Transform>(true);
            Transform Node(string name) => transforms.Last(t => t.name == name);
            var originalVisuals = InstallNearMeshes(vehicle);
            void CombineAt(Transform host, string label, IEnumerable<MeshRenderer> inputs) =>
                Merge(host, label, inputs, originalVisuals);
            foreach (var name in CabinSurfaces)
            {
                var renderer = Node(name).GetComponent<MeshRenderer>();
                if (renderer.sharedMaterials.Length > 3) PackCabin(renderer);
            }

            var shell = Node("BodyShell").parent;
            var hinge = Node("HoodHinge");
            var engine = Node("EngineBay");
            var assembly = Node("EngineAssembly");
            var cowl = Node("Cowl enclosure");
            var radiator = Node("Radiator");
            var airbox = Node("Air cleaner housing");
            CombineAt(shell, "Fixed hinge hardware", Direct(shell, "Bonnet hinge"));
            CombineAt(hinge, "Moving hinge hardware", Direct(hinge, "Bonnet hinge"));
            CombineAt(cowl, "Cowl vents", Direct(cowl, "Wiper vent"));
            CombineAt(radiator, "Radiator fins and tanks", Direct(radiator, "Cooling fin", "End tank"));
            CombineAt(assembly, "Block reinforcing webs", Direct(assembly, "Cast reinforcing web"));
            CombineAt(airbox, "Air cleaner lid ribs", engine.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.name.StartsWith("Filter lid rib", StringComparison.Ordinal)));

            var cabin = Node("Cabin");
            CombineAt(cabin, "Cabin fixed trim", ChildRenderers(cabin).Where(r =>
                !CabinSurfaces.Contains(r.name) && !r.name.StartsWith("Tachometer", StringComparison.Ordinal)
                && r.name != "Steering wheel" && r.name != "Pedals"));
            var exterior = Node("Exterior fittings");
            CombineAt(exterior, "Exterior trim", ChildRenderers(exterior).Where(r =>
                !r.sharedMaterials.Any(m => m && m.renderQueue >= (int)RenderQueue.Transparent)));
            var closeouts = Node("Shell closeouts");
            CombineAt(closeouts, "Fixed inner stampings", ChildRenderers(closeouts));

            // Each cover keeps its own renderer tree and can be grabbed, swapped
            // or displayed on the bench independently of the engine assembly.
            foreach (var name in new[] { "ValveCover_Serviceable", "ValveCover_Damaged" })
            {
                var cover = Node(name);
                var stem = name.EndsWith("Damaged", StringComparison.Ordinal) ? "Damaged" : "Serviceable";
                CombineAt(cover, stem + " cover details", cover.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(r => !r.GetComponent<Collider>() && r.transform != cover));
            }
            var rail = Node("Fuel rail");
            CombineAt(rail, "Fuel rail hardware", ChildRenderers(rail));
            AssetDatabase.SaveAssets();
        }

        public static void ConfigureBay(GameObject bay)
        {
            EnsureFolders();
            var lift = bay.transform.Find("VehicleLift");
            if (!lift) throw new InvalidDataException("CarBay is missing its VehicleLift station");
            var originalVisuals = InstallNearMeshes(lift.gameObject);
            // Only decorative fixed hardware is coalesced. The tracks, lift
            // arms, pads and any collider-bearing components retain their transforms.
            Merge(lift, "Lift fixed hardware", lift.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => !r.GetComponent<Collider>() && !r.name.StartsWith("Lift pad", StringComparison.Ordinal)
                    && !r.name.StartsWith("Wheel track", StringComparison.Ordinal)
                    && !r.name.StartsWith("Telescoping arm", StringComparison.Ordinal)
                    && !r.name.StartsWith("Arm sleeve", StringComparison.Ordinal)), originalVisuals);
            AssetDatabase.SaveAssets();
            Debug.Log("CarBay " + Measure(bay));
        }

        internal static void MergeWorkshopSection(Transform section, string label, IEnumerable<MeshRenderer> candidates, bool shadows)
        {
            EnsureFolders();
            Merge(section,label,candidates,new Dictionary<Renderer,OriginalVisual>());
            var combined=section.Find(Combined+label);
            if(!combined) return;
            var renderer=combined.GetComponent<MeshRenderer>();
            PackPalette(renderer,renderer.sharedMaterials
                .Select((material,index)=>(material,index))
                .Where(item=>CanPackSolid(item.material)).Select(item=>item.index).ToArray());
            renderer.shadowCastingMode=shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(combined.gameObject,StaticEditorFlags.BatchingStatic);
        }

        static bool CanPackSolid(Material material)
        {
            return material.shader.name=="Universal Render Pipeline/Lit" && !material.GetTexture("_BaseMap")
                && !material.GetTexture("_MetallicGlossMap") && material.GetFloat("_Cull")==2
                && material.GetFloat("_Surface")==0 && material.GetFloat("_SmoothnessTextureChannel")==0
                && !material.shaderKeywords.Any();
        }

        public static string Measure(GameObject root)
        {
            var all = root.GetComponentsInChildren<Renderer>(true);
            var active = all.Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            long triangles = 0;
            foreach (var renderer in active)
            {
                var mesh = RenderMesh(renderer);
                if (mesh == null) continue;
                // A static-batched renderer references a slice of a shared scene mesh.
                int start = 0, count = mesh.subMeshCount;
                if (renderer.isPartOfStaticBatch)
                {
                    var batch = new SerializedObject(renderer).FindProperty("m_StaticBatchInfo");
                    start = batch.FindPropertyRelative("firstSubMesh").intValue;
                    count = batch.FindPropertyRelative("subMeshCount").intValue;
                }
                for (int sub = start; sub < start + count; sub++)
                    if (mesh.GetTopology(sub) == MeshTopology.Triangles) triangles += mesh.GetIndexCount(sub) / 3;
            }
            long ui = 0;
            foreach (var graphic in root.GetComponentsInChildren<UnityEngine.UI.Graphic>())
            {
                if (!graphic.isActiveAndEnabled || !graphic.TryGetComponent<CanvasRenderer>(out var canvasRenderer)) continue;
                var canvasMesh = canvasRenderer.GetMesh();
                if (canvasMesh != null && canvasMesh.subMeshCount > 0) ui += canvasMesh.GetIndexCount(0) / 3;
            }
            var transforms = root.GetComponentsInChildren<Transform>(true);
            return $"active={transforms.Count(t => t.gameObject.activeInHierarchy)} total={transforms.Length} " +
                $"renderers={active.Length}/{all.Length} triangles={triangles + ui} (mesh {triangles}, UI {ui})";
        }

        static IEnumerable<MeshRenderer> ChildRenderers(Transform root) =>
            root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.transform.parent == root);

        static IEnumerable<MeshRenderer> Direct(Transform root, params string[] prefixes) =>
            ChildRenderers(root).Where(r => prefixes.Any(p => r.name.StartsWith(p, StringComparison.Ordinal)));

        static Mesh RenderMesh(Renderer renderer) => renderer is SkinnedMeshRenderer skin ? skin.sharedMesh :
            renderer.GetComponent<MeshFilter>()?.sharedMesh;

        static void SetMesh(Renderer renderer, Mesh mesh)
        {
            if (renderer is SkinnedMeshRenderer skin) skin.sharedMesh = mesh;
            else renderer.GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder(Baked)) AssetDatabase.CreateFolder(Folder, "Baked");
        }

        sealed class Library
        {
            public GameObject source, near;
            public Renderer[] originals, replacements;
        }

        struct OriginalVisual
        {
            public Mesh mesh;
            public Material[] slots;
        }

        static Dictionary<Renderer, OriginalVisual> InstallNearMeshes(GameObject root)
        {
            var libraries = new Dictionary<string, Library>();
            var originals = new Dictionary<Renderer, OriginalVisual>();
            foreach (var target in root.GetComponentsInChildren<Renderer>(true))
            {
                var mesh = RenderMesh(target);
                if (!mesh || !target.gameObject.activeSelf || target.name.StartsWith("WheelCollision", StringComparison.Ordinal)) continue;
                if (SealingSurfaces.Any(p => target.name.StartsWith(p, StringComparison.Ordinal))) continue;
                var path = AssetDatabase.GetAssetPath(mesh);
                if (!path.StartsWith(OriginalModels, StringComparison.Ordinal)) continue;
                if (!libraries.TryGetValue(path, out var lib))
                {
                    var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    var nearPath = Geometry + "/Near_" + Path.GetFileName(path);
                    var near = AssetDatabase.LoadAssetAtPath<GameObject>(nearPath);
                    if (!near) throw new FileNotFoundException("Near render geometry must be imported", nearPath);
                    lib = new Library { source = source, near = near, originals = source.GetComponentsInChildren<Renderer>(true),
                        replacements = near.GetComponentsInChildren<Renderer>(true) };
                    libraries.Add(path, lib);
                }
                var sourceRenderer = lib.originals.FirstOrDefault(r => r.name == target.name && RenderMesh(r) == mesh)
                    ?? lib.originals.First(r => RenderMesh(r) == mesh);
                var replacement = lib.replacements.FirstOrDefault(r => r.name == sourceRenderer.name)
                    ?? lib.replacements.FirstOrDefault(r => r.name == "Near_" + sourceRenderer.name);
                if (!replacement || !RenderMesh(replacement) || RenderMesh(replacement).vertexCount == 0) continue;
                var reduced = RenderMesh(replacement);
                var conversion = sourceRenderer.transform.worldToLocalMatrix * lib.source.transform.localToWorldMatrix
                    * lib.near.transform.worldToLocalMatrix * replacement.transform.localToWorldMatrix;
                if (!NearIdentity(conversion))
                    reduced = ConvertFrame(reduced, conversion, Path.GetFileNameWithoutExtension(path) + "." + sourceRenderer.name);
                var before = sourceRenderer.sharedMaterials;
                var current = target.sharedMaterials;
                var slots = replacement.sharedMaterials.Select(m =>
                {
                    int index = Array.FindIndex(before, a => a && m && a.name == m.name);
                    if (index < 0 || index >= current.Length)
                        throw new InvalidDataException($"Unknown material {m?.name} on {path} / {target.name}");
                    return current[index];
                }).ToArray();
                if (target is SkinnedMeshRenderer && mesh.blendShapeCount != reduced.blendShapeCount)
                    throw new InvalidDataException("Shape channels changed on " + target.name);
                originals[target] = new OriginalVisual {mesh = mesh, slots = current};
                SetMesh(target, reduced);
                target.sharedMaterials = slots;
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
                if (target.TryGetComponent<MeshFilter>(out var filter))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
            }
            return originals;
        }

        static bool NearIdentity(Matrix4x4 m)
        {
            for (int i = 0; i < 16; i++)
                if (Mathf.Abs(m[i] - Matrix4x4.identity[i]) > .0002f) return false;
            return true;
        }

        static Mesh ConvertFrame(Mesh source, Matrix4x4 matrix, string key)
        {
            var mesh = ReadableCopy(source);
            var points = mesh.vertices;
            var normals = mesh.normals;
            var tangents = mesh.tangents;
            var inverse = matrix.inverse.transpose;
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = matrix.MultiplyPoint3x4(points[i]);
                if (i < normals.Length) normals[i] = inverse.MultiplyVector(normals[i]).normalized;
                if (i < tangents.Length)
                {
                    var t = matrix.MultiplyVector(tangents[i]).normalized;
                    tangents[i] = new Vector4(t.x,t.y,t.z,tangents[i].w * Mathf.Sign(matrix.determinant));
                }
            }
            mesh.vertices = points;
            if (normals.Length != 0) mesh.normals = normals;
            if (tangents.Length != 0) mesh.tangents = tangents;
            if (matrix.determinant < 0)
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    var ids = mesh.GetTriangles(i);
                    for (int j=0;j<ids.Length;j+=3) (ids[j],ids[j+2])=(ids[j+2],ids[j]);
                    mesh.SetTriangles(ids,i,false);
                }
            for (int i = 0; i < source.blendShapeCount; i++)
                for (int j = 0; j < source.GetBlendShapeFrameCount(i); j++)
                {
                    var dv = new Vector3[points.Length]; var dn = new Vector3[points.Length]; var dt = new Vector3[points.Length];
                    source.GetBlendShapeFrameVertices(i,j,dv,dn,dt);
                    for (int k=0;k<points.Length;k++)
                    { dv[k]=matrix.MultiplyVector(dv[k]); dn[k]=inverse.MultiplyVector(dn[k]); dt[k]=matrix.MultiplyVector(dt[k]); }
                    mesh.AddBlendShapeFrame(source.GetBlendShapeName(i),source.GetBlendShapeFrameWeight(i,j),dv,dn,dt);
                }
            mesh.RecalculateBounds();
            return Store(mesh,key+" frame");
        }

        // The model importers can keep CPU access disabled at runtime. The
        // editor read-only snapshot also works on meshes imported non-readable.
        static Mesh ReadableCopy(Mesh source)
        {
            using var snapshot = MeshUtility.AcquireReadOnlyMeshData(source);
            var input = snapshot[0];
            var writable = Mesh.AllocateWritableMeshData(1);
            var output = writable[0];
            output.SetVertexBufferParams(input.vertexCount, source.GetVertexAttributes());
            for (int i=0;i<input.vertexBufferCount;i++)
                output.GetVertexData<byte>(i).CopyFrom(input.GetVertexData<byte>(i));
            output.SetIndexBufferParams(input.GetIndexData<byte>().Length/(input.indexFormat == IndexFormat.UInt16 ? 2 : 4),input.indexFormat);
            output.GetIndexData<byte>().CopyFrom(input.GetIndexData<byte>());
            output.subMeshCount=input.subMeshCount;
            for (int i=0;i<input.subMeshCount;i++)
                output.SetSubMesh(i,input.GetSubMesh(i),MeshUpdateFlags.DontRecalculateBounds);
            var mesh = new Mesh {name=source.name};
            Mesh.ApplyAndDisposeWritableMeshData(writable,mesh,MeshUpdateFlags.DontRecalculateBounds);
            mesh.bounds=source.bounds;
            return mesh;
        }

        static T Store<T>(T item, string key) where T : Object
        {
            var path = Baked+"/"+key+".asset";
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            item.name=key;
            if (!existing) {AssetDatabase.CreateAsset(item,path); return item;}
            EditorUtility.CopySerialized(item,existing);
            Object.DestroyImmediate(item);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static void Merge(Transform parent, string label, IEnumerable<MeshRenderer> candidates,
            Dictionary<Renderer, OriginalVisual> originals)
        {
            var name=Combined+label;
            if(parent.Find(name)) return;
            var sources=candidates.Where(r => r && r.enabled && r.gameObject.activeSelf && !r.name.StartsWith(Combined,StringComparison.Ordinal))
                .Distinct().ToArray();
            if(sources.Length<2)return;
            var groups=new Dictionary<Material,List<CombineInstance>>();
            var copies=new Dictionary<Mesh,Mesh>();
            var parts=new List<Mesh>();
            try
            {
                foreach(var renderer in sources)
                {
                    var source=renderer.GetComponent<MeshFilter>().sharedMesh;
                    if(!copies.TryGetValue(source,out var copy))copies[source]=copy=ReadableCopy(source);
                    var mats=renderer.sharedMaterials;
                    for(int i=0;i<copy.subMeshCount;i++)
                    {
                        var mat=mats[i];
                        if(!groups.TryGetValue(mat,out var instances))groups[mat]=instances=new List<CombineInstance>();
                        instances.Add(new CombineInstance{mesh=copy,subMeshIndex=i,
                            transform=parent.worldToLocalMatrix*renderer.localToWorldMatrix});
                    }
                }
                foreach(var group in groups)
                {
                    var merged=new Mesh{indexFormat=IndexFormat.UInt32};
                    parts.Add(merged);
                    merged.CombineMeshes(group.Value.ToArray(),true,true,false);
                }
                var output=new Mesh{indexFormat=IndexFormat.UInt32};
                output.CombineMeshes(parts.Select(p=>new CombineInstance{mesh=p,transform=Matrix4x4.identity}).ToArray(),false,false,false);
                output.RecalculateBounds();
                var asset=Store(output,label);
                var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
                go.transform.SetParent(parent,false);
                go.layer=parent.gameObject.layer;
                go.GetComponent<MeshFilter>().sharedMesh=asset;
                go.GetComponent<MeshRenderer>().sharedMaterials=groups.Keys.ToArray();
                foreach(var r in sources)
                {
                    // Leave the full original visual on the disabled authoring
                    // node so inspecting or restoring the source is lossless.
                    if (originals.TryGetValue(r, out var original))
                    {
                        SetMesh(r, original.mesh);
                        r.sharedMaterials = original.slots;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(r.GetComponent<MeshFilter>());
                    }
                    // A parent with a collider or independently rendered child
                    // must stay active for the physics and hierarchy to function.
                    if(r.transform.childCount==0 && !r.GetComponent<Collider>() && !r.GetComponent<MonoBehaviour>())
                    { r.gameObject.SetActive(false); PrefabUtility.RecordPrefabInstancePropertyModifications(r.gameObject); }
                    else { r.enabled=false; PrefabUtility.RecordPrefabInstancePropertyModifications(r); }
                }
            }
            finally
            {
                foreach(var mesh in copies.Values) Object.DestroyImmediate(mesh);
                foreach(var mesh in parts) Object.DestroyImmediate(mesh);
            }
        }

        static void PackCabin(MeshRenderer renderer)
        {
            var source=renderer.sharedMaterials;
            if(source.Any(m=>m.GetTexture("_BaseMap"))) throw new InvalidDataException("Unexpected painted artwork on "+renderer.name);
            PackPalette(renderer,Enumerable.Range(0,source.Length).ToArray());
        }

        static void PackPalette(MeshRenderer renderer,int[] paletteSlots)
        {
            if(paletteSlots.Length<2)return;
            // Swatches preserve the original albedo, roughness and metalness. Textured slots keep their UVs.
            var source=renderer.sharedMaterials;
            var mesh=ReadableCopy(renderer.GetComponent<MeshFilter>().sharedMesh);
            var parts=new List<Mesh>();
            try
            {
                for(int i=0;i<paletteSlots.Length;i++)
                {
                    var sub=new Mesh{indexFormat=IndexFormat.UInt32};
                    sub.CombineMeshes(new[]{new CombineInstance{mesh=mesh,subMeshIndex=paletteSlots[i],transform=Matrix4x4.identity}},true,false,false);
                    sub.uv=Enumerable.Repeat(new Vector2((i+.5f)/paletteSlots.Length,.5f),sub.vertexCount).ToArray();
                    parts.Add(sub);
                }
                var key=renderer.name+" palette";
                var swatches=new Mesh{indexFormat=IndexFormat.UInt32};
                swatches.CombineMeshes(parts.Select(p=>new CombineInstance{mesh=p}).ToArray(),true,false,false);
                parts.Add(swatches);
                var otherSlots=Enumerable.Range(0,source.Length).Except(paletteSlots).ToArray();
                var packed=new Mesh{indexFormat=IndexFormat.UInt32};
                var groups=new[]{new CombineInstance{mesh=swatches}}.Concat(otherSlots.Select(i=>new CombineInstance{mesh=mesh,subMeshIndex=i}));
                packed.CombineMeshes(groups.ToArray(),false,false,false);
                packed.RecalculateBounds();
                var palette=paletteSlots.Select(i=>source[i]).ToArray();
                var albedo=new Texture2D(palette.Length,1,TextureFormat.RGBA32,false,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                albedo.SetPixels(palette.Select(m=>m.GetColor("_BaseColor")).ToArray()); albedo.Apply();
                var mask=new Texture2D(palette.Length,1,TextureFormat.RGBA32,false,true){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                mask.SetPixels(palette.Select(m=>new Color(m.GetFloat("_Metallic"),0,0,m.GetFloat("_Smoothness"))).ToArray()); mask.Apply();
                var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));
                mat.SetColor("_BaseColor",Color.white);
                mat.SetTexture("_BaseMap",Store(albedo,key+" colours"));
                mat.SetTexture("_MetallicGlossMap",Store(mask,key+" metal smoothness"));
                mat.SetFloat("_Metallic",1);mat.SetFloat("_Smoothness",1);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                renderer.GetComponent<MeshFilter>().sharedMesh=Store(packed,key+" surface");
                renderer.sharedMaterials=new[]{Store(mat,key+" finish")}.Concat(otherSlots.Select(i=>source[i])).ToArray();
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer.GetComponent<MeshFilter>());
            }
            finally
            {
                Object.DestroyImmediate(mesh);
                foreach(var p in parts) Object.DestroyImmediate(p);
            }
        }
    }
}
