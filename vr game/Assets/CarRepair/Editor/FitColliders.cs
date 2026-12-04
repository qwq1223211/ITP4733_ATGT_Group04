using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CarRepair.Editor
{
    public static class FitColliders
    {
        internal static Bounds Measure(Transform frame, IEnumerable<Renderer> renderers)
        {
            bool found = false;
            var bounds = new Bounds();
            foreach (var renderer in renderers.Distinct())
            {
                if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)) continue;
                var local = renderer.localBounds;
                var toFrame = frame.worldToLocalMatrix * renderer.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var signs = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                    var point = toFrame.MultiplyPoint3x4(local.center + Vector3.Scale(signs, local.extents));
                    if (found) bounds.Encapsulate(point);
                    else { bounds = new Bounds(point, Vector3.zero); found = true; }
                }
            }
            if (!found) throw new InvalidOperationException("No mesh to fit at " + frame.name);
            return bounds;
        }

        internal static Bounds MeasurePart(Transform part, IEnumerable<Transform> details) =>
            Measure(part, part.GetComponentsInChildren<Renderer>(true)
                .Concat(details.SelectMany(d => d.GetComponentsInChildren<Renderer>(true))));

        internal static void Apply(BoxCollider box, Bounds bounds, bool trigger, float scale = 1f)
        {
            box.center = bounds.center;
            box.size = bounds.size * scale;
            box.isTrigger = trigger;
            EditorUtility.SetDirty(box);
            if (PrefabUtility.IsPartOfPrefabInstance(box)) PrefabUtility.RecordPrefabInstancePropertyModifications(box);
        }

        [MenuItem("Tools/CarRepair/Fit Colliders")]
        public static void FitSelection()
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Fit repair colliders");
            foreach (var target in Selection.gameObjects)
            {
                if (target.GetComponent<PartSocket>() != null || target.GetComponentsInChildren<Renderer>(true).Length == 0) continue;
                var details = RepairPartsAuthoring.AttachedDetails(target.transform);
                var box = target.TryGetComponent<BoxCollider>(out var existingBoxCollider) ? existingBoxCollider : Undo.AddComponent<BoxCollider>(target);
                Undo.RecordObject(box, "Fit box to visible part");
                Apply(box, MeasurePart(target.transform, details), false);
            }
            Undo.CollapseUndoOperations(group);
        }
    }
}
