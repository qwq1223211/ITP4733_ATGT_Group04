using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    // Ordinary serialized positions and indices survive player mesh optimization and GPU skinning.
    [PreferBinarySerialization]
    public sealed class WorkshopCollisionLibrary : ScriptableObject
    {
        public const string ResourceName = "WorkshopToolCollision";

        [Serializable]
        public sealed class Panel
        {
            public string name;
            public Vector3[] positions;
            public int[] triangles;
            public Vector3[] salvagePositions;
            [NonSerialized] Mesh intact, salvage;

            public bool ChangesWithDamage => salvagePositions != null && salvagePositions.Length != 0;

            public Mesh Geometry(bool damaged)
            {
                if (damaged && ChangesWithDamage)
                {
                    if (!salvage) salvage = Create(salvagePositions, " salvage");
                    return salvage;
                }
                if (!intact) intact = Create(positions, " intact");
                return intact;
            }

            Mesh Create(Vector3[] points, string state)
            {
                var mesh = new Mesh { name = name + state + " tool contact" };
                mesh.indexFormat = points.Length > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.vertices = points;
                mesh.SetTriangles(triangles, 0, true);
                return mesh;
            }

            internal void Release()
            {
                if (intact) Destroy(intact);
                if (salvage) Destroy(salvage);
                intact = salvage = null;
            }
        }

        public Panel[] panels;
        public Panel Find(string panelName)
        {
            if (TryFind(panelName, out var panel)) return panel;
            throw new InvalidOperationException("Missing baked tool contact geometry for " + panelName);
        }

        public bool TryFind(string panelName, out Panel panel)
        {
            if (panels != null)
                foreach (var item in panels)
                    if (item != null && item.name == panelName) { panel = item; return true; }
            panel = null;
            return false;
        }

        void OnDisable()
        {
            if (panels != null)
                foreach (var panel in panels) panel.Release();
        }
    }
}
