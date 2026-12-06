using System.Collections;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    public sealed class SedanWiperService : MonoBehaviour
    {
        enum Step { Lift, FaultSweep, Clip, Remove, Fit, Lower, Test, Sweeping, Done }
        static readonly Vector3 Spindle=new Vector3(.169f,1.014f,.858f);
        static readonly Vector3 OtherSpindle=new Vector3(-.474f,1.012f,.858f);
        static readonly Vector3 Clip=new Vector3(.410f,1.046f,.788f);
        static readonly Vector3 SweepAxis=new Vector3(.015f,.754f,.657f).normalized;
        static readonly Vector3 OtherAxis=new Vector3(-.016f,.754f,.657f).normalized;
        static readonly Vector3 LiftAxis=new Vector3(0,.14f,1).normalized;
        static readonly Color Amber = new Color32(238,165,76,255);
        static readonly Color TestBlue = new Color32(103,185,196,255);
        Step step;
        WorkshopShift shop;
        AshfordServiceCar car;
        Transform pivot, mount, tray;
        BoxCollider cartCounter;
        WorkshopGrab worn, spare;
        PartFitGhost bladeFitGhost;
        GameObject key, sweepKey;
        LineRenderer[] streaks;
        TMPro.TextMeshPro newStockLabel, usedStockLabel, keyTag, sweepTag;
        Material streakInk;
        float checkedUntil;
        bool spareDispensed = true;
        public bool Complete => step == Step.Done;
        public bool SpareDispensed => spareDispensed;
        public bool CanReturnSpare => spareDispensed && step < Step.Lower && !(spare && spare.Held);
        public System.Action FaultObserved { get; set; }
        public System.Action StateChanged { get; set; }
        internal Transform ServicePoint => mount;
        internal Transform Target => step switch {
            Step.Remove => worn.transform, Step.Fit => spare.transform,
            Step.Test => sweepKey.transform, Step.FaultSweep or Step.Sweeping or Step.Done => mount,
            _ => key.transform
        };
        internal Transform GuideTarget => Complete && Time.unscaledTime>=checkedUntil ? null :
            step==Step.Fit && spare.Held ? mount : Target;
        internal string Location => step switch
        {
            Step.Lift => WorkshopLocale.Tr("No hand tool. Spare blade on the cart.","无需手持工具，新雨刷片在工具车上。"),
            Step.Fit when !spare.Held => WorkshopLocale.Tr("Pick up the marked blade on the cart top.","拿工具车台面上标出的那根。"),
            Step.Done => WorkshopLocale.Tr("Wiper cleared the glass.","雨刷已刮净玻璃。"),
            _ => WorkshopLocale.Tr("At the base of the windscreen.","操作点在挡风玻璃下沿。")
        };
        internal string Instruction
        {
            get
            {
                switch(step)
                {
                    case Step.Lift: return WorkshopLocale.Tr("Amber lifts the arm. Blue tests the fault.", "橙键抬臂，蓝键试刮。");
                    case Step.FaultSweep: return WorkshopLocale.Tr("The worn blade leaves streaks.", "旧雨刷刮过后仍有条纹。");
                    case Step.Clip: return WorkshopLocale.Tr("Trigger the blade clip to release it.", "用扳机松开雨刷片卡扣。");
                    case Step.Remove: return WorkshopLocale.Tr("Grip the worn blade and pull it off.", "抓住磨损的雨刷片并取下。");
                    case Step.Fit: return !spareDispensed
                        ? WorkshopLocale.Tr("Order a 16\" Wiper Blade at the Bay Parts Kiosk first.", "请先在车旁备件终端申领「16寸雨刷胶条」。")
                        : spare.Held
                            ? WorkshopLocale.Tr("Align the blade with the clip, then release.", "把新雨刷片对准卡扣，再松手。")
                            : WorkshopLocale.Tr("Take the replacement blade from the cart.", "从工具车拿起新的雨刷片。");
                    case Step.Lower: return WorkshopLocale.Tr("Trigger the control to lower the arm.", "用扳机按控制键，放下雨刷臂。");
                    case Step.Test: return WorkshopLocale.Tr("Trigger the blue button to test the new blade.", "用扳机按蓝键，测试新雨刷片。");
                    case Step.Done: return WorkshopLocale.Tr("New blade fitted. Sweep passed.", "新雨刷片已装好，刮扫测试通过。");
                    default: return WorkshopLocale.Tr("Watch the blade clear the glass.", "看雨刷片把玻璃刮干净。");
                }
            }
        }
        internal bool TestRunning => step==Step.Sweeping || step==Step.FaultSweep;
        internal bool HoldingBlade => worn && worn.Held || spare && spare.Held;
        bool Working => shop && !shop.Paused && !shop.PanelOpen && !shop.Player.Suspended && isActiveAndEnabled;

        public WorkshopGrab WornBladeGrab => worn;
        public WorkshopGrab SpareBladeGrab => spare;
        public WorkshopPushButton ArmKeyButton => key ? key.GetComponent<WorkshopPushButton>() : null;
        public WorkshopPushButton SweepKeyButton => sweepKey ? sweepKey.GetComponent<WorkshopPushButton>() : null;

        public void Build(WorkshopShift owner, WorkshopCartController cartRepo = null)
        {
            shop=owner;
            car=owner.FirstCar;
            car.Visible("Wiper16Blade",false);
            pivot=Node(transform,"Wiper spindle",Vector3.zero).transform;
            pivot.SetPositionAndRotation(car.Point(Spindle),car.Frame.rotation);
            mount=Node(pivot,"Blade clip",Clip-Spindle).transform;
            cartCounter=owner.Cart.Find("Counter").GetComponent<BoxCollider>();
            var counter=cartCounter.bounds;
            Vector3 trayLocal=new Vector3(.200f,owner.Cart.InverseTransformPoint(new Vector3(counter.center.x,counter.max.y,counter.center.z)).y+.009f,.26f);
            tray=cartRepo != null ? cartRepo.Own(owner.Cart,"Wiper blade rest",trayLocal) : Node(owner.Cart,"Wiper blade rest",trayLocal).transform;
            WorkshopMenuStyle.StockSlot(tray,new Vector3(0,-.007f,0),.044f,.352f);
            WorkshopMenuStyle.StockSlot(tray,new Vector3(.080f,-.007f,0),.044f,.352f);
            newStockLabel=WorkshopMenuStyle.StockLabel(tray,new Vector3(0,-.0068f,-.201f),.016f,-90f);
            usedStockLabel=WorkshopMenuStyle.StockLabel(tray,new Vector3(.080f,-.0068f,-.201f),.016f,-90f);
            WorkshopLocale.Changed+=RefreshStockLabel;
            RefreshStockLabel();
            worn=Blade("Worn wiper blade",true);
            spare=Blade("Replacement wiper blade",false);
            if (cartRepo != null)
            {
                cartRepo.RegisterOwned(worn.gameObject);
                cartRepo.RegisterOwned(spare.gameObject);
            }
            worn.AllowRayGrab=true; worn.MaxRayGrabDistance=2.15f;
            spare.AllowRayGrab=true; spare.MaxRayGrabDistance=2.15f;
            bladeFitGhost=new PartFitGhost(mount,spare.transform);
            DockOnCart(spare,0);
            worn.CanGrab=()=>step>=Step.Remove && Working;
            spare.CanGrab=()=>spareDispensed && step==Step.Fit && Working;
            key=Box(transform,"Wiper control",Vector3.zero,new Vector3(.085f,.046f,.068f),Amber);
            key.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            key.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.SafetyOrange;
            key.GetComponent<BoxCollider>().isTrigger=true;
            var keyBtn=Button(key,Operate);
            keyBtn.MaxRayDistance=2.5f;
            keyBtn.PromptProvider=()=>step==Step.Lift
                ? WorkshopLocale.Tr("Trigger · Lift wiper arm","扳机 · 抬起雨刷臂")
                : step==Step.Clip
                    ? WorkshopLocale.Tr("Trigger · Unclip blade latch","扳机 · 松开雨刷卡扣")
                    : WorkshopLocale.Tr("Trigger · Lower wiper arm","扳机 · 放下雨刷臂");
            keyTag=Label(transform,"",Vector3.zero,.015f);
            keyTag.fontStyle=TMPro.FontStyles.Bold;
            keyTag.color=Amber;
            WorkshopLocale.Apply(keyTag);
            sweepKey=Box(transform,"Wiper sweep test",Vector3.zero,new Vector3(.085f,.042f,.065f),TestBlue);
            sweepKey.GetComponent<MeshFilter>().sharedMesh=WorkshopToolModels.MakeBevelButtonMesh(Vector3.one);
            sweepKey.GetComponent<Renderer>().sharedMaterial=WorkshopToolModels.AnodizedTeal;
            sweepKey.GetComponent<BoxCollider>().isTrigger=true;
            sweepKey.transform.SetPositionAndRotation(car.Point(new Vector3(.604f,1.026f,.818f)),car.Frame.rotation);
            var sweepBtn=Button(sweepKey,Test);
            sweepBtn.MaxRayDistance=2.5f;
            sweepBtn.PromptProvider=()=>WorkshopLocale.Tr("Trigger · Spray & test wipers","扳机 · 喷水试刮雨刷");
            sweepTag=Label(transform,WorkshopLocale.Tr("Test sweep","试刮测试"),sweepKey.transform.position+Vector3.up*.055f,.015f);
            sweepTag.fontStyle=TMPro.FontStyles.Bold;
            sweepTag.color=TestBlue;
            WorkshopLocale.Apply(sweepTag);
            BuildStreaks();
            Refresh();
        }

        void RefreshStockLabel()
        {
            if (newStockLabel) { WorkshopLocale.Apply(newStockLabel); newStockLabel.text=WorkshopLocale.Tr("NEW","新件"); }
            if (usedStockLabel) { WorkshopLocale.Apply(usedStockLabel); usedStockLabel.text=WorkshopLocale.Tr("USED","旧件"); }
            if (key && sweepKey) Refresh();
        }

        void BuildStreaks()
        {
            var glass=car.Part("Glass_Windscreen");
            var projector=glass.gameObject.AddComponent<MeshCollider>();
            projector.sharedMesh=glass.GetComponent<MeshFilter>().sharedMesh;
            Physics.SyncTransforms();
            var unlitShader=Shader.Find("Universal Render Pipeline/Unlit");
            var inkTemplate=Resources.Load<Material>("WorkshopDisplayInk");
            streakInk=unlitShader
                ? new Material(unlitShader) { name="Wiper residue", color=new Color32(185,205,206,255) }
                : new Material(inkTemplate) { name="Wiper residue", color=new Color32(185,205,206,255) };
            streaks=new LineRenderer[3];
            for(int i=0;i<streaks.Length;i++)
            {
                var line=Node(transform,"Drying streak",Vector3.zero).AddComponent<LineRenderer>();
                line.useWorldSpace=true;
                line.sharedMaterial=streakInk;
                line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows=false;
                line.widthMultiplier=.006f+i*.001f;
                line.widthCurve=new AnimationCurve(new Keyframe(0,0),new Keyframe(.12f,1),
                    new Keyframe(.76f,1),new Keyframe(1,0));
                line.positionCount=15;
                for(int j=0;j<15;j++)
                {
                    float t=j/14f;
                    float y=1.135f+.098f*Mathf.Sin(t*Mathf.PI)+.035f*i;
                    var ray=new Ray(car.Point(new Vector3(.12f+t*.49f,y,1.08f)),-car.Frame.forward);
                    if(projector.Raycast(ray,out var hit,1f))
                        line.SetPosition(j,hit.point+car.Frame.forward*.006f+Vector3.up*.003f);
                    else line.SetPosition(j,car.Point(new Vector3(.12f+t*.49f,y,.835f-(y-.985f))));
                }
                streaks[i]=line;
            }
            projector.enabled=false;
            Destroy(projector);
        }

        WorkshopGrab Blade(string title,bool isWorn)
        {
            var item=Node(mount,title,Vector3.zero);
            var meshRenderer=car.CopyVisual("Wiper16Blade",item.transform);
            // Visually distinguish sun-faded weathered rubber (worn) from deep fresh graphite black (spare).
            var tint=new MaterialPropertyBlock();
            tint.SetColor("_BaseColor",isWorn ? new Color(.56f,.46f,.36f) : new Color(.14f,.16f,.18f));
            meshRenderer.SetPropertyBlock(tint);
            var shape=item.AddComponent<BoxCollider>();
            shape.size=new Vector3(.35f,.035f,.042f);
            var grab=Grab(item,OnBladeReleased);
            grab.Dock(mount,Vector3.zero,Quaternion.identity);
            return grab;
        }

        void SetArm(Vector3 axis,float angle)
        {
            car.Pose("Wiper16Arm",Spindle,axis,angle,Vector3.zero);
            pivot.rotation=car.Frame.rotation*Quaternion.AngleAxis(angle,axis);
        }

        bool HoodBlocksWiper()
        {
            if (shop && shop.ActiveJob is FirstSedanJob fs && fs.HoodOpen)
            {
                shop.Inform(WorkshopLocale.Tr("Close the front hood before servicing the windscreen wipers.", "请先合上引擎盖再操作前挡雨刷。"));
                return true;
            }
            return false;
        }

        public void SetSpareDispensed(bool dispensed)
        {
            if (!dispensed && step >= Step.Lower) return;
            spareDispensed = dispensed;
            if (spare && step < Step.Lower)
            {
                DockOnCart(spare, 0);
                spare.gameObject.SetActive(dispensed);
            }
            Refresh();
            StateChanged?.Invoke();
        }

        internal void Operate()
        {
            if(!Working || HoodBlocksWiper()) return;
            switch(step)
            {
                case Step.Lift: SetArm(LiftAxis,43); step=Step.Clip; FaultObserved?.Invoke(); break;
                case Step.Clip: step=Step.Remove; WorkshopAtmosphere.PlayRatchetClick(); FaultObserved?.Invoke(); break;
                case Step.Lower: SetArm(LiftAxis,0); step=Step.Test; WorkshopAtmosphere.PlayHoodClunk(); break;
                default: return;
            }
            shop.Player.Pulse(mount,.20f,.045f);
            Refresh();
            StateChanged?.Invoke();
        }

        void OnBladeReleased(WorkshopGrab part)
        {
            float distance=Vector3.Distance(part.transform.position,mount.position);
            if(part==worn)
            {
                if(step==Step.Remove && distance<=.07f)
                {
                    worn.Dock(mount,Vector3.zero,Quaternion.identity);
                }
                else
                {
                    if(step==Step.Remove) step=Step.Fit;
                    worn.ReturnHome=_=>DockOnCart(worn,.080f);
                    if(PartPlacementHelper.IsNearScrapBin(shop,part.transform.position,out var binRoot))
                    {
                        var binSlot=binRoot.Find("__ScrapRestSlot") ?? Node(binRoot,"__ScrapRestSlot",new Vector3(0f,.42f,0f)).transform;
                        worn.Dock(binSlot,Vector3.zero,Quaternion.Euler(0,90,0));
                        WorkshopAtmosphere.PlayHoodClunk();
                    }
                    else
                    {
                        DockOnCart(worn,.080f);
                        WorkshopAtmosphere.PlayUiClick();
                    }
                }
            }
            else if(step==Step.Fit)
            {
                if(distance<.36f)
                {
                    shop.RecordInstallAttempt();
                    spare.Dock(mount,Vector3.zero,Quaternion.identity);
                    shop.Player.Pulse(mount,.28f,.05f);
                    step=Step.Lower;
                }
                else
                {
                    DockOnCart(spare,0);
                }
            }
            else
            {
                DockOnCart(spare,0);
            }
            Refresh();
            StateChanged?.Invoke();
        }

        void DockOnCart(WorkshopGrab blade,float x)
        {
            var slot=Vector3.right*x;
            var rotation=Quaternion.Euler(0,90,0);
            blade.Dock(tray,slot,rotation);
            float clearance=cartCounter.bounds.max.y-blade.GetComponentInChildren<MeshRenderer>().bounds.min.y;
            blade.Dock(tray,slot+Vector3.up*clearance,rotation);
        }

        void Test()
        {
            if(!Working || HoodBlocksWiper() || step!=Step.Lift && step!=Step.Test) return;
            bool fitted=step==Step.Test;
            if(!fitted) FaultObserved?.Invoke();
            step=fitted ? Step.Sweeping : Step.FaultSweep;
            Refresh();
            StateChanged?.Invoke();
            StartCoroutine(Sweep(fitted));
        }

        IEnumerator Sweep(bool fitted)
        {
            for(float t=0;t<1f;)
            {
                if(Working)
                {
                    t=Mathf.Min(1,t+Time.deltaTime*.9f);
                    float sweep=Mathf.Sin(t*Mathf.PI);
                    float swing=fitted ? sweep*73f : sweep*(49f+3f*Mathf.Sin(t*36f));
                    SetArm(SweepAxis,swing);
                    MoveCompanion(sweep*73f);
                    if(fitted)
                        for(int i=0;i<streaks.Length;i++) if(t>.20f+i*.10f) streaks[i].enabled=false;
                }
                yield return null;
            }
            SetArm(SweepAxis,0);
            MoveCompanion(0);
            step=fitted ? Step.Done : Step.Lift;
            if(fitted)
            {
                checkedUntil=Time.unscaledTime+6f;
                WorkshopAtmosphere.CelebrateStep(mount.position);
            }
            Refresh();
            StateChanged?.Invoke();
        }
        void MoveCompanion(float angle)
        {
            car.Pose("WiperCompanionArm",OtherSpindle,OtherAxis,angle,Vector3.zero);
            car.Pose("WiperCompanionBlade",OtherSpindle,OtherAxis,angle,Vector3.zero);
        }
        void Update()
        {
            if (bladeFitGhost != null)
                bladeFitGhost.Refresh(step == Step.Fit && spare && spare.Held, spare ? spare.transform.position : Vector3.zero, .24f);
            if (shop && shop.Player && shop.Player.Head)
            {
                Vector3 headPos = shop.Player.Head.position;
                if (keyTag && key && key.activeInHierarchy)
                {
                    Vector3 away = keyTag.transform.position - headPos;
                    if (away.sqrMagnitude > .001f) keyTag.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
                }
                if (sweepTag && sweepKey && sweepKey.activeInHierarchy)
                {
                    Vector3 away = sweepTag.transform.position - headPos;
                    if (away.sqrMagnitude > .001f) sweepTag.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
                }
            }
        }

        void Refresh()
        {
            if (worn)
                worn.LockedPrompt = step < Step.Remove
                    ? WorkshopLocale.Tr("Trigger the orange button first to lift arm & unclip", "先按橙键抬起雨刷臂并松开卡扣")
                    : null;
            if (spare)
                spare.LockedPrompt = step < Step.Fit
                    ? WorkshopLocale.Tr("Remove the worn wiper blade from the glass first", "请先拆下前挡风玻璃上的旧雨刷片")
                    : null;
            bool showKey=step==Step.Lift || step==Step.Clip || step==Step.Lower;
            bool showSweep=step==Step.Lift || step==Step.Test;
            key.SetActive(showKey);
            sweepKey.SetActive(showSweep);
            key.transform.position=mount.position+car.Frame.right*.038f+Vector3.up*.032f;
            if (keyTag)
            {
                keyTag.gameObject.SetActive(showKey);
                keyTag.transform.SetPositionAndRotation(key.transform.position+Vector3.up*.055f,
                    Quaternion.LookRotation(-car.Frame.forward,Vector3.up));
                WorkshopLocale.Apply(keyTag);
                keyTag.text = step == Step.Lift ? WorkshopLocale.Tr("Lift arm","抬起雨刷臂")
                    : step == Step.Clip ? WorkshopLocale.Tr("Unclip blade","松开卡扣")
                    : WorkshopLocale.Tr("Lower arm","放下雨刷臂");
            }
            if (sweepTag)
            {
                sweepTag.gameObject.SetActive(showSweep);
                sweepTag.transform.SetPositionAndRotation(sweepKey.transform.position+Vector3.up*.055f,
                    Quaternion.LookRotation(-car.Frame.forward,Vector3.up));
                WorkshopLocale.Apply(sweepTag);
                sweepTag.text = WorkshopLocale.Tr("Test sweep","试刮测试");
            }
        }
        void OnDestroy()
        {
            WorkshopLocale.Changed-=RefreshStockLabel;
            if(tray) Destroy(tray.gameObject);
            if(streakInk) Destroy(streakInk);
        }
        void OnEnable() { if(car) car.Visible("Wiper16Blade",false); if(tray) tray.gameObject.SetActive(true); }
        void OnDisable()
        {
            if(tray) tray.gameObject.SetActive(false);
            if(!car) return;
            car.Pose("Wiper16Arm",Spindle,LiftAxis,0,Vector3.zero);
            MoveCompanion(0);
            car.Visible("Wiper16Blade",true);
        }
    }
}

