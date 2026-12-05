using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    // Only the display fixtures ride in these batches. Grabbable stock and colliders stay in their original hierarchy.
    internal sealed class WorkshopCartBatches : MonoBehaviour
    {
        static readonly HashSet<string> TrayFittings=new HashSet<string>
        {
            "Recessed stock slot","Slot rim","Slot index","Stock nameplate","Ticket clip mount",
            "Cart lip mount","Parts tray","Bulb tray sign"
        };

        static readonly string[] MountedDisplays=
            {"Air filter stock","Wiper blade rest","Left headlamp parts tray","Handwritten service note"};

        readonly List<Mesh> meshes=new List<Mesh>();
        readonly List<MeshRenderer> sources=new List<MeshRenderer>();
        Transform output;

        internal void Build(Transform cart)
        {
            // Replaying a ticket appends new displays in the same frame that the old
            // ticket is queued for destruction. Use the latest mounted instance.
            var mounted=cart.Cast<Transform>().Where(child=>child.gameObject.activeInHierarchy).ToArray();
            var groups=MountedDisplays.Select(name=>mounted.LastOrDefault(child=>child.name==name))
                .Where(root=>root).SelectMany(root=>root.GetComponentsInChildren<MeshRenderer>())
                .Where(r=>r.enabled && TrayFittings.Contains(r.name) && r.sharedMaterials.Length==1 &&
                    r.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh && filter.sharedMesh.isReadable)
                .GroupBy(r=>(r.sharedMaterial,r.shadowCastingMode,r.receiveShadows,r.gameObject.layer));
            foreach(var group in groups)
            {
                var parts=group.ToArray();
                if(parts.Length<2) continue;
                if(!output) output=WorkshopProps.Node(cart,"Batched stock fittings",Vector3.zero).transform;
                var item=WorkshopProps.Node(output,"Stock fittings "+group.Key.sharedMaterial.name,Vector3.zero);
                item.layer=group.Key.layer;
                var geometry=new Mesh {name=item.name};
                geometry.CombineMeshes(parts.Select(part=>new CombineInstance
                {
                    mesh=part.GetComponent<MeshFilter>().sharedMesh,
                    transform=output.worldToLocalMatrix * part.localToWorldMatrix
                }).ToArray(),true);
                meshes.Add(geometry);
                item.AddComponent<MeshFilter>().sharedMesh=geometry;
                var renderer=item.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=group.Key.sharedMaterial;
                renderer.shadowCastingMode=group.Key.shadowCastingMode;
                renderer.receiveShadows=group.Key.receiveShadows;
                foreach(var part in parts)
                {
                    sources.Add(part);
                    part.enabled=false;
                }
            }
        }

        void OnDisable()
        {
            if(output) output.gameObject.SetActive(false);
            foreach(var source in sources) if(source) source.enabled=true;
        }

        void OnEnable()
        {
            if(output) output.gameObject.SetActive(true);
            foreach(var source in sources) if(source) source.enabled=false;
        }

        void OnDestroy()
        {
            if(output) Destroy(output.gameObject);
            foreach(var mesh in meshes) Destroy(mesh);
        }
    }
}
