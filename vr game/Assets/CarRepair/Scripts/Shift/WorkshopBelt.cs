using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair
{
    internal sealed class WorkshopBelt : MonoBehaviour
    {
        static readonly Color Dark = new Color32(38,51,54,255);
        static readonly Color Orange = new Color32(229,144,56,255);
        static readonly Quaternion HolsteredRotation = Quaternion.Euler(-74,0,0);
        WorkshopPlayer player;
        WorkshopGrab ratchet, lamp;
        readonly System.Collections.Generic.List<Renderer> ratchetAccentRenderers = new System.Collections.Generic.List<Renderer>();
        readonly System.Collections.Generic.List<Renderer> lampAccentRenderers = new System.Collections.Generic.List<Renderer>();
        readonly System.Collections.Generic.List<Collider> ratchetColliders = new System.Collections.Generic.List<Collider>();
        readonly System.Collections.Generic.List<Collider> lampColliders = new System.Collections.Generic.List<Collider>();
        readonly System.Collections.Generic.List<GameObject> ratchetSlotVisuals = new System.Collections.Generic.List<GameObject>();
        readonly System.Collections.Generic.List<GameObject> lampSlotVisuals = new System.Collections.Generic.List<GameObject>();
        readonly System.Collections.Generic.List<Renderer> ratchetAllRenderers = new System.Collections.Generic.List<Renderer>();
        readonly System.Collections.Generic.List<Renderer> lampAllRenderers = new System.Collections.Generic.List<Renderer>();
        Renderer lampLensRenderer;
        WorkshopPushButton pawl;
        Transform selector;
        TMPro.TextMeshPro setting;
        Transform looseTools;
        Light beam;
        AudioSource click;
        AudioClip clip;
        Renderer ratchetBinding, lampBinding;
        Material normalBinding, normalLampBinding, brightBinding;
        bool ratchetHolsterHaptic, lampHolsterHaptic;
        const float HolsterSnapRadius = .38f;
        TMPro.TextMeshPro pocketCue;
        bool shownCue;
        float cueEnd;
        public Transform Tip { get; private set; }
        public Transform RatchetSlot { get; private set; }
        public Transform LampSlot { get; private set; }
        public bool Loosen { get; private set; }
        public bool RatchetHeld => ratchet && ratchet.Held && player.HandOperational(ratchet.firstInteractorSelecting.transform);
        internal WorkshopHandInteractor RatchetHand => RatchetHeld ? ratchet.firstInteractorSelecting as WorkshopHandInteractor : null;
        internal bool TriggerHeld => RatchetHeld && ratchet.firstInteractorSelecting is WorkshopHandInteractor hand && hand.TriggerHeld;
        internal Transform Lever => selector;
        public bool Stowed => ratchet && !ratchet.Held && !ratchet.Dropped && !ratchet.Pulling &&
            lamp && !lamp.Held && !lamp.Dropped && !lamp.Pulling &&
            ratchet.transform.parent == RatchetSlot && lamp.transform.parent == LampSlot;
        public bool IsTool(IXRSelectInteractable target) => ReferenceEquals(target,ratchet) || ReferenceEquals(target,lamp);
        public bool IsSwitch(IXRInteractable target) => ReferenceEquals(target,pawl);

        internal void Setup(WorkshopPlayer owner)
        {
            player = owner;
            looseTools = owner.transform;
            RatchetSlot = Slot("Ratchet holster", Orange, ratchetSlotVisuals);
            LampSlot = Slot("Inspection lamp holster", new Color32(89,178,173,255), lampSlotVisuals);
            ratchetBinding = RatchetSlot.Find("Slot binding").GetComponent<Renderer>();
            lampBinding = LampSlot.Find("Slot binding").GetComponent<Renderer>();
            normalBinding = ratchetBinding.sharedMaterial;
            normalLampBinding = lampBinding.sharedMaterial;
            brightBinding = WorkshopProps.Finish(new Color32(255,232,122,255));
            pocketCue = WorkshopProps.Label(RatchetSlot,WorkshopLocale.Tr("RATCHET","棘轮"),Vector3.up*.104f,.015f);
            WorkshopLocale.Apply(pocketCue);
            pocketCue.gameObject.SetActive(false);
            var sounds = FindObjectOfType<PartAudio>(true);
            if (sounds) clip = sounds.socketIn ? sounds.socketIn : sounds.grab;
            click = gameObject.AddComponent<AudioSource>();
            click.playOnAwake = false;
            click.spatialBlend = .82f;
            click.minDistance = .20f;
            BuildRatchet();
            BuildLamp();
            Recall();
        }

        Transform Slot(string name,Color piping,System.Collections.Generic.List<GameObject> visuals)
        {
            // Ultra-slim hip clip holster so it stays out of the player's downward peripheral vision in VR.
            Transform slot = WorkshopProps.Node(transform,name,Vector3.zero).transform;
            visuals.Add(Box(slot,"Reinforced backing",new Vector3(0,-.016f,-.016f),new Vector3(.032f,.038f,.005f),Dark));
            visuals.Add(Box(slot,"Webbing loop",new Vector3(0,-.024f,.005f),new Vector3(.030f,.010f,.007f),Dark));
            visuals.Add(Box(slot,"Slot binding",new Vector3(0,-.020f,.009f),new Vector3(.030f,.0030f,.0030f),piping));
            return slot;
        }

        static GameObject Box(Transform parent,string name,Vector3 pos,Vector3 size,Color color)
        {
            GameObject go = WorkshopProps.Box(parent,name,pos,size,color);
            go.layer = 2; // Ignore Raycast so holster webbing never blocks hand rays or walking.
            var col = go.GetComponent<Collider>();
            if (col) { col.enabled = false; Destroy(col); }
            return go;
        }

        void BuildRatchet()
        {
            var item = WorkshopProps.Node(looseTools,"Reversible socket ratchet",Vector3.zero);
            item.SetActive(false);
            var handle = item.AddComponent<BoxCollider>();
            handle.size = new Vector3(.041f,.044f,.103f);
            handle.isTrigger = true;
            ratchetColliders.Add(handle);
            var t = item.transform;
            WorkshopToolModels.BuildRatchetVisuals(t,ratchetAccentRenderers);
            Tip = WorkshopProps.Node(t,"Socket face",new Vector3(0,-.043f,.133f)).transform;
            Tip.localRotation = Quaternion.LookRotation(Vector3.right,Vector3.up);
            ratchet = Configure(item,true);
            ratchet.colliders.Clear();
            ratchet.colliders.Add(handle);
            ratchetColliders.Add(PhysicalBox(t,"Shank contact",new Vector3(0,0,.083f),new Vector3(.018f,.012f,.080f)));
            ratchetColliders.Add(PhysicalBox(t,"Gear contact",new Vector3(0,0,.133f),new Vector3(.049f,.020f,.048f)));
            ratchetColliders.Add(PhysicalBox(t,"Socket contact",new Vector3(0,-.028f,.133f),new Vector3(.030f,.032f,.030f)));
            // Register this separate component after the handle so the two XRI targets own distinct colliders.
            var switchBase = WorkshopProps.Node(t,"Direction pawl",new Vector3(0,.020f,.123f));
            var pawlCol = switchBase.AddComponent<BoxCollider>();
            pawlCol.size = new Vector3(.043f,.021f,.041f);
            pawlCol.isTrigger = true;
            var lever = WorkshopToolModels.BuildRatchetLever(switchBase.transform);
            selector = lever.transform;
            ratchetAccentRenderers.Add(lever.GetComponent<Renderer>());
            pawl = WorkshopProps.Button(switchBase,Reverse);
            pawl.colliders.Clear();
            pawl.colliders.Add(pawlCol);
            setting = WorkshopProps.Label(t,"TIGHTEN",new Vector3(0,.0072f,.074f),.0062f);
            setting.transform.localRotation = Quaternion.Euler(90,0,0);
            setting.color = new Color32(20,26,30,255);
            setting.fontStyle = TMPro.FontStyles.Bold;
            item.SetActive(true);
            ratchetAllRenderers.Clear();
            ratchetAllRenderers.AddRange(item.GetComponentsInChildren<Renderer>(true));
            WorkshopLocale.Apply(setting);
            SetDirection(false);
            // WorkshopGrab.Awake resets grab defaults on first activation; restore fixed tool settings.
            ratchet.useDynamicAttach = false;
            ratchet.attachEaseInTime = 0f;
            ratchet.retainTransformParent = false;
            ratchet.movementType = XRBaseInteractable.MovementType.Instantaneous;
        }

        void BuildLamp()
        {
            var item = WorkshopProps.Node(looseTools,"Inspection lamp",Vector3.zero);
            item.SetActive(false);
            var handle = item.AddComponent<BoxCollider>();
            handle.size = new Vector3(.049f,.049f,.115f);
            handle.isTrigger = true;
            lampColliders.Add(handle);
            var t = item.transform;
            WorkshopToolModels.BuildLampVisuals(t,lampAccentRenderers,out lampLensRenderer);
            beam = WorkshopProps.Node(t,"Inspection beam",new Vector3(0,0,.087f)).AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.color = new Color(1f,.95f,.82f);
            beam.intensity = 4f;
            beam.range = 3.7f;
            beam.spotAngle = 48;
            beam.innerSpotAngle = 27;
            beam.shadows = LightShadows.None;
            beam.enabled = false;
            lamp = Configure(item,false);
            lamp.colliders.Clear();
            lamp.colliders.Add(handle);
            lampColliders.Add(PhysicalBox(t,"Lamp head contact",new Vector3(0,0,.063f),new Vector3(.050f,.050f,.042f)));
            item.SetActive(true);
            lampAllRenderers.Clear();
            lampAllRenderers.AddRange(item.GetComponentsInChildren<Renderer>(true));
            lamp.useDynamicAttach = false;
            lamp.attachEaseInTime = 0f;
            lamp.retainTransformParent = false;
            lamp.movementType = XRBaseInteractable.MovementType.Instantaneous;
        }

        static BoxCollider PhysicalBox(Transform parent,string name,Vector3 center,Vector3 size)
        {
            var piece=WorkshopProps.Node(parent,name,center);
            piece.layer=2;
            var col=piece.AddComponent<BoxCollider>();
            col.size=size;
            col.isTrigger=true;
            return col;
        }

        static void SyncToolColliders(WorkshopGrab tool, System.Collections.Generic.List<Collider> cols)
        {
            // Keep stowed/held belt tools as triggers so they never snag the player, workbench,
            // or dropped parts; switch to solid physics colliders only while dropped freely.
            bool solid = tool && tool.Dropped;
            for (int i = 0; i < cols.Count; i++)
                if (cols[i] && cols[i].isTrigger == solid) cols[i].isTrigger = !solid;
        }

        static void SetVisualsActive(System.Collections.Generic.List<GameObject> visuals, bool active)
        {
            for (int i = 0; i < visuals.Count; i++)
                if (visuals[i] && visuals[i].activeSelf != active) visuals[i].SetActive(active);
        }

        static void SetRenderersEnabled(System.Collections.Generic.List<Renderer> renderers, bool enabled)
        {
            for (int i = 0; i < renderers.Count; i++)
                if (renderers[i] && renderers[i].enabled != enabled) renderers[i].enabled = enabled;
        }

        bool IsAnyHandNear(Vector3 slotPos, float radius)
        {
            float r2 = radius * radius;
            if (player.LeftHand && (player.LeftHand.position - slotPos).sqrMagnitude <= r2) return true;
            if (player.RightHand && (player.RightHand.position - slotPos).sqrMagnitude <= r2) return true;
            return false;
        }

        WorkshopGrab Configure(GameObject item,bool isRatchet)
        {
            var grab = WorkshopProps.Grab(item,Release);
            grab.ReturnHome = HomeDock;
            grab.useDynamicAttach = false;
            WorkshopToolContact.Install(grab,player,isRatchet);
            // Keep ratchet's handle center (0,0,0) directly on ratchetAttach (centered inside the curled fingers) across all 3 cars!
            grab.attachTransform = WorkshopProps.Node(item.transform,"Palm grip",
                isRatchet ? Vector3.zero : new Vector3(0,.016f,-.010f)).transform;
            grab.retainTransformParent = false;
            grab.selectEntered.AddListener(args => { if (WorkshopAtmosphere.SoundEnabled && click && clip) click.PlayOneShot(clip,.22f); });
            return grab;
        }

        void Reverse()
        {
            SetDirection(!Loosen);
            player.Pulse(selector,.22f,.045f);
            if (WorkshopAtmosphere.SoundEnabled && click && clip) click.PlayOneShot(clip,.42f);
        }

        internal void SyncDirection(bool loosen)
        {
            if (Loosen != loosen) SetDirection(loosen);
        }

        void SetDirection(bool loosen)
        {
            Loosen = loosen;
            selector.localRotation = Quaternion.Euler(0,loosen ? -38 : 38,0);
            WorkshopLocale.Apply(setting);
            setting.text = loosen ? WorkshopLocale.Tr("LOOSEN","松开") : WorkshopLocale.Tr("TIGHTEN","拧紧");
        }

        void HomeDock(WorkshopGrab item)
        {
            if (!item || item.Held) return;
            Dock(item, item == ratchet ? RatchetSlot : LampSlot);
        }

        void Release(WorkshopGrab item)
        {
            // Zero-crouch UX: belt tools (ratchet & inspection lamp) always snap cleanly back to the hip holster when released!
            Transform homeSlot = item == ratchet ? RatchetSlot : LampSlot;
            Dock(item, homeSlot);
            player.Pulse(homeSlot, .22f, .035f);
            if (WorkshopAtmosphere.SoundEnabled && click && clip) click.PlayOneShot(clip, .55f);
        }

        internal void ApplyUpgrades(ShiftRun run)
        {
            if (run == null) return;
            bool speedRatchet = run.HasUpgrade(ToolUpgrade.SpeedRatchet);
            var ratchetMat = speedRatchet ? WorkshopToolModels.TitaniumGold : WorkshopToolModels.SafetyOrange;
            for (int i = 0; i < ratchetAccentRenderers.Count; i++)
                if (ratchetAccentRenderers[i]) ratchetAccentRenderers[i].sharedMaterial = ratchetMat;

            bool ledLamp = run.HasUpgrade(ToolUpgrade.LedLamp);
            var lampMat = ledLamp ? WorkshopToolModels.AnodizedCyan : WorkshopToolModels.SafetyOrange;
            for (int i = 0; i < lampAccentRenderers.Count; i++)
                if (lampAccentRenderers[i]) lampAccentRenderers[i].sharedMaterial = lampMat;
            if (lampLensRenderer) lampLensRenderer.sharedMaterial = WorkshopToolModels.LedLens(ledLamp);
            if (beam)
            {
                beam.color = ledLamp ? new Color(.90f, .97f, 1f) : new Color(1f, .95f, .82f);
                beam.intensity = ledLamp ? 6.8f : 4f;
                beam.range = ledLamp ? 5.6f : 3.7f;
                beam.spotAngle = ledLamp ? 68f : 48f;
                beam.innerSpotAngle = ledLamp ? 42f : 27f;
            }
        }

        static void Dock(WorkshopGrab tool,Transform slot)
        {
            if (tool && !tool.Held) tool.Dock(slot,Vector3.zero,HolsteredRotation);
        }

        static void FollowSlot(WorkshopGrab tool,Transform slot)
        {
            if (!tool || !slot || tool.Held || tool.Dropped || tool.Pulling || tool.transform.parent != slot) return;
            var pose = tool.GetTargetPose();
            var rotation = slot.rotation * HolsteredRotation;
            if ((pose.position-slot.position).sqrMagnitude > .00000001f || Quaternion.Angle(pose.rotation,rotation) > .03f ||
                tool.transform.localPosition.sqrMagnitude > .00000001f || Quaternion.Angle(tool.transform.localRotation,HolsteredRotation) > .03f)
                tool.Dock(slot,Vector3.zero,HolsteredRotation);
        }

        public void Recall()
        {
            if (ratchet && ratchet.Held && ratchet.interactionManager)
                ratchet.interactionManager.CancelInteractableSelection((IXRSelectInteractable)ratchet);
            if (lamp && lamp.Held && lamp.interactionManager)
                lamp.interactionManager.CancelInteractableSelection((IXRSelectInteractable)lamp);
            Dock(ratchet,RatchetSlot);
            Dock(lamp,LampSlot);
        }

        public void ResetTools()
        {
            if (ratchet.Held) ratchet.interactionManager.CancelInteractableSelection((IXRSelectInteractable)ratchet);
            if (lamp.Held) lamp.interactionManager.CancelInteractableSelection((IXRSelectInteractable)lamp);
            SetDirection(false);
            shownCue = false;
            cueEnd = 0;
            Recall();
        }

        public void CueRatchet()
        {
            if (shownCue || ratchet.Held) return;
            shownCue = true;
            cueEnd = Time.unscaledTime + 2.6f;
            if (WorkshopAtmosphere.SoundEnabled && click && clip) click.PlayOneShot(clip,.48f);
        }

        internal void Follow(Transform head,float floor,Quaternion torsoYaw)
        {
            if (!head || !RatchetSlot || !LampSlot) return;
            float baseHeight = Mathf.Clamp(head.position.y - floor - .55f,.48f,1.2f);
            float height = Mathf.Min(baseHeight + Mathf.Clamp(player.BeltHeight,-.14f,.28f), Mathf.Max(.48f, head.position.y - floor - .36f));
            transform.SetPositionAndRotation(player.WaistPosition(floor+height),torsoYaw);
            bool seated = player && player.IsSeatedInCabin;
            float x = seated ? .300f : (player.BeltFront ? .215f : .275f);
            float z = seated ? .040f : (player.BeltFront ? .140f : .000f);
            float seatDrop = seated ? -.14f : -.03f;
            int sign = player.LeftHanded ? -1 : 1;
            RatchetSlot.localPosition = new Vector3(x * sign, seatDrop, z);
            LampSlot.localPosition = new Vector3(-x * sign, seatDrop, z);
            RatchetSlot.position=player.FitPocket(RatchetSlot.position);
            LampSlot.position=player.FitPocket(LampSlot.position);
            FollowSlot(ratchet,RatchetSlot);
            FollowSlot(lamp,LampSlot);

            // Into-the-Radius / Half-Life: Alyx smart holster visibility:
            // When seated or looking steeply downward (>25 deg) with hands away from the hips (>34cm),
            // hide stowed holster webbing & tool meshes so they NEVER obstruct downward cabin/engine sightlines,
            // while keeping grab colliders 100% ACTIVE for effortless blind-grabbing and instant pop-in as a hand approaches!
            bool ratchetStowed = ratchet && !ratchet.Held && !ratchet.Dropped && !ratchet.Pulling && ratchet.transform.parent == RatchetSlot;
            bool lampStowed = lamp && !lamp.Held && !lamp.Dropped && !lamp.Pulling && lamp.transform.parent == LampSlot;
            bool lookingDown = head.forward.y < -.42f;
            bool showCueNow = ratchet && !ratchet.Held && Time.unscaledTime < cueEnd;
            bool handNearRatchet = IsAnyHandNear(RatchetSlot.position, .34f);
            bool handNearLamp = IsAnyHandNear(LampSlot.position, .34f);
            bool hideRatchetVisuals = (seated || lookingDown) && !handNearRatchet && !showCueNow;
            bool hideLampVisuals = (seated || lookingDown) && !handNearLamp;

            bool showRatchetPocket = !hideRatchetVisuals || !ratchetStowed;
            bool showLampPocket = !hideLampVisuals || !lampStowed;

            SetVisualsActive(ratchetSlotVisuals, showRatchetPocket);
            SetVisualsActive(lampSlotVisuals, showLampPocket);
            if (ratchet)
            {
                if (!ratchet.gameObject.activeSelf) ratchet.gameObject.SetActive(true);
                SetRenderersEnabled(ratchetAllRenderers, !ratchetStowed || !hideRatchetVisuals);
            }
            if (lamp)
            {
                if (!lamp.gameObject.activeSelf) lamp.gameObject.SetActive(true);
                SetRenderersEnabled(lampAllRenderers, !lampStowed || !hideLampVisuals);
            }
            SyncToolColliders(ratchet, ratchetColliders);
            SyncToolColliders(lamp, lampColliders);
            if (beam) beam.enabled = lamp && lamp.Held && player.HandOperational(lamp.firstInteractorSelecting.transform);
            bool show = showCueNow;
            if (pocketCue.gameObject.activeSelf != show) pocketCue.gameObject.SetActive(show);
            if (show)
            {
                string cueTxt = WorkshopLocale.Tr("RATCHET","棘轮");
                if (pocketCue.text != cueTxt) { WorkshopLocale.Apply(pocketCue); pocketCue.text = cueTxt; }
                pocketCue.transform.rotation = Quaternion.LookRotation(pocketCue.transform.position-head.position,Vector3.up);
            }
            if (setting)
            {
                string dirTxt = Loosen ? WorkshopLocale.Tr("LOOSEN","松开") : WorkshopLocale.Tr("TIGHTEN","拧紧");
                if (setting.text != dirTxt) { WorkshopLocale.Apply(setting); setting.text = dirTxt; }
            }
            bool ratchetInDropZone = ratchet && ratchet.Held &&
                (ratchet.transform.position - RatchetSlot.position).sqrMagnitude < HolsterSnapRadius * HolsterSnapRadius;
            if (ratchetInDropZone && !ratchetHolsterHaptic) player.Pulse(RatchetSlot, .12f, .022f);
            ratchetHolsterHaptic = ratchetInDropZone;

            bool lampInDropZone = lamp && lamp.Held &&
                (lamp.transform.position - LampSlot.position).sqrMagnitude < HolsterSnapRadius * HolsterSnapRadius;
            if (lampInDropZone && !lampHolsterHaptic) player.Pulse(LampSlot, .12f, .022f);
            lampHolsterHaptic = lampInDropZone;

            var trim = ratchetInDropZone || (show && Mathf.Repeat(cueEnd-Time.unscaledTime,.65f) < .40f) ? brightBinding : normalBinding;
            if (ratchetBinding.sharedMaterial != trim) ratchetBinding.sharedMaterial = trim;
            if (lampBinding)
            {
                var lTrim = lampInDropZone ? brightBinding : normalLampBinding;
                if (lampBinding.sharedMaterial != lTrim) lampBinding.sharedMaterial = lTrim;
            }
        }

        bool IsHandNear(Vector3 worldPos, float radius)
        {
            if (!player) return false;
            float sqr = radius * radius;
            if (player.LeftHand && (player.LeftHand.position - worldPos).sqrMagnitude <= sqr) return true;
            if (player.RightHand && (player.RightHand.position - worldPos).sqrMagnitude <= sqr) return true;
            return false;
        }
    }
}
