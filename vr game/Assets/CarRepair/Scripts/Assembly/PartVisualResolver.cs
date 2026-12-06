using UnityEngine;

namespace CarRepair
{
    /// <summary>
    /// Decoupled 3D visual asset resolver bridging C# repair assemblies with parallel Blender FBX pipelines:
    /// 1) Prioritizes studio FBX parts in Resources/OverhaulParts/<assetKey> (via OverhaulPartLibrary);
    /// 2) Falls back cleanly to Resources/SedanServiceParts/<legacyKey> or cloned Ashford64 submeshes;
    /// 3) Guarantees stray colliders are stripped so WorkshopGrab / SocketFastener colliders remain authoritative.
    /// </summary>
    public static class PartVisualResolver
    {
        public static GameObject SpawnOverhaulOrServicePart(string overhaulKey, string legacyServiceKey,
            Transform parent, Vector3 localPos = default, Quaternion? localRot = null, float uniformScale = 1f)
        {
            if (!string.IsNullOrEmpty(overhaulKey))
            {
                var overhaul = OverhaulPartLibrary.Spawn(overhaulKey, parent, localPos, localRot, uniformScale);
                if (overhaul) return overhaul;
            }
            if (!string.IsNullOrEmpty(legacyServiceKey))
            {
                var prefab = Resources.Load<GameObject>("SedanServiceParts/" + legacyServiceKey);
                if (prefab)
                {
                    var instance = Object.Instantiate(prefab, parent, false);
                    instance.name = legacyServiceKey;
                    instance.transform.localPosition = localPos;
                    instance.transform.localRotation = localRot ?? Quaternion.identity;
                    instance.transform.localScale = Vector3.one * uniformScale;
                    OverhaulPartLibrary.StripColliders(instance);
                    return instance;
                }
            }
            return null;
        }

        /// <summary>
        /// Clones all MeshFilter + MeshRenderer geometry from a named AshfordServiceCar part regardless of whether
        /// the source renderer was already hidden, centering the cloned mesh hierarchy around the returned host.
        /// </summary>
        public static GameObject CloneVehiclePartVisuals(AshfordServiceCar car, string partName, Transform parent,
            Material overrideMaterial = null)
        {
            var host = WorkshopProps.Node(parent, partName + " visual", Vector3.zero);
            if (!car || !car.HasPart(partName)) return host;
            var src = car.Part(partName);

            bool hasBounds = false;
            Bounds worldBounds = default;
            foreach (var renderer in src.GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;
                // Preserve FBX negative-scale reflection (e.g. Ashford64 mirrored geometry node) so normals never invert.
                var piece = new GameObject(renderer.name, typeof(MeshFilter), typeof(MeshRenderer));
                piece.transform.SetParent(host.transform, false);
                var m = host.transform.worldToLocalMatrix * renderer.localToWorldMatrix;
                Vector3 x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2);
                Quaternion rot = z.sqrMagnitude > 1e-8f && y.sqrMagnitude > 1e-8f
                    ? Quaternion.LookRotation(z, y)
                    : Quaternion.identity;
                piece.transform.SetLocalPositionAndRotation(m.GetColumn(3), rot);
                piece.transform.localScale = new Vector3(
                    (m.determinant < 0f ? -1f : 1f) * x.magnitude,
                    y.magnitude,
                    z.magnitude);
                piece.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var mr = piece.GetComponent<MeshRenderer>();
                mr.sharedMaterials = overrideMaterial ? new[] { overrideMaterial } : renderer.sharedMaterials;
                mr.enabled = true;

                var b = mr.bounds;
                if (!hasBounds) { worldBounds = b; hasBounds = true; }
                else worldBounds.Encapsulate(b);
            }

            if (hasBounds)
            {
                Vector3 localOffset = host.transform.InverseTransformPoint(worldBounds.center);
                foreach (Transform child in host.transform)
                    child.localPosition -= localOffset;
            }
            return host;
        }
    }
}
