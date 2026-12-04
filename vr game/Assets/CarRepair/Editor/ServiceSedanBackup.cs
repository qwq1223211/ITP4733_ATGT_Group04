using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CarRepair.Editor
{
    public static class ServiceSedanBackup
    {
        const string Root = "Assets/CarRepair";
        public const string PrefabPath = Root + "/Prefabs/ServiceSedan_backup.prefab";
        const string Materials = Root + "/Materials/ServiceSedan_v1";
        const string OldShell = Root + "/Models/SedanShell.fbx";

        [MenuItem("Tools/CarRepair/Back Up Service Sedan v1")]
        public static void EnsureCreated()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
            {
                Verify(PrefabPath);
                return;
            }
            if (!AssetDatabase.GetDependencies(ServiceVehicleBuilder.PrefabPath, false).Contains(OldShell))
                throw new InvalidOperationException("The main ServiceSedan prefab must still contain the v1 shell to create its backup.");

            Directory.CreateDirectory(Materials + "/Textures");
            AssetDatabase.Refresh();
            var snapshots = new Dictionary<Material, Material>();
            var root = PrefabUtility.LoadPrefabContents(ServiceVehicleBuilder.PrefabPath);
            var staging = AssetDatabase.GenerateUniqueAssetPath(Materials + "/ServiceSedan_backup.prefab");
            try
            {
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    var slots = renderer.sharedMaterials;
                    for (int i = 0; i < slots.Length; i++)
                        slots[i] = Snapshot(slots[i], snapshots);
                    renderer.sharedMaterials = slots;
                    if (PrefabUtility.IsPartOfPrefabInstance(renderer))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                }
                // Awake and SetSalvage use these references to swap bodywork.
                var settings = new SerializedObject(root.GetComponent<ServiceVehicle>());
                foreach (var name in new[] { "intactFinish", "salvageFinish" })
                {
                    var property = settings.FindProperty(name);
                    property.objectReferenceValue = Snapshot((Material)property.objectReferenceValue, snapshots);
                }
                settings.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, staging, out bool saved);
                if (!saved) throw new IOException("Could not save the v1 snapshot");
                AssetDatabase.SaveAssets();
                Verify(staging);
                string error = AssetDatabase.MoveAsset(staging, PrefabPath);
                if (!string.IsNullOrEmpty(error)) throw new IOException(error);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
                if (AssetDatabase.LoadAssetAtPath<GameObject>(staging) != null)
                    AssetDatabase.DeleteAsset(staging);
            }
        }

        // Preserve import settings alongside the v1 colour, mask, normal and dial artwork.
        static Texture SnapshotTexture(Texture source)
        {
            var path = AssetDatabase.GetAssetPath(source);
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) || AssetDatabase.IsSubAsset(source))
                return source;
            string file = AssetDatabase.AssetPathToGUID(path) + "_" + Path.GetFileName(path);
            string destination = Materials + "/Textures/" + file;
            if (AssetDatabase.LoadAssetAtPath<Texture>(destination) == null && !AssetDatabase.CopyAsset(path, destination))
                throw new IOException("Could not preserve texture " + path);
            return AssetDatabase.LoadAssetAtPath<Texture>(destination);
        }

        static Material Snapshot(Material source, Dictionary<Material, Material> snapshots)
        {
            if (source == null || !AssetDatabase.GetAssetPath(source).StartsWith("Assets/", StringComparison.Ordinal))
                return source;
            if (snapshots.TryGetValue(source, out var previous)) return previous;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long id);
            var destination = Materials + "/" + source.name + "_" + guid + "_" + id + ".mat";
            var copy = AssetDatabase.LoadAssetAtPath<Material>(destination);
            if (copy == null)
            {
                copy = new Material(source) { name = source.name };
                foreach (var property in copy.GetTexturePropertyNames())
                {
                    var texture = copy.GetTexture(property);
                    if (texture != null) copy.SetTexture(property, SnapshotTexture(texture));
                }
                AssetDatabase.CreateAsset(copy, destination);
            }
            snapshots.Add(source, copy);
            return copy;
        }

        static void Verify(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!AssetDatabase.GetDependencies(path, false).Contains(OldShell))
                throw new InvalidOperationException("The backup no longer references the v1 shell.");
            var vehicle = new SerializedObject(prefab.GetComponent<ServiceVehicle>());
            foreach (var field in new[] { "intactFinish", "salvageFinish" })
                if (!AssetDatabase.GetAssetPath(vehicle.FindProperty(field).objectReferenceValue)
                        .StartsWith(Materials + "/", StringComparison.Ordinal))
                    throw new InvalidOperationException("The v1 backup lost its independent " + field);
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                foreach (var material in renderer.sharedMaterials)
                {
                    var materialPath = AssetDatabase.GetAssetPath(material);
                    if (materialPath.StartsWith("Assets/", StringComparison.Ordinal) &&
                        !materialPath.StartsWith(Materials + "/", StringComparison.Ordinal))
                        throw new InvalidOperationException("The v1 backup still uses " + materialPath);
                }
        }

        internal static Material StockWheelFinish()
        {
            const string destination = Root + "/Materials/Vehicle/Wheel alloy atlas.mat";
            var alloy = AssetDatabase.LoadAssetAtPath<Material>(destination);
            if (alloy != null) return alloy;
            var old = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath).GetComponent<ServiceVehicle>();
            var stock = (Material)new SerializedObject(old).FindProperty("intactFinish").objectReferenceValue;
            alloy = new Material(stock) { name = "Wheel alloy atlas" };
            // The active alloy keeps using the stock maps independently of the archive.
            const string textures = Root + "/Textures/Sedan/";
            var color = AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "Sedan_BaseColor.jpg");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "Sedan_Normal.png");
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(textures + "Sedan_MetalSmooth.png");
            if (color == null || normal == null || mask == null)
                throw new FileNotFoundException("The stock wheel atlas textures are missing.");
            alloy.SetTexture("_BaseMap", color);
            alloy.SetTexture("_MainTex", color);
            alloy.SetTexture("_BumpMap", normal);
            alloy.SetTexture("_MetallicGlossMap", mask);
            AssetDatabase.CreateAsset(alloy, destination);
            return alloy;
        }
    }
}
