using System;
using System.IO;
using System.Linq;
using CarRepair;
using CarRepair.Editor;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using Object = UnityEngine.Object;

public static partial class ModernWorkshop
{
    public const string ScenePath = "Assets/Scenes/VR game.unity";
    const string Root = "Assets/CarRepair";
    const string ShellGuid = "070e6699c95dc7145b948a38194af5f1";
    const string WorkOrderText = "BAY 01\nSERVICE DESK";
    static Vector3 V(float x,float y,float z) => new Vector3(x,y,z);

    public static void Rebuild()
    {
        var scene=SceneManager.GetActiveScene();
        if (scene.path!=ScenePath) throw new InvalidOperationException("Open "+ScenePath+" before rebuilding the workshop.");
        ServiceVehicleBuilder.Build();
        Directory.CreateDirectory(Root+"/Materials/Workshop");
        AssetDatabase.Refresh();
        var prefabPath=AssetDatabase.GUIDToAssetPath(ShellGuid);
        var model=PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            var root=model.transform;
            Architecture(Group(root,"00_Architecture",true));
            Openings(Group(root,"01_Openings",true));
            Lighting(Group(root,"02_Lighting",true));
            Markings(Group(root,"03_Details",true));
            Zones(Group(root,"04_Zones",false));
            Equipment(Group(root,"05_Props",true));
            RepairWorkstationBuilder.BindStation(root);
            Signs(Group(root,"06_Dress",true));
            DetailEnvironment(root);
            ConfigureStationaryWorkshop(root);
            AshfordWorkshopPlacement.Configure(model);
            PrefabUtility.SaveAsPrefabAsset(model,prefabPath,out bool ok);
            if (!ok) throw new IOException("Failed to save "+prefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(model); }
        var rig=GameObject.Find("XR Origin (XR Rig)");
        if(rig==null) throw new InvalidOperationException("XR Origin is missing");
        rig.transform.SetPositionAndRotation(ShopLayout.SpawnPos,Quaternion.identity);
        PrefabUtility.RecordPrefabInstancePropertyModifications(rig.transform);
        RepairWorkstationBuilder.ConfigureRig();
        RenderSettings.fog=false;
        RenderSettings.ambientMode=AmbientMode.Trilight;
        RenderSettings.ambientSkyColor=new Color(.79f,.83f,.88f);
        RenderSettings.ambientEquatorColor=new Color(.56f,.59f,.62f);
        RenderSettings.ambientGroundColor=new Color(.34f,.35f,.36f);
        var grade=GameObject.Find("ShopGrade");
        if(grade!=null) {
            var volume=grade.GetComponent<Volume>();
            if(volume!=null) volume.weight=0f;
        }
        var probe=Object.FindObjectOfType<ReflectionProbe>();
        if(probe!=null){probe.transform.position=V(0,2,0);probe.size=V(16,4.2f,12);probe.boxProjection=true;}
        EditorSceneManager.MarkSceneDirty(scene);
        if(!EditorSceneManager.SaveScene(scene)) throw new IOException("Failed to save the workshop scene");
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Tools/CarRepair/Refresh Vehicle Bay")]
    public static void RefreshVehicleBay()
    {
        ServiceVehicleBuilder.Build();
        RefreshRepairStation();
        RepairWorkstationBuilder.ConfigureRig();
        var scene = SceneManager.GetActiveScene();
        if (scene.path == ScenePath && !EditorSceneManager.SaveScene(scene))
            throw new IOException("Could not save repair interactor bindings in " + ScenePath);
    }

    [MenuItem("Tools/CarRepair/Refresh Repair Station")]
    public static void RefreshRepairStation()
    {
        var path = AssetDatabase.GUIDToAssetPath(ShellGuid);
        var workshop = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var bay = workshop.transform.Find("05_Props/CarBay");
            var car = bay.Find("Car");
            car.localPosition = ShopLayout.CarBayPos + Vector3.up * ShopLayout.LiftedCarHeight;
            ConfigureCarMount(workshop.transform.Find("04_Zones/Zone_Bay"));
            var oldLift = bay.Find("VehicleLift");
            if (oldLift != null) Object.DestroyImmediate(oldLift.gameObject);
            AddRepairLift(bay);
            ParkLiftArms(bay.Find("VehicleLift"));
            ConfigurePartsCart(bay);
            DetailCart(bay.Find("Repair parts cart"));
            RepairWorkstationBuilder.BindStation(workshop.transform);
            var ticket = workshop.transform.Find("05_Props/ServiceDesk/Ticket/Work order")?.GetComponent<TextMeshPro>();
            if (ticket != null) ticket.text = WorkOrderText;
            PrefabUtility.SaveAsPrefabAsset(workshop, path, out bool saved);
            if (!saved) throw new IOException("Could not save " + path);
        }
        finally { PrefabUtility.UnloadPrefabContents(workshop); }
        AssetDatabase.SaveAssets();
    }

    static Transform Group(Transform parent,string name,bool clear)
    {
        var target=parent.Find(name);
        if(target==null){target=new GameObject(name).transform;target.SetParent(parent,false);}
        if(clear) for(int i=target.childCount-1;i>=0;i--) Object.DestroyImmediate(target.GetChild(i).gameObject);
        return target;
    }

    static Material Finish(string name,string rgb,float metal=0f,float smooth=.30f,float emission=0f)
    {
        var path=Root+"/Materials/Workshop/"+name+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(m!=null) return m;
        m=new Material(Shader.Find("Universal Render Pipeline/Lit"));
        ColorUtility.TryParseHtmlString("#"+rgb,out var color);
        m.SetColor("_BaseColor",color);
        m.SetFloat("_Metallic",metal);
        m.SetFloat("_Smoothness",smooth);
        if(emission>0){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",color*emission);}
        AssetDatabase.CreateAsset(m,path);
        return m;
    }

    static GameObject Box(Transform p,string name,Vector3 at,Vector3 size,Material mat,bool solid=false)
    {
        var g=GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name=name;g.transform.SetParent(p,false);g.transform.localPosition=at;g.transform.localScale=size;
        g.GetComponent<Renderer>().sharedMaterial=mat;
        if(!solid) Object.DestroyImmediate(g.GetComponent<BoxCollider>());
        return g;
    }

    static void Architecture(Transform p)
    {
        var cement=Finish("Sealed concrete","A3A5A2",.08f,.43f);
        cement.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/SealedConcrete.png"));
        cement.SetTextureScale("_BaseMap",new Vector2(6,4.5f));
        cement.SetColor("_BaseColor",new Color(.92f,.93f,.94f));
        EditorUtility.SetDirty(cement);
        var panel=Finish("Ivory wall panels","D8DAD6");
        var basecoat=Finish("Wall base","758083");
        var frame=Finish("Galvanised frame","768084",.55f,.39f);
        var floor=Box(p,"Floor_Main",V(0,-.1f,0),V(ShopLayout.RoomWidth,.2f,ShopLayout.RoomDepth),cement,true);
        var apron=Box(p,"Floor_Apron",V(0,-.1f,-8),V(8,.2f,4),cement,true);
        foreach(var g in new[]{floor,apron})
            g.AddComponent<TeleportationArea>().interactionLayers=InteractionLayerMask.GetMask("Teleport");
        Box(p,"Ceiling",V(0,4.28f,0),V(16.4f,.16f,12.4f),panel,true);
        foreach(int sign in new[]{-1,1}){
            Box(p,"Side panel "+sign,V(sign*8.1f,2.1f,0),V(.2f,4.2f,12.4f),panel,true);
            Box(p,"Wall kickplate "+sign,V(sign*7.98f,.43f,0),V(.04f,.86f,12),basecoat);
            Box(p,"Entrance pier "+sign,V(sign*5.05f,2.1f,-6.1f),V(6.1f,4.2f,.2f),panel,true);
            for(int z=-4;z<=4;z+=2)
                Box(p,"Side mullion "+sign+" "+z,V(sign*7.95f,2.12f,z),V(.08f,4.18f,.055f),frame);
        }
        Box(p,"Door lintel",V(0,3.72f,-6.1f),V(4,.96f,.2f),panel,true);
        Box(p,"Rear sill wall",V(0,1.05f,6.1f),V(16.4f,2.1f,.2f),panel,true);
        Box(p,"Rear upper wall",V(0,4.01f,6.1f),V(16.4f,.38f,.2f),panel,true);
        for(int sign=-1;sign<=1;sign+=2)
            Box(p,"Rear end panel "+sign,V(sign*5.55f,2.96f,6.1f),V(5.3f,1.72f,.2f),panel,true);
        for(int i=0;i<4;i++){
            float z=-4.5f+3*i;
            Box(p,"Roof joist "+i,V(0,4.06f,z),V(16,.17f,.085f),frame);
        }
        for(int i=0;i<3;i++)
            Box(p,"Rear conduit "+i,V(0,3.91f+.065f*i,5.96f),V(15.82f,.026f,.026f),frame);
    }

    static void Openings(Transform p)
    {
        var steel=Finish("Shutter","677175",.56f,.39f);
        var glass=Finish("Daylight glass","B9D1DD",.12f,.67f,.40f);
        Box(p,"Clerestory",V(0,2.96f,6.12f),V(5.8f,1.72f,.035f),glass,true);
        for(int i=0;i<=4;i++) Box(p,"Window vertical "+i,V(-2.9f+1.45f*i,2.96f,6.05f),V(.055f,1.8f,.09f),steel);
        foreach(float y in new[]{2.1f,2.96f,3.82f})
            Box(p,"Window horizontal "+y,V(0,y,6.05f),V(5.84f,.05f,.09f),steel);
        for(int side=-1;side<=1;side+=2)
            Box(p,"Door guide "+side,V(side*2.045f,1.6f,-6),V(.09f,3.2f,.12f),steel,true);
        for(int i=0;i<6;i++) Box(p,"Shutter slat "+i,V(0,3.28f+.11f*i,-6.23f),V(4,.103f,.09f),steel);
    }

    static void Lighting(Transform p)
    {
        var housing=Finish("Luminaire","58626A",.4f);
        var lens=Finish("LED diffuser","F4F6F4",0f,.45f,2.3f);
        foreach(int s in new[]{-1,1}) for(int i=0;i<3;i++){
            float x=s*3.8f,z=-3.5f+i*3.5f;
            Box(p,"Light housing "+s+" "+i,V(x,3.92f,z),V(.24f,.11f,2.3f),housing);
            Box(p,"Light diffuser "+s+" "+i,V(x,3.855f,z),V(.21f,.025f,2.24f),lens);
        }
        var sun=Group(p,"Sun",false).gameObject.AddComponent<Light>();
        sun.type=LightType.Directional;sun.transform.eulerAngles=V(48,-28,0);sun.intensity=.85f;
        Vector3[] lamps={V(-1.7f,3.75f,-1.7f),V(1.75f,3.75f,1.9f),V(-5.3f,3.75f,.7f),V(4.7f,3.75f,.25f),V(-2.95f,3.75f,-3.25f)};
        for(int i=0;i<lamps.Length;i++){
            var light=Group(p,"Task light "+(i+1),false).gameObject.AddComponent<Light>();
            light.transform.localPosition=lamps[i];light.transform.rotation=Quaternion.Euler(90,0,0);
            light.type=LightType.Spot;light.range=9;light.spotAngle=100;light.intensity=8;
            light.shadows=i<2?LightShadows.Soft:LightShadows.None;
        }
    }

    static void Markings(Transform p)
    {
        var paint=Finish("Safety line","DAA42C",0,.33f);
        for(int side=-1;side<=1;side+=2){
            Box(p,"Bay side "+side,V(side*1.80f,.006f,.6f),V(.055f,.008f,5.65f),paint);
            Box(p,"Bay end "+side,V(0,.006f,.6f+side*2.8f),V(3.65f,.008f,.055f),paint);
        }
    }

    static Transform Model(Transform p,string name,string path,Vector3 point,float heading)
    {
        var holder=Group(p,name,false);
        holder.localPosition=point;holder.localRotation=Quaternion.Euler(0,heading,0);
        var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if(asset==null) throw new FileNotFoundException(path);
        var model=(GameObject)PrefabUtility.InstantiatePrefab(asset,holder);
        model.transform.localPosition=Vector3.zero;
        return holder;
    }

    static Transform Station(Transform p,string name,Vector3 at,float yaw,Vector3 colliderSize,string instanceName=null)
    {
        var holder=Model(p,instanceName??name,Root+"/Models/"+name+".fbx",at,yaw);
        FinishStation(holder, name);
        if(colliderSize!=Vector3.zero){
            var c=holder.gameObject.AddComponent<BoxCollider>();c.size=colliderSize;c.center=Vector3.up*colliderSize.y*.5f;
        }
        return holder;
    }

    static void FinishStation(Transform holder, string name)
    {
        foreach(var renderer in holder.GetComponentsInChildren<Renderer>()){
            var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(renderer);
            var mats=original ? original.sharedMaterials : renderer.sharedMaterials;
            for(int i=0;i<mats.Length;i++){
                var source=mats[i];
                string hex=ColorUtility.ToHtmlStringRGB(source.color);
                mats[i]=Finish(source.name,hex,source.name=="Steel" ? .75f : .08f,.40f);
            }
            renderer.sharedMaterials=mats;
            if(name!="Wrench" && name!="CartHardware") GameObjectUtility.SetStaticEditorFlags(renderer.gameObject,StaticEditorFlags.BatchingStatic);
        }
    }

    public static void ConfigureLiftColliders(Transform lift)
    {
        var oldPlatform = lift.GetComponent<BoxCollider>();
        if (oldPlatform != null) Object.DestroyImmediate(oldPlatform);
        foreach (var part in lift.GetComponentsInChildren<MeshFilter>(true))
        {
            string name = part.name;
            if (!name.StartsWith("Wheel track", StringComparison.Ordinal) &&
                !name.StartsWith("Arm sleeve", StringComparison.Ordinal) &&
                !name.StartsWith("Telescoping arm", StringComparison.Ordinal) &&
                !name.StartsWith("Lift pad", StringComparison.Ordinal)) continue;
            var collider = part.GetComponent<MeshCollider>();
            if (collider == null) collider = part.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = part.sharedMesh;
        }
    }

    static void AddRepairLift(Transform bay)
    {
        var lift = Station(bay, "VehicleLift", ShopLayout.CarBayPos, 0, Vector3.zero);
        foreach (var part in lift.GetComponentsInChildren<MeshFilter>(true))
        {
            var node = part.transform;
            if (part.name.StartsWith("Wheel track", StringComparison.Ordinal))
            {
                var up = node.InverseTransformDirection(lift.up);
                int axis = Mathf.Abs(up.y) >= Mathf.Abs(up.x) && Mathf.Abs(up.y) >= Mathf.Abs(up.z) ? 1 :
                    (Mathf.Abs(up.x) >= Mathf.Abs(up.z) ? 0 : 2);
                var scale = node.localScale;
                scale[axis] *= .10f / .22f;
                node.localScale = scale;
                float centerY = lift.InverseTransformPoint(node.TransformPoint(part.sharedMesh.bounds.center)).y;
                node.position += lift.TransformVector(Vector3.up * (.05f - centerY));
            }
            else if (part.name.StartsWith("Carriage", StringComparison.Ordinal) ||
                     part.name.StartsWith("Arm sleeve", StringComparison.Ordinal) ||
                     part.name.StartsWith("Telescoping arm", StringComparison.Ordinal) ||
                     part.name.StartsWith("Swing pivot", StringComparison.Ordinal) ||
                     part.name.StartsWith("Adjuster", StringComparison.Ordinal) ||
                     part.name.StartsWith("Pad carrier", StringComparison.Ordinal) ||
                     part.name.StartsWith("Lift pad", StringComparison.Ordinal))
            {
                node.position += lift.TransformVector(Vector3.up * (ShopLayout.LiftedCarHeight - .310f));
            }
            else continue;
            PrefabUtility.RecordPrefabInstancePropertyModifications(node);
        }
        ConfigureLiftColliders(lift);
    }

    static void ConfigurePartsCart(Transform bay)
    {
        var cart = Group(bay, "Repair parts cart", true);
        cart.localPosition = ShopLayout.ParkedCartPos;
        var frame = Finish("Repair cart frame", "344D54", .3f);
        Box(cart, "Counter", new Vector3(0f, .79f, 0f), new Vector3(.72f, .06f, 1.20f), frame, true);
        foreach (float x in new[] { -.29f, .29f })
            foreach (float z in new[] { -.49f, .49f })
                Box(cart, "Leg", new Vector3(x, .38f, z), new Vector3(.06f, .76f, .06f), frame, true);
        AddCoverTray(cart, "New cover tray", "NEW COVER", -.30f, Finish("New cover tray", "2B6864", .1f), false);
        AddCoverTray(cart, "Old cover tray", "OLD COVER", .30f, Finish("Old cover tray", "80503A", .1f), true);
    }

    static void AddCoverTray(Transform cart, string name, string label, float z, Material material, bool acceptsOldCover)
    {
        var tray = Group(cart, name, false);
        tray.localPosition = new Vector3(0f, .84f, z);
        Box(tray, "Tray base", new Vector3(0f, -.01f, 0f), new Vector3(.68f, .02f, .54f), material, true);
        Text(tray, "Tray label", new Vector3(0f, -.05f, -.27f), 0f, label, .50f, new Vector3(.64f, .14f, 0f), Color.white);
        if (!acceptsOldCover) return;
        var trigger = tray.gameObject.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(.64f, .27f, .49f);
        trigger.center = new Vector3(0f, .13f, 0f);
    }

    static void Equipment(Transform p)
    {
        var bay=Group(p,"CarBay",false);
        AddRepairLift(bay);
        ConfigurePartsCart(bay);
        foreach(int s in new[]{-1,1}){
            var post=Group(bay,"Mast collision "+s,false);
            post.localPosition=ShopLayout.CarBayPos+V(s*1.32f,1.58f,0);
            post.gameObject.AddComponent<BoxCollider>().size=V(.26f,3.16f,.36f);
        }
        Model(bay,"Car",ServiceVehicleBuilder.PrefabPath,ShopLayout.CarBayPos+Vector3.up*ShopLayout.LiftedCarHeight,180);
        Station(p,"Workbench",ShopLayout.WorkbenchPos,90,V(2.84f,.94f,.85f));
        Station(p,"Wrench",ShopLayout.WorkbenchPos+V(.12f,.938f,-.24f),100,Vector3.zero);
        var desk=Station(p,"ServiceDesk",ShopLayout.ComputerDeskPos,180,V(1.50f,1.02f,.80f));
        var stand=Station(p,"EngineStand",ShopLayout.EngineStandPos,-90,V(.9f,1.03f,1.10f));
        // The stand uses the visual source so it never inherits the vehicle's sockets or grabbables.
        var engine=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Models/EngineBay.fbx");
        var assembly=Object.Instantiate(engine,stand);
        ServiceVehicleBuilder.AssignShopMaterials(assembly);
        assembly.name="Bench engine";assembly.transform.localPosition=V(0,.98f,0);
        foreach(Transform component in assembly.transform)
            if(component.name!="EngineAssembly") component.gameObject.SetActive(false);
        var good=assembly.GetComponentsInChildren<Transform>().Single(t=>t.name=="ValveCover_Serviceable");
        var broken=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Models/ValveCover_Damaged.fbx");
        var cover=Object.Instantiate(broken,stand);
        ServiceVehicleBuilder.AssignShopMaterials(cover);
        cover.transform.SetPositionAndRotation(good.position,good.rotation);cover.SetActive(true);good.gameObject.SetActive(false);
        Station(p,"ScrapBin",ShopLayout.ScrapBinPos,0,V(.83f,.84f,.68f));
        Station(p,"PartsCabinet",V(-6.3f,0,4.80f),160,V(1.18f,2.10f,.66f),"West stock cabinet");
        Station(p,"PartsCabinet",V(5.85f,0,5.35f),180,V(1.18f,2.10f,.66f));
        Station(p,"PartsRack",V(6.70f,0,2.48f),-90,V(1.19f,1.60f,.51f));
        var term=Group(desk,"Ticket",false);term.localPosition=V(0,1.43f,.16f);term.localEulerAngles=V(0,180,0);
        Text(term,"Work order",Vector3.zero,0,WorkOrderText,.30f,V(.62f,.32f,0),Color.white);
    }

    static void Text(Transform p,string name,Vector3 pos,float yaw,string content,float size,Vector3 rect,Color color)
    {
        var t=Group(p,name,false);
        t.localPosition=pos;t.localRotation=Quaternion.Euler(0,yaw,0);
        var label=t.gameObject.AddComponent<TextMeshPro>();
        label.font=TMP_Settings.defaultFontAsset;
        label.text=content;label.fontSize=size;label.alignment=TextAlignmentOptions.Center;
        label.enableWordWrapping=false;label.color=color;
        label.rectTransform.sizeDelta=new Vector2(rect.x,rect.y);
    }

    static void Plate(Transform p,string name,Vector3 pos,float yaw,string content,float width,float height)
    {
        var plate=Group(p,name,false);plate.localPosition=pos;plate.localEulerAngles=V(0,yaw,0);
        Box(plate,"Backing",Vector3.zero,V(width,height,.035f),Finish("Sign enamel","28363D",.22f,.32f));
        Text(plate,"Lettering",V(0,0,-.022f),0,content,height*4.25f,V(width,height,0),Color.white);
    }

    static void Signs(Transform p)
    {
        Plate(p,"Storefront",V(0,3.87f,-6.30f),0,"car shop",3.1f,.49f);
        Plate(p,"Bay board",V(0,2.87f,5.92f),0,"01    /    SERVICE BAY",2.65f,.40f);
        Plate(p,"Tool board header",ShopLayout.WorkbenchPos+V(-.40f,2.22f,0),-65,"TOOLS",1.28f,.30f);
        Plate(p,"Engine bay label",V(6.54f,1.70f,2.48f),90,"BAY 01    /    ENGINE",1.16f,.21f);
        Plate(p,"Scrap label",ShopLayout.ScrapBinPos+V(0,.57f,-.35f),0,"USED PARTS",.63f,.17f);
    }

    static Transform Zone(Transform p,string name,Vector3 at)
    {
        var zone=Group(p,name,false);
        zone.localPosition=at;
        return zone;
    }

    static void Mount(Transform p,string name,Vector3 local,Vector3 size)
    {
        var mount=Group(p,name,false);mount.localPosition=local;
        var c=mount.GetComponent<BoxCollider>()??mount.gameObject.AddComponent<BoxCollider>();
        c.size=size;c.isTrigger=true;
    }

    static void ConfigureCarMount(Transform bay)
    {
        var vehicle = AssetDatabase.LoadAssetAtPath<GameObject>(ServiceVehicleBuilder.PrefabPath);
        var chassis = vehicle.GetComponent<BoxCollider>();
        float height = chassis.center.y + chassis.size.y * .5f;
        var mount = Group(bay, "Mount_Car", false);
        mount.localPosition = Vector3.up * ShopLayout.LiftedCarHeight;
        var trigger = mount.GetComponent<BoxCollider>() ?? mount.gameObject.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(chassis.size.x, height, chassis.size.z);
        // The service vehicle faces the opposite direction to the bay zone.
        trigger.center = new Vector3(-chassis.center.x, height * .5f, -chassis.center.z);
    }

    static void Zones(Transform p)
    {
        var bay=Zone(p,"Zone_Bay",ShopLayout.CarBayPos);
        ConfigureCarMount(bay);
        Mount(bay,"Mount_Lift",Vector3.zero,V(2.96f,.25f,4.75f));
        var tools=Zone(p,"Zone_ToolWall",ShopLayout.WorkbenchPos);
        Mount(tools,"Mount_Workbench",V(0,.92f,0),V(.85f,.1f,2.8f));
        Mount(tools,"Mount_ToolWall",V(-.37f,1.59f,0),V(.07f,1.1f,2.8f));
        Mount(tools,"Mount_Wrench",V(.12f,.94f,-.24f),V(.20f,.1f,.25f));
        Mount(tools,"Mount_Part",V(.10f,.94f,.82f),V(.50f,.1f,.65f));
        Mount(Zone(p,"Zone_Engine",ShopLayout.EngineStandPos),"Mount_EngineStand",V(0,.98f,0),V(.9f,.12f,1.1f));
        Mount(Zone(p,"Zone_Computer",ShopLayout.ComputerDeskPos),"Mount_Computer",V(0,1.03f,0),V(1.5f,.1f,.8f));
        Mount(Zone(p,"Zone_Scrap",ShopLayout.ScrapBinPos),"Mount_Scrap",V(0,.49f,0),V(.69f,.55f,.53f));
        Mount(Zone(p,"Zone_Utility",ShopLayout.ScrapBinPos+V(1.4f,0,0)),"Mount_Shelf",V(0,1,0),V(.7f,1,.6f));
    }
}


