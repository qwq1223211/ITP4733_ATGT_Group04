using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRepair
{
    /// <summary>Two physical keys on the cart keep optional navigation and help within reach.</summary>
    [Serializable]
    internal sealed class WorkshopDock
    {
        WorkshopShift shift;
        Transform root;
        Transform benchOptics;
        GameObject goalCard, goalBar;
        TextMeshPro goalText;
        Transform[] icons=new Transform[2];
        TextMeshPro[] legends=new TextMeshPro[2];
        GameObject[] keys=new GameObject[2], lamps=new GameObject[3];
        [NonSerialized] Action[] presses;
        WorkshopPushButton lensButton;
        Camera stationsCamera;
        readonly List<TMP_SubMesh> stationsSubMeshes=new List<TMP_SubMesh>(1);
        string[] glyphs=new string[2];
        static readonly Color Iron=WorkshopMenuStyle.Charcoal, Paper=WorkshopMenuStyle.Paper, Gold=WorkshopMenuStyle.Amber;
        public WorkshopDock(WorkshopShift owner)
        {
            shift=owner;
            benchOptics=WorkshopProps.Node(owner.Bench,"Bench inspection control",new Vector3(.02f,-.043f,-.446f)).transform;
            benchOptics.localRotation=Quaternion.Euler(32f,0,0);
            var lensKey=WorkshopProps.Box(benchOptics,"Inspect workpiece",Vector3.zero,new Vector3(.134f,.062f,.023f),Iron);
            lensButton=WorkshopProps.Button(lensKey,null);
            var eye=WorkshopProps.Node(benchOptics,"Inspection lens symbol",new Vector3(-.033f,0,-.013f)).transform;
            foreach(int sign in new[]{-1,1})
            {
                var middle=new Vector2(0,sign*.010f);
                Bar(eye,new Vector2(-.018f,0),middle,Paper);
                Bar(eye,middle,new Vector2(.018f,0),Paper);
            }
            Solid(eye,"Pupil",new Vector3(0,0,-.001f),new Vector3(.007f,.007f,.004f),Paper);
            WorkshopProps.Label(benchOptics,"Inspect",new Vector3(.022f,0,-.014f),.016f);
            benchOptics.gameObject.SetActive(false);
            root=WorkshopProps.Node(owner.transform,"Service cart controls",Vector3.zero).transform;
            Solid(root,"Switch housing",new Vector3(0,0,.015f),new Vector3(.285f,.127f,.030f),Iron);
            Solid(root,"Hinged foot",new Vector3(0,-.074f,.040f),new Vector3(.16f,.026f,.068f),Iron);
            goalCard=Solid(root,"Live goal card",new Vector3(0,.104f,.015f),new Vector3(.38f,.064f,.020f),WorkshopMenuStyle.Inset);
            goalBar=Solid(root,"Live goal accent",new Vector3(0,.134f,.004f),new Vector3(.38f,.006f,.004f),WorkshopMenuStyle.TealAccent);
            goalText=WorkshopProps.Label(root,"",new Vector3(0,.101f,-.004f),.013f);
            goalText.rectTransform.sizeDelta=new Vector2(.35f/goalText.transform.localScale.x,.052f/goalText.transform.localScale.y);
            goalText.alignment=TextAlignmentOptions.Center;
            goalText.enableWordWrapping=true;
            goalText.overflowMode=TextOverflowModes.Truncate;
            goalText.color=Paper;
            WorkshopLocale.Apply(goalText);
            for(int i=0;i<3;i++) lamps[i]=Solid(root,"Completed vehicle "+(i+1),new Vector3(-.026f+i*.026f,.052f,-.003f),new Vector3(.017f,.004f,.003f),Iron);
            for(int i=0;i<2;i++)
            {
                float x=(i==0?-.067f:.067f);
                var key=WorkshopProps.Box(root,"Control",new Vector3(x,-.005f,-.005f),new Vector3(.124f,.082f,.014f),WorkshopMenuStyle.Rim);
                keys[i]=key;
                WorkshopProps.Button(key,null);
                icons[i]=WorkshopProps.Node(root,"Control symbol",new Vector3(x,.008f,-.018f)).transform;
                legends[i]=WorkshopProps.Label(root,"",new Vector3(x,-.029f,-.018f),.012f);
            }
            BindControls();
        }
        public void BindControls()
        {
            presses=new Action[keys.Length];
            lensButton.Pressed=()=>shift.Open(WorkshopShift.Page.Inspect);
            for(int i=0;i<keys.Length;i++)
            {
                int index=i;
                keys[i].GetComponent<WorkshopPushButton>().Pressed=()=>presses[index]?.Invoke();
            }
        }
        static GameObject Solid(Transform parent,string name,Vector3 p,Vector3 size,Color c)
        {
            var go=WorkshopProps.Box(parent,name,p,size,c);
            var collider=go.GetComponent<Collider>();
            collider.enabled=false; UnityEngine.Object.Destroy(collider);
            return go;
        }
        static void Bar(Transform p,Vector2 a,Vector2 b,Color c)
        {
            Vector2 d=b-a;
            var bar=Solid(p,"Mark",(a+b)*.5f,new Vector3(d.magnitude,.004f,.003f),c);
            bar.transform.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg);
        }
        void Set(int i,string name,string icon,Action action,string caption=null)
        {
            presses[i]=action; keys[i].name=name;
            string zh=name switch
            {
                "Returning sedan"=>"返修轿车", "Next vehicle"=>"下一辆车", "Vehicles"=>"车辆",
                "Tool shop"=>"工具商店", "Work orders"=>"工单中心", "Accept work order"=>"签收工单",
                "Hand over"=>"交车", "Return to car"=>"回到车旁", "Other fender"=>"车身另一侧",
                "To bench"=>"工作台", "To cabin"=>"车厢", "To lift"=>"升降机", "To car"=>"车旁",
                "To wheel"=>"后轮", "Show me"=>"显示下一步", "Stations"=>"工位", _=>name
            };
            var legend=legends[i];
            bool hasChineseFont=WorkshopLocale.ChineseFont && legend.font==WorkshopLocale.ChineseFont;
            if (!hasChineseFont) WorkshopLocale.Apply(legend);
            // Draw the fully Chinese service captions with the same CJK face used by the fallback.
            if (caption!=null && WorkshopLocale.Chinese && WorkshopLocale.ChineseFont)
                legend.font=WorkshopLocale.ChineseFont;
            else if (hasChineseFont)
                legend.font=TMP_Settings.defaultFontAsset;
            legend.text=caption ?? WorkshopLocale.Tr(name,zh);
            if(glyphs[i]==icon) return;
            glyphs[i]=icon;
            var at=icons[i];
            for(int n=at.childCount-1;n>=0;n--) { var old=at.GetChild(n).gameObject; old.SetActive(false); UnityEngine.Object.Destroy(old); }
            Color c=i==0?Gold:Paper;
            if(icon=="confirm") { Bar(at,new Vector2(-.019f,0),new Vector2(-.004f,-.010f),Paper); Bar(at,new Vector2(-.004f,-.010f),new Vector2(.021f,.014f),Paper); }
            else if(icon=="route") { Bar(at,new Vector2(-.024f,0),new Vector2(.021f,0),c); Bar(at,new Vector2(.006f,.013f),new Vector2(.023f,0),c); Bar(at,new Vector2(.006f,-.013f),new Vector2(.023f,0),c); }
            else if(icon=="show") { Bar(at,new Vector2(-.008f,.014f),new Vector2(.016f,0),c); Bar(at,new Vector2(.016f,0),new Vector2(-.008f,-.014f),c); Bar(at,new Vector2(-.008f,-.014f),new Vector2(-.008f,.014f),c); }
            else for(int n=-1;n<=1;n++) Solid(at,"Dot",new Vector3(n*.014f,0,0),new Vector3(.006f,.006f,.003f),c);
        }
        void UpdateStationsRenderGuard(bool active)
        {
            if (!active)
            {
                StopStationsRenderGuard();
                return;
            }
            if (stationsCamera) return;
            StopStationsRenderGuard();
            var head=shift.Player.Head;
            if (!head || !head.TryGetComponent(out stationsCamera)) return;
            var legend=legends[1];
            legend.OnPreRenderText+=CacheStationsSubMeshes;
            CacheStationsSubMeshes(legend.textInfo);
            RenderPipelineManager.beginCameraRendering+=ShowStationsSubMeshes;
        }

        void CacheStationsSubMeshes(TMP_TextInfo text)
        {
            stationsSubMeshes.Clear();
            if (text.materialCount>1)
                legends[1].GetComponentsInChildren(true,stationsSubMeshes);
        }

        void ShowStationsSubMeshes(ScriptableRenderContext context,Camera camera)
        {
            if (camera!=stationsCamera) return;
            // TMP hides fallback renderers when the empty parent mesh becomes invisible.
            foreach (var subMesh in stationsSubMeshes)
            {
                if (!subMesh || !subMesh.isActiveAndEnabled || subMesh.fontAsset!=WorkshopLocale.ChineseFont) continue;
                var renderer=subMesh.renderer;
                if (renderer && !renderer.enabled) renderer.enabled=true;
            }
        }

        internal void StopStationsRenderGuard()
        {
            if (stationsSubMeshes.Count==0 && ReferenceEquals(stationsCamera,null)) return;
            RenderPipelineManager.beginCameraRendering-=ShowStationsSubMeshes;
            if (legends[1]) legends[1].OnPreRenderText-=CacheStationsSubMeshes;
            stationsSubMeshes.Clear();
            stationsCamera=null;
        }

        public void Refresh(bool visible)
        {
            root.gameObject.SetActive(visible);
            UpdateStationsRenderGuard(visible && shift.View==WorkshopShift.Page.Work && WorkshopLocale.Chinese &&
                shift.ActiveJob is CoverJob cover && cover.AtReturningEntrance);
            benchOptics.gameObject.SetActive(visible && shift.Station==ServiceStation.Bench && shift.ActiveJob &&
                shift.ActiveJob.ShowBenchInspection && shift.ActiveJob.InspectTarget);
            if(!visible) return;
            RefreshGoalBanner();
            keys[0].SetActive(shift.View==WorkshopShift.Page.Receipt || !(shift.ActiveJob is FirstSedanJob) || shift.Run.Verified);
            for(int i=0;i<3;i++) lamps[i].GetComponent<Renderer>().sharedMaterial=WorkshopProps.Finish(shift.Run.HasDelivered(i)?WorkshopMenuStyle.SuccessGreen:Iron);
            if(shift.View==WorkshopShift.Page.Receipt)
            {
                if(shift.Run.ShiftComplete) Set(0,"Tool shop","more",()=>shift.Open(WorkshopShift.Page.Shop));
                else Set(0,"Next vehicle","route",()=>shift.BeginJob(shift.Run.NextRecommendedJob,shift.Run.NextRecommendedJob==0));
                Set(1,"Work orders","more",()=>shift.Open(WorkshopShift.Page.Intake));
            }
            else
            {
                if(shift.Run.Verified) Set(0,"Hand over","confirm",shift.HandOver);
                else if(shift.ActiveJob && shift.ActiveJob.TryLesson(out var lesson) && lesson.CartReady)
                    Set(0,"Return to car","route",()=>shift.GoTo(ServiceStation.Hood));
                else if(shift.ActiveJob && shift.ActiveJob.SuggestOtherFender)
                    Set(0,"Other fender","route",shift.OtherFender);
                else if(shift.ActiveJob && shift.ActiveJob.SuggestedStation.HasValue)
                {
                    var next=shift.ActiveJob.SuggestedStation.Value;
                    string label=next==ServiceStation.Bench?"To bench":next==ServiceStation.Cabin?"To cabin":next==ServiceStation.Lift?"To lift":next==ServiceStation.Hood?"To car":"To wheel";
                    Set(0,label,"route",()=>shift.GoTo(next));
                }
                else if(shift.ActiveJob is FirstSedanJob) Set(0,"", "more", null);
                else Set(0,"Show me","show",shift.ShowHint,(shift.ActiveJob as CoverJob)?.ValveCoverPrompt);
                Set(1,"Stations","more",()=>shift.Open(WorkshopShift.Page.Stations));
            }
        }
        public void RefreshGoalBanner()
        {
            if(!goalCard || !goalText) return;
            bool show=shift && shift.ActiveJob && shift.View==WorkshopShift.Page.Work;
            goalCard.SetActive(show);
            goalBar.SetActive(show);
            goalText.gameObject.SetActive(show);
            if(!show) return;
            bool ready=shift.Run.Verified;
            goalBar.GetComponent<Renderer>().sharedMaterial=WorkshopProps.Finish(ready ? WorkshopMenuStyle.SuccessGreen : WorkshopMenuStyle.TealAccent);
            goalText.color=ready ? WorkshopMenuStyle.SuccessGreen : Paper;
            string summary=shift.ActiveJob is FirstSedanJob first
                ? first.NextGoalSummary()
                : shift.ActiveJob is CabinJob cabin
                    ? cabin.NextGoalSummary()
                    : shift.ActiveJob is WheelJob wheel
                        ? wheel.NextGoalSummary()
                        : ready
                            ? WorkshopLocale.Tr("✓ ALL DONE — Press HAND OVER below","✓ 全部完成 — 点击下方「交车」结账")
                            : WorkshopMenuText.Display(shift.Objective);
            if(goalText.text!=summary) goalText.text=summary;
        }

        public void Park(Vector3 floor,Vector3 forward)
        {
            var head=shift.Player.Head;
            // Mount cleanly above the back-left corner of the rolling cart (y = 1.24m, +38cm above tabletop)
            // so the goal card & dock buttons NEVER clip or block Car #1's wiper tray or any cart stock slot!
            Vector3 world=shift.Station==ServiceStation.Desk ? floor+forward*.59f+Vector3.up*1.06f :
                shift.Cart.TransformPoint(new Vector3(-.30f,1.24f,.56f));
            var eye=head ? new Vector3(floor.x,Mathf.Clamp(head.position.y,1.05f,1.85f),floor.z) : floor+Vector3.up*1.5f;
            var face=world-eye;
            if(face.sqrMagnitude<.001f) face=forward;
            root.SetPositionAndRotation(world,Quaternion.LookRotation(face,Vector3.up));
        }
        public Transform PrimaryKey => keys[0].transform;
        public bool Owns(Transform item) => item && item.IsChildOf(root);
    }
}
