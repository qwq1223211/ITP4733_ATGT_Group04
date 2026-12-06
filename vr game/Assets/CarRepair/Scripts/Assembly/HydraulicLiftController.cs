using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    /// <summary>
    /// Reusable controller for the scene's 57-part two-post hydraulic VehicleLift:
    /// - Flat-bay tickets (#1 & #2) call ParkFlatBayLift() to hide posts/arms while keeping wheel tracks;
    /// - Underbody tickets (#3) drive dynamic 4-arm telescoping lift & synchronized vehicle elevation.
    /// </summary>
    public sealed class HydraulicLiftController : IDisposable
    {
        public const float StandardWorkHeight = .58f;

        readonly WorkshopShift shift;
        readonly AshfordServiceCar car;
        readonly Vector3 carBasePos;
        readonly List<(MeshRenderer r, bool wasEnabled)> toggledRenderers = new List<(MeshRenderer, bool)>();
        readonly List<(Transform t, Vector3 baseWorldPos)> movingParts = new List<(Transform, Vector3)>();
        readonly List<GameObject> ownedUi = new List<GameObject>();

        Transform realLiftRoot;
        GameObject bakedLiftFixed;
        bool restoreLiftActive, restoreBakedActive;
        float liftHeight, liftDemand;
        AudioSource pumpAudio;
        AudioClip pumpClip;
        TextMeshPro readout, upLabel, downLabel;

        public Transform UpButton { get; private set; }
        public Transform DownButton { get; private set; }
        public float CurrentHeight => liftHeight;
        public bool IsMoving => Mathf.Abs(liftHeight - liftDemand) > .001f;
        public bool AtWorkHeight => !IsMoving && Mathf.Abs(liftHeight - StandardWorkHeight) < .01f;
        public bool AtFloor => !IsMoving && liftHeight < .01f;
        public Func<float, bool> AllowsCommand { get; set; }
        public Action StateSettled { get; set; }

        public HydraulicLiftController(WorkshopShift owner, AshfordServiceCar vehicle, Action restoreMasts)
        {
            shift = owner;
            car = vehicle;
            carBasePos = car.Frame.position;
            Build(restoreMasts);
        }

        public static void ParkFlatBayLift(WorkshopShift shift, List<GameObject> parkedCollector, Action<Transform> hideMasts)
        {
            if (!shift || !shift.Cart || !shift.Cart.parent) return;
            var lift = shift.Cart.parent.Find("VehicleLift");
            if (!lift) return;
            hideMasts?.Invoke(lift);
            foreach (var piece in lift.GetComponentsInChildren<Transform>())
            {
                if (IsWheelTrack(piece.name) || (!piece.GetComponent<Renderer>() && !piece.GetComponent<Collider>())) continue;
                parkedCollector?.Add(piece.gameObject);
                piece.gameObject.SetActive(false);
            }
        }

        public static void RestoreFlatBayLift(List<GameObject> parkedCollector, Action restoreMasts)
        {
            if (parkedCollector != null)
            {
                for (int i = 0; i < parkedCollector.Count; i++)
                    if (parkedCollector[i]) parkedCollector[i].SetActive(true);
                parkedCollector.Clear();
            }
            restoreMasts?.Invoke();
        }

        public static bool IsWheelTrack(string item) =>
            item == "Wheel track" || item.StartsWith("Wheel track.", StringComparison.Ordinal);

        void Build(Action restoreMasts)
        {
            realLiftRoot = shift.Cart && shift.Cart.parent ? shift.Cart.parent.Find("VehicleLift") : null;
            Transform controlHost = null;
            if (realLiftRoot)
            {
                restoreLiftActive = realLiftRoot.gameObject.activeSelf;
                realLiftRoot.gameObject.SetActive(true);
                restoreMasts?.Invoke();

                var baked = realLiftRoot.Find("Combined Workshop lift fixed hardware");
                if (baked)
                {
                    bakedLiftFixed = baked.gameObject;
                    restoreBakedActive = bakedLiftFixed.activeSelf;
                    bakedLiftFixed.SetActive(false);
                }

                foreach (var t in realLiftRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (!t || t == realLiftRoot || (bakedLiftFixed && t.IsChildOf(bakedLiftFixed.transform))) continue;
                    t.gameObject.SetActive(true);
                    var mr = t.GetComponent<MeshRenderer>();
                    string n = t.name;
                    bool isArmPart = n.StartsWith("Arm sleeve", StringComparison.Ordinal) ||
                                     n.StartsWith("Telescoping arm", StringComparison.Ordinal) ||
                                     n.StartsWith("Adjuster", StringComparison.Ordinal) ||
                                     n.StartsWith("Pad carrier", StringComparison.Ordinal) ||
                                     n.StartsWith("Lift pad", StringComparison.Ordinal);
                    if (isArmPart)
                    {
                        if (mr && mr.enabled)
                        {
                            toggledRenderers.Add((mr, true));
                            mr.enabled = false;
                        }
                        continue;
                    }
                    if (mr && !mr.enabled)
                    {
                        toggledRenderers.Add((mr, false));
                        mr.enabled = true;
                    }
                    if (n.StartsWith("Carriage", StringComparison.Ordinal) || n.StartsWith("Swing pivot", StringComparison.Ordinal))
                        movingParts.Add((t, t.position));
                    else if (n == "Control housing")
                        controlHost = t;
                }
                BuildDynamicLiftArms(realLiftRoot);
            }

            Transform panelAnchor;
            if (controlHost)
            {
                panelAnchor = Node(realLiftRoot, "Hydraulic lift controls", Vector3.zero).transform;
                var b = controlHost.GetComponent<Renderer>() ? controlHost.GetComponent<Renderer>().bounds : new Bounds(controlHost.position, Vector3.one * .2f);
                Vector3 outward = b.center.x < carBasePos.x ? Vector3.left : Vector3.right;
                panelAnchor.position = new Vector3(b.center.x + outward.x * (b.extents.x + .035f), Mathf.Clamp(b.center.y - .13f, .96f, 1.15f), b.center.z);
                panelAnchor.rotation = Quaternion.LookRotation(-outward, Vector3.up);
            }
            else
            {
                panelAnchor = Node(shift.Bay, "Hydraulic lift controls", new Vector3(1.58f, 1.08f, 0f)).transform;
                panelAnchor.localRotation = Quaternion.Euler(0f, -90f, 0f);
            }
            ownedUi.Add(panelAnchor.gameObject);

            var plate = Box(panelAnchor, "Control faceplate", new Vector3(0, 0, .008f), new Vector3(.23f, .25f, .022f), Color.white);
            plate.GetComponent<Collider>().enabled = false;
            plate.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            plate.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;

            readout = Label(panelAnchor, "0 cm · FLOOR", new Vector3(0, .084f, -.009f), .020f);
            readout.color = WorkshopMenuStyle.Amber;
            WorkshopLocale.Apply(readout);

            var upGo = Box(panelAnchor, "Raise hydraulic lift", new Vector3(0, .016f, -.016f), new Vector3(.165f, .052f, .024f), Color.white);
            upGo.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            upGo.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.SafetyOrange;
            upGo.GetComponent<BoxCollider>().isTrigger = true;
            var upPush = Button(upGo, () => Command(StandardWorkHeight));
            upPush.MaxRayDistance = 2.8f;
            upPush.PromptProvider = () => WorkshopLocale.Tr("Trigger · Raise hydraulic lift", "扳机 · 升起双柱举升机");
            upLabel = Label(panelAnchor, WorkshopLocale.Tr("UP  RAISE", "升起举升机"), new Vector3(0, .016f, -.031f), .017f);
            upLabel.color = Color.white;
            upLabel.fontStyle = FontStyles.Bold;
            WorkshopLocale.Apply(upLabel);
            UpButton = upGo.transform;

            var dnGo = Box(panelAnchor, "Lower hydraulic lift", new Vector3(0, -.058f, -.016f), new Vector3(.165f, .052f, .024f), Color.white);
            dnGo.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            dnGo.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.AnodizedTeal;
            dnGo.GetComponent<BoxCollider>().isTrigger = true;
            var dnPush = Button(dnGo, () => Command(0f));
            dnPush.MaxRayDistance = 2.8f;
            dnPush.PromptProvider = () => WorkshopLocale.Tr("Trigger · Lower car to floor", "扳机 · 降下举升机落地");
            downLabel = Label(panelAnchor, WorkshopLocale.Tr("DOWN  LOWER", "降落落地"), new Vector3(0, -.058f, -.031f), .017f);
            downLabel.color = Color.white;
            downLabel.fontStyle = FontStyles.Bold;
            WorkshopLocale.Apply(downLabel);
            DownButton = dnGo.transform;

            pumpAudio = panelAnchor.gameObject.AddComponent<AudioSource>();
            pumpClip = MakeHydraulicHumClip();
            pumpAudio.clip = pumpClip;
            pumpAudio.loop = true;
            pumpAudio.playOnAwake = false;
            pumpAudio.spatialBlend = 1f;
            pumpAudio.volume = 0f;
            pumpAudio.Play();

            WorkshopLocale.Changed += RefreshReadout;
            RefreshReadout();
        }

        void BuildDynamicLiftArms(Transform liftRoot)
        {
            var armsHost = Node(liftRoot, "Dynamic hydraulic lift arms", Vector3.zero).transform;
            ownedUi.Add(armsHost.gameObject);
            var liftYellow = Finish(new Color32(216, 174, 44, 255));
            foreach (float sx in new[] { -1f, 1f })
            {
                foreach (float sz in new[] { -1f, 1f })
                {
                    Vector3 pivotPos = new Vector3(sx * 1.24f, .105f, sz * .085f);
                    Vector3 padPos = new Vector3(sx * .68f, .105f, sz * .74f);
                    Vector3 span = padPos - pivotPos;
                    float len = span.magnitude;
                    var arm = Node(armsHost, $"HydraulicArm_{(sx > 0 ? "R" : "L")}_{(sz > 0 ? "F" : "R")}", pivotPos).transform;
                    arm.localRotation = Quaternion.LookRotation(span.normalized, Vector3.up);

                    var knuckle = Cylinder(arm, "PivotKnuckle", Vector3.zero, new Vector3(.085f, .052f, .085f), Color.white);
                    knuckle.GetComponent<Collider>().enabled = false;
                    knuckle.GetComponent<Renderer>().sharedMaterial = liftYellow;

                    var outer = Box(arm, "OuterSleeve", new Vector3(0f, 0f, len * .30f), new Vector3(.092f, .072f, len * .56f), Color.white);
                    outer.GetComponent<Collider>().enabled = false;
                    outer.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
                    outer.GetComponent<Renderer>().sharedMaterial = liftYellow;

                    var inner = Box(arm, "InnerSlide", new Vector3(0f, 0f, len * .72f), new Vector3(.068f, .054f, len * .56f), Color.white);
                    inner.GetComponent<Collider>().enabled = false;
                    inner.GetComponent<MeshFilter>().sharedMesh = WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
                    inner.GetComponent<Renderer>().sharedMaterial = liftYellow;

                    var stemPost = Cylinder(arm, "PadAdjuster", new Vector3(0f, .058f, len), new Vector3(.042f, .058f, .042f), Color.white);
                    stemPost.GetComponent<Collider>().enabled = false;
                    stemPost.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.DarkGunmetal;

                    var pad = Cylinder(arm, "RubberLiftPad", new Vector3(0f, .112f, len), new Vector3(.135f, .018f, .135f), Color.white);
                    pad.GetComponent<Collider>().enabled = false;
                    pad.GetComponent<Renderer>().sharedMaterial = WorkshopToolModels.MatteRubber;
                }
            }
            movingParts.Add((armsHost, armsHost.position));
        }

        public bool Command(float targetMeters)
        {
            targetMeters = Mathf.Clamp(targetMeters, 0f, StandardWorkHeight);
            if (AllowsCommand != null && !AllowsCommand(targetMeters)) return false;
            liftDemand = targetMeters;
            if (shift && shift.Player && UpButton)
                shift.Player.Pulse(targetMeters > liftHeight ? UpButton : DownButton, .26f, .045f);
            return true;
        }

        public void SetHeightImmediate(float targetMeters)
        {
            liftDemand = liftHeight = Mathf.Clamp(targetMeters, 0f, StandardWorkHeight);
            ApplyElevation();
            RefreshReadout();
            StateSettled?.Invoke();
        }

        public void Tick(float dt, bool proSpeed = false)
        {
            if (IsMoving)
            {
                float speed = proSpeed ? .48f : .30f;
                liftHeight = Mathf.MoveTowards(liftHeight, liftDemand, speed * Mathf.Max(0f, dt));
                ApplyElevation();
                if (pumpAudio) pumpAudio.volume = WorkshopAtmosphere.SoundEnabled ? Mathf.MoveTowards(pumpAudio.volume, .24f, dt * 4f) : 0f;
                if (readout) readout.text = Mathf.RoundToInt(liftHeight * 100f) + " cm";
                if (!IsMoving)
                {
                    liftHeight = liftDemand;
                    ApplyElevation();
                    RefreshReadout();
                    WorkshopAtmosphere.PlayHoodClunk();
                    StateSettled?.Invoke();
                }
            }
            else if (pumpAudio)
            {
                pumpAudio.volume = Mathf.MoveTowards(pumpAudio.volume, 0f, dt * 6f);
            }
        }

        public void MuteAudio()
        {
            if (pumpAudio) pumpAudio.volume = 0f;
        }

        void RefreshReadout()
        {
            var font = WorkshopLocale.Chinese && WorkshopLocale.ChineseFont ? WorkshopLocale.ChineseFont : TMP_Settings.defaultFontAsset;
            if (upLabel)
            {
                if (font && upLabel.font != font) upLabel.font = font;
                upLabel.text = WorkshopLocale.Tr("UP  RAISE", "升起举升机");
            }
            if (downLabel)
            {
                if (font && downLabel.font != font) downLabel.font = font;
                downLabel.text = WorkshopLocale.Tr("DOWN  LOWER", "降落落地");
            }
            if (!readout || IsMoving) return;
            if (font && readout.font != font) readout.font = font;
            readout.text = AtWorkHeight
                ? WorkshopLocale.Tr("58 cm · LOCKED", "58 cm · 已锁")
                : WorkshopLocale.Tr("0 cm · FLOOR", "0 cm · 落地");
        }

        void ApplyElevation()
        {
            Vector3 upDelta = Vector3.up * liftHeight;
            if (car) car.Frame.position = carBasePos + upDelta;
            for (int i = 0; i < movingParts.Count; i++)
                if (movingParts[i].t) movingParts[i].t.position = movingParts[i].baseWorldPos + upDelta;
            Physics.SyncTransforms();
        }

        static AudioClip MakeHydraulicHumClip()
        {
            const int rate = 22050;
            var rng = new System.Random(733);
            var data = new float[rate];
            for (int i = 0; i < rate; i++)
            {
                float t = (float)i / rate;
                data[i] = .11f * Mathf.Sin(2f * Mathf.PI * 112f * t) + .05f * Mathf.Sin(2f * Mathf.PI * 224f * t) + ((float)rng.NextDouble() - .5f) * .025f;
            }
            var clip = AudioClip.Create("HydraulicLiftPump", rate, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        public void Dispose()
        {
            WorkshopLocale.Changed -= RefreshReadout;
            if (pumpAudio) pumpAudio.Stop();
            if (pumpClip) UnityEngine.Object.Destroy(pumpClip);
            if (car) car.Frame.position = carBasePos;
            for (int i = 0; i < movingParts.Count; i++)
                if (movingParts[i].t) movingParts[i].t.position = movingParts[i].baseWorldPos;
            movingParts.Clear();
            Physics.SyncTransforms();
            for (int i = 0; i < toggledRenderers.Count; i++)
                if (toggledRenderers[i].r) toggledRenderers[i].r.enabled = toggledRenderers[i].wasEnabled;
            toggledRenderers.Clear();
            if (bakedLiftFixed) bakedLiftFixed.SetActive(restoreBakedActive);
            if (realLiftRoot) realLiftRoot.gameObject.SetActive(restoreLiftActive);
            for (int i = ownedUi.Count - 1; i >= 0; i--)
                if (ownedUi[i]) { ownedUi[i].SetActive(false); UnityEngine.Object.Destroy(ownedUi[i]); }
            ownedUi.Clear();
        }
    }
}
