using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Management;

namespace CarRepair.Editor
{
    [InitializeOnLoad]
    public static class FirstSedanChecks
    {
        const string Key = "CarRepair.FirstSedanCheck";
        static double deadline;
        static bool driving;
        static int errors;
        static FirstSedanChecks() { EditorApplication.update += Tick; }
        public static void Capture() { SessionState.SetBool(Key+".capture",true); Run(); }
        public static void Run()
        {
            EditorSceneManager.OpenScene(WorkshopShiftBuild.ScenePath);
            if (XRGeneralSettings.Instance) XRGeneralSettings.Instance.InitManagerOnStart = false;
            Application.runInBackground = true;
            SessionState.SetBool(Key,true);
            EditorApplication.EnterPlaymode();
        }
        static void Tick()
        {
            if (!SessionState.GetBool(Key,false) || !EditorApplication.isPlaying || Time.frameCount<35) return;
            if(driving) { if(EditorApplication.timeSinceStartup>deadline) Finish("First sedan exercise timed out."); return; }
            driving=true;
            deadline=EditorApplication.timeSinceStartup+220;
            Application.logMessageReceived+=OnLog;
            try
            {
                var shop=UnityEngine.Object.FindObjectOfType<WorkshopShift>();
                if(!shop.AtDeskIntake)
                    throw new Exception("Opening must land at the service desk computer intake page.");
                shop.StartCoroutine(Drive(BeginAndExercise(shop)));
            }
            catch(Exception e) { Finish(e.ToString()); }
        }
        static IEnumerator BeginAndExercise(WorkshopShift shop)
        {
            var deskHead=shop.Player.Head;
            WorkshopShiftSceneAudit.Render("desk-intake.png",deskHead.position,deskHead.position+deskHead.forward,72);
            shop.AcceptSelectedJob();
            yield return new WaitForSeconds(.55f);
            var parts=shop.Sedan.GetComponentsInChildren<Renderer>(true);
            var geometry=parts.Where(r=>r.name!="Road film").Select(r=>r.name+" "+r.enabled+"/"+r.gameObject.activeInHierarchy+" "+r.GetType().Name+" "+r.bounds+" "+string.Join("|",r.sharedMaterials.Select(m=>m?m.name:"-")));
            File.WriteAllLines(Path.Combine(Environment.GetEnvironmentVariable("WORKSHOP_EVIDENCE"),"geometry.txt"),geometry);
            if(shop.ActiveJob==null || shop.ActiveJob.GetType().Name!="FirstSedanJob") throw new Exception("Accepting ticket 1 must open the wash-first sedan.");
            AshfordWorkshopChecks.CheckAssembly(shop);
            var head=shop.Player.Head;
            WorkshopShiftSceneAudit.Render("arrival.png",head.position,head.position+head.forward,76);
            WorkshopShiftSceneAudit.Render("muddy-sedan.png",shop.Bay.position+new Vector3(3.4f,2.2f,-4.3f),shop.Bay.position+Vector3.up*.75f,55);
            WorkshopShiftSceneAudit.Render("mud-rear.png",shop.Bay.position+new Vector3(-3.6f,2.1f,4.5f),shop.Bay.position+Vector3.up*.72f,52);
            WorkshopShiftSceneAudit.Render("mud-door.png",shop.Bay.position+new Vector3(2.1f,1.35f,-.86f),shop.Bay.position+new Vector3(.75f,.75f,-.12f),66);
            if(SessionState.GetBool(Key+".capture",false)) yield break;
            yield return Exercise(shop);
        }
        static void OnLog(string message,string trace,LogType type)
        { if(type==LogType.Error || type==LogType.Exception || type==LogType.Assert) errors++; }
        static void Finish(string reason)
        {
            SessionState.SetBool(Key,false);
            SessionState.SetBool(Key+".capture",false);
            Application.logMessageReceived-=OnLog;
            if(reason!=null) Debug.LogError(reason);
            else Debug.Log("First sedan checks finished; scene errors: "+errors);
            EditorApplication.Exit(reason==null && errors==0 ? 0 : 1);
        }
        static IEnumerator Drive(IEnumerator suite)
        {
            var stack=new Stack<IEnumerator>();
            stack.Push(suite);
            while(stack.Count>0)
            {
                var current=stack.Peek();
                bool more;
                try { more=current.MoveNext(); }
                catch(Exception e) { Finish(e.ToString()); yield break; }
                if(!more) { (current as IDisposable)?.Dispose(); stack.Pop(); }
                else if(current.Current is IEnumerator child) stack.Push(child);
                else yield return current.Current;
            }
            Finish(null);
        }

        internal static Transform Find(Transform root,string name) => root.GetComponentsInChildren<Transform>(true).First(t=>t.name==name);

        public static IEnumerator Exercise(WorkshopShift shop)
        {
            var job=(FirstSedanJob)shop.ActiveJob;
            AshfordWorkshopChecks.CheckAssembly(shop);
            yield return AshfordWorkshopChecks.DesktopWindow(shop,"Wash arrival");
            var hood=job.HoodTarget;
            if(!hood.gameObject.activeInHierarchy || job.HoodOpen || job.Wash.Clean) throw new Exception("The hood must start closed with its front edge ready to lift on dirty arrival.");
            if(!job.Wiper.isActiveAndEnabled || !job.Engine.Point("Right energized reflector").GetComponent<Renderer>().enabled ||
               job.Engine.Point("Left energized reflector").GetComponent<Renderer>().enabled)
                throw new Exception("Arrival must show the lamp fault and allow independent wiper service.");
            yield return FirstSedanPlayerChecks.Exterior(shop);
            yield return FirstSedanPlayerChecks.DoorBeforeWash(shop);
            var original=shop.Player.Head.position;
            var heading=Vector3.ProjectOnPlane(shop.Player.Head.forward,Vector3.up);
            shop.Player.Travel(hood.position-hood.forward*.46f-Vector3.up*hood.position.y,hood.forward);
            yield return new WaitForSeconds(.45f);
            yield return FirstSedanPlayerChecks.OpenHoodAtCar(shop,closeAfter:true,useLeftHand:true);
            if(job.Wash.Clean || job.HoodOpen || !hood.gameObject.activeInHierarchy)
                throw new Exception("The dirty car must allow the hood to reopen after an independent open and close cycle.");
            shop.Player.Travel(new Vector3(original.x,0,original.z),heading);
            yield return new WaitForSeconds(.45f);
            yield return SedanWashExercise.Run(shop);
            if(job.HoodOpen) throw new Exception("Rinsing opened the hood.");
            AshfordWorkshopChecks.StereoPairChecks(shop,false);
            yield return AshfordWorkshopChecks.DesktopWindow(shop,"Rinsed and closed");
            var head=shop.Player.Head;
            shop.Player.Travel(hood.position-hood.forward*.46f-Vector3.up*hood.position.y,hood.forward);
            yield return new WaitForSeconds(.45f);
            WorkshopShiftSceneAudit.Render("hood-catch.png",head.position,hood.position,62);
            yield return FirstSedanPlayerChecks.OpenHoodAtCar(shop);
            // Set an exterior front-quarter stance for the controller exercise.
            var seat=job.Engine.Point("Airbox seat");
            var floor=seat.position+Vector3.right*.22f+Vector3.back*1.20f;
            floor.y=0;
            shop.Player.Travel(floor,Vector3.ProjectOnPlane(seat.position-floor,Vector3.up));
            yield return new WaitForSeconds(.45f);
            WorkshopShiftSceneAudit.Render("engine-service.png",head.position,seat.position,68);
            AshfordWorkshopChecks.StereoPairChecks(shop,true);
            yield return AshfordWorkshopChecks.DesktopWindow(shop,"Supported hood during repair");
            yield return SedanEngineExercise.Run(shop);
            if(!job.Engine.Complete || job.Wiper.Complete) throw new Exception("Independent repairs not tracked.");
            yield return new WaitForSeconds(.45f);
            if(!shop.Sedan.gameObject.activeSelf) throw new Exception("Vehicle exterior missing during wiper service.");
            yield return SedanWiperExercise.Run(shop);
            yield return null;
            if(shop.TravelKey.name!="Hand over") throw new Exception("Completing the sedan must expose delivery.");
            var note=shop.Cart.Find("Handwritten service note");
            if(!note.GetComponentsInChildren<TMPro.TextMeshPro>().Any(t=>t.text==WorkshopLocale.Tr("READY FOR HANDOVER","维修完成，可交车")))
                throw new Exception("Completed physical note must make handover discoverable.");
            var checks=note.GetComponentsInChildren<LineRenderer>().Where(line=>line.name=="Completed check").ToArray();
            if(checks.Length!=5 || checks.Any(line=>!line.enabled)) throw new Exception("Five work order rows must be checked on the cart.");
            WorkshopShiftSceneAudit.Render("cart-note-complete.png",note.position+Vector3.up*.55f-shop.Cart.forward*.25f,note.position,50);
            WorkshopShiftSceneAudit.Render("wiper-complete.png",job.Wiper.transform.position+new Vector3(-1.55f,1.8f,-.55f),FirstSedanChecks.Find(job.Wiper.transform,"Blade clip").position,54);
            Debug.Log("First sedan: wash, release catch, lift hood, walk around, three engine repairs and exterior wiper passed.");
        }
    }
}
