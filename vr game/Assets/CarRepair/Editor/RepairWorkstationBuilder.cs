using System;
using System.Linq;
using CarRepair;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

namespace CarRepair.Editor
{
    internal static class RepairWorkstationBuilder
    {
        const string PartLayer = "CarPart";

        public static void EnsureLayers()
        {
            EnsureLayer("ProjectSettings/TagManager.asset", "layers", 8);
            EnsureLayer("Assets/XRI/Settings/Resources/InteractionLayerSettings.asset", "m_LayerNames", 1);
        }

        static void EnsureLayer(string path, string property, int firstFree)
        {
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(path)[0]);
            var layers = settings.FindProperty(property);
            int free = -1;
            for (int i = firstFree; i < layers.arraySize; i++)
            {
                var name = layers.GetArrayElementAtIndex(i).stringValue;
                if (name == PartLayer) return;
                if (free < 0 && string.IsNullOrEmpty(name)) free = i;
            }
            if (free < 0) throw new InvalidOperationException("No free layer in " + path);
            layers.GetArrayElementAtIndex(free).stringValue = PartLayer;
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings.targetObject);
            AssetDatabase.SaveAssets();
        }

        public static void BindStation(Transform workshop)
        {
            var bay = workshop.Find("05_Props/CarBay");
            var car = bay.Find("Car").GetComponentInChildren<ServiceVehicle>(true).gameObject;
            var bench = bay.Find("Repair parts cart/New cover tray");
            var discard = bay.Find("Repair parts cart/Old cover tray").GetComponent<BoxCollider>();
            var spare = car.GetComponentsInChildren<RepairPart>(true).Single(p => p.name == "ValveCover_Serviceable");
            var socket = car.GetComponentInChildren<PartSocket>(true);
            // Stage the same spare in the saved workshop and at runtime. Its authored
            // mounting transform on the vehicle prefab remains the socket's reference pose.
            var rest = spare.GetRestPose(bench);
            spare.gameObject.SetActive(true);
            spare.transform.SetPositionAndRotation(rest.position, rest.rotation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(spare.gameObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(spare.transform);
            var station = bay.TryGetComponent<RepairWorkstation>(out var existingRepairWorkstation) ? existingRepairWorkstation : bay.gameObject.AddComponent<RepairWorkstation>();
            var settings = new SerializedObject(station);
            settings.FindProperty("spare").objectReferenceValue = spare;
            settings.FindProperty("partsBench").objectReferenceValue = bench;
            settings.FindProperty("coverSocket").objectReferenceValue = socket;
            settings.FindProperty("discardTray").objectReferenceValue = discard;
            settings.ApplyModifiedPropertiesWithoutUndo();
            RepairGuidanceAuthoring.ConfigureStation(car, bay, bench, discard, workshop.TransformPoint(ShopLayout.SpawnPos));
            ConfigureVehicleContact(car.transform, socket.transform);
            RepairOptimization.ConfigureBay(bay.gameObject);
        }

        static void ConfigureVehicleContact(Transform car, Transform coverMount)
        {
            var root = car.parent.Find("Repair contact surfaces");
            if (root == null)
            {
                root = new GameObject("Repair contact surfaces").transform;
                root.SetParent(car.parent, false);
            }
            root.SetPositionAndRotation(car.position, car.rotation);
            var chassis = car.GetComponent<BoxCollider>();
            var cover = car.InverseTransformPoint(coverMount.position);
            float bottom = chassis.center.y - chassis.size.y * .5f;
            float top = Mathf.Max(bottom + .10f, cover.y - .21f);
            SetContactBox(root, "Lower body", new Vector3(chassis.center.x, (top + bottom) * .5f, chassis.center.z),
                new Vector3(chassis.size.x * .83f, top - bottom, chassis.size.z));
            var latch = car.GetComponentInChildren<HoodLatch>(true).transform.localPosition;
            float front = Mathf.Sign(latch.z - chassis.center.z);
            float roomTop = chassis.center.y + chassis.size.y * .5f;
            SetContactBox(root, "Passenger compartment",
                new Vector3(chassis.center.x, (roomTop + top) * .5f, chassis.center.z - front * chassis.size.z * .12f),
                new Vector3(chassis.size.x * .79f, roomTop - top, chassis.size.z * .43f));
        }

        static void SetContactBox(Transform parent, string name, Vector3 center, Vector3 size)
        {
            var node = parent.Find(name);
            if (node == null)
            {
                node = new GameObject(name, typeof(BoxCollider)).transform;
                node.SetParent(parent, false);
            }
            node.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            var collider = node.GetComponent<BoxCollider>();
            collider.center = center;
            collider.size = size;
        }

        public static void ConfigureRig()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ModernWorkshop.ScenePath) return;
            var rig = scene.GetRootGameObjects().Single(r => r.name == "XR Origin (XR Rig)");
            var hands = rig.GetComponentsInChildren<NearFarInteractor>(true);
            if (hands.Length != 2) throw new InvalidOperationException("Both Near-Far hands are required.");
            int physical = 1 << LayerMask.NameToLayer(PartLayer);
            int xr = InteractionLayerMask.GetMask(PartLayer);
            int ignoreRaycast = 1 << LayerMask.NameToLayer("Ignore Raycast");
            foreach (var hand in hands)
            {
                var near = (SphereInteractionCaster)hand.nearInteractionCaster;
                var far = (CurveInteractionCaster)hand.farInteractionCaster;
                hand.interactionLayers = hand.interactionLayers.value | xr;
                near.physicsLayerMask = (near.physicsLayerMask.value | physical) & ~ignoreRaycast;
                far.raycastMask = (far.raycastMask.value | physical) & ~ignoreRaycast;
                foreach (var component in new Component[] { hand, near, far })
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                    EditorUtility.SetDirty(component);
                }
            }
            EditorSceneManager.MarkSceneDirty(scene);
        }
    }
}

