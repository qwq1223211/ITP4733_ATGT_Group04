using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    public static class WorkshopMenuStyle
    {
        const int MenuLayer=30;
        public const int Mask=1<<MenuLayer;
        internal static readonly Color32 Background=new Color32(13,24,28,255);
        internal static readonly Color32 Mint=new Color32(105,226,197,255);
        static readonly Dictionary<Color32,Material> inks=new Dictionary<Color32,Material>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => inks.Clear();

        internal static Material Ink(Color color)
        {
            Color32 key=color;
            if(inks.TryGetValue(key,out var existing) && existing) return existing;
            var preset=Resources.Load<Material>("WorkshopDisplayInk");
            var material=new Material(preset) { name="Menu ink",color=color };
            inks[key]=material;
            return material;
        }

        internal static void Paint(GameObject panel,Color color)
        {
            var renderer=panel.GetComponent<Renderer>();
            renderer.sharedMaterial=Ink(color);
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
        }

        internal static void MarkLayer(Transform root)
        {
            root.gameObject.layer=MenuLayer;
            foreach(Transform child in root) MarkLayer(child);
        }

        public static bool Pick(Ray aim,out WorkshopPushButton button,out Vector3 end)
        {
            if(Physics.Raycast(aim,out var hit,3f,Mask,QueryTriggerInteraction.Collide) &&
                hit.collider.TryGetComponent(out button) && button.isActiveAndEnabled)
            { end=hit.point; return true; }
            button=null;
            end=aim.GetPoint(.75f);
            return false;
        }

        internal static LineRenderer NewRay(Transform parent,Color color)
        {
            var ray=WorkshopProps.Node(parent,"Menu pointer",Vector3.zero).AddComponent<LineRenderer>();
            ray.gameObject.layer=MenuLayer;
            ray.sharedMaterial=Ink(color);
            ray.positionCount=2;
            ray.useWorldSpace=true;
            ray.shadowCastingMode=ShadowCastingMode.Off;
            ray.receiveShadows=false;
            ray.enabled=false;
            return ray;
        }

        internal static void DrawRay(LineRenderer pointer,Ray aim,Vector3 end,bool hit)
        {
            pointer.enabled=true;
            pointer.widthMultiplier=hit?.006f:.0027f;
            pointer.SetPosition(0,aim.origin);
            pointer.SetPosition(1,end);
        }
    }
}
