using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    public static class WorkshopMenuStyle
    {
        const int MenuLayer=30;
        public const int Mask=1<<MenuLayer;
        internal static readonly Color32 Charcoal=new Color32(22,29,34,255);
        internal static readonly Color32 Amber=new Color32(242,174,64,255);
        internal static readonly Color32 Paper=new Color32(244,240,230,255);
        internal static readonly Color32 InkDark=new Color32(24,28,30,255);
        internal static readonly Color32 Rim=new Color32(45,58,64,255);
        internal static readonly Color32 Inset=new Color32(16,22,26,255);
        internal static readonly Color32 Muted=new Color32(164,186,188,255);
        internal static readonly Color32 TealAccent=new Color32(72,198,184,255);
        internal static readonly Color32 SuccessGreen=new Color32(102,222,146,255);
        internal static readonly Color32 PrimaryHover=new Color32(252,194,88,255);
        internal static readonly Color32 Hover=new Color32(62,92,102,255);
        internal static readonly Color32 SecondaryDown=new Color32(78,108,116,255);
        internal static readonly Color32 Down=new Color32(255,212,120,255);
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

        internal static void StockSlot(Transform parent,Vector3 at,float width,float length)
        {
            Box("Recessed stock slot",at,new Vector3(width,.003f,length),Inset);
            Box("Slot rim",at+Vector3.left*(width*.5f-.003f),new Vector3(.006f,.007f,length),Rim);
            Box("Slot rim",at+Vector3.right*(width*.5f-.003f),new Vector3(.006f,.007f,length),Rim);
            Box("Slot index",at+Vector3.back*(length*.5f-.007f),new Vector3(width*.55f,.005f,.004f),Muted);

            void Box(string name,Vector3 position,Vector3 size,Color finish)
            {
                var box=WorkshopProps.Box(parent,name,position,size,finish);
                box.GetComponent<Collider>().enabled=false;
                box.GetComponent<Renderer>().sharedMaterial=WorkshopProps.Finish(finish);
            }
        }

        internal static TMPro.TextMeshPro StockLabel(Transform parent,Vector3 surface,float size,float yaw,float tilt=90f)
        {
            var label=WorkshopProps.Label(parent,"",surface,size);
            label.transform.localRotation=Quaternion.Euler(tilt,yaw,0);
            label.color=Paper;
            WorkshopLocale.Apply(label);
            return label;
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
            var dot=WorkshopProps.Box(ray.transform,"Pointer endpoint",Vector3.zero,Vector3.one*.013f,color);
            dot.layer=MenuLayer;
            dot.GetComponent<Collider>().enabled=false;
            dot.transform.localRotation=Quaternion.Euler(22,30,45);
            Paint(dot,color);
            HideRay(ray);
            return ray;
        }

        internal static void HideRay(LineRenderer pointer)
        {
            pointer.enabled=false;
            pointer.transform.GetChild(0).gameObject.SetActive(false);
        }

        internal static void DrawRay(LineRenderer pointer,Ray aim,Vector3 end,bool hit)
        {
            pointer.enabled=true;
            pointer.widthMultiplier=hit?.006f:.0027f;
            pointer.SetPosition(0,aim.origin);
            pointer.SetPosition(1,end);
            var dot=pointer.transform.GetChild(0);
            dot.gameObject.SetActive(hit);
            if(hit) dot.position=end-aim.direction*.005f;
        }
    }
}
