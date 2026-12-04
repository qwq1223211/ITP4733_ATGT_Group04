using UnityEngine;

namespace CarRepair
{
    /// <summary>Physical controller landmarks in the guide and beside a first-time grip.</summary>
    internal static class WorkshopControllerGuide
    {
        static readonly Color Shell = new Color32(193,204,202,255);
        static readonly Color Soft = new Color32(47,59,65,255);
        static readonly Color Grip = new Color32(247,166,67,255);
        static readonly Color Trigger = new Color32(74,182,178,255);
        static Mesh sphere;

        static Transform Oval(Transform root,string name,Vector3 center,Vector3 size,Color color)
        {
            if (!sphere)
            {
                var model = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                model.SetActive(false);
                sphere = model.GetComponent<MeshFilter>().sharedMesh;
                Object.Destroy(model);
            }
            var shape = WorkshopProps.Node(root,name,center);
            shape.transform.localScale = size;
            shape.AddComponent<MeshFilter>().sharedMesh = sphere;
            var renderer = shape.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = WorkshopProps.Finish(color);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return shape.transform;
        }

        internal static Transform BuildHand(Transform parent,bool left,bool lettering)
        {
            int inward = left ? 1 : -1;
            var hand = WorkshopProps.Node(parent,left ? "Left Touch layout" : "Right Touch layout",Vector3.zero).transform;
            var grip = Oval(hand,"Controller handle",new Vector3(-.003f*inward,-.020f,0),new Vector3(.031f,.090f,.032f),Shell);
            grip.localRotation = Quaternion.Euler(-9,0,-9*inward);
            Oval(hand,"Thumb rest",new Vector3(0,.020f,-.002f),new Vector3(.047f,.050f,.034f),Soft);
            Oval(hand,"Index trigger",new Vector3(0,.014f,.014f),new Vector3(.026f,.029f,.019f),Trigger);
            Oval(hand,"Middle finger grip",new Vector3(inward*.0145f,-.013f,.002f),new Vector3(.010f,.030f,.021f),Grip);
            Oval(hand,"Thumbstick",new Vector3(-inward*.010f,.029f,-.017f),new Vector3(.013f,.013f,.008f),Shell);
            FaceButton(hand,left ? "X" : "A",inward*.004f,.013f,lettering);
            FaceButton(hand,left ? "Y" : "B",inward*.013f,.025f,lettering);
            Oval(hand,left ? "Menu" : "System",new Vector3(-inward*.007f,.005f,-.012f),new Vector3(.006f,.005f,.003f),Shell);
            var loop = WorkshopProps.Node(hand,"Tracking ring",new Vector3(0,.038f,.006f)).AddComponent<LineRenderer>();
            loop.sharedMaterial = WorkshopProps.Finish(Shell);
            loop.loop = true;
            loop.useWorldSpace = false;
            loop.positionCount = 40;
            loop.startWidth = loop.endWidth = .0045f;
            loop.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i = 0; i < loop.positionCount; ++i)
            {
                float angle = Mathf.PI * 2 * i / loop.positionCount;
                loop.SetPosition(i,new Vector3(.027f*Mathf.Cos(angle),.023f*Mathf.Sin(angle),.008f*Mathf.Sin(angle)));
            }
            return hand;
        }

        static void FaceButton(Transform hand,string letter,float x,float y,bool lettering)
        {
            Oval(hand,letter + " face button",new Vector3(x,y,-.017f),new Vector3(.009f,.009f,.006f),Soft);
            if (lettering) WorkshopProps.Label(hand,letter,new Vector3(x,y,-.021f),.006f);
        }
    }
}
