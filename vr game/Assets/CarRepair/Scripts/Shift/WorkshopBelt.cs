using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair
{
    internal sealed class WorkshopBelt : MonoBehaviour
    {
        static readonly Color Steel = new Color32(166,184,186,255);
        static readonly Color Dark = new Color32(38,51,54,255);
        static readonly Color Orange = new Color32(229,144,56,255);
        static readonly Quaternion HolsteredRotation = Quaternion.Euler(-74,0,0);
        WorkshopPlayer player;
        WorkshopGrab ratchet, lamp;
        WorkshopPushButton pawl;
        Transform selector;
        TMPro.TextMeshPro setting;
        Transform looseTools;
        Light beam;
        AudioSource click;
        AudioClip clip;
        Renderer ratchetBinding;
        Material normalBinding, brightBinding;
        TMPro.TextMeshPro pocketCue;
        bool shownCue;
        bool firstSedan, pocketed;
        Transform firstTray;
        float cueEnd;
        public Transform Tip { get; private set; }
        public Transform RatchetSlot { get; private set; }
        public Transform LampSlot { get; private set; }
        public bool Loosen { get; private set; }
        public bool RatchetHeld => ratchet && ratchet.Held && player.HandOperational(ratchet.firstInteractorSelecting.transform);
        internal WorkshopHandInteractor RatchetHand => RatchetHeld ? ratchet.firstInteractorSelecting as WorkshopHandInteractor : null;
        internal bool TriggerHeld => RatchetHeld && ratchet.firstInteractorSelecting is WorkshopHandInteractor hand && hand.TriggerHeld;
        internal Transform Lever => selector;
        public bool Stowed => ratchet && !ratchet.Held && (firstSedan ||
            lamp && !lamp.Held && ratchet.transform.parent == RatchetSlot && lamp.transform.parent == LampSlot);
        public bool IsTool(IXRSelectInteractable target) => ReferenceEquals(target,ratchet) || ReferenceEquals(target,lamp);
        public bool IsSwitch(IXRInteractable target) => ReferenceEquals(target,pawl);

        internal void Setup(WorkshopPlayer owner)
        {
            player = owner;
            looseTools = owner.transform;
            RatchetSlot = Slot("Ratchet holster", Orange);
            LampSlot = Slot("Inspection lamp holster", new Color32(89,178,173,255));
            ratchetBinding = RatchetSlot.Find("Slot binding").GetComponent<Renderer>();
            normalBinding = ratchetBinding.sharedMaterial;
            brightBinding = WorkshopProps.Finish(new Color32(255,232,122,255));
            pocketCue = WorkshopProps.Label(RatchetSlot,"RATCHET",Vector3.up*.104f,.015f);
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

        Transform Slot(string name,Color piping)
        {
            Transform slot = WorkshopProps.Node(transform,name,Vector3.zero).transform;
            Box(slot,"Reinforced backing",new Vector3(0,-.026f,-.028f),new Vector3(.073f,.115f,.012f),Dark);
            Box(slot,"Webbing loop",new Vector3(0,-.040f,.010f),new Vector3(.065f,.020f,.014f),Dark);
            Box(slot,"Left strap",new Vector3(-.029f,-.04f,-.008f),new Vector3(.010f,.020f,.044f),Dark);
            Box(slot,"Right strap",new Vector3(.029f,-.04f,-.008f),new Vector3(.010f,.020f,.044f),Dark);
            Box(slot,"Slot binding",new Vector3(0,-.033f,.018f),new Vector3(.065f,.004f,.004f),piping);
            return slot;
        }

        static GameObject Box(Transform parent,string name,Vector3 pos,Vector3 size,Color color)
        {
            GameObject go = WorkshopProps.Box(parent,name,pos,size,color);
            go.GetComponent<Collider>().enabled = false;
            return go;
        }

        static GameObject Tube(Transform parent,string name,Vector3 pos,float diameter,float length,Color color, bool lengthwise)
        {
            GameObject go = WorkshopProps.Cylinder(parent,name,pos,new Vector3(diameter,length*.5f,diameter),color);
            go.GetComponent<Collider>().enabled = false;
            if (lengthwise) go.transform.localRotation = Quaternion.Euler(90,0,0);
            return go;
        }

        void BuildRatchet()
        {
            var item = WorkshopProps.Node(looseTools,"Reversible socket ratchet",Vector3.zero);
            var handle = item.AddComponent<BoxCollider>();
            handle.size = new Vector3(.041f,.044f,.103f);
            var t = item.transform;
            Tube(t,"Rubber grip",Vector3.zero,.031f,.108f,Dark,true);
            for (int i = 0; i < 5; ++i)
                Tube(t,"Knurled rib",new Vector3(0,0,-.042f+i*.018f),.033f,.004f,Orange,true);
            Box(t,"Drop forged shank",new Vector3(0,0,.083f),new Vector3(.018f,.012f,.080f),Steel);
            Tube(t,"Ratchet gear housing",new Vector3(0,0,.133f),.052f,.020f,Steel,false);
            Tube(t,"Socket",new Vector3(0,-.021f,.133f),.030f,.033f,Dark,false);
            Tube(t,"Socket mouth",new Vector3(0,-.040f,.133f),.033f,.006f,Steel,false);
            Tip = WorkshopProps.Node(t,"Socket face",new Vector3(0,-.043f,.133f)).transform;
            Tip.localRotation = Quaternion.LookRotation(Vector3.right,Vector3.up);
            ratchet = Configure(item,true);
            PhysicalBox(t,"Shank contact",new Vector3(0,0,.083f),new Vector3(.018f,.012f,.080f));
            PhysicalBox(t,"Gear contact",new Vector3(0,0,.133f),new Vector3(.049f,.020f,.048f));
            PhysicalBox(t,"Socket contact",new Vector3(0,-.028f,.133f),new Vector3(.030f,.032f,.030f));
            // Register this separate component after the handle so the two XRI targets own distinct colliders.
            var switchBase = WorkshopProps.Node(t,"Direction pawl",new Vector3(0,.020f,.123f));
            switchBase.AddComponent<BoxCollider>().size = new Vector3(.043f,.021f,.041f);
            selector = Box(switchBase.transform,"Reversing lever",new Vector3(0,.007f,0),new Vector3(.012f,.009f,.029f),Orange).transform;
            pawl = WorkshopProps.Button(switchBase,Reverse);
            setting = WorkshopProps.Label(t,"TIGHTEN",new Vector3(0,.009f,.068f),.0064f);
            setting.transform.localRotation = Quaternion.Euler(90,0,0);
            SetDirection(false);
        }

        void BuildLamp()
        {
            var item = WorkshopProps.Node(looseTools,"Inspection lamp",Vector3.zero);
            item.AddComponent<BoxCollider>().size = new Vector3(.049f,.049f,.115f);
            var t = item.transform;
            Tube(t,"Lamp body",Vector3.zero,.037f,.106f,Dark,true);
            for (int i=0;i<3;++i)
                Tube(t,"Impact seal",new Vector3(0,0,-.042f+i*.041f),.041f,.007f,Orange,true);
            Tube(t,"Lamp head",new Vector3(0,0,.061f),.055f,.037f,Steel,true);
            Tube(t,"Reflector lens",new Vector3(0,0,.081f),.047f,.005f,new Color32(213,241,235,255),true);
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
            PhysicalBox(t,"Lamp head contact",new Vector3(0,0,.063f),new Vector3(.050f,.050f,.042f));
        }

        static void PhysicalBox(Transform parent,string name,Vector3 center,Vector3 size)
        {
            var piece=WorkshopProps.Node(parent,name,center);
            piece.layer=2;
            piece.AddComponent<BoxCollider>().size=size;
        }

        WorkshopGrab Configure(GameObject item,bool isRatchet)
        {
            var grab = WorkshopProps.Grab(item,Release);
            grab.useDynamicAttach = false;
            WorkshopToolContact.Install(grab,player,isRatchet);
            grab.attachTransform = WorkshopProps.Node(item.transform,"Palm grip",new Vector3(0,.016f,-.010f)).transform;
            grab.retainTransformParent = false;
            grab.selectEntered.AddListener(args => { if (click && clip) click.PlayOneShot(clip,.22f); });
            return grab;
        }

        void Reverse()
        {
            SetDirection(!Loosen);
            player.Pulse(selector,.22f,.045f);
            if (click && clip) click.PlayOneShot(clip,.42f);
        }

        void SetDirection(bool loosen)
        {
            Loosen = loosen;
            selector.localRotation = Quaternion.Euler(0,loosen ? -38 : 38,0);
            setting.text = loosen ? "LOOSEN" : "TIGHTEN";
        }

        void Release(WorkshopGrab item)
        {
            if (firstSedan && item==ratchet)
            {
                var pos=item.transform.position;
                var leftDistance=(LampSlot.position-pos).sqrMagnitude;
                var rightDistance=(RatchetSlot.position-pos).sqrMagnitude;
                pocketed=Mathf.Min(leftDistance,rightDistance)<.15f*.15f;
                if (pocketed) Dock(item,leftDistance<rightDistance ? LampSlot : RatchetSlot);
                else ReturnFirstRatchet();
            }
            else Dock(item,item==ratchet ? RatchetSlot : LampSlot);
            if (click && clip) click.PlayOneShot(clip,.55f);
        }

        public void SetFirstSedanTools(bool enabled)
        {
            if (firstSedan==enabled || !ratchet || !lamp) return;
            if (ratchet.Held) ratchet.interactionManager.CancelInteractableSelection((IXRSelectInteractable)ratchet);
            if (lamp.Held) lamp.interactionManager.CancelInteractableSelection((IXRSelectInteractable)lamp);
            firstSedan=enabled;
            // Under the curved fingers instead of inside the palm mesh. The anchor
            // remains common to both mirrored hands and is used by the socket solver.
            ratchet.attachTransform.localPosition=enabled ? new Vector3(0,.027f,-.017f) : new Vector3(0,.016f,-.010f);
            firstTray=null;
            pocketed=false;
            lamp.gameObject.SetActive(!enabled);
            ratchet.gameObject.SetActive(!enabled);
            pawl.enabled=!enabled;
            SetDirection(false);
            Dock(ratchet,RatchetSlot);
            Dock(lamp,LampSlot);
        }

        public void PlaceFirstRatchet(Transform tray)
        {
            if (!firstSedan || !ratchet) return;
            firstTray=tray;
            if (!tray && ratchet.Held)
            {
                ratchet.interactionManager.CancelInteractableSelection((IXRSelectInteractable)ratchet);
                pocketed=true;
                Dock(ratchet,RatchetSlot);
            }
            if (!ratchet.Held && !pocketed) ReturnFirstRatchet();
        }

        void ReturnFirstRatchet()
        {
            pocketed=false;
            if (firstTray)
            {
                ratchet.gameObject.SetActive(true);
                ratchet.Dock(firstTray,Vector3.zero,Quaternion.identity);
            }
            else
            {
                Dock(ratchet,RatchetSlot);
                ratchet.gameObject.SetActive(false);
            }
        }

        static void Dock(WorkshopGrab tool,Transform slot)
        {
            if (tool && !tool.Held) tool.Dock(slot,Vector3.zero,HolsteredRotation);
        }

        static void FollowSlot(WorkshopGrab tool,Transform slot)
        {
            if (tool.Held || tool.transform.parent != slot) return;
            var pose = tool.GetTargetPose();
            var rotation = slot.rotation * HolsteredRotation;
            // XRGrabInteractable applies a dirty world target on the next physics or dynamic tick.
            // Rebase it when the holster moves, including the first station warp in the same frame as Dock.
            if ((pose.position-slot.position).sqrMagnitude > .00000001f || Quaternion.Angle(pose.rotation,rotation) > .03f ||
                tool.transform.localPosition.sqrMagnitude > .00000001f || Quaternion.Angle(tool.transform.localRotation,HolsteredRotation) > .03f)
                tool.Dock(slot,Vector3.zero,HolsteredRotation);
        }

        public void Recall()
        {
            if (firstSedan)
            {
                if (!ratchet.Held && !pocketed) ReturnFirstRatchet();
                return;
            }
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
            if (click && clip) click.PlayOneShot(clip,.48f);
        }

        internal void Follow(Transform head,float floor,Quaternion torsoYaw)
        {
            float height = Mathf.Clamp(head.position.y - floor - .55f,.52f,1.2f) + Mathf.Clamp(player.BeltHeight,-.14f,.28f);
            transform.SetPositionAndRotation(player.WaistPosition(floor+height),torsoYaw);
            float x = player.BeltFront ? .145f : .205f;
            float z = player.BeltFront ? .255f : .09f;
            int sign = player.LeftHanded ? -1 : 1;
            RatchetSlot.localPosition = new Vector3(x * sign,0,z);
            LampSlot.localPosition = new Vector3(-x * sign,0,z);
            RatchetSlot.position=player.FitPocket(RatchetSlot.position);
            LampSlot.position=player.FitPocket(LampSlot.position);
            FollowSlot(ratchet,RatchetSlot);
            if (firstSedan && pocketed) FollowSlot(ratchet,LampSlot);
            FollowSlot(lamp,LampSlot);
            beam.enabled = lamp.Held && player.HandOperational(lamp.firstInteractorSelecting.transform);
            bool show = !ratchet.Held && Time.unscaledTime < cueEnd;
            if (pocketCue.gameObject.activeSelf != show) pocketCue.gameObject.SetActive(show);
            if (show) pocketCue.transform.rotation = Quaternion.LookRotation(pocketCue.transform.position-head.position,Vector3.up);
            var trim = show && Mathf.Repeat(cueEnd-Time.unscaledTime,.65f) < .40f ? brightBinding : normalBinding;
            if (ratchetBinding.sharedMaterial != trim) ratchetBinding.sharedMaterial = trim;
        }
    }
}
