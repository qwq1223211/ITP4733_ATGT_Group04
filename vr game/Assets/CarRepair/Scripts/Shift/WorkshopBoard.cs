using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;
using static CarRepair.WorkshopMenuStyle;

namespace CarRepair
{
    /// <summary>A station-mounted service display. An explicitly opened clipboard stays where it was opened.</summary>
    public sealed class WorkshopBoard : MonoBehaviour
    {
        WorkshopShift shift;
        WorkshopDock dock;
        public Transform TravelKey => dock?.PrimaryKey;
        Transform root, controllerGuide;
        bool innerControls;
        Scene menuScene;
        Camera baseCamera, overlayCamera;
        int cameraMask;
        internal bool MenuVisible => baseCamera;
        public Transform Display => root;
        TextMeshPro header,title,body,evidence,foot;
        TextMeshPro[] buttonText = new TextMeshPro[10];
        GameObject[] buttons = new GameObject[10], lamps = new GameObject[3], selectionMarks = new GameObject[10];
        readonly Action[] actions = new Action[10];
        readonly string[] keyNames = new string[10];
        GameObject screen, instrumentInset, resetRule;
        TextMeshPro resetCaption;
        Material videoMaterial;
        WorkshopGuideVideo guide;
        bool guideStarted;
        int count;

        public void Initialize(WorkshopShift owner)
        {
            shift = owner;
            dock=new WorkshopDock(owner);
            root = WorkshopProps.Node(transform,"Workshop display",Vector3.zero).transform;
            Strip(root,"Rubber bumper",0,0,.072f,.69f,.59f,Charcoal,.019f);
            Strip(root,"Enamel face",0,0,.060f,.675f,.575f,Rim,.016f);
            instrumentInset=Strip(root,"Instrument inset",0,.045f,.048f,.626f,.329f,Inset);
            Strip(root,"Work order stripe",-.312f,.231f,.048f,.009f,.071f,Amber);
            for (int i=0; i<3; i++) lamps[i] = Strip(root,"Job indicator "+(i+1),.191f+i*.037f,.253f,.046f,.026f,.007f,Muted);
            resetRule=Strip(root,"Reset divider",0,-.100f,.043f,.581f,.0016f,Muted);
            resetCaption=Type(root,"Reset section",-.290f,-.129f,.58f,.030f,.017f,Muted);
            resetRule.SetActive(false);
            resetCaption.gameObject.SetActive(false);
            header = Type(root,"Order identifier",-.292f,.250f,.44f,.029f,.020f,Amber);
            title = Type(root,"Order title",-.292f,.206f,.59f,.054f,.035f,Paper);
            body = Type(root,"Current operation",-.291f,.084f,.439f,.169f,.029f,Paper);
            evidence = Type(root,"Test evidence",-.291f,-.062f,.58f,.096f,.023f,Amber);
            foot = Type(root,"Station name",-.291f,-.262f,.59f,.027f,.017f,Muted);
            controllerGuide=WorkshopProps.Node(root,"Controller guide pocket",new Vector3(.211f,.085f,.013f)).transform;
            for (int i=0; i<buttons.Length;i++)
            {
                var key=WorkshopProps.Box(root,"Display key "+i,Vector3.zero,new Vector3(.28f,.046f,.022f),Charcoal);
                buttons[i]=key;
                WorkshopProps.Button(key,null);
                var label=Type(root,"Key legend",0,0,.27f,.041f,.022f,Paper);
                label.alignment=TextAlignmentOptions.Center;
                label.enableWordWrapping=false;
                label.overflowMode=TextOverflowModes.Truncate;
                selectionMarks[i]=Strip(root,"Current language",0,0,.012f,.009f,.009f,Down,.002f);
                selectionMarks[i].SetActive(false);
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

        void OnDisable()
        {
            WorkshopLocale.Changed-=Refresh;
            dock?.StopStationsRenderGuard();
        }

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

        public WorkshopGuideVideo Guide
        {
            get
            {
                if(!guide) { guide=gameObject.AddComponent<WorkshopGuideVideo>(); guide.Initialize(); }
                return guide;
            }
        }

        void Update()
        {
            if(shift && guide && shift.GuideOpen && guide.TakeCaptionChange()) Refresh();
        }
        public Vector3 ViewerPosition { get; private set; }
        public bool Owns(Transform item) => root && (item.IsChildOf(root) || dock.Owns(item));
        public void PositionForView(Vector3 landing, Vector3 facing, bool overlay,bool entering)
        {
            if (!root || (overlay && !entering)) return;
            dock.Park(landing,facing);
            var camera=shift.Player.Head.GetComponent<Camera>();
            var head=camera.transform;
            if(overlay || shift.View==WorkshopShift.Page.Receipt)
            {
                Vector3 flat=Vector3.ProjectOnPlane(head.forward,Vector3.up);
                if(flat.sqrMagnitude<.001f) flat=Vector3.Cross(head.right,Vector3.up);
                flat.Normalize();
                float halfHeight=Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
                float distance=Mathf.Max(.82f,.295f/(halfHeight*.64f),.345f/(halfHeight*camera.aspect*.70f));
                ViewerPosition=head.position;
                var across=Vector3.Cross(Vector3.up,flat);
                bool steep=Vector3.Dot(head.forward,flat)<.88f;
                var normal=steep ? head.forward : flat;
                var up=Vector3.Cross(normal,across);
                var reach=steep ? head.forward :
                    head.forward/Vector3.Dot(head.forward,flat);
                root.SetPositionAndRotation(head.position+distance*reach,Quaternion.LookRotation(normal,up));
                Physics.SyncTransforms();
                return;
            }
            var right=Vector3.Cross(Vector3.up,facing);
            var eye=landing+Vector3.up*Mathf.Clamp(head.position.y-landing.y,.98f,1.9f);
            Vector3 position=eye+facing*.46f+right*.60f-Vector3.up*.15f;
            if (shift.Station==ServiceStation.Wheel) position=eye+facing*.20f+right*.59f-Vector3.up*.04f;
            if (shift.Station==ServiceStation.Cabin) position=eye+facing*.12f-right*.62f-Vector3.up*.05f;
            if (shift.Station==ServiceStation.Hood)
            {
                var latch=shift.Sedan.GetComponentInChildren<HoodLatch>(true);
                Vector3 nose=latch ? Vector3.ProjectOnPlane(latch.transform.position-shift.Bay.position,Vector3.up).normalized : Vector3.back;
                if(Mathf.Abs(Vector3.Dot(nose,facing))<.65f) position=eye-facing*.24f+nose*.60f+Vector3.up*.06f;
                else position=eye+facing*.22f+right*.62f;
            }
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
            if(page!=WorkshopShift.Page.Guide && guideStarted) { guideStarted=false; if(guide) guide.Stop(); }
            var run=shift.Run;
            int job=run.Job>=0 ? run.Job : shift.LastJob;
            bool folded=page==WorkshopShift.Page.Work;
            root.gameObject.SetActive(!folded);
            dock.Refresh(folded);
            ShowMenuView(!folded && page!=WorkshopShift.Page.Inspect);
            if(folded) { shift.Player.HideControllerGuide(); return; }
            bool inspecting=page==WorkshopShift.Page.Inspect;
            bool guiding=page==WorkshopShift.Page.Guide;
            if(guiding && !guideStarted) { guideStarted=true; Guide.Play(); }
            bool controls=page==WorkshopShift.Page.Controls;
            bool pause=page==WorkshopShift.Page.Pause;
            bool confirm=page==WorkshopShift.Page.ExitToMenu || page==WorkshopShift.Page.RestartJob ||
                page==WorkshopShift.Page.RestartShift;
            instrumentInset.SetActive(!pause && !confirm);
            resetRule.SetActive(pause);
            resetCaption.gameObject.SetActive(pause);
            if(pause) resetCaption.text=WorkshopLocale.Tr("RESET PROGRESS","重置进度");
            if(controls) shift.Player.ShowControllerGuide(controllerGuide,innerControls);
            else shift.Player.HideControllerGuide();
            body.rectTransform.sizeDelta=new Vector2(controls ? .430f : .58f,.169f);
            body.gameObject.SetActive(!inspecting && !guiding);
            screen.SetActive(inspecting || guiding);
            screen.transform.localPosition=new Vector3(0,guiding ? .095f : .088f,.019f);
            screen.transform.localScale=guiding ? new Vector3(.38f,.2138f,1) : new Vector3(.354f,.214f,1);
            foot.gameObject.SetActive(!shift.Paused);
            if(inspecting) videoMaterial.mainTexture=shift.Inspection.Feed;
            if(guiding) videoMaterial.mainTexture=guide.Feed;
            for(int i=0;i<lamps.Length;i++)
            {
                lamps[i].SetActive(!shift.Paused);
                if(!shift.Paused) lamps[i].GetComponent<Renderer>().sharedMaterial=
                    WorkshopMenuStyle.Ink(run.HasDelivered(i)?Paper:i==job?Amber:Inset);
            }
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
                    if(shift.ActiveJob is FirstSedanJob && Guide.Available) PageKey("Watch guide",WorkshopShift.Page.Guide);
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
                Key(WorkshopAtmosphere.SoundEnabled?"Shop sound on":"Shop sound off",()=>{WorkshopAtmosphere.SoundEnabled=!WorkshopAtmosphere.SoundEnabled;Refresh();});
                Key("Recall tools",()=>{player.RecallTools();shift.Inform(shift.ActiveJob is FirstSedanJob ? "Ratchet recalled." : "Unheld tools returned to the belt.");});
                Key("Back",shift.Back);
            }
            else if(page==WorkshopShift.Page.Pause)
            {
                Panel("BAY 01","Paused","Aim and trigger. Menu to resume.");
                Key("Resume",()=>{if(shift.Paused)shift.TogglePause();else shift.Back();});
                PageKey("Controls",WorkshopShift.Page.Controls);
                Key("English",()=>WorkshopLocale.SetChinese(false),"English");
                Key("Chinese",()=>WorkshopLocale.SetChinese(true),"简体中文");
                PageKey("Settings",WorkshopShift.Page.Settings);
                PageKey("Main menu",WorkshopShift.Page.ExitToMenu);
                if(shift.ActiveJob) PageKey("Restart job",WorkshopShift.Page.RestartJob);
                else PageKey("Vehicles",WorkshopShift.Page.Tickets);
                PageKey("Restart shift",WorkshopShift.Page.RestartShift);
            }
            else if(page==WorkshopShift.Page.ExitToMenu)
            {
                Panel("BAY 01","Return to main menu?","Leaving will discard this shift's progress.");
                Key("Keep working",shift.Back);
                Key("Leave workshop",shift.ExitToMenu);
            }
            else if(page==WorkshopShift.Page.RestartJob || page==WorkshopShift.Page.RestartShift)
            {
                bool all=page==WorkshopShift.Page.RestartShift;
                Panel("CONFIRM RESET",all?"Restart this shift?":"Restart this job?",all?"Lose current repairs and all handovers. Start at the first vehicle.":"Lose repairs on this vehicle. Previous handovers stay.");
                Key("Keep working",shift.Back);
                if(all) Key("Restart shift",shift.RestartShift); else Key("Restart job",()=>shift.BeginJob(job,job==0 && !run.HasDelivered(0)));
            }
            else if(page==WorkshopShift.Page.Guide)
            {
                Panel("FIELD GUIDE  /  VIDEO","Air filter","",guide.PeekCaption);
                Key("Replay",guide.Restart);
                Key("Close",shift.Back);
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
                Panel(run.Balance>0?$"GARAGE   /   ${run.Balance}":"GARAGE","Vehicles","Choose a vehicle to repair.");
                for(int i=0;i<4;i++)
                {
                    int vehicle=i;
                    if(!shift.ActiveJob && run.CanBegin(i))
                        Key(WorkshopShift.Vehicles[i],()=>shift.BeginJob(vehicle),
                            WorkshopMenuText.Display(WorkshopShift.Vehicles[i])+$"  (${ShiftRun.BasePayouts[i]})");
                }
                Key("Back",shift.Back);
            }
            if(!string.IsNullOrEmpty(shift.Notice)) evidence.text=WorkshopMenuText.Display(shift.Notice);
            for(int i=0;i<buttons.Length;i++)
            {
                bool on=i<count;
                var key=buttons[i].GetComponent<WorkshopPushButton>();
                if(on && buttons[i].name!=keyNames[i]) key.ClearPointerState();
                if(on) buttons[i].name=keyNames[i];
                buttons[i].SetActive(on); buttonText[i].gameObject.SetActive(on);
                if(!on) { actions[i]=null; selectionMarks[i].SetActive(false); continue; }
                float y=-.146f-(i/2)*.058f;
                if(count>4) y+=.095f;
                if(count>8) y=-.019f-(i/2)*.050f;
                if(pause) y=i>=6 ? -.184f : .066f-(i/2)*.056f;
                if(confirm) y=-.077f;
                float x=(i%2==0?-.151f:.151f);
                buttons[i].transform.localPosition=new Vector3(x,y,.024f);
                bool chinese=keyNames[i]=="Chinese";
                bool languageSelected=chinese && WorkshopLocale.Chinese ||
                    keyNames[i]=="English" && !WorkshopLocale.Chinese;
                var font=chinese && WorkshopLocale.ChineseFont ?
                    WorkshopLocale.ChineseFont : TMP_Settings.defaultFontAsset;
                if(buttonText[i].font!=font) buttonText[i].font=font;
                selectionMarks[i].transform.localPosition=new Vector3(x+.118f,y,.011f);
                bool primary=!confirm && i==0;
                bool quiet=pause && keyNames[i].StartsWith("Restart",StringComparison.Ordinal) || confirm && i>0;
                key.Style(buttonText[i],selectionMarks[i],primary,languageSelected,quiet);
                buttonText[i].transform.localPosition=new Vector3(x,y,.010f);
            }
            // Long menus reserve the lower half for keys.
            if(pause || confirm)
            {
                body.rectTransform.localPosition=new Vector3(-.291f,pause?.133f:.102f,.028f);
                body.rectTransform.sizeDelta=new Vector2(.58f,pause?.055f:.137f);
                evidence.rectTransform.localPosition=new Vector3(-.291f,-.125f,.028f);
                evidence.rectTransform.sizeDelta=new Vector2(.58f,.037f);
            }
            else if(count>4)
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
                var headCamera=shift.Player.Head.GetComponent<Camera>();
                if(!headCamera) return;
                if(!menuScene.IsValid()) menuScene=SceneManager.CreateScene("Pause Menu");
                root.SetParent(null,true);
                SceneManager.MoveGameObjectToScene(root.gameObject,menuScene);
                SceneManager.SetActiveScene(menuScene);

                baseCamera=headCamera;
                cameraMask=headCamera.cullingMask;
                var baseData=headCamera.GetUniversalAdditionalCameraData();
                if(!overlayCamera)
                {
                    var view=WorkshopProps.Node(headCamera.transform,"Workshop menu overlay",Vector3.zero);
                    overlayCamera=view.AddComponent<Camera>();
                    var overlay=overlayCamera.GetUniversalAdditionalCameraData();
                    overlay.renderType=CameraRenderType.Overlay;
                    // URP overlay cameras clear depth by default; the base color is retained.
                    overlay.renderShadows=false;
                }
                overlayCamera.CopyFrom(headCamera);
                overlayCamera.cullingMask=WorkshopMenuStyle.Mask;
                overlayCamera.enabled=true;
                headCamera.cullingMask=cameraMask & ~WorkshopMenuStyle.Mask;
                baseData.cameraStack.Add(overlayCamera);
            }
            else
            {
                RestoreCamera();
                if(menuScene.IsValid() && SceneManager.GetActiveScene()==menuScene && workshop.isLoaded)
                    SceneManager.SetActiveScene(workshop);
                if(root && workshop.isLoaded)
                {
                    SceneManager.MoveGameObjectToScene(root.gameObject,workshop);
                    root.SetParent(transform,true);
                }
            }
        }

        void RestoreCamera()
        {
            if(!baseCamera) return;
            baseCamera.cullingMask=cameraMask;
            if(overlayCamera)
            {
                baseCamera.GetUniversalAdditionalCameraData().cameraStack.Remove(overlayCamera);
                overlayCamera.enabled=false;
            }
            baseCamera=null;
        }

        void OnDestroy()
        {
            RestoreCamera();
            if(overlayCamera) Destroy(overlayCamera.gameObject);
            if(menuScene.IsValid() && menuScene.isLoaded && SceneManager.sceneCount>1)
                SceneManager.UnloadSceneAsync(menuScene);
            if(videoMaterial) Destroy(videoMaterial);
        }
    }
}
