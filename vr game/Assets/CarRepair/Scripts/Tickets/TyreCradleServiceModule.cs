using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    /// <summary>
    /// Streamlined 2-Step Magnetic Tyre Service Module for Car #3:
    /// - Placing the wheel on the cradle automatically positions the valve stem UPWARD with a breathing halo & live prompt;
    /// - Step 1: Bring Valve Core Driver within 22cm -> magnetically snaps onto stem -> pull Trigger once to auto-vent & swap fresh brass core!
    /// - Step 2: Bring Pneumatic Inflator Gun within 24cm -> clicks onto stem -> hold Trigger ~1.2s to surge gauge to 240 kPa GREEN & pass instantly!
    /// - Releasing any tyre tool anywhere smoothly returns it to its cart rest (zero floor drops!).
    /// </summary>
    public sealed class TyreCradleServiceModule : IDisposable
    {
        readonly WorkshopShift shift;
        readonly AshfordServiceCar car;
        readonly Action stateChanged;

        public readonly WheelPressureTest Pressure = new WheelPressureTest();
        public Transform CradleSeat { get; private set; }
        public Transform SpinButton { get; private set; }
        public Transform Stem { get; private set; }
        public WorkshopGrab DriverGrab { get; private set; }
        public WorkshopGrab InflatorGrab { get; private set; }
        // Compatibility aliases so legacy editor suites compile cleanly
        public WorkshopGrab BottleGrab => DriverGrab;
        public WorkshopGrab SpareCoreGrab => DriverGrab;

        Transform wheelTransform, visibleCore, magnetDockPose;
        Transform driverRest, inflatorRest;
        Transform driverTip, inflatorChuckTip, inflatorNeedle;
        TextMeshPro inflatorDigitalReadout, spinLabel, stemStatusTag;
        GameObject oldCoreVisual;
        LineRenderer stemHalo;
        readonly Transform[] bubbles = new Transform[5];

        AudioSource leakHissAudio, inflateAirAudio;
        AudioClip hissClip;
        float wheelSpinAngle, bubbleTime, inflateVisualKpa, nextPulseTime;
        bool triggerLatched, driverPreviewPulse, inflatorPreviewPulse;
        bool celebratedCore, celebratedInflate;
        bool spareCoreDispensed = true;

        public bool SpareCoreDispensed => spareCoreDispensed;
        public bool CanReturnSpareCore => false;

        static readonly Color Amber = new Color32(255, 184, 68, 255);
        static readonly Color Cyan = new Color32(78, 226, 218, 255);
        static readonly Color Green = new Color32(110, 232, 148, 255);

        // Valve is built at the top of the wheel and remains accessible whenever seated on the cradle!
        public bool ValveAccessible(bool onCradle, bool wheelHeld) => onCradle && !wheelHeld && Stem && wheelTransform;

        public TyreCradleServiceModule(WorkshopShift owner, AshfordServiceCar vehicle, WorkshopCartController repo,
            Transform wheelRoot, Func<Transform, Vector3, Action<WorkshopGrab>, WorkshopGrab> makeGrab, Action onChanged)
        {
            shift = owner;
            car = vehicle;
            wheelTransform = wheelRoot;
            stateChanged = onChanged;

            BuildHissClip();
            BuildCradle(repo);
            BuildWheelValve(wheelRoot);
            BuildCartTools(repo, makeGrab);
            WorkshopLocale.Changed += RefreshLocale;
            RefreshLocale();
        }

        void BuildHissClip()
        {
            const int rate = 22050;
            var rng = new System.Random(733);
            var hData = new float[rate];
            float lp = 0f;
            for (int i = 0; i < rate; i++)
            {
                float w = (float)rng.NextDouble() * 2f - 1f;
                lp += .32f * (w - lp);
                hData[i] = (w - lp) * .30f;
            }
            hissClip = AudioClip.Create("TyreAirHiss", rate, 1, rate, false);
            hissClip.SetData(hData, 0);
        }

        void BuildCradle(WorkshopCartController repo)
        {
            Vector3 cradleWorld = car.Point(new Vector3(1.75f, 0f, -2.02f));
            cradleWorld.y = 0f;
            var cradleRoot = repo.Own(shift.Bay, "Floor wheel service cradle", Vector3.zero);
            cradleRoot.SetPositionAndRotation(cradleWorld, Quaternion.LookRotation(-car.Frame.right, Vector3.up) * Quaternion.Euler(0f, -22f, 0f));
            var fbx = OverhaulPartLibrary.Spawn("FloorWheelCradle", cradleRoot, Vector3.zero, Quaternion.Euler(0f, 180f, 0f));
            if (!fbx)
            {
                Box(cradleRoot, "Cradle base", new Vector3(0, .03f, 0), new Vector3(.62f, .06f, .34f), Color.gray)
                    .GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;
                foreach (float sx in new[] { -.24f, .24f })
                    Box(cradleRoot, "Cradle upright", new Vector3(sx, .16f, 0), new Vector3(.04f, .26f, .26f), Color.cyan)
                        .GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;
            }

            CradleSeat = Node(cradleRoot, "Cradle wheel seat", new Vector3(0f, .465f, -.01f)).transform;
            CradleSeat.localRotation = Quaternion.Euler(0f, 90f, 0f);

            var spinGo = Box(cradleRoot, "Spin wheel on rollers", new Vector3(.30f, .30f, -.14f), new Vector3(.095f, .048f, .032f), Color.white);
            spinGo.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            spinGo.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;
            spinGo.GetComponent<BoxCollider>().isTrigger = true;
            var spinPush = Button(spinGo, () => SpinWheel(true));
            spinPush.MaxRayDistance = 2.4f;
            spinPush.PromptProvider = () => WorkshopLocale.Tr("Trigger · Spin wheel on rollers", "扳机 · 转动检视架车轮");
            spinLabel = Label(cradleRoot, WorkshopLocale.Tr("SPIN", "转轮"), new Vector3(.30f, .30f, -.162f), .015f);
            spinLabel.color = Color.white;
            spinLabel.fontStyle = FontStyles.Bold;
            WorkshopLocale.Apply(spinLabel);
            SpinButton = spinGo.transform;
        }

        void BuildWheelValve(Transform wheelRoot)
        {
            // Positioned right at the TOP rim (y = +0.205m) so as soon as the wheel lands on the cradle,
            // the valve stem faces comfortably upward at waist/chest reach with zero manual spinning required!
            Stem = Node(wheelRoot, "Valve stem", new Vector3(.085f, .205f, .012f)).transform;
            Stem.localRotation = Quaternion.Euler(0f, 0f, -18f);
            WorkshopToolModels.BuildValveStemVisuals(Stem, out visibleCore);

            magnetDockPose = Node(Stem, "Valve magnetic tool dock", new Vector3(.036f, 0f, 0f)).transform;
            magnetDockPose.localRotation = Quaternion.LookRotation(-Vector3.right, Vector3.up);

            // Breathing guide halo around the valve stem
            var haloGo = Node(Stem, "Valve guide halo", new Vector3(.024f, 0f, 0f));
            haloGo.layer = 2;
            stemHalo = haloGo.AddComponent<LineRenderer>();
            stemHalo.useWorldSpace = false;
            stemHalo.loop = true;
            stemHalo.positionCount = 24;
            stemHalo.startWidth = stemHalo.endWidth = .0042f;
            stemHalo.shadowCastingMode = ShadowCastingMode.Off;
            stemHalo.receiveShadows = false;
            stemHalo.sharedMaterial = SocketFastener.AmberGlow;
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                stemHalo.SetPosition(i, new Vector3(0f, Mathf.Cos(a) * .048f, Mathf.Sin(a) * .048f));
            }
            stemHalo.enabled = false;

            // Floating live step badge right above the valve stem when wheel is on cradle
            stemStatusTag = Label(Stem, "", new Vector3(.045f, .095f, 0f), .0155f);
            stemStatusTag.fontStyle = FontStyles.Bold;
            stemStatusTag.color = Amber;
            WorkshopLocale.Apply(stemStatusTag);
            stemStatusTag.gameObject.SetActive(false);

            // Automatic visible micro-leak bubbles before core swap so the fault is immediately obvious!
            for (int i = 0; i < bubbles.Length; i++)
            {
                var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                b.name = "Leak soap bubble " + i;
                b.GetComponent<Collider>().enabled = false;
                b.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.SoapGreen;
                b.transform.SetParent(Stem, false);
                b.SetActive(false);
                bubbles[i] = b.transform;
            }

            leakHissAudio = Stem.gameObject.AddComponent<AudioSource>();
            leakHissAudio.clip = hissClip;
            leakHissAudio.loop = true;
            leakHissAudio.playOnAwake = false;
            leakHissAudio.spatialBlend = 1f;
            leakHissAudio.minDistance = .18f;
            leakHissAudio.maxDistance = 1.8f;
            leakHissAudio.volume = 0f;
            leakHissAudio.Play();
        }

        void BuildCartTools(WorkshopCartController repo, Func<Transform, Vector3, Action<WorkshopGrab>, WorkshopGrab> makeGrab)
        {
            float surface = repo.DeckTopLocalY;
            repo.CreateDeckSlot("Valve driver pad", new Vector2(-.14f, -.32f), new Vector2(.22f, .16f),
                CartSlotKind.ToolRest, "① CORE DRIVER", "① 气门芯换新起子", .002f);
            repo.CreateDeckSlot("Air inflator pad", new Vector2(.14f, -.18f), new Vector2(.26f, .24f),
                CartSlotKind.ToolRest, "② 240kPa INFLATOR", "② 磁吸充气胎压枪", .002f);

            driverRest = repo.Own(shift.Cart, "Valve core driver rest", new Vector3(-.14f, surface + .034f, -.32f));
            var driverNode = repo.Own(driverRest, "Valve core driver", Vector3.zero);
            WorkshopToolModels.BuildValveCoreDriverVisuals(driverNode);
            driverTip = Node(driverNode, "Slotted fork tip", new Vector3(0, 0, .106f)).transform;
            DriverGrab = makeGrab(driverNode, new Vector3(.085f, .075f, .165f), g => DockToolBack(g, driverRest));
            DriverGrab.ReturnHome = g => DockToolBack(g, driverRest);

            oldCoreVisual = WorkshopToolModels.BuildRemovedCoreVisuals(shift.Cart, new Vector3(-.22f, surface + .018f, -.32f));
            repo.RegisterOwned(oldCoreVisual);
            oldCoreVisual.SetActive(false);

            inflatorRest = repo.Own(shift.Cart, "Pneumatic inflator rest", new Vector3(.14f, surface + .128f, -.18f));
            inflatorRest.localRotation = Quaternion.Euler(0f, -20f, 0f);
            var gunNode = repo.Own(inflatorRest, "Pneumatic tyre inflator gun", Vector3.zero);
            var gunFbx = OverhaulPartLibrary.Spawn("PneumaticInflatorGun", gunNode, Vector3.zero, Quaternion.identity);
            if (gunFbx)
            {
                inflatorNeedle = OverhaulPartLibrary.FindDeep(gunFbx.transform, "GaugeNeedle");
            }
            else
            {
                var fb = Box(gunNode, "Fallback inflator body", new Vector3(0, .02f, .02f), new Vector3(.04f, .04f, .14f), Color.gray);
                fb.GetComponent<Collider>().enabled = false;
                inflatorNeedle = Node(gunNode, "Fallback needle", Vector3.zero + new Vector3(0, .07f, 0)).transform;
            }
            inflatorChuckTip = Node(gunNode, "Brass air chuck tip", new Vector3(0f, .024f, .205f)).transform;
            inflatorDigitalReadout = Label(gunNode, "196 kPa", new Vector3(0f, .132f, -.006f), .019f);
            inflatorDigitalReadout.fontStyle = FontStyles.Bold;
            inflatorDigitalReadout.color = Amber;
            WorkshopLocale.Apply(inflatorDigitalReadout);

            inflateAirAudio = gunNode.gameObject.AddComponent<AudioSource>();
            inflateAirAudio.clip = hissClip;
            inflateAirAudio.loop = true;
            inflateAirAudio.playOnAwake = false;
            inflateAirAudio.spatialBlend = 1f;
            inflateAirAudio.pitch = 1.38f;
            inflateAirAudio.volume = 0f;
            inflateAirAudio.Play();

            InflatorGrab = makeGrab(gunNode, new Vector3(.095f, .185f, .25f), g => DockToolBack(g, inflatorRest));
            InflatorGrab.ReturnHome = g => DockToolBack(g, inflatorRest);
            InflatorGrab.SprayGrip = gunNode;
        }

        void DockToolBack(WorkshopGrab tool, Transform homeRest)
        {
            if (!tool || !homeRest) return;
            tool.ClearMagneticPreview();
            tool.Dock(homeRest, Vector3.zero, Quaternion.identity);
            if (shift && shift.Player) shift.Player.Pulse(homeRest, .18f, .03f);
            WorkshopAtmosphere.PlayUiClick();
        }

        public void ResetWheelSpin()
        {
            wheelSpinAngle = 0f;
            if (wheelTransform && wheelTransform.parent == CradleSeat)
                wheelTransform.localRotation = Quaternion.identity;
        }

        void SpinWheel(bool allow)
        {
            if (!allow || !wheelTransform || wheelTransform.parent != CradleSeat) return;
            wheelSpinAngle = Mathf.Repeat(wheelSpinAngle + 45f, 360f);
            wheelTransform.localRotation = Quaternion.AngleAxis(-wheelSpinAngle, Vector3.right);
            WorkshopAtmosphere.PlayRatchetClick();
            if (shift.Player) shift.Player.Pulse(SpinButton, .24f, .04f);
            stateChanged?.Invoke();
        }

        public void ResetTouchTracking()
        {
            triggerLatched = false;
            driverPreviewPulse = inflatorPreviewPulse = false;
        }

        public void MuteAudio()
        {
            if (leakHissAudio) leakHissAudio.volume = 0f;
            if (inflateAirAudio) inflateAirAudio.volume = 0f;
        }

        public void SetSpareCoreDispensed(bool dispensed) => spareCoreDispensed = dispensed;

        public void SyncValveVisuals()
        {
            if (visibleCore) visibleCore.gameObject.SetActive(true);
            if (oldCoreVisual) oldCoreVisual.SetActive(Pressure.Replaced);
        }

        void RefreshLocale()
        {
            if (spinLabel)
            {
                WorkshopLocale.Apply(spinLabel);
                spinLabel.text = WorkshopLocale.Tr("SPIN", "转轮");
            }
            if (stemStatusTag) WorkshopLocale.Apply(stemStatusTag);
            SyncValveVisuals();
        }

        public void Tick(float dt, bool onCradle, bool onHubAtFloor, bool wheelHeld)
        {
            if (onCradle && !wheelHeld)
            {
                SampleMagneticCoreDriver();
                SampleMagneticInflatorGun(dt);
            }
            else
            {
                if (DriverGrab) DriverGrab.ClearMagneticPreview();
                if (InflatorGrab) InflatorGrab.ClearMagneticPreview();
                if (inflateAirAudio) inflateAirAudio.volume = 0f;
            }

            if (wheelTransform)
            {
                bool squashed = onHubAtFloor && Pressure.Pressure < WheelPressureTest.TargetKpa - 10f;
                Vector3 targetScale = squashed ? new Vector3(1.04f, .945f, 1.03f) : Vector3.one;
                if (wheelTransform.localScale != targetScale)
                    wheelTransform.localScale = Vector3.MoveTowards(wheelTransform.localScale, targetScale, dt * .8f);
            }

            bool leaking = onCradle && !Pressure.Replaced;
            if (leakHissAudio)
                leakHissAudio.volume = WorkshopAtmosphere.SoundEnabled && leaking ? .16f : 0f;

            // Update breathing halo & floating 2-step status badge right above the stem
            UpdateStemGuidance(onCradle && !wheelHeld);

            bubbleTime += dt;
            for (int i = 0; i < bubbles.Length; i++)
            {
                if (!bubbles[i]) continue;
                if (bubbles[i].gameObject.activeSelf != leaking) bubbles[i].gameObject.SetActive(leaking);
                if (!leaking) continue;
                float age = Mathf.Repeat(bubbleTime * .85f + i * .20f, 1f);
                bubbles[i].localPosition = new Vector3(.028f + age * .024f, .010f * Mathf.Sin(i * 2.1f) + age * .012f, .010f * Mathf.Cos(i * 2.1f));
                bubbles[i].localScale = Vector3.one * (.006f + age * .018f);
            }
        }

        void UpdateStemGuidance(bool showOnCradle)
        {
            if (stemHalo)
            {
                bool needAction = showOnCradle && !Pressure.Passed;
                if (stemHalo.enabled != needAction) stemHalo.enabled = needAction;
                if (needAction)
                {
                    float pulse = .0034f + .0024f * (.5f + .5f * Mathf.Sin(Time.unscaledTime * 5.2f));
                    stemHalo.startWidth = stemHalo.endWidth = pulse;
                    stemHalo.sharedMaterial = !Pressure.Replaced ? SocketFastener.AmberGlow : OverhaulPartLibrary.DashGreenGlow;
                }
            }
            if (stemStatusTag)
            {
                if (stemStatusTag.gameObject.activeSelf != showOnCradle)
                    stemStatusTag.gameObject.SetActive(showOnCradle);
                if (showOnCradle && shift && shift.Player && shift.Player.Head)
                {
                    Vector3 toHead = stemStatusTag.transform.position - shift.Player.Head.position;
                    if (toHead.sqrMagnitude > .001f)
                        stemStatusTag.transform.rotation = Quaternion.LookRotation(toHead.normalized, Vector3.up);

                    string msg;
                    Color col;
                    if (!Pressure.Replaced)
                    {
                        col = Amber;
                        msg = DriverGrab && DriverGrab.Held
                            ? WorkshopLocale.Tr("① Aim at Valve + Pull Trigger · Swap Core", "① 靠近磁吸 + 扣扳机 · 一键放气换新芯")
                            : WorkshopLocale.Tr("① Leaking Valve · Grab Core Driver on Cart", "① 气门嘴漏气 · 拿推车「①气门芯起子」换芯");
                    }
                    else if (!Pressure.Passed)
                    {
                        col = Cyan;
                        int kpa = Mathf.RoundToInt(Mathf.Max(Pressure.Pressure, inflateVisualKpa));
                        msg = InflatorGrab && InflatorGrab.Held
                            ? WorkshopLocale.Tr($"② Hold Trigger · Inflate ({kpa}/240 kPa)", $"② 靠近磁吸按住扳机 · 充气 ({kpa}/240 kPa)")
                            : WorkshopLocale.Tr("② Core Swapped ✓ · Grab Air Inflator on Cart", "② 新芯已装 ✓ · 拿推车「②充气胎压枪」充至240");
                    }
                    else
                    {
                        col = Green;
                        msg = WorkshopLocale.Tr("✓ 240 kPa Sealed! Refit Wheel onto Car Hub", "✓ 240 kPa 胎压达标！抱起车轮装回汽车轮毂");
                    }
                    WorkshopLocale.Apply(stemStatusTag);
                    if (stemStatusTag.text != msg) stemStatusTag.text = msg;
                    stemStatusTag.color = col;
                }
            }
        }

        void SampleMagneticCoreDriver()
        {
            if (!DriverGrab || !DriverGrab.Held || !driverTip || !visibleCore)
            {
                driverPreviewPulse = false;
                if (DriverGrab) DriverGrab.ClearMagneticPreview();
                return;
            }
            if (Pressure.Replaced)
            {
                DriverGrab.ClearMagneticPreview();
                return;
            }

            float dist = Mathf.Min(
                Vector3.Distance(driverTip.position, visibleCore.position),
                Vector3.Distance(DriverGrab.transform.position, visibleCore.position));
            if (dist > .24f)
            {
                driverPreviewPulse = false;
                triggerLatched = false;
                DriverGrab.ClearMagneticPreview();
                return;
            }

            // Magnetically align the driver onto the valve stem so players never have to pixel-hunt!
            if (magnetDockPose)
            {
                float strength = Mathf.Clamp01(1f - dist / .24f);
                DriverGrab.SetMagneticPreview(magnetDockPose, Quaternion.identity, Mathf.Lerp(.35f, .82f, strength));
            }
            if (!driverPreviewPulse)
            {
                driverPreviewPulse = true;
                if (shift.Player) shift.Player.Pulse(driverTip, .20f, .035f);
            }

            var hand = DriverGrab.firstInteractorSelecting as WorkshopHandInteractor;
            bool trigger = hand && hand.TriggerHeld;
            if (!trigger) triggerLatched = false;
            if (trigger && !triggerLatched)
            {
                triggerLatched = true;
                if (Pressure.QuickSwapCore())
                {
                    inflateVisualKpa = 0f;
                    DriverGrab.ClearMagneticPreview();
                    WorkshopAtmosphere.PlayRatchetClick();
                    if (shift.Player) shift.Player.Pulse(Stem, .38f, .06f);
                    if (!celebratedCore)
                    {
                        celebratedCore = true;
                        WorkshopAtmosphere.CelebrateStep(Stem.position);
                    }
                    shift.Inform(WorkshopLocale.Tr(
                        "✓ Old core vented & fresh brass valve core installed! Now inflate to 240 kPa.",
                        "✓ 已自动放气并换入新黄铜气门芯！现在拿起充气枪充至 240 kPa。"));
                    SyncValveVisuals();
                    stateChanged?.Invoke();
                }
            }
        }

        void SampleMagneticInflatorGun(float dt)
        {
            if (!InflatorGrab || !InflatorGrab.Held || !inflatorChuckTip || !visibleCore)
            {
                inflatorPreviewPulse = false;
                if (inflateAirAudio) inflateAirAudio.volume = 0f;
                if (InflatorGrab) InflatorGrab.ClearMagneticPreview();
                UpdateGaugeVisual(Pressure.Pressure);
                return;
            }

            var hand = InflatorGrab.firstInteractorSelecting as WorkshopHandInteractor;
            bool trigger = hand && hand.TriggerHeld;
            float dist = Mathf.Min(
                Vector3.Distance(inflatorChuckTip.position, visibleCore.position),
                Vector3.Distance(InflatorGrab.transform.position, visibleCore.position));
            bool attached = dist <= .26f;

            if (!attached)
            {
                inflatorPreviewPulse = false;
                InflatorGrab.ClearMagneticPreview();
                if (inflateAirAudio) inflateAirAudio.volume = Mathf.MoveTowards(inflateAirAudio.volume, 0f, dt * 8f);
                UpdateGaugeVisual(Pressure.Pressure);
                return;
            }

            // Click magnetically onto the valve stem!
            if (magnetDockPose)
            {
                float strength = Mathf.Clamp01(1f - dist / .26f);
                InflatorGrab.SetMagneticPreview(magnetDockPose, Quaternion.identity, Mathf.Lerp(.35f, .78f, strength));
            }
            if (!inflatorPreviewPulse)
            {
                inflatorPreviewPulse = true;
                WorkshopAtmosphere.PlayUiClick();
                if (shift.Player) shift.Player.Pulse(inflatorChuckTip, .24f, .04f);
            }

            float shownKpa = Mathf.Max(Pressure.Pressure, inflateVisualKpa);
            UpdateGaugeVisual(shownKpa);

            if (!trigger)
            {
                if (inflateAirAudio) inflateAirAudio.volume = Mathf.MoveTowards(inflateAirAudio.volume, 0f, dt * 8f);
                return;
            }

            if (!Pressure.Replaced)
            {
                if (inflateAirAudio) inflateAirAudio.volume = 0f;
                shift.Inform(WorkshopLocale.Tr(
                    "Valve core is leaking — use the ① Valve Core Driver on the cart to swap the core first!",
                    "气门芯仍在漏气——请先拿小推车上的「①气门芯起子」一键换上新气门芯！"));
                return;
            }

            if (!Pressure.Passed)
            {
                if (inflateAirAudio)
                    inflateAirAudio.volume = WorkshopAtmosphere.SoundEnabled ? .32f : 0f;

                // Snappy ~1.15s surge from 0 -> 240 kPa with rhythmic tactile air pulses!
                float rate = shift.Run.HasUpgrade(ToolUpgrade.ProKit) ? 280f : 205f;
                inflateVisualKpa = Mathf.Min(WheelPressureTest.TargetKpa, Mathf.Max(inflateVisualKpa, Pressure.Pressure) + rate * dt);
                UpdateGaugeVisual(inflateVisualKpa);

                if (Time.unscaledTime >= nextPulseTime && hand)
                {
                    nextPulseTime = Time.unscaledTime + .08f;
                    hand.Pulse(.16f, .03f);
                }

                if (inflateVisualKpa >= WheelPressureTest.TargetKpa - 1f)
                {
                    Pressure.FillAndPass();
                    inflateVisualKpa = WheelPressureTest.TargetKpa;
                    UpdateGaugeVisual(WheelPressureTest.TargetKpa);
                    if (inflateAirAudio) inflateAirAudio.volume = 0f;
                    if (hand) hand.Pulse(.42f, .07f);
                    if (!celebratedInflate)
                    {
                        celebratedInflate = true;
                        WorkshopAtmosphere.CelebrateStep(Stem.position);
                    }
                    shift.Inform(WorkshopLocale.Tr(
                        "✓ Tyre inflated to 240 kPa & sealed tight! Refit the wheel onto the rear hub.",
                        "✓ 胎压已充至 240 kPa 达标锁死！现在可将轮胎抱回装上后轮毂。"));
                    SyncValveVisuals();
                    stateChanged?.Invoke();
                }
            }
            else
            {
                if (inflateAirAudio) inflateAirAudio.volume = 0f;
            }
        }

        void UpdateGaugeVisual(float kpa)
        {
            if (inflatorNeedle)
            {
                float deg = Mathf.Lerp(-125f, 125f, Mathf.Clamp01(kpa / 320f));
                inflatorNeedle.localRotation = Quaternion.Euler(0f, 0f, -deg);
            }
            if (inflatorDigitalReadout)
            {
                bool done = Pressure.Passed || Mathf.Abs(kpa - WheelPressureTest.TargetKpa) <= 3f;
                string txt = done ? "240 kPa ✓" : (Mathf.RoundToInt(kpa) + " kPa");
                if (inflatorDigitalReadout.text != txt) inflatorDigitalReadout.text = txt;
                inflatorDigitalReadout.color = done ? Green : Amber;
            }
        }

        public void Dispose()
        {
            WorkshopLocale.Changed -= RefreshLocale;
            if (leakHissAudio) leakHissAudio.Stop();
            if (inflateAirAudio) inflateAirAudio.Stop();
            if (hissClip) UnityEngine.Object.Destroy(hissClip);
        }
    }
}
