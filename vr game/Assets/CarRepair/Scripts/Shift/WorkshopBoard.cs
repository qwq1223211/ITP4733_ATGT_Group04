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
        TextMeshPro[] buttonText = new TextMeshPro[12];
        GameObject[] buttons = new GameObject[12], lamps = new GameObject[3], selectionMarks = new GameObject[12];
        readonly Action[] actions = new Action[12];
        readonly string[] keyNames = new string[12];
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
            Strip(root,"Top accent bar",0,.284f,.050f,.655f,.007f,TealAccent);
            Strip(root,"Footer divider",0,-.242f,.046f,.58f,.002f,Rim);
            instrumentInset=Strip(root,"Instrument inset",0,.045f,.048f,.626f,.329f,Inset);
            Strip(root,"Work order stripe",-.312f,.231f,.048f,.009f,.071f,TealAccent);
            for (int i=0; i<3; i++) lamps[i] = Strip(root,"Job indicator "+(i+1),.191f+i*.037f,.253f,.046f,.026f,.007f,Muted);
            resetRule=Strip(root,"Reset divider",0,-.100f,.043f,.581f,.0016f,Muted);
            resetCaption=Type(root,"Reset section",-.290f,-.129f,.58f,.030f,.017f,Muted);
            resetRule.SetActive(false);
            resetCaption.gameObject.SetActive(false);
            header = Type(root,"Order identifier",-.275f,.250f,.44f,.029f,.019f,Amber);
            title = Type(root,"Order title",-.275f,.206f,.55f,.050f,.032f,Paper);
            body = Type(root,"Current operation",-.275f,.084f,.439f,.169f,.025f,Paper);
            evidence = Type(root,"Test evidence",-.275f,-.062f,.55f,.096f,.020f,Amber);
            foot = Type(root,"Station name",-.275f,-.262f,.55f,.027f,.016f,Muted);
            controllerGuide=WorkshopProps.Node(root,"Controller guide pocket",new Vector3(.211f,.085f,.013f)).transform;
            for (int i=0; i<buttons.Length;i++)
            {
                var key=WorkshopProps.Box(root,"Display key "+i,Vector3.zero,new Vector3(.28f,.046f,.022f),Charcoal);
                buttons[i]=key;
                WorkshopProps.Button(key,null);
                var label=Type(root,"Key legend",0,0,.235f,.038f,.019f,Paper);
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
            t.fontSizeMin=t.fontSize*.46f;
            t.enableAutoSizing=true;
            t.enableWordWrapping=true;
            t.overflowMode=TextOverflowModes.Truncate;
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
            if(shift && dock!=null && shift.ActiveJob is FirstSedanJob && shift.View==WorkshopShift.Page.Work)
                dock.RefreshGoalBanner();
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
            body.rectTransform.sizeDelta=new Vector2(controls ? .415f : .55f,.169f);
            body.gameObject.SetActive(!inspecting && !guiding);
            screen.SetActive(inspecting || guiding);
            screen.transform.localPosition=new Vector3(0,guiding ? .095f : .088f,.019f);
            screen.transform.localScale=guiding ? new Vector3(.38f,.2138f,1) : new Vector3(.354f,.214f,1);
            foot.gameObject.SetActive(!shift.Paused);
            if(inspecting) videoMaterial.mainTexture=shift.Inspection.Feed;
            if(guiding) videoMaterial.mainTexture=guide.Feed;
            int activeLamp=page==WorkshopShift.Page.Intake ? shift.SelectedTicket : job;
            for(int i=0;i<lamps.Length;i++)
            {
                lamps[i].SetActive(!shift.Paused);
                if(!shift.Paused) lamps[i].GetComponent<Renderer>().sharedMaterial=
                    WorkshopMenuStyle.Ink(run.HasDelivered(i)?Paper:i==activeLamp?Amber:Inset);
            }
            foot.text=!shift.ActiveJob && !shift.Paused
                ? WorkshopLocale.Tr("SERVICE DESK   /   Y / B   TOOL SHOP   ·   MENU   PAUSE","前台电脑   /   Y / B   工具商店   ·   菜单键   暂停")
                : WorkshopMenuText.Display(StationName(shift.Station)).ToUpperInvariant()+"   /   "+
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
                Panel("FIELD GUIDE  /  QUEST TOUCH","Controls",
                    WorkshopLocale.Tr(
                        "Side grip   Hold or release a tool.\nPoint at a dropped tool + Grip   Force-pull to hand (no bending).\nIndex trigger   Confirm button or spray.\nX / A   Next hint.    Y / B   Stations.    Menu   Pause.",
                        "侧握键(Grip)   抓取或松开工具。\n指向掉落工具 + 侧握键   隔空吸回手中（无需弯腰）。\n食指扳机   点击按钮 / 扣动水枪喷水。\nX / A   下一步提示。  Y / B   工位菜单。  菜单键   暂停。"),
                    WorkshopLocale.Tr(
                        "Left stick walks. Right stick turns (Snap or Smooth in Settings).",
                        "左摇杆移动，右摇杆转向（可在设置中切换分段/平滑转向）。"));
                Key(innerControls?"Front face":"Inner face",()=>{innerControls=!innerControls;Refresh();});
                Key("Back",shift.Back);
            }
            else if(page==WorkshopShift.Page.Settings)
            {
                Panel("WORKSHOP  /  FIT","Tools and comfort",
                    WorkshopLocale.Tr(
                        "Dropped tools fall naturally — point & Grip to pull them back without bending, or use Recall.",
                        "工具松手可自然掉落——站立指向按侧握键即可隔空吸回，或点击下方「召回工具」。"),
                    shift.Notice);
                var player=shift.Player;
                Key(player.SmoothTurn?"Smooth turn":"Snap turn 30",()=>{ player.SmoothTurn=!player.SmoothTurn; Refresh(); },
                    player.SmoothTurn ? WorkshopLocale.Tr("Smooth turn","平滑转向") : WorkshopLocale.Tr("Snap turn 30°","分段转向 30°"));
                Key(player.NaturalDropTools?"Natural drop":"Auto-holster",()=>{ player.NaturalDropTools=!player.NaturalDropTools; if(!player.NaturalDropTools) player.RecallTools(); Refresh(); },
                    player.NaturalDropTools ? WorkshopLocale.Tr("Natural drop","工具自然掉落") : WorkshopLocale.Tr("Auto-holster","松手自动回位"));
                Key(player.LeftHanded?"Left-handed":"Right-handed",()=>{ player.LeftHanded=!player.LeftHanded; Refresh(); });
                Key(player.BeltFront?"Front pockets":"Hip pockets",()=>{ player.BeltFront=!player.BeltFront; Refresh(); });
                Key("Belt height  "+Mathf.RoundToInt(player.BeltHeight*100)+" cm",()=>{ player.BeltHeight=player.BeltHeight>=.23f ? 0 : player.BeltHeight+.12f; Refresh(); });
                Key(player.ToggleGrab?"Grip toggle":"Grip hold",()=>{ player.ToggleGrab=!player.ToggleGrab; Refresh(); });
                Key(player.Haptics?"Haptics on":"Haptics off",()=>{player.Haptics=!player.Haptics;Refresh();});
                Key(WorkshopAtmosphere.SoundEnabled?"Shop sound on":"Shop sound off",()=>{WorkshopAtmosphere.SoundEnabled=!WorkshopAtmosphere.SoundEnabled;Refresh();});
                Key(shift.Tips?"Skip tips":"Enable tips",shift.ToggleTips);
                if(shift.Inspection.ExtraDisplay) Key(shift.Inspection.Spectating?"Spectator off":"Spectator on",()=>{shift.Inspection.ToggleSpectator();Refresh();});
                Key("Recall tools",()=>{player.RecallTools();shift.Inform(WorkshopLocale.Tr("All dropped tools recalled.","所有掉落工具已召回归位。"));});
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
            else if(page==WorkshopShift.Page.Intake)
            {
                int sel=Mathf.Clamp(shift.SelectedTicket,0,ShiftRun.VehicleCount-1);
                string headerText=WorkshopLocale.Tr(
                    $"GARAGE OS  ·  ${run.Balance}  ·  GOALS {run.GoalsCompletedCount}/3",
                    $"车库终端  ·  余额 ${run.Balance}  ·  目标 {run.GoalsCompletedCount}/3");
                string selName=WorkshopMenuText.Display(WorkshopShift.Vehicles[sel]);
                string titleText=$"#{sel+1} {selName}  ${ShiftRun.BasePayouts[sel]}";
                string goalLine=WorkshopLocale.Tr(
                    $"Goals: Cars {run.CompletedCount}/3  ·  Earned ${run.TotalEarned}/${ShiftRun.RevenueGoalTarget}  ·  Upgrades {run.UpgradedCount}/{ShiftRun.UpgradeGoalTarget}",
                    $"今日目标：修车 {run.CompletedCount}/3  ·  营收 ${run.TotalEarned}/${ShiftRun.RevenueGoalTarget}  ·  升级 {run.UpgradedCount}/{ShiftRun.UpgradeGoalTarget}");
                string note=(WorkshopLocale.Chinese ? WorkshopShift.CustomerNotesZh[sel] : WorkshopShift.CustomerNotesEn[sel])+"\n"+goalLine;
                bool resumeCurrent=shift.ActiveJob && sel==run.Job;
                string status=resumeCurrent
                    ? WorkshopLocale.Tr("In progress. Click Resume to return to the bay.", "当前正在检修此车，点击「继续维修」返回工位。")
                    : run.HasDelivered(sel)
                        ? WorkshopLocale.Tr("Completed this shift. Accept to replay or pick another car.", "已完成。可点击签收重修，或选择其他车辆。")
                        : sel==run.NextRecommendedJob
                            ? (run.CompletedCount==0 && !shift.ActiveJob
                                ? WorkshopLocale.Tr("Tip: Index Trigger clicks Accept; Side Grip holds tools.",
                                    "提示：食指扳机点按钮，侧握键(Grip)拿工具。")
                                : WorkshopLocale.Tr("Recommended next ticket. Accept to enter the bay.", "推荐下一单，点击「签收工单」前往工位。"))
                            : WorkshopLocale.Tr("Ready for intake. Accept to enter this bay.", "待接工单，点击「签收工单」前往工位。");
                Panel(headerText,titleText,note,status);
                if(resumeCurrent)
                    Key("Accept work order",shift.ReturnToActiveBay,
                        WorkshopLocale.Tr("Resume · To bay","继续维修 · 回工位"));
                else
                    Key("Accept work order",shift.AcceptSelectedJob,
                        shift.ActiveJob
                            ? WorkshopLocale.Tr("Switch · To bay","切换此车 · 进工位")
                            : WorkshopLocale.Tr("Accept · To bay","签收工单 · 进工位"));
                string shopLabel=run.HasAffordableUpgrade
                    ? WorkshopLocale.Tr("Shop · Upgrade!","工具商店 · 可升级!")
                    : WorkshopLocale.Tr($"Tool shop ${run.Balance}",$"工具商店 ${run.Balance}");
                Key("Tool shop",()=>shift.Open(WorkshopShift.Page.Shop),shopLabel);
                for(int i=0;i<ShiftRun.VehicleCount;i++)
                {
                    int v=i;
                    string doneMark=run.HasDelivered(i) ? " ✓" : "";
                    Key("Ticket "+i,()=>shift.SelectTicket(v),
                        $"#{i+1} {WorkshopMenuText.Display(WorkshopShift.Vehicles[i])}{doneMark}");
                }
                if(Guide.Available) PageKey("Watch guide",WorkshopShift.Page.Guide);
                else PageKey("Controls",WorkshopShift.Page.Controls);
                Key("Toggle language",()=>WorkshopLocale.SetChinese(!WorkshopLocale.Chinese),
                    WorkshopLocale.Chinese ? "English" : "简体中文");
                PageKey("Settings",WorkshopShift.Page.Settings);
            }
            else if(page==WorkshopShift.Page.Shop)
            {
                string headerText=WorkshopLocale.Tr(
                    $"TOOL SHOP  ·  ${run.Balance}",
                    $"工具商店  ·  余额 ${run.Balance}");
                string summary=WorkshopLocale.Tr(
                    "Turbo wash: 1.7x wash speed  |  Speed ratchet: 2x bolt speed\nLED lamp: bright wide beam  |  Pro kit: 2x lift & leak test + $60/car",
                    "增压水枪：1.7倍清洗速度  ｜  快牙棘轮：拧螺母翻倍\nLED强光灯：高亮度广角  ｜  快充套件：举升检漏翻倍+$60补贴");
                string hint=run.UpgradedCount>=ShiftRun.UpgradeCount
                    ? WorkshopLocale.Tr("All 4 upgrades equipped!", "全部 4 项工具升级均已装备！")
                    : WorkshopLocale.Tr("Click an affordable upgrade to install it now.", "完成修车赚取工费，点击下方即可立即升级生效。");
                Panel(headerText,WorkshopLocale.Tr("Tool upgrades","工具升级"),summary,hint);
                string[] enNames={ "Turbo wash", "Speed ratchet", "LED lamp", "Pro kit" };
                string[] zhNames={ "增压水枪", "快牙棘轮", "LED 强光灯", "快充套件" };
                for(int i=0;i<ShiftRun.UpgradeCount;i++)
                {
                    var u=(ToolUpgrade)i;
                    bool owned=run.HasUpgrade(u);
                    string baseName=WorkshopLocale.Chinese ? zhNames[i] : enNames[i];
                    string label=owned
                        ? WorkshopLocale.Tr($"{baseName} ✓",$"{baseName} · 已装 ✓")
                        : $"{baseName} ${ShiftRun.UpgradePrices[i]}";
                    Key("Upgrade "+i,()=>shift.BuyToolUpgrade(u),label);
                }
                Key("Back to jobs",()=>shift.Open(WorkshopShift.Page.Intake),
                    WorkshopLocale.Tr("Work orders","返回工单中心"));
                if(shift.ActiveJob)
                    Key("Return to bay",shift.ReturnToActiveBay,WorkshopLocale.Tr("Return to bay","返回工位"));
                else
                    Key("Accept work order",shift.AcceptSelectedJob,WorkshopLocale.Tr("Accept · To bay","签收进工位"));
            }
            else if(page==WorkshopShift.Page.Receipt)
            {
                string receiptHeader=WorkshopLocale.Tr(
                    $"{WorkshopMenuText.Display(WorkshopShift.Vehicles[job])}   /   ${run.Balance}",
                    $"{WorkshopMenuText.Display(WorkshopShift.Vehicles[job])}   /   余额 ${run.Balance}");
                Panel(receiptHeader,run.ShiftComplete?"Shift complete":"Vehicle handed over",shift.Receipts[job],
                    run.ShiftComplete
                        ? WorkshopLocale.Tr($"All 3 vehicles completed! Balance ${run.Balance} · Upgrades {run.UpgradedCount}/4.",
                            $"3 辆车全部完工！累计余额 ${run.Balance} · 已升级工具 {run.UpgradedCount}/4。")
                        : run.HasAffordableUpgrade
                            ? WorkshopLocale.Tr("You can afford a tool upgrade! Visit Tool shop before the next car.",
                                "当前余额可升级工具！建议先去「工具商店」升级再接下一辆车。")
                            : WorkshopLocale.Tr("Choose another vehicle, upgrade tools, or replay this job.",
                                "可前往下一辆车、打开工具商店升级，或重做本单。"));
                if(!run.ShiftComplete)
                    Key("Next vehicle",()=>shift.BeginJob(run.NextRecommendedJob,run.NextRecommendedJob==0));
                else
                    PageKey("Restart shift",WorkshopShift.Page.RestartShift);
                string shopLabel=run.HasAffordableUpgrade
                    ? WorkshopLocale.Tr("Tool shop · Upgrade!","工具商店 · 可升级!")
                    : WorkshopLocale.Tr($"Tool shop (${run.Balance})",$"工具商店 (${run.Balance})");
                Key("Tool shop",()=>shift.Open(WorkshopShift.Page.Shop),shopLabel);
                Key("Work orders",()=>shift.Open(WorkshopShift.Page.Intake),WorkshopLocale.Tr("Work orders","工单中心"));
                Key("Repair again (A)",shift.ReplayReceipt);
            }
            else if(page==WorkshopShift.Page.Tickets)
            {
                Panel(run.Balance>0?$"GARAGE   /   ${run.Balance}":"GARAGE","Vehicles","Choose a vehicle to repair.");
                for(int i=0;i<ShiftRun.VehicleCount;i++)
                {
                    int vehicle=i;
                    if(!shift.ActiveJob && run.CanBegin(i))
                        Key(WorkshopShift.Vehicles[i],()=>shift.BeginJob(vehicle,vehicle==0),
                            WorkshopMenuText.Display(WorkshopShift.Vehicles[i])+$"  (${ShiftRun.BasePayouts[i]})");
                }
                Key("Tool shop",()=>shift.Open(WorkshopShift.Page.Shop),WorkshopLocale.Tr("Tool shop","工具商店"));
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
                if(count>10) y=.014f-(i/2)*.044f;
                if(pause) y=i>=6 ? -.184f : .066f-(i/2)*.056f;
                if(confirm) y=-.077f;
                float x=(i%2==0?-.151f:.151f);
                buttons[i].transform.localPosition=new Vector3(x,y,.024f);
                buttons[i].transform.localScale=new Vector3(.28f,count>10 ? .038f : .046f,.022f);
                bool chinese=keyNames[i]=="Chinese" || (keyNames[i]=="Toggle language" && !WorkshopLocale.Chinese);
                bool languageSelected=keyNames[i]=="Chinese" && WorkshopLocale.Chinese ||
                    keyNames[i]=="English" && !WorkshopLocale.Chinese;
                bool ticketSelected=page==WorkshopShift.Page.Intake && keyNames[i]=="Ticket "+shift.SelectedTicket;
                bool upgradeOwned=page==WorkshopShift.Page.Shop && i<ShiftRun.UpgradeCount && run.HasUpgrade((ToolUpgrade)i);
                bool marked=languageSelected || ticketSelected || upgradeOwned;
                var font=(chinese || WorkshopLocale.Chinese) && WorkshopLocale.ChineseFont ?
                    WorkshopLocale.ChineseFont : TMP_Settings.defaultFontAsset;
                if(buttonText[i].font!=font) buttonText[i].font=font;
                selectionMarks[i].transform.localPosition=new Vector3(x+.118f,y,.011f);
                bool primary=!confirm && page!=WorkshopShift.Page.Shop && i==0 ||
                    page==WorkshopShift.Page.Shop && i<ShiftRun.UpgradeCount && run.CanBuyUpgrade((ToolUpgrade)i);
                bool quiet=pause && keyNames[i].StartsWith("Restart",StringComparison.Ordinal) || confirm && i>0 ||
                    page==WorkshopShift.Page.Shop && i<ShiftRun.UpgradeCount && !run.HasUpgrade((ToolUpgrade)i) && !run.CanBuyUpgrade((ToolUpgrade)i);
                key.Style(buttonText[i],selectionMarks[i],primary,marked,quiet);
                buttonText[i].transform.localPosition=new Vector3(x,y,.010f);
            }
            // Long menus reserve the lower half for keys.
            if(pause || confirm)
            {
                body.rectTransform.localPosition=new Vector3(-.275f,pause?.133f:.102f,.028f);
                body.rectTransform.sizeDelta=new Vector2(.55f,pause?.055f:.137f);
                evidence.rectTransform.localPosition=new Vector3(-.275f,-.125f,.028f);
                evidence.rectTransform.sizeDelta=new Vector2(.55f,.037f);
            }
            else if(page==WorkshopShift.Page.Intake || page==WorkshopShift.Page.Shop)
            {
                body.rectTransform.localPosition=new Vector3(-.275f,.115f,.028f);
                body.rectTransform.sizeDelta=new Vector2(.55f,.112f);
                evidence.rectTransform.localPosition=new Vector3(-.275f,.022f,.028f);
                evidence.rectTransform.sizeDelta=new Vector2(.55f,.038f);
            }
            else if(count>10)
            {
                body.rectTransform.localPosition=new Vector3(-.275f,.146f,.028f);
                body.rectTransform.sizeDelta=new Vector2(.55f,.072f);
                evidence.rectTransform.localPosition=new Vector3(-.275f,.070f,.028f);
                evidence.rectTransform.sizeDelta=new Vector2(.55f,.030f);
            }
            else if(count>4)
            {
                body.rectTransform.localPosition=new Vector3(-.275f,.13f,.028f);
                body.rectTransform.sizeDelta=new Vector2(.55f,.091f);
                evidence.rectTransform.localPosition=new Vector3(-.275f,.060f,.028f);
                evidence.rectTransform.sizeDelta=new Vector2(.55f,.040f);
            }
            else
            {
                body.rectTransform.localPosition=new Vector3(-.275f,.084f,.028f);
                evidence.rectTransform.localPosition=new Vector3(-.275f,-.062f,.028f);
                evidence.rectTransform.sizeDelta=new Vector2(.55f,.096f);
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
