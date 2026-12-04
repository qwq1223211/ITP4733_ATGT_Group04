using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CarRepair
{
    /// <summary>A station-mounted service display. An explicitly opened clipboard stays where it was opened.</summary>
    public sealed class WorkshopBoard : MonoBehaviour
    {
        static readonly Color Frame = new Color32(19,33,37,255), Plate = new Color32(33,51,55,255),
            Inset = new Color32(24,40,43,255), Teal = new Color32(96,221,194,255), Amber = new Color32(255,191,105,255),
            White = new Color32(235,245,242,255), Muted = new Color32(169,194,192,255);
        WorkshopShift shift;
        WorkshopDock dock;
        public Transform TravelKey => dock?.PrimaryKey;
        Transform root, controllerGuide;
        bool innerControls;
        Scene menuScene;
        Camera menuCamera;
        int cameraMask;
        CameraClearFlags cameraClear;
        Color cameraBackground;
        internal bool MenuVisible => menuCamera;
        public Transform Display => root;
        TextMeshPro header,title,body,evidence,foot;
        TextMeshPro[] buttonText = new TextMeshPro[10];
        GameObject[] buttons = new GameObject[10], lamps = new GameObject[3];
        readonly Action[] actions = new Action[10];
        readonly string[] keyNames = new string[10];
        GameObject screen;
        Material videoMaterial;
        int count;

        public void Initialize(WorkshopShift owner)
        {
            shift = owner;
            dock=new WorkshopDock(owner);
            root = WorkshopProps.Node(transform,"Workshop display",Vector3.zero).transform;
            Strip(root,"Rubber bumper",0,0,.072f,.69f,.59f,Frame,.019f);
            Strip(root,"Enamel face",0,0,.060f,.675f,.575f,Plate,.016f);
            Strip(root,"Instrument inset",0,.045f,.048f,.626f,.329f,Inset);
            Strip(root,"Work order stripe",-.312f,.231f,.048f,.009f,.071f,Teal);
            for (int i=0; i<3; i++) lamps[i] = Strip(root,"Job indicator "+(i+1),.191f+i*.037f,.253f,.046f,.026f,.007f,Muted);
            header = Type(root,"Order identifier",-.292f,.250f,.44f,.029f,.020f,Teal);
            title = Type(root,"Order title",-.292f,.206f,.59f,.054f,.035f,White);
            body = Type(root,"Current operation",-.291f,.084f,.439f,.169f,.029f,White);
            evidence = Type(root,"Test evidence",-.291f,-.062f,.58f,.096f,.023f,Amber);
            foot = Type(root,"Station name",-.291f,-.262f,.59f,.027f,.017f,Muted);
            controllerGuide=WorkshopProps.Node(root,"Controller guide pocket",new Vector3(.211f,.085f,.013f)).transform;
            for (int i=0; i<buttons.Length;i++)
            {
                var key=WorkshopProps.Box(root,"Display key "+i,Vector3.zero,new Vector3(.28f,.046f,.022f),Frame);
                buttons[i]=key;
                WorkshopProps.Button(key,null);
                var label=Type(root,"Key legend",0,0,.27f,.041f,.022f,White);
                label.alignment=TextAlignmentOptions.Center;
                label.rectTransform.pivot=new Vector2(.5f,.5f);
                buttonText[i]=label;
            }
            screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
            screen.name="Inspection monitor glass";
            screen.transform.SetParent(root,false);
            screen.transform.localPosition=new Vector3(0,.088f,.019f);
            screen.transform.localScale=new Vector3(.354f,.214f,1);
            Destroy(screen.GetComponent<Collider>());
            videoMaterial=new Material(Resources.Load<Material>("WorkshopDisplayInk"));
            screen.GetComponent<Renderer>().sharedMaterial=videoMaterial;
            screen.SetActive(false);
            WorkshopMenuStyle.MarkLayer(root);
            BindPanelKeys();
        }

        void BindPanelKeys()
        {
            for(int i=0;i<buttons.Length;i++)
            {
                int slot=i;
                var key=buttons[i];
                key.GetComponent<WorkshopPushButton>().Pressed=()=> { if(key.activeInHierarchy) actions[slot]?.Invoke(); };
            }
        }

        void OnEnable()
        {
            WorkshopLocale.Changed+=Refresh;
            // Unity restores scene references on script reload. Managed button callbacks need rebinding.
            if (!root || dock==null) return;
            dock.BindControls();
            BindPanelKeys();
            Refresh();
        }

        void OnDisable() => WorkshopLocale.Changed-=Refresh;

        static GameObject Strip(Transform parent,string name,float x,float y,float z,float w,float h,Color color,float depth=.006f)
        {
            var go=WorkshopProps.Box(parent,name,new Vector3(x,y,z),new Vector3(w,h,depth),color);
            var col=go.GetComponent<Collider>();
            if (col) { col.enabled=false; Destroy(col); }
            WorkshopMenuStyle.Paint(go,color);
            return go;
        }

        static TextMeshPro Type(Transform parent,string name,float x,float y,float width,float height,float size,Color color)
        {
            var item=WorkshopProps.Node(parent,name,new Vector3(x,y,.028f));
            var t=item.AddComponent<TextMeshPro>();
            t.rectTransform.pivot=new Vector2(0,.5f);
            t.rectTransform.sizeDelta=new Vector2(width,height);
            t.fontSize=size*10f;
            t.fontSizeMax=t.fontSize;
            t.fontSizeMin=t.fontSize*.73f;
            t.enableAutoSizing=true;
            t.enableWordWrapping=true;
            t.alignment=TextAlignmentOptions.MidlineLeft;
            t.color=color;
            t.raycastTarget=false;
            t.richText=false;
            WorkshopLocale.Apply(t);
            return t;
        }

        public void SetFeed(Texture feed) { if(videoMaterial) videoMaterial.mainTexture=feed; }
        public Vector3 ViewerPosition { get; private set; }
        public bool Owns(Transform item) => root && (item.IsChildOf(root) || dock.Owns(item));
        public void PositionForView(Vector3 landing, Vector3 facing, bool overlay,bool entering)
        {
            if (!root || (overlay && !entering)) return;
            dock.Park(landing,facing);
            var head=Camera.main ? Camera.main.transform : null;
            Vector3 f=overlay && head ? Vector3.ProjectOnPlane(head.forward,Vector3.up) : facing;
            if(f.sqrMagnitude<.001f) f=facing;
            f.Normalize();
            var right=Vector3.Cross(Vector3.up,f);
            float height=head ? Mathf.Clamp(head.position.y-landing.y, .98f,1.9f) : 1.5f;
            Vector3 eye=(overlay && head) ? head.position : landing+Vector3.up*height;
            Vector3 position=eye+f*.46f+right*.60f-Vector3.up*.15f;
            if (shift.Station==ServiceStation.Wheel) position=eye+f*.20f+right*.59f-Vector3.up*.04f;
            if (shift.Station==ServiceStation.Cabin) position=eye+f*.12f-right*.62f-Vector3.up*.05f;
            if (shift.Station==ServiceStation.Hood && !overlay)
            {
                var latch=shift.Sedan.GetComponentInChildren<HoodLatch>(true);
                Vector3 nose=latch ? Vector3.ProjectOnPlane(latch.transform.position-shift.Bay.position,Vector3.up).normalized : Vector3.back;
                if(Mathf.Abs(Vector3.Dot(nose,f))<.65f) position=eye - f*.24f + nose*.60f + Vector3.up*.06f;
                else position=eye+f*.22f+right*.62f;
            }
            if (overlay || shift.View==WorkshopShift.Page.Receipt) position=eye+f*.70f-Vector3.up*.015f;
            ViewerPosition=eye;
            root.SetPositionAndRotation(position,Quaternion.LookRotation(position-eye,Vector3.up));
        }

        void Panel(string small,string heading,string instruction,string result="")
        {
            header.text=WorkshopMenuText.Display(small);
            title.text=WorkshopMenuText.Display(heading);
            body.text=WorkshopMenuText.Display(instruction);
            evidence.text=WorkshopMenuText.Display(result);
        }
        void Key(string name,Action action,string display=null)
        {
            int i=count++;
            if (i>=buttons.Length) throw new InvalidOperationException("Display key capacity exceeded.");
            actions[i]=action;
            keyNames[i]=name;
            buttonText[i].text=display??WorkshopMenuText.Display(name);
        }
        string StationName(ServiceStation where)
        {
            switch(where)
            {
                case ServiceStation.Hood: return "Engine bay";
                case ServiceStation.Cabin: return "Passenger door";
                case ServiceStation.Bench: return "Workbench";
                case ServiceStation.Wheel: return "Rear wheel";
                case ServiceStation.Lift: return "Lift controls";
                default: return "Service desk";
            }
        }
        void Route(ServiceStation station,string name=null) => Key(name??StationName(station),()=>shift.GoTo(station));
        void PageKey(string name,WorkshopShift.Page page) => Key(name,()=>shift.Open(page));

        public void Refresh()
        {
            count=0;
            evidence.color=Amber;
            var page=shift.View;
            var run=shift.Run;
            int job=run.Job>=0 ? run.Job : shift.LastJob;
            bool folded=page==WorkshopShift.Page.Work;
            root.gameObject.SetActive(!folded);
            dock.Refresh(folded);
            ShowMenuView(!folded && page!=WorkshopShift.Page.Inspect);
            if(folded) { shift.Player.HideControllerGuide(); return; }
            bool inspecting=page==WorkshopShift.Page.Inspect;
            bool controls=page==WorkshopShift.Page.Controls;
            if(controls) shift.Player.ShowControllerGuide(controllerGuide,innerControls);
            else shift.Player.HideControllerGuide();
            body.rectTransform.sizeDelta=new Vector2(controls ? .430f : .58f,.169f);
            body.gameObject.SetActive(!inspecting);
            screen.SetActive(inspecting);
            if(inspecting) videoMaterial.mainTexture=shift.Inspection.Feed;
            for(int i=0;i<lamps.Length;i++) lamps[i].GetComponent<Renderer>().sharedMaterial=
                WorkshopMenuStyle.Ink(run.HasDelivered(i)?Teal:i==job?Amber:Inset);
            foot.text=WorkshopMenuText.Display(StationName(shift.Station)).ToUpperInvariant()+"   /   "+
                WorkshopMenuText.Display(shift.Paused?"PAUSED":"Y / B   STATIONS");
            if(page==WorkshopShift.Page.Stations)
            {
                Panel("WORKSHOP","Stations","Choose where to stand.");
                foreach(ServiceStation where in Enum.GetValues(typeof(ServiceStation)))
                    if(shift.Available(where) && where!=shift.Station && (!shift.ActiveJob || shift.ActiveJob.TravelIssue(where)==null)) Route(where);
                if(shift.ActiveJob)
                {
                    Key("Show me",shift.ShowHint);
                    PageKey("Inspect part",WorkshopShift.Page.Inspect);
                }
                PageKey("Position",WorkshopShift.Page.Position);
                PageKey("Controls",WorkshopShift.Page.Controls);
                PageKey("Settings",WorkshopShift.Page.Settings);
                Key("Back",shift.Back);
            }
            else if(page==WorkshopShift.Page.Position)
            {
                Panel("WORKSHOP","Working position","Choose a comfortable place to reach the workpiece.");
                Key("Face work area",shift.Recenter);
                if(shift.ActiveJob && !(shift.ActiveJob is FirstSedanJob)) Key("Cart side",shift.ApproachCart);
                if(shift.Station==ServiceStation.Hood && !(shift.ActiveJob is FirstSedanJob)) Key("Other fender",shift.OtherFender);
                PageKey("Back",WorkshopShift.Page.Stations);
            }
            else if(page==WorkshopShift.Page.Controls)
            {
                Panel("FIELD GUIDE  /  QUEST TOUCH","Controls","Side grip   Hold or release a part or tool.\nIndex trigger   Confirm the control you point at.\nX / A   Show the next hint.    Y / B   Stations.\nLeft Menu   Pause and resume.",shift.ActiveJob is FirstSedanJob ? "Left stick walks. Right stick turns. Reach or point with either hand at the open engine bay." : "Desk only   Right stick turns 30 degrees. Stick clicks are unused. Meta opens the system menu.");
                Key(innerControls?"Front face":"Inner face",()=>{innerControls=!innerControls;Refresh();});
                Key("Back",shift.Back);
            }
            else if(page==WorkshopShift.Page.Settings)
            {
                Panel("WORKSHOP  /  FIT","Tools and comfort",shift.ActiveJob is FirstSedanJob ? "Slide the ratchet into either pocket, or release it back to its tray." : "Mirror the pockets, move them forward or raise the belt until both tools are within reach.",shift.Notice);
                var player=shift.Player;
                Key(player.LeftHanded?"Left-handed":"Right-handed",()=>{ player.LeftHanded=!player.LeftHanded; Refresh(); });
                Key(player.BeltFront?"Front pockets":"Hip pockets",()=>{ player.BeltFront=!player.BeltFront; Refresh(); });
                Key("Belt height  "+Mathf.RoundToInt(player.BeltHeight*100)+" cm",()=>{ player.BeltHeight=player.BeltHeight>=.23f ? 0 : player.BeltHeight+.12f; Refresh(); });
                Key(player.ToggleGrab?"Grip toggle":"Grip hold",()=>{ player.ToggleGrab=!player.ToggleGrab; Refresh(); });
                Key(shift.Tips?"Skip tips":"Enable tips",shift.ToggleTips);
                if(shift.Inspection.ExtraDisplay) Key(shift.Inspection.Spectating?"Spectator off":"Spectator on",()=>{shift.Inspection.ToggleSpectator();Refresh();});
                Key(player.Haptics?"Haptics on":"Haptics off",()=>{player.Haptics=!player.Haptics;Refresh();});
                Key("Recall tools",()=>{player.RecallTools();shift.Inform(shift.ActiveJob is FirstSedanJob ? "Ratchet recalled." : "Unheld tools returned to the belt.");});
                Key("Back",shift.Back);
            }
            else if(page==WorkshopShift.Page.Pause)
            {
                Panel("WORKSHOP  /  SHIFT","Paused","Point and squeeze the index trigger. Press Menu again to resume.");
                Key("Resume",()=>{if(shift.Paused)shift.TogglePause();else shift.Back();});
                PageKey("Controls",WorkshopShift.Page.Controls);
                PageKey("Settings",WorkshopShift.Page.Settings);
                if(shift.ActiveJob) PageKey("Restart job",WorkshopShift.Page.RestartJob);
                PageKey("Restart shift",WorkshopShift.Page.RestartShift);
                if(!shift.ActiveJob) PageKey("Vehicles",WorkshopShift.Page.Tickets);
                Key("English",()=>WorkshopLocale.SetChinese(false),"English");
                Key("Chinese",()=>WorkshopLocale.SetChinese(true),"简体中文");
            }
            else if(page==WorkshopShift.Page.RestartJob || page==WorkshopShift.Page.RestartShift)
            {
                bool all=page==WorkshopShift.Page.RestartShift;
                Panel("CONFIRM RESET",all?"Restart this shift?":"Restart this job?",all?"Clear all handovers and begin again at the closed hood.":"Return this vehicle to its opening condition. Completed vehicles are kept.");
                Key("Keep working",shift.Back);
                if(all) Key("Restart shift",shift.RestartShift); else Key("Restart job",()=>shift.BeginJob(job,job==0 && !run.HasDelivered(0)));
            }
            else if(page==WorkshopShift.Page.Inspect)
            {
                Panel("BENCH OPTICS  /  LIVE","Inspect workpiece","","Rotate the view to check the fit.");
                Key("Oblique",()=>shift.Inspection.SetAngle(0));
                Key("Top",()=>shift.Inspection.SetAngle(1));
                Key("Side",()=>shift.Inspection.SetAngle(2));
                Key("Close",shift.Back);
            }
            else if(page==WorkshopShift.Page.Receipt)
            {
                Panel(WorkshopShift.Vehicles[job],run.ShiftComplete?"Shift complete":"Vehicle handed over",shift.Receipts[job],
                    run.ShiftComplete?"All three vehicles passed their installed checks.":"Choose another vehicle or try this repair again.");
                Key("Repair again (A)",shift.ReplayReceipt);
                if(job<2) Key("Next vehicle",()=>shift.BeginJob(job+1));
                if(run.ShiftComplete) Key("Returning sedan",()=>shift.BeginJob(3));
                if(!shift.ActiveJob) PageKey("Vehicles",WorkshopShift.Page.Tickets);
                PageKey("Restart shift",WorkshopShift.Page.RestartShift);
            }
            else if(page==WorkshopShift.Page.Tickets)
            {
                Panel("GARAGE","Vehicles","Choose a vehicle to repair.");
                for(int i=0;i<4;i++)
                {
                    int vehicle=i;
                    if(!shift.ActiveJob && run.CanBegin(i)) Key(WorkshopShift.Vehicles[i],()=>shift.BeginJob(vehicle));
                }
                Key("Back",shift.Back);
            }
            if(!string.IsNullOrEmpty(shift.Notice)) evidence.text=WorkshopMenuText.Display(shift.Notice);
            for(int i=0;i<buttons.Length;i++)
            {
                bool on=i<count;
                if(on) buttons[i].name=keyNames[i];
                buttons[i].SetActive(on); buttonText[i].gameObject.SetActive(on);
                if(!on) { actions[i]=null; continue; }
                float y=-.146f-(i/2)*.058f;
                if(count>4) y+=.095f;
                if(count>8) y=-.019f-(i/2)*.050f;
                float x=(i%2==0?-.151f:.151f);
                buttons[i].transform.localPosition=new Vector3(x,y,.024f);
                bool languageSelected=keyNames[i]=="Chinese" && WorkshopLocale.Chinese ||
                    keyNames[i]=="English" && !WorkshopLocale.Chinese;
                WorkshopMenuStyle.Paint(buttons[i],i==0 || languageSelected ? new Color32(32,85,82,255):Frame);
                buttonText[i].transform.localPosition=new Vector3(x,y,.010f);
            }
            // Long menus reserve the lower half for keys.
            if(count>4)
            {
                body.rectTransform.localPosition=new Vector3(-.291f,.13f,.028f);
                body.rectTransform.sizeDelta=new Vector2(.58f,.091f);
                evidence.rectTransform.localPosition=new Vector3(-.291f,.060f,.028f);
                evidence.rectTransform.sizeDelta=new Vector2(.58f,.040f);
            }
            else
            {
                body.rectTransform.localPosition=new Vector3(-.291f,.084f,.028f);
                evidence.rectTransform.localPosition=new Vector3(-.291f,-.062f,.028f);
                evidence.rectTransform.sizeDelta=new Vector2(.58f,.096f);
            }
        }
        void ShowMenuView(bool show)
        {
            if(show==MenuVisible) return;
            var workshop=gameObject.scene;
            if(show)
            {
                var camera=shift.Player.Head.GetComponent<Camera>();
                if(!camera) return;
                menuCamera=camera;
                cameraMask=camera.cullingMask;
                cameraClear=camera.clearFlags;
                cameraBackground=camera.backgroundColor;
                // An additive scene leaves the workpiece, hands and ticket exactly as they were.
                if(!menuScene.IsValid()) menuScene=SceneManager.CreateScene("Pause Menu");
                root.SetParent(null,true);
                SceneManager.MoveGameObjectToScene(root.gameObject,menuScene);
                SceneManager.SetActiveScene(menuScene);
                camera.cullingMask=WorkshopMenuStyle.Mask;
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=WorkshopMenuStyle.Background;
            }
            else
            {
                menuCamera.cullingMask=cameraMask;
                menuCamera.clearFlags=cameraClear;
                menuCamera.backgroundColor=cameraBackground;
                menuCamera=null;
                if(menuScene.IsValid() && SceneManager.GetActiveScene()==menuScene && workshop.isLoaded)
                    SceneManager.SetActiveScene(workshop);
                if(root && workshop.isLoaded)
                {
                    SceneManager.MoveGameObjectToScene(root.gameObject,workshop);
                    root.SetParent(transform,true);
                }
            }
        }

        void OnDestroy()
        {
            if(menuCamera)
            {
                menuCamera.cullingMask=cameraMask;
                menuCamera.clearFlags=cameraClear;
                menuCamera.backgroundColor=cameraBackground;
            }
            if(menuScene.IsValid() && menuScene.isLoaded && SceneManager.sceneCount>1)
                SceneManager.UnloadSceneAsync(menuScene);
            if(videoMaterial) Destroy(videoMaterial);
        }
    }
}
