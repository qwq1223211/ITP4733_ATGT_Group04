using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarRepair.Models;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class StageZeroStudio
{
    [Serializable] class Pin { public string id; public Vector2 pixel; }
    [Serializable] class Frame { public string name; public Pin[] pins; }
    [Serializable] class DrawingSet { public List<Frame> frames = new List<Frame>(); }

    static Vector3 Separation(Renderer r)
    {
        string n = r.name;
        float side = Mathf.Sign(r.bounds.center.x);
        if (n.StartsWith("Hood_")) return Vector3.up * 1.04f;
        if (n.StartsWith("Deck_")) return new Vector3(0,.88f,-.19f);
        if (n.StartsWith("Door")) return new Vector3(side*1.08f,.32f,n.StartsWith("DoorF")?.23f:-.23f);
        if (n.StartsWith("Wheel")) return new Vector3(side*1.34f,-.13f,0);
        if (n.StartsWith("Body_FrontFender") || n.StartsWith("Body_FrontArch"))
            return new Vector3(side*.53f,.17f,0);
        if (n.StartsWith("Glass_")) return new Vector3(0,.44f,n.StartsWith("Glass_Windscreen")?.12f:-.13f);
        if (n.Contains("Headlight") || n.Contains("LampPocket") || n.Contains("CornerLens") || n.Contains("Grille"))
            return new Vector3(0,.40f,1.43f);
        if (n.Contains("TailLens") || n.Contains("TailLampGasket")) return new Vector3(0,.33f,-1.22f);
        if (n.StartsWith("Body_FrontBumper") || n.StartsWith("Body_FrontValance")) return Vector3.forward*.95f;
        if (n.StartsWith("Body_RearBumper") || n.StartsWith("Body_RearValance")) return Vector3.back*.85f;
        if (n.Contains("splash_tray")) return new Vector3(0,-.80f,.78f);
        if (n.StartsWith("Underbody_") && (n.Contains("Cradle") || n.Contains("Longitudinal")))
            return Vector3.down*.48f;
        return Vector3.zero;
    }

    // Batch entry point. Exploded poses are temporary and never serialized into the prefab.
    public static void RunAssemblyPlates()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Run this capture in a batch editor.");
        EditorSceneManager.OpenScene(Scene);
        car = Object.FindObjectOfType<StageZeroDisplay>();
        cam = Camera.main;
        meshes = car.Geometry.GetComponentsInChildren<Renderer>(true);
        output = Environment.GetEnvironmentVariable("ASHFORD_ONE_OUTPUT") ?? Path.GetFullPath("Screenshots/Workshop/AshfordStageOne/Views");
        Directory.CreateDirectory(output);
        var book = new DrawingSet();
        Vector3 Part(string n)
        {
            var bounds = Find(car.Geometry,n).GetComponent<Renderer>().bounds;
            // A wraparound bumper has empty space at its bounding-box centre.
            return n=="Body_FrontBumper" ? bounds.center+Vector3.forward*bounds.extents.z : bounds.center;
        }
        var proposal = car.transform.Find("Stage 0 proposed service mounts");
        Vector3 Mark(string n) => Find(proposal,n).position;
        void FrameWithPins(string name, int w, int h, params (string id, Vector3 position)[] targets)
        {
            cam.aspect = (float)w/h;
            var pins = targets.Select(t => {
                Vector3 v = cam.WorldToViewportPoint(t.position);
                if (v.z<=0 || v.x<0 || v.x>1 || v.y<0 || v.y>1)
                    throw new InvalidDataException("Off-frame callout "+name+" "+t.id);
                return new Pin{id=t.id,pixel=new Vector2(w*v.x,h*(1-v.y))};
            }).ToArray();
            Shot(name,w,h);
            book.frames.Add(new Frame{name=name,pins=pins});
        }
        car.Show(StageZeroDisplay.Configuration.Complete);
        var installed = meshes.Where(r=>r.enabled).ToArray();
        var rest = installed.ToDictionary(r=>r,r=>r.transform.localPosition);
        try {
            foreach (var r in installed) r.transform.position += Separation(r);
            void Explode(string name, Vector3 direction,Vector3 up)
            {
                Ortho(Vector3.zero,direction,up,1);
                var projected = installed.SelectMany(r => {
                    Bounds b = r.bounds;
                    var points = new List<Vector3>();
                    for(int i=0;i<8;i++) points.Add(cam.transform.InverseTransformPoint(b.center+Vector3.Scale(b.extents,
                        new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
                    return points;
                }).ToArray();
                float xmin=projected.Min(p=>p.x), xmax=projected.Max(p=>p.x);
                float ymin=projected.Min(p=>p.y), ymax=projected.Max(p=>p.y);
                cam.transform.position += cam.transform.right*((xmin+xmax)*.5f)+cam.transform.up*((ymin+ymax)*.5f);
                cam.orthographicSize = .55f*Mathf.Max(ymax-ymin,(xmax-xmin)*.625f);
                if (name=="exploded-underbody") {
                    FrameWithPins(name,1600,1000,("17",Part("Underbody_Formed_engine_splash_tray")),
                        ("18",Part("Underbody_FrontCradleCrossmember")),("19",Part("BIW_Floor_tunnel")),
                        ("20",Part("Body_LuggageTub")));
                    return;
                }
                FrameWithPins(name,1600,1000,("01",Part("BIW_Roof_skin")),("02",Part("Hood_OuterPressing")),
                    ("03",Part("Body_FrontFenderCrownL")),("04",Part("DoorFL_OuterSkin")),("05",Part("Deck_OuterPressing")),
                    ("06",Part("Body_LHeadlightLens0")),("07",Part("WheelFL_HubCap")),("08",Part("Body_FrontBumper")));
            }
            Explode("exploded-oblique",new Vector3(-5.4f,4.1f,2.6f),Vector3.up);
            Explode("exploded-plan",Vector3.up,Vector3.right);
            Explode("exploded-underbody",new Vector3(-1,-4.7f,1.4f),Vector3.right);
        } finally {
            foreach(var p in rest) p.Key.transform.localPosition=p.Value;
        }
        car.Show(StageZeroDisplay.Configuration.PanelsOpen);
        Ortho(new Vector3(0,1.09f,1.18f),new Vector3(-.37f,.66f,1),Vector3.up,.99f);
        FrameWithPins("bonnet-supported",1400,920,("09",Part("Hood_InnerRibL")),("10",Part("Hood_LatchStriker")),
            ("11",Part("Hood_HingeAxisR")),("12",Part("BIW_Radiator_tie")));
        Ortho(new Vector3(0,.66f,1.44f),new Vector3(.04f,1,.32f),Vector3.up,.89f);
        FrameWithPins("service-datums",1400,920,("13",Part("Underbody_Formed_engine_splash_tray")),
            ("14",Mark("Fixed latch housing")),("15",Mark("Headlamp socket")),("16",Mark("Wiper spindle")));
        car.Show(StageZeroDisplay.Configuration.Complete);
        File.WriteAllText(Path.Combine(output,"drawing-pins.json"),JsonUtility.ToJson(book,true));
        Debug.Log("ASHFORD STAGE ONE VERIFIED "+installed.Length+" installed meshes, "+book.frames.Count+" drawings.");
    }
}
