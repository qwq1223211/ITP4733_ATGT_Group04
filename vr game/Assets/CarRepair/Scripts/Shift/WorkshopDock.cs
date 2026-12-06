using System;
using TMPro;
using UnityEngine;
using static CarRepair.WorkshopMenuStyle;

namespace CarRepair
{
    /// <summary>Spatial Glass shortcut dock and live goal banner floating cleanly above the rolling service cart.</summary>
    [Serializable]
    internal sealed class WorkshopDock
    {
        WorkshopShift shift;
        Transform root;
        Transform benchOptics;
        GameObject goalCard, goalDot;
        TextMeshPro goalText, lensLabel;
        readonly GameObject[] keyIcons = new GameObject[2];
        readonly TextMeshPro[] legends = new TextMeshPro[2];
        readonly GameObject[] keys = new GameObject[2];
        readonly GameObject[] lamps = new GameObject[3];
        [NonSerialized] Action[] presses;
        WorkshopPushButton lensButton;
        readonly UiIcon[] currentIcons = new UiIcon[2];

        const float DockW = 0.34f;
        const float DockH = 0.118f;
        const float KeyW = 0.148f;
        const float KeyH = 0.072f;
        const float GoalW = 0.42f;
        const float GoalH = 0.066f;
        static readonly Color32 DockDeepTop = new Color32(10, 17, 25, 244);
        static readonly Color32 DockDeepBot = new Color32(6, 11, 17, 248);

        public WorkshopDock(WorkshopShift owner)
        {
            shift = owner;

            // Bench live inspection shortcut pill
            benchOptics = WorkshopProps.Node(owner.Bench, "Bench inspection control", new Vector3(.02f, -.040f, -.446f)).transform;
            benchOptics.localRotation = Quaternion.Euler(32f, 0, 0);
            var lensKey = GlassCard(benchOptics, "Inspect workpiece", Vector3.zero, 0.156f, 0.056f, 0.014f,
                BtnSecTop, BtnSecBot, GlassBorderBright, 0.0018f, 0.008f, 0.30f, 0.08f, true, 0f, null, GlassLayer.Control);
            var lensIcon = IconQuad(benchOptics, "Inspect Icon", new Vector3(-0.048f, 0f, -0.003f), 0.024f, UiIcon.Eye, TextTeal);
            lensLabel = CreateText(benchOptics, "Inspect Label", new Vector3(-0.024f, 0f, -0.004f),
                0.095f, 0.036f, 0.017f, TextPrimary, TextAlignmentOptions.MidlineLeft, false, true);
            lensLabel.text = WorkshopLocale.Tr("Inspect", "检查零件");
            lensButton = WorkshopProps.Button(lensKey, null);
            lensButton.StyleGlass(lensLabel, 0.156f, 0.056f, 0.014f, GlassButtonRole.Secondary, false, lensIcon);
            benchOptics.gameObject.SetActive(false);

            // Cart floating Spatial Glass dock
            root = WorkshopProps.Node(owner.transform, "Service cart controls", Vector3.zero).transform;

            // Main dock glass housing (deep smoked backing so wall signs behind the cart never bleed through)
            GlassCard(root, "Dock Glass Housing", new Vector3(0f, 0f, 0.014f),
                DockW, DockH, 0.018f,
                DockDeepTop, DockDeepBot, GlassBorderBright, 0.0018f,
                0.012f, 0.36f, 0.07f, false, 0f, null, GlassLayer.Shell);

            // Live goal pill card floating cleanly above dock
            goalCard = GlassCard(root, "Live goal card", new Vector3(0f, 0.106f, 0.012f),
                GoalW, GoalH, 0.015f,
                DockDeepTop, DockDeepBot, BtnSelectedBorder, 0.0018f,
                0.010f, 0.34f, 0.06f, false, 0.90f, (Color)TealAccent, GlassLayer.Shell);
            goalDot = GlassCard(root, "Live goal dot", new Vector3(-GoalW * 0.5f + 0.022f, 0.104f, 0.004f),
                0.009f, 0.009f, 0.0045f, TealAccent, TealAccent, Color.white * 0.5f, 0.0006f, 0f, 0f, 0f, false, 0f, null, GlassLayer.Accent);
            goalText = CreateText(root, "Live goal text", new Vector3(-GoalW * 0.5f + 0.038f, 0.104f, -0.003f),
                GoalW - 0.054f, GoalH * 0.78f, 0.015f, TextPrimary, TextAlignmentOptions.MidlineLeft, true, true);

            // 3 sleek pill completion lamps along top of dock
            for (int i = 0; i < 3; i++)
            {
                lamps[i] = GlassCard(root, "Completed vehicle " + (i + 1),
                    new Vector3((i - 1) * 0.034f, 0.044f, 0.006f),
                    0.026f, 0.0065f, 0.0032f, GlassSubCardTop, GlassSubCardBot, GlassBorder, 0.0008f, 0f, 0f, 0f, false, 0f, null, GlassLayer.Accent);
            }

            // 2 rounded glass shortcut buttons
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? -0.080f : 0.080f;
                float y = -0.010f;
                var key = GlassCard(root, "Control", new Vector3(x, y, 0.004f),
                    KeyW, KeyH, 0.013f,
                    i == 0 ? BtnPrimaryTop : BtnSecTop,
                    i == 0 ? BtnPrimaryBot : BtnSecBot,
                    GlassBorder, 0.0016f, 0f, 0f, 0.08f, true, 0f, null, GlassLayer.Control);
                keys[i] = key;
                WorkshopProps.Button(key, null);

                keyIcons[i] = IconQuad(root, "Control icon " + i, new Vector3(x, y + 0.013f, -0.002f), 0.024f, UiIcon.Station, i == 0 ? InkDark : TextPrimary);
                legends[i] = CreateText(root, "Control label " + i, new Vector3(x, y - 0.017f, -0.004f),
                    KeyW * 0.90f, 0.026f, 0.014f, i == 0 ? InkDark : TextPrimary, TextAlignmentOptions.Center, false, true);
            }

            BindControls();
        }

        public void BindControls()
        {
            presses = new Action[keys.Length];
            lensButton.Pressed = () => shift.Open(WorkshopShift.Page.Inspect);
            for (int i = 0; i < keys.Length; i++)
            {
                int index = i;
                keys[i].GetComponent<WorkshopPushButton>().Pressed = () => presses[index]?.Invoke();
            }
        }

        internal void StopStationsRenderGuard() { }

        void Set(int i, string name, UiIcon icon, Action action, string caption = null)
        {
            presses[i] = action;
            keys[i].name = name;
            string zh = name switch
            {
                "Returning sedan" => "返修轿车",
                "Next vehicle" => "下一辆车",
                "Vehicles" => "车辆",
                "Tool shop" => "工具商店",
                "Work orders" => "工单中心",
                "Accept work order" => "签收工单",
                "Hand over" => "交车结账",
                "Return to car" => "回到车旁",
                "Other fender" => "车身另一侧",
                "To bench" => "前往工作台",
                "To cabin" => "前往车厢",
                "To lift" => "前往升降台",
                "To car" => "回到车旁",
                "To wheel" => "前往后轮",
                "Show me" => "操作提示",
                "Stations" => "工位菜单",
                _ => name
            };

            var legend = legends[i];
            ApplyLocaleFont(legend);
            legend.text = caption ?? WorkshopLocale.Tr(name, zh);

            bool isPrimary = i == 0 && action != null;
            if (currentIcons[i] != icon)
            {
                currentIcons[i] = icon;
                SetIcon(keyIcons[i], icon, isPrimary ? InkDark : TextSecondary);
            }
            keys[i].GetComponent<WorkshopPushButton>().StyleGlass(
                legend, KeyW, KeyH, 0.013f,
                isPrimary ? GlassButtonRole.Primary : GlassButtonRole.Secondary,
                false, keyIcons[i]);
        }

        public void Refresh(bool visible)
        {
            root.gameObject.SetActive(visible);
            bool showOptics = visible && shift.Station == ServiceStation.Bench && shift.ActiveJob &&
                shift.ActiveJob.ShowBenchInspection && shift.ActiveJob.InspectTarget;
            benchOptics.gameObject.SetActive(showOptics);
            if (showOptics && lensLabel)
            {
                ApplyLocaleFont(lensLabel);
                lensLabel.text = WorkshopLocale.Tr("Inspect", "检查零件");
            }
            if (!visible) return;
            RefreshGoalBanner();

            bool readyHandover = shift.Run.Verified || (shift.ActiveJob && shift.ActiveJob.ReadyForRecommendedHandover);
            bool showPrimary = shift.View == WorkshopShift.Page.Receipt ||
                readyHandover ||
                (shift.ActiveJob && shift.ActiveJob.ShowDockPrimaryShortcut);
            keys[0].SetActive(showPrimary);
            keyIcons[0].SetActive(showPrimary);
            legends[0].gameObject.SetActive(showPrimary);

            // Center the single right button neatly when primary button is hidden
            float rightX = showPrimary ? 0.080f : 0f;
            float rightW = showPrimary ? KeyW : DockW - 0.036f;
            keys[1].transform.localPosition = new Vector3(rightX, -0.010f, 0.004f);
            ResizeGlassCard(keys[1], rightW, KeyH, 0.013f, 0.0016f);
            keyIcons[1].transform.localPosition = new Vector3(rightX, 0.003f, -0.002f);
            legends[1].rectTransform.localPosition = new Vector3(rightX, -0.027f, -0.004f);
            legends[1].rectTransform.sizeDelta = new Vector2(rightW * 0.90f, 0.026f);

            for (int i = 0; i < 3; i++)
            {
                bool done = shift.Run.HasDelivered(i);
                Color fill = done ? TextGreen : new Color(0.18f, 0.25f, 0.30f, 0.72f);
                Color border = done ? new Color(0.55f, 0.96f, 0.74f, 0.65f) : GlassBorder;
                ApplyGlassProperties(lamps[i].GetComponent<Renderer>(), 0.026f, 0.0065f, 0.0032f, 0.0008f, fill, fill * 0.85f, border, GlassHighlight);
            }

            if (shift.View == WorkshopShift.Page.Receipt)
            {
                if (shift.Run.ShiftComplete) Set(0, "Tool shop", UiIcon.Shop, () => shift.Open(WorkshopShift.Page.Shop));
                else Set(0, "Next vehicle", UiIcon.Play, () => shift.BeginJob(shift.Run.NextRecommendedJob, shift.Run.NextRecommendedJob == 0));
                Set(1, "Work orders", UiIcon.Car, () => shift.Open(WorkshopShift.Page.Intake));
            }
            else
            {
                if (readyHandover) Set(0, "Hand over", UiIcon.Check, shift.HandOver,
                    shift.ActiveJob && shift.ActiveJob.ReadyForMasterRank
                        ? WorkshopLocale.Tr("Hand over (S)", "交车 (S级)")
                        : WorkshopLocale.Tr("Hand over", "交车质检"));
                else if (shift.ActiveJob && shift.ActiveJob.SuggestOtherFender)
                    Set(0, "Other fender", UiIcon.Station, shift.OtherFender);
                else if (shift.ActiveJob && shift.ActiveJob.SuggestedStation.HasValue)
                {
                    var next = shift.ActiveJob.SuggestedStation.Value;
                    string label = next == ServiceStation.Bench ? "To bench" : next == ServiceStation.Cabin ? "To cabin" :
                        next == ServiceStation.Lift ? "To lift" : next == ServiceStation.Hood ? "To car" : "To wheel";
                    Set(0, label, UiIcon.Station, () => shift.GoTo(next));
                }
                else if (shift.ActiveJob && !shift.ActiveJob.ShowDockPrimaryShortcut)
                    Set(0, "", UiIcon.Station, null);
                else
                    Set(0, "Show me", UiIcon.Tips, shift.ShowHint);

                Set(1, "Stations", UiIcon.Settings, () => shift.Open(WorkshopShift.Page.Stations));
                // Re-apply right button glass width after Set()
                keys[1].GetComponent<WorkshopPushButton>().StyleGlass(legends[1], rightW, KeyH, 0.013f, GlassButtonRole.Secondary, false, keyIcons[1]);
            }
        }

        public void RefreshGoalBanner()
        {
            // Keep cart dock gently facing the player's current head position as they walk around the cart
            // so the floating glass panel NEVER appears backwards/mirrored from the opposite side!
            if (root && root.gameObject.activeInHierarchy && shift && shift.Player && shift.Player.Head &&
                shift.Station != ServiceStation.Desk)
            {
                Vector3 headPos = shift.Player.Head.position;
                Vector3 world = root.position;
                Vector3 away = world - new Vector3(headPos.x, Mathf.Clamp(headPos.y, 1.02f, 1.85f), headPos.z);
                if (away.sqrMagnitude > .06f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(away.normalized, Vector3.up);
                    root.rotation = Quaternion.Slerp(root.rotation, targetRot, Mathf.Min(1f, Time.unscaledDeltaTime * 7f));
                }
            }

            if (!goalCard || !goalText) return;
            bool show = shift && shift.ActiveJob && shift.View == WorkshopShift.Page.Work;
            goalCard.SetActive(show);
            goalDot.SetActive(show);
            goalText.gameObject.SetActive(show);
            if (!show) return;

            bool master = shift.Run.Verified || (shift.ActiveJob && shift.ActiveJob.ReadyForMasterRank);
            bool standard = !master && shift.ActiveJob && shift.ActiveJob.ReadyForRecommendedHandover;
            Color accent = master ? TextGreen : standard ? Amber : TextTeal;
            Color border = master ? new Color(0.42f, 0.92f, 0.65f, 0.65f) : standard ? new Color(1f, 0.86f, 0.45f, 0.65f) : BtnSelectedBorder;
            ApplyGlassProperties(goalCard.GetComponent<Renderer>(), GoalW + 0.020f, GoalH + 0.020f, 0.015f, 0.0018f,
                DockDeepTop, DockDeepBot, border, GlassHighlight, 0.010f, 0.34f, 0.06f, 0.90f, accent);
            ApplyGlassProperties(goalDot.GetComponent<Renderer>(), 0.009f, 0.009f, 0.0045f, 0.0006f,
                accent, accent, Color.white * 0.5f, GlassHighlight);

            ApplyLocaleFont(goalText);
            goalText.color = master ? TextGreen : standard ? TextAmber : TextPrimary;
            string custom = shift.ActiveJob ? shift.ActiveJob.GetGoalSummary() : null;
            string summary = !string.IsNullOrEmpty(custom)
                ? custom
                : master
                    ? WorkshopLocale.Tr("ALL DONE — Press HAND OVER below", "全部完成 — 点击下方「交车结账」")
                    : WorkshopMenuText.Display(shift.Objective);
            if (goalText.text != summary) goalText.text = summary;
        }

        public void Park(Vector3 floor, Vector3 forward)
        {
            var head = shift.Player.Head;
            Vector3 world = shift.Station == ServiceStation.Desk ? floor + forward * .59f + Vector3.up * 1.06f :
                shift.Cart.TransformPoint(new Vector3(-.30f, 1.04f, .56f));
            var eye = head ? new Vector3(floor.x, Mathf.Clamp(head.position.y, 1.05f, 1.85f), floor.z) : floor + Vector3.up * 1.5f;
            var face = world - eye;
            if (face.sqrMagnitude < .001f) face = forward;
            root.SetPositionAndRotation(world, Quaternion.LookRotation(face, Vector3.up));
        }

        public Transform PrimaryKey => keys[0].transform;
        public bool Owns(Transform item) => item && item.IsChildOf(root);
    }
}
