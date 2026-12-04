using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace CarRepair.Editor
{
    public static class WorkshopCollisionBake
    {
        const string Folder = "Assets/CarRepair/Resources/";
        const string Sedan = "Assets/CarRepair/Prefabs/ServiceSedan.prefab";

        [MenuItem("Car Repair/Bake tool contact geometry")]
        public static void Generate()
        {
            var panels = new Dictionary<string, WorkshopCollisionLibrary.Panel>(StringComparer.Ordinal);
            var sedan = PrefabUtility.LoadPrefabContents(Sedan);
            try
            {
                foreach (var renderer in sedan.GetComponentsInChildren<Renderer>(true))
                    if (WorkshopToolSurface.IsSedanPanel(renderer.name))
                        panels.Add(renderer.name, Capture(renderer));
                if (!panels.ContainsKey("TrunkPanel")) throw new InvalidOperationException("Missing trunk contact geometry");
                foreach (var name in new[] { "BodyShell", "HoodPanel" })
                    if (!panels.TryGetValue(name, out var panel) || !panel.ChangesWithDamage)
                        throw new InvalidOperationException("Missing intact and salvage geometry for " + name);
            }
            finally { PrefabUtility.UnloadPrefabContents(sedan); }

            foreach (var model in new[] { "MarlinHatch", "CourierVan", "CourierServiceWheel" })
            {
                string path = Folder + "ShiftVehicles/" + model + ".fbx";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var renderer = prefab.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == model + " bodywork");
                panels.Add(renderer.name, Capture(renderer));
            }
            string destination = Folder + WorkshopCollisionLibrary.ResourceName + ".asset";
            var library = AssetDatabase.LoadAssetAtPath<WorkshopCollisionLibrary>(destination);
            if (!library)
            {
                library = ScriptableObject.CreateInstance<WorkshopCollisionLibrary>();
                AssetDatabase.CreateAsset(library, destination);
            }
            library.panels = panels.Values.OrderBy(p => p.name, StringComparer.Ordinal).ToArray();
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            Debug.Log($"Workshop contact bake saved {panels.Count} panels, {panels.Values.Sum(p=>p.triangles.Length/3)} triangles to {destination}.");
        }

        static WorkshopCollisionLibrary.Panel Capture(Renderer renderer)
        {
            var panel = new WorkshopCollisionLibrary.Panel { name = renderer.name };
            if (renderer is SkinnedMeshRenderer skin)
            {
                var temporary = new Mesh();
                try
                {
                    foreach (bool damage in new[] { false, true })
                    {
                        for (int i = 0; i < skin.sharedMesh.blendShapeCount; i++)
                            if (skin.sharedMesh.GetBlendShapeName(i).EndsWith("SalvageDamage", StringComparison.Ordinal))
                                skin.SetBlendShapeWeight(i, damage ? 100f : 0f);
                        skin.BakeMesh(temporary, false);
                        // The parent keeps the FBX scale, including when the hood rotates.
                        if (damage) panel.salvagePositions = temporary.vertices;
                        else
                        {
                            panel.positions = temporary.vertices;
                            panel.triangles = temporary.triangles;
                        }
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(temporary); }
                if (panel.positions.Length != panel.salvagePositions.Length)
                    throw new InvalidOperationException("Salvage topology changed for " + renderer.name);
                if (panel.positions.SequenceEqual(panel.salvagePositions)) panel.salvagePositions = null;
            }
            else
            {
                var source = renderer.GetComponent<MeshFilter>().sharedMesh;
                using var snapshot = MeshUtility.AcquireReadOnlyMeshData(source);
                var mesh = snapshot[0];
                using var positions = new NativeArray<Vector3>(mesh.vertexCount, Allocator.Temp);
                mesh.GetVertices(positions);
                panel.positions = positions.ToArray();
                var triangles = new List<int>();
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    var sub = mesh.GetSubMesh(i);
                    if (sub.topology != MeshTopology.Triangles)
                        throw new InvalidOperationException("Expected a triangle panel on " + renderer.name);
                    using var indices = new NativeArray<int>(sub.indexCount, Allocator.Temp);
                    mesh.GetIndices(indices, i, true);
                    triangles.AddRange(indices);
                }
                panel.triangles = triangles.ToArray();
            }
            CheckVolume(panel.positions, panel.triangles, renderer);
            if (panel.ChangesWithDamage) CheckVolume(panel.salvagePositions, panel.triangles, renderer);
            return panel;
        }

        static void CheckVolume(Vector3[] positions, int[] indices, Renderer renderer)
        {
            var matrix = renderer.localToWorldMatrix;
            int real = 0;
            for (int i = 0; i < indices.Length; i += 3)
            {
                var p = positions[indices[i]];
                var a = matrix.MultiplyVector(positions[indices[i+1]] - p);
                var b = matrix.MultiplyVector(positions[indices[i+2]] - p);
                if (Vector3.Cross(a, b).sqrMagnitude > 1e-18f) real++;
            }
            if (real == 0 || real * 2 < indices.Length / 3)
                throw new InvalidOperationException($"{renderer.name} has only {real} non-degenerate triangles out of {indices.Length/3}.");
            Debug.Log($"Workshop contact bake | {renderer.name} | {positions.Length} vertices | {real} non-degenerate triangles");
        }
    }
}
