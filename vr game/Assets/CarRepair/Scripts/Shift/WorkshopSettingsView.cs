using System;
using TMPro;
using UnityEngine;
using static CarRepair.WorkshopMenuStyle;

namespace CarRepair
{
    /// <summary>Shared 3-tab Modern Automotive Glass Settings view used in both Start Screen and In-Game WorkshopBoard.</summary>
    internal sealed class WorkshopSettingsView
    {
        const int TabCount = 3;
        const int MaxRows = 4;

        public GameObject Root { get; }

        readonly WorkshopShift shift;
        readonly Action onBack;
        readonly Action onChanged;
        readonly float width, height;

        int activeTab;
        string localNotice = "";

        // Sidebar
        readonly GameObject[] tabButtons = new GameObject[TabCount];
        readonly GameObject[] tabIcons = new GameObject[TabCount];
        readonly TextMeshPro[] tabLabels = new TextMeshPro[TabCount];
        readonly TextMeshPro sidebarHeader;
        readonly GameObject backBtn, backIcon;
        readonly TextMeshPro backLabel;

        // Content header & footer
        readonly TextMeshPro sectionTitle, sectionDesc, statusLabel;

        // Rows
        sealed class SettingRow
        {
            public GameObject Card;
            public WorkshopPushButton Button;
            public GameObject IconBadge, Icon;
            public TextMeshPro Title, Subtitle;
            public ToggleVisual Toggle;
            public GameObject Pill;
            public TextMeshPro PillText;
            public GameObject MinusBtn, PlusBtn, MinusIcon, PlusIcon, StepperReadout;
            public TextMeshPro StepperText;
            public float CardW, CardH, CardR;
            public Action RowAction, MinusAction, PlusAction;
        }

        readonly SettingRow[] rows = new SettingRow[MaxRows];

        public WorkshopSettingsView(Transform parent, float panelWidth, float panelHeight, WorkshopShift ownerShift, Action backAction, Action changedAction = null)
        {
            shift = ownerShift;
            onBack = backAction;
            onChanged = changedAction;
            width = panelWidth;
            height = panelHeight;

            Root = WorkshopProps.Node(parent, "Settings View", Vector3.zero);

            float padX = width * 0.036f;
            float padY = height * 0.055f;
            float innerW = width - padX * 2f;
            float innerH = height - padY * 2f;

            float sideW = innerW * 0.275f;
            float gapX = innerW * 0.028f;
            float contentW = innerW - sideW - gapX;

            float leftEdge = -width * 0.5f + padX;
            float sideCenterX = leftEdge + sideW * 0.5f;
            float contentLeft = leftEdge + sideW + gapX;
            float contentCenterX = contentLeft + contentW * 0.5f;

            // Left frosted sidebar card
            GlassCard(Root.transform, "Settings Sidebar", new Vector3(sideCenterX, 0f, 0.008f),
                sideW, innerH, Mathf.Min(0.018f, sideW * 0.08f),
                GlassSidebarTop, GlassSidebarBot, GlassBorder, 0.0018f, 0f, 0f, 0.04f, false, 0f, null, GlassLayer.SubCard);

            float topY = innerH * 0.5f;
            float botY = -innerH * 0.5f;

            sidebarHeader = CreateText(Root.transform, "Sidebar Header",
                new Vector3(leftEdge + sideW * 0.09f, topY - innerH * 0.075f, -0.004f),
                sideW * 0.82f, innerH * 0.06f, height * 0.026f, TextAmber,
                TextAlignmentOptions.MidlineLeft, false, true, 6f);

            // 3 Navigation Tabs
            float tabH = innerH * 0.145f;
            float tabW = sideW * 0.88f;
            float tabGap = innerH * 0.026f;
            float tabStartY = topY - innerH * 0.205f;
            UiIcon[] icons = { UiIcon.Gamepad, UiIcon.Belt, UiIcon.VolumeOn };

            for (int i = 0; i < TabCount; i++)
            {
                int tabIndex = i;
                float y = tabStartY - i * (tabH + tabGap);
                var btn = GlassCard(Root.transform, "Settings Tab " + i, new Vector3(sideCenterX, y, 0.003f),
                    tabW, tabH, Mathf.Min(0.012f, tabH * 0.28f),
                    BtnSubtleTop, BtnSubtleBot, GlassBorder, 0.0016f, 0f, 0f, 0.05f, true, 0f, null, GlassLayer.Control);
                var push = WorkshopProps.Button(btn, () => SelectTab(tabIndex));

                float iconSize = tabH * 0.44f;
                var ic = IconQuad(Root.transform, "Tab Icon " + i,
                    new Vector3(sideCenterX - tabW * 0.36f, y, -0.002f), iconSize, icons[i], TextSecondary);
                var lbl = CreateText(Root.transform, "Tab Label " + i,
                    new Vector3(sideCenterX - tabW * 0.22f, y, -0.004f),
                    tabW * 0.68f, tabH * 0.72f, height * 0.036f, TextPrimary,
                    TextAlignmentOptions.MidlineLeft, false, true);

                tabButtons[i] = btn;
                tabIcons[i] = ic;
                tabLabels[i] = lbl;
                push.StyleGlass(lbl, tabW, tabH, Mathf.Min(0.012f, tabH * 0.28f), GlassButtonRole.Tab, i == 0, ic);
            }

            // Sidebar bottom Back button
            float backH = innerH * 0.135f;
            float backY = botY + backH * 0.5f + innerH * 0.045f;
            backBtn = GlassCard(Root.transform, "Back", new Vector3(sideCenterX, backY, 0.003f),
                tabW, backH, Mathf.Min(0.012f, backH * 0.30f),
                BtnSecTop, BtnSecBot, GlassBorder, 0.0018f, 0f, 0f, 0.06f, true, 0f, null, GlassLayer.Control);
            var backPush = WorkshopProps.Button(backBtn, () => onBack?.Invoke());
            backIcon = IconQuad(Root.transform, "Back Icon",
                new Vector3(sideCenterX - tabW * 0.34f, backY, -0.002f), backH * 0.44f, UiIcon.Back, TextSecondary);
            backLabel = CreateText(Root.transform, "Back Label",
                new Vector3(sideCenterX - tabW * 0.20f, backY, -0.004f),
                tabW * 0.66f, backH * 0.70f, height * 0.036f, TextPrimary,
                TextAlignmentOptions.MidlineLeft, false, true);
            backPush.StyleGlass(backLabel, tabW, backH, Mathf.Min(0.012f, backH * 0.30f), GlassButtonRole.Secondary, false, backIcon);

            // Right content area header
            sectionTitle = CreateText(Root.transform, "Section Title",
                new Vector3(contentLeft + contentW * 0.015f, topY - innerH * 0.055f, -0.004f),
                contentW * 0.96f, innerH * 0.09f, height * 0.054f, TextPrimary,
                TextAlignmentOptions.MidlineLeft, false, true);
            sectionDesc = CreateText(Root.transform, "Section Desc",
                new Vector3(contentLeft + contentW * 0.015f, topY - innerH * 0.125f, -0.004f),
                contentW * 0.96f, innerH * 0.055f, height * 0.029f, TextSecondary,
                TextAlignmentOptions.MidlineLeft, false, false);

            // Subtle header divider
            GlassCard(Root.transform, "Section Divider",
                new Vector3(contentCenterX, topY - innerH * 0.168f, 0.006f),
                contentW, 0.0018f, 0.0009f, GlassDivider, GlassDivider, GlassDivider, 0f, 0f, 0f, 0f, false, 0f, null, GlassLayer.SubCard);

            // 4 setting rows
            float rowsTop = topY - innerH * 0.205f;
            float rowsBot = botY + innerH * 0.075f;
            float rowsSpan = rowsTop - rowsBot;
            float rowGap = rowsSpan * 0.045f;
            float rowH = (rowsSpan - rowGap * (MaxRows - 1)) / MaxRows;
            float rowR = Mathf.Min(0.014f, rowH * 0.24f);

            for (int i = 0; i < MaxRows; i++)
            {
                int slot = i;
                float ry = rowsTop - rowH * 0.5f - i * (rowH + rowGap);
                var row = new SettingRow { CardW = contentW, CardH = rowH, CardR = rowR };

                row.Card = GlassCard(Root.transform, "Setting Row " + i, new Vector3(contentCenterX, ry, 0.003f),
                    contentW, rowH, rowR, GlassSubCardTop, GlassSubCardBot, GlassBorder, 0.0016f, 0f, 0f, 0.05f, true, 0f, null, GlassLayer.Control);
                row.Button = WorkshopProps.Button(row.Card, () => rows[slot].RowAction?.Invoke());

                float badgeS = rowH * 0.58f;
                float badgeX = contentLeft + rowH * 0.48f;
                row.IconBadge = GlassCard(Root.transform, "Row Badge " + i, new Vector3(badgeX, ry, 0.0005f),
                    badgeS, badgeS, badgeS * 0.28f,
                    new Color(0.14f, 0.21f, 0.27f, 0.85f), new Color(0.10f, 0.15f, 0.20f, 0.90f),
                    GlassBorder, 0.0012f, 0f, 0f, 0.04f, false, 0f, null, GlassLayer.Accent);
                row.Icon = IconQuad(Root.transform, "Row Icon " + i,
                    new Vector3(badgeX, ry, -0.002f), badgeS * 0.56f, UiIcon.Settings, TextTeal);

                float textLeft = badgeX + badgeS * 0.5f + contentW * 0.032f;
                float textW = contentW * 0.50f;
                row.Title = CreateText(Root.transform, "Row Title " + i,
                    new Vector3(textLeft, ry + rowH * 0.16f, -0.004f),
                    textW, rowH * 0.42f, height * 0.037f, TextPrimary,
                    TextAlignmentOptions.MidlineLeft, false, true);
                row.Subtitle = CreateText(Root.transform, "Row Subtitle " + i,
                    new Vector3(textLeft, ry - rowH * 0.20f, -0.004f),
                    textW, rowH * 0.36f, height * 0.026f, TextSecondary,
                    TextAlignmentOptions.MidlineLeft, false, false);

                // Right-aligned Toggle Switch
                float rightAnchor = contentLeft + contentW - contentW * 0.045f;
                float togH = rowH * 0.40f;
                float togW = togH * 1.92f;
                row.Toggle = CreateToggle(Root.transform, new Vector3(rightAnchor - togW * 0.5f, ry, -0.0005f), togW, togH);

                // Right-aligned Segmented Value Pill
                float pillW = contentW * 0.285f;
                float pillH = rowH * 0.52f;
                float pillX = rightAnchor - pillW * 0.5f;
                row.Pill = GlassCard(Root.transform, "Row Pill " + i, new Vector3(pillX, ry, 0.0002f),
                    pillW, pillH, pillH * 0.45f,
                    BtnSelectedTop, BtnSelectedBot, BtnSelectedBorder, 0.0015f, 0f, 0f, 0.05f, false, 0f, null, GlassLayer.Accent);
                row.PillText = CreateText(Root.transform, "Row Pill Text " + i,
                    new Vector3(pillX, ry, -0.004f),
                    pillW * 0.88f, pillH * 0.78f, height * 0.031f, TextPrimary,
                    TextAlignmentOptions.Center, false, true);

                // Right-aligned Stepper (- value +)
                float stepBtnS = rowH * 0.52f;
                float stepValW = contentW * 0.135f;
                float stepGap = contentW * 0.014f;
                float plusX = rightAnchor - stepBtnS * 0.5f;
                float valX = plusX - stepBtnS * 0.5f - stepGap - stepValW * 0.5f;
                float minusX = valX - stepValW * 0.5f - stepGap - stepBtnS * 0.5f;

                row.MinusBtn = GlassCard(Root.transform, "Stepper Minus " + i, new Vector3(minusX, ry, -0.0005f),
                    stepBtnS, stepBtnS, stepBtnS * 0.30f,
                    BtnSecTop, BtnSecBot, GlassBorder, 0.0015f, 0f, 0f, 0.06f, true, 0f, null, GlassLayer.Accent);
                row.MinusIcon = IconQuad(Root.transform, "Minus Icon " + i,
                    new Vector3(minusX, ry, -0.003f), stepBtnS * 0.48f, UiIcon.Minus, TextPrimary);
                WorkshopProps.Button(row.MinusBtn, () => rows[slot].MinusAction?.Invoke())
                    .StyleGlass(null, stepBtnS, stepBtnS, stepBtnS * 0.30f, GlassButtonRole.Secondary, false, row.MinusIcon);

                row.StepperReadout = GlassCard(Root.transform, "Stepper Value " + i, new Vector3(valX, ry, 0.0002f),
                    stepValW, stepBtnS, stepBtnS * 0.30f,
                    GlassSidebarTop, GlassSidebarBot, GlassBorder, 0.0014f, 0f, 0f, 0.03f, false, 0f, null, GlassLayer.Accent);
                row.StepperText = CreateText(Root.transform, "Stepper Text " + i,
                    new Vector3(valX, ry, -0.004f),
                    stepValW * 0.90f, stepBtnS * 0.78f, height * 0.033f, TextAmber,
                    TextAlignmentOptions.Center, false, true);

                row.PlusBtn = GlassCard(Root.transform, "Stepper Plus " + i, new Vector3(plusX, ry, -0.0005f),
                    stepBtnS, stepBtnS, stepBtnS * 0.30f,
                    BtnSecTop, BtnSecBot, GlassBorder, 0.0015f, 0f, 0f, 0.06f, true, 0f, null, GlassLayer.Accent);
                row.PlusIcon = IconQuad(Root.transform, "Plus Icon " + i,
                    new Vector3(plusX, ry, -0.003f), stepBtnS * 0.48f, UiIcon.Plus, TextPrimary);
                WorkshopProps.Button(row.PlusBtn, () => rows[slot].PlusAction?.Invoke())
                    .StyleGlass(null, stepBtnS, stepBtnS, stepBtnS * 0.30f, GlassButtonRole.Secondary, false, row.PlusIcon);

                rows[i] = row;
            }

            // Bottom subtle status line
            statusLabel = CreateText(Root.transform, "Settings Status",
                new Vector3(contentLeft + contentW * 0.015f, botY + innerH * 0.025f, -0.004f),
                contentW * 0.96f, innerH * 0.05f, height * 0.026f, TextTeal,
                TextAlignmentOptions.MidlineLeft, false, false);

            MarkLayer(Root.transform);
            Refresh();
        }

        public void SetVisible(bool visible)
        {
            Root.SetActive(visible);
            if (visible)
            {
                localNotice = "";
                Refresh();
            }
        }

        public void SelectTab(int tab)
        {
            activeTab = Mathf.Clamp(tab, 0, TabCount - 1);
            localNotice = "";
            Refresh();
        }

        public void Rebind()
        {
            for (int i = 0; i < TabCount; i++)
            {
                int idx = i;
                tabButtons[i].GetComponent<WorkshopPushButton>().Pressed = () => SelectTab(idx);
            }
            backBtn.GetComponent<WorkshopPushButton>().Pressed = () => onBack?.Invoke();
            for (int i = 0; i < MaxRows; i++)
            {
                int slot = i;
                rows[i].Button.Pressed = () => rows[slot].RowAction?.Invoke();
                rows[i].MinusBtn.GetComponent<WorkshopPushButton>().Pressed = () => rows[slot].MinusAction?.Invoke();
                rows[i].PlusBtn.GetComponent<WorkshopPushButton>().Pressed = () => rows[slot].PlusAction?.Invoke();
            }
        }

        public void Refresh()
        {
            bool zh = WorkshopLocale.Chinese;

            ApplyLocaleFont(sidebarHeader);
            sidebarHeader.text = zh ? "系统设置" : "SETTINGS";

            string[] tabEn = { "Comfort", "Tools & Belt", "Audio & Lang" };
            string[] tabZh = { "操控舒适", "工具腰带", "音频与语言" };
            for (int i = 0; i < TabCount; i++)
            {
                ApplyLocaleFont(tabLabels[i]);
                tabLabels[i].text = zh ? tabZh[i] : tabEn[i];
                var push = tabButtons[i].GetComponent<WorkshopPushButton>();
                var s = tabButtons[i].transform.localScale;
                push.StyleGlass(tabLabels[i], s.x, s.y, Mathf.Min(0.012f, s.y * 0.28f), GlassButtonRole.Tab, i == activeTab, tabIcons[i]);
            }

            ApplyLocaleFont(backLabel);
            backLabel.text = shift ? (zh ? "返回" : "Back") : (zh ? "返回主菜单" : "Main Menu");

            ApplyLocaleFont(sectionTitle);
            ApplyLocaleFont(sectionDesc);
            ApplyLocaleFont(statusLabel);

            for (int i = 0; i < MaxRows; i++) SetRowVisible(rows[i], false);

            if (activeTab == 0)
            {
                sectionTitle.text = zh ? "操控与舒适度" : "Comfort & Controls";
                sectionDesc.text = zh ? "自定义转向手感、抓握习惯与双手偏好" : "Tune turning feel, grip behavior, and hand dominance";

                bool smooth = GetSmoothTurn();
                BindPillRow(0, "Turn mode", UiIcon.Turn,
                    zh ? "右摇杆转向方式" : "Turning Mode",
                    zh ? "分段转向更防眩晕，平滑转向更沉浸" : "Snap turning reduces motion sickness",
                    smooth ? (zh ? "平滑转向" : "Smooth") : (zh ? "分段 30°" : "Snap 30°"),
                    smooth,
                    () => { SetSmoothTurn(!GetSmoothTurn()); NotifyChanged(); });

                bool toggleGrab = GetToggleGrab();
                BindPillRow(1, "Grip mode", UiIcon.Hand,
                    zh ? "侧握键抓取方式" : "Grip Behavior",
                    zh ? "长按松手即放，切换模式按一下保持抓取" : "Hold continuously or tap once to toggle",
                    toggleGrab ? (zh ? "切换抓握" : "Toggle") : (zh ? "按住抓握" : "Hold"),
                    toggleGrab,
                    () => { SetToggleGrab(!GetToggleGrab()); NotifyChanged(); });

                bool leftHanded = GetLeftHanded();
                BindPillRow(2, "Handedness", UiIcon.Wrench,
                    zh ? "主力惯用手" : "Dominant Hand",
                    zh ? "镜像切换工具腰带左右布局" : "Mirrors belt tool holsters for your preferred hand",
                    leftHanded ? (zh ? "左手惯用" : "Left-Handed") : (zh ? "右手惯用" : "Right-Handed"),
                    leftHanded,
                    () => { SetLeftHanded(!GetLeftHanded()); NotifyChanged(); });

                bool haptics = GetHaptics();
                BindToggleRow(3, "Haptics", UiIcon.Haptics,
                    zh ? "手柄触觉振动" : "Controller Haptics",
                    zh ? "按钮点击、扳手拧紧与零件卡入提供反馈" : "Tactile pulse on clicks, bolts, and part snaps",
                    haptics,
                    () => { SetHaptics(!GetHaptics()); NotifyChanged(); });
            }
            else if (activeTab == 1)
            {
                sectionTitle.text = zh ? "工具与腰带装配" : "Tools & Belt Fit";
                sectionDesc.text = zh ? "调整随身工具口袋位置与松手回位规则" : "Adjust tool holster reach and dropped tool behavior";

                bool naturalDrop = GetNaturalDrop();
                BindPillRow(0, "Tool drop", UiIcon.DropTool,
                    zh ? "工具松手规则" : "Tool Release",
                    zh ? "自然掉落可指向按侧握键隔空吸回，无需弯腰" : "Point & Grip pulls dropped tools straight to hand",
                    naturalDrop ? (zh ? "自然掉落" : "Natural Drop") : (zh ? "自动回位" : "Auto-Holster"),
                    naturalDrop,
                    () => { SetNaturalDrop(!GetNaturalDrop()); NotifyChanged(); });

                bool beltFront = GetBeltFront();
                BindPillRow(1, "Belt pockets", UiIcon.Station,
                    zh ? "腰带口袋朝向" : "Pocket Placement",
                    zh ? "坐姿游玩建议前置口袋，站姿可选侧置口袋" : "Front pockets work great for seated play",
                    beltFront ? (zh ? "前置口袋" : "Front") : (zh ? "侧置口袋" : "Hip Side"),
                    beltFront,
                    () => { SetBeltFront(!GetBeltFront()); NotifyChanged(); });

                float hCm = Mathf.Round(GetBeltHeight() * 100f);
                BindStepperRow(2, "Belt height", UiIcon.Belt,
                    zh ? "腰带高度微调" : "Belt Height",
                    zh ? "抬高或降低工具带，让双手自然下垂即可够到" : "Raise or lower holsters to natural reach",
                    $"+{hCm:0} cm",
                    () => { SetBeltHeight(Mathf.Max(0f, GetBeltHeight() - 0.12f)); NotifyChanged(); },
                    () => { SetBeltHeight(Mathf.Min(0.24f, GetBeltHeight() + 0.12f)); NotifyChanged(); });

                if (shift && shift.Player)
                {
                    BindActionRow(3, "Recall tools", UiIcon.Recall,
                        zh ? "立即召回全部工具" : "Recall All Tools",
                        zh ? "把掉落在地上或车旁的棘轮扳手与照明灯一键收回" : "Return all dropped tools back to your belt instantly",
                        zh ? "立即召回" : "Recall Now",
                        () =>
                        {
                            shift.Player.RecallTools();
                            localNotice = WorkshopLocale.Tr("All dropped tools recalled to belt.", "所有掉落工具已召回归位。");
                            shift.Inform(localNotice);
                            Refresh();
                        });
                }
                else
                {
                    BindActionRow(3, "Reset defaults", UiIcon.Reset,
                        zh ? "恢复默认舒适预设" : "Restore Recommended Defaults",
                        zh ? "将转向、腰带与抓取设置重置为默认推荐配置" : "Reset comfort and tool fit options to factory defaults",
                        zh ? "恢复默认" : "Reset",
                        () =>
                        {
                            SetSmoothTurn(false);
                            SetToggleGrab(false);
                            SetLeftHanded(false);
                            SetNaturalDrop(true);
                            SetBeltFront(false);
                            SetBeltHeight(0f);
                            SetHaptics(true);
                            SetSoundEnabled(true);
                            SetTips(true);
                            localNotice = WorkshopLocale.Tr("Restored default settings.", "已恢复默认推荐设置。");
                            NotifyChanged();
                        });
                }
            }
            else
            {
                sectionTitle.text = zh ? "音频、提示与语言" : "Audio, Tips & Language";
                sectionDesc.text = zh ? "管理车间声景、新手引导与界面显示语言" : "Control workshop audio, guided hints, and display language";

                bool sound = GetSoundEnabled();
                BindToggleRow(0, "Shop sound", sound ? UiIcon.VolumeOn : UiIcon.VolumeOff,
                    zh ? "车间环境与交互音效" : "Workshop Audio",
                    zh ? "环境声、工具棘轮声与清脆界面提示音" : "Ambient bay tone, mechanical clicks, and UI cues",
                    sound,
                    () => { SetSoundEnabled(!GetSoundEnabled()); NotifyChanged(); });

                bool tips = GetTips();
                BindToggleRow(1, "Guided tips", UiIcon.Tips,
                    zh ? "步骤引导提示" : "Guided Hints",
                    zh ? "在工位显示当前待修目标与高亮指引" : "Show active step banners and highlight cues",
                    tips,
                    () => { SetTips(!GetTips()); NotifyChanged(); });

                BindPillRow(2, "Language", UiIcon.Globe,
                    zh ? "界面语言" : "Interface Language",
                    zh ? "即时切换全部菜单、工单与教学字幕语言" : "Switch menus, work orders, and guide captions instantly",
                    zh ? "简体中文" : "English",
                    zh,
                    () => { WorkshopLocale.SetChinese(!WorkshopLocale.Chinese); NotifyChanged(); });

                if (shift && shift.Inspection && shift.Inspection.ExtraDisplay)
                {
                    bool spec = shift.Inspection.Spectating;
                    BindToggleRow(3, "Spectator", UiIcon.Eye,
                        zh ? "外接屏幕观战视角" : "Spectator Display",
                        zh ? "在桌面副屏输出平滑第三人称演示画面" : "Output clean spectator camera on external monitor",
                        spec,
                        () => { shift.Inspection.ToggleSpectator(); NotifyChanged(); });
                }
            }

            string notice = !string.IsNullOrEmpty(localNotice)
                ? localNotice
                : (shift && !string.IsNullOrEmpty(shift.Notice)
                    ? WorkshopMenuText.Display(shift.Notice)
                    : WorkshopLocale.Tr("All changes are saved automatically.", "所有修改均已即时生效并自动保存。"));
            statusLabel.text = notice;
        }

        void NotifyChanged()
        {
            onChanged?.Invoke();
            Refresh();
        }

        void SetRowVisible(SettingRow row, bool visible)
        {
            row.Card.SetActive(visible);
            row.IconBadge.SetActive(visible);
            row.Icon.SetActive(visible);
            row.Title.gameObject.SetActive(visible);
            row.Subtitle.gameObject.SetActive(visible);
            if (!visible)
            {
                row.Toggle.Root.SetActive(false);
                row.Pill.SetActive(false);
                row.PillText.gameObject.SetActive(false);
                row.MinusBtn.SetActive(false);
                row.MinusIcon.SetActive(false);
                row.PlusBtn.SetActive(false);
                row.PlusIcon.SetActive(false);
                row.StepperReadout.SetActive(false);
                row.StepperText.gameObject.SetActive(false);
                row.RowAction = row.MinusAction = row.PlusAction = null;
            }
        }

        void ConfigureRowBase(SettingRow row, string name, UiIcon icon, string titleText, string subText, bool highlightIcon, bool clickableCard)
        {
            SetRowVisible(row, true);
            row.Card.name = name;
            var col = row.Card.GetComponent<Collider>();
            if (col) col.enabled = clickableCard;
            SetIcon(row.Icon, icon, highlightIcon ? TextTeal : TextSecondary);
            ApplyLocaleFont(row.Title);
            ApplyLocaleFont(row.Subtitle);
            row.Title.text = titleText;
            row.Subtitle.text = subText;
            row.Button.StyleGlass(row.Title, row.CardW, row.CardH, row.CardR, GlassButtonRole.ToggleRow, highlightIcon, row.Icon, row.Subtitle);
        }

        void BindToggleRow(int index, string name, UiIcon icon, string titleText, string subText, bool isOn, Action onClick)
        {
            var row = rows[index];
            ConfigureRowBase(row, name, icon, titleText, subText, isOn, true);
            row.RowAction = onClick;
            row.Toggle.Root.SetActive(true);
            row.Toggle.SetState(isOn);
            row.Pill.SetActive(false);
            row.PillText.gameObject.SetActive(false);
            HideStepper(row);
        }

        void BindPillRow(int index, string name, UiIcon icon, string titleText, string subText, string valueText, bool accentState, Action onClick)
        {
            var row = rows[index];
            ConfigureRowBase(row, name, icon, titleText, subText, accentState, true);
            row.RowAction = onClick;
            row.Toggle.Root.SetActive(false);
            row.Pill.SetActive(true);
            row.PillText.gameObject.SetActive(true);
            ApplyLocaleFont(row.PillText, valueText == "简体中文");
            row.PillText.text = valueText;

            var s = row.Pill.transform.localScale;
            ApplyGlassProperties(row.Pill.GetComponent<Renderer>(), s.x, s.y, s.y * 0.45f, 0.0015f,
                accentState ? BtnSelectedTop : BtnSecTop,
                accentState ? BtnSelectedBot : BtnSecBot,
                accentState ? BtnSelectedBorder : GlassBorderBright,
                GlassHighlight, 0f, 0f, 0.05f);
            row.PillText.color = accentState ? TextTeal : TextPrimary;
            HideStepper(row);
        }

        void BindActionRow(int index, string name, UiIcon icon, string titleText, string subText, string actionLabel, Action onClick)
        {
            var row = rows[index];
            ConfigureRowBase(row, name, icon, titleText, subText, false, true);
            row.RowAction = onClick;
            row.Toggle.Root.SetActive(false);
            row.Pill.SetActive(true);
            row.PillText.gameObject.SetActive(true);
            ApplyLocaleFont(row.PillText);
            row.PillText.text = actionLabel;
            var s = row.Pill.transform.localScale;
            ApplyGlassProperties(row.Pill.GetComponent<Renderer>(), s.x, s.y, s.y * 0.45f, 0.0016f,
                BtnPrimaryTop, BtnPrimaryBot, new Color(1f, 0.88f, 0.58f, 0.65f),
                GlassHighlight, 0f, 0f, 0.10f);
            row.PillText.color = InkDark;
            HideStepper(row);
        }

        void BindStepperRow(int index, string name, UiIcon icon, string titleText, string subText, string valueText, Action onMinus, Action onPlus)
        {
            var row = rows[index];
            ConfigureRowBase(row, name, icon, titleText, subText, true, false);
            row.RowAction = null;
            row.MinusAction = onMinus;
            row.PlusAction = onPlus;
            row.Toggle.Root.SetActive(false);
            row.Pill.SetActive(false);
            row.PillText.gameObject.SetActive(false);

            row.MinusBtn.SetActive(true);
            row.MinusIcon.SetActive(true);
            row.PlusBtn.SetActive(true);
            row.PlusIcon.SetActive(true);
            row.StepperReadout.SetActive(true);
            row.StepperText.gameObject.SetActive(true);
            ApplyLocaleFont(row.StepperText);
            row.StepperText.text = valueText;
        }

        static void HideStepper(SettingRow row)
        {
            row.MinusBtn.SetActive(false);
            row.MinusIcon.SetActive(false);
            row.PlusBtn.SetActive(false);
            row.PlusIcon.SetActive(false);
            row.StepperReadout.SetActive(false);
            row.StepperText.gameObject.SetActive(false);
        }

        // Settings read/write bridges (work seamlessly in both Main Menu & active WorkshopShift)
        bool GetSmoothTurn() => shift && shift.Player ? shift.Player.SmoothTurn : WorkshopSettings.SmoothTurn;
        void SetSmoothTurn(bool v) { WorkshopSettings.SmoothTurn = v; if (shift && shift.Player) shift.Player.SmoothTurn = v; }

        bool GetToggleGrab() => shift && shift.Player ? shift.Player.ToggleGrab : WorkshopSettings.ToggleGrab;
        void SetToggleGrab(bool v) { WorkshopSettings.ToggleGrab = v; if (shift && shift.Player) shift.Player.ToggleGrab = v; }

        bool GetLeftHanded() => shift && shift.Player ? shift.Player.LeftHanded : WorkshopSettings.LeftHanded;
        void SetLeftHanded(bool v) { WorkshopSettings.LeftHanded = v; if (shift && shift.Player) shift.Player.LeftHanded = v; }

        bool GetHaptics() => shift && shift.Player ? shift.Player.Haptics : WorkshopSettings.Haptics;
        void SetHaptics(bool v) { WorkshopSettings.Haptics = v; if (shift && shift.Player) shift.Player.Haptics = v; }

        bool GetNaturalDrop() => shift && shift.Player ? shift.Player.NaturalDropTools : WorkshopSettings.NaturalDropTools;
        void SetNaturalDrop(bool v)
        {
            WorkshopSettings.NaturalDropTools = v;
            if (shift && shift.Player)
            {
                shift.Player.NaturalDropTools = v;
                if (!v) shift.Player.RecallTools();
            }
        }

        bool GetBeltFront() => shift && shift.Player ? shift.Player.BeltFront : WorkshopSettings.BeltFront;
        void SetBeltFront(bool v) { WorkshopSettings.BeltFront = v; if (shift && shift.Player) shift.Player.BeltFront = v; }

        float GetBeltHeight() => shift && shift.Player ? shift.Player.BeltHeight : WorkshopSettings.BeltHeight;
        void SetBeltHeight(float v) { WorkshopSettings.BeltHeight = v; if (shift && shift.Player) shift.Player.BeltHeight = WorkshopSettings.BeltHeight; }

        bool GetSoundEnabled() => WorkshopAtmosphere.SoundEnabled;
        void SetSoundEnabled(bool v) { WorkshopSettings.SoundEnabled = v; }

        bool GetTips() => shift ? shift.Tips : WorkshopSettings.Tips;
        void SetTips(bool v)
        {
            WorkshopSettings.Tips = v;
            if (shift && shift.Tips != v) shift.ToggleTips();
        }
    }
}
