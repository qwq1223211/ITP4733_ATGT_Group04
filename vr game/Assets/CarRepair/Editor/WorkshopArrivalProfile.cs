using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using TMPro;
using Object=UnityEngine.Object;

namespace CarRepair.Editor
{
    internal static class WorkshopArrivalProfile
    {
        static readonly HashSet<string> StockPieces = new HashSet<string>
            {"Recessed stock slot","Slot rim","Slot index","Stock nameplate"};
        static readonly HashSet<string> StockRoots = new HashSet<string>
            {"Air filter stock","Wiper blade rest","Left headlamp parts tray"};

        internal static IEnumerator Run(WorkshopShift shop,Camera eye)
        {
            var renderers=Object.FindObjectsOfType<Renderer>()
                .Where(r=>r.enabled && !r.forceRenderingOff).ToArray();
            bool Below(Renderer r,string name) => Ancestor(r.transform,name);
            bool Card(Renderer r) => Below(r,"Handwritten service note");
            bool Tray(Renderer r) => StockRoots.Any(name=>Below(r,name));
            bool AddedTray(Renderer r) => StockPieces.Contains(r.name) ||
                (r.GetComponent<TMP_Text>() && (Below(r,"Air filter stock") || Below(r,"Wiper blade rest")));
            var groups=new List<(string label,Renderer[] items)>
            {
                ("clipboard hardware and form marks",renderers.Where(r=>Card(r) && !r.GetComponent<TMP_Text>()).ToArray()),
                ("clipboard print",renderers.Where(r=>Card(r) && r.GetComponent<TMP_Text>()).ToArray()),
                ("filter tray new presentation",renderers.Where(r=>Below(r,"Air filter stock") && AddedTray(r)).ToArray()),
                ("wiper tray new presentation",renderers.Where(r=>Below(r,"Wiper blade rest") && AddedTray(r)).ToArray()),
                ("headlamp tray new inserts",renderers.Where(r=>Below(r,"Left headlamp parts tray") && AddedTray(r)).ToArray()),
                ("unchanged tray parts and cart",renderers.Where(r=>r.transform.IsChildOf(shop.Cart) && !Card(r) && (!Tray(r) || !AddedTray(r))).ToArray()),
                ("Ashford car",renderers.Where(r=>r.transform.IsChildOf(shop.Sedan) && !r.transform.IsChildOf(shop.Cart)).ToArray()),
                ("service dock, contextual tag and menus",renderers.Where(r=>Below(r,"Service cart controls") ||
                    Below(r,"Workshop display") || Below(r,"Contextual service tag") || r.gameObject.layer==30).ToArray())
            };
            var assigned=new HashSet<Renderer>(groups.SelectMany(g=>g.items));
            foreach(var group in renderers.Where(r=>!assigned.Contains(r)).GroupBy(r=>WorldSection(r.transform)))
                groups.Add((group.Key,group.ToArray()));

            var arrival=eye.transform.rotation;
            foreach(var pose in new[]{("actual",arrival),("matched",Quaternion.identity)})
            {
                eye.transform.rotation=pose.Item2;
                yield return WorkshopInterfaceChecks.Profile(eye,pose.Item1+" full");
                foreach(var group in groups.Where(g=>g.items.Length>0))
                {
                    try
                    {
                        foreach(var item in group.items) item.forceRenderingOff=true;
                        yield return WorkshopInterfaceChecks.Profile(eye,$"{pose.Item1} without {group.label} [{group.items.Length} renderers]");
                    }
                    finally { foreach(var item in group.items) item.forceRenderingOff=false; }
                }
                var stockShadows=groups.Where(g=>g.label.Contains("tray new"))
                    .SelectMany(g=>g.items).Where(r=>r.shadowCastingMode==ShadowCastingMode.On).ToArray();
                try
                {
                    foreach(var item in stockShadows) item.shadowCastingMode=ShadowCastingMode.Off;
                    yield return WorkshopInterfaceChecks.Profile(eye,pose.Item1+" stock shadow passes only suppressed");
                }
                finally { foreach(var item in stockShadows) item.shadowCastingMode=ShadowCastingMode.On; }
                yield return WorkshopInterfaceChecks.Profile(eye,pose.Item1+" restored");
            }
            eye.transform.rotation=arrival;
        }

        static bool Ancestor(Transform t,string name)
        {
            for(;t;t=t.parent) if(t.name==name) return true;
            return false;
        }

        static string WorldSection(Transform transform)
        {
            var path=new Stack<string>();
            for(var t=transform;t;t=t.parent) path.Push(t.name);
            var elements=path.ToArray();
            if(elements.Length>2 && elements[0].Contains("Workshop") && !elements[0].Contains("Shift"))
                return string.Join("/",elements.Take(2));
            return elements[0];
        }
    }
}
