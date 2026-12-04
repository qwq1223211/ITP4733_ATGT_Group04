using System;
using UnityEngine;

namespace CarRepair.Models
{
    [ExecuteAlways]
    public sealed class FleetAssembly : MonoBehaviour
    {
        public enum Display { Assembled, OpenPanels, Exploded, OuterRemoved, ServiceExposed, ServiceRemoved, Replacement, LowPressureTyre }
        [Serializable] public struct Layer
        {
            public string path;
            public Transform part;
            public Vector3 mount, separation;
            public Quaternion rotation;
        }
        [SerializeField] string vehicle;
        [SerializeField] Layer[] layers;
        [SerializeField, HideInInspector] Display display;
        public string Vehicle => vehicle;
        public Layer[] Layers => layers;
        public Display Current => display;

        public void Bind(string model, Layer[] pieces)
        {
            vehicle=model;
            layers=pieces;
            Show(Display.Assembled);
        }

        public Transform Part(string path) => Array.Find(layers,l=>l.path==path).part;

        public void Show(Display next)
        {
            if(layers==null) return;
            display=next;
            bool replacement=next==Display.Replacement;
            bool exposed=next==Display.ServiceExposed || next==Display.ServiceRemoved;
            foreach(var layer in layers)
            {
                string p=layer.path;
                bool original=p=="Nose/Bonnet" && vehicle=="Ashford64" ||
                    p=="Cabin/Dashboard/Fan switch" && vehicle=="MarlinHatch";
                bool spare=p=="Nose/Replacement bonnet" || p=="Cabin/Dashboard/Replacement switch";
                bool visible=(!original || !replacement) && (!spare || replacement);
                if(vehicle=="CourierVan"){
                    if(p=="Running gear/Wheel RR/Loaded tyre")visible=next==Display.LowPressureTyre;
                    if(p=="Running gear/Wheel RR/Tyre")visible=next!=Display.LowPressureTyre;
                }
                if(next==Display.OuterRemoved)
                    visible &= !(p=="Structure/Roof" || p=="Nose/Bonnet" || p=="Cabin/Windscreen" ||
                        p=="Cabin/Backlight" || p.StartsWith("Tail/Barn door") || p=="Tail/Boot lid" ||
                        p=="Tail/Liftgate" || p=="Sides/Front door R" || p=="Nose/Wing R" || p=="Sides/Rear door R");
                if(exposed && vehicle=="Ashford64")
                    visible &= p!="Engine bay/Airbox/Lid" && p!="Engine bay/Airbox/Clips" &&
                        (next!=Display.ServiceRemoved || p!="Engine bay/Airbox/Cartridge");
                if(exposed && vehicle=="MarlinHatch")
                    visible &= p!="Sides/Front door R" && (next!=Display.ServiceRemoved || p!="Cabin/Dashboard/Fan switch");
                if(exposed && vehicle=="CourierVan")
                    visible &= p!="Running gear/Wheel RR/Fasteners" && p!="Running gear/Wheel RR/Centre cap" &&
                        (next!=Display.ServiceRemoved || p!="Running gear/Wheel RR");
                layer.part.gameObject.SetActive(visible);
                layer.part.localPosition=layer.mount+(next==Display.Exploded ? layer.separation : Vector3.zero);
                layer.part.localRotation=layer.rotation;
                if(next==Display.OpenPanels || exposed && vehicle=="Ashford64")
                {
                    var axis=transform.right;
                    float angle=0;
                    if(p=="Nose/Bonnet") angle=-58;
                    else if(next==Display.OpenPanels)
                    {
                        if(p=="Tail/Boot lid" || p=="Tail/Liftgate")angle=62;
                        if((p.StartsWith("Sides/") && p.Contains("door") || p.StartsWith("Tail/Barn door")) && p.Split('/').Length==2)
                        {
                            axis=transform.up;
                            angle=-Mathf.Sign(transform.InverseTransformPoint(layer.part.position).x)*61;
                        }
                    }
                    if(angle!=0)layer.part.localRotation=Quaternion.AngleAxis(angle,layer.part.parent.InverseTransformDirection(axis))*layer.rotation;
                }
                if(exposed && vehicle=="MarlinHatch" && p=="Cabin/Dashboard/Fan switch")
                    layer.part.position-=transform.forward*.056f;
            }
        }
    }
}
