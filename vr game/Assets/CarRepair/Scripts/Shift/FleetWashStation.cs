using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    /// <summary>Reusable pistol-grip exterior mud wash (and optional quick wiper swap) shared across fleet vehicles.</summary>
    internal sealed class FleetWashStation : MonoBehaviour
    {
        static readonly Color Deep = new Color32(34, 51, 55, 255);
        static readonly Color MudColor = new Color32(92, 68, 46, 255);
        static readonly Color WornRubber = new Color32(142, 114, 86, 255);
        static readonly Color FreshRubber = new Color32(34, 41, 44, 255);
        static readonly Quaternion ParkedRotation = Quaternion.Euler(0, -90f, -9f);
        static readonly Vector3 TriggerRest = new Vector3(0, .019f, .048f);
        static readonly Vector3 TriggerPressed = new Vector3(0, .019f, .043f);
        const float SprayRange = 3.8f;

        sealed class MudPatch
        {
            public Transform transform;
            public Collider collider;
            public Vector3 baseScale;
            public float dirt = 1f;
            public bool cleaned;
        }

        WorkshopShift shop;
        ServiceStation activeStation;
        Action onChanged;
        Transform hook, nozzle, sprayTrigger;
        Renderer nozzleRenderer;
        WorkshopGrab gun;
        LineRenderer jet;
        ParticleSystem mist;
        Material waterMat, mistMat, mudMat;
        AudioSource spraySound;
        AudioClip hiss;
        TextMeshPro stationTag, wiperTag;
        GameObject wiperArmVisual;
        WorkshopPushButton wiperButton;
        bool hasWiperTask;
        bool wiperReplaced;
        readonly List<MudPatch> patches = new List<MudPatch>();
        bool cleanAnnounced;
        float nextHaptic;

        public bool Clean
        {
            get
            {
                for (int i = 0; i < patches.Count; i++)
                    if (!patches[i].cleaned) return false;
                return true;
            }
        }

        public bool WiperDone => !hasWiperTask || wiperReplaced;
        public bool AllDone => Clean && WiperDone;
        public bool GunHeld => gun && gun.Held;
        public Transform Hook => hook;
        public Transform WiperTarget => hasWiperTask && !wiperReplaced && wiperArmVisual ? wiperArmVisual.transform : null;
        public Transform ActiveMudTarget
        {
            get
            {
                for (int i = 0; i < patches.Count; i++)
                    if (!patches[i].cleaned && patches[i].transform) return patches[i].transform;
                return null;
            }
        }

        public void Build(WorkshopShift owner, ServiceStation station, Vector3 holsterWorldPos, Quaternion holsterWorldRot,
            Transform mudParent, Vector3[] patchLocalPositions, Vector3 patchNormalLocal, Action changedCallback)
        {
            shop = owner;
            activeStation = station;
            onChanged = changedCallback;

            var stand = WorkshopProps.Node(transform, "Fleet wash holster", Vector3.zero).transform;
            stand.SetPositionAndRotation(holsterWorldPos, holsterWorldRot);
            var post = WorkshopProps.Cylinder(stand, "Holster post", new Vector3(0, -.46f, 0), new Vector3(.036f, .46f, .036f), Deep);
            post.GetComponent<Collider>().enabled = false;
            post.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var cradle = WorkshopProps.Box(stand, "Gun cradle", new Vector3(0, .02f, 0), new Vector3(.085f, .095f, .055f), Deep);
            cradle.GetComponent<Collider>().enabled = false;
            cradle.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            hook = WorkshopProps.Node(stand, "Wash gun hook", new Vector3(0, .055f, .048f)).transform;
            stationTag = WorkshopProps.Label(stand, WorkshopLocale.Tr("WASH", "高压冲泥"), new Vector3(0, .145f, .02f), .024f);
            stationTag.color = new Color32(158, 228, 213, 255);
            WorkshopLocale.Apply(stationTag);

            BuildGun();
            BuildSprayFx();
            BuildMudPatches(mudParent, patchLocalPositions, patchNormalLocal);
        }

        public void AddQuickWiper(Transform parent, Vector3 localPos, Quaternion localRot)
        {
            hasWiperTask = true;
            wiperReplaced = false;
            var host = WorkshopProps.Node(parent, "Shared front wiper", localPos).transform;
            host.localRotation = localRot;
            var arm = WorkshopProps.Box(host, "Wiper blade body", Vector3.zero, new Vector3(.028f, .026f, .28f), WornRubber);
            arm.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            wiperArmVisual = arm;
            wiperButton = WorkshopProps.Button(arm, SwapWiper);
            wiperTag = WorkshopProps.Label(host, WorkshopLocale.Tr("SWAP WIPER", "更换雨刷"), new Vector3(0, .062f, 0), .020f);
            wiperTag.color = WorkshopMenuStyle.Amber;
            WorkshopLocale.Apply(wiperTag);
        }

        void SwapWiper()
        {
            if (wiperReplaced || shop.Paused || shop.PanelOpen) return;
            wiperReplaced = true;
            if (wiperArmVisual) wiperArmVisual.GetComponent<Renderer>().sharedMaterial = WorkshopProps.Finish(FreshRubber);
            if (wiperTag) wiperTag.gameObject.SetActive(false);
            if (wiperButton) wiperButton.enabled = false;
            WorkshopAtmosphere.CelebrateStep(wiperArmVisual ? wiperArmVisual.transform.position : transform.position);
            onChanged?.Invoke();
        }

        internal void CompleteForCheck()
        {
            for (int i = 0; i < patches.Count; i++)
            {
                patches[i].dirt = 0f;
                patches[i].cleaned = true;
                if (patches[i].transform) patches[i].transform.gameObject.SetActive(false);
            }
            cleanAnnounced = true;
            if (hasWiperTask && !wiperReplaced)
            {
                wiperReplaced = true;
                if (wiperArmVisual) wiperArmVisual.GetComponent<Renderer>().sharedMaterial = WorkshopProps.Finish(FreshRubber);
                if (wiperTag) wiperTag.gameObject.SetActive(false);
                if (wiperButton) wiperButton.enabled = false;
            }
            onChanged?.Invoke();
        }

        void BuildGun()
        {
            var item = WorkshopProps.Node(transform, "Fleet wash spray gun", Vector3.zero);
            item.SetActive(false);
            var grip = item.AddComponent<BoxCollider>();
            grip.center = new Vector3(0, -.005f, .016f);
            grip.size = new Vector3(.062f, .142f, .105f);
            var frame = item.transform;
            WorkshopToolModels.BuildWashGunVisuals(frame, false, out sprayTrigger, out nozzleRenderer, out _);
            nozzle = WorkshopProps.Node(frame, "Jet origin", new Vector3(0, .057f, .279f)).transform;

            gun = WorkshopProps.Grab(item, ReleaseGun);
            gun.ReturnHome = ReturnGun;
            gun.attachTransform = WorkshopProps.Node(frame, "Gun grip", Vector3.zero).transform;
            gun.SprayGrip = WorkshopProps.Node(frame, "Glove grip on wash handle", new Vector3(0, -.009f, .004f)).transform;
            gun.colliders.Clear();
            gun.colliders.Add(grip);
            gun.CanGrab = () => shop && shop.Station == activeStation && !shop.Paused && !shop.PanelOpen;
            item.SetActive(true);
            // Set after activation so WorkshopGrab.Awake() does not reset useDynamicAttach back to true.
            gun.useDynamicAttach = false;
            gun.attachEaseInTime = 0f;
            ReturnGun(gun);
        }

        void ReturnGun(WorkshopGrab item)
        {
            if (item && hook) item.Dock(hook, Vector3.zero, ParkedRotation);
        }

        void ReleaseGun(WorkshopGrab item)
        {
            if (shop && shop.Player && shop.Player.NaturalDropTools && hook &&
                Vector3.Distance(item.transform.position, hook.position) > .26f)
            {
                item.DropFreely(shop.Player);
                return;
            }
            ReturnGun(item);
        }

        void BuildSprayFx()
        {
            var shader = Resources.Load<Shader>("WashJet") ?? Shader.Find("Universal Render Pipeline/Unlit");
            waterMat = new Material(shader) { name = "Fleet wash water" };
            jet = WorkshopProps.Node(transform, "Fleet water jet", Vector3.zero).AddComponent<LineRenderer>();
            jet.sharedMaterial = waterMat;
            jet.useWorldSpace = true;
            jet.positionCount = 2;
            jet.startWidth = .016f;
            jet.endWidth = .055f;
            jet.shadowCastingMode = ShadowCastingMode.Off;
            jet.receiveShadows = false;
            jet.enabled = false;

            mist = WorkshopProps.Node(transform, "Fleet wash mist", Vector3.zero).AddComponent<ParticleSystem>();
            mist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = mist.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.12f, .22f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.3f, 1.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(.010f, .034f);
            main.startColor = new Color(.78f, .92f, 1f, .50f);
            main.gravityModifier = .5f;
            main.maxParticles = 64;
            var emission = mist.emission;
            emission.rateOverTime = 80;
            var shape = mist.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = .05f;
            shape.angle = 54;
            mistMat = new Material(waterMat) { name = "Fleet wash droplets" };
            if (mistMat.HasProperty("_ImpactMist")) mistMat.SetFloat("_ImpactMist", 1f);
            var mr = mist.GetComponent<ParticleSystemRenderer>();
            mr.sharedMaterial = mistMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;

            const int rate = 22050;
            var pcm = new float[rate];
            uint seed = 41921;
            float previous = 0;
            for (int i = 0; i < pcm.Length; i++)
            {
                seed = unchecked(seed * 1664525u + 1013904223u);
                float noise = (seed >> 8) / 8388608f - 1f;
                pcm[i] = (noise - previous) * .13f;
                previous = noise;
            }
            hiss = AudioClip.Create("Fleet spray hiss", pcm.Length, 1, rate, false);
            hiss.SetData(pcm, 0);
            spraySound = nozzle.gameObject.AddComponent<AudioSource>();
            spraySound.clip = hiss;
            spraySound.playOnAwake = false;
            spraySound.loop = true;
            spraySound.spatialBlend = 1f;
            spraySound.volume = .30f;
        }

        void BuildMudPatches(Transform parent, Vector3[] localPositions, Vector3 normalLocal)
        {
            mudMat = new Material(WorkshopProps.Finish(MudColor)) { name = "Fleet mud patch" };
            var rot = Quaternion.FromToRotation(Vector3.up, normalLocal.normalized);
            for (int i = 0; i < localPositions.Length; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Mud patch " + (i + 1);
                go.transform.SetParent(parent, false);
                go.transform.localPosition = localPositions[i];
                go.transform.localRotation = rot * Quaternion.Euler(0, i * 47f, 0);
                var scale = new Vector3(.17f + (i % 2) * .045f, .016f, .14f + ((i + 1) % 2) * .045f);
                go.transform.localScale = scale;
                var renderer = go.GetComponent<Renderer>();
                renderer.sharedMaterial = mudMat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                var col = go.GetComponent<SphereCollider>();
                col.isTrigger = true;
                col.radius = .62f;
                // Add an organic satellite splatter droplet so patches read as mud splashes, not smooth ovals.
                var drop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                drop.name = "Mud splatter";
                drop.GetComponent<Collider>().enabled = false;
                Destroy(drop.GetComponent<Collider>());
                drop.transform.SetParent(go.transform, false);
                drop.transform.localPosition = new Vector3((i % 2 == 0 ? .52f : -.52f), 0f, (i % 3 == 0 ? .38f : -.36f));
                drop.transform.localScale = new Vector3(.48f, .92f, .42f);
                var dropRenderer = drop.GetComponent<Renderer>();
                dropRenderer.sharedMaterial = mudMat;
                dropRenderer.shadowCastingMode = ShadowCastingMode.Off;
                dropRenderer.receiveShadows = false;
                patches.Add(new MudPatch { transform = go.transform, collider = col, baseScale = scale });
            }
        }

        void LateUpdate()
        {
            if (!shop) return;
            bool atStation = shop.Station == activeStation;
            if (stationTag)
            {
                stationTag.enabled = atStation && !GunHeld && !Clean;
                string txt = WorkshopLocale.Tr("WASH MUD", "高压冲泥");
                if (stationTag.text != txt) stationTag.text = txt;
            }
            if (wiperTag && hasWiperTask && !wiperReplaced)
            {
                wiperTag.gameObject.SetActive(atStation);
                string wtxt = WorkshopLocale.Tr("SWAP WIPER", "更换雨刷");
                if (wiperTag.text != wtxt) wiperTag.text = wtxt;
            }
            bool turbo = shop.Run.HasUpgrade(ToolUpgrade.TurboWash);
            if (nozzleRenderer) nozzleRenderer.sharedMaterial = turbo ? WorkshopToolModels.TitaniumGold : WorkshopToolModels.MachinedBrass;
            if (!GunHeld && gun && !gun.Dropped && !gun.Pulling && gun.transform.parent != hook) ReturnGun(gun);
            if (!atStation || shop.Paused || shop.PanelOpen || !GunHeld)
            {
                StopSpray();
                return;
            }
            var hand = gun.firstInteractorSelecting as WorkshopHandInteractor;
            bool triggerHeld = hand && hand.TriggerHeld && shop.Player.HandOperational(hand.transform);
            if (sprayTrigger) sprayTrigger.localPosition = triggerHeld ? TriggerPressed : TriggerRest;
            if (!triggerHeld)
            {
                StopSpray();
                return;
            }

            jet.startColor = turbo ? new Color(.62f, .96f, 1f, .96f) : new Color(.84f, .94f, 1f, .9f);
            jet.endColor = turbo ? new Color(.45f, .88f, 1f, .68f) : new Color(.71f, .87f, .96f, .54f);
            var ray = new Ray(nozzle.position, nozzle.forward);
            float bestDist = SprayRange;
            MudPatch hitPatch = null;
            Vector3 hitPoint = ray.GetPoint(SprayRange);
            Vector3 hitNormal = -ray.direction;

            for (int i = 0; i < patches.Count; i++)
            {
                var p = patches[i];
                if (p.cleaned || !p.collider) continue;
                if (p.collider.Raycast(ray, out var rh, bestDist))
                {
                    bestDist = rh.distance;
                    hitPatch = p;
                    hitPoint = rh.point;
                    hitNormal = rh.normal;
                }
            }
            if (hitPatch == null && Physics.Raycast(ray, out var envHit, SprayRange, ~0, QueryTriggerInteraction.Ignore))
            {
                bestDist = envHit.distance;
                hitPoint = envHit.point;
                hitNormal = envHit.normal;
            }

            jet.enabled = true;
            jet.startWidth = turbo ? .022f : .016f;
            jet.endWidth = (turbo ? .034f : .024f) + (turbo ? .082f : .060f) * bestDist;
            jet.SetPosition(0, ray.origin);
            jet.SetPosition(1, hitPoint);
            if (WorkshopAtmosphere.SoundEnabled && !spraySound.isPlaying) { spraySound.pitch = turbo ? 1.16f : 1f; spraySound.Play(); }
            else if (!WorkshopAtmosphere.SoundEnabled && spraySound.isPlaying) spraySound.Stop();
            if (Time.unscaledTime >= nextHaptic)
            {
                nextHaptic = Time.unscaledTime + .07f;
                hand.Pulse(hitPatch != null ? (turbo ? .15f : .11f) : .04f, .035f);
            }

            if (bestDist < SprayRange - .01f)
            {
                mist.transform.SetPositionAndRotation(hitPoint + hitNormal * .014f, Quaternion.LookRotation(hitNormal));
                if (!mist.isPlaying) mist.Play();
            }
            else if (mist.isPlaying) mist.Stop();

            float splashRadius = turbo ? .34f : .22f;
            float rate = turbo ? 1.85f : 1.05f;
            bool anyCleared = false;
            for (int i = 0; i < patches.Count; i++)
            {
                var p = patches[i];
                if (p.cleaned) continue;
                float d = Vector3.Distance(p.transform.position, hitPoint);
                if (p == hitPatch || d < splashRadius)
                {
                    float weight = p == hitPatch ? 1f : Mathf.Clamp01(1f - d / splashRadius);
                    p.dirt = Mathf.Max(0f, p.dirt - Time.deltaTime * rate * weight);
                    p.transform.localScale = p.baseScale * Mathf.Lerp(.25f, 1f, p.dirt);
                    if (p.dirt <= .01f)
                    {
                        p.cleaned = true;
                        p.transform.gameObject.SetActive(false);
                        anyCleared = true;
                    }
                }
            }

            if (anyCleared && Clean && !cleanAnnounced)
            {
                cleanAnnounced = true;
                WorkshopAtmosphere.CelebrateStep(hitPoint);
                onChanged?.Invoke();
            }
        }

        void StopSpray()
        {
            if (jet) jet.enabled = false;
            if (mist && mist.isPlaying) mist.Stop();
            if (spraySound && spraySound.isPlaying) spraySound.Stop();
        }

        void OnDestroy()
        {
            StopSpray();
            for (int i = 0; i < patches.Count; i++)
                if (patches[i].transform) Destroy(patches[i].transform.gameObject);
            if (waterMat) Destroy(waterMat);
            if (mistMat) Destroy(mistMat);
            if (mudMat) Destroy(mudMat);
            if (hiss) Destroy(hiss);
        }
    }
}
