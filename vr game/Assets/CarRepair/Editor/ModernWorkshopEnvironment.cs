using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public static partial class ModernWorkshop
{
    [MenuItem("Tools/CarRepair/Refresh Workshop Environment")]
    public static void RefreshEnvironment()
    {
        string path = AssetDatabase.GUIDToAssetPath(ShellGuid);
        var shell = PrefabUtility.LoadPrefabContents(path);
        try
        {
            DetailEnvironment(shell.transform);
            PrefabUtility.SaveAsPrefabAsset(shell, path, out bool saved);
            if (!saved) throw new IOException("Could not save " + path);
        }
        finally { PrefabUtility.UnloadPrefabContents(shell); }
        AssetDatabase.SaveAssets();
    }

    static void DetailEnvironment(Transform root)
    {
        var props = root.Find("05_Props");
        var dress = root.Find("06_Dress");
        var desk = props.Find("ServiceDesk");
        var bench = props.Find("Workbench");
        var stand = props.Find("EngineStand");
        desk.localRotation = Quaternion.Euler(0, 180, 0);
        stand.localRotation = Quaternion.Euler(0, -90, 0);
        foreach (var station in new[] { desk, bench, stand, props.Find("CarBay/VehicleLift") })
            FinishStation(ModelChild(station, station.name), station.name);

        SeatDisplayEngine(stand);
        AlignDeskScreen(desk);

        SplitStockCabinets(props);
        var supply = DetailStation(props, "SupplyReturn", V(-6.65f,0,2.55f),0,V(1.20f,.90f,.55f));
        DetailStation(props,"AirService",V(-7.995f,1.74f,3.15f),90,Vector3.zero);
        // The casting faces point down Blender -Y (Unity +Z).
        string[] drawers = { "SOCKETS", "HAND TOOLS", "CONSUMABLES" };
        for (int i=0;i<drawers.Length;i++)
            FaceLabel(bench,drawers[i],V((1-i)*.91f,.695f,.396f),.195f,.037f);
        string[] bins = { "WASHERS", "CLIPS", "FIXINGS" };
        for (int i=0;i<bins.Length;i++)
            FaceLabel(supply,bins[i],V((1-i)*.37f,.935f,.146f),.145f,.032f);

        var west = Group(dress,"West electrical service",false);
        var steel = Finish("Galvanised frame","768084",.55f,.39f);
        var coat = Finish("Powder coat","393F43");
        var header=dress.Find("Tool board header");
        header.localRotation=Quaternion.Euler(0,-90,0);
        foreach (float offset in new[]{-.44f,.44f})
            DetailBox(header,offset<0?"Left bracket":"Right bracket",V(offset,-.157f,.035f),V(.037f,.23f,.06f),steel);
        // The conduit crosses the gap behind the raised panel to the supply on the west wall.
        DetailBox(west,"Wall raceway",V(-7.951f,.12f,.96f),V(.066f,.063f,3.13f),steel);
        DetailBox(west,"Return to bench",V(-7.09f,.12f,-.575f),V(1.72f,.063f,.062f),steel);
        DetailBox(west,"Bench riser",V(-6.25f,.615f,-.575f),V(.056f,1.0f,.056f),steel);
        DetailBox(west,"Bench outlet",V(-6.22f,1.14f,-.53f),V(.15f,.14f,.14f),coat);
        DetailBox(west,"Outlet cover",V(-6.137f,1.14f,-.53f),V(.018f,.098f,.098f),steel);
        foreach (float offset in new[]{-.018f,.018f})
            DetailBox(west,offset<0?"Outlet pin L":"Outlet pin R",V(-6.126f,1.14f,-.53f+offset),V(.005f,.014f,.012f),coat);
        var rack = props.Find("PartsRack");
        var engineSign = dress.Find("Engine bay label");
        engineSign.SetPositionAndRotation(rack.TransformPoint(V(0,1.68f,.21f)),Quaternion.Euler(0,90,0));
        var backing = engineSign.Find("Backing");
        backing.localScale = V(1.16f,.21f,.035f);
        var lettering = engineSign.Find("Lettering").GetComponent<TextMeshPro>();
        lettering.fontSize = .88f;
        foreach (float offset in new[]{-.48f,.48f})
            DetailBox(engineSign,offset<0?"Left saddle":"Right saddle",V(offset,-.12f,.040f),V(.038f,.25f,.08f),steel);
        var post = dress.Find("Engine label post");
        if (post) Object.DestroyImmediate(post.gameObject);

        var bin = props.Find("ScrapBin");
        bin.localRotation = Quaternion.Euler(0,-90,0);
        dress.Find("Scrap label").SetPositionAndRotation(bin.TransformPoint(V(0,.56f,.345f)),Quaternion.Euler(0,90,0));
        DetailCart(props.Find("CarBay/Repair parts cart"));
        AimStationLights(root.Find("02_Lighting"));
        var wood = Finish("Beech","C1A181");
        var grain = AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/BeechGrain.png");
        if (!grain) throw new FileNotFoundException("Missing beech worktop texture");
        wood.SetTexture("_BaseMap",grain);
        wood.SetFloat("_Smoothness",.31f);
        EditorUtility.SetDirty(wood);
        var panel = Finish("Perforated enamel","40565F");
        panel.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/ToolPanelPerforation.png"));
        panel.SetFloat("_Smoothness",.31f);
        EditorUtility.SetDirty(panel);
        var rubber = Finish("Rubber","262A2C");
        rubber.SetFloat("_Smoothness",.19f);
        rubber.SetFloat("_Metallic",0);
        EditorUtility.SetDirty(rubber);
        ApplyAshfordBayFinish(root);
    }

    static void SeatDisplayEngine(Transform stand)
    {
        var engine=stand.Find("Bench engine");
        var block=engine.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="CylinderBlock");
        var sleeves=ModelChild(stand,"EngineStand").GetComponentsInChildren<MeshRenderer>()
            .Where(r=>r.name.StartsWith("Adaptor sleeve",StringComparison.Ordinal)).ToArray();
        if (sleeves.Length!=4) throw new InvalidDataException("Display engine needs four mounting sleeves.");
        var axis=stand.forward;
        var absoluteAxis=V(Mathf.Abs(axis.x),Mathf.Abs(axis.y),Mathf.Abs(axis.z));
        float contact=sleeves.Average(s=>Vector3.Dot(s.bounds.center,axis)+Vector3.Dot(s.bounds.extents,absoluteAxis));
        float back=Vector3.Dot(block.bounds.center,axis)-Vector3.Dot(block.bounds.extents,absoluteAxis);
        float offset=contact-.012f-back;
        if (Mathf.Abs(offset)<.0001f) return;
        engine.position+=axis*offset;
        stand.Find("ValveCover_Damaged(Clone)").position+=axis*offset;
    }

    static void AlignDeskScreen(Transform desk)
    {
        var display = ModelChild(desk,"ServiceDesk").GetComponentsInChildren<MeshRenderer>()
            .Single(r=>r.name=="Screen");
        var normal = desk.forward;
        var center = display.bounds.center;
        var front = Vector3.Dot(display.bounds.extents,new Vector3(Mathf.Abs(normal.x),0,Mathf.Abs(normal.z)));
        var terminal=desk.Find("Ticket");
        terminal.SetPositionAndRotation(center+normal*(front+.0015f),Quaternion.LookRotation(-normal,desk.up));
        var ticket=terminal.Find("Work order").GetComponent<TextMeshPro>();
        ticket.rectTransform.sizeDelta=new Vector2(.56f,.28f);
        ticket.alignment=TextAlignmentOptions.MidlineLeft;
        ticket.fontSize=.49f;
        ticket.lineSpacing=6;
        ticket.text=WorkOrderText;
        DetailBox(terminal,"Display rule",V(0,.107f,0),V(.56f,.004f,.0005f),Finish("Tool blue","365569"));
    }

    static Transform ModelChild(Transform holder, string model)
    {
        string path = Root+"/Models/"+model+".fbx";
        foreach (Transform child in holder)
            if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(child.gameObject)==path) return child;
        throw new InvalidDataException("Missing "+model+" model under "+holder.name);
    }

    static Transform DetailStation(Transform props,string model,Vector3 at,float yaw,Vector3 colliderSize)
    {
        var existing = props.Find(model);
        if (!existing) return Station(props,model,at,yaw,colliderSize);
        existing.SetLocalPositionAndRotation(at,Quaternion.Euler(0,yaw,0));
        FinishStation(ModelChild(existing,model),model);
        return existing;
    }

    static void SplitStockCabinets(Transform props)
    {
        var east = props.Find("PartsCabinet");
        var west = props.Find("West stock cabinet");
        if (!west)
            west = Station(props,"PartsCabinet",V(-6.3f,0,4.8f),160,V(1.18f,2.10f,.66f),"West stock cabinet");
        // Earlier rebuilds placed a second model and collider under the east holder.
        var copies = east.Cast<Transform>().Where(t=>PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(t.gameObject)
            ==Root+"/Models/PartsCabinet.fbx").Skip(1).ToArray();
        foreach (var copy in copies) Object.DestroyImmediate(copy.gameObject);
        foreach (var extra in east.GetComponents<BoxCollider>().Skip(1)) Object.DestroyImmediate(extra);
    }

    static void FaceLabel(Transform parent,string value,Vector3 at,float width,float height)
    {
        var plate = Group(parent,value+" tag",false);
        plate.SetLocalPositionAndRotation(at,Quaternion.Euler(0,180,0));
        DetailBox(plate,"Enamel",Vector3.zero,V(width,height,.002f),Finish("Sign enamel","28363D"));
        if (!plate.Find("Lettering"))
            Text(plate,"Lettering",V(0,0,-.002f),0,value,height*4.2f,V(width,height,0),Color.white);
        var label=plate.Find("Lettering").GetComponent<TextMeshPro>();
        label.rectTransform.sizeDelta=new Vector2(width,height);
        label.fontSize=height*4.2f;
    }

    static void DetailBox(Transform parent,string name,Vector3 at,Vector3 size,Material finish)
    {
        var item = parent.Find(name);
        if (!item) { Box(parent,name,at,size,finish); return; }
        item.localPosition=at;
        item.localScale=size;
    }

    static void DetailCart(Transform cart)
    {
        if ((cart.localPosition-ShopLayout.ParkedCartPos).sqrMagnitude>1e-8f)
        {
            var delta=cart.parent.TransformVector(ShopLayout.ParkedCartPos-cart.localPosition);
            cart.localPosition=ShopLayout.ParkedCartPos;
            // The saved legacy spare belongs to the car hierarchy but rests on this cart.
            var station=cart.parent.GetComponent<CarRepair.RepairWorkstation>();
            if (station)
            {
                var spare=new SerializedObject(station).FindProperty("spare").objectReferenceValue as CarRepair.RepairPart;
                if (spare)
                {
                    spare.transform.position+=delta;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(spare.transform);
                }
            }
        }
        foreach (Transform leg in cart)
            if (leg.name=="Leg") {
                var p=leg.localPosition;
                p.y=.443f;
                leg.localPosition=p;
                leg.localScale=V(.06f,.646f,.06f);
            }
        DetailStation(cart,"CartHardware",Vector3.zero,0,Vector3.zero);
    }

    static void AimStationLights(Transform lighting)
    {
        // Front light for the vice, grazing side light for the engine, and a soft desk pool.
        Vector3[] targets = { V(0,.88f,-1.35f),V(.25f,1.05f,1.8f),V(-5.9f,1.35f,.8f),
            V(4.85f,1.05f,.15f),V(-2.85f,1.02f,-2.88f) };
        Vector3[] positions = { V(-1.65f,3.75f,-2.45f),V(1.75f,3.75f,1.9f),V(-4.4f,3.73f,.25f),
            V(3.7f,3.75f,-.68f),V(-2.15f,3.72f,-3.85f) };
        for (int i=0;i<targets.Length;i++) {
            var light=lighting.Find("Task light "+(i+1)).GetComponent<Light>();
            light.transform.localPosition=positions[i];
            light.transform.localRotation=Quaternion.LookRotation(targets[i]-positions[i]);
            light.spotAngle=i<2?88:78;
            light.shadows=i==0 || i==2 ? LightShadows.Soft : LightShadows.None;
        }
    }
}
