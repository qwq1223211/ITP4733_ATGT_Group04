using System.Collections;
using UnityEngine;
using static CarRepair.WorkshopProps;

namespace CarRepair
{
    public sealed class SedanWiperService : MonoBehaviour
    {
        enum Step { Lift, Clip, Remove, Fit, Lower, Test, Sweeping, Done }
        static readonly Vector3 Spindle=new Vector3(.169f,1.014f,.858f);
        static readonly Vector3 OtherSpindle=new Vector3(-.474f,1.012f,.858f);
        static readonly Vector3 Clip=new Vector3(.410f,1.046f,.788f);
        static readonly Vector3 SweepAxis=new Vector3(.015f,.754f,.657f).normalized;
        static readonly Vector3 OtherAxis=new Vector3(-.016f,.754f,.657f).normalized;
        static readonly Vector3 LiftAxis=new Vector3(0,.14f,1).normalized;
        static readonly Color Rubber = new Color32(39,43,44,255);
        static readonly Color Amber = new Color32(238,165,76,255);
        Step step;
        WorkshopShift shop;
        AshfordServiceCar car;
        Transform pivot, mount, tray;
        BoxCollider cartCounter;
        WorkshopGrab worn, spare;
        GameObject key;
        LineRenderer[] streaks;
        public bool Complete => step == Step.Done;
        internal Transform Target => step == Step.Remove ? worn.transform : step == Step.Fit ? spare.transform : key.transform;
        internal Transform GuideTarget => step==Step.Fit && spare.Held ? mount : Target;
        internal string Instruction
        {
            get
            {
                switch(step)
                {
                    case Step.Lift: return WorkshopLocale.Tr("Trigger the amber control to lift the arm.", "用扳机按橙色键，抬起雨刷臂。");
                    case Step.Clip: return WorkshopLocale.Tr("Trigger the blade clip to release it.", "用扳机松开雨刷片卡扣。");
                    case Step.Remove: return WorkshopLocale.Tr("Grip the worn blade and pull it off.", "抓住磨损的雨刷片并取下。");
                    case Step.Fit: return spare.Held
                        ? WorkshopLocale.Tr("Align the blade with the clip, then release.", "把新雨刷片对准卡扣，再松手。")
                        : WorkshopLocale.Tr("Take the replacement blade from the cart.", "从工具车拿起新的雨刷片。");
                    case Step.Lower: return WorkshopLocale.Tr("Trigger the control to lower the arm.", "用扳机按控制键，放下雨刷臂。");
                    case Step.Test: return WorkshopLocale.Tr("Trigger the sweep test.", "用扳机启动刮扫测试。");
                    default: return WorkshopLocale.Tr("Watch the blade clear the glass.", "看雨刷片把玻璃刮干净。");
                }
            }
        }
        internal bool TestRunning => step==Step.Sweeping;
        internal bool HoldingBlade => worn && worn.Held || spare && spare.Held;
        bool Working => shop && !shop.Paused && !shop.PanelOpen && !shop.Player.Suspended && isActiveAndEnabled;

        public void Build(WorkshopShift owner)
        {
            shop=owner;
            car=owner.FirstCar;
            car.Visible("Wiper16Blade",false);
            pivot=Node(transform,"Wiper spindle",Vector3.zero).transform;
            pivot.SetPositionAndRotation(car.Point(Spindle),car.Frame.rotation);
            mount=Node(pivot,"Blade clip",Clip-Spindle).transform;
            cartCounter=owner.Cart.Find("Counter").GetComponent<BoxCollider>();
            var counter=cartCounter.bounds;
            tray=Node(owner.Cart,"Wiper blade rest",new Vector3(.275f,owner.Cart.InverseTransformPoint(new Vector3(counter.center.x,counter.max.y,counter.center.z)).y+.009f,.26f)).transform;
            worn=Blade("Worn wiper blade");
            spare=Blade("Replacement wiper blade");
            DockOnCart(spare,0);
            worn.CanGrab=()=>step==Step.Remove && Working;
            spare.CanGrab=()=>step==Step.Fit && Working;
            key=Box(transform,"Wiper control",Vector3.zero,new Vector3(.06f,.032f,.046f),Amber);
            Button(key,Operate);
            streaks=new LineRenderer[3];
            for(int i=0;i<streaks.Length;i++)
            {
                var line=Node(transform,"Drying streak",Vector3.zero).AddComponent<LineRenderer>();
                line.useWorldSpace=true;
                line.sharedMaterial=Finish(new Color32(154,174,178,255));
                line.widthMultiplier=.003f+i*.001f;
                line.positionCount=15;
                for(int j=0;j<15;j++)
                {
                    float t=j/14f;
                    float along=.06f+.11f*Mathf.Sin(t*Mathf.PI)+.02f*i;
                    line.SetPosition(j,car.Point(Clip+new Vector3(-.16f+t*.36f,.657f*along,-.754f*along)));
                }
                streaks[i]=line;
            }
            Refresh();
        }

        WorkshopGrab Blade(string title)
        {
            var item=Node(mount,title,Vector3.zero);
            car.CopyVisual("Wiper16Blade",item.transform);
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

        internal void Operate()
        {
            if(!Working) return;
            switch(step)
            {
                case Step.Lift: SetArm(LiftAxis,43); step=Step.Clip; break;
                case Step.Clip: step=Step.Remove; break;
                case Step.Lower: SetArm(LiftAxis,0); step=Step.Test; break;
                case Step.Test: step=Step.Sweeping; StartCoroutine(Sweep()); break;
                default: return;
            }
            shop.Player.Pulse(mount,.20f,.045f);
            Refresh();
        }

        void OnBladeReleased(WorkshopGrab part)
        {
            float distance=Vector3.Distance(part.transform.position,mount.position);
            if(part==worn)
            {
                if(step==Step.Remove && distance>.07f)
                {
                    DockOnCart(worn,.053f);
                    step=Step.Fit;
                }
                else worn.Dock(mount,Vector3.zero,Quaternion.identity);
            }
            else if(step==Step.Fit && distance<.095f && Quaternion.Angle(part.transform.rotation,mount.rotation)<35f)
            {
                spare.Dock(mount,Vector3.zero,Quaternion.identity);
                shop.Player.Pulse(mount,.28f,.05f);
                step=Step.Lower;
            }
            else DockOnCart(spare,0);
            Refresh();
        }

        void DockOnCart(WorkshopGrab blade,float x)
        {
            var slot=Vector3.right*x;
            var rotation=Quaternion.Euler(0,90,0);
            blade.Dock(tray,slot,rotation);
            float clearance=cartCounter.bounds.max.y-blade.GetComponentInChildren<MeshRenderer>().bounds.min.y;
            blade.Dock(tray,slot+Vector3.up*clearance,rotation);
        }

        IEnumerator Sweep()
        {
            for(float t=0;t<1f;)
            {
                if(Working)
                {
                    t=Mathf.Min(1,t+Time.deltaTime*.9f);
                    float swing=Mathf.Sin(t*Mathf.PI)*73f;
                    SetArm(SweepAxis,swing);
                    MoveCompanion(swing);
                    for(int i=0;i<streaks.Length;i++) if(t>.20f+i*.10f) streaks[i].enabled=false;
                }
                yield return null;
            }
            SetArm(SweepAxis,0);
            MoveCompanion(0);
            step=Step.Done;
            Refresh();
        }
        void MoveCompanion(float angle)
        {
            car.Pose("WiperCompanionArm",OtherSpindle,OtherAxis,angle,Vector3.zero);
            car.Pose("WiperCompanionBlade",OtherSpindle,OtherAxis,angle,Vector3.zero);
        }
        void Refresh()
        {
            key.SetActive(step==Step.Lift || step==Step.Clip || step==Step.Lower || step==Step.Test);
            key.transform.position=mount.position+car.Frame.right*.038f+Vector3.up*.032f;
        }
        void OnDestroy() { if(tray) Destroy(tray.gameObject); }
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

