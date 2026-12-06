using System;
using TMPro;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    public enum CabinKeyState { Off, AccOn, Start }

    /// <summary>
    /// Cohesive module for Car #2's seated cabin diagnostics:
    /// Steering-column ignition key, 3-speed HVAC rotary dial, flush embedded BAT/OIL/FAN binnacle telltales,
    /// and spatialized blower + engine idle audio synthesis.
    /// </summary>
    public sealed class CabinDiagnosticModule : IDisposable
    {
        readonly WorkshopShift shift;
        readonly AshfordServiceCar car;
        readonly Func<(bool blowerOk, bool batteryOk, bool coverOk)> queryRepairs;
        readonly Action stateChanged;

        public Transform KeyPivot { get; private set; }
        public Transform HvacDialPivot { get; private set; }
        public CabinKeyState KeyPos { get; private set; } = CabinKeyState.Off;
        public int FanSpeed { get; private set; } = 2;
        public bool FaultDiagnosed { get; private set; }
        public bool FinalVerified { get; private set; }
        public delegate bool CrankSafetyCheck(out string blockReason);
        public CrankSafetyCheck CanCrankSafely { get; set; }
        public Action AccessoryInspected { get; set; }

        int testedFinalMask;
        float speedHoldTimer;
        Renderer lampBattery, lampOil, lampHvac;
        TextMeshPro dashStatusText, hvacReadout;
        AudioSource blowerAudio, idleAudio;
        AudioClip blowerClip, idleClip;

        static readonly Color Recess = new Color32(34, 40, 39, 255);
        static readonly Color Alloy = new Color32(176, 185, 176, 255);
        static readonly Color Amber = new Color32(223, 154, 59, 255);
        static readonly Color Red = new Color32(163, 70, 51, 255);
        static readonly Color Green = new Color32(110, 202, 135, 255);

        public CabinDiagnosticModule(WorkshopShift owner, AshfordServiceCar vehicle, WorkshopCartController repo,
            Func<(bool blowerOk, bool batteryOk, bool coverOk)> repairStatus, Action onChanged)
        {
            shift = owner;
            car = vehicle;
            queryRepairs = repairStatus;
            stateChanged = onChanged;
            BuildAudio(repo);
            BuildControls(repo);
            WorkshopLocale.Changed += RefreshVisuals;
            RefreshVisuals();
        }

        void BuildAudio(WorkshopCartController repo)
        {
            const int rate = 22050;
            var rng = new System.Random(204);
            var bData = new float[rate];
            float n = 0f;
            for (int i = 0; i < rate; i++)
            {
                n = n * .88f + ((float)rng.NextDouble() - .5f) * .18f;
                bData[i] = n + .025f * Mathf.Sin(2f * Mathf.PI * 82f * i / rate);
            }
            blowerClip = AudioClip.Create("CabinHvacBlower", rate, 1, rate, false);
            blowerClip.SetData(bData, 0);
            blowerAudio = repo.Own(car.Frame, "Cabin blower audio", new Vector3(.38f, .74f, .52f)).gameObject.AddComponent<AudioSource>();
            blowerAudio.clip = blowerClip;
            blowerAudio.loop = true;
            blowerAudio.playOnAwake = false;
            blowerAudio.spatialBlend = 1f;
            blowerAudio.minDistance = .35f;
            blowerAudio.maxDistance = 3.2f;
            blowerAudio.volume = 0f;
            blowerAudio.Play();

            var eData = new float[rate];
            for (int i = 0; i < rate; i++)
            {
                float t = (float)i / rate;
                eData[i] = .14f * Mathf.Sin(2f * Mathf.PI * 34f * t) +
                           .09f * Mathf.Sin(2f * Mathf.PI * 68f * t) +
                           .04f * Mathf.Sin(2f * Mathf.PI * 102f * t) +
                           ((float)rng.NextDouble() - .5f) * .03f;
            }
            idleClip = AudioClip.Create("AshfordIdle", rate, 1, rate, false);
            idleClip.SetData(eData, 0);
            idleAudio = repo.Own(car.Frame, "Engine idle audio", new Vector3(0f, .76f, 1.42f)).gameObject.AddComponent<AudioSource>();
            idleAudio.clip = idleClip;
            idleAudio.loop = true;
            idleAudio.playOnAwake = false;
            idleAudio.spatialBlend = 1f;
            idleAudio.minDistance = .65f;
            idleAudio.maxDistance = 5.5f;
            idleAudio.volume = 0f;
            idleAudio.Play();
        }

        void BuildControls(WorkshopCartController repo)
        {
            var ignAnchor = repo.Own(car.Frame, "Steering column ignition", new Vector3(-.235f, .865f, .310f));
            ignAnchor.localRotation = Quaternion.Euler(-8f, 18f, 0f);
            var ignFbx = OverhaulPartLibrary.Spawn("CabinIgnitionAndHvac", ignAnchor);
            if (ignFbx)
            {
                var hvacPart = OverhaulPartLibrary.FindDeep(ignFbx.transform, "HvacDialAssembly");
                if (hvacPart)
                {
                    hvacPart.SetParent(car.Frame, false);
                    repo.RegisterOwned(hvacPart.gameObject);
                    // Align cleanly onto the lower TEMP / AIR / FAN climate control panel so the upper ASHFORD STEREO radio remains 100% unobstructed
                    hvacPart.localPosition = new Vector3(.018f, .735f, .462f);
                    hvacPart.localRotation = Quaternion.Euler(-8f, 0f, 0f);
                    hvacPart.localScale = Vector3.one * .64f;
                    HvacDialPivot = OverhaulPartLibrary.FindDeep(hvacPart, "HvacDialPivot") ?? hvacPart;
                }
                KeyPivot = OverhaulPartLibrary.FindDeep(ignFbx.transform, "KeyPivot") ?? ignAnchor;
            }
            else
            {
                KeyPivot = Node(ignAnchor, "FallbackKeyPivot", Vector3.zero).transform;
                var kBox = Box(KeyPivot, "KeyFob", new Vector3(0, 0, -.02f), new Vector3(.012f, .028f, .042f), Recess);
                kBox.GetComponent<Collider>().enabled = false;
                var hvacFallback = repo.Own(car.Frame, "Center HVAC dial", new Vector3(.018f, .735f, .456f));
                hvacFallback.localRotation = Quaternion.Euler(-10f, 0f, 0f);
                HvacDialPivot = Node(hvacFallback, "FallbackDial", Vector3.zero).transform;
                var knob = Node(HvacDialPivot, "Knob", Vector3.zero);
                knob.AddComponent<MeshFilter>().sharedMesh = WorkshopToolModels.BuildKnurledKnobMesh(.048f, .024f);
                knob.AddComponent<MeshRenderer>().sharedMaterial = WorkshopToolModels.MatteRubber;
            }

            var keyHit = Node(KeyPivot, "Ignition key trigger", new Vector3(0, 0, -.02f));
            keyHit.SetActive(false);
            var keyCol = keyHit.AddComponent<BoxCollider>();
            keyCol.size = new Vector3(.085f, .085f, .095f);
            keyCol.isTrigger = true;
            var keyBtn = Button(keyHit, CycleIgnitionKey);
            keyBtn.MaxRayDistance = 1.65f;
            keyBtn.PromptProvider = () => KeyPos == CabinKeyState.Off
                ? WorkshopLocale.Tr("Trigger · Turn ignition ON", "扳机 · 拧钥匙通电")
                : KeyPos == CabinKeyState.AccOn
                    ? WorkshopLocale.Tr("Trigger · Crank starter", "扳机 · 拧钥匙点火")
                    : WorkshopLocale.Tr("Trigger · Turn ignition OFF", "扳机 · 关闭点火");
            keyBtn.colliders.Clear();
            keyBtn.colliders.Add(keyCol);
            keyHit.SetActive(true);

            var dialHit = Node(HvacDialPivot, "HVAC speed dial trigger", Vector3.zero);
            dialHit.SetActive(false);
            var dialCol = dialHit.AddComponent<BoxCollider>();
            dialCol.size = new Vector3(.062f, .062f, .052f);
            dialCol.isTrigger = true;
            var dialBtn = Button(dialHit, CycleFanSpeed);
            dialBtn.MaxRayDistance = 1.65f;
            dialBtn.PromptProvider = () => WorkshopLocale.Tr("Trigger · Cycle fan speed 1/2/3", "扳机 · 切换空调 1/2/3 档");
            dialBtn.colliders.Clear();
            dialBtn.colliders.Add(dialCol);
            dialHit.SetActive(true);

            var hvacLabelNode = repo.Own(car.Frame, "HVAC readout", new Vector3(.018f, .774f, .454f));
            hvacLabelNode.localRotation = Quaternion.Euler(8f, 0f, 0f);
            hvacReadout = Label(hvacLabelNode, "OFF", Vector3.zero, .014f);
            hvacReadout.color = Alloy;
            WorkshopLocale.Apply(hvacReadout);

            var cluster = repo.Own(car.Frame, "Embedded gauge telltales", new Vector3(-.393f, 1.064f, .482f));
            cluster.localRotation = Quaternion.Euler(8f, 0f, 0f);
            lampBattery = MakeFlushTelltale(cluster, "BAT", -.044f);
            lampOil = MakeFlushTelltale(cluster, "OIL", 0f);
            lampHvac = MakeFlushTelltale(cluster, "FAN", .044f);
            dashStatusText = Label(cluster, "", new Vector3(0, -.092f, -.004f), .0095f);
            dashStatusText.color = Alloy;
            WorkshopLocale.Apply(dashStatusText);
        }

        static Renderer MakeFlushTelltale(Transform parent, string caption, float x)
        {
            var bulb = Box(parent, caption + " telltale lens", new Vector3(x, .005f, 0f), new Vector3(.028f, .0095f, .0016f), Recess);
            bulb.GetComponent<Collider>().enabled = false;
            var r = bulb.GetComponent<Renderer>();
            r.sharedMaterial = OverhaulPartLibrary.DashOffMat;
            var t = Label(parent, caption, new Vector3(x, .005f, -.0018f), .0074f);
            t.color = new Color(1f, 1f, 1f, .92f);
            t.fontStyle = FontStyles.Bold;
            return r;
        }

        public void CycleIgnitionKey()
        {
            var (_, batteryOk, _) = queryRepairs();
            if (KeyPos == CabinKeyState.Off)
            {
                KeyPos = CabinKeyState.AccOn;
                AccessoryInspected?.Invoke();
            }
            else if (KeyPos == CabinKeyState.AccOn)
            {
                if (CanCrankSafely != null && !CanCrankSafely(out string safetyMsg))
                {
                    WorkshopAtmosphere.PlayRatchetClick();
                    shift.Inform(safetyMsg);
                }
                else if (batteryOk)
                {
                    KeyPos = CabinKeyState.Start;
                    WorkshopAtmosphere.PlayEngineStartHealthy();
                }
                else
                {
                    WorkshopAtmosphere.PlayRatchetClick();
                    shift.Inform(WorkshopLocale.Tr(
                        "Starter clicks weak (low 12V battery) — inspect & replace the battery under the hood.",
                        "起动机咔哒无力（12V 电瓶严重亏电）——请打开前引擎盖检查并更换蓄电池。"));
                }
            }
            else
            {
                KeyPos = CabinKeyState.Off;
            }
            speedHoldTimer = 0f;
            if (shift && shift.Player && KeyPivot) shift.Player.Pulse(KeyPivot, .28f, .04f);
            RefreshVisuals();
            stateChanged?.Invoke();
        }

        public void CycleFanSpeed()
        {
            FanSpeed = FanSpeed >= 3 ? 1 : FanSpeed + 1;
            speedHoldTimer = 0f;
            WorkshopAtmosphere.PlayRatchetClick();
            if (shift && shift.Player && HvacDialPivot) shift.Player.Pulse(HvacDialPivot, .28f, .04f);
            RefreshVisuals();
            stateChanged?.Invoke();
        }

        public void Tick(float dt, bool seatedDriver)
        {
            var (blowerOk, batteryOk, coverOk) = queryRepairs();
            bool soundOn = WorkshopAtmosphere.SoundEnabled;
            bool blowerRunning = soundOn && KeyPos != CabinKeyState.Off && (blowerOk || FanSpeed != 2);
            float targetBlowerVol = blowerRunning ? (.16f + FanSpeed * .12f) : 0f;
            if (blowerAudio)
            {
                blowerAudio.volume = soundOn ? Mathf.MoveTowards(blowerAudio.volume, targetBlowerVol, dt * 4f) : 0f;
                blowerAudio.pitch = .68f + FanSpeed * .22f;
            }
            if (idleAudio)
                idleAudio.volume = soundOn ? Mathf.MoveTowards(idleAudio.volume, KeyPos == CabinKeyState.Start ? .26f : 0f, dt * 3f) : 0f;

            if (seatedDriver && KeyPos != CabinKeyState.Off)
            {
                speedHoldTimer += dt;
                if (!FaultDiagnosed && !blowerOk && FanSpeed == 2 && speedHoldTimer >= .45f)
                {
                    FaultDiagnosed = true;
                    WorkshopAtmosphere.CelebrateStep(HvacDialPivot.position);
                    RefreshVisuals();
                    stateChanged?.Invoke();
                }
                if (blowerOk && batteryOk && coverOk && KeyPos == CabinKeyState.Start && speedHoldTimer >= .40f)
                {
                    int prev = testedFinalMask;
                    testedFinalMask |= 1 << (FanSpeed - 1);
                    if (testedFinalMask != prev)
                    {
                        if (testedFinalMask == 7 && !FinalVerified)
                        {
                            FinalVerified = true;
                            WorkshopAtmosphere.CelebrateStep(dashStatusText.transform.position);
                        }
                        RefreshVisuals();
                        stateChanged?.Invoke();
                    }
                }
            }
        }

        public void MuteAudio()
        {
            if (blowerAudio) blowerAudio.volume = 0f;
            if (idleAudio) idleAudio.volume = 0f;
        }

        public void RefreshVisuals()
        {
            var (blowerOk, batteryOk, coverOk) = queryRepairs();
            if (KeyPivot)
            {
                float kAngle = KeyPos == CabinKeyState.Off ? 0f : KeyPos == CabinKeyState.AccOn ? 42f : 84f;
                KeyPivot.localRotation = Quaternion.Euler(0f, 0f, -kAngle);
            }
            if (HvacDialPivot)
                HvacDialPivot.localRotation = Quaternion.Euler(0f, 0f, 45f - (FanSpeed - 1) * 45f);

            bool keyOn = KeyPos != CabinKeyState.Off;
            if (lampBattery)
                lampBattery.sharedMaterial = !keyOn ? OverhaulPartLibrary.DashOffMat
                    : batteryOk ? OverhaulPartLibrary.DashGreenGlow : OverhaulPartLibrary.DashRedGlow;
            if (lampOil)
                lampOil.sharedMaterial = !keyOn ? OverhaulPartLibrary.DashOffMat
                    : coverOk ? OverhaulPartLibrary.DashGreenGlow : OverhaulPartLibrary.DashRedGlow;
            if (lampHvac)
                lampHvac.sharedMaterial = !keyOn ? OverhaulPartLibrary.DashOffMat
                    : (blowerOk ? OverhaulPartLibrary.DashGreenGlow
                        : (FanSpeed == 2 ? OverhaulPartLibrary.DashRedGlow : OverhaulPartLibrary.DashAmberGlow));

            if (dashStatusText)
            {
                string st = !keyOn ? ""
                    : FinalVerified ? WorkshopLocale.Tr("ALL SYSTEMS OK", "全车自检通过")
                    : KeyPos == CabinKeyState.Start
                        ? (!coverOk
                            ? WorkshopLocale.Tr("IDLE · OIL SEAL WARN!", "怠速运行 · 缸盖渗油告警!")
                            : (!blowerOk
                                ? WorkshopLocale.Tr("IDLE OK · FAN 2 FAULT", "发动机正常 · 空调2档断风")
                                : WorkshopLocale.Tr("IDLE OK · SYSTEMS GOOD", "怠速平稳 · 工况正常")))
                        : (batteryOk
                            ? (!coverOk
                                ? WorkshopLocale.Tr("12V OK · OIL WARN", "电瓶正常 · 油封告警")
                                : WorkshopLocale.Tr("READY TO CRANK", "电瓶就绪 · 可点火"))
                            : WorkshopLocale.Tr("LOW 12V · CHECK FAULTS", "电瓶亏电 · 故障灯亮"));
                SetFontText(dashStatusText, st);
                dashStatusText.color = (FinalVerified || (KeyPos == CabinKeyState.Start && blowerOk && coverOk))
                    ? Green : (!coverOk && KeyPos == CabinKeyState.Start ? Red : Amber);
            }

            if (hvacReadout)
            {
                string h = !keyOn ? "OFF"
                    : (!blowerOk && FanSpeed == 2) ? WorkshopLocale.Tr("2 · NO AIR", "2 档·断风")
                    : WorkshopLocale.Tr("FAN " + FanSpeed, FanSpeed + " 档");
                SetFontText(hvacReadout, h);
                hvacReadout.color = (!blowerOk && keyOn && FanSpeed == 2) ? Red : (FinalVerified ? Green : Alloy);
            }
        }

        static void SetFontText(TextMeshPro label, string text)
        {
            var font = WorkshopLocale.Chinese && WorkshopLocale.ChineseFont ? WorkshopLocale.ChineseFont : TMP_Settings.defaultFontAsset;
            if (font && label.font != font) label.font = font;
            if (label.text != text) label.text = text;
        }

        public void Dispose()
        {
            WorkshopLocale.Changed -= RefreshVisuals;
            if (blowerAudio) blowerAudio.Stop();
            if (idleAudio) idleAudio.Stop();
            if (blowerClip) UnityEngine.Object.Destroy(blowerClip);
            if (idleClip) UnityEngine.Object.Destroy(idleClip);
        }
    }
}
