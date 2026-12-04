using System;
using System.Linq;
using UnityEngine;

namespace CarRepair.Models
{
    [DisallowMultipleComponent]
    public sealed class StageZeroDisplay : MonoBehaviour
    {
        public enum Configuration { Complete, DoorsRemoved, BodyInWhite, PanelsOpen }
        [SerializeField] Transform geometry;
        public Transform Geometry => geometry;
        [Serializable]
        struct LidPart { public Transform part; public Vector3 position; public Quaternion rotation; public bool bonnet; }
        [SerializeField] LidPart[] lids;
        [SerializeField] Vector3 bonnetAxis, bootAxis;

        public void Bind(Transform model)
        {
            geometry=model;
            var nodes=model.GetComponentsInChildren<Transform>(true);
            bonnetAxis=transform.InverseTransformPoint(nodes.Single(t=>t.name=="Ref_HoodHinge").position);
            var bootPins=nodes.Where(t=>t.name.StartsWith("Deck_HingeAxis",StringComparison.Ordinal))
                .Select(t=>t.GetComponent<Renderer>().bounds.center).ToArray();
            if(bootPins.Length!=2)throw new InvalidOperationException("Both boot hinge pins are required");
            bootAxis=transform.InverseTransformPoint((bootPins[0]+bootPins[1])*.5f);
            lids=nodes.Where(t=>t.GetComponent<Renderer>() &&
                    (t.name.StartsWith("Hood_",StringComparison.Ordinal) || t.name.StartsWith("Deck_",StringComparison.Ordinal)))
                .Select(t=>new LidPart{part=t,position=t.localPosition,rotation=t.localRotation,
                    bonnet=t.name.StartsWith("Hood_",StringComparison.Ordinal)}).ToArray();
        }
        void SetLids(bool open)
        {
            if(lids==null)return;
            foreach(var lid in lids)
            {
                var t=lid.part;
                if(!open) { t.SetLocalPositionAndRotation(lid.position,lid.rotation); continue; }
                float angle=lid.bonnet?-62f:65f;
                var centre=transform.TransformPoint(lid.bonnet?bonnetAxis:bootAxis);
                var axis=transform.right;
                var parent=t.parent;
                var rest=parent.TransformPoint(lid.position);
                t.position=centre+Quaternion.AngleAxis(angle,axis)*(rest-centre);
                var spin=parent.worldToLocalMatrix.MultiplyVector(axis).normalized*Mathf.Sign(parent.localToWorldMatrix.determinant);
                t.localRotation=Quaternion.AngleAxis(angle,spin)*lid.rotation;
            }
        }

        public void Show(Configuration mode)
        {
            SetLids(mode==Configuration.PanelsOpen);
            foreach (var renderer in geometry.GetComponentsInChildren<Renderer>(true))
            {
                string n = renderer.name;
                bool door = n.StartsWith("Door", StringComparison.Ordinal);
                bool shell = n.StartsWith("BIW_", StringComparison.Ordinal) ||
                    n.StartsWith("Underbody_", StringComparison.Ordinal) || n.StartsWith("Body_Tub", StringComparison.Ordinal) ||
                    n == "Body_LuggageTub";
                renderer.enabled = !n.StartsWith("Cut_", StringComparison.Ordinal) &&
                    (mode == Configuration.Complete || mode == Configuration.PanelsOpen || (mode == Configuration.DoorsRemoved ? !door : shell));
            }
        }
        [ContextMenu("Show complete car")] void Complete() => Show(Configuration.Complete);
        [ContextMenu("Remove all four doors")] void RemoveDoors() => Show(Configuration.DoorsRemoved);
        [ContextMenu("Show body in white")] void BodyInWhite() => Show(Configuration.BodyInWhite);
    }
}