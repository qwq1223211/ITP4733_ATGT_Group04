using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    /// <summary>
    /// Ticket #1 (V2 Unified Architecture): Ashford64 Wash & Front Service Overhaul.
    /// 100% unified on the standard XRI core (WorkshopTicketJob + AshfordBodyAccess + FastenerHost +
    /// LatchConnectorNode + ReplaceablePartUnit + RemovableCoverUnit):
    /// - High-pressure mud wash (7 body zones + turbo nozzle upgrade),
    /// - Anytime ergonomic hood & 4-door access + belt-stowed smart ratchet & LED inspection lamp,
    /// - Dual-clip airbox & element replacement (zero snap-back, green FitGhost),
    /// - Left headlamp hex retainer screw, bulb carrier swap & 3-pin power plug test,
    /// - Radiator petcock drain, hose/stay/shield disassembly, side inspection stand & refill,
    /// - Windscreen wiper arm lift, worn blade swap & washer sweep verification.
    /// </summary>
    public sealed class FirstSedanJob : WorkshopTicketJob
    {
        internal const string RepairSummary =
            "Left lamp works. Filter replaced. Cooling system serviced. Wiper tested. Car washed.";

        static readonly Vector3 LampSocketPoint = new Vector3(-.457f, .791f, 1.897f);
        static readonly Vector3 LampLooseOffset = new Vector3(.093f, 0f, -.013f);
        static readonly Vector3 RadiatorHeaderLocal = new Vector3(.035f, .722f, 1.850f);
        static readonly Vector3 RadiatorStandLocal = new Vector3(1.22f, .942f, 1.880f);

        public SedanWash Wash { get; private set; }
        public SedanWiperService Wiper { get; private set; }

        Transform bayControlsRoot;
        Light bayWorkLight;

        // Task 2: Air filter assembly
        LatchConnectorNode clipLeftLatch, clipRightLatch, airboxLidLatch;
        ReplaceablePartUnit airFilterUnit;
        bool lidClosedOverNewFilter;

        // Task 3: Left headlamp assembly
        SocketFastener lampRetainerBolt;
        Transform lampClampVisual;
        ReplaceablePartUnit headlampUnit;
        LatchConnectorNode lampPlugLatch;
        readonly Renderer[] headlampGlows = new Renderer[2];
        readonly Light[] headlampBeams = new Light[2];
        Mesh reflectorMesh;
        Material reflectorMat;

        // Task 4: Cooling radiator, heat shield & green coolant jug pour assembly
        LatchConnectorNode petcockLatch, hosesLatch;
        SocketFastener shieldNutBolt, leftStayBolt, rightStayBolt;
        RemovableCoverUnit heatShieldUnit, radiatorUnit;
        Transform inspectionStand, standTargetFrame, bayTargetFrame;
        Transform coolantJugRest, coolantJugSpout, radiatorFillMouth;
        WorkshopGrab coolantJugGrab;
        LineRenderer petcockHalo, hoseHalo, fillCapHalo, coolantPourStream;
        readonly System.Collections.Generic.List<Material> runtimeMaterials = new System.Collections.Generic.List<Material>();
        TextMeshPro radGuideTag;
        ParticleSystem steamFx, splashFx;
        Material fxMat;
        Texture2D fxTex;
        float coolantPourProgress, nextPourSplashTime;
        bool coolantDrained, radiatorInspected, coolantRefilled;

        public WorkshopGrab CoolantJugGrab => coolantJugGrab;

        bool verified;

        public bool HoodOpen => bodyAccess && bodyAccess.HoodOpen;
        public bool FilterFitted => airFilterUnit != null && airFilterUnit.NewInstalled && lidClosedOverNewFilter &&
            clipLeftLatch.Engaged && clipRightLatch.Engaged;
        public bool LampTested => headlampUnit != null && headlampUnit.NewInstalled &&
            lampRetainerBolt != null && lampRetainerBolt.IsTight && lampPlugLatch != null && lampPlugLatch.Engaged;
        public bool ShieldTight => heatShieldUnit != null && heatShieldUnit.AtPrimarySeat &&
            shieldNutBolt != null && shieldNutBolt.IsTight;
        public bool RadiatorRefitted => coolantDrained && radiatorInspected &&
            radiatorUnit != null && radiatorUnit.AtPrimarySeat &&
            leftStayBolt.IsTight && rightStayBolt.IsTight &&
            ShieldTight && coolantRefilled;
        public bool EngineComplete => FilterFitted && LampTested && RadiatorRefitted;
        public bool PrimaryComplaintsFixed => Wash != null && Wash.Clean && EngineComplete;
        public bool HiddenHazardFixed => Wiper != null && Wiper.Complete;
        public bool HasAnyActivity =>
            (Wash != null && Wash.WashCoverage > .04f) ||
            (diagTablet != null && diagTablet.ScannedZoneCount > 0) ||
            DiscoveredFaultCount > 1 ||
            FilterFitted || LampTested || RadiatorRefitted || HiddenHazardFixed ||
            (partsKiosk != null && partsKiosk.TotalTabCost > 0);

        public override ServiceStation PrimaryStation => ServiceStation.Hood;
        public override bool SupportsGuideVideo => true;
        public override bool SupportsOtherFender => true;
        protected override bool AdditionalTravelBlock => Wiper && Wiper.TestRunning;
        public override bool ReadyForRecommendedHandover => PrimaryComplaintsFixed && CanHandOverSafely(out _);
        public override bool ReadyForMasterRank =>
            PrimaryComplaintsFixed && HiddenHazardFixed &&
            (partsKiosk == null || partsKiosk.WastedPartsCount == 0) &&
            CanHandOverSafely(out _);

        public override string GetGoalSummary() => NextGoalSummary();
        public override string GetHandoverSummary(string latestEvidence) => RepairSummary;

        public override bool TryGetCartPose(ServiceStation station, Transform bay, AshfordServiceCar vehicle,
            out Vector3 position, out Quaternion rotation)
        {
            if (station == ServiceStation.Hood)
            {
                position = bay.position + new Vector3(-1.80f, 0f, -1.08f);
                rotation = Quaternion.Euler(0f, 90f, 0f);
                return true;
            }
            position = default;
            rotation = Quaternion.identity;
            return false;
        }

        public override void Begin(WorkshopShift owner, bool guided)
        {
            InitializeTicketBase(owner, trimVariant: 0, enableHood: true, enableCabinSeats: false,
                enableBoot: false, enableRearDoors: true, parkFlatBayLift: true);

            bayControlsRoot = cartRepo.Own(transform, "Engine bay V2 controls", Vector3.zero);
            BuildBayLightingAndParticles();
            BuildAirFilterAssembly();
            BuildLeftHeadlampAssembly();
            BuildCoolingRadiatorAssembly();

            var wiperRoot = cartRepo.Own(transform, "Windscreen service", Vector3.zero);
            Wiper = wiperRoot.gameObject.AddComponent<SedanWiperService>();
            Wiper.Build(owner, cartRepo);
            Wiper.FaultObserved = () => { MarkFaultDiscovered("wiper"); RefreshEngineState(); };
            Wiper.StateChanged = RefreshEngineState;
            TrackGrab(Wiper.WornBladeGrab);
            TrackGrab(Wiper.SpareBladeGrab);

            var washRoot = cartRepo.Own(transform, "Wash bay", Vector3.zero);
            Wash = washRoot.gameObject.AddComponent<SedanWash>();
            Wash.Build(owner, car);
            if (Wash.GunGrab) cartRepo.RegisterOwned(Wash.GunGrab.gameObject);
            TrackGrab(Wash.GunGrab);

            MarkFaultDiscovered("wash");
            SetupTerminalsAndCatalog();

            bodyAccess.Changed += SyncBayAvailability;
            WorkshopLocale.Changed += RefreshEngineState;
            SyncBayAvailability();
            RefreshEngineState();
            ApplyUpgrades(owner.Run);
        }

        public override void ApplyUpgrades(ShiftRun run)
        {
            Wash?.ApplyUpgrades(run);
            if (bayWorkLight && run != null)
            {
                bool led = run.HasUpgrade(ToolUpgrade.LedLamp);
                bayWorkLight.color = led ? new Color(.92f, .97f, 1f) : new Color(1f, .90f, .72f);
                bayWorkLight.intensity = led ? 3.5f : 2.3f;
                bayWorkLight.spotAngle = led ? 96f : 84f;
            }
        }

        public static bool IsWheelTrack(string item) => HydraulicLiftController.IsWheelTrack(item);
        public void TriggerCloseOrOpenHood() => bodyAccess?.ToggleHood();

        /// <summary>Deterministic helper for automated visual audit to inspect the radiator on its side stand.</summary>
        public void PlaceRadiatorOnStandImmediate()
        {
            if (radiatorUnit == null) return;
            coolantDrained = true;
            SetSteam(false);
            hosesLatch.SetEngagedImmediate(false);
            leftStayBolt.SetTightImmediate(false);
            rightStayBolt.SetTightImmediate(false);
            shieldNutBolt.SetTightImmediate(false);
            heatShieldUnit.DockToCartOrPositionImmediate();
            radiatorInspected = true;
            radiatorUnit.DockToSecondaryImmediate();
            RefreshEngineState();
        }

        void SyncBayAvailability()
        {
            bool visible = car && (HoodOpen || car.HoodDegrees > 4f);
            if (bayControlsRoot && bayControlsRoot.gameObject.activeSelf != visible)
                bayControlsRoot.gameObject.SetActive(visible);
            if (HoodOpen)
            {
                if (!coolantDrained) MarkFaultDiscovered("radiator");
                if (!LampTested) MarkFaultDiscovered("lamp");
            }
            SetSteam(HoodOpen && !coolantDrained);
            RefreshEngineState();
        }

        void SetupTerminalsAndCatalog()
        {
            // Front-right of bay facing arrival spot (mirrors Wash Station on front-left, clears Radiator Stand at x=1.22,z=1.88)
            SetupNonLinearTerminals(new Vector3(2.02f, 0f, 2.68f), new Vector3(-.12f, 0f, 3.75f),
                BuildTabletOverview, RefreshEngineState);

            // Single unified Engine Bay scan zone so scanning under the hood reveals ALL 3 bay faults at once (zero overlapping spheres!)
            diagTablet.AddZone(new DiagnosticScanZone(
                "engine_bay_all",
                "Engine Bay: Intake, Headlamp & Cooling",
                "前引擎舱总成：空滤、大灯与冷却系统",
                () => car.Point(new Vector3(-.18f, .78f, 1.66f)),
                1.18f,
                () =>
                {
                    string fLine = FilterFitted
                        ? WorkshopLocale.Tr("[OK] Air Filter: Clean airflow restored ✓", "【正常】空气滤芯：进气流量已恢复 ✓")
                        : WorkshopLocale.Tr("[FAULT 1] Air Filter: Element choked -> Open airbox clips & swap Filter", "【故障1】空气滤芯堵塞 → 松开空滤卡扣更换新滤芯");
                    string lLine = LampTested
                        ? WorkshopLocale.Tr("[OK] Left Headlamp: 12V beam active ✓", "【正常】左前近光灯：灯座点亮正常 ✓")
                        : WorkshopLocale.Tr("[FAULT 2] Left Headlamp: Burnt carrier -> Unbolt screw, swap carrier & plug in", "【故障2】左前近光灯烧蚀 → 松螺钉换新灯座并插回插头");
                    string rLine = RadiatorRefitted
                        ? WorkshopLocale.Tr("[OK] Cooling System: Inspected & fresh coolant poured ✓", "【正常】冷却水箱：检视合格并已加满新防冻液 ✓")
                        : WorkshopLocale.Tr("[FAULT 3] Radiator Overheat: Open right drain valve -> unbolt -> stand-check -> pour green Coolant",
                            "【故障3】水箱过热冒汽 → 开右侧排液阀 → 拆至检视架 → 装回往黄盖倒防冻液");
                    return fLine + "\n" + lLine + "\n" + rLine;
                },
                () => { MarkFaultDiscovered("filter"); MarkFaultDiscovered("lamp"); MarkFaultDiscovered("radiator"); RefreshEngineState(); }));

            diagTablet.AddZone(new DiagnosticScanZone(
                "wiper",
                "Windscreen & Wiper Blade",
                "前挡风玻璃与雨刷总成",
                () => car.Point(new Vector3(.32f, 1.06f, .86f)),
                .82f,
                () => HiddenHazardFixed
                    ? WorkshopLocale.Tr("[OK] 16\" Wiper Blade: Clean sweep verified (Rank S ✓)", "【正常】16寸前雨刷：刮扫清晰无水痕（S级项已修妥 ✓）")
                    : WorkshopLocale.Tr("[ADVISORY] 16\" Wiper Blade: Hardened rubber leaves streaks!\n-> Replace & sweep-test for Rank S (+$120)",
                        "【隐藏隐患】16寸前雨刷胶条：橡胶硬化留水痕！\n→ 申领新雨刷换上并试刮，可获 S 级隐患奖 (+$120)"),
                () => { MarkFaultDiscovered("wiper"); RefreshEngineState(); }));

            partsKiosk.AddUnitItem("filter", "Air Filter Element", "高流量空气滤芯", 25, airFilterUnit);
            partsKiosk.AddUnitItem("headlamp", "Headlamp Bulb Carrier", "左前近光灯座", 30, headlampUnit);
            partsKiosk.AddCustomItem("wiper", "16\" Wiper Blade", "16寸石墨雨刷胶条", 20,
                () => Wiper != null && Wiper.SpareDispensed,
                () => Wiper != null && !Wiper.CanReturnSpare && Wiper.SpareDispensed,
                () => Wiper != null && Wiper.CanReturnSpare,
                d => Wiper?.SetSpareDispensed(d));
            partsKiosk.AddDecoyItem("decoy_plugs", "Spark Plug Set (x4)", "铱金火花塞套组", 40);
            partsKiosk.AddDecoyItem("decoy_belt", "Alternator Drive Belt", "发电机驱动皮带", 35);
            partsKiosk.RefreshUI();
        }

        string BuildTabletOverview()
        {
            int pFixed = (Wash != null && Wash.Clean ? 1 : 0) + (FilterFitted ? 1 : 0) + (LampTested ? 1 : 0) + (RadiatorRefitted ? 1 : 0);
            string hState = HiddenHazardFixed
                ? WorkshopLocale.Tr("FIXED ✓", "已排除 ✓")
                : IsFaultDiscovered("wiper")
                    ? WorkshopLocale.Tr("WIPER STREAKS", "前挡雨刷老化")
                    : WorkshopLocale.Tr("UNSCANNED [?]", "待排查 [?]");
            return WorkshopLocale.Tr(
                $"Reported symptoms fixed: {pFixed}/4\nHidden safety check: {hState}\nPoint at Engine, Front Lamps, or Windscreen + Trigger.",
                $"车主报修主诉进度：{pFixed}/4 项\n隐藏安全隐患：{hState}\n对准机舱、前照灯或前挡风玻璃按住扳机扫描。");
        }

        void BuildBayLightingAndParticles()
        {
            var workLamp = Node(bayControlsRoot, "Hood work lamp", Vector3.zero).transform;
            Vector3 lampPos = car.Point(new Vector3(-.04f, 1.36f, 1.62f));
            workLamp.SetPositionAndRotation(lampPos, Quaternion.LookRotation(car.Point(new Vector3(-.08f, .72f, 1.66f)) - lampPos));
            bayWorkLight = workLamp.gameObject.AddComponent<Light>();
            bayWorkLight.type = LightType.Spot;
            bayWorkLight.color = new Color(1f, .90f, .72f);
            bayWorkLight.range = 2.6f;
            bayWorkLight.spotAngle = 84f;
            bayWorkLight.intensity = 2.3f;
            bayWorkLight.shadows = LightShadows.None;

            const int texSize = 64;
            fxTex = new Texture2D(texSize, texSize, TextureFormat.RGBA32, false) { name = "Soft puff", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[texSize * texSize];
            for (int y = 0; y < texSize; y++)
            {
                float ny = (y + .5f) / texSize * 2f - 1f;
                for (int x = 0; x < texSize; x++)
                {
                    float nx = (x + .5f) / texSize * 2f - 1f;
                    float a = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(nx * nx + ny * ny)), 2.15f);
                    pixels[y * texSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            fxTex.SetPixels32(pixels);
            fxTex.Apply(false, true);

            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            if (shader)
            {
                fxMat = new Material(shader) { name = "Bay particle mat" };
                if (fxMat.HasProperty("_BaseMap")) fxMat.SetTexture("_BaseMap", fxTex);
                if (fxMat.HasProperty("_MainTex")) fxMat.SetTexture("_MainTex", fxTex);
                if (fxMat.HasProperty("_Surface")) fxMat.SetFloat("_Surface", 1f);
                if (fxMat.HasProperty("_SrcBlend")) fxMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (fxMat.HasProperty("_DstBlend")) fxMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (fxMat.HasProperty("_ZWrite")) fxMat.SetFloat("_ZWrite", 0f);
                fxMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                fxMat.renderQueue = 3000;
            }

            var steamNode = Node(bayControlsRoot, "Radiator overheat steam", Vector3.zero).transform;
            steamNode.SetPositionAndRotation(car.Point(new Vector3(.255f, .795f, 1.850f)), Quaternion.LookRotation(Vector3.up));
            steamFx = steamNode.gameObject.AddComponent<ParticleSystem>();
            steamFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var sm = steamFx.main;
            sm.playOnAwake = false;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(.75f, 1.25f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(.12f, .24f);
            sm.startSize = new ParticleSystem.MinMaxCurve(.036f, .072f);
            sm.startColor = new Color(.94f, .97f, 1f, .24f);
            sm.gravityModifier = -.05f;
            sm.maxParticles = 24;
            var se = steamFx.emission; se.rateOverTime = 10f;
            var ss = steamFx.shape; ss.shapeType = ParticleSystemShapeType.Cone; ss.radius = .018f; ss.angle = 20f;
            steamFx.GetComponent<ParticleSystemRenderer>().sharedMaterial = fxMat ? fxMat : Finish(Color.white);

            var splashNode = Node(bayControlsRoot, "Bay burst fx", car.Point(new Vector3(0f, .80f, 1.60f))).transform;
            splashFx = splashNode.gameObject.AddComponent<ParticleSystem>();
            splashFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var bm = splashFx.main;
            bm.playOnAwake = false;
            bm.loop = false;
            bm.simulationSpace = ParticleSystemSimulationSpace.World;
            bm.startLifetime = new ParticleSystem.MinMaxCurve(.28f, .52f);
            bm.startSpeed = new ParticleSystem.MinMaxCurve(.24f, .58f);
            bm.startSize = new ParticleSystem.MinMaxCurve(.020f, .038f);
            bm.gravityModifier = .55f;
            var be = splashFx.emission; be.enabled = false;
            splashFx.GetComponent<ParticleSystemRenderer>().sharedMaterial = fxMat ? fxMat : Finish(Color.white);
        }

        void SetSteam(bool on)
        {
            if (!steamFx) return;
            if (on && !steamFx.isPlaying) steamFx.Play();
            else if (!on && steamFx.isPlaying) steamFx.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        void EmitBurst(Vector3 pos, Color col)
        {
            if (!splashFx) return;
            splashFx.transform.position = pos;
            var m = splashFx.main;
            m.startColor = col;
            splashFx.Emit(18);
        }

        void BuildAirFilterAssembly()
        {
            var origFilter = car.Part("AirFilter");
            Vector3 filterCenter = origFilter.GetComponent<Renderer>().bounds.center;
            car.Visible("AirFilter", false);
            var filterSeat = Node(bayControlsRoot, "Airbox element seat", Vector3.zero).transform;
            filterSeat.SetPositionAndRotation(filterCenter, car.Frame.rotation);

            var (newFilterSlot, usedFilterSlot) = cartRepo.CreatePairedStockSlots(
                "Air filter stock", new Vector2(-.16f, .36f), new Vector2(-.16f, .08f),
                new Vector2(.24f, .17f), "FILTER", "滤芯", .022f);

            var oldFilterGo = PartVisualResolver.CloneVehiclePartVisuals(car, "AirFilter", filterSeat);
            var grime = new MaterialPropertyBlock();
            grime.SetColor("_BaseColor", new Color(.52f, .41f, .31f));
            foreach (var r in oldFilterGo.GetComponentsInChildren<MeshRenderer>(true)) r.SetPropertyBlock(grime);
            var oldFilterGrab = MakeGrabbable(oldFilterGo.transform, new Vector3(.24f, .06f, .17f));

            var newFilterGo = PartVisualResolver.CloneVehiclePartVisuals(car, "AirFilter", newFilterSlot);
            var newFilterGrab = MakeGrabbable(newFilterGo.transform, new Vector3(.24f, .06f, .17f));

            clipLeftLatch = BuildClipTrigger("Airbox left clip", new Vector3(-.324f, .705f, 1.398f));
            clipRightLatch = BuildClipTrigger("Airbox right clip", new Vector3(-.516f, .705f, 1.398f));

            var lidNode = Node(bayControlsRoot, "Airbox lid handle", Vector3.zero);
            lidNode.transform.SetPositionAndRotation(car.Point(new Vector3(-.420f, .735f, 1.385f)), car.Frame.rotation);
            var lidCol = lidNode.AddComponent<BoxCollider>();
            // Keep lid trigger centered between the two side spring clips (x=-.324 and -.516) so it never steals rays aimed at either clip.
            lidCol.size = new Vector3(.12f, .055f, .095f);
            lidCol.isTrigger = true;
            airboxLidLatch = new LatchConnectorNode(shift, lidNode, startEngaged: true, maxRayDistance: 2.0f)
            {
                AllowsToggle = wantClosed => wantClosed
                    ? (!airFilterUnit.OldExtracted || airFilterUnit.NewInstalled)
                    : (!clipLeftLatch.Engaged && !clipRightLatch.Engaged),
                BlockedReason = wantClosed => wantClosed
                    ? WorkshopLocale.Tr("Fit an air filter element inside the airbox before closing", "请先在滤盒槽内放入空气滤芯再合盖")
                    : WorkshopLocale.Tr("Release both spring clips on the airbox first", "请先扣扳机松开滤盒两侧弹簧卡扣"),
                PromptSelector = closed => closed
                    ? WorkshopLocale.Tr("Trigger · Open airbox lid", "扳机 · 掀开空气滤盒盖")
                    : WorkshopLocale.Tr("Trigger · Close & latch airbox lid", "扳机 · 合上并扣紧空气滤盒盖"),
                StateChanged = closed =>
                {
                    if (!closed) MarkFaultDiscovered("filter");
                    if (closed)
                    {
                        clipLeftLatch.SetEngagedImmediate(true);
                        clipRightLatch.SetEngagedImmediate(true);
                        if (airFilterUnit.NewInstalled)
                        {
                            lidClosedOverNewFilter = true;
                            WorkshopAtmosphere.CelebrateStep(filterSeat.position);
                        }
                        else lidClosedOverNewFilter = false;
                    }
                    else
                    {
                        lidClosedOverNewFilter = false;
                    }
                    RefreshEngineState();
                }
            };

            airFilterUnit = TrackUnit(new ReplaceablePartUnit(shift, filterSeat, oldFilterGrab, newFilterGrab, newFilterSlot, usedFilterSlot, snapRadius: .24f)
            {
                CanExtractOld = () => !airboxLidLatch.Engaged,
                OldLockedReason = () => (!clipLeftLatch.Engaged && !clipRightLatch.Engaged)
                    ? WorkshopLocale.Tr("Trigger the airbox lid to open it first", "请先扣扳机掀开滤盒盖")
                    : WorkshopLocale.Tr("Unclip both spring latches on the airbox first", "请先松开滤盒两侧弹簧卡扣"),
                CanInstallNew = () => !airboxLidLatch.Engaged,
                CanRemoveInstalledNew = () => !airboxLidLatch.Engaged,
                OldPartRemoved = () =>
                {
                    EmitBurst(filterSeat.position + Vector3.up * .05f, new Color(.58f, .50f, .40f, .55f));
                    RefreshEngineState();
                },
                NewPartInstalled = () => RefreshEngineState(),
                NewPartUnseated = () => { lidClosedOverNewFilter = false; RefreshEngineState(); }
            });
        }

        LatchConnectorNode BuildClipTrigger(string name, Vector3 carLocalPos)
        {
            var node = Node(bayControlsRoot, name, Vector3.zero);
            node.transform.SetPositionAndRotation(car.Point(carLocalPos), car.Frame.rotation);
            var col = node.AddComponent<BoxCollider>();
            col.size = new Vector3(.075f, .075f, .075f);
            col.isTrigger = true;
            var latch = new LatchConnectorNode(shift, node, startEngaged: true, maxRayDistance: 2.0f);
            latch.AllowsToggle = wantLocked => !wantLocked || airboxLidLatch.Engaged;
            latch.BlockedReason = _ => WorkshopLocale.Tr("Close the airbox lid before latching clips", "请先合上滤盒盖再扣紧卡扣");
            latch.PromptSelector = locked => locked
                ? WorkshopLocale.Tr("Trigger · Unclip airbox latch", "扳机 · 松开滤盒弹簧卡扣")
                : WorkshopLocale.Tr("Trigger · Snap airbox clip shut", "扳机 · 扣紧滤盒弹簧卡扣");
            latch.StateChanged = locked =>
            {
                if (!locked && !clipLeftLatch.Engaged && !clipRightLatch.Engaged && airboxLidLatch.Engaged)
                {
                    airboxLidLatch.SetEngagedImmediate(false, notify: true);
                }
                RefreshEngineState();
            };
            latch.ShouldGlow = () => HoodOpen && !FilterFitted && (latch.Engaged ? !airFilterUnit.NewInstalled : airFilterUnit.NewInstalled);
            return latch;
        }

        void BuildLeftHeadlampAssembly()
        {
            var lampSeat = Node(bayControlsRoot, "Left bulb carrier seat", Vector3.zero).transform;
            lampSeat.SetPositionAndRotation(car.Point(new Vector3(-.498f, .883f, 1.915f)), car.Frame.rotation);

            var housing = Box(lampSeat, "Lamp service housing", new Vector3(0f, -.061f, 0f), new Vector3(.066f, .071f, .048f), new Color32(25, 29, 29, 255));
            housing.GetComponent<Collider>().enabled = false;
            var flange = Box(lampSeat, "Carrier flange", new Vector3(0f, -.019f, 0f), new Vector3(.080f, .016f, .063f), new Color32(25, 29, 29, 255));
            flange.GetComponent<Collider>().enabled = false;

            var retainerHost = Node(bayControlsRoot, "Lamp retaining screw", Vector3.zero).transform;
            retainerHost.SetPositionAndRotation(car.Point(new Vector3(-.559f, .908f, 1.921f)), car.Frame.rotation);
            WorkshopToolModels.BuildHexRetainerHardware(retainerHost, out lampClampVisual);
            var screwHead = retainerHost.Find("Hex flange screw");
            lampRetainerBolt = fasteners.AddExistingMeshBolt(retainerHost, screwHead, startTight: true, onChanged: RefreshEngineState);

            var (newBulbSlot, usedBulbSlot) = cartRepo.CreatePairedStockSlots(
                "Left headlamp parts tray", new Vector2(.24f, -.32f), new Vector2(.09f, -.32f),
                new Vector2(.11f, .10f), "BULB", "灯座", .032f);

            var oldBulbRoot = Node(lampSeat, "Old bulb carrier", Vector3.zero).transform;
            WorkshopToolModels.BuildBulbCarrierVisuals(oldBulbRoot, worn: true);
            var oldBulbGrab = MakeGrabbable(oldBulbRoot, new Vector3(.085f, .085f, .085f));

            var newBulbRoot = Node(newBulbSlot, "New bulb carrier", Vector3.zero).transform;
            WorkshopToolModels.BuildBulbCarrierVisuals(newBulbRoot, worn: false);
            var newBulbGrab = MakeGrabbable(newBulbRoot, new Vector3(.085f, .085f, .085f));

            var plugNode = Node(bayControlsRoot, "Headlamp power plug", Vector3.zero);
            plugNode.transform.SetPositionAndRotation(car.Point(LampSocketPoint + LampLooseOffset * .5f), car.Frame.rotation);
            var plugCol = plugNode.AddComponent<BoxCollider>();
            plugCol.size = new Vector3(.12f, .09f, .10f);
            plugCol.isTrigger = true;
            lampPlugLatch = new LatchConnectorNode(shift, plugNode, startEngaged: false, maxRayDistance: 2.0f)
            {
                AllowsToggle = wantPlugged => !wantPlugged || (headlampUnit.NewInstalled && lampRetainerBolt.IsTight),
                BlockedReason = _ => !headlampUnit.NewInstalled
                    ? WorkshopLocale.Tr("Install the new bulb carrier before plugging in power", "请先装入新大灯座再插回电源插头")
                    : WorkshopLocale.Tr("Tighten the bulb retainer screw with the ratchet first", "请先用腰带棘轮拧紧压扣螺钉再插电"),
                PromptSelector = plugged => plugged
                    ? WorkshopLocale.Tr("Trigger · Unplug headlamp connector", "扳机 · 拔下左前灯电源插头")
                    : WorkshopLocale.Tr("Trigger · Reconnect headlamp plug & test", "扳机 · 插回大灯插头通电试灯"),
                StateChanged = plugged =>
                {
                    if (plugged && LampTested)
                        WorkshopAtmosphere.CelebrateStep(lampSeat.position);
                    RefreshEngineState();
                },
                ShouldGlow = () => HoodOpen && !LampTested && (lampPlugLatch.Engaged ? !headlampUnit.NewInstalled : (headlampUnit.NewInstalled && lampRetainerBolt.IsTight))
            };

            headlampUnit = TrackUnit(new ReplaceablePartUnit(shift, lampSeat, oldBulbGrab, newBulbGrab, newBulbSlot, usedBulbSlot, snapRadius: .21f)
            {
                CanExtractOld = () => lampRetainerBolt.IsLoose && !lampPlugLatch.Engaged,
                OldLockedReason = () => !lampRetainerBolt.IsLoose
                    ? WorkshopLocale.Tr("Loosen the hex retaining screw with your belt ratchet first", "请先用腰带棘轮松开灯座压扣螺钉")
                    : WorkshopLocale.Tr("Unplug the headlamp connector first", "请先拔下大灯电源插头"),
                CanInstallNew = () => lampRetainerBolt.IsLoose && !lampPlugLatch.Engaged,
                CanRemoveInstalledNew = () => lampRetainerBolt.IsLoose && !lampPlugLatch.Engaged,
                OldPartRemoved = RefreshEngineState,
                NewPartInstalled = RefreshEngineState,
                NewPartUnseated = RefreshEngineState
            });

            BuildHeadlampOptics();
        }

        void BuildHeadlampOptics()
        {
            var outline = new[]
            {
                new Vector2(-.062f, -.042f), new Vector2(.062f, -.042f),
                new Vector2(.073f, -.030f),  new Vector2(.073f, .029f),
                new Vector2(.059f, .042f),  new Vector2(-.059f, .042f),
                new Vector2(-.073f, .029f), new Vector2(-.073f, -.030f)
            };
            var verts = new Vector3[9];
            var tris = new int[24];
            for (int i = 0; i < 8; i++)
            {
                verts[i + 1] = new Vector3(outline[i].x, outline[i].y, .016f);
                tris[3 * i] = 0;
                tris[3 * i + 1] = 1 + i;
                tris[3 * i + 2] = 1 + (i + 1) % 8;
            }
            reflectorMesh = new Mesh { name = "Dipped beam reflector illumination" };
            reflectorMesh.vertices = verts;
            reflectorMesh.triangles = tris;
            reflectorMesh.RecalculateNormals();
            reflectorMesh.RecalculateBounds();

            reflectorMat = new Material(Finish(new Color32(255, 231, 169, 255))) { name = "Energized dipped reflector" };
            reflectorMat.EnableKeyword("_EMISSION");
            reflectorMat.SetColor("_EmissionColor", new Color(2.8f, 2.22f, 1.42f));

            for (int i = 0; i < 2; i++)
            {
                var insert = cartRepo.Own(transform, i == 0 ? "Left energized reflector" : "Right energized reflector", Vector3.zero);
                insert.SetPositionAndRotation(car.Point(new Vector3(i == 0 ? -.457f : .457f, .7305f, 1.969f)), car.Frame.rotation);
                insert.gameObject.AddComponent<MeshFilter>().sharedMesh = reflectorMesh;
                headlampGlows[i] = insert.gameObject.AddComponent<MeshRenderer>();
                headlampGlows[i].sharedMaterial = reflectorMat;
                headlampGlows[i].shadowCastingMode = ShadowCastingMode.Off;
                headlampGlows[i].enabled = false;

                var beamNode = cartRepo.Own(transform, "Dipped beam " + i, Vector3.zero);
                beamNode.SetPositionAndRotation(car.Point(new Vector3(i == 0 ? -.457f : .457f, .731f, 2.010f)),
                    Quaternion.LookRotation(car.Frame.forward - car.Frame.up * .13f));
                headlampBeams[i] = beamNode.gameObject.AddComponent<Light>();
                headlampBeams[i].type = LightType.Spot;
                headlampBeams[i].range = 5f;
                headlampBeams[i].intensity = 4f;
                headlampBeams[i].spotAngle = 54f;
                headlampBeams[i].color = new Color(1f, .945f, .82f);
                headlampBeams[i].enabled = false;
            }
        }

        void BuildCoolingRadiatorAssembly()
        {
            // 1) Prominent orange drain petcock valve positioned clearly outside the radiator core with a generous hitbox!
            var petcockHost = Node(bayControlsRoot, "Coolant recovery valve", Vector3.zero);
            petcockHost.transform.SetPositionAndRotation(car.Point(new Vector3(.368f, .792f, 1.832f)), car.Frame.rotation);
            WorkshopToolModels.BuildCoolantPetcockVisuals(petcockHost.transform);
            petcockHost.transform.localScale = Vector3.one * 1.35f;
            var petCol = petcockHost.AddComponent<BoxCollider>();
            petCol.size = new Vector3(.125f, .115f, .125f);
            petCol.isTrigger = true;
            petcockHalo = BuildAccentRing(petcockHost.transform, "Petcock guide ring", .052f, SocketFastener.AmberGlow);
            petcockLatch = new LatchConnectorNode(shift, petcockHost, startEngaged: true, maxRayDistance: 2.25f)
            {
                AllowsToggle = wantClosed =>
                {
                    if (!coolantDrained) return !wantClosed;
                    return wantClosed && radiatorInspected && radiatorUnit.AtPrimarySeat &&
                        leftStayBolt.IsTight && rightStayBolt.IsTight && ShieldTight;
                },
                BlockedReason = _ => !coolantDrained || coolantRefilled
                    ? null
                    : WorkshopLocale.Tr("Pour fresh green Coolant into the yellow radiator cap to refill!", "请拿起小推车上的翠绿防冻液壶，往左侧黄色水箱盖倾倒加满！"),
                PromptSelector = _ => !coolantDrained
                    ? WorkshopLocale.Tr("Trigger · Open orange valve to drain hot coolant", "扳机 · 打开橙色排液阀排空高温旧防冻液")
                    : !coolantRefilled
                        ? WorkshopLocale.Tr("Old coolant drained ✓ (Refill at yellow cap with Coolant Jug)", "旧液已排空 ✓（装回水箱后用防冻液壶往黄盖加注）")
                        : WorkshopLocale.Tr("Coolant system topped up ✓", "防冻液已加满 ✓"),
                StateChanged = closed =>
                {
                    if (!closed && !coolantDrained)
                    {
                        coolantDrained = true;
                        SetSteam(false);
                        EmitBurst(petcockHost.transform.position, new Color(.64f, .44f, .24f, .85f));
                        shift.Inform(WorkshopLocale.Tr(
                            "✓ Old coolant drained! Unbolt the heat shield & upper radiator stays to lift out the radiator.",
                            "✓ 旧防冻液已排空！现在用棘轮松开隔热罩与水箱左右支架螺栓即可提出水箱。"));
                    }
                    else if (closed && coolantDrained && !coolantRefilled)
                    {
                        CompleteCoolantRefill();
                    }
                    RefreshEngineState();
                }
            };

            // 2) Hoses & cap visual sync (auto-disconnects with radiator removal — no hidden tiny trigger to hunt!)
            var hoseTrigger = Node(bayControlsRoot, "Radiator hoses auto-latch", Vector3.zero);
            hoseTrigger.transform.SetPositionAndRotation(car.Point(new Vector3(-.245f, .785f, 1.825f)), car.Frame.rotation);
            var hCol = hoseTrigger.AddComponent<BoxCollider>();
            hCol.size = new Vector3(.01f, .01f, .01f);
            hCol.enabled = false; // Disabled so it NEVER steals rays; hoses couple automatically when lifting/seating radiator!
            hoseHalo = BuildAccentRing(hoseTrigger.transform, "Hose clamp guide ring", .052f, WorkshopToolModels.AnodizedTeal);
            hosesLatch = new LatchConnectorNode(shift, hoseTrigger, startEngaged: true, maxRayDistance: .1f)
            {
                AllowsToggle = _ => true,
                StateChanged = _ => RefreshEngineState()
            };
            hosesLatch.ButtonControl.enabled = false;

            // Yellow radiator pressure cap pour mouth + emerald pour guide halo
            radiatorFillMouth = hoseTrigger.transform;
            fillCapHalo = BuildAccentRing(radiatorFillMouth, "Coolant pour cap halo", .058f, OverhaulPartLibrary.DashGreenGlow);

            // Build emerald Coolant Refill Jug on the rolling cart + live liquid pour stream!
            BuildCoolantRefillJug();

            // 3) Heat shield nut & removable heat shield
            // Capture world bounds BEFORE disabling the source MeshRenderer (disabled Renderers report zero bounds!).
            Vector3 shieldCenter = car.Part("HeatShield").GetComponent<Renderer>().bounds.center;
            car.Visible("ShieldNut", false);
            car.Visible("HeatShield", false);
            var boltMesh = MechanicalHardware.MakeHexHead();
            shieldNutBolt = fasteners.AddHexBolt(bayControlsRoot, "Heat shield nut",
                bayControlsRoot.InverseTransformPoint(car.Point(new Vector3(-.022f, .853f, 1.758f))),
                car.Frame.rotation, startTight: true, onChanged: RefreshEngineState, customHeadMesh: boltMesh);

            var shieldSeat = Node(bayControlsRoot, "Heat shield seat", Vector3.zero).transform;
            shieldSeat.SetPositionAndRotation(shieldCenter, car.Frame.rotation);
            var shieldCartSlot = cartRepo.CreateDeckSlot("Heat shield rest", new Vector2(-.16f, -.28f), new Vector2(.22f, .14f),
                CartSlotKind.Generic, "HEAT SHIELD", "隔热罩");
            var shieldVisual = PartVisualResolver.CloneVehiclePartVisuals(car, "HeatShield", shieldSeat);
            var shieldGrab = MakeGrabbable(shieldVisual.transform, new Vector3(.26f, .09f, .16f));
            heatShieldUnit = TrackUnit(new RemovableCoverUnit(shift, shieldGrab, shieldSeat, shieldCartSlot)
            {
                CanRemoveFromPrimary = () => coolantDrained && shieldNutBolt.IsLoose,
                CanRefitToPrimary = () => radiatorUnit.AtPrimarySeat,
                LockedPromptProvider = () => !coolantDrained
                    ? WorkshopLocale.Tr("Drain the coolant at the right-side valve first", "请先打开水箱右侧排液阀排液")
                    : !shieldNutBolt.IsLoose
                        ? WorkshopLocale.Tr("Loosen the heat shield nut with your belt ratchet first", "请先用腰带棘轮松开隔热罩螺母")
                        : null,
                RemovedFromPrimary = RefreshEngineState,
                RefittedToPrimary = RefreshEngineState
            });

            // 4) Upper radiator stay bolts (left & right)
            leftStayBolt = fasteners.AddHexBolt(bayControlsRoot, "Left radiator stay bolt",
                bayControlsRoot.InverseTransformPoint(car.Point(new Vector3(-.343f, .767f, 1.897f))),
                car.Frame.rotation, startTight: true, onChanged: RefreshEngineState, customHeadMesh: boltMesh);
            rightStayBolt = fasteners.AddHexBolt(bayControlsRoot, "Right radiator stay bolt",
                bayControlsRoot.InverseTransformPoint(car.Point(new Vector3(.343f, .767f, 1.897f))),
                car.Frame.rotation, startTight: true, onChanged: RefreshEngineState, customHeadMesh: boltMesh);

            // 5) Side radiator inspection stand + dual emerald target frames + radiator RemovableCoverUnit
            BuildRadiatorInspectionStand();
            // Capture world bounds BEFORE hiding the source MeshRenderer!
            var radBounds = car.Part("Radiator").GetComponent<Renderer>().bounds;
            car.Visible("Radiator", false);
            var radPrimarySeat = Node(bayControlsRoot, "Radiator bay seat", Vector3.zero).transform;
            radPrimarySeat.SetPositionAndRotation(radBounds.center, car.Frame.rotation);

            var radStandSeat = Node(inspectionStand, "Radiator stand seat", new Vector3(0f, .24f, 0f)).transform;
            var radVisual = PartVisualResolver.CloneVehiclePartVisuals(car, "Radiator", radPrimarySeat);
            var radGrab = MakeGrabbable(radVisual.transform, new Vector3(.64f, .44f, .16f), rayDistance: 2.25f);

            radiatorUnit = TrackUnit(new RemovableCoverUnit(shift, radGrab, radPrimarySeat, cartSlot: null, secondarySeat: radStandSeat, ghostScale: 1f)
            {
                PrimarySnapRadius = .38f,
                SecondarySnapRadius = .46f,
                CanRemoveFromPrimary = () => coolantDrained && !heatShieldUnit.AtPrimarySeat &&
                    leftStayBolt.IsLoose && rightStayBolt.IsLoose,
                CanPlaceOnSecondary = () => !radiatorInspected,
                CanRefitToPrimary = () => true,
                LockedPromptProvider = () =>
                {
                    if (!coolantDrained) return WorkshopLocale.Tr("Open the right-side orange drain valve first", "请先打开水箱右侧橙色排液阀排空防冻液");
                    if (heatShieldUnit.AtPrimarySeat) return WorkshopLocale.Tr("Unbolt & lift off the heat shield first", "请先松开螺母并取下隔热罩");
                    if (!leftStayBolt.IsLoose || !rightStayBolt.IsLoose)
                        return WorkshopLocale.Tr("Unbolt both left & right upper radiator stays first", "请先用腰带棘轮松开左右两侧水箱上支架螺栓");
                    return null;
                },
                PlacedOnSecondary = () =>
                {
                    radiatorInspected = true;
                    WorkshopAtmosphere.CelebrateStep(radStandSeat.position);
                    shift.Inform(WorkshopLocale.Tr(
                        "✓ Radiator core pressure-checked OK! Lift it back into the engine bay.",
                        "✓ 水箱散热芯体检视正常！现在把水箱提回装入引擎舱。"));
                    RefreshEngineState();
                },
                RemovedFromPrimary = () =>
                {
                    hosesLatch?.SetEngagedImmediate(false);
                    RefreshEngineState();
                },
                RefittedToPrimary = () =>
                {
                    hosesLatch?.SetEngagedImmediate(true);
                    RefreshEngineState();
                }
            });
        }

        void BuildCoolantRefillJug()
        {
            coolantJugRest = cartRepo.CreateDeckSlot("Coolant jug rest", new Vector2(-.22f, .24f), new Vector2(.18f, .16f),
                CartSlotKind.ToolRest, "COOLANT 50/50", "翠绿防冻液壶", .004f);
            var jugRoot = cartRepo.Own(coolantJugRest, "Emerald coolant jug", Vector3.zero);

            var emeraldJugMat = WorkshopProps.Finish(new Color32(46, 198, 126, 255));
            runtimeMaterials.Add(emeraldJugMat);
            var body = Box(jugRoot, "Jug body", new Vector3(0f, .095f, 0f), new Vector3(.115f, .185f, .082f), Color.green);
            body.GetComponent<Collider>().enabled = false;
            body.GetComponent<Renderer>().sharedMaterial = emeraldJugMat;

            var handle = Box(jugRoot, "Jug grip handle", new Vector3(0f, .125f, -.052f), new Vector3(.028f, .105f, .032f), Color.white);
            handle.GetComponent<Collider>().enabled = false;
            handle.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;

            var spout = Cylinder(jugRoot, "Pour spout", new Vector3(0f, .205f, .036f), new Vector3(.026f, .032f, .026f), Color.white);
            spout.transform.localRotation = Quaternion.Euler(32f, 0f, 0f);
            spout.GetComponent<Collider>().enabled = false;
            spout.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.SafetyOrange;
            coolantJugSpout = Node(jugRoot, "Coolant spout tip", new Vector3(0f, .232f, .056f)).transform;

            var streamGo = Node(jugRoot, "Coolant pour stream", Vector3.zero);
            streamGo.layer = 2;
            coolantPourStream = streamGo.AddComponent<LineRenderer>();
            coolantPourStream.useWorldSpace = true;
            coolantPourStream.positionCount = 2;
            coolantPourStream.startWidth = .012f;
            coolantPourStream.endWidth = .018f;
            coolantPourStream.shadowCastingMode = ShadowCastingMode.Off;
            coolantPourStream.receiveShadows = false;
            coolantPourStream.sharedMaterial = OverhaulPartLibrary.DashGreenGlow;
            coolantPourStream.enabled = false;

            coolantJugGrab = MakeGrabbable(jugRoot, new Vector3(.14f, .22f, .13f), new Vector3(0f, .10f, 0f), rayDistance: 2.15f,
                onReleased: g =>
                {
                    if (coolantPourStream) coolantPourStream.enabled = false;
                    g.Dock(coolantJugRest, Vector3.zero, Quaternion.identity);
                    if (shift && shift.Player) shift.Player.Pulse(coolantJugRest, .18f, .03f);
                    WorkshopAtmosphere.PlayUiClick();
                });
            coolantJugGrab.ReturnHome = g => { if (coolantJugRest) g.Dock(coolantJugRest, Vector3.zero, Quaternion.identity); };
        }

        void CompleteCoolantRefill()
        {
            if (coolantRefilled) return;
            coolantRefilled = true;
            petcockLatch?.SetEngagedImmediate(true);
            if (coolantPourStream) coolantPourStream.enabled = false;
            Vector3 fxPos = radiatorFillMouth ? radiatorFillMouth.position : car.Point(RadiatorHeaderLocal);
            EmitBurst(fxPos + Vector3.up * .03f, new Color(.28f, .96f, .62f, .92f));
            WorkshopAtmosphere.CelebrateStep(fxPos);
            shift.Inform(WorkshopLocale.Tr(
                "✓ Cooling system topped up with fresh green coolant!",
                "✓ 翠绿防冻液已加满！一号车冷却水箱系统检修完成。"));
            RefreshEngineState();
        }

        void BuildRadiatorInspectionStand()
        {
            inspectionStand = cartRepo.Own(transform, "Radiator inspection stand", Vector3.zero);
            inspectionStand.SetPositionAndRotation(car.Point(RadiatorStandLocal), car.Frame.rotation);
            float floorY = shift && shift.Player ? shift.Player.FloorHeight : 0f;
            float standHeight = Mathf.Max(.15f, (inspectionStand.position.y - floorY) / car.Frame.lossyScale.y);
            foreach (float x in new[] { -.220f, .220f })
            {
                var pad = Box(inspectionStand, "Rubber saddle", new Vector3(x, -.013f, 0f), new Vector3(.052f, .026f, .078f), Color.white);
                pad.GetComponent<Collider>().enabled = false;
                pad.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.MatteRubber;
                var leg = Box(inspectionStand, "Stand upright", new Vector3(x, -standHeight * .5f, 0f), new Vector3(.033f, standHeight - .026f, .035f), Color.white);
                leg.GetComponent<Collider>().enabled = false;
                leg.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.BrushedAlloy;
                var foot = Box(inspectionStand, "Stand foot", new Vector3(x, -standHeight + .013f, 0f), new Vector3(.065f, .026f, .32f), Color.white);
                foot.GetComponent<Collider>().enabled = false;
                foot.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;
            }
            var cross = Box(inspectionStand, "Cross rail", new Vector3(0f, -.052f, 0f), new Vector3(.62f, .031f, .036f), Color.white);
            cross.GetComponent<Collider>().enabled = false;
            cross.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;

            // Clean lightweight anchor points — the authentic mesh-matched PartFitGhost renders the silhouette without any bulky green walls!
            standTargetFrame = Node(inspectionStand, "Stand radiator target anchor", new Vector3(0f, .24f, 0f)).transform;
            var bayFrameHost = cartRepo.Own(bayControlsRoot, "Bay radiator target host", Vector3.zero);
            bayFrameHost.SetPositionAndRotation(car.Point(RadiatorHeaderLocal), car.Frame.rotation);
            bayTargetFrame = Node(bayFrameHost, "Bay radiator target anchor", new Vector3(0f, -.12f, 0f)).transform;

            radGuideTag = Label(bayControlsRoot, "", Vector3.zero, .016f);
            radGuideTag.fontStyle = FontStyles.Bold;
            radGuideTag.color = new Color32(82, 232, 168, 255);
            WorkshopLocale.Apply(radGuideTag);
            radGuideTag.gameObject.SetActive(false);
        }

        static LineRenderer BuildAccentRing(Transform parent, string name, float radius, Material mat)
        {
            var go = Node(parent, name, Vector3.up * .018f);
            go.layer = 2;
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 20;
            lr.positionCount = segs;
            lr.startWidth = lr.endWidth = .0038f;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.sharedMaterial = mat;
            for (int i = 0; i < segs; i++)
            {
                float a = i * Mathf.PI * 2f / segs;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
            lr.enabled = false;
            return lr;
        }

        void RefreshEngineState()
        {
            if (!car) return;

            // Airbox visuals & lid trigger positioning (move lid trigger out of the filter mouth while lid is open!)
            bool lidClosed = airboxLidLatch == null || airboxLidLatch.Engaged;
            car.Pose("AirboxClipLeft", new Vector3(-.324f, .700f, 1.398f), Vector3.right, clipLeftLatch != null && !clipLeftLatch.Engaged ? 65f : 0f, Vector3.zero);
            car.Pose("AirboxClipRight", new Vector3(-.516f, .700f, 1.398f), Vector3.right, clipRightLatch != null && !clipRightLatch.Engaged ? 65f : 0f, Vector3.zero);
            car.Pose("AirboxLid", new Vector3(-.420f, .716f, 1.189f), Vector3.right, !lidClosed ? -105f : 0f, Vector3.zero);
            if (airboxLidLatch != null && airboxLidLatch.Root)
            {
                Vector3 lidLocal = lidClosed
                    ? new Vector3(-.420f, .735f, 1.385f)
                    : new Vector3(-.420f, .895f, 1.160f);
                airboxLidLatch.Root.transform.position = car.Point(lidLocal);
            }

            // Headlamp visuals & fastener direction
            if (lampRetainerBolt != null && headlampUnit != null)
            {
                bool lampUnlocked = lampRetainerBolt.IsLoose;
                if (lampClampVisual)
                {
                    var rot = Quaternion.Euler(0f, lampUnlocked ? 105f : 0f, 0f);
                    lampClampVisual.SetLocalPositionAndRotation(rot * new Vector3(.020f, -.013f, 0f), rot);
                }
                lampRetainerBolt.Enabled = HoodOpen && (!headlampUnit.OldExtracted || headlampUnit.NewInstalled);
                lampRetainerBolt.SuggestedLoosen = !headlampUnit.NewInstalled;
            }
            if (lampPlugLatch != null)
            {
                bool plugged = lampPlugLatch.Engaged;
                Vector3 shiftVec = plugged ? Vector3.zero : LampLooseOffset;
                Vector3 axis = Vector3.Cross(Vector3.up, LampLooseOffset.normalized);
                car.Pose("LampPlug", LampSocketPoint, axis, 0f, shiftVec);
                car.Pose("LampPlugLatch", LampSocketPoint + Vector3.up * .012f + LampLooseOffset.normalized * .022f, axis, plugged ? 0f : 8f, shiftVec);
                car.Visible("HarnessConnected", plugged);
                car.Visible("HarnessLoose", !plugged);

                bool beamsOn = LampTested;
                for (int i = 0; i < 2; i++)
                {
                    if (headlampGlows[i]) headlampGlows[i].enabled = beamsOn;
                    if (headlampBeams[i]) headlampBeams[i].enabled = beamsOn;
                }
            }

            // Cooling fasteners & visual hoses
            if (shieldNutBolt != null && heatShieldUnit != null)
            {
                shieldNutBolt.Enabled = HoodOpen && coolantDrained && heatShieldUnit.AtPrimarySeat;
                shieldNutBolt.SuggestedLoosen = !radiatorInspected;
            }
            if (leftStayBolt != null && rightStayBolt != null && radiatorUnit != null)
            {
                bool staysActive = HoodOpen && coolantDrained && radiatorUnit.AtPrimarySeat;
                bool wantLoose = !radiatorInspected;
                leftStayBolt.Enabled = staysActive;
                rightStayBolt.Enabled = staysActive;
                leftStayBolt.SuggestedLoosen = wantLoose;
                rightStayBolt.SuggestedLoosen = wantLoose;

                float stayLift = (leftStayBolt.IsLoose && rightStayBolt.IsLoose && !radiatorUnit.AtPrimarySeat) ? .035f : 0f;
                car.Pose("RadiatorUpperStays", new Vector3(0f, .767f, 1.897f), Vector3.right, 0f, Vector3.up * stayLift);
            }
            if (hosesLatch != null)
            {
                bool hConn = hosesLatch.Engaged;
                car.Visible("RadiatorCap", hConn);
                car.Pose("RadiatorUpperHose", new Vector3(-.289f, .714f, 1.799f), Vector3.right, hConn ? 0f : -12f, hConn ? Vector3.zero : new Vector3(-.02f, .02f, -.03f));
            }

            bool readyToPourCoolant = HoodOpen && coolantDrained && !coolantRefilled && radiatorInspected &&
                radiatorUnit != null && radiatorUnit.AtPrimarySeat && leftStayBolt.IsTight && rightStayBolt.IsTight && ShieldTight;

            if (petcockHalo)
            {
                bool needDrain = HoodOpen && !coolantDrained;
                petcockHalo.enabled = needDrain;
                petcockHalo.sharedMaterial = SocketFastener.AmberGlow;
            }
            if (hoseHalo) hoseHalo.enabled = false;
            if (fillCapHalo)
            {
                fillCapHalo.enabled = readyToPourCoolant;
                fillCapHalo.sharedMaterial = OverhaulPartLibrary.DashGreenGlow;
            }

            // Compact, unobtrusive guide label above radiator stand <-> bay <-> yellow coolant cap!
            if (radiatorUnit != null && standTargetFrame && bayTargetFrame && radGuideTag)
            {
                bool showStandTarget = HoodOpen && !radiatorInspected && (radiatorUnit.AnyHeld ||
                    (coolantDrained && !heatShieldUnit.AtPrimarySeat && leftStayBolt.IsLoose && rightStayBolt.IsLoose && radiatorUnit.AtPrimarySeat));
                bool showBayTarget = HoodOpen && radiatorInspected && !radiatorUnit.AtPrimarySeat;

                radGuideTag.gameObject.SetActive(showStandTarget || showBayTarget || readyToPourCoolant);
                if (showStandTarget)
                {
                    radGuideTag.transform.position = standTargetFrame.position + Vector3.up * .26f;
                    WorkshopLocale.Apply(radGuideTag);
                    radGuideTag.text = WorkshopLocale.Tr("▼ Place Radiator on Stand ▼", "▼ 放入水箱检视架 ▼");
                }
                else if (showBayTarget)
                {
                    radGuideTag.transform.position = bayTargetFrame.position + Vector3.up * .26f;
                    WorkshopLocale.Apply(radGuideTag);
                    radGuideTag.text = WorkshopLocale.Tr("▼ Refit Radiator Into Bay ▼", "▼ 检视合格 · 装回机舱 ▼");
                }
                else if (readyToPourCoolant && radiatorFillMouth)
                {
                    radGuideTag.transform.position = radiatorFillMouth.position + Vector3.up * .16f;
                    WorkshopLocale.Apply(radGuideTag);
                    int pct = Mathf.RoundToInt(Mathf.Clamp01(coolantPourProgress) * 100f);
                    radGuideTag.text = coolantPourProgress > .02f
                        ? WorkshopLocale.Tr($"▼ Pouring Coolant {pct}% ▼", $"▼ 正在加注防冻液 {pct}% ▼")
                        : WorkshopLocale.Tr("▼ Pour Green Coolant Jug Here ▼", "▼ 拿推车翠绿防冻液壶往此倾倒 ▼");
                }
            }
            partsKiosk?.RefreshUI();
            diagTablet?.RefreshScreenText();
            if (shift)
                shift.SetInstruction(NextGoalSummary(), WorkshopLocale.Tr(
                    "Non-linear bay: Wash mud, inspect or scan with the Cart Tablet, order needed parts at the Bay Kiosk, and hand over anytime once reassembled.",
                    "高自由度工位：可任意顺序洗车、开盖检查或拿随车平板扫描排障，在车旁立式终端按需领料，安全复原后即可交车评级。"),
                    BuildEvidence());
        }

        string BuildEvidence()
        {
            var list = new System.Collections.Generic.List<string>();
            if (Wash && Wash.Clean) list.Add(WorkshopLocale.Tr("Body washed", "车身已洗净"));
            if (FilterFitted) list.Add(WorkshopLocale.Tr("Air filter replaced", "空滤已换新"));
            if (LampTested) list.Add(WorkshopLocale.Tr("Left headlamp restored", "左前灯已点亮"));
            if (RadiatorRefitted) list.Add(WorkshopLocale.Tr("Radiator & coolant serviced", "水箱与冷却液已检修"));
            if (Wiper && Wiper.Complete) list.Add(WorkshopLocale.Tr("Wiper verified", "雨刷试刮通过"));
            return list.Count == 0 ? WorkshopLocale.Tr("Exterior wash & engine bay service pending.", "待清洗车身并检修机舱。") : string.Join(" · ", list);
        }

        protected override void OnTicketUpdate(float dt)
        {
            if (car && bayControlsRoot)
            {
                bool shouldShowBay = HoodOpen || car.HoodDegrees > 4f;
                if (bayControlsRoot.gameObject.activeSelf != shouldShowBay)
                    bayControlsRoot.gameObject.SetActive(shouldShowBay);
            }
            if (radGuideTag && radGuideTag.gameObject.activeSelf && shift.Player && shift.Player.Head)
            {
                Vector3 away = radGuideTag.transform.position - shift.Player.Head.position;
                if (away.sqrMagnitude > .001f)
                    radGuideTag.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
            }

            SampleCoolantJugPour(dt);

            bool masterReady = ReadyForMasterRank;
            if (verified != masterReady)
            {
                verified = masterReady;
                shift.SetVerified(masterReady);
            }
        }

        void SampleCoolantJugPour(float dt)
        {
            if (coolantRefilled || !coolantJugGrab || !coolantJugGrab.Held || !radiatorFillMouth || !coolantJugSpout)
            {
                if (coolantPourStream && coolantPourStream.enabled) coolantPourStream.enabled = false;
                return;
            }

            bool readyToPour = HoodOpen && coolantDrained && radiatorInspected &&
                radiatorUnit != null && radiatorUnit.AtPrimarySeat && leftStayBolt.IsTight && rightStayBolt.IsTight && ShieldTight;

            float dist = Mathf.Min(
                Vector3.Distance(coolantJugSpout.position, radiatorFillMouth.position),
                Vector3.Distance(coolantJugGrab.transform.position, radiatorFillMouth.position));
            if (dist > .36f)
            {
                if (coolantPourStream && coolantPourStream.enabled) coolantPourStream.enabled = false;
                return;
            }

            var hand = coolantJugGrab.firstInteractorSelecting as WorkshopHandInteractor;
            bool tiltedOrTriggered = coolantJugGrab.transform.up.y < .82f || (hand && hand.TriggerHeld) || dist <= .22f;
            if (!tiltedOrTriggered)
            {
                if (coolantPourStream && coolantPourStream.enabled) coolantPourStream.enabled = false;
                return;
            }

            if (!readyToPour)
            {
                if (coolantPourStream && coolantPourStream.enabled) coolantPourStream.enabled = false;
                shift.Inform(WorkshopLocale.Tr(
                    "Inspect & bolt the radiator + heat shield back in place before pouring fresh coolant!",
                    "请先完成水箱检视并将水箱支架与隔热罩装回锁紧后，再倾倒新防冻液！"));
                return;
            }

            // Stream emerald-green liquid right into the yellow radiator cap!
            if (coolantPourStream)
            {
                coolantPourStream.enabled = true;
                coolantPourStream.SetPosition(0, coolantJugSpout.position);
                coolantPourStream.SetPosition(1, radiatorFillMouth.position + Vector3.up * .01f);
            }
            if (Time.unscaledTime >= nextPourSplashTime)
            {
                nextPourSplashTime = Time.unscaledTime + .14f;
                EmitBurst(radiatorFillMouth.position + Vector3.up * .02f, new Color(.22f, .95f, .58f, .85f));
                if (hand) hand.Pulse(.14f, .028f);
            }

            coolantPourProgress += dt / .95f; // Crisp ~0.95s pour!
            if (radGuideTag && radGuideTag.gameObject.activeSelf)
            {
                int pct = Mathf.RoundToInt(Mathf.Clamp01(coolantPourProgress) * 100f);
                radGuideTag.text = WorkshopLocale.Tr($"▼ Pouring Coolant {pct}% ▼", $"▼ 正在加注防冻液 {pct}% ▼");
            }
            if (coolantPourProgress >= 1f)
            {
                coolantPourProgress = 1f;
                CompleteCoolantRefill();
            }
        }

        protected override (Transform anchor, string warningText) GetUnresolvedComplaintBeacon()
        {
            if (PrimaryComplaintsFixed || !HasAnyActivity) return (null, null);
            int doneCount = (Wash != null && Wash.Clean ? 1 : 0) + (FilterFitted ? 1 : 0) + (LampTested ? 1 : 0) + (RadiatorRefitted ? 1 : 0);
            if (doneCount == 0 && !shift.PanelOpen) return (null, null);
            if (!RadiatorRefitted)
                return (radiatorFillMouth ? radiatorFillMouth : car.Part("Radiator"),
                    WorkshopLocale.Tr("⚠ Unfinished: Radiator & Green Coolant", "⚠ 主诉待修：水箱检视与加注防冻液"));
            if (!FilterFitted)
                return (car.Part("AirboxLid"), WorkshopLocale.Tr("⚠ Unfinished: Choked Air Filter", "⚠ 主诉待修：更换空气滤芯"));
            if (!LampTested)
                return (car.Part("LampFrontLReceiver"), WorkshopLocale.Tr("⚠ Unfinished: Left Headlamp", "⚠ 主诉待修：左前近光灯未亮"));
            if (Wash != null && !Wash.Clean)
                return (Wash.GunGrab ? Wash.GunGrab.transform : car.Frame, WorkshopLocale.Tr("⚠ Unfinished: Rinse Muddy Body", "⚠ 主诉待修：冲洗车身泥渍"));
            return (null, null);
        }

        public override Transform InspectTarget
        {
            get
            {
                if (!car) return null;
                if (!HoodOpen) return bodyAccess ? bodyAccess.HoodHandle : null;
                if (!FilterFitted) return car.Part("AirboxLid");
                if (!LampTested) return car.Part("LampFrontLReceiver");
                if (!RadiatorRefitted) return radiatorUnit?.Grab ? radiatorUnit.Grab.transform : car.Part("Radiator");
                return car.Part("Wiper16Arm");
            }
        }

        public override Transform HintAnchor
        {
            get
            {
                if (!car) return null;
                if (Wash && !Wash.Clean) return Wash.GunHeld ? car.Frame : Wash.GunGrab?.transform;
                if (!EngineComplete && !HoodOpen) return bodyAccess ? bodyAccess.HoodHandle : null;
                if (!FilterFitted)
                {
                    if (clipLeftLatch.Engaged) return clipLeftLatch.Root.transform;
                    if (clipRightLatch.Engaged) return clipRightLatch.Root.transform;
                    if (airboxLidLatch.Engaged && !airFilterUnit.NewInstalled) return airboxLidLatch.Root.transform;
                    if (!airFilterUnit.OldExtracted) return airFilterUnit.OldGrab.transform;
                    if (!airFilterUnit.StockDispensed) return partsKiosk != null ? partsKiosk.HintTarget : null;
                    if (!airFilterUnit.NewInstalled) return airFilterUnit.NewGrab.Held ? airFilterUnit.TargetSeat : airFilterUnit.NewGrab.transform;
                    return airboxLidLatch.Root.transform;
                }
                if (!LampTested)
                {
                    if (!headlampUnit.NewInstalled)
                    {
                        if (!lampRetainerBolt.IsLoose) return lampRetainerBolt.Socket;
                        if (!headlampUnit.OldExtracted) return headlampUnit.OldGrab.transform;
                        if (!headlampUnit.StockDispensed) return partsKiosk != null ? partsKiosk.HintTarget : null;
                        return headlampUnit.NewGrab.Held ? headlampUnit.TargetSeat : headlampUnit.NewGrab.transform;
                    }
                    if (!lampRetainerBolt.IsTight) return lampRetainerBolt.Socket;
                    return lampPlugLatch.Root.transform;
                }
                if (!RadiatorRefitted)
                {
                    if (!coolantDrained) return petcockLatch.Root.transform;
                    if (!radiatorInspected)
                    {
                        if (!shieldNutBolt.IsLoose) return shieldNutBolt.Socket;
                        if (heatShieldUnit.AtPrimarySeat) return heatShieldUnit.Grab.transform;
                        if (!leftStayBolt.IsLoose) return leftStayBolt.Socket;
                        if (!rightStayBolt.IsLoose) return rightStayBolt.Socket;
                        return radiatorUnit.AnyHeld ? radiatorUnit.SecondarySeat : radiatorUnit.Grab.transform;
                    }
                    if (!radiatorUnit.AtPrimarySeat)
                        return radiatorUnit.AnyHeld ? radiatorUnit.PrimarySeat : radiatorUnit.Grab.transform;
                    if (!leftStayBolt.IsTight) return leftStayBolt.Socket;
                    if (!rightStayBolt.IsTight) return rightStayBolt.Socket;
                    if (!heatShieldUnit.AtPrimarySeat)
                        return heatShieldUnit.AnyHeld ? heatShieldUnit.PrimarySeat : heatShieldUnit.Grab.transform;
                    if (!shieldNutBolt.IsTight) return shieldNutBolt.Socket;
                    return (coolantJugGrab && coolantJugGrab.Held) ? radiatorFillMouth : (coolantJugGrab ? coolantJugGrab.transform : petcockLatch.Root.transform);
                }
                if (Wiper && !Wiper.Complete)
                {
                    if (HoodOpen && bodyAccess) return bodyAccess.HoodHandle;
                    if (!Wiper.SpareDispensed && Wiper.Target == Wiper.SpareBladeGrab.transform)
                        return partsKiosk != null ? partsKiosk.HintTarget : Wiper.GuideTarget;
                    return Wiper.GuideTarget;
                }
                if (HoodOpen && bodyAccess) return bodyAccess.HoodHandle;
                return null;
            }
        }

        protected override string DescribeHintTarget(Transform target)
        {
            if (!target) return "";
            if (partsKiosk != null && target == partsKiosk.HintTarget)
                return WorkshopLocale.Tr("Order replacement part at Bay Kiosk", "在车旁备件终端申领对应新备件");
            if (Wash && Wash.GunGrab && target == Wash.GunGrab.transform)
                return WorkshopLocale.Tr("Grip wash gun & rinse muddy panels", "握起右侧高压水枪冲洗车身泥渍");
            if (target == car.Frame)
                return WorkshopLocale.Tr("Hold Trigger to rinse all 7 panels", "扣住扳机冲洗全车泥渍");
            if (bodyAccess && target == bodyAccess.HoodHandle)
                return EngineComplete && HoodOpen
                    ? WorkshopLocale.Tr("Close the hood before servicing wipers", "请先合上引擎盖再检修前挡雨刷")
                    : WorkshopLocale.Tr("Lift or ray-click hood to open bay", "抬起或射线点击引擎盖前唇开盖");
            if (clipLeftLatch != null && target == clipLeftLatch.Root.transform || clipRightLatch != null && target == clipRightLatch.Root.transform)
                return WorkshopLocale.Tr("Trigger · Release airbox spring clip", "扣扳机松开空滤盒弹簧卡扣");
            if (airboxLidLatch != null && target == airboxLidLatch.Root.transform)
                return airboxLidLatch.Engaged
                    ? WorkshopLocale.Tr("Trigger · Open airbox lid", "扣扳机掀开空滤盒盖")
                    : WorkshopLocale.Tr("Trigger · Close & latch airbox lid", "扣扳机合上并锁紧空滤盒盖");
            if (airFilterUnit != null && target == airFilterUnit.OldGrab.transform)
                return WorkshopLocale.Tr("Lift out choked air filter", "提出堵塞旧空气滤芯");
            if (airFilterUnit != null && target == airFilterUnit.NewGrab.transform)
                return WorkshopLocale.Tr("Take clean air filter from cart", "从工具车拿起新空气滤芯");
            if (airFilterUnit != null && target == airFilterUnit.TargetSeat)
                return WorkshopLocale.Tr("Seat clean filter into green guide", "对准绿虚影放入新空气滤芯");
            if (lampRetainerBolt != null && target == lampRetainerBolt.Socket)
                return lampRetainerBolt.SuggestedLoosen == true
                    ? WorkshopLocale.Tr("Loosen lamp screw (Belt Ratchet)", "用腰带棘轮松开灯座螺钉")
                    : WorkshopLocale.Tr("Tighten lamp screw (Belt Ratchet)", "用腰带棘轮拧紧灯座螺钉");
            if (headlampUnit != null && target == headlampUnit.OldGrab.transform)
                return WorkshopLocale.Tr("Pull out burnt bulb carrier", "拔出烧毁旧大灯座");
            if (headlampUnit != null && target == headlampUnit.NewGrab.transform)
                return WorkshopLocale.Tr("Take new bulb carrier from cart", "从工具车拿起新大灯座");
            if (headlampUnit != null && target == headlampUnit.TargetSeat)
                return WorkshopLocale.Tr("Seat bulb carrier into housing", "对准绿虚影装入新大灯座");
            if (lampPlugLatch != null && target == lampPlugLatch.Root.transform)
                return WorkshopLocale.Tr("Trigger · Reconnect headlamp power plug", "扣扳机插回大灯电源插头试灯");
            if (coolantJugGrab != null && target == coolantJugGrab.transform)
                return WorkshopLocale.Tr("Grab green Coolant Jug & pour into yellow cap", "拿起推车翠绿防冻液壶往水箱黄盖倾倒");
            if (radiatorFillMouth != null && target == radiatorFillMouth)
                return WorkshopLocale.Tr("Pour green Coolant into yellow radiator cap", "对准水箱黄色压力盖倾倒防冻液加满");
            if (petcockLatch != null && target == petcockLatch.Root.transform)
                return WorkshopLocale.Tr("Trigger · Open orange drain valve", "扣扳机打开橙色排液阀排空旧防冻液");
            if (shieldNutBolt != null && target == shieldNutBolt.Socket)
                return shieldNutBolt.SuggestedLoosen == true
                    ? WorkshopLocale.Tr("Unbolt heat shield nut (Ratchet)", "棘轮松开隔热罩螺母")
                    : WorkshopLocale.Tr("Tighten heat shield nut (Ratchet)", "棘轮拧紧隔热罩螺母");
            if (heatShieldUnit != null && (target == heatShieldUnit.Grab.transform || target == heatShieldUnit.PrimarySeat))
                return heatShieldUnit.AtPrimarySeat
                    ? WorkshopLocale.Tr("Lift off heat shield", "取下水箱隔热罩")
                    : WorkshopLocale.Tr("Refit heat shield onto bay studs", "将隔热罩扣回机舱螺柱");
            if ((leftStayBolt != null && target == leftStayBolt.Socket) || (rightStayBolt != null && target == rightStayBolt.Socket))
                return !radiatorInspected
                    ? WorkshopLocale.Tr("Unbolt upper radiator stay (Ratchet)", "棘轮松开水箱上支架螺栓")
                    : WorkshopLocale.Tr("Tighten upper radiator stay (Ratchet)", "棘轮拧紧水箱上支架螺栓");
            if (radiatorUnit != null && (target == radiatorUnit.Grab.transform || target == radiatorUnit.SecondarySeat || target == radiatorUnit.PrimarySeat))
                return !radiatorInspected
                    ? WorkshopLocale.Tr("Lift radiator onto side inspection stand", "提拉水箱放入右侧检视架")
                    : WorkshopLocale.Tr("Refit inspected radiator into bay", "将检视合格的水箱装回机舱");
            if (Wiper != null) return Wiper.Instruction;
            return "";
        }

        public override bool CanHandOverSafely(out string safetyBlockReason)
        {
            if (!HasAnyActivity)
            {
                safetyBlockReason = WorkshopLocale.Tr(
                    "Inspect or service the vehicle before handing it over.",
                    "请先对车辆进行实车检查、平板扫描或维修操作后再交车。");
                return false;
            }
            if (airboxLidLatch != null && (!airboxLidLatch.Engaged || !clipLeftLatch.Engaged || !clipRightLatch.Engaged))
            {
                safetyBlockReason = WorkshopLocale.Tr("Close and latch the airbox lid before handover.", "交车前请先合上并扣紧空气滤盒盖。");
                return false;
            }
            if (headlampUnit != null && headlampUnit.OldExtracted && (!headlampUnit.NewInstalled || !lampRetainerBolt.IsTight))
            {
                safetyBlockReason = WorkshopLocale.Tr("Refit and tighten the left headlamp bulb carrier first.", "左前灯座已拆开，请装好灯座并拧紧螺钉后再交车。");
                return false;
            }
            if (radiatorUnit != null && (!radiatorUnit.AtPrimarySeat || !leftStayBolt.IsTight || !rightStayBolt.IsTight ||
                !ShieldTight || (coolantDrained && !coolantRefilled)))
            {
                safetyBlockReason = WorkshopLocale.Tr(
                    "Reinstall the radiator, stays, heat shield, and pour fresh green coolant before handover.",
                    "冷却系统尚未复原：请装回水箱、支架与隔热罩，并拿防冻液壶往黄色水箱盖加满防冻液后再交车。");
                return false;
            }
            if (Wiper != null && Wiper.TestRunning)
            {
                safetyBlockReason = WorkshopLocale.Tr("Wait for the wiper sweep test to finish.", "请等待前挡雨刷试刮动作结束。");
                return false;
            }
            if (Wiper != null && Wiper.WornBladeGrab && Wiper.WornBladeGrab.transform.parent != Wiper.ServicePoint &&
                (!Wiper.SpareBladeGrab || Wiper.SpareBladeGrab.transform.parent != Wiper.ServicePoint))
            {
                safetyBlockReason = WorkshopLocale.Tr("Fit a wiper blade onto the windscreen arm before handover.", "雨刷臂尚未安装胶条，请装好雨刷并放下雨刷臂后再交车。");
                return false;
            }
            if (HoodOpen)
            {
                safetyBlockReason = WorkshopLocale.Tr("Close the front hood before handing over the car.", "交车前请先合上引擎盖。");
                return false;
            }
            safetyBlockReason = null;
            return true;
        }

        public override ShiftGrade EvaluateHandoverGrade(out int wastedPartsCost, out string detailedReport)
        {
            wastedPartsCost = partsKiosk != null ? partsKiosk.WastedPartsCost : 0;
            int wastedCount = partsKiosk != null ? partsKiosk.WastedPartsCount : 0;

            var missed = new System.Collections.Generic.List<string>();
            if (Wash == null || !Wash.Clean) missed.Add(WorkshopLocale.Tr("Muddy bodywork", "车身泥渍未洗净"));
            if (!FilterFitted) missed.Add(WorkshopLocale.Tr("Choked air filter", "堵塞空滤未换"));
            if (!LampTested) missed.Add(WorkshopLocale.Tr("Dark left headlamp", "左前近光灯未点亮"));
            if (!RadiatorRefitted) missed.Add(WorkshopLocale.Tr("Overheating radiator", "水箱过热未检修"));

            if (missed.Count > 0)
            {
                detailedReport = WorkshopLocale.Tr(
                    "Unresolved complaints: " + string.Join(", ", missed) + ".",
                    "未排除车主主诉：" + string.Join("、", missed) + "。");
                return ShiftGrade.C;
            }

            if (HiddenHazardFixed && wastedCount == 0)
            {
                detailedReport = WorkshopLocale.Tr(
                    "✓ All 4 reported symptoms resolved + Hidden worn wiper blade discovered & replaced!",
                    "✓ 4 项车主主诉全部修妥 + 主动排查并更换老化前挡雨刷（无冗余领料）！");
                return ShiftGrade.S;
            }

            if (HiddenHazardFixed)
            {
                detailedReport = WorkshopLocale.Tr(
                    $"✓ All faults & hidden wiper fixed, but {wastedCount} unused Kiosk part(s) were not returned.",
                    $"✓ 主诉与隐藏雨刷均已修妥，但有 {wastedCount} 件未用备件未退回终端（已扣损耗）。");
                return ShiftGrade.A;
            }

            detailedReport = WorkshopLocale.Tr(
                "✓ Reported symptoms resolved. Missed hidden hazard: Worn streaking windscreen wiper blade.",
                "✓ 4 项车主主诉全部修妥。遗漏隐藏隐患：前挡风玻璃老化留痕雨刷胶条（重修排妥可冲击 S 级）。");
            return ShiftGrade.A;
        }

        internal string NextGoalSummary()
        {
            if (Wash == null || Wiper == null) return "";
            int pDone = (Wash.Clean ? 1 : 0) + (FilterFitted ? 1 : 0) + (LampTested ? 1 : 0) + (RadiatorRefitted ? 1 : 0);
            int wasted = partsKiosk != null ? partsKiosk.WastedPartsCount : 0;

            if (PrimaryComplaintsFixed && HiddenHazardFixed)
            {
                if (HoodOpen)
                    return WorkshopLocale.Tr("★ All faults fixed! Close front hood to unlock RANK S Handover", "★ 全车故障已修妥！合上引擎盖即可 S 级交车");
                if (wasted > 0)
                    return WorkshopLocale.Tr("★ All faults fixed! Return unused Kiosk parts for clean RANK S", "★ 故障全修妥！请到备件终端退回未用备件拿满 S 级");
                return WorkshopLocale.Tr("★ RANK S READY — Complaints + hidden wiper fixed! Press HAND OVER", "★ S 级王牌就绪 — 主诉与隐藏雨刷全修妥！点击「交车」");
            }

            if (PrimaryComplaintsFixed)
            {
                if (HoodOpen)
                    return WorkshopLocale.Tr("✓ Complaints 4/4 fixed! Close hood for Rank A or check [?] hidden wear", "✓ 主诉 4/4 已修妥！合上机盖可 A 级交车，或继续查 [?] 隐藏隐患");
                string hidHint = IsFaultDiscovered("wiper")
                    ? WorkshopLocale.Tr("Fix streaking wiper for Rank S", "更换老化雨刷可升 S 级")
                    : WorkshopLocale.Tr("Scan/check [?] exterior for Rank S", "排查 [?] 隐藏隐患可升 S 级");
                return WorkshopLocale.Tr($"✓ Rank A Ready (4/4) · {hidHint} or HAND OVER", $"✓ 已达 A 级 (4/4) · {hidHint}，或直接「交车」");
            }

            string hiddenTag = HiddenHazardFixed
                ? WorkshopLocale.Tr("Hidden: ✓", "隐患: ✓已修")
                : IsFaultDiscovered("wiper")
                    ? WorkshopLocale.Tr("Hidden: Wiper!", "隐患: 雨刷老化")
                    : WorkshopLocale.Tr("Hidden: [?]", "隐患: [待查]");
            return WorkshopLocale.Tr(
                $"Complaints: {pDone}/4  ·  {hiddenTag}  ·  Scan with Tablet & order parts at Kiosk",
                $"主诉排障: {pDone}/4  ·  {hiddenTag}  ·  自由拆检/平板扫描 · 车旁终端领料");
        }

        protected override void OnDisable()
        {
            WorkshopLocale.Changed -= RefreshEngineState;
            if (bodyAccess) bodyAccess.Changed -= SyncBayAvailability;
            SetSteam(false);
            for (int i = 0; i < runtimeMaterials.Count; i++)
                if (runtimeMaterials[i]) Destroy(runtimeMaterials[i]);
            runtimeMaterials.Clear();
            if (reflectorMesh) Destroy(reflectorMesh);
            if (reflectorMat) Destroy(reflectorMat);
            if (fxMat) Destroy(fxMat);
            if (fxTex) Destroy(fxTex);
            if (car)
            {
                car.Visible("AirFilter", true);
                car.Visible("ShieldNut", true);
                car.Visible("HeatShield", true);
                car.Visible("Radiator", true);
                car.Visible("RadiatorCap", true);
                car.Visible("HarnessConnected", true);
                car.Visible("HarnessLoose", false);
                car.Pose("AirboxClipLeft", new Vector3(-.324f, .700f, 1.398f), Vector3.right, 0f, Vector3.zero);
                car.Pose("AirboxClipRight", new Vector3(-.516f, .700f, 1.398f), Vector3.right, 0f, Vector3.zero);
                car.Pose("AirboxLid", new Vector3(-.420f, .716f, 1.189f), Vector3.right, 0f, Vector3.zero);
                car.Pose("LampPlug", LampSocketPoint, Vector3.right, 0f, Vector3.zero);
                car.Pose("LampPlugLatch", LampSocketPoint, Vector3.right, 0f, Vector3.zero);
                car.Pose("RadiatorUpperStays", new Vector3(0f, .767f, 1.897f), Vector3.right, 0f, Vector3.zero);
                car.Pose("RadiatorUpperHose", new Vector3(-.289f, .714f, 1.799f), Vector3.right, 0f, Vector3.zero);
            }
            base.OnDisable();
        }
    }
}
