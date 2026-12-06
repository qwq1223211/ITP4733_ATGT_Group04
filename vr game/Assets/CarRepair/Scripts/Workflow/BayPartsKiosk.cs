using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    public sealed class PartRequisitionItem
    {
        public string Id { get; }
        public string NameEn { get; }
        public string NameZh { get; }
        public int Cost { get; }
        public bool IsDecoy { get; }
        public Func<bool> IsDispensed { get; }
        public Func<bool> IsInstalled { get; }
        public Func<bool> CanReturn { get; }
        public Action<bool> SetDispensed { get; }

        public PartRequisitionItem(string id, string nameEn, string nameZh, int cost, bool isDecoy,
            Func<bool> isDispensed, Func<bool> isInstalled, Func<bool> canReturn, Action<bool> setDispensed)
        {
            Id = id;
            NameEn = nameEn;
            NameZh = nameZh;
            Cost = cost;
            IsDecoy = isDecoy;
            IsDispensed = isDispensed;
            IsInstalled = isInstalled;
            CanReturn = canReturn;
            SetDispensed = setDispensed;
        }
    }

    /// <summary>
    /// Standing bayside spare-parts requisition kiosk (Resources/WorkshopUI/UiHardware_BayKioskStand).
    /// Eliminates rolling-cart part spoilers: cart NEW slots start empty, players order parts on tab ($0 balance never blocks),
    /// genuine parts appear directly on verified rolling-cart slots, and unused/wrong parts can be returned with 1 click!
    /// </summary>
    public sealed class BayPartsKiosk : IDisposable
    {
        const int MaxButtons = 6;

        readonly WorkshopShift shift;
        readonly WorkshopCartController repo;
        readonly Action stateChanged;
        readonly List<PartRequisitionItem> items = new List<PartRequisitionItem>();
        readonly Dictionary<string, bool> decoyDispensed = new Dictionary<string, bool>();
        readonly Dictionary<string, GameObject> decoyCartons = new Dictionary<string, GameObject>();

        Transform kioskRoot, screenCanvas, utilityShelfAnchor;
        TextMeshPro headerLabel, subHeaderLabel, statusFooterLabel;
        readonly GameObject[] keyBoxes = new GameObject[MaxButtons];
        readonly WorkshopPushButton[] pushButtons = new WorkshopPushButton[MaxButtons];
        readonly TextMeshPro[] keyLabels = new TextMeshPro[MaxButtons];
        string lastStatusMsg;

        public Transform Root => kioskRoot;
        public Transform HintTarget => screenCanvas ? screenCanvas : kioskRoot;
        public IReadOnlyList<PartRequisitionItem> Items => items;

        public int TotalTabCost
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < items.Count; i++)
                    if (items[i].IsDispensed != null && items[i].IsDispensed()) sum += items[i].Cost;
                return sum;
            }
        }

        /// <summary>Cost of any decoy or unmounted spare parts still sitting out unreturned at handover.</summary>
        public int WastedPartsCost
        {
            get
            {
                int waste = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsDispensed == null || !it.IsDispensed()) continue;
                    bool fitted = it.IsInstalled != null && it.IsInstalled();
                    if (it.IsDecoy || !fitted) waste += it.Cost;
                }
                return waste;
            }
        }

        public int WastedPartsCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it.IsDispensed == null || !it.IsDispensed()) continue;
                    bool fitted = it.IsInstalled != null && it.IsInstalled();
                    if (it.IsDecoy || !fitted) count++;
                }
                return count;
            }
        }

        public BayPartsKiosk(WorkshopShift owner, WorkshopCartController cartController,
            Vector3 worldFloorPos, Vector3 worldLookTarget, Action onChanged)
        {
            shift = owner;
            repo = cartController;
            stateChanged = onChanged;
            BuildHardware(worldFloorPos, worldLookTarget);
            WorkshopLocale.Changed += RefreshUI;
        }

        public void AddUnitItem(string id, string nameEn, string nameZh, int cost, ReplaceablePartUnit unit)
        {
            unit?.SetStockDispensed(false);
            items.Add(new PartRequisitionItem(
                id, nameEn, nameZh, cost, isDecoy: false,
                isDispensed: () => unit != null && unit.StockDispensed,
                isInstalled: () => unit != null && unit.NewInstalled,
                canReturn: () => unit != null && unit.CanReturnStock,
                setDispensed: d => unit?.SetStockDispensed(d)));
        }

        public void AddDualUnitKit(string id, string nameEn, string nameZh, int cost,
            ReplaceablePartUnit first, ReplaceablePartUnit second)
        {
            first?.SetStockDispensed(false);
            second?.SetStockDispensed(false);
            items.Add(new PartRequisitionItem(
                id, nameEn, nameZh, cost, isDecoy: false,
                isDispensed: () => (first != null && first.StockDispensed) || (second != null && second.StockDispensed),
                isInstalled: () => (first != null && first.NewInstalled) || (second != null && second.NewInstalled),
                canReturn: () => (first == null || first.CanReturnStock) && (second == null || second.CanReturnStock),
                setDispensed: d =>
                {
                    first?.SetStockDispensed(d);
                    second?.SetStockDispensed(d);
                }));
        }

        public void AddCustomItem(string id, string nameEn, string nameZh, int cost,
            Func<bool> isDispensed, Func<bool> isInstalled, Func<bool> canReturn, Action<bool> setDispensed)
        {
            setDispensed?.Invoke(false);
            items.Add(new PartRequisitionItem(id, nameEn, nameZh, cost, false, isDispensed, isInstalled, canReturn, setDispensed));
        }

        public void AddDecoyItem(string id, string nameEn, string nameZh, int cost)
        {
            decoyDispensed[id] = false;
            items.Add(new PartRequisitionItem(
                id, nameEn, nameZh, cost, isDecoy: true,
                isDispensed: () => decoyDispensed.TryGetValue(id, out bool v) && v,
                isInstalled: () => false,
                canReturn: () => decoyDispensed.TryGetValue(id, out bool v) && v,
                setDispensed: d => SetDecoyBox(id, nameEn, d)));
        }

        /// <summary>Deterministic helper for automated visual audit & unit tests.</summary>
        public bool ToggleItemById(string id)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Id == id)
                {
                    PressSlot(i);
                    return true;
                }
            }
            return false;
        }

        public void DispenseAllGenuineForAudit()
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (!items[i].IsDecoy && (items[i].IsDispensed == null || !items[i].IsDispensed()))
                    items[i].SetDispensed?.Invoke(true);
            }
            RefreshUI();
        }

        void SetDecoyBox(string id, string label, bool dispensed)
        {
            decoyDispensed[id] = dispensed;
            if (!decoyCartons.TryGetValue(id, out var box) || !box)
            {
                if (!dispensed || !utilityShelfAnchor) return;
                int slotIdx = decoyCartons.Count;
                float offsetX = (slotIdx % 2 == 0 ? -.10f : .10f);
                box = Node(utilityShelfAnchor, "Decoy carton " + id, new Vector3(offsetX, .036f, 0f));
                var cMesh = Box(box.transform, "Carton box", Vector3.zero, new Vector3(.15f, .068f, .12f), Color.white);
                cMesh.GetComponent<Collider>().enabled = false;
                cMesh.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;
                var stripe = Box(box.transform, "Label band", new Vector3(0f, .012f, -.061f), new Vector3(.13f, .022f, .002f), WorkshopMenuStyle.Amber);
                stripe.GetComponent<Collider>().enabled = false;
                var cap = Label(box.transform, label, new Vector3(0f, -.014f, -.062f), .010f);
                cap.color = WorkshopMenuStyle.Paper;
                decoyCartons[id] = box;
            }
            box.SetActive(dispensed);
        }

        void BuildHardware(Vector3 worldFloorPos, Vector3 worldLookTarget)
        {
            worldFloorPos.y = 0f;
            kioskRoot = repo.Own(shift.Bay, "Bay spare parts kiosk", Vector3.zero);
            kioskRoot.position = worldFloorPos;

            Vector3 toViewer = Vector3.ProjectOnPlane(worldLookTarget - worldFloorPos, Vector3.up);
            if (toViewer.sqrMagnitude < .001f) toViewer = Vector3.forward;
            toViewer.Normalize();
            kioskRoot.rotation = Quaternion.LookRotation(toViewer, Vector3.up);

            var fbx = OverhaulPartLibrary.SpawnUiHardware("UiHardware_BayKioskStand", kioskRoot, Vector3.zero, Quaternion.identity, 1f);
            if (fbx)
            {
                var headPiv = OverhaulPartLibrary.FindDeep(fbx.transform, "KioskHeadPivot");
                var baseBridge = OverhaulPartLibrary.FindDeep(fbx.transform, "BaseCrossBridge");
                if (headPiv && baseBridge)
                {
                    Vector3 mastDir = (headPiv.position - baseBridge.position).normalized;
                    if (mastDir.sqrMagnitude > 1e-4f && Vector3.Dot(mastDir, Vector3.up) < .99f)
                        fbx.transform.rotation = Quaternion.FromToRotation(mastDir, Vector3.up) * fbx.transform.rotation;
                }

                // Ground the 4 caster wheels flush onto y = 0.000f
                var renderers = fbx.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length > 0)
                {
                    float minY = renderers[0].bounds.min.y;
                    for (int r = 1; r < renderers.Length; r++)
                        if (renderers[r].bounds.min.y < minY) minY = renderers[r].bounds.min.y;
                    fbx.transform.position += Vector3.up * (worldFloorPos.y - minY);
                }

                var scrMesh = headPiv ? OverhaulPartLibrary.FindDeep(headPiv, "ScreenSurface") : OverhaulPartLibrary.FindDeep(fbx.transform, "ScreenSurface");
                var refCanvas = headPiv ? OverhaulPartLibrary.FindDeep(headPiv, "Ref_KioskCanvas") : OverhaulPartLibrary.FindDeep(fbx.transform, "Ref_KioskCanvas");
                var topLed = headPiv ? OverhaulPartLibrary.FindDeep(headPiv, "KioskTopLedStrip") : null;
                var shelf = OverhaulPartLibrary.FindDeep(fbx.transform, "ShelfRubberMat") ?? OverhaulPartLibrary.FindDeep(fbx.transform, "PartsUtilityShelf");

                if (scrMesh && refCanvas)
                {
                    Vector3 scrCenter = scrMesh.GetComponent<Renderer>() ? scrMesh.GetComponent<Renderer>().bounds.center : scrMesh.position;
                    Vector3 outNormal = (refCanvas.position - scrCenter).normalized;
                    Vector3 flatFront = Vector3.ProjectOnPlane(outNormal, Vector3.up);
                    if (flatFront.sqrMagnitude > 1e-4f)
                    {
                        kioskRoot.rotation = Quaternion.FromToRotation(flatFront.normalized, toViewer) * kioskRoot.rotation;
                        // Recompute after rotating stand horizontally to face viewer!
                        scrCenter = scrMesh.GetComponent<Renderer>() ? scrMesh.GetComponent<Renderer>().bounds.center : scrMesh.position;
                        outNormal = (refCanvas.position - scrCenter).normalized;
                    }
                    Vector3 screenUp = topLed
                        ? Vector3.ProjectOnPlane(topLed.position - scrCenter, outNormal).normalized
                        : Vector3.ProjectOnPlane(Vector3.up, outNormal).normalized;
                    if (screenUp.sqrMagnitude < 1e-4f) screenUp = Vector3.up;

                    screenCanvas = Node(kioskRoot, "Kiosk touch screen UI", Vector3.zero).transform;
                    // -Z of screenCanvas faces the viewer along outNormal!
                    screenCanvas.SetPositionAndRotation(scrCenter + outNormal * .006f, Quaternion.LookRotation(-outNormal, screenUp));
                }

                if (shelf)
                {
                    Vector3 shelfTop = shelf.GetComponent<Renderer>() ? shelf.GetComponent<Renderer>().bounds.max : shelf.position;
                    Vector3 shelfCenter = shelf.GetComponent<Renderer>() ? shelf.GetComponent<Renderer>().bounds.center : shelf.position;
                    utilityShelfAnchor = Node(kioskRoot, "Kiosk utility shelf anchor", Vector3.zero).transform;
                    utilityShelfAnchor.SetPositionAndRotation(new Vector3(shelfCenter.x, shelfTop.y + .002f, shelfCenter.z),
                        Quaternion.LookRotation(-toViewer, Vector3.up));
                }
            }

            if (!screenCanvas)
            {
                var col = Box(kioskRoot, "Fallback pedestal", new Vector3(0f, .62f, -.08f), new Vector3(.12f, 1.20f, .08f), Color.gray);
                col.GetComponent<Collider>().enabled = false;
                col.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;
                var head = Node(kioskRoot, "Fallback head", new Vector3(0f, 1.25f, 0f)).transform;
                head.localRotation = Quaternion.Euler(22f, 0f, 0f);
                var bezel = Box(head, "Fallback bezel", new Vector3(0f, 0f, -.016f), new Vector3(.70f, .46f, .028f), Color.black);
                bezel.GetComponent<Collider>().enabled = false;
                bezel.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.BezelCncMat;
                var oled = Box(head, "Fallback oled", Vector3.zero, new Vector3(.66f, .42f, .004f), Color.black);
                oled.GetComponent<Collider>().enabled = false;
                oled.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.ScreenOledMat;
                screenCanvas = Node(head, "Kiosk touch screen UI", new Vector3(0f, 0f, .006f)).transform;
                screenCanvas.localRotation = Quaternion.Euler(0f, 180f, 0f);
                utilityShelfAnchor = Node(kioskRoot, "Kiosk utility shelf anchor", new Vector3(0f, .78f, .04f)).transform;
                utilityShelfAnchor.localRotation = Quaternion.Euler(0f, 180f, 0f);
            }

            // Screen size is 0.68m x 0.44m; -Z faces viewer!
            headerLabel = BuildText(screenCanvas, "Kiosk header", new Vector3(0f, .168f, 0f), new Vector2(.62f, .038f), .020f,
                WorkshopMenuStyle.TealAccent, TextAlignmentOptions.Center, FontStyles.Bold);
            subHeaderLabel = BuildText(screenCanvas, "Kiosk subheader", new Vector3(0f, .128f, 0f), new Vector2(.62f, .032f), .0135f,
                WorkshopMenuStyle.Paper, TextAlignmentOptions.Center, FontStyles.Normal);
            statusFooterLabel = BuildText(screenCanvas, "Kiosk status", new Vector3(0f, -.175f, 0f), new Vector2(.62f, .036f), .0135f,
                WorkshopMenuStyle.Amber, TextAlignmentOptions.Center, FontStyles.Bold);

            // 2 columns x 3 rows of physical bevel buttons
            for (int i = 0; i < MaxButtons; i++)
            {
                float x = (i % 2 == 0) ? -.158f : .158f;
                float y = .052f - (i / 2) * .088f;
                var keyGo = Box(screenCanvas, "Kiosk part key " + i, new Vector3(x, y, -.006f), new Vector3(.292f, .070f, .014f), WorkshopMenuStyle.Charcoal);
                keyGo.SetActive(false);
                keyGo.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
                var col = keyGo.GetComponent<BoxCollider>();
                col.isTrigger = true;
                int captured = i;
                var btn = Button(keyGo, () => PressSlot(captured));
                btn.MaxRayDistance = 3.2f;
                btn.colliders.Clear();
                btn.colliders.Add(col);
                keyBoxes[i] = keyGo;
                pushButtons[i] = btn;

                var lbl = BuildText(screenCanvas, "Kiosk key label " + i, new Vector3(x, y, -.015f), new Vector2(.268f, .060f), .0145f,
                    WorkshopMenuStyle.Paper, TextAlignmentOptions.Center, FontStyles.Bold);
                lbl.gameObject.SetActive(false);
                keyLabels[i] = lbl;
            }
        }

        static TextMeshPro BuildText(Transform parent, string name, Vector3 localPos, Vector2 size, float worldScale,
            Color color, TextAlignmentOptions align, FontStyles style)
        {
            var go = Node(parent, name, localPos);
            var t = go.AddComponent<TextMeshPro>();
            t.rectTransform.sizeDelta = size;
            t.fontSize = worldScale * 10f;
            t.fontSizeMax = t.fontSize;
            t.fontSizeMin = t.fontSize * .52f;
            t.enableAutoSizing = true;
            t.enableWordWrapping = true;
            t.overflowMode = TextOverflowModes.Truncate;
            t.alignment = align;
            t.fontStyle = style;
            t.color = color;
            t.raycastTarget = false;
            WorkshopLocale.Apply(t);
            return t;
        }

        void PressSlot(int index)
        {
            if (index < 0 || index >= items.Count) return;
            if (shift && (shift.Paused || shift.PanelOpen)) return;
            var item = items[index];
            bool dispensed = item.IsDispensed != null && item.IsDispensed();
            string itemTitle = WorkshopLocale.Tr(item.NameEn, item.NameZh);

            if (!dispensed)
            {
                item.SetDispensed?.Invoke(true);
                WorkshopAtmosphere.PlayPurchase(screenCanvas ? screenCanvas.position : kioskRoot.position);
                if (shift && shift.Player) shift.Player.Pulse(screenCanvas, .26f, .04f);
                lastStatusMsg = item.IsDecoy
                    ? WorkshopLocale.Tr($"Dispensed [{itemTitle}] onto Kiosk shelf (Tab +${item.Cost}). Click again to return.",
                        $"已申领【{itemTitle}】至终端置物架（记账 +${item.Cost}），若无需更换可再次点击退库。")
                    : WorkshopLocale.Tr($"✓ Sent [{itemTitle}] to Rolling Cart! (Click again to return if unused)",
                        $"✓【{itemTitle}】已发料至滚动工具车！（未安装前再次点击可免费退库）");
            }
            else if (item.CanReturn == null || item.CanReturn())
            {
                item.SetDispensed?.Invoke(false);
                WorkshopAtmosphere.PlayRatchetClick();
                if (shift && shift.Player) shift.Player.Pulse(screenCanvas, .20f, .035f);
                lastStatusMsg = WorkshopLocale.Tr($"[RETURNED] [{itemTitle}] back in stock (-${item.Cost} waived).",
                    $"【已退库】已将「{itemTitle}」退回备件库（免除 ${item.Cost} 材料费）。");
            }
            else
            {
                lastStatusMsg = WorkshopLocale.Tr($"[{itemTitle}] is currently fitted or held — unmount first to return.",
                    $"【{itemTitle}】已装车或正握在手中——如需退库请先拆回工具车。");
            }

            RefreshUI();
            stateChanged?.Invoke();
        }

        public void RefreshUI()
        {
            if (!headerLabel) return;
            ApplyFont(headerLabel);
            ApplyFont(subHeaderLabel);
            ApplyFont(statusFooterLabel);

            int waste = WastedPartsCost;
            headerLabel.text = WorkshopLocale.Tr(
                $"BAY PARTS KIOSK  ·  TAB ${TotalTabCost}" + (waste > 0 ? $"  (UNUSED ${waste})" : ""),
                $"工位备件申领终端  ·  已领记账 ${TotalTabCost}" + (waste > 0 ? $"（待用/退库 ${waste}）" : ""));
            subHeaderLabel.text = WorkshopLocale.Tr(
                "Fitted repair parts covered by contract · Return unused/wrong parts before handover ($0 fee)",
                "装车正品的材料费由工单全额承担 · 领错或未用备件交车前点击退库免扣损耗费");

            statusFooterLabel.text = !string.IsNullOrEmpty(lastStatusMsg)
                ? lastStatusMsg
                : WorkshopLocale.Tr("Inspect car or scan with Tablet first, then click needed parts below",
                    "建议先实车检查或用随车平板扫描确认故障，再按需点选下方备件发料至工具车");

            for (int i = 0; i < MaxButtons; i++)
            {
                bool active = i < items.Count;
                keyBoxes[i].SetActive(active);
                keyLabels[i].gameObject.SetActive(active);
                if (!active) continue;

                var it = items[i];
                ApplyFont(keyLabels[i]);
                bool disp = it.IsDispensed != null && it.IsDispensed();
                bool inst = it.IsInstalled != null && it.IsInstalled();
                string title = WorkshopLocale.Tr(it.NameEn, it.NameZh);

                var rend = keyBoxes[i].GetComponent<Renderer>();
                if (inst)
                {
                    rend.sharedMaterial = OverhaulPartLibrary.GreenZoneMat;
                    keyLabels[i].color = WorkshopMenuStyle.Paper;
                    keyLabels[i].text = WorkshopLocale.Tr($"{title}\n✓ FITTED ON CAR", $"{title}\n✓ 已装车使用");
                    pushButtons[i].PromptProvider = () => WorkshopLocale.Tr("Already installed on vehicle", "该备件已安装上车");
                }
                else if (disp)
                {
                    rend.sharedMaterial = WorkshopToolModels.SafetyOrange;
                    keyLabels[i].color = WorkshopMenuStyle.Paper;
                    keyLabels[i].text = WorkshopLocale.Tr($"{title}\n[RETURN] -${it.Cost}", $"{title}\n【点击退库】-${it.Cost}");
                    pushButtons[i].PromptProvider = () => WorkshopLocale.Tr($"Trigger · Return {title} to stock", $"扳机 · 将「{title}」退回备件库");
                }
                else
                {
                    rend.sharedMaterial = WorkshopToolModels.DarkGunmetal;
                    keyLabels[i].color = WorkshopMenuStyle.Paper;
                    keyLabels[i].text = $"{title}\n${it.Cost}";
                    pushButtons[i].PromptProvider = () => WorkshopLocale.Tr($"Trigger · Dispense {title} to cart", $"扳机 · 申领「{title}」至工具车");
                }
            }
        }

        static void ApplyFont(TextMeshPro label)
        {
            if (!label) return;
            var font = WorkshopLocale.Chinese && WorkshopLocale.ChineseFont
                ? WorkshopLocale.ChineseFont
                : TMP_Settings.defaultFontAsset;
            if (font && label.font != font) label.font = font;
        }

        public void Dispose()
        {
            WorkshopLocale.Changed -= RefreshUI;
        }
    }
}
