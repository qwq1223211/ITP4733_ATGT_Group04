using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;
using static CarRepair.WorkshopMenuStyle;

namespace CarRepair
{
    /// <summary>Modern Automotive Spatial Glass workshop display hosting Pause, 3-Tab Settings, Intake, Shop, Stations, Controls, Guide, Inspect, and Receipts.</summary>
    public sealed class WorkshopBoard : MonoBehaviour
    {
        const float BoardW = 0.88f;
        const float BoardH = 0.58f;
        const float PadX = 0.042f;
        const float InnerW = BoardW - PadX * 2f; // 0.796m

        WorkshopShift shift;
        WorkshopDock dock;
        public Transform TravelKey => dock?.PrimaryKey;
        Transform root, controllerGuide;
        GameObject standardGroup, shellCard;
        WorkshopSettingsView settingsView;

        bool innerControls;
        Scene menuScene;
        Camera baseCamera, overlayCamera;
        int cameraMask;
        internal bool MenuVisible => baseCamera;
        public Transform Display => root;

        TextMeshPro header, title, body, evidence, foot, resetCaption;
        readonly TextMeshPro[] buttonText = new TextMeshPro[12];
        readonly GameObject[] buttons = new GameObject[12];
        readonly GameObject[] buttonIcons = new GameObject[12];
        readonly GameObject[] lamps = new GameObject[3];
        readonly Action[] actions = new Action[12];
        readonly string[] keyNames = new string[12];

        GameObject screen, instrumentInset, resetRule, footerDivider, headerDot;
        Material videoMaterial;
        WorkshopGuideVideo guide;
        bool guideStarted;
        int count;

        public void Initialize(WorkshopShift owner)
        {
            shift = owner;
            dock = new WorkshopDock(owner);
            root = WorkshopProps.Node(transform, "Workshop display", Vector3.zero).transform;

            // Main frosted glass tablet shell (shared across standard pages and 3-tab settings)
            shellCard = GlassCard(root, "Glass Tablet Shell", new Vector3(0f, 0f, 0.020f),
                BoardW, BoardH, 0.022f,
                GlassShellTop, GlassShellBot, GlassBorderBright, 0.0020f,
                0.020f, 0.40f, 0.08f, false, 0.85f, (Color)TealAccent, GlassLayer.Shell);

            // Standard HMI pages container
            standardGroup = WorkshopProps.Node(root, "Standard Pages", Vector3.zero);
            BuildStandardLayout();

            // Dedicated 3-tab Settings View inside the same glass shell
            settingsView = new WorkshopSettingsView(root, BoardW, BoardH, shift, () => shift.Back(), null);
            settingsView.SetVisible(false);

            WorkshopMenuStyle.MarkLayer(root);
            BindPanelKeys();
        }

        void BuildStandardLayout()
        {
            float leftEdge = -BoardW * 0.5f + PadX;
            float rightEdge = BoardW * 0.5f - PadX;
            float topEdge = BoardH * 0.5f;
            float botEdge = -BoardH * 0.5f;

            // Header eyebrow dot + text + 3 job status pill lamps
            float eyebrowY = topEdge - 0.044f;
            headerDot = GlassCard(standardGroup.transform, "Header Dot", new Vector3(leftEdge + 0.005f, eyebrowY, 0.004f),
                0.009f, 0.009f, 0.0045f, TealAccent, TealAccent, Color.white * 0.5f, 0.0006f, 0f, 0f, 0f, false, 0f, null, GlassLayer.Accent);

            header = CreateText(standardGroup.transform, "Order identifier",
                new Vector3(leftEdge + 0.019f, eyebrowY, -0.004f),
                InnerW * 0.72f, 0.028f, 0.017f, TextAmber, TextAlignmentOptions.MidlineLeft, false, true, 5f);

            for (int i = 0; i < 3; i++)
            {
                float lx = rightEdge - 0.018f - (2 - i) * 0.036f;
                lamps[i] = GlassCard(standardGroup.transform, "Job indicator " + (i + 1),
                    new Vector3(lx, eyebrowY, 0.004f),
                    0.028f, 0.008f, 0.004f, GlassSubCardTop, GlassSubCardBot, GlassBorder, 0.0010f, 0f, 0f, 0f, false, 0f, null, GlassLayer.Accent);
            }

            // Bold page title
            title = CreateText(standardGroup.transform, "Order title",
                new Vector3(leftEdge, topEdge - 0.088f, -0.004f),
                InnerW, 0.052f, 0.038f, TextPrimary, TextAlignmentOptions.MidlineLeft, false, true);

            // Header hairline divider
            GlassCard(standardGroup.transform, "Header Divider",
                new Vector3(0f, topEdge - 0.122f, 0.009f),
                InnerW, 0.0016f, 0.0008f, GlassDivider, GlassDivider, GlassDivider, 0f, 0f, 0f, 0f, false, 0f, null, GlassLayer.SubCard);

            // Frosted inner content card (resized dynamically per page)
            instrumentInset = GlassCard(standardGroup.transform, "Instrument inset",
                new Vector3(0f, 0.052f, 0.010f),
                InnerW, 0.21f, 0.014f,
                GlassSubCardTop, GlassSubCardBot, GlassBorder, 0.0015f, 0f, 0f, 0.04f, false, 0f, null, GlassLayer.SubCard);

            // Body copy + evidence/status highlight
            body = CreateText(standardGroup.transform, "Current operation",
                new Vector3(leftEdge + 0.018f, 0.086f, -0.004f),
                InnerW - 0.036f, 0.145f, 0.025f, TextPrimary, TextAlignmentOptions.MidlineLeft, true, false);
            body.lineSpacing = 12f;

            evidence = CreateText(standardGroup.transform, "Test evidence",
                new Vector3(leftEdge + 0.018f, -0.022f, -0.004f),
                InnerW - 0.036f, 0.052f, 0.020f, TextAmber, TextAlignmentOptions.MidlineLeft, true, false);

            // Pause reset section divider & label
            resetRule = GlassCard(standardGroup.transform, "Reset divider",
                new Vector3(0f, -0.106f, 0.009f),
                InnerW, 0.0016f, 0.0008f, GlassDivider, GlassDivider, GlassDivider, 0f, 0f, 0f, 0f, false, 0f, null, GlassLayer.SubCard);
            resetCaption = CreateText(standardGroup.transform, "Reset section",
                new Vector3(leftEdge, -0.130f, -0.004f),
                InnerW, 0.026f, 0.015f, TextMuted, TextAlignmentOptions.MidlineLeft, false, true, 5f);
            resetRule.SetActive(false);
            resetCaption.gameObject.SetActive(false);

            // Footer hairline & station caption
            footerDivider = GlassCard(standardGroup.transform, "Footer divider",
                new Vector3(0f, botEdge + 0.050f, 0.009f),
                InnerW, 0.0016f, 0.0008f, GlassDivider, GlassDivider, GlassDivider, 0f, 0f, 0f, 0f, false, 0f, null, GlassLayer.SubCard);
            foot = CreateText(standardGroup.transform, "Station name",
                new Vector3(leftEdge, botEdge + 0.028f, -0.004f),
                InnerW, 0.028f, 0.015f, TextMuted, TextAlignmentOptions.MidlineLeft, false, false, 2f);

            // 3D Controller guide pocket (right side on Controls page)
            controllerGuide = WorkshopProps.Node(standardGroup.transform, "Controller guide pocket", new Vector3(0.248f, 0.056f, -0.010f)).transform;

            // 12 interactive Spatial Glass buttons with vector icons
            for (int i = 0; i < buttons.Length; i++)
            {
                var key = GlassCard(standardGroup.transform, "Display key " + i, Vector3.zero,
                    0.384f, 0.054f, 0.012f,
                    BtnSecTop, BtnSecBot, GlassBorder, 0.0016f, 0f, 0f, 0.06f, true, 0f, null, GlassLayer.Control);
                buttons[i] = key;
                WorkshopProps.Button(key, null);

                var ic = IconQuad(standardGroup.transform, "Key icon " + i, Vector3.zero, 0.024f, UiIcon.ChevronRight, TextSecondary);
                buttonIcons[i] = ic;

                var label = CreateText(standardGroup.transform, "Key legend " + i, Vector3.zero,
                    0.30f, 0.042f, 0.022f, TextPrimary, TextAlignmentOptions.MidlineLeft, false, true);
                buttonText[i] = label;
            }

            // Rounded video / live optics feed card
            videoMaterial = CreateVideoMaterial();
            screen = VideoCard(standardGroup.transform, "Inspection monitor glass",
                new Vector3(0f, 0.056f, 0.002f), 0.44f, 0.2475f, 0.012f, videoMaterial, 0.16f);
            screen.SetActive(false);
        }

        void BindPanelKeys()
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                int slot = i;
                var key = buttons[i];
                key.GetComponent<WorkshopPushButton>().Pressed = () => { if (key.activeInHierarchy) actions[slot]?.Invoke(); };
            }
            settingsView?.Rebind();
        }

        void OnEnable()
        {
            WorkshopLocale.Changed += Refresh;
            if (!root || dock == null) return;
            dock.BindControls();
            BindPanelKeys();
            Refresh();
        }

        void OnDisable()
        {
            WorkshopLocale.Changed -= Refresh;
            dock?.StopStationsRenderGuard();
        }

        public void SetFeed(Texture feed) { if (videoMaterial) videoMaterial.mainTexture = feed; }

        public WorkshopGuideVideo Guide
        {
            get
            {
                if (!guide) { guide = gameObject.AddComponent<WorkshopGuideVideo>(); guide.Initialize(); }
                return guide;
            }
        }

        void Update()
        {
            if (shift && guide && shift.GuideOpen && guide.TakeCaptionChange()) Refresh();
            if (shift && dock != null && shift.ActiveJob && shift.View == WorkshopShift.Page.Work)
                dock.RefreshGoalBanner();
        }

        public Vector3 ViewerPosition { get; private set; }
        public bool Owns(Transform item) => root && (item.IsChildOf(root) || dock.Owns(item));
        internal void SyncCartDock(Vector3 floor, Vector3 forward) => dock?.Park(floor, forward);
        internal void EnsureWorkshopSceneActive() => ShowMenuView(false);

        public void PositionForView(Vector3 landing, Vector3 facing, bool overlay, bool entering)
        {
            if (!root) return;
            var camera = shift.Player.Head.GetComponent<Camera>();
            var head = camera.transform;
            if (overlay && !entering)
            {
                Vector3 toPanel = Vector3.ProjectOnPlane(root.position - head.position, Vector3.up);
                Vector3 lookFlat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (toPanel.sqrMagnitude > .01f && lookFlat.sqrMagnitude > .01f &&
                    Vector3.Angle(lookFlat, toPanel) < 62f)
                    return;
            }
            dock.Park(landing, facing);
            if (overlay || shift.View == WorkshopShift.Page.Receipt)
            {
                Vector3 flat = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                if (flat.sqrMagnitude < .001f) flat = Vector3.Cross(head.right, Vector3.up);
                flat.Normalize();
                float halfHeight = Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
                float distance = Mathf.Max(.90f, (BoardH * 0.52f) / (halfHeight * .66f), (BoardW * 0.52f) / (halfHeight * camera.aspect * .74f));
                ViewerPosition = head.position;
                var across = Vector3.Cross(Vector3.up, flat);
                bool steep = Vector3.Dot(head.forward, flat) < .88f;
                var normal = steep ? head.forward : flat;
                var up = Vector3.Cross(normal, across);
                var reach = steep ? head.forward : head.forward / Vector3.Dot(head.forward, flat);
                root.SetPositionAndRotation(head.position + distance * reach, Quaternion.LookRotation(normal, up));
                Physics.SyncTransforms();
                return;
            }
            var right = Vector3.Cross(Vector3.up, facing);
            var eye = landing + Vector3.up * Mathf.Clamp(head.position.y - landing.y, .98f, 1.9f);
            Vector3 position = eye + facing * .52f + right * .66f - Vector3.up * .12f;
            if (shift.Station == ServiceStation.Wheel) position = eye + facing * .24f + right * .64f - Vector3.up * .04f;
            if (shift.Station == ServiceStation.Cabin) position = eye + facing * .16f - right * .66f - Vector3.up * .05f;
            if (shift.Station == ServiceStation.Hood)
            {
                Vector3 nose = shift.FirstCar ? shift.FirstCar.Frame.forward : Vector3.back;
                if (Mathf.Abs(Vector3.Dot(nose, facing)) < .65f) position = eye - facing * .24f + nose * .64f + Vector3.up * .06f;
                else position = eye + facing * .26f + right * .66f;
            }
            ViewerPosition = eye;
            root.SetPositionAndRotation(position, Quaternion.LookRotation(position - eye, Vector3.up));
        }

        void Panel(string small, string heading, string instruction, string result = "")
        {
            ApplyLocaleFont(header);
            ApplyLocaleFont(title);
            ApplyLocaleFont(body);
            ApplyLocaleFont(evidence);
            header.text = WorkshopMenuText.Display(small);
            title.text = WorkshopMenuText.Display(heading);
            body.text = WorkshopMenuText.Display(instruction);
            evidence.text = WorkshopMenuText.Display(result);
        }

        void Key(string name, Action action, string display = null)
        {
            int i = count++;
            if (i >= buttons.Length) throw new InvalidOperationException("Display key capacity exceeded.");
            actions[i] = action;
            keyNames[i] = name;
            buttonText[i].text = display ?? WorkshopMenuText.Display(name);
        }

        string StationName(ServiceStation where)
        {
            switch (where)
            {
                case ServiceStation.Hood: return "Engine bay";
                case ServiceStation.Cabin: return "Passenger door";
                case ServiceStation.Bench: return "Workbench";
                case ServiceStation.Wheel: return "Rear wheel";
                case ServiceStation.Lift: return "Lift controls";
                default: return "Service desk";
            }
        }

        void Route(ServiceStation station, string name = null) => Key(name ?? StationName(station), () => shift.GoTo(station));
        void PageKey(string name, WorkshopShift.Page page) => Key(name, () => shift.Open(page));

        public void Refresh()
        {
            count = 0;
            evidence.color = TextAmber;
            var page = shift.View;
            if (page != WorkshopShift.Page.Guide && guideStarted) { guideStarted = false; if (guide) guide.Stop(); }

            var run = shift.Run;
            int job = run.Job >= 0 ? run.Job : shift.LastJob;
            bool folded = page == WorkshopShift.Page.Work;
            root.gameObject.SetActive(!folded);
            dock.Refresh(folded);
            ShowMenuView(!folded && page != WorkshopShift.Page.Inspect);
            if (folded) { shift.Player.HideControllerGuide(); return; }

            // Dedicated 3-Tab Settings page inside the unified Spatial Glass shell
            bool isSettings = page == WorkshopShift.Page.Settings;
            if (standardGroup) standardGroup.SetActive(!isSettings);
            if (settingsView != null) settingsView.SetVisible(isSettings);
            if (isSettings)
            {
                shift.Player.HideControllerGuide();
                return;
            }

            bool inspecting = page == WorkshopShift.Page.Inspect;
            bool guiding = page == WorkshopShift.Page.Guide;
            if (guiding && !guideStarted) { guideStarted = true; Guide.Play(); }
            bool controls = page == WorkshopShift.Page.Controls;
            bool pause = page == WorkshopShift.Page.Pause;
            bool confirm = page == WorkshopShift.Page.ExitToMenu || page == WorkshopShift.Page.RestartJob ||
                page == WorkshopShift.Page.RestartShift;

            if (controls) shift.Player.ShowControllerGuide(controllerGuide, innerControls);
            else shift.Player.HideControllerGuide();

            // Header accent color
            Color dotCol = confirm ? TextDanger : pause ? TextAmber : TextTeal;
            ApplyGlassProperties(headerDot.GetComponent<Renderer>(), 0.009f, 0.009f, 0.0045f, 0.0006f, dotCol, dotCol, Color.white * 0.4f, GlassHighlight);

            // Job progress pill lamps
            int activeLamp = page == WorkshopShift.Page.Intake ? shift.SelectedTicket : job;
            for (int i = 0; i < lamps.Length; i++)
            {
                lamps[i].SetActive(!shift.Paused && !confirm);
                if (!shift.Paused && !confirm)
                {
                    bool done = run.HasDelivered(i);
                    bool current = i == activeLamp;
                    Color fill = done ? TextGreen : current ? Amber : new Color(0.18f, 0.25f, 0.30f, 0.72f);
                    Color border = done ? new Color(0.55f, 0.96f, 0.74f, 0.65f) : current ? new Color(1f, 0.88f, 0.56f, 0.65f) : GlassBorder;
                    ApplyGlassProperties(lamps[i].GetComponent<Renderer>(), 0.028f, 0.008f, 0.004f, 0.0010f, fill, fill * 0.85f, border, GlassHighlight);
                }
            }

            // Footer
            bool showFooter = !shift.Paused && !confirm;
            foot.gameObject.SetActive(showFooter);
            footerDivider.SetActive(showFooter);
            ApplyLocaleFont(foot);
            foot.text = !shift.ActiveJob && !shift.Paused
                ? WorkshopLocale.Tr("SERVICE DESK   ·   Y / B  TOOL SHOP   ·   MENU  PAUSE", "前台电脑   ·   Y / B  工具商店   ·   菜单键  暂停")
                : WorkshopMenuText.Display(StationName(shift.Station)).ToUpperInvariant() + "   ·   " +
                  WorkshopMenuText.Display(shift.Paused ? "PAUSED" : "Y / B   STATIONS");

            resetRule.SetActive(pause);
            resetCaption.gameObject.SetActive(pause);
            if (pause)
            {
                ApplyLocaleFont(resetCaption);
                resetCaption.text = WorkshopLocale.Tr("RESET PROGRESS", "重置进度");
            }

            // Populate page content & buttons
            if (page == WorkshopShift.Page.Stations)
            {
                Panel("WORKSHOP", "Stations", "Choose where to stand.");
                foreach (ServiceStation where in Enum.GetValues(typeof(ServiceStation)))
                    if (shift.Available(where) && where != shift.Station && (!shift.ActiveJob || shift.ActiveJob.TravelIssue(where) == null)) Route(where);
                if (shift.ActiveJob)
                {
                    Key("Hand over", shift.HandOver, WorkshopLocale.Tr("Hand over · Inspect", "交车质检结算"));
                    Key("Show me", shift.ShowHint);
                    PageKey("Inspect part", WorkshopShift.Page.Inspect);
                    if (shift.ActiveJob.SupportsGuideVideo && WorkshopGuideVideo.HasClip()) PageKey("Watch guide", WorkshopShift.Page.Guide);
                }
                PageKey("Position", WorkshopShift.Page.Position);
                PageKey("Controls", WorkshopShift.Page.Controls);
                PageKey("Settings", WorkshopShift.Page.Settings);
                Key("Back", shift.Back);
            }
            else if (page == WorkshopShift.Page.Position)
            {
                Panel("WORKSHOP", "Working position", "Choose a comfortable place to reach the workpiece.");
                Key("Face work area", shift.Recenter);
                if (shift.ActiveJob && shift.ActiveJob.SupportsCartApproach) Key("Cart side", shift.ApproachCart);
                if (shift.Station == ServiceStation.Hood && shift.ActiveJob && shift.ActiveJob.SupportsOtherFender) Key("Other fender", shift.OtherFender);
                PageKey("Back", WorkshopShift.Page.Stations);
            }
            else if (page == WorkshopShift.Page.Controls)
            {
                Panel("FIELD GUIDE  /  QUEST TOUCH", "Controls",
                    WorkshopLocale.Tr(
                        "Side grip — Hold or release a tool.\nPoint at dropped tool + Grip — Force-pull to hand.\nIndex trigger — Confirm button or spray.\nX / A — Next hint   ·   Y / B — Stations   ·   Menu — Pause.",
                        "侧握键 (Grip) — 抓取或松开工具。\n指向掉落工具 + 侧握键 — 隔空吸回手中（无需弯腰）。\n食指扳机 — 点击按钮 / 扣动水枪喷水。\nX / A — 下一步提示   ·   Y / B — 工位   ·   菜单键 — 暂停。"),
                    WorkshopLocale.Tr(
                        "Left stick walks · Right stick turns (Snap / Smooth in Settings).",
                        "左摇杆移动 · 右摇杆转向（可在设置中切换分段/平滑转向）。"));
                Key(innerControls ? "Front face" : "Inner face", () => { innerControls = !innerControls; Refresh(); });
                Key("Back", shift.Back);
            }
            else if (page == WorkshopShift.Page.Pause)
            {
                Panel("BAY 01  ·  SYSTEM", "Paused", "Aim and trigger. Press Menu to resume.");
                Key("Resume", () => { if (shift.Paused) shift.TogglePause(); else shift.Back(); });
                PageKey("Settings", WorkshopShift.Page.Settings);
                PageKey("Controls", WorkshopShift.Page.Controls);
                PageKey("Main menu", WorkshopShift.Page.ExitToMenu);
                Key("English", () => WorkshopLocale.SetChinese(false), "English");
                Key("Chinese", () => WorkshopLocale.SetChinese(true), "简体中文");
                if (shift.ActiveJob) PageKey("Restart job", WorkshopShift.Page.RestartJob);
                else PageKey("Vehicles", WorkshopShift.Page.Tickets);
                PageKey("Restart shift", WorkshopShift.Page.RestartShift);
            }
            else if (page == WorkshopShift.Page.ExitToMenu)
            {
                Panel("BAY 01  ·  CONFIRM", "Return to main menu?", "Leaving will discard this shift's progress.");
                Key("Keep working", shift.Back);
                Key("Leave workshop", shift.ExitToMenu);
            }
            else if (page == WorkshopShift.Page.RestartJob || page == WorkshopShift.Page.RestartShift)
            {
                bool all = page == WorkshopShift.Page.RestartShift;
                Panel("CONFIRM RESET", all ? "Restart this shift?" : "Restart this job?",
                    all ? "Lose current repairs and all handovers. Start at the first vehicle."
                        : "Lose repairs on this vehicle. Previous handovers stay.");
                Key("Keep working", shift.Back);
                if (all) Key("Restart shift", shift.RestartShift);
                else Key("Restart job", () => shift.BeginJob(job, job == 0 && !run.HasDelivered(0)));
            }
            else if (page == WorkshopShift.Page.Guide)
            {
                Panel("FIELD GUIDE  /  VIDEO", "Air filter", "", guide.PeekCaption);
                Key("Replay", guide.Restart);
                Key("Close", shift.Back);
            }
            else if (page == WorkshopShift.Page.Inspect)
            {
                Panel("BENCH OPTICS  /  LIVE", "Inspect workpiece", "", "Rotate the view to check the fit.");
                Key("Oblique", () => shift.Inspection.SetAngle(0));
                Key("Top", () => shift.Inspection.SetAngle(1));
                Key("Side", () => shift.Inspection.SetAngle(2));
                Key("Close", shift.Back);
            }
            else if (page == WorkshopShift.Page.Intake)
            {
                int sel = Mathf.Clamp(shift.SelectedTicket, 0, ShiftRun.VehicleCount - 1);
                string headerText = WorkshopLocale.Tr(
                    $"GARAGE OS  ·  ${run.Balance}  ·  GOALS {run.GoalsCompletedCount}/3",
                    $"车库终端  ·  余额 ${run.Balance}  ·  目标 {run.GoalsCompletedCount}/3");
                string selName = WorkshopMenuText.Display(WorkshopShift.Vehicles[sel]);
                string titleText = $"#{sel + 1}  {selName}   ·   ${ShiftRun.BasePayouts[sel]}";
                string goalLine = WorkshopLocale.Tr(
                    $"Goals: Cars {run.CompletedCount}/3  ·  Earned ${run.TotalEarned}/${ShiftRun.RevenueGoalTarget}  ·  Upgrades {run.UpgradedCount}/{ShiftRun.UpgradeGoalTarget}",
                    $"今日目标：修车 {run.CompletedCount}/3  ·  营收 ${run.TotalEarned}/${ShiftRun.RevenueGoalTarget}  ·  升级 {run.UpgradedCount}/{ShiftRun.UpgradeGoalTarget}");
                string note = (WorkshopLocale.Chinese ? WorkshopShift.CustomerNotesZh[sel] : WorkshopShift.CustomerNotesEn[sel]) + "\n" + goalLine;
                bool resumeCurrent = shift.ActiveJob && sel == run.Job;
                string status = resumeCurrent
                    ? WorkshopLocale.Tr("In progress — click Resume to return to the bay.", "当前正在检修此车，点击「继续维修」返回工位。")
                    : run.HasDelivered(sel)
                        ? WorkshopLocale.Tr("Completed this shift — accept to replay or choose another vehicle.", "已完成。可点击签收重修，或选择其他车辆。")
                        : sel == run.NextRecommendedJob
                            ? (run.CompletedCount == 0 && !shift.ActiveJob && run.UpgradedCount == 0
                                ? WorkshopLocale.Tr($"Opening grant ${run.Balance}! Buy 1 upgrade in Tool Shop or Accept a ticket.",
                                    $"店长启动金 ${run.Balance} 已到账！可先去「工具商店」挑 1 件装备，或直接签收工单。")
                                : WorkshopLocale.Tr("Recommended next ticket — accept to enter the bay.", "推荐下一单，点击「签收工单」前往工位。"))
                            : WorkshopLocale.Tr("Ready for intake — accept to enter this bay.", "待接工单，点击「签收工单」前往工位。");
                Panel(headerText, titleText, note, status);
                if (resumeCurrent)
                    Key("Accept work order", shift.ReturnToActiveBay,
                        WorkshopLocale.Tr("Resume · To bay", "继续维修 · 回工位"));
                else
                    Key("Accept work order", shift.AcceptSelectedJob,
                        shift.ActiveJob
                            ? WorkshopLocale.Tr("Switch · To bay", "切换此车 · 进工位")
                            : WorkshopLocale.Tr("Accept · To bay", "签收工单 · 进工位"));
                string shopLabel = run.HasAffordableUpgrade
                    ? WorkshopLocale.Tr("Shop · Upgrade!", "工具商店 · 可升级!")
                    : WorkshopLocale.Tr($"Tool shop  ${run.Balance}", $"工具商店  ${run.Balance}");
                Key("Tool shop", () => shift.Open(WorkshopShift.Page.Shop), shopLabel);
                for (int i = 0; i < ShiftRun.VehicleCount; i++)
                {
                    int v = i;
                    string doneMark = run.HasBestGrade(i, out var bg)
                        ? (bg == ShiftGrade.S ? " [S]" : bg == ShiftGrade.A ? " [A]" : " [C]")
                        : (run.HasDelivered(i) ? " ✓" : "");
                    Key("Ticket " + i, () => shift.SelectTicket(v),
                        $"#{i + 1} {WorkshopMenuText.Display(WorkshopShift.Vehicles[i])}{doneMark}");
                }
                if (WorkshopGuideVideo.HasClip()) PageKey("Watch guide", WorkshopShift.Page.Guide);
                else PageKey("Controls", WorkshopShift.Page.Controls);
                Key("Toggle language", () => WorkshopLocale.SetChinese(!WorkshopLocale.Chinese),
                    WorkshopLocale.Chinese ? "English" : "简体中文");
                PageKey("Settings", WorkshopShift.Page.Settings);
            }
            else if (page == WorkshopShift.Page.Shop)
            {
                string headerText = WorkshopLocale.Tr(
                    $"TOOL SHOP  ·  BALANCE ${run.Balance}",
                    $"工具商店  ·  余额 ${run.Balance}");
                string summary = WorkshopLocale.Tr(
                    "Turbo wash: 1.7x wash speed  ·  Speed ratchet: 2x bolt speed\nLED lamp: bright wide beam  ·  Pro kit: 2x lift & leak test +$60/car",
                    "增压水枪：1.7 倍清洗速度  ·  快牙棘轮：拧螺母翻倍\nLED 强光灯：高亮度广角  ·  快充套件：举升检漏翻倍 +$60 补贴");
                string hint = run.UpgradedCount >= ShiftRun.UpgradeCount
                    ? WorkshopLocale.Tr("All 4 tool upgrades equipped!", "全部 4 项工具升级均已装备！")
                    : WorkshopLocale.Tr("Select any highlighted upgrade to install immediately.", "完成修车赚取工费，点击高亮升级项即可立即安装。");
                Panel(headerText, WorkshopLocale.Tr("Tool upgrades", "工具升级"), summary, hint);
                string[] enNames = { "Turbo wash", "Speed ratchet", "LED lamp", "Pro kit" };
                string[] zhNames = { "增压水枪", "快牙棘轮", "LED 强光灯", "快充套件" };
                for (int i = 0; i < ShiftRun.UpgradeCount; i++)
                {
                    var u = (ToolUpgrade)i;
                    bool owned = run.HasUpgrade(u);
                    string baseName = WorkshopLocale.Chinese ? zhNames[i] : enNames[i];
                    string label = owned
                        ? WorkshopLocale.Tr($"{baseName} · Equipped", $"{baseName} · 已装")
                        : $"{baseName}  ${ShiftRun.UpgradePrices[i]}";
                    Key("Upgrade " + i, () => shift.BuyToolUpgrade(u), label);
                }
                Key("Back to jobs", () => shift.Open(WorkshopShift.Page.Intake),
                    WorkshopLocale.Tr("Work orders", "返回工单中心"));
                if (shift.ActiveJob)
                    Key("Return to bay", shift.ReturnToActiveBay, WorkshopLocale.Tr("Return to bay", "返回工位"));
                else
                    Key("Accept work order", shift.AcceptSelectedJob, WorkshopLocale.Tr("Accept · To bay", "签收进工位"));
            }
            else if (page == WorkshopShift.Page.Receipt)
            {
                string receiptHeader = WorkshopLocale.Tr(
                    $"{WorkshopMenuText.Display(WorkshopShift.Vehicles[job])}  ·  ${run.Balance}",
                    $"{WorkshopMenuText.Display(WorkshopShift.Vehicles[job])}  ·  余额 ${run.Balance}");
                string receiptHeading = run.ShiftComplete
                    ? WorkshopLocale.Tr("Shift complete", "今日班次圆满收工")
                    : run.LastGrade == ShiftGrade.S
                        ? WorkshopLocale.Tr("Rank S · Master Handover!", "S 级 · 王牌完美交车！")
                        : run.LastGrade == ShiftGrade.A
                            ? WorkshopLocale.Tr("Rank A · Standard Pass", "A 级 · 合格交车")
                            : WorkshopLocale.Tr("Rank C · Incomplete Repair", "C 级 · 漏修待返工");
                Panel(receiptHeader, receiptHeading, shift.GetReceipt(job),
                    run.LastGrade == ShiftGrade.C
                        ? WorkshopLocale.Tr("Unresolved customer complaints remain. Click Rework below to finish this car!",
                            "车主报修的主诉尚未排清，建议点击下方「返工重修」继续完成本车！")
                        : run.ShiftComplete
                            ? WorkshopLocale.Tr($"All 3 vehicles completed! Balance ${run.Balance} · Upgrades {run.UpgradedCount}/4.",
                                $"3 辆车全部完工！累计余额 ${run.Balance} · 已升级工具 {run.UpgradedCount}/4。")
                            : run.HasAffordableUpgrade
                                ? WorkshopLocale.Tr("You can afford a tool upgrade! Visit Tool shop before the next car.",
                                    "当前余额可升级工具！建议先去「工具商店」升级再接下一辆车。")
                                : WorkshopLocale.Tr("Choose another vehicle, upgrade tools, or replay for Rank S.",
                                    "可前往下一辆车、打开工具商店升级，或重修挑战 S 级隐患奖。"));
                if (run.LastGrade == ShiftGrade.C)
                    Key("Repair again (A)", shift.ReplayReceipt, WorkshopLocale.Tr("Rework vehicle", "返工重修本车"));
                else if (!run.ShiftComplete)
                    Key("Next vehicle", () => shift.BeginJob(run.NextRecommendedJob, run.NextRecommendedJob == 0));
                else
                    PageKey("Restart shift", WorkshopShift.Page.RestartShift);
                string shopLabel = run.HasAffordableUpgrade
                    ? WorkshopLocale.Tr("Tool shop · Upgrade!", "工具商店 · 可升级!")
                    : WorkshopLocale.Tr($"Tool shop (${run.Balance})", $"工具商店 (${run.Balance})");
                Key("Tool shop", () => shift.Open(WorkshopShift.Page.Shop), shopLabel);
                Key("Work orders", () => shift.Open(WorkshopShift.Page.Intake), WorkshopLocale.Tr("Work orders", "工单中心"));
                if (run.LastGrade != ShiftGrade.C)
                    Key("Repair again (A)", shift.ReplayReceipt,
                        run.LastGrade == ShiftGrade.A
                            ? WorkshopLocale.Tr("Replay · Aim for Rank S", "重修挑战 S 级")
                            : WorkshopLocale.Tr("Repair again", "再次练习本车"));
            }
            else if (page == WorkshopShift.Page.Tickets)
            {
                Panel(run.Balance > 0 ? $"GARAGE  ·  ${run.Balance}" : "GARAGE", "Vehicles", "Choose a vehicle to repair.");
                for (int i = 0; i < ShiftRun.VehicleCount; i++)
                {
                    int vehicle = i;
                    if (!shift.ActiveJob && run.CanBegin(i))
                        Key(WorkshopShift.Vehicles[i], () => shift.BeginJob(vehicle, vehicle == 0),
                            WorkshopMenuText.Display(WorkshopShift.Vehicles[i]) + $"  (${ShiftRun.BasePayouts[i]})");
                }
                Key("Tool shop", () => shift.Open(WorkshopShift.Page.Shop), WorkshopLocale.Tr("Tool shop", "工具商店"));
                Key("Back", shift.Back);
            }

            if (!string.IsNullOrEmpty(shift.Notice)) evidence.text = WorkshopMenuText.Display(shift.Notice);

            // Layout media / body inset & button grid cleanly based on page type and button count
            LayoutStandardElements(page, run, inspecting, guiding, controls, pause, confirm);
        }

        void LayoutStandardElements(WorkshopShift.Page page, ShiftRun run, bool inspecting, bool guiding, bool controls, bool pause, bool confirm)
        {
            float leftEdge = -BoardW * 0.5f + PadX;
            int rows = (count + 1) / 2;

            // Compute button grid geometry
            float colGap = 0.024f;
            float keyW = (InnerW - colGap) * 0.5f;
            float keyH = rows >= 5 ? 0.044f : rows == 4 ? 0.048f : rows == 3 ? 0.052f : 0.058f;
            float rowGap = rows >= 5 ? 0.010f : 0.013f;
            float footerTop = -BoardH * 0.5f + (pause || confirm ? 0.046f : 0.068f);

            float gridTop;
            if (pause)
            {
                keyH = 0.052f;
                rowGap = 0.014f;
                gridTop = 0.088f;
            }
            else if (confirm)
            {
                keyH = 0.064f;
                gridTop = -0.072f;
            }
            else
            {
                float gridH = rows * keyH + Mathf.Max(0, rows - 1) * rowGap;
                gridTop = footerTop + gridH;
            }

            // Configure content inset box above button grid
            float insetTop = BoardH * 0.5f - 0.138f;
            float insetBot = pause ? 0.106f : (confirm ? -0.045f : gridTop + 0.018f);
            float insetH = Mathf.Max(0.058f, insetTop - insetBot);
            float insetCenterY = (insetTop + insetBot) * 0.5f;

            bool showInset = !pause && insetH >= 0.065f;
            instrumentInset.SetActive(showInset);
            if (showInset)
            {
                instrumentInset.transform.localPosition = new Vector3(0f, insetCenterY, 0.010f);
                ResizeGlassCard(instrumentInset, InnerW, insetH, 0.014f, 0.0015f);
            }

            // Video / Live Optics feed
            screen.SetActive(inspecting || guiding);
            if (inspecting) videoMaterial.mainTexture = shift.Inspection.Feed;
            if (guiding) videoMaterial.mainTexture = guide.Feed;
            if (inspecting || guiding)
            {
                float maxVidH = Mathf.Max(0.18f, insetH - 0.052f);
                float vidH = Mathf.Min(maxVidH, 0.285f);
                float vidW = guiding ? vidH * (16f / 9f) : vidH * 1.65f;
                if (vidW > InnerW - 0.032f) { vidW = InnerW - 0.032f; vidH = vidW / (guiding ? 16f / 9f : 1.65f); }
                float vidY = insetTop - 0.014f - vidH * 0.5f;
                screen.transform.localPosition = new Vector3(0f, vidY, 0.002f);
                screen.transform.localScale = new Vector3(vidW, vidH, 1f);
                ApplyVideoMetrics(screen.GetComponent<Renderer>(), vidW, vidH, 0.012f, 0.0020f, GlassBorderBright, 0.08f);
            }

            // Body & evidence text positioning
            body.gameObject.SetActive(!inspecting && !guiding);
            float bodyW = controls ? InnerW * 0.56f : InnerW - 0.038f;
            bool hasEvidence = !string.IsNullOrEmpty(evidence.text);

            if (pause)
            {
                body.rectTransform.localPosition = new Vector3(leftEdge, insetTop - 0.020f, -0.004f);
                body.rectTransform.sizeDelta = new Vector2(InnerW, 0.036f);
                evidence.rectTransform.localPosition = new Vector3(leftEdge, -0.238f, -0.004f);
                evidence.rectTransform.sizeDelta = new Vector2(InnerW, 0.030f);
            }
            else if (inspecting || guiding)
            {
                evidence.rectTransform.localPosition = new Vector3(leftEdge + 0.018f, insetBot + 0.022f, -0.004f);
                evidence.rectTransform.sizeDelta = new Vector2(InnerW - 0.036f, 0.034f);
                evidence.color = TextTeal;
            }
            else
            {
                float evH = hasEvidence ? Mathf.Min(0.042f, insetH * 0.34f) : 0f;
                float bodyAreaH = Mathf.Max(0.038f, insetH - evH - 0.024f);
                float bodyCenterY = insetTop - 0.012f - bodyAreaH * 0.5f;
                body.rectTransform.localPosition = new Vector3(leftEdge + 0.018f, bodyCenterY, -0.004f);
                body.rectTransform.sizeDelta = new Vector2(bodyW, bodyAreaH);
                evidence.rectTransform.localPosition = new Vector3(leftEdge + 0.018f, insetBot + evH * 0.5f + 0.008f, -0.004f);
                evidence.rectTransform.sizeDelta = new Vector2(InnerW - 0.036f, Mathf.Max(0.026f, evH));
            }

            // Position & style buttons
            float keyRadius = Mathf.Min(0.012f, keyH * 0.28f);
            float iconSize = Mathf.Clamp(keyH * 0.44f, 0.018f, 0.026f);

            for (int i = 0; i < buttons.Length; i++)
            {
                bool on = i < count;
                var key = buttons[i].GetComponent<WorkshopPushButton>();
                if (on && buttons[i].name != keyNames[i]) key.ClearPointerState();
                if (on) buttons[i].name = keyNames[i];
                buttons[i].SetActive(on);
                buttonText[i].gameObject.SetActive(on);
                buttonIcons[i].SetActive(on);
                if (!on) { actions[i] = null; continue; }

                int rowIdx = i / 2;
                int colIdx = i % 2;
                bool singleLast = (i == count - 1) && (colIdx == 0) && !pause && count > 2 && count % 2 == 1;
                float thisW = singleLast ? InnerW : keyW;
                float x = singleLast ? 0f : (colIdx == 0 ? -(keyW + colGap) * 0.5f : (keyW + colGap) * 0.5f);

                float y;
                if (pause)
                    y = i >= 6 ? -0.172f : 0.068f - rowIdx * (keyH + rowGap);
                else if (confirm)
                    y = -0.118f;
                else
                    y = gridTop - keyH * 0.5f - rowIdx * (keyH + rowGap);

                buttons[i].transform.localPosition = new Vector3(x, y, 0.003f);
                ResizeGlassCard(buttons[i], thisW, keyH, keyRadius, 0.0016f);

                bool chinese = keyNames[i] == "Chinese" || (keyNames[i] == "Toggle language" && !WorkshopLocale.Chinese);
                bool languageSelected = keyNames[i] == "Chinese" && WorkshopLocale.Chinese ||
                                        keyNames[i] == "English" && !WorkshopLocale.Chinese;
                bool ticketSelected = page == WorkshopShift.Page.Intake && keyNames[i] == "Ticket " + shift.SelectedTicket;
                bool upgradeOwned = page == WorkshopShift.Page.Shop && i < ShiftRun.UpgradeCount && run.HasUpgrade((ToolUpgrade)i);
                bool marked = languageSelected || ticketSelected || upgradeOwned;

                bool isDanger = (pause && keyNames[i].StartsWith("Restart", StringComparison.Ordinal)) ||
                                (confirm && i > 0) ||
                                (pause && keyNames[i] == "Main menu");
                bool isPrimary = (!confirm && page != WorkshopShift.Page.Shop && i == 0) ||
                                 (confirm && i == 0) ||
                                 (page == WorkshopShift.Page.Shop && i < ShiftRun.UpgradeCount && run.CanBuyUpgrade((ToolUpgrade)i));
                bool isQuiet = page == WorkshopShift.Page.Shop && i < ShiftRun.UpgradeCount && !run.HasUpgrade((ToolUpgrade)i) && !run.CanBuyUpgrade((ToolUpgrade)i);

                GlassButtonRole role = isPrimary ? GlassButtonRole.Primary
                    : isDanger ? GlassButtonRole.Danger
                    : marked ? GlassButtonRole.Selected
                    : isQuiet ? GlassButtonRole.Subtle
                    : GlassButtonRole.Secondary;

                ApplyLocaleFont(buttonText[i], chinese);

                UiIcon icon = ResolveButtonIcon(keyNames[i], upgradeOwned);
                float iconOffsetX = -thisW * 0.5f + 0.028f;
                buttonIcons[i].transform.localPosition = new Vector3(x + iconOffsetX, y, -0.002f);
                buttonIcons[i].transform.localScale = new Vector3(iconSize, iconSize, 1f);
                SetIcon(buttonIcons[i], icon, isPrimary ? InkDark : marked ? TextTeal : isDanger ? TextDanger : TextSecondary);

                float labelLeft = icon != UiIcon.None ? (-thisW * 0.5f + 0.052f) : (-thisW * 0.5f + 0.022f);
                buttonText[i].rectTransform.localPosition = new Vector3(x + labelLeft, y, -0.004f);
                buttonText[i].rectTransform.sizeDelta = new Vector2(thisW - (labelLeft + thisW * 0.5f) - 0.018f, keyH * 0.78f);

                key.StyleGlass(buttonText[i], thisW, keyH, keyRadius, role, marked, icon != UiIcon.None ? buttonIcons[i] : null);
            }
        }

        static UiIcon ResolveButtonIcon(string keyName, bool upgradeOwned)
        {
            if (upgradeOwned) return UiIcon.Check;
            if (string.IsNullOrEmpty(keyName)) return UiIcon.ChevronRight;
            if (keyName == "Resume" || keyName == "Accept work order" || keyName == "Keep working" || keyName == "Next vehicle") return UiIcon.Play;
            if (keyName == "Settings") return UiIcon.Settings;
            if (keyName == "Controls" || keyName == "Front face" || keyName == "Inner face") return UiIcon.Gamepad;
            if (keyName == "Back" || keyName == "Back to jobs" || keyName == "Return to bay") return UiIcon.Back;
            if (keyName == "Close") return UiIcon.Close;
            if (keyName == "Main menu" || keyName == "Leave workshop") return UiIcon.Exit;
            if (keyName.StartsWith("Restart", StringComparison.Ordinal) || keyName == "Replay" || keyName.StartsWith("Repair again", StringComparison.Ordinal)) return UiIcon.Reset;
            if (keyName == "English" || keyName == "Chinese" || keyName == "Toggle language") return UiIcon.Globe;
            if (keyName == "Tool shop") return UiIcon.Shop;
            if (keyName == "Watch guide") return UiIcon.Video;
            if (keyName == "Inspect part" || keyName == "Oblique" || keyName == "Top" || keyName == "Side") return UiIcon.Eye;
            if (keyName == "Hand over") return UiIcon.Check;
            if (keyName == "Show me") return UiIcon.Tips;
            if (keyName.StartsWith("Ticket ", StringComparison.Ordinal) || keyName == "Vehicles" || keyName == "Work orders") return UiIcon.Car;
            if (keyName.StartsWith("Upgrade ", StringComparison.Ordinal)) return UiIcon.Wrench;
            return UiIcon.Station;
        }

        void ShowMenuView(bool show)
        {
            if (show == MenuVisible) return;
            var workshop = gameObject.scene;
            if (show)
            {
                var headCamera = shift.Player.Head.GetComponent<Camera>();
                if (!headCamera) return;
                if (!menuScene.IsValid()) menuScene = SceneManager.CreateScene("Pause Menu");
                root.SetParent(null, true);
                SceneManager.MoveGameObjectToScene(root.gameObject, menuScene);

                baseCamera = headCamera;
                cameraMask = headCamera.cullingMask;
                var baseData = headCamera.GetUniversalAdditionalCameraData();
                if (!overlayCamera)
                {
                    var view = WorkshopProps.Node(headCamera.transform, "Workshop menu overlay", Vector3.zero);
                    overlayCamera = view.AddComponent<Camera>();
                    var overlay = overlayCamera.GetUniversalAdditionalCameraData();
                    overlay.renderType = CameraRenderType.Overlay;
                    overlay.renderShadows = false;
                    overlay.renderPostProcessing = false;
                }
                overlayCamera.CopyFrom(headCamera);
                overlayCamera.cullingMask = WorkshopMenuStyle.Mask;
                overlayCamera.enabled = true;
                headCamera.cullingMask = cameraMask & ~WorkshopMenuStyle.Mask;
                if (!baseData.cameraStack.Contains(overlayCamera))
                    baseData.cameraStack.Add(overlayCamera);
            }
            else
            {
                RestoreCamera();
                if (menuScene.IsValid() && SceneManager.GetActiveScene() == menuScene && workshop.isLoaded)
                    SceneManager.SetActiveScene(workshop);
                if (root && workshop.isLoaded)
                {
                    SceneManager.MoveGameObjectToScene(root.gameObject, workshop);
                    root.SetParent(transform, true);
                }
            }
        }

        void RestoreCamera()
        {
            if (!baseCamera) return;
            baseCamera.cullingMask = cameraMask;
            if (overlayCamera)
            {
                baseCamera.GetUniversalAdditionalCameraData().cameraStack.Remove(overlayCamera);
                overlayCamera.enabled = false;
            }
            baseCamera = null;
        }

        void OnDestroy()
        {
            RestoreCamera();
            if (overlayCamera) Destroy(overlayCamera.gameObject);
            if (menuScene.IsValid() && menuScene.isLoaded && SceneManager.sceneCount > 1)
                SceneManager.UnloadSceneAsync(menuScene);
            if (videoMaterial) Destroy(videoMaterial);
        }
    }
}
