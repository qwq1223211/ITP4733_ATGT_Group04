using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair.Editor
{
    public static class RepairPartsAuthoring
    {
        const string Engine = "EngineBay/";
        const string CoverMount = Engine + "EngineAssembly/Mount_ValveCover";
        static readonly string[] Paths = {
            CoverMount + "/ValveCover_Serviceable", "ValveCover_Damaged"
        };

        public static void Configure(GameObject vehicle)
        {
            var shell = Required(vehicle.transform, "SedanShell");
            var roots = Paths.Select(p => Required(shell, p)).ToArray();
            var mount = Required(shell, CoverMount);
            int layer = LayerMask.NameToLayer("CarPart");
            var interactionMask = InteractionLayerMask.GetMask("CarPart");
            if (layer < 0 || interactionMask == 0)
                throw new InvalidOperationException("Create the CarPart physics and XRI layers before configuring the prefab.");
            var socket = Component<PartSocket>(mount);
            socket.gameObject.layer = layer;
            socket.interactionLayers = interactionMask;
            socket.attachTransform = mount;
            socket.showInteractableHoverMeshes = false;
            socket.hoverSocketSnapping = false;
            socket.recycleDelayTime = 0;
            var parts = new RepairPart[roots.Length];
            for (int i = 0; i < roots.Length; i++)
            {
                var root = roots[i];
                root.gameObject.SetActive(true);
                root.gameObject.layer = layer;
                var details = AttachedDetails(root);
                var fitted = FitColliders.MeasurePart(root, details);
                var box = Component<BoxCollider>(root);
                FitColliders.Apply(box, fitted, false);
                var body = Component<Rigidbody>(root);
                body.mass = 1f;
                body.useGravity = false;
                body.isKinematic = true;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var part = Component<RepairPart>(root);
                parts[i] = part;
                part.selectMode = InteractableSelectMode.Single;
                part.movementType = XRBaseInteractable.MovementType.VelocityTracking;
                // Grab reparents FBX nodes whose parents carry a 100x unit conversion.
                // Physical parts keep their authored world size when hands or sockets change.
                part.trackScale = false;
                part.throwOnDetach = false;
                part.useDynamicAttach = false;
                part.retainTransformParent = true;
                part.attachEaseInTime = 0;
                part.interactionLayers = interactionMask;
                part.colliders.Clear();
                part.colliders.Add(box);
                var grip = root.Find("Repair hand grip");
                if (grip == null)
                {
                    grip = new GameObject("Repair hand grip").transform;
                    grip.SetParent(root, false);
                }
                grip.localPosition = fitted.center;
                part.attachTransform = grip;
                foreach (var node in root.GetComponentsInChildren<Transform>(true)
                             .Concat(details.SelectMany(d => d.GetComponentsInChildren<Transform>(true))))
                {
                    node.gameObject.layer = layer;
                    Record(node.gameObject);
                }
                var kind = i == 0 ? RepairPart.PartKind.ServiceableCover : RepairPart.PartKind.DamagedCover;
                var config = new SerializedObject(part);
                config.FindProperty("kind").enumValueIndex = (int)kind;
                config.FindProperty("socket").objectReferenceValue = socket;
                config.FindProperty("homeParent").objectReferenceValue = root.parent;
                config.FindProperty("homePosition").vector3Value = root.localPosition;
                config.FindProperty("homeRotation").quaternionValue = root.localRotation;
                var attached = config.FindProperty("attachedDetails");
                attached.arraySize = details.Length;
                for (int j = 0; j < details.Length; j++) attached.GetArrayElementAtIndex(j).objectReferenceValue = details[j];
                config.ApplyModifiedPropertiesWithoutUndo();
                Record(root.gameObject, body, part);
            }
            var trigger = Component<BoxCollider>(mount);
            FitColliders.Apply(trigger, FitColliders.Measure(mount, roots[0].GetComponentsInChildren<Renderer>(true)), true, 1.05f);
            var settings = new SerializedObject(socket);
            settings.FindProperty("replacement").objectReferenceValue = parts[0];
            settings.FindProperty("damaged").objectReferenceValue = parts[1];
            settings.ApplyModifiedPropertiesWithoutUndo();
            Record(mount.gameObject, socket);
        }

        internal static Transform[] AttachedDetails(Transform part) =>
            part.name == "Air cleaner housing" && part.parent != null
                ? part.parent.Cast<Transform>().Where(t => t.name.StartsWith("Filter lid rib", StringComparison.Ordinal)).ToArray()
                : Array.Empty<Transform>();

        static T Component<T>(Transform root) where T : Component =>
            root.TryGetComponent<T>(out var existingT) ? existingT : root.gameObject.AddComponent<T>();

        static Transform Required(Transform root, string path) =>
            root.Find(path) ?? throw new InvalidOperationException("Missing repair geometry at " + root.name + "/" + path);

        static void Record(params UnityEngine.Object[] items)
        {
            foreach (var item in items)
            {
                EditorUtility.SetDirty(item);
                if (PrefabUtility.IsPartOfPrefabInstance(item)) PrefabUtility.RecordPrefabInstancePropertyModifications(item);
            }
        }
    }
}
