using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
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
        Transform panel;
        GameObject startKey, englishKey, chineseKey;
        TextMeshPro garageLabel, titleLabel, subtitleLabel, startLabel, helpLabel, bayLabel, languageLabel;
        Material coverMaterial;
        static readonly Color32 Ink = new Color32(19,27,27,255), Rail = new Color32(48,62,60,255),
            Paper = new Color32(242,231,205,255), Mist = new Color32(165,185,176,255),
            Brass = new Color32(207,159,89,255), ButtonInk = new Color32(12,13,9,255);
        LineRenderer[] pointers;
        readonly bool[] armed=new bool[2];
        bool aligned, loading;

        void Start()
        {
            view=GetComponent<Camera>();
            view.clearFlags=CameraClearFlags.SolidColor;
            view.backgroundColor=new Color32(12,18,18,255);
            view.cullingMask=WorkshopMenuStyle.Mask;
            view.nearClipPlane=.03f;
            panel=new GameObject("Workshop entry").transform;
            PlacePanel();
            BuildFascia();
            garageLabel=Caption(-.735f,.326f,.036f,Brass,TextAlignmentOptions.MidlineLeft);
            titleLabel=Caption(-.741f,.173f,.110f,Paper,TextAlignmentOptions.MidlineLeft);
            titleLabel.fontStyle=FontStyles.Bold;
            subtitleLabel=Caption(-.735f,-.006f,.038f,Mist,TextAlignmentOptions.MidlineLeft);

            startKey=Box("Start shift",new Vector3(-.461f,-.132f,0),new Vector3(.547f,.106f,.026f),Brass,true);
            startLabel=Caption(-.675f,-.132f,.051f,ButtonInk,TextAlignmentOptions.MidlineLeft,-.018f);
            startLabel.fontStyle=FontStyles.Bold;
            Box("Brass switch upper lip",new Vector3(-.461f,-.083f,-.014f),new Vector3(.535f,.003f,.002f),new Color32(244,204,139,255));
            Arrow(-.222f,-.132f,ButtonInk);
            WorkshopProps.Button(startKey,StartShift);

            languageLabel=Caption(-.735f,-.233f,.025f,Mist,TextAlignmentOptions.MidlineLeft);
            englishKey=Box("English",new Vector3(-.605f,-.294f,0),new Vector3(.252f,.073f,.022f),Ink,true);
            chineseKey=Box("Chinese",new Vector3(-.334f,-.294f,0),new Vector3(.252f,.073f,.022f),Ink,true);
            WorkshopProps.Button(englishKey,()=>WorkshopLocale.SetChinese(false));
            WorkshopProps.Button(chineseKey,()=>WorkshopLocale.SetChinese(true));
            Caption(-.605f,-.294f,.036f,Paper,z:-.016f).text="English";
            Caption(-.334f,-.294f,.036f,Paper,z:-.016f).text="简体中文";
            helpLabel=Caption(-.735f,-.381f,.027f,Mist,TextAlignmentOptions.MidlineLeft);
            bayLabel=Caption(.028f,-.349f,.032f,Mist,TextAlignmentOptions.MidlineLeft,-.025f);
            Caption(.730f,-.349f,.043f,Paper,TextAlignmentOptions.MidlineRight,-.025f).text="ASHFORD 64";
            WorkshopLocale.Changed+=RefreshText;
            RefreshText();
            pointers=new[]{WorkshopMenuStyle.NewRay(null,WorkshopMenuStyle.Mint),
                WorkshopMenuStyle.NewRay(null,new Color32(255,192,105,255))};
            WorkshopMenuStyle.MarkLayer(panel);
        }

        GameObject Box(string name,Vector3 at,Vector3 size,Color color,bool interactive=false)
        {
            var box=WorkshopProps.Box(panel,name,at,size,color);
            box.GetComponent<Collider>().enabled=interactive;
            WorkshopMenuStyle.Paint(box,color);
            return box;
        }

        void BuildFascia()
        {
            Box("Rolled steel enclosure",new Vector3(0,0,.045f),new Vector3(1.64f,.88f,.055f),Rail);
            Box("Deep enamel face",new Vector3(0,0,.018f),new Vector3(1.609f,.847f,.017f),Ink);
            Box("Service index rule",new Vector3(-.465f,.289f,-.007f),new Vector3(.54f,.003f,.002f),Rail);
            Box("Archive label line",new Vector3(.379f,-.304f,-.024f),new Vector3(.728f,.003f,.002f),Rail);
            Box("Workshop brass tag",new Vector3(-.733f,.387f,-.012f),new Vector3(.083f,.006f,.002f),Brass);
            foreach(float x in new[]{-.783f,.783f})
                foreach(float y in new[]{-.407f,.407f})
                    Box("Recess fastener",new Vector3(x,y,-.006f),new Vector3(.009f,.009f,.003f),Rail);

            var cover=Resources.Load<Texture2D>("WorkshopMenuCover");
            if(!cover) return;
            var photo=GameObject.CreatePrimitive(PrimitiveType.Quad);
            photo.name="Ashford service bay photograph";
            photo.transform.SetParent(panel,false);
            photo.transform.localPosition=new Vector3(.217f,.052f,-.011f);
            photo.transform.localScale=new Vector3(1.15f,.735f,1);
            photo.GetComponent<Collider>().enabled=false;
            var renderer=photo.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            coverMaterial=new Material(Resources.Load<Shader>("WorkshopMenuCoverFade")) { name="Service bay cover" };
            coverMaterial.mainTexture=cover;
            coverMaterial.color=new Color32(227,219,193,255);
            float crop=Mathf.Min(1f,(1.15f/.735f)/(cover.width/(float)cover.height));
            coverMaterial.mainTextureScale=new Vector2(crop,1);
            coverMaterial.mainTextureOffset=new Vector2((1-crop)*.52f,0);
            renderer.sharedMaterial=coverMaterial;
        }

        void Arrow(float x,float y,Color color)
        {
            var a=Box("Entry arrow upper",new Vector3(x,y+.008f,-.017f),new Vector3(.027f,.0035f,.002f),color);
            a.transform.localRotation=Quaternion.Euler(0,0,-38);
            var b=Box("Entry arrow lower",new Vector3(x,y-.008f,-.017f),new Vector3(.027f,.0035f,.002f),color);
            b.transform.localRotation=Quaternion.Euler(0,0,38);
        }

        TextMeshPro Caption(float x,float y,float size,Color color,
            TextAlignmentOptions alignment=TextAlignmentOptions.Center,float z=-.015f)
        {
            var label=WorkshopProps.Label(panel,"",new Vector3(x,y,z),size);
            label.color=color;
            label.alignment=alignment;
            if(alignment==TextAlignmentOptions.MidlineLeft) label.rectTransform.pivot=new Vector2(0,.5f);
            if(alignment==TextAlignmentOptions.MidlineRight) label.rectTransform.pivot=new Vector2(1,.5f);
            label.rectTransform.sizeDelta=new Vector2(7f,2.2f);
            label.lineSpacing=-10;
            WorkshopLocale.Apply(label);
            return label;
        }

        void RefreshText()
        {
            garageLabel.text=WorkshopLocale.Tr("ASHFORD / MOTOR SERVICE","阿什福德汽车维修站");
            titleLabel.text=WorkshopLocale.Tr("Workshop\nShift","汽修\n车间");
            subtitleLabel.text=WorkshopLocale.Tr("Wash • inspect • repair","清洗 / 检查 / 维修");
            startLabel.text=WorkshopLocale.Tr("Enter workshop","开始维修");
            helpLabel.text=WorkshopLocale.Tr("Aim + trigger   /   Enter or click","手柄指向并扣扳机 / 回车或点击");
            languageLabel.text=WorkshopLocale.Tr("LANGUAGE","界面语言");
            WorkshopMenuStyle.Paint(englishKey,LanguageColour(false,!WorkshopLocale.Chinese));
            WorkshopMenuStyle.Paint(chineseKey,LanguageColour(false,WorkshopLocale.Chinese));
            bayLabel.text=WorkshopLocale.Tr("SERVICE BAY 01","01 / 维修工位");
        }

        static Color LanguageColour(bool hovered,bool selected) => hovered ? new Color32(78,106,98,255) :
            selected ? new Color32(51,77,68,255) : new Color32(31,43,41,255);

        void OnDestroy()
        {
            WorkshopLocale.Changed-=RefreshText;
            if(coverMaterial) Destroy(coverMaterial);
        }

        void PlacePanel()
        {
            var forward=Vector3.ProjectOnPlane(transform.forward,Vector3.up).normalized;
            if(forward.sqrMagnitude<.5f) forward=Vector3.forward;
            panel.SetPositionAndRotation(transform.position+forward*1.52f-Vector3.up*.025f,
                Quaternion.LookRotation(forward,Vector3.up));
        }

        void ApplyHeadPose()
        {
            var head=InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if(!head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyePosition,out var at) ||
                !head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation,out var rotation)) return;
            transform.SetPositionAndRotation(at,rotation);
            if(!aligned) { aligned=true; PlacePanel(); Physics.SyncTransforms(); }
        }

        void Update()
        {
            if(loading) return;
            ApplyHeadPose();
            if(Keyboard.current?.enterKey.wasPressedThisFrame ?? false) { StartShift(); return; }
            var left=Point(0,XRController.leftHand);
            var right=Point(1,XRController.rightHand);
            GameObject mouseHover=null;
            if(Mouse.current!=null)
            {
                var aim=view.ScreenPointToRay(Mouse.current.position.ReadValue());
                if(WorkshopMenuStyle.Pick(aim,out var button,out _))
                {
                    mouseHover=button.gameObject;
                    if(Mouse.current.leftButton.wasPressedThisFrame) button.Pressed?.Invoke();
                }
            }
            bool Hover(GameObject key) => left==key || right==key || mouseHover==key;
            WorkshopMenuStyle.Paint(startKey,Hover(startKey) ? new Color32(239,194,123,255) : Brass);
            WorkshopMenuStyle.Paint(englishKey,LanguageColour(Hover(englishKey),!WorkshopLocale.Chinese));
            WorkshopMenuStyle.Paint(chineseKey,LanguageColour(Hover(chineseKey), WorkshopLocale.Chinese));
        }

        GameObject Point(int index,XRController controller)
        {
            var ray=pointers[index];
            if(controller==null || !controller.isTracked.isPressed || (controller.trackingState.ReadValue()&3)!=3)
            { ray.enabled=false; armed[index]=false; return null; }
            var at=controller.TryGetChildControl<Vector3Control>("pointerPosition");
            var pose=controller.TryGetChildControl<QuaternionControl>("pointerRotation");
            var rotation=pose?.ReadValue() ?? Quaternion.identity;
            bool hasAim=at!=null && pose!=null && Quaternion.Dot(rotation,rotation)>.9f;
            var aim=new Ray(hasAim ? at.ReadValue() : controller.devicePosition.ReadValue(),
                (hasAim ? rotation : controller.deviceRotation.ReadValue())*Vector3.forward);
            bool hit=WorkshopMenuStyle.Pick(aim,out var button,out var end);
            WorkshopMenuStyle.DrawRay(ray,aim,end,hit);
            var trigger=controller.TryGetChildControl<AxisControl>("trigger");
            var click=controller.TryGetChildControl<ButtonControl>("triggerPressed") ??
                controller.TryGetChildControl<ButtonControl>("triggerButton");
            bool pressed=(click?.isPressed ?? false) || (trigger?.ReadValue() ?? 0)>.65f;
            if(!pressed) armed[index]=true;
            else if(armed[index])
            {
                armed[index]=false;
                if(hit) button.Pressed?.Invoke();
            }
            return hit ? button.gameObject : null;
        }

        public void StartShift()
        {
            if(loading) return;
            loading=true;
            Time.timeScale=1f;
            SceneManager.LoadSceneAsync(WorkshopPath,LoadSceneMode.Single);
        }
    }
}
