using TMPro;
using static CarRepair.WorkshopMenuStyle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using UnityEngine.XR;
using XRController=UnityEngine.InputSystem.XR.XRController;

namespace CarRepair
{
    [RequireComponent(typeof(Camera))]
    public sealed class WorkshopMainMenu : MonoBehaviour
    {
        public const string ScenePath="Assets/Scenes/Main Menu.unity";
        public const string WorkshopPath="Assets/Scenes/VR game.unity";
        Camera view;
        Transform panel, space;
        GameObject startKey, englishKey, chineseKey;
        TextMeshPro garageLabel, titleLabel, startLabel, helpLabel, englishLabel, chineseLabel;
        GameObject englishMark, chineseMark;
        LineRenderer[] pointers;
        VideoPlayer openingVideo;
        RenderTexture openingFeed;
        Material openingMaterial;
        readonly bool[] armed=new bool[2], startArmed=new bool[2];
        bool aligned, loading, ready;
        float anchorEyeHeight;
        UnityEngine.XR.InputDevice head;
        const float PanelDistance=1.52f;

        void Start()
        {
            view=GetComponent<Camera>();
            view.clearFlags=CameraClearFlags.SolidColor;
            view.backgroundColor=new Color32(75,72,66,255);
            view.cullingMask=WorkshopMenuStyle.Mask;
            view.nearClipPlane=.03f;

            panel=new GameObject("Workshop entry").transform;
            PlacePanel(transform.position,transform.rotation);

            Box("Folded metal edge",new Vector3(-.737f,.025f,.026f),new Vector3(.865f,.724f,.026f),Rim);
            Box("Shift sign",new Vector3(-.737f,.025f,.008f),new Vector3(.840f,.700f,.022f),Charcoal);
            Box("BAY 01 stripe",new Vector3(-1.112f,.251f,-.009f),new Vector3(.010f,.096f,.006f),Amber);
            Box("Language divider",new Vector3(-.739f,-.102f,-.010f),new Vector3(.692f,.002f,.004f),Rim);
            garageLabel=Caption(-1.083f,.286f,.029f,Amber,.69f);
            titleLabel=Caption(-1.083f,.176f,.076f,Paper,.69f);
            titleLabel.fontStyle=FontStyles.Bold;

            startKey=Box("Start shift",new Vector3(-.739f,.011f,-.010f),new Vector3(.692f,.103f,.018f),Amber,true);
            startLabel=Caption(-1.057f,.011f,.057f,InkDark,.63f,-.023f);
            startLabel.fontStyle=FontStyles.Bold;
            startLabel.fontWeight=FontWeight.Black;
            WorkshopProps.Button(startKey,StartShift).Style(startLabel,null,true,false);
            englishKey=Box("English",new Vector3(-.918f,-.179f,-.011f),new Vector3(.333f,.079f,.016f),Inset,true);
            chineseKey=Box("Chinese",new Vector3(-.561f,-.179f,-.011f),new Vector3(.333f,.079f,.016f),Inset,true);
            englishLabel=Caption(-1.043f,-.179f,.038f,Paper,.23f,-.023f);
            chineseLabel=Caption(-.685f,-.179f,.038f,Paper,.23f,-.023f);
            englishLabel.text="English";
            chineseLabel.text="简体中文";
            englishMark=LanguageMark(-.802f);
            chineseMark=LanguageMark(-.444f);
            WorkshopProps.Button(englishKey,()=>WorkshopLocale.SetChinese(false));
            WorkshopProps.Button(chineseKey,()=>WorkshopLocale.SetChinese(true));
            helpLabel=Caption(-1.083f,-.267f,.034f,Paper,.69f);
            WorkshopLocale.Changed+=RefreshText;
            RefreshText();
            AttachOpeningFilm();
            pointers=new[]{WorkshopMenuStyle.NewRay(null,Paper),WorkshopMenuStyle.NewRay(null,Amber)};
            WorkshopMenuStyle.MarkLayer(panel);
            panel.gameObject.SetActive(false);
            SceneManager.sceneLoaded+=PreviewLoaded;
            SceneManager.LoadSceneAsync(WorkshopPath,LoadSceneMode.Additive);
        }

        GameObject LanguageMark(float x) => Box("Current language",new Vector3(x,-.179f,-.024f),
            new Vector3(.014f,.014f,.003f),Down);

        void AttachOpeningFilm()
        {
            var clip=Resources.Load<VideoClip>("Video/OpeningCG");
            if(!clip) return;
            Box("Opening film rim",new Vector3(.42f,.025f,.040f),new Vector3(1.045f,.608f,.024f),Rim);
            Box("Opening film frame",new Vector3(.42f,.025f,.026f),new Vector3(1.020f,.583f,.020f),Charcoal);
            var screen=GameObject.CreatePrimitive(PrimitiveType.Quad);
            screen.name="Opening film";
            screen.transform.SetParent(panel,false);
            screen.transform.localPosition=new Vector3(.42f,.025f,.014f);
            screen.transform.localScale=new Vector3(1.0f,.5625f,1f);
            Destroy(screen.GetComponent<Collider>());
            openingFeed=new RenderTexture(1280,720,0){name="Opening CG feed"};
            openingFeed.Create();
            openingMaterial=new Material(Resources.Load<Material>("WorkshopDisplayInk")){mainTexture=openingFeed};
            screen.GetComponent<Renderer>().sharedMaterial=openingMaterial;
            openingVideo=gameObject.AddComponent<VideoPlayer>();
            openingVideo.playOnAwake=true;
            openingVideo.source=VideoSource.VideoClip;
            openingVideo.clip=clip;
            openingVideo.renderMode=VideoRenderMode.RenderTexture;
            openingVideo.targetTexture=openingFeed;
            openingVideo.audioOutputMode=VideoAudioOutputMode.None;
            openingVideo.timeUpdateMode=VideoTimeUpdateMode.UnscaledGameTime;
            openingVideo.isLooping=true;
            openingVideo.skipOnDrop=true;
            openingVideo.Play();
        }

        GameObject Box(string name,Vector3 at,Vector3 size,Color color,bool interactive=false)
        {
            var box=WorkshopProps.Box(panel,name,at,size,color);
            box.GetComponent<Collider>().enabled=interactive;
            WorkshopMenuStyle.Paint(box,color);
            return box;
        }

        void PreviewLoaded(Scene scene,LoadSceneMode mode)
        {
            if(scene.path!=WorkshopPath || mode!=LoadSceneMode.Additive) return;
            SceneManager.sceneLoaded-=PreviewLoaded;
            GameObject shell=null;
            foreach(var root in scene.GetRootGameObjects())
            {
                if(root.name=="ShopRoot") shell=root;
                if(root.name=="ShopRoot" || root.name=="ShopGrade" || root.name=="ShopReflection" || !root.activeSelf) continue;
                root.SetActive(false);
            }

            var car=shell ? shell.GetComponentInChildren<AshfordServiceCar>() : null;
            if(!car)
            {
                Debug.LogError("The workshop preview could not find the parked Ashford.");
                return;
            }

            // Keep the parked car clear in the preview. Start loads a fresh gameplay scene.
            var bay=shell.transform.Find("05_Props/CarBay");
            if(bay)
            {
                HideWorkshopFixture(bay.Find("Repair parts cart"),false);
                HideWorkshopFixture(bay.Find("VehicleLift"),true);
            }
            SceneManager.SetActiveScene(scene);
            space=new GameObject("Menu tracking space").transform;
            SceneManager.MoveGameObjectToScene(space.gameObject,gameObject.scene);
            Vector3 position=car.Point(new Vector3(1.45f,0,5.48f));
            position.y=0;
            var forward=Quaternion.AngleAxis(4f,Vector3.up)*-car.Frame.forward;
            space.SetPositionAndRotation(position,Quaternion.LookRotation(forward,Vector3.up));
            transform.SetParent(space,false);
            transform.localPosition=new Vector3(0,1.52f,0);
            transform.localRotation=Quaternion.identity;
            PlacePanel(transform.position,transform.rotation);
            panel.gameObject.SetActive(true);
            RefreshText();
            view.cullingMask=~0;
            ready=true;
        }

        void HideWorkshopFixture(Transform fixture,bool retainTracks)
        {
            if(!fixture) return;
            foreach(var renderer in fixture.GetComponentsInChildren<Renderer>())
            {
                if(!renderer.enabled || retainTracks && FirstSedanJob.IsWheelTrack(renderer.name)) continue;
                renderer.enabled=false;
            }
        }

        TextMeshPro Caption(float x,float y,float size,Color color,float width,float z=-.013f)
        {
            var label=WorkshopProps.Label(panel,"",new Vector3(x,y,z),size);
            label.color=color;
            label.alignment=TextAlignmentOptions.MidlineLeft;
            label.rectTransform.pivot=new Vector2(0,.5f);
            label.rectTransform.sizeDelta=new Vector2(width/label.transform.localScale.x,1f);
            label.enableAutoSizing=true;
            label.fontSizeMin=3.1f;
            label.fontSizeMax=4f;
            label.overflowMode=TextOverflowModes.Truncate;
            WorkshopLocale.Apply(label);
            return label;
        }

        void RefreshText()
        {
            var han=WorkshopLocale.ChineseFont;
            var font=WorkshopLocale.Chinese && han ? han : TMP_Settings.defaultFontAsset;
            if(font && garageLabel.font!=font)
                garageLabel.font=titleLabel.font=startLabel.font=helpLabel.font=font;
            if(han && chineseLabel.font!=han) chineseLabel.font=han;
            garageLabel.text=WorkshopLocale.Tr("ASHFORD MOTOR SERVICE  /  EST. 1984","阿什福德汽车维修站  /  创于 1984");
            titleLabel.text=WorkshopLocale.Tr("Workshop Shift","汽修车间");
            startLabel.text=WorkshopLocale.Tr("Enter workshop","开始维修");
            helpLabel.text=WorkshopLocale.Tr("A / X  or  point + trigger","按 A / X 或瞄准后扣扳机");
            englishKey.GetComponent<WorkshopPushButton>().Style(englishLabel,englishMark,false,!WorkshopLocale.Chinese);
            chineseKey.GetComponent<WorkshopPushButton>().Style(chineseLabel,chineseMark,false,WorkshopLocale.Chinese);
        }

        void OnDestroy()
        {
            WorkshopLocale.Changed-=RefreshText;
            SceneManager.sceneLoaded-=PreviewLoaded;
            if(openingVideo) openingVideo.Stop();
            if(openingFeed) { openingFeed.Release(); Destroy(openingFeed); }
            if(openingMaterial) Destroy(openingMaterial);
        }

        void PlacePanel(Vector3 eye,Quaternion rotation)
        {
            var forward=Vector3.ProjectOnPlane(rotation*Vector3.forward,Vector3.up);
            if(forward.sqrMagnitude<.02f)
                forward=Vector3.Cross(rotation*Vector3.right,Vector3.up);
            if(forward.sqrMagnitude<.02f) forward=Vector3.forward;
            forward.Normalize();
            panel.SetPositionAndRotation(eye+forward*PanelDistance,Quaternion.LookRotation(forward,Vector3.up));
            anchorEyeHeight=eye.y;
        }

        void UpdateMenuAnchor(Vector3 eye,Quaternion rotation)
        {
            if(!aligned)
            {
                aligned=true;
                PlacePanel(eye,rotation);
                Physics.SyncTransforms();
                return;
            }
            // Stay world-locked while looking around or making small movements. If the
            // player sits or stands after tracking begins, shift height, not pitch or yaw.
            if(Mathf.Abs(eye.y-anchorEyeHeight)<.18f) return;
            var position=panel.position;
            position.y=Mathf.Lerp(position.y,eye.y,1f-Mathf.Exp(-10f*Time.unscaledDeltaTime));
            panel.position=position;
            Physics.SyncTransforms();
        }

        void ApplyHeadPose()
        {
            if(!head.isValid) head=InputDevices.GetDeviceAtXRNode(XRNode.Head);
            Vector3 at=default;
            Quaternion rotation=default;
            bool hasPose=head.isValid &&
                (!head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked,out bool tracked) || tracked) &&
                head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyePosition,out at) &&
                head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation,out rotation);
            if(!hasPose)
            {
                // Match the gameplay rig's Input System HMD tracking when the
                // XR runtime does not populate the legacy centre-eye features.
                var hmd=InputSystem.GetDevice<UnityEngine.InputSystem.XR.XRHMD>();
                if(hmd==null || !hmd.isTracked.isPressed || (hmd.trackingState.ReadValue()&3)!=3) return;
                at=hmd.centerEyePosition.ReadValue();
                rotation=hmd.centerEyeRotation.ReadValue();
                if(Quaternion.Dot(rotation,rotation)<.9f)
                {
                    at=hmd.devicePosition.ReadValue();
                    rotation=hmd.deviceRotation.ReadValue();
                }
            }
            if(Quaternion.Dot(rotation,rotation)<.9f) return;
            if(!space) return;
            // Eye-origin runtimes report a centre-eye height near zero on the first frame.
            if(!aligned && at.y<.65f) space.position+=Vector3.up*(1.52f-at.y);
            transform.SetLocalPositionAndRotation(at,rotation);
            UpdateMenuAnchor(transform.position,transform.rotation);
        }

        void Update()
        {
            if(loading || !ready) return;
            ApplyHeadPose();
            float halfWidth=PanelDistance*Mathf.Tan(view.fieldOfView*Mathf.Deg2Rad*.5f)*view.aspect;
            panel.localScale=Vector3.one*Mathf.Clamp(halfWidth/1.30f,.58f,1);
            if(Keyboard.current?.enterKey.wasPressedThisFrame ?? false) { StartShift(); return; }
            Point(0,XRController.leftHand);
            Point(1,XRController.rightHand);
            if(Mouse.current==null) return;
            var aim=view.ScreenPointToRay(Mouse.current.position.ReadValue());
            if(!WorkshopMenuStyle.Pick(aim,out var button,out _)) return;
            button.PointAt(Mouse.current.leftButton.isPressed);
            if(Mouse.current.leftButton.wasPressedThisFrame) { WorkshopAtmosphere.PlayUiClick(); button.Pressed?.Invoke(); }
        }

        void Point(int index,XRController controller)
        {
            var ray=pointers[index];
            if(controller==null)
            {
                WorkshopMenuStyle.HideRay(ray);
                armed[index]=startArmed[index]=false;
                return;
            }
            bool start=controller.TryGetChildControl<ButtonControl>("primaryButton")?.isPressed ?? false;
            if(!start) startArmed[index]=true;
            else if(startArmed[index]) { startArmed[index]=false; StartShift(); return; }
            if(!controller.isTracked.isPressed || (controller.trackingState.ReadValue()&3)!=3)
            {
                WorkshopMenuStyle.HideRay(ray);
                armed[index]=false;
                return;
            }
            var at=controller.TryGetChildControl<Vector3Control>("pointerPosition");
            var pose=controller.TryGetChildControl<QuaternionControl>("pointerRotation");
            var rotation=pose?.ReadValue() ?? Quaternion.identity;
            bool hasAim=at!=null && pose!=null && Quaternion.Dot(rotation,rotation)>.9f;
            var rayPosition=hasAim ? at.ReadValue() : controller.devicePosition.ReadValue();
            var rayRotation=hasAim ? rotation : controller.deviceRotation.ReadValue();
            var aim=new Ray(space ? space.TransformPoint(rayPosition) : rayPosition,
                (space ? space.rotation*rayRotation : rayRotation)*Vector3.forward);
            bool hit=WorkshopMenuStyle.Pick(aim,out var button,out var end);
            WorkshopMenuStyle.DrawRay(ray,aim,end,hit);
            var trigger=controller.TryGetChildControl<AxisControl>("trigger");
            var click=controller.TryGetChildControl<ButtonControl>("triggerPressed") ??
                controller.TryGetChildControl<ButtonControl>("triggerButton");
            bool pressed=(click?.isPressed ?? false) || (trigger?.ReadValue() ?? 0)>.65f;
            if(hit) button.PointAt(pressed);
            if(!pressed) armed[index]=true;
            else if(armed[index])
            {
                armed[index]=false;
                if(hit) button.Pressed?.Invoke();
            }
        }

        public void StartShift()
        {
            if(loading || !ready) return;
            loading=true;
            Time.timeScale=1f;
            foreach(var pointer in pointers) WorkshopMenuStyle.HideRay(pointer);
            SceneManager.LoadSceneAsync(WorkshopPath,LoadSceneMode.Single);
        }
    }
}
