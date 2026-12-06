using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    public sealed class DiagnosticScanZone
    {
        public string Id { get; }
        public string TitleEn { get; }
        public string TitleZh { get; }
        public Func<Vector3> CenterProvider { get; }
        public float Radius { get; }
        public Func<string> ReadoutProvider { get; }
        public Action Scanned { get; }

        public DiagnosticScanZone(string id, string titleEn, string titleZh,
            Func<Vector3> centerProvider, float radius, Func<string> readoutProvider, Action onScanned = null)
        {
            Id = id;
            TitleEn = titleEn;
            TitleZh = titleZh;
            CenterProvider = centerProvider;
            Radius = radius;
            ReadoutProvider = readoutProvider;
            Scanned = onScanned;
        }
    }

    /// <summary>
    /// Handheld ruggedized OBD / service diagnostic tablet mounted on a dedicated magnetic cradle on the rolling cart.
    /// Loads Resources/WorkshopUI/UiHardware_DiagnosticTablet (with procedural fallback), supports 1-hand VR scanning
    /// across vehicle zones by holding Index Trigger (0.50s), and displays live bilingual fault/OK telemetry.
    /// </summary>
    public sealed class DiagnosticTabletController : IDisposable
    {
        const float ScanHoldDuration = .38f;
        const float TabletUniformScale = .42f;

        readonly WorkshopShift shift;
        readonly Func<string> overviewProvider;
        readonly List<DiagnosticScanZone> zones = new List<DiagnosticScanZone>();
        readonly HashSet<string> scannedZoneIds = new HashSet<string>();

        Transform cradleMount, cradleHolster, tabletRoot, screenCanvas;
        Transform progressFill, progressTrack;
        LineRenderer cradleReturnGuide, scanBeam;
        float progressTrackWidth = .216f, progressTrackY = -.048f;
        float lastReleasedTime = -10f, nextScanPulse;
        float dockAutoSnapTimer;
        bool dockPreviewPulse;
        TextMeshPro headerLabel, zoneTitleLabel, bodyLabel, footerLabel;
        string lastHeader, lastZoneTitle, lastBody, lastFooter;
        DiagnosticScanZone activeScannedZone;
        DiagnosticScanZone aimedZone;
        float scanProgress;
        bool scanLatchUntilRelease;

        public WorkshopGrab TabletGrab { get; private set; }
        public Transform CradleAnchor => cradleHolster;
        public int ScannedZoneCount => scannedZoneIds.Count;
        public string LastScannedZoneId => activeScannedZone?.Id;

        public DiagnosticTabletController(WorkshopShift owner, WorkshopCartController repo,
            Func<Transform, Vector3, Action<WorkshopGrab>, WorkshopGrab> makeGrab,
            Func<string> liveOverviewProvider)
        {
            shift = owner;
            overviewProvider = liveOverviewProvider;
            BuildCradleAndTablet(repo, makeGrab);
            WorkshopLocale.Changed += RefreshScreenText;
            RefreshScreenText();
        }

        public void AddZone(DiagnosticScanZone zone)
        {
            if (zone != null) zones.Add(zone);
        }

        public bool HasScanned(string id) => !string.IsNullOrEmpty(id) && scannedZoneIds.Contains(id);

        /// <summary>Deterministic helper for Play Mode visual verification and automated tests.</summary>
        public void ScanZoneImmediate(string id)
        {
            for (int i = 0; i < zones.Count; i++)
            {
                if (zones[i].Id == id)
                {
                    CompleteScan(zones[i], playCelebration: false);
                    return;
                }
            }
            if (zones.Count > 0) CompleteScan(zones[0], playCelebration: false);
        }

        void BuildCradleAndTablet(WorkshopCartController repo,
            Func<Transform, Vector3, Action<WorkshopGrab>, WorkshopGrab> makeGrab)
        {
            // Symmetrical right-rear gooseneck cradle alongside WorkshopDock (-0.30, 1.24, 0.56): zero tabletop overlap!
            cradleMount = repo.Own(shift.Cart, "Diagnostic tablet cradle", new Vector3(.31f, 1.12f, .52f));
            var post = Cylinder(cradleMount, "Cradle stanchion", new Vector3(0f, -.15f, .02f), new Vector3(.018f, .15f, .018f), Color.gray);
            post.GetComponent<Collider>().enabled = false;
            post.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;
            var clamp = Box(cradleMount, "Magnetic dock shoe", new Vector3(0f, -.04f, .018f), new Vector3(.13f, .034f, .036f), Color.cyan);
            clamp.GetComponent<Collider>().enabled = false;
            clamp.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;

            cradleHolster = Node(cradleMount, "Tablet magnetic seat", Vector3.zero).transform;

            // tabletRoot local convention: -Z faces viewer (readable screen side), +Z points forward toward scanned car!
            tabletRoot = repo.Own(cradleHolster, "Diagnostic scanner tablet", Vector3.zero);
            var fbx = OverhaulPartLibrary.SpawnUiHardware("UiHardware_DiagnosticTablet", tabletRoot,
                Vector3.zero, Quaternion.identity, TabletUniformScale);

            Vector2 screenSize = new Vector2(.240f, .160f);
            if (fbx)
            {
                var scrMesh = OverhaulPartLibrary.FindDeep(fbx.transform, "ScreenSurface");
                var refCanvas = OverhaulPartLibrary.FindDeep(fbx.transform, "Ref_TabletCanvas");
                var topHandle = OverhaulPartLibrary.FindDeep(fbx.transform, "TopCarryHandle");
                if (scrMesh && refCanvas)
                {
                    var sr = scrMesh.GetComponent<Renderer>();
                    Vector3 scrPos = sr ? sr.bounds.center : scrMesh.position;
                    Vector3 outNormal = (refCanvas.position - scrPos).normalized;
                    if (outNormal.sqrMagnitude < 1e-4f) outNormal = -tabletRoot.forward;
                    Vector3 handlePos = topHandle && topHandle.GetComponent<Renderer>()
                        ? topHandle.GetComponent<Renderer>().bounds.center
                        : (topHandle ? topHandle.position : scrPos + tabletRoot.up);
                    Vector3 upVec = Vector3.ProjectOnPlane(handlePos - scrPos, outNormal).normalized;
                    if (upVec.sqrMagnitude < 1e-4f) upVec = Vector3.ProjectOnPlane(tabletRoot.up, outNormal).normalized;
                    if (upVec.sqrMagnitude < 1e-4f) upVec = Vector3.up;

                    // Rotate fbx inside tabletRoot so its screen outward normal aligns with -Z (facing player) and handle is +Y!
                    Quaternion desiredWorld = Quaternion.LookRotation(-tabletRoot.forward, tabletRoot.up);
                    Quaternion currentWorld = Quaternion.LookRotation(outNormal, upVec);
                    fbx.transform.rotation = desiredWorld * Quaternion.Inverse(currentWorld) * fbx.transform.rotation;

                    if (sr)
                    {
                        // Guarantee landscape orientation (width >= height) in tabletRoot local space so OLED UI never overflows horizontally!
                        var b = sr.bounds;
                        Vector3 localSpan = Vector3.zero;
                        for (int sx = -1; sx <= 1; sx += 2)
                        for (int sy = -1; sy <= 1; sy += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 corner = tabletRoot.InverseTransformPoint(b.center + Vector3.Scale(b.extents, new Vector3(sx, sy, sz)));
                            localSpan = Vector3.Max(localSpan, new Vector3(Mathf.Abs(corner.x), Mathf.Abs(corner.y), Mathf.Abs(corner.z)));
                        }
                        if (localSpan.x < localSpan.y * 0.92f)
                        {
                            fbx.transform.RotateAround(b.center, -tabletRoot.forward, -90f);
                            b = sr.bounds;
                        }
                        Vector3 centerLocal = tabletRoot.InverseTransformPoint(b.center);
                        fbx.transform.localPosition -= centerLocal;

                        // Measure final local glass bounds and fit OLED canvas snugly inside with safe margin.
                        Vector3 minL = Vector3.one * 10f, maxL = Vector3.one * -10f;
                        b = sr.bounds;
                        for (int sx = -1; sx <= 1; sx += 2)
                        for (int sy = -1; sy <= 1; sy += 2)
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 c = tabletRoot.InverseTransformPoint(b.center + Vector3.Scale(b.extents, new Vector3(sx, sy, sz)));
                            minL = Vector3.Min(minL, c);
                            maxL = Vector3.Max(maxL, c);
                        }
                        float glassW = Mathf.Clamp((maxL.x - minL.x) * 0.90f, 0.14f, 0.26f);
                        float glassH = Mathf.Clamp((maxL.y - minL.y) * 0.88f, 0.11f, 0.20f);
                        screenSize = new Vector2(glassW, glassH);
                    }
                }
                screenCanvas = Node(tabletRoot, "Tablet OLED overlay", new Vector3(0f, 0f, -.0065f)).transform;
            }
            else
            {
                var body = Box(tabletRoot, "Fallback tablet chassis", new Vector3(0f, 0f, .008f), new Vector3(.262f, .180f, .016f), Color.black);
                body.GetComponent<Collider>().enabled = false;
                body.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.BezelCncMat;
                var glass = Box(tabletRoot, "Fallback OLED glass", new Vector3(0f, 0f, -.001f), new Vector3(.242f, .162f, .003f), Color.black);
                glass.GetComponent<Collider>().enabled = false;
                glass.GetComponent<Renderer>().sharedMaterial = OverhaulPartLibrary.ScreenOledMat;
                screenCanvas = Node(tabletRoot, "Tablet OLED overlay", new Vector3(0f, 0f, -.0045f)).transform;
            }

            // Build crisp OLED UI hierarchy on screenCanvas (-Z faces viewer), scaled strictly inside screenSize
            float txtW = screenSize.x * 0.92f;
            float halfH = screenSize.y * 0.5f;
            var topBar = Box(screenCanvas, "Top accent strip", new Vector3(0f, halfH * .88f, .001f),
                new Vector3(screenSize.x * .94f, .0036f, .0015f), WorkshopMenuStyle.TealAccent);
            topBar.GetComponent<Collider>().enabled = false;
            topBar.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            headerLabel = BuildText(screenCanvas, "Header", new Vector3(0f, halfH * .72f, 0f), new Vector2(txtW, screenSize.y * .14f), .0098f,
                WorkshopMenuStyle.TealAccent, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            zoneTitleLabel = BuildText(screenCanvas, "Zone title", new Vector3(0f, halfH * .46f, 0f), new Vector2(txtW, screenSize.y * .15f), .0115f,
                WorkshopMenuStyle.Amber, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            bodyLabel = BuildText(screenCanvas, "Scan readout", new Vector3(0f, -halfH * .08f, 0f), new Vector2(txtW, screenSize.y * .46f), .0096f,
                WorkshopMenuStyle.Paper, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            footerLabel = BuildText(screenCanvas, "Footer hint", new Vector3(0f, -halfH * .76f, 0f), new Vector2(txtW, screenSize.y * .14f), .0086f,
                WorkshopMenuStyle.Muted, TextAlignmentOptions.Center, FontStyles.Normal);

            progressTrackWidth = txtW * .96f;
            progressTrackY = -halfH * .56f;
            progressTrack = Box(screenCanvas, "Scan progress track", new Vector3(0f, progressTrackY, .0008f),
                new Vector3(progressTrackWidth, .0050f, .0012f), WorkshopMenuStyle.Rim).transform;
            progressTrack.GetComponent<Collider>().enabled = false;
            progressTrack.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            progressFill = Box(screenCanvas, "Scan progress fill", new Vector3(-progressTrackWidth * .5f, progressTrackY, -.0004f),
                new Vector3(.002f, .0060f, .0014f), WorkshopMenuStyle.SuccessGreen).transform;
            progressFill.GetComponent<Collider>().enabled = false;
            progressFill.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            progressTrack.gameObject.SetActive(false);
            progressFill.gameObject.SetActive(false);

            // Attach ergonomic VR grip anchor on OpenXR aim basis (Inverse(-24 deg X) tilts OLED -Z upward 24 deg toward eyes!)
            var gripAnchor = Node(tabletRoot, "Tablet hand grip anchor", new Vector3(0f, -.068f, .020f)).transform;
            gripAnchor.localRotation = Quaternion.Euler(-24f, 0f, 0f);

            // Sleek compact magnetic dock light strip (only illuminates when holding tablet within 1.0m of the cradle!)
            var guideGo = Node(cradleHolster, "Tablet return guide", new Vector3(0f, -.040f, -.002f));
            guideGo.layer = 2;
            cradleReturnGuide = guideGo.AddComponent<LineRenderer>();
            cradleReturnGuide.useWorldSpace = false;
            cradleReturnGuide.loop = true;
            cradleReturnGuide.positionCount = 4;
            cradleReturnGuide.startWidth = cradleReturnGuide.endWidth = .0030f;
            cradleReturnGuide.shadowCastingMode = ShadowCastingMode.Off;
            cradleReturnGuide.receiveShadows = false;
            cradleReturnGuide.sharedMaterial = WorkshopToolModels.AnodizedTeal;
            cradleReturnGuide.SetPositions(new[]
            {
                new Vector3(-.070f, -.020f, 0f),
                new Vector3( .070f, -.020f, 0f),
                new Vector3( .070f,  .020f, 0f),
                new Vector3(-.070f,  .020f, 0f)
            });
            cradleReturnGuide.enabled = false;

            // Clean world-space scanner laser beam from the front of the tablet to the locked subsystem zone.
            var beamGo = Node(tabletRoot, "Diagnostic scan beam", Vector3.zero);
            beamGo.layer = 2;
            scanBeam = beamGo.AddComponent<LineRenderer>();
            scanBeam.useWorldSpace = true;
            scanBeam.positionCount = 2;
            scanBeam.startWidth = .0024f;
            scanBeam.endWidth = .0048f;
            scanBeam.shadowCastingMode = ShadowCastingMode.Off;
            scanBeam.receiveShadows = false;
            scanBeam.sharedMaterial = WorkshopToolModels.AnodizedTeal;
            scanBeam.enabled = false;

            TabletGrab = makeGrab(tabletRoot, new Vector3(.27f, .19f, .045f), OnTabletReleased);
            TabletGrab.useDynamicAttach = false;
            TabletGrab.UseAimAttach = true;
            TabletGrab.attachTransform = gripAnchor;
            TabletGrab.ReturnHome = g => { if (cradleHolster) g.Dock(cradleHolster, Vector3.zero, Quaternion.identity); };
            TabletGrab.Dock(cradleHolster, Vector3.zero, Quaternion.identity);
        }

        static TextMeshPro BuildText(Transform parent, string name, Vector3 localPos, Vector2 size, float worldScale,
            Color color, TextAlignmentOptions align, FontStyles style)
        {
            var go = Node(parent, name, localPos);
            var t = go.AddComponent<TextMeshPro>();
            t.rectTransform.sizeDelta = size;
            t.fontSize = worldScale * 10f;
            t.fontSizeMax = t.fontSize;
            t.fontSizeMin = t.fontSize * .55f;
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

        void OnTabletReleased(WorkshopGrab g)
        {
            scanProgress = 0f;
            scanLatchUntilRelease = false;
            lastReleasedTime = Time.unscaledTime;
            if (cradleReturnGuide) cradleReturnGuide.enabled = false;
            if (scanBeam) scanBeam.enabled = false;
            if (cradleHolster && Vector3.Distance(g.transform.position, cradleHolster.position) <= .82f)
            {
                g.Dock(cradleHolster, Vector3.zero, Quaternion.identity);
                if (shift && shift.Player) shift.Player.Pulse(cradleHolster, .24f, .04f);
                WorkshopAtmosphere.PlayHoodClunk();
                RefreshScreenText();
                return;
            }
            PartPlacementHelper.ReleaseExtractedPart(shift, g, cradleHolster, Quaternion.identity, allowScrapBin: false);
            RefreshScreenText();
        }

        public void Tick(float dt)
        {
            if (!shift || !tabletRoot) return;

            bool held = TabletGrab && TabletGrab.Held;
            if (held && cradleHolster)
            {
                float dockDist = PartPlacementHelper.PartDistanceTo(TabletGrab, cradleHolster.position);
                bool showLight = dockDist <= 1.0f;
                if (cradleReturnGuide)
                {
                    cradleReturnGuide.enabled = showLight;
                    if (showLight)
                    {
                        bool inSnapZone = dockDist <= .82f;
                        cradleReturnGuide.startWidth = cradleReturnGuide.endWidth = inSnapZone ? .0045f : .0028f;
                        cradleReturnGuide.sharedMaterial = inSnapZone ? OverhaulPartLibrary.DashGreenGlow : WorkshopToolModels.AnodizedTeal;
                    }
                }
                // Gentle magnetic preview + deliberate 0.60s tight-core auto-dock when returning tablet onto cradle shoe.
                if (TabletGrab.HeldElapsed >= .60f && dockDist <= .34f)
                {
                    float s = Mathf.Clamp01(1f - dockDist / .34f);
                    TabletGrab.SetMagneticPreview(cradleHolster, Quaternion.identity, Mathf.Lerp(.18f, .52f, s));
                    if (!dockPreviewPulse) { dockPreviewPulse = true; if (shift && shift.Player) shift.Player.Pulse(cradleHolster, .12f, .022f); }
                    if (dockDist <= .13f)
                    {
                        dockAutoSnapTimer += Time.unscaledDeltaTime;
                        if (dockAutoSnapTimer >= .60f)
                        {
                            dockAutoSnapTimer = 0f;
                            dockPreviewPulse = false;
                            lastReleasedTime = Time.unscaledTime;
                            if (cradleReturnGuide) cradleReturnGuide.enabled = false;
                            if (scanBeam) scanBeam.enabled = false;
                            TabletGrab.AutoReleaseAndDock(cradleHolster, Quaternion.identity);
                            if (shift && shift.Player) shift.Player.Pulse(cradleHolster, .24f, .04f);
                            WorkshopAtmosphere.PlayHoodClunk();
                            RefreshScreenText();
                            return;
                        }
                    }
                    else dockAutoSnapTimer = 0f;
                }
                else
                {
                    dockAutoSnapTimer = 0f;
                    dockPreviewPulse = false;
                    TabletGrab.ClearMagneticPreview();
                }
            }
            else
            {
                dockAutoSnapTimer = 0f;
                dockPreviewPulse = false;
                if (cradleReturnGuide) cradleReturnGuide.enabled = false;
                if (TabletGrab) TabletGrab.ClearMagneticPreview();
            }

            // Gently orient the cradle toward the player only when docked & idle (freezes while held so docking never chases a moving target!)
            if (!held && !TabletGrab.Dropped && Time.unscaledTime - lastReleasedTime > .45f &&
                shift.Station != ServiceStation.Desk && shift.Cart && shift.Player && shift.Player.Head && cradleMount)
            {
                Vector3 headPos = shift.Player.Head.position;
                Vector3 world = cradleMount.position;
                Vector3 faceAway = world - new Vector3(headPos.x, Mathf.Clamp(headPos.y, 1.05f, 1.85f), headPos.z);
                if (faceAway.sqrMagnitude > .04f)
                {
                    cradleMount.rotation = Quaternion.Slerp(cradleMount.rotation,
                        Quaternion.LookRotation(faceAway.normalized, Vector3.up) * Quaternion.Euler(14f, 0f, 0f),
                        Mathf.Min(1f, Time.unscaledDeltaTime * 5f));
                }
            }

            if (TabletGrab && TabletGrab.Held)
            {
                var hand = TabletGrab.firstInteractorSelecting as WorkshopHandInteractor;
                Vector3 rayOrigin = tabletRoot.position + tabletRoot.forward * .025f;
                Vector3 rayDir = hand ? hand.AimRay.direction : tabletRoot.forward;
                var candidate = FindAimedZone(rayOrigin, rayDir, aimedZone);
                bool changedAim = candidate != aimedZone;
                aimedZone = candidate;
                if (changedAim && candidate != null) scanProgress = Mathf.Min(scanProgress, .15f);

                bool trigger = hand && hand.TriggerHeld;
                if (!trigger) scanLatchUntilRelease = false;

                bool activelyScanning = trigger && !scanLatchUntilRelease && aimedZone != null;
                if (activelyScanning)
                {
                    scanProgress = Mathf.Clamp01(scanProgress + dt / ScanHoldDuration);
                    if (Time.unscaledTime >= nextScanPulse && hand)
                    {
                        nextScanPulse = Time.unscaledTime + .09f;
                        hand.Pulse(.08f, .02f);
                    }
                    if (scanProgress >= 1f)
                    {
                        scanLatchUntilRelease = true;
                        scanProgress = 0f;
                        CompleteScan(aimedZone, playCelebration: true);
                        if (hand) hand.Pulse(.28f, .05f);
                    }
                }
                else
                {
                    scanProgress = Mathf.MoveTowards(scanProgress, 0f, dt * 2.5f);
                }

                if (scanBeam)
                {
                    bool showBeam = aimedZone != null && aimedZone.CenterProvider != null && !shift.Paused && !shift.PanelOpen;
                    scanBeam.enabled = showBeam;
                    if (showBeam)
                    {
                        scanBeam.SetPosition(0, rayOrigin);
                        scanBeam.SetPosition(1, aimedZone.CenterProvider());
                        scanBeam.startWidth = activelyScanning ? .0036f : .0018f;
                        scanBeam.endWidth = activelyScanning ? .0072f : .0034f;
                        scanBeam.sharedMaterial = activelyScanning ? OverhaulPartLibrary.DashGreenGlow : WorkshopToolModels.AnodizedTeal;
                    }
                }

                bool showBar = aimedZone != null && scanProgress > .01f;
                if (progressTrack.gameObject.activeSelf != showBar) progressTrack.gameObject.SetActive(showBar);
                if (progressFill.gameObject.activeSelf != showBar) progressFill.gameObject.SetActive(showBar);
                if (showBar)
                {
                    float w = Mathf.Max(.004f, progressTrackWidth * scanProgress);
                    progressFill.localScale = new Vector3(w, .0060f, .0014f);
                    progressFill.localPosition = new Vector3(-progressTrackWidth * .5f + w * .5f, progressTrackY, -.0004f);
                }
                RefreshScreenText();
            }
            else
            {
                if (scanBeam && scanBeam.enabled) scanBeam.enabled = false;
                if (aimedZone != null || scanProgress > 0f)
                {
                    aimedZone = null;
                    scanProgress = 0f;
                    progressTrack.gameObject.SetActive(false);
                    progressFill.gameObject.SetActive(false);
                    RefreshScreenText();
                }
            }
        }

        DiagnosticScanZone FindAimedZone(Vector3 origin, Vector3 dir, DiagnosticScanZone currentLocked)
        {
            if (zones.Count == 0) return null;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
            DiagnosticScanZone best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i];
                if (z.CenterProvider == null) continue;
                Vector3 toZone = z.CenterProvider() - origin;
                float dist = toZone.magnitude;
                if (dist > 4.0f) continue;
                float angle = dist > .05f ? Vector3.Angle(dir, toZone / dist) : 0f;
                bool sticky = z == currentLocked;
                float maxAngle = (dist < z.Radius ? 68f : 40f) + (sticky ? 14f : 0f);
                if (angle > maxAngle) continue;
                float score = angle + dist * 6f - (sticky ? 10f : 0f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = z;
                }
            }
            return best;
        }

        void CompleteScan(DiagnosticScanZone zone, bool playCelebration)
        {
            if (zone == null) return;
            activeScannedZone = zone;
            bool firstTime = scannedZoneIds.Add(zone.Id);
            zone.Scanned?.Invoke();
            WorkshopAtmosphere.PlayRatchetClick();
            if (playCelebration && firstTime && zone.CenterProvider != null)
                WorkshopAtmosphere.CelebrateStep(zone.CenterProvider());
            RefreshScreenText();
        }

        public void RefreshScreenText()
        {
            if (!headerLabel) return;
            ApplyFont(headerLabel);
            ApplyFont(zoneTitleLabel);
            ApplyFont(bodyLabel);
            ApplyFont(footerLabel);

            string nextHeader = WorkshopLocale.Tr(
                $"APEX OBD-II SCANNER  ·  ZONES {scannedZoneIds.Count}/{zones.Count}",
                $"APEX 智能诊断平板  ·  已扫分区 {scannedZoneIds.Count}/{zones.Count}");
            string nextZoneTitle, nextBody, nextFooter;
            Color nextZoneColor;

            if (TabletGrab && TabletGrab.Held)
            {
                if (aimedZone != null)
                {
                    string zName = WorkshopLocale.Tr(aimedZone.TitleEn, aimedZone.TitleZh);
                    bool already = scannedZoneIds.Contains(aimedZone.Id);
                    nextZoneColor = already ? WorkshopMenuStyle.SuccessGreen : WorkshopMenuStyle.Amber;
                    nextZoneTitle = scanProgress > .02f
                        ? WorkshopLocale.Tr($"SCANNING: {zName} ({Mathf.RoundToInt(scanProgress * 100f)}%)", $"正在扫描：{zName} ({Mathf.RoundToInt(scanProgress * 100f)}%)")
                        : WorkshopLocale.Tr($"TARGET: {zName}", $"已锁定分区：{zName}");
                    nextBody = already && aimedZone.ReadoutProvider != null
                        ? aimedZone.ReadoutProvider()
                        : (activeScannedZone != null && activeScannedZone.ReadoutProvider != null
                            ? activeScannedZone.ReadoutProvider()
                            : WorkshopLocale.Tr("Hold Index Trigger (0.4s) to run live subsystem telemetry on this zone.",
                                "按住食指扳机 0.4 秒，读取该区域总成实时健康状态与隐藏隐患。"));
                    nextFooter = WorkshopLocale.Tr("Hold Trigger · Scan aimed zone", "按住扳机 · 扫描当前对准部位");
                }
                else
                {
                    nextZoneColor = WorkshopMenuStyle.TealAccent;
                    nextZoneTitle = activeScannedZone != null
                        ? WorkshopLocale.Tr("LAST SCAN: " + activeScannedZone.TitleEn, "最近报告：" + activeScannedZone.TitleZh)
                        : WorkshopLocale.Tr("AIM AT VEHICLE SUBSYSTEM", "请对准车辆待检部位");
                    nextBody = activeScannedZone != null && activeScannedZone.ReadoutProvider != null
                        ? activeScannedZone.ReadoutProvider()
                        : (overviewProvider != null ? overviewProvider() : "");
                    nextFooter = WorkshopLocale.Tr("Point at Engine / Cabin / Rear / Glass + Trigger", "对准机舱 / 座舱 / 后轮 / 风挡并按扳机扫描");
                }
            }
            else
            {
                nextZoneColor = activeScannedZone != null ? WorkshopMenuStyle.SuccessGreen : WorkshopMenuStyle.Amber;
                nextZoneTitle = activeScannedZone != null
                    ? WorkshopLocale.Tr("DIAGNOSTIC LOG · " + activeScannedZone.TitleEn, "诊断记录 · " + activeScannedZone.TitleZh)
                    : WorkshopLocale.Tr("DIAGNOSTIC TABLET READY", "随车诊断平板就绪（握持可扫描）");
                nextBody = activeScannedZone != null && activeScannedZone.ReadoutProvider != null
                    ? activeScannedZone.ReadoutProvider()
                    : (overviewProvider != null ? overviewProvider() : "");
                nextFooter = WorkshopLocale.Tr("Side Grip · Pick up tablet to scan faults", "侧握键(Grip) · 拿起平板对车扫描排障");
            }

            if (nextHeader != lastHeader) { lastHeader = nextHeader; headerLabel.text = nextHeader; }
            if (zoneTitleLabel.color != nextZoneColor) zoneTitleLabel.color = nextZoneColor;
            if (nextZoneTitle != lastZoneTitle) { lastZoneTitle = nextZoneTitle; zoneTitleLabel.text = nextZoneTitle; }
            if (nextBody != lastBody) { lastBody = nextBody; bodyLabel.text = nextBody; }
            if (nextFooter != lastFooter) { lastFooter = nextFooter; footerLabel.text = nextFooter; }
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
            WorkshopLocale.Changed -= RefreshScreenText;
        }
    }
}
