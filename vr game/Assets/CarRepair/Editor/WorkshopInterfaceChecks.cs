using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Management;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using TMPro;
using Object = UnityEngine.Object;

namespace CarRepair.Editor
{
    [InitializeOnLoad]
    public static class WorkshopInterfaceChecks
    {
        const string RunKey = "CarRepair.WorkshopInterfaceChecks";
        static bool running;
        static int errors;
        static double deadline;
        static bool oldLanguage;
        static string Output => Environment.GetEnvironmentVariable("WORKSHOP_EVIDENCE") ??
            Path.GetFullPath("Temp/WorkshopInterface");
        static bool Baseline => Environment.GetEnvironmentVariable("WORKSHOP_UI_BASELINE") == "1";

        static bool Carbon => Environment.GetEnvironmentVariable("WORKSHOP_UI_FINAL") == "1";
        static bool MenuOnly => Environment.GetEnvironmentVariable("WORKSHOP_UI_MENU_ONLY") == "1";
        static bool PolishEvidence => Environment.GetEnvironmentVariable("WORKSHOP_UI_POLISH") == "1" || Carbon;
        static bool ProbeArrival => Environment.GetEnvironmentVariable("WORKSHOP_UI_PROBE") == "1";

        static WorkshopInterfaceChecks()
        {
            EditorApplication.update+=Update;
            Application.logMessageReceived+=OnLog;
        }

        public static void Run()
        {
            Directory.CreateDirectory(Output);
            File.WriteAllText(Path.Combine(Output,"playmode.txt"),"Unity desktop Play Mode, simulated input. 1200 x 800 capture.\n");
            Record("Unity "+Application.unityVersion+" | "+SystemInfo.graphicsDeviceName+" | "+SystemInfo.graphicsDeviceType);
            EditorSceneManager.OpenScene(WorkshopMainMenu.ScenePath);
            if(XRGeneralSettings.Instance) XRGeneralSettings.Instance.InitManagerOnStart = false;
            Application.runInBackground = true;
            SessionState.SetBool(RunKey,true);
            EditorApplication.EnterPlaymode();
        }

        static void Update()
        {
            if(!SessionState.GetBool(RunKey,false) || !EditorApplication.isPlaying) return;
            if(running)
            {
                if(EditorApplication.timeSinceStartup > deadline) Finish("Play Mode timed out");
                return;
            }
            var menu = Object.FindObjectOfType<WorkshopMainMenu>();
            if(!menu || Time.frameCount < 12) return;
            oldLanguage = WorkshopLocale.Chinese;
            running = true;
            deadline = EditorApplication.timeSinceStartup + 240;
            var runner = new GameObject("Workshop interface regression").AddComponent<WorkshopInterfaceRunner>();
            Object.DontDestroyOnLoad(runner.gameObject);
            runner.StartCoroutine(Drive(Exercise(menu)));
        }

        static void Record(string value) => File.AppendAllText(Path.Combine(Output,"playmode.txt"),value+"\n");
        static void OnLog(string message,string trace,LogType type)
        {
            if(!EditorApplication.isPlaying || !SessionState.GetBool(RunKey,false)) return;
            if(type==LogType.Error || type==LogType.Exception || type==LogType.Assert)
            {
                errors++;
                Record(type+" "+message+"\n"+trace);
            }
            else if(message.Contains("passed") || message.Contains("PASSED")) Record(message);
        }

        static void Finish(string issue)
        {
            SessionState.SetBool(RunKey,false);
            Application.logMessageReceived -= OnLog;
            WorkshopLocale.SetChinese(oldLanguage);
            if(issue!=null) Record(issue);
            Record("Play Mode errors/exceptions/asserts: "+errors);
            EditorApplication.Exit(issue==null && errors==0 ? 0 : 1);
        }

        static IEnumerator Drive(IEnumerator suite)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(suite);
            while(stack.Count != 0)
            {
                var step = stack.Peek();
                bool more;
                try { more = step.MoveNext(); }
                catch(Exception issue) { Finish(issue.ToString()); yield break; }
                if(!more) { (step as IDisposable)?.Dispose(); stack.Pop(); }
                else if(step.Current is IEnumerator child) stack.Push(child);
                else yield return step.Current;
            }
            Finish(null);
        }

        static void Require(bool value,string issue)
        {
            if(!value) throw new InvalidOperationException(issue);
        }

        static Transform Key(string name) => Object.FindObjectsOfType<WorkshopPushButton>()
            .First(b=>b.name==name && b.gameObject.layer==30).transform;

        static IEnumerator Frames(int count=8)
        {
            for(int i=0;i<count;i++) yield return null;
        }

        static void Capture(string name,Camera eye)
        {
            var t=eye.transform;
            Record($"{name}: eye {t.position.ToString("F4")}, rotation {t.eulerAngles.ToString("F4")}, vertical FOV {eye.fieldOfView:F1}");
            if(Baseline)
            {
                WorkshopShiftSceneAudit.Render(name+".png",t.position,t.position+t.forward,eye.fieldOfView,
                    eye.cullingMask==WorkshopMenuStyle.Mask);
                return;
            }
            var prior=RenderTexture.active;
            var target=RenderTexture.GetTemporary(1200,800,24);
            var pixels=new Texture2D(1200,800,TextureFormat.RGB24,false);
            try
            {
                RenderPipeline.SubmitRenderRequest(eye,new RenderPipeline.StandardRequest {destination=target});
                RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,1200,800),0,0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(Output,name+".png"),pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=prior;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
            }
        }

        internal static IEnumerator Profile(Camera eye,string label)
        {
            var prior=eye.targetTexture;
            var target=RenderTexture.GetTemporary(1200,800,24);
            using(var counter=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count"))
            {
                eye.targetTexture=target;
                var samples=new List<long>();
                int rendered=0;
                void OnRendered(ScriptableRenderContext _,Camera camera)
                {
                    if(camera==eye) rendered++;
                }
                RenderPipelineManager.endCameraRendering+=OnRendered;
                try
                {
                    yield return Frames();
                    rendered=0;
                    for(int i=0;i<16;i++)
                    {
                        yield return null;
                        if(counter.Valid && counter.LastValue>0) samples.Add(counter.LastValue);
                    }
                    Record(samples.Count==0 || rendered<15 ? label+" draw calls unavailable" :
                        $"{label} draw calls: {samples.Min()}–{samples.Max()} ({samples.Count} frame samples, {rendered} eye renders)");
                }
                finally
                {
                    RenderPipelineManager.endCameraRendering-=OnRendered;
                    eye.targetTexture=prior;
                    RenderTexture.ReleaseTemporary(target);
                }
            }
        }

        static void Hmd(XRSimulatedHMD hmd,float height,float x=0)
        {
            var p=new Vector3(x,height,0);
            InputSystem.QueueStateEvent(hmd,new XRSimulatedHMDState {
                isTracked=true,trackingState=3,centerEyePosition=p,centerEyeRotation=Quaternion.identity,
                devicePosition=p,deviceRotation=Quaternion.identity
            });
        }

        static IEnumerator Point(XRSimulatedController device,Transform space,Vector3 origin,Vector3 direction,bool fire=false,bool menu=false,bool grip=false,bool fingerOffset=true)
        {
            bool left=device.usages.Contains(CommonUsages.LeftHand);
            var q=Quaternion.LookRotation(direction);
            var wrist=space && fingerOffset ? origin-q*new Vector3(left?.026f:-.026f,-.012f,.111f) : origin;
            for(int i=0;i<7;i++)
            {
                InputSystem.QueueStateEvent(device,new XRSimulatedControllerState {
                    isTracked=true, trackingState=3,
                    devicePosition=space ? space.InverseTransformPoint(wrist) : wrist,
                    deviceRotation=space ? Quaternion.Inverse(space.rotation)*q : q,
                    trigger=fire?1:0,grip=grip?1:0,
                    buttons=(ushort)((fire?1<<(int)ControllerButton.TriggerButton:0) |
                        (menu?1<<(int)ControllerButton.MenuButton:0) | (grip?1<<(int)ControllerButton.GripButton:0))
                });
                yield return null;
            }
        }

        static Vector3 HandOrigin(Camera eye,bool left) => eye.transform.position+
            eye.transform.forward*.16f+eye.transform.right*(left?-.18f:.18f)-Vector3.up*.23f;

        static IEnumerator Click(XRSimulatedController device,Camera eye,string key,Transform space=null)
        {
            var from=HandOrigin(eye,device.usages.Contains(CommonUsages.LeftHand));
            var direction=Key(key).position-from;
            bool menuCamera=eye.GetComponent<WorkshopMainMenu>();
            var trackingSpace=menuCamera ? eye.transform.parent : space;
            yield return Point(device,trackingSpace,from,direction,fingerOffset:!menuCamera);
            yield return Point(device,trackingSpace,from,direction,true,fingerOffset:!menuCamera);
        }

        static IEnumerator Exercise(WorkshopMainMenu menu)
        {
            var eye=menu.GetComponent<Camera>();
            var hmd=InputSystem.AddDevice<XRSimulatedHMD>();
            var left=InputSystem.AddDevice<XRSimulatedController>();
            var right=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(right,CommonUsages.RightHand);
            WorkshopLocale.SetChinese(false);
            Hmd(hmd,1.70f);
            yield return new WaitForSecondsRealtime(.55f);
            eye.aspect=1.5f;
            if(!Baseline)
            {
                float deadline=Time.realtimeSinceStartup+15f;
                while(!eye.transform.parent && Time.realtimeSinceStartup<deadline) yield return null;
                Require(eye.transform.parent,"The real workshop preview did not load.");
                Require(!Object.FindObjectOfType<WorkshopShift>(),"The live workshop started behind the menu.");
            }
            yield return Frames();
            CheckMenuFraming(eye);
            CheckMainChineseOption();
            Capture("01-main-en-standing",eye);
            if(Carbon) yield return Profile(eye,"Main menu standing");
            yield return Click(left,eye,"Chinese");
            Require(WorkshopLocale.Chinese,"Main menu did not accept the left-hand Chinese selection.");
            if(Carbon)
            {
                CheckMainChineseOption();
                Capture("01b-main-zh-standing",eye);
            }
            Hmd(hmd,1.18f);
            yield return new WaitForSecondsRealtime(.85f);
            CheckMenuFraming(eye);
            CheckMainChineseOption();
            Capture("02-main-zh-seated",eye);
            yield return Click(right,eye,"English");
            Require(!WorkshopLocale.Chinese,"Main menu did not accept the right-hand English selection.");
            if(Carbon)
            {
                Capture("02b-main-en-seated",eye);
                yield return Profile(eye,"Main menu seated");
                yield return MenuParallax(eye,hmd);
            }
            // The historic desktop workload starts the game with no tracked HMD.
            // The menu retains the tested seated pose for the final ray click.
            InputSystem.RemoveDevice(hmd);
            yield return Click(left,eye,"Start shift");
            InputSystem.RemoveDevice(left);
            InputSystem.RemoveDevice(right);
            yield return new WaitForSecondsRealtime(1.1f);
            var shop=Object.FindObjectOfType<WorkshopShift>();
            Require(shop && !shop.Paused && shop.gameObject.scene.path==WorkshopMainMenu.WorkshopPath,
                "Start did not enter the normal unpaused workshop scene.");
            if(MenuOnly) yield break;
            Require(shop.AtDeskIntake,
                "Entering workshop did not open the service desk computer intake page.");
            eye=shop.Player.Head.GetComponent<Camera>();
            eye.aspect=1.5f;
            Capture("04-desk-intake",eye);
            shop.AcceptSelectedJob();
            yield return new WaitForSecondsRealtime(.6f);
            var job=(FirstSedanJob)shop.ActiveJob;
            if(ProbeArrival)
            {
                yield return WorkshopArrivalProfile.Run(shop,eye);
                yield break;
            }
            if(!Baseline)
            {
                Require(!job.GetComponentsInChildren<TextMeshPro>().Any(t=>t.name=="Service action"),
                    "A contextual tag obscured the initial fault.");
                Capture("05a-entry-actual",eye);
                var actual=eye.transform.rotation;
                eye.transform.rotation=Quaternion.identity;
                Capture("05-entry-level",eye);
                eye.transform.rotation=actual;
                Record("05-entry-level uses the original straight-ahead yaw for the matched pair.");
            }
            else Capture("05-entry-level",eye);
            Cart("07-ticket-open",shop);
            yield return Profile(eye,Baseline?"Arrival":"Arrival (actual entry yaw)");
            if(!Baseline)
            {
                var pose=eye.transform.localRotation;
                eye.transform.rotation=Quaternion.identity;
                yield return Profile(eye,"Arrival (matched original yaw)");
                eye.transform.localRotation=pose;
                shop.ShowHint();
                yield return new WaitForSecondsRealtime(.45f);
                Require(job.GetComponentsInChildren<TextMeshPro>().Any(t=>t.name=="Service action" && t.text.Contains("front edge")),
                    "Requesting help at the closed hood did not guide the player to lift the hood.");
                Capture("11-requested-hood-cue",eye);
            }

            shop.GoTo(ServiceStation.Desk);
            yield return new WaitForSecondsRealtime(.6f);
            yield return Pause(shop,eye,job,false);
            var hoodTarget=job.HoodTarget;
            shop.Player.Travel(hoodTarget.position-hoodTarget.forward*.46f-Vector3.up*hoodTarget.position.y,hoodTarget.forward);
            yield return new WaitForSecondsRealtime(.55f);
            yield return FirstSedanPlayerChecks.OpenHoodAtCar(shop,verifyMovement:false);
            var bolt=job.Engine.Point("Lamp retaining screw") ?? job.Engine.Point("Headlamp socket");
            var work=job.Engine.Point("Airbox seat");
            var cut=work.position+Vector3.right*.18f+Vector3.back*.77f;
            cut.y=0;
            shop.Player.Travel(cut,Vector3.ProjectOnPlane(work.position-cut,Vector3.up));
            yield return new WaitForSecondsRealtime(.55f);
            yield return Pause(shop,eye,job,true);
            if(Carbon) Capture("04a-open-hood-unpaused",eye);
            yield return Profile(eye,"Open hood");
            if(!Baseline) yield return PauseLeaning(shop,eye,job);

            yield return SedanEngineExercise.RunHeadlampOnly(shop,true,ObserveLamp);
            Require(job.Engine.LampTested && !job.Wiper.Complete,"Lamp-only evidence requires independent work.");
            Cart("08-ticket-lamp-only",shop);

            UnityEngine.SceneManagement.SceneManager.LoadScene(WorkshopMainMenu.WorkshopPath);
            yield return new WaitForSecondsRealtime(.7f);
            shop=Object.FindObjectOfType<WorkshopShift>();
            job=(FirstSedanJob)shop.ActiveJob;
            yield return SedanWiperExercise.Run(shop);
            Require(job.Wiper.Complete && !job.Engine.LampTested && !job.HoodOpen,
                "Wiper-first route did not preserve the untouched lamp and closed hood.");
            Cart("09-ticket-wiper-only",shop);
            Record("Non-fixed order: wipers swept and verified with the hood closed and left headlamp still broken.");
            if(PolishEvidence) yield return WiperTicketProof(shop,job);
            if(!Baseline) yield return ConfirmReturn(shop);
            if(Carbon) yield return TrackedSeatedEntry();

            IEnumerator ObserveLamp(string stage)
            {
                if(stage.Contains("ratchet") || stage.Contains("seated") || stage=="loosening" ||
                    stage=="tightening" || (!Baseline && stage=="plug-returned"))
                {
                    var target=job.Engine.Point("Left bulb carrier seat") ?? bolt;
                    var at=target.position+Vector3.up*.50f+Vector3.back*.58f+Vector3.right*.17f;
                    string name=stage=="plug-seated" ? "10-lamp-complete" :
                        stage=="plug-returned" ? "13-plug-returned" : "06-contact-"+stage;
                    if(Baseline) WorkshopShiftSceneAudit.Render(name+".png",at,target.position,56);
                    else
                    {
                        var originalPosition=eye.transform.localPosition;
                        var originalRotation=eye.transform.localRotation;
                        float field=eye.fieldOfView;
                        eye.fieldOfView=56;
                        eye.transform.SetPositionAndRotation(at,Quaternion.LookRotation(target.position-at,Vector3.up));
                        yield return Frames(3);
                        if(stage=="loosening")
                        {
                            var cue=job.GetComponentsInChildren<TextMeshPro>().FirstOrDefault(t=>t.name=="Service action");
                            Require(cue && cue.text.Contains("swing",StringComparison.OrdinalIgnoreCase) && cue.textInfo.lineCount<=2,
                                "The seated ratchet must retain a readable short-swing cue.");
                        }
                        if(stage=="plug-seated" || stage=="plug-returned")
                        {
                            var cue=job.GetComponentsInChildren<TextMeshPro>().FirstOrDefault(t=>t.name=="Service action");
                            var expected=stage=="plug-seated" ? "Left lamp works." : "Plug returned.";
                            Require(cue && cue.text.StartsWith(expected,StringComparison.Ordinal),
                                "The headlamp cue did not reflect its latest action.");
                        }
                        Capture(name,eye);
                        eye.fieldOfView=field;
                        eye.transform.SetLocalPositionAndRotation(originalPosition,originalRotation);
                    }
                    Record($"{name}: eye {at.ToString("F4")}, target {target.position.ToString("F4")}, vertical FOV 56");
                }
                yield return null;
            }
        }

        static IEnumerator TrackedSeatedEntry()
        {
            var menu=Object.FindObjectOfType<WorkshopMainMenu>().GetComponent<Camera>();
            var hmd=InputSystem.AddDevice<XRSimulatedHMD>();
            var controller=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(controller,CommonUsages.RightHand);
            try
            {
                Hmd(hmd,1.18f);
                float deadline=Time.realtimeSinceStartup+8f;
                while(!menu.transform.parent && Time.realtimeSinceStartup<deadline) yield return null;
                yield return Frames();
                yield return Click(controller,menu,"Start shift");
                yield return new WaitForSecondsRealtime(1.05f);
                var shop=Object.FindObjectOfType<WorkshopShift>();
                Require(shop && shop.Station==ServiceStation.Desk && !shop.Paused,
                    "The tracked seated entry failed to open the desk computer.");
                shop.AcceptSelectedJob();
                yield return new WaitForSecondsRealtime(.6f);
                Require(shop.ActiveJob is FirstSedanJob && !shop.Paused,
                    "Accepting the first ticket from tracked seated entry failed to open a live ticket.");
                var eye=shop.Player.Head.GetComponent<Camera>();
                eye.aspect=1.5f;
                Require(Mathf.Abs(eye.transform.position.y-1.18f)<.02f,
                    "The seated eye height did not carry into the workshop.");
                Capture("22-entry-tracked-seated",eye);
                yield return Profile(eye,"Actual startup with seated tracking held");
            }
            finally
            {
                InputSystem.RemoveDevice(controller);
                InputSystem.RemoveDevice(hmd);
            }
        }

        static IEnumerator MenuParallax(Camera eye,XRSimulatedHMD hmd)
        {
            var car=Object.FindObjectOfType<AshfordServiceCar>();
            Require(car,"The sealed car is missing from the preview scene.");
            var front=car.GetComponentsInChildren<Renderer>().Single(r=>r.name=="FrontBumper");
            var windowSign=GameObject.Find("Bay board").transform;
            Hmd(hmd,1.70f,-.11f);
            yield return new WaitForSecondsRealtime(.65f);
            var left=eye.transform.position;
            float frontX=eye.WorldToViewportPoint(front.bounds.center).x;
            float farX=eye.WorldToViewportPoint(windowSign.position).x;
            Capture("18-main-parallax-left",eye);
            Hmd(hmd,1.70f,.11f);
            yield return Frames();
            var frontRight=eye.WorldToViewportPoint(front.bounds.center);
            var farRight=eye.WorldToViewportPoint(windowSign.position);
            Require(Vector3.Distance(left,eye.transform.position)>.20f &&
                frontRight.z>0 && farRight.z>frontRight.z &&
                Mathf.Abs((frontRight.x-frontX)-(farRight.x-farX))>.01f,
                "The near car and far wall did not move by different amounts in the real menu camera.");
            Capture("19-main-parallax-right",eye);
            Record($"Main menu parallax: {Vector3.Distance(left,eye.transform.position):F3} m lateral head movement, car Δx {frontRight.x-frontX:F4}, wall Δx {farRight.x-farX:F4} in viewport units.");
            Hmd(hmd,1.18f);
            yield return new WaitForSecondsRealtime(.72f);
        }

        static IEnumerator WiperTicketProof(WorkshopShift shop,FirstSedanJob job)
        {
            var card=shop.Cart.Find("Handwritten service note");
            var eye=shop.Player.Head.GetComponent<Camera>();
            eye.aspect=1.5f;
            Vector3 center=card.position;
            Vector3 floor=center+shop.Cart.right*.63f;
            floor.y=0;
            shop.Player.Travel(floor,Vector3.ProjectOnPlane(center-floor,Vector3.up));
            yield return new WaitForSecondsRealtime(.55f);
            eye.transform.rotation=Quaternion.LookRotation(center-eye.transform.position,Vector3.up);
            var pose=eye.transform.position;
            var orientation=eye.transform.rotation;

            var left=InputSystem.AddDevice<XRSimulatedController>();
            var right=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(right,CommonUsages.RightHand);
            try
            {
                var space=shop.Player.LeftHand.parent;
                foreach(bool chinese in new[]{true,false})
                {
                    var from=HandOrigin(eye,true);
                    yield return Point(left,space,from,eye.transform.forward);
                    yield return Point(left,space,from,eye.transform.forward,menu:true);
                    Require(shop.Paused,"Left Menu did not open at the ticket reading position.");
                    yield return Click(chinese?left:right,eye,chinese?"Chinese":"English",space);
                    Require(WorkshopLocale.Chinese==chinese,"Ticket language did not follow the pause selection.");
                    yield return Click(chinese?right:left,eye,"Resume",space);
                    Require(!shop.Paused && shop.ActiveJob==job && job.Wiper.Complete && !job.HoodOpen &&
                        !job.Engine.LampTested && !job.Engine.FilterFitted && !job.Engine.RadiatorRefitted && !job.Wash.Clean,
                        "Wiper-only work changed during the language switch.");
                    Require(Vector3.Distance(pose,eye.transform.position)<.0005f &&
                        Quaternion.Angle(orientation,eye.transform.rotation)<.05f,"Reading-eye pose changed between languages.");
                    yield return Point(left,space,eye.transform.position-eye.transform.right*.32f-Vector3.up*.38f,Vector3.down);
                    yield return Point(right,space,eye.transform.position+eye.transform.right*.32f-Vector3.up*.38f,Vector3.down);
                    yield return Frames();
                    AssertTicketGlyphs(card,eye,chinese);
                    Capture(chinese?"14-wiper-only-zh":"15-wiper-only-en",eye);
                }
            }
            finally { InputSystem.RemoveDevice(left); InputSystem.RemoveDevice(right); }
            Record("Closed-hood wiper-only ticket: same eye, all five rows whole in Simplified Chinese and English, only the fourth row check enabled.");

            var hood=job.HoodTarget;
            shop.Player.Travel(hood.position-hood.forward*.46f-Vector3.up*hood.position.y,hood.forward);
            yield return new WaitForSecondsRealtime(.55f);
            yield return FirstSedanPlayerChecks.OpenHoodAtCar(shop,verifyMovement:false);
            // The existing locked-hood exercise deliberately requests a help cue.
            // Let that explicit request expire before checking automatic focus fade.
            yield return new WaitForSecondsRealtime(12.2f);
            var filter=job.Engine.Point("Airbox seat");
            var valve=job.Engine.CoolingTarget;
            yield return LookAtService(valve,"recovery valve","16-context-cooling");
            eye.transform.rotation=Quaternion.LookRotation(Vector3.up+Vector3.forward*.25f,Vector3.up);
            yield return new WaitForSecondsRealtime(.55f);
            Require(!job.GetComponentsInChildren<TextMeshPro>().Any(t=>t.name=="Service action"),
                "Contextual tag remained after looking away from the work.");
            yield return LookAtService(filter,"clips","17-context-filter");
            Require(job.Wiper.Complete && !job.Engine.LampTested && !job.Engine.FilterFitted &&
                job.Engine.CoolingStep=="Drain","Inspecting other work points changed repair progress.");
            Record("Separate context views: recovering coolant and unlatching the filter each produced its own tag. Looking away hid the tag. Wiper completion did not advance another task.");

            IEnumerator LookAtService(Transform target,string expected,string file)
            {
                var towardNose=job.Car.Frame.forward;
                Vector3 approach=target.position+towardNose*.67f;
                approach.y=0;
                shop.Player.Travel(approach,Vector3.ProjectOnPlane(target.position-approach,Vector3.up));
                yield return new WaitForSecondsRealtime(.55f);
                eye.transform.rotation=Quaternion.LookRotation(target.position-eye.transform.position,Vector3.up);
                yield return new WaitForSecondsRealtime(.65f);
                var labels=job.GetComponentsInChildren<TextMeshPro>().Where(t=>t.name=="Service action").ToArray();
                Require(labels.Length==1 && labels[0].text.Contains(expected,StringComparison.OrdinalIgnoreCase) &&
                    labels[0].textInfo.lineCount<=2 && !labels[0].isTextOverflowing,
                    "Wrong local tag for "+file+": "+string.Join(" / ",labels.Select(t=>t.text)));
                Capture(file,eye);
            }
        }

        static void AssertTicketGlyphs(Transform card,Camera eye,bool chinese)
        {
            var marks=card.GetComponentsInChildren<LineRenderer>().Where(line=>line.name=="Completed check").ToArray();
            Require(marks.Select(mark=>mark.enabled).SequenceEqual(new[]{false,false,false,true,false}) &&
                marks[3].positionCount==3,"Only the wiper row should bear a three-point tick.");
            string[] expected=chinese
                ? new[]{"左前灯","空气滤芯","冷却系统","雨刷片","车身清洗"}
                : new[]{"Left headlamp","Air filter","Cooling circuit","Wiper blade","Body wash"};
            var labels=card.GetComponentsInChildren<TextMeshPro>();
            foreach(var row in expected) Require(labels.Any(t=>t.text==row),"Missing ticket row "+row);
            foreach(var label in labels)
            {
                label.ForceMeshUpdate(false,true);
                var layout=label.textInfo;
                Require(!label.isTextOverflowing && layout.lineCount==1 && layout.characterCount==label.text.Length,
                    "Incomplete work order type: "+label.text);
                for(int i=0;i<layout.characterCount;i++)
                {
                    char original=label.text[i];
                    if(char.IsWhiteSpace(original)) continue;
                    var glyph=layout.characterInfo[i];
                    Require(glyph.isVisible && glyph.textElement!=null && glyph.textElement.unicode==original,
                        "Missing glyph in "+label.text+" at "+i);
                    foreach(var corner in new[]{glyph.bottomLeft,glyph.topRight})
                    {
                        var world=label.transform.TransformPoint(corner);
                        var view=eye.WorldToViewportPoint(world);
                        var local=card.InverseTransformPoint(world);
                        Require(view.z>0 && view.x>.02f && view.x<.98f && view.y>.02f && view.y<.98f &&
                            Mathf.Abs(local.x)<.1665f && Mathf.Abs(local.y)<.113f,"Clipped work order glyph: "+label.text);
                    }
                }
            }
        }

        static void CheckMainChineseOption()
        {
            if(!Carbon) return;
            var panel=GameObject.Find("Workshop entry");
            var labels=panel.GetComponentsInChildren<TextMeshPro>().ToArray();
            var required=WorkshopLocale.Chinese ? new[]{"简体中文","开始维修","汽修车间"} : new[]{"简体中文"};
            foreach(var text in required)
            {
                var label=labels.Single(l=>l.text==text);
                label.ForceMeshUpdate(false,true);
                Require(label.textInfo.characterCount==text.Length && !label.isTextOverflowing &&
                    Enumerable.Range(0,text.Length).All(i=>label.textInfo.characterInfo[i].isVisible &&
                        label.textInfo.characterInfo[i].textElement?.unicode==text[i]),
                    "Menu Chinese label has missing or clipped glyphs: "+text);
            }
        }

        static void CheckMenuFraming(Camera eye)
        {
            if(Baseline) return;
            foreach(string key in new[]{"Start shift","English","Chinese"})
            {
                var center=eye.WorldToViewportPoint(Key(key).position);
                Require(center.z>0 && center.x>.08f && center.x<.45f && center.y>.20f && center.y<.80f,
                    "The "+key+" key left the sign at this eye height.");
            }
        }

        static IEnumerator ConfirmReturn(WorkshopShift shop)
        {
            var right=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(right,CommonUsages.RightHand);
            var eye=shop.Player.Head.GetComponent<Camera>();
            var space=shop.Player.RightHand.parent;
            var job=(FirstSedanJob)shop.ActiveJob;
            try
            {
                shop.TogglePause();
                yield return Frames();
                yield return Click(right,eye,"Main menu",space);
                Require(shop && shop.ActiveJob==job && job.Wiper.Complete && shop.Paused,
                    "Opening the return confirmation discarded progress.");
                yield return Click(right,eye,"Keep working",space);
                yield return Click(right,eye,"Resume",space);
                Require(!shop.Paused && shop.ActiveJob==job && job.Wiper.Complete,
                    "Cancelling return lost the completed wiper.");
                if(Carbon) yield return VerifyResets(shop,job,eye,space,right);
                else if(PolishEvidence)
                {
                    shop.TogglePause();
                    yield return FrameAndClick("Restart job");
                    yield return FrameAndClick("Restart job");
                    yield return new WaitForSecondsRealtime(.6f);
                    Require(shop.ActiveJob!=job && shop.ActiveJob is FirstSedanJob && !shop.Paused,
                        "Restart did not create a fresh live first ticket.");
                    Require(shop.Cart.Cast<Transform>().Count(t=>t.name=="Batched stock fittings" &&
                        t.gameObject.activeInHierarchy)==1 &&
                        shop.Cart.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name=="Slot rim").All(r=>!r.enabled),
                        "Restart left duplicate cart geometry or failed to batch the new stock.");
                    Record("In-scene restart retained a single active cart batch with the new ticket's source fittings suppressed.");
                }
                shop.TogglePause();
                yield return Frames();
                yield return Click(right,eye,"Main menu",space);
                yield return Click(right,eye,"Leave workshop",space);
                yield return new WaitForSecondsRealtime(.85f);
                Require(Object.FindObjectOfType<WorkshopMainMenu>() && !Object.FindObjectOfType<WorkshopShift>() &&
                    Time.timeScale==1f, "Confirmed return did not open the main menu.");
                Record("Return to menu: explicit confirmation and cancel tested with wiper progress; confirmed return loaded the existing main menu.");
            }
            finally { InputSystem.RemoveDevice(right); }

            IEnumerator FrameAndClick(string key)
            {
                yield return Frames();
                yield return Click(right,eye,key,space);
            }
        }

        static IEnumerator VerifyResets(WorkshopShift shop,FirstSedanJob job,Camera eye,Transform space,XRSimulatedController right)
        {
            const BindingFlags privateSurface=BindingFlags.Instance|BindingFlags.NonPublic;
            var run=(ShiftRun)typeof(WorkshopShift).GetProperty("Run",privateSurface).GetValue(shop);
            var receipts=(string[])typeof(WorkshopShift).GetProperty("Receipts",privateSurface).GetValue(shop);
            // Set up a prior handover for a replay; the current wiper repair was played by the simulated controller.
            run.Verify(run.Ticket,true);
            Require(run.Deliver(run.Ticket),"Failed to arrange the prior handover fixture.");
            run.Begin(0);
            const string receipt="Earlier vehicle handover fixture";
            receipts[0]=receipt;
            int ticket=run.Ticket;

            var left=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand);
            try
            {
                shop.TogglePause();
                yield return Frames();
                var heldOver=Key("Restart shift");
                var shape=heldOver.GetComponent<Renderer>();
                var idle=shape.sharedMaterial;
                var from=HandOrigin(eye,false);
                yield return Point(right,space,from,heldOver.position-from);
                Require(shape.sharedMaterial!=idle && IsPage("Paused") && Unchanged(),
                    "The off hand did not hover harmlessly on Restart shift.");

                yield return Click(left,eye,"Restart job",space);
                Require(IsPage("Restart this job?") && Unchanged(),"A single job restart click changed the work.");
                Capture("20-confirm-restart-job",eye);
                yield return Click(left,eye,"Keep working",space);
                Require(IsPage("Paused") && Unchanged(),"Cancelling job restart changed progress.");
                yield return Click(right,eye,"Restart shift",space);
                Require(IsPage("Restart this shift?") && Unchanged(),"A single shift restart click changed the work.");
                Capture("21-confirm-restart-shift",eye);
                yield return Click(right,eye,"Keep working",space);
                Require(IsPage("Paused") && Unchanged(),"Cancelling shift restart changed progress.");

                yield return Click(left,eye,"Restart job",space);
                yield return Click(left,eye,"Restart job",space);
                yield return new WaitForSecondsRealtime(.6f);
                var replacement=shop.ActiveJob as FirstSedanJob;
                Require(replacement && replacement!=job && !shop.Paused && !replacement.Wiper.Complete &&
                    !replacement.HoodOpen && run.Ticket!=ticket && PriorHandover(),
                    "Confirming job restart did not clear just the current vehicle.");
                Require(shop.Cart.Cast<Transform>().Count(t=>t.name=="Batched stock fittings" &&
                    t.gameObject.activeInHierarchy)==1,"Job restart duplicated the cart batch.");

                shop.TogglePause();
                yield return Frames();
                yield return Click(right,eye,"Restart shift",space);
                Require(IsPage("Restart this shift?") && shop.ActiveJob==replacement && PriorHandover(),
                    "The shift confirmation did not leave the replay and handover intact.");
                yield return Click(right,eye,"Restart shift",space);
                yield return new WaitForSecondsRealtime(.6f);
                Require(!shop.ActiveJob && shop.AtDeskIntake &&
                    !shop.Paused && run.CompletedCount==0 && !run.HasDelivered(0) && run.Balance==0 &&
                    receipts.All(string.IsNullOrEmpty),"Confirmed shift restart did not return to a fresh desk computer intake.");
                Record("Restart buttons: off-hand hover, one click and both cancellations preserved the wiper and prior handover. Job confirmation reset only current work; shift confirmation cleared the handover and returned to the desk intake computer.");
            }
            finally { InputSystem.RemoveDevice(left); }

            bool PriorHandover() => run.CompletedCount==1 && run.HasDelivered(0) && receipts[0]==receipt;
            bool Unchanged() => shop.ActiveJob==job && job.Wiper.Complete && run.Ticket==ticket && PriorHandover();
            bool IsPage(string title) => shop.GetComponent<WorkshopBoard>().Display.Find("Order title")
                .GetComponent<TextMeshPro>().text==title;
        }

        static void Cart(string name,WorkshopShift shop)
        {
            var clipboard=shop.Cart.Find("Handwritten service note");
            if(!Baseline)
            {
                var marks=clipboard.GetComponentsInChildren<LineRenderer>().Where(line=>line.name=="Completed check")
                    .Select(line=>line.enabled).ToArray();
                var expected=new[]{name=="08-ticket-lamp-only",false,false,name=="09-ticket-wiper-only",false};
                Require(marks.SequenceEqual(expected),"The work order did not match the independently completed work.");
            }
            var center=clipboard.position;
            var eye=center+shop.Cart.TransformDirection(new Vector3(.48f,.45f,.03f));
            WorkshopShiftSceneAudit.Render(name+".png",eye,center,47);
            Record($"{name}: eye {eye.ToString("F4")}, target {center.ToString("F4")}, vertical FOV 47");
        }

        static void PanelFits(WorkshopShift shop,Camera eye)
        {
            var panel=shop.GetComponent<WorkshopBoard>().Display;
            foreach(float x in new[]{-.345f,.345f})
                foreach(float y in new[]{-.295f,.295f})
                {
                    var corner=eye.WorldToViewportPoint(panel.TransformPoint(new Vector3(x,y,0)));
                    Require(corner.z>0 && corner.x>.04f && corner.x<.96f && corner.y>.05f && corner.y<.95f,
                        "Pause panel exceeds the eye's safe viewing area.");
                }
        }

        static IEnumerator PauseLeaning(WorkshopShift shop,Camera eye,FirstSedanJob job)
        {
            var t=eye.transform;
            var previous=t.localRotation;
            t.rotation=Quaternion.AngleAxis(64,t.right)*t.rotation;
            shop.TogglePause();
            yield return Frames();
            PanelFits(shop,eye);
            Capture("12-pause-looking-down",eye);
            shop.TogglePause();
            t.localRotation=previous;
            Require(shop.ActiveJob==job && job.HoodOpen,"Looking down and resuming changed the workpiece.");
            Record("Steep downward pitch: all pause corners inside the eye safe area.");
        }

        static IEnumerator Pause(WorkshopShift shop,Camera eye,FirstSedanJob job,bool hood)
        {
            var left=InputSystem.AddDevice<XRSimulatedController>();
            var right=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(left,CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(right,CommonUsages.RightHand);
            try
            {
                var space=shop.Player.LeftHand.parent;
                var p=eye.transform.position;
                string step=job.Engine.CoolingStep;
                var opener=HandOrigin(eye,true);
                if(Baseline) shop.TogglePause();
                else
                {
                    yield return Point(left,space,opener,eye.transform.forward);
                    yield return Point(left,space,opener,eye.transform.forward,menu:true);
                    Require(shop.Paused,"Left Menu did not open Pause.");
                }
                var from=HandOrigin(eye,!hood);
                yield return Point(hood?right:left,space,from,Key("Resume").position-from);
                if(!Baseline)
                {
                    Require((eye.cullingMask & ~WorkshopMenuStyle.Mask)!=0 &&
                        eye.GetUniversalAdditionalCameraData().cameraStack.Any(c=>c && c.cullingMask==WorkshopMenuStyle.Mask),
                        "Pause did not preserve the workshop and add the menu camera.");
                    PanelFits(shop,eye);
                    if(Carbon)
                    {
                        var chinese=shop.GetComponent<WorkshopBoard>().Display.GetComponentsInChildren<TextMeshPro>()
                            .Single(t=>t.text=="简体中文");
                        chinese.ForceMeshUpdate(false,true);
                        Require(chinese.font.name.Contains("Noto") && chinese.textInfo.characterCount==4 &&
                            !chinese.isTextOverflowing && Enumerable.Range(0,4).All(i=>chinese.textInfo.characterInfo[i].isVisible),
                            "The pause language key did not render its four Chinese glyphs.");
                    }
                }
                Capture(hood?"04-pause-open-hood":"03-pause-desk",eye);
                yield return Profile(eye,hood?"Pause at open hood":"Pause by computer");
                if(!Baseline)
                {
                    var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    blocker.transform.position=Vector3.Lerp(HandOrigin(eye,hood),Key("Controls").position,.36f);
                    blocker.transform.localScale=Vector3.one*.15f;
                    yield return Frames();
                    yield return Click(hood?left:right,eye,"Controls",space);
                    Require(Object.FindObjectsOfType<WorkshopPushButton>().Any(b=>b.name=="Front face" || b.name=="Inner face"),
                        "Control help did not open.");
                    Object.Destroy(blocker);
                    yield return Click(hood?right:left,eye,"Back",space);
                    if(hood)
                    {
                        var engineTarget=job.Engine.CoolingTarget;
                        yield return Point(right,space,engineTarget.position-Vector3.forward*.05f,Vector3.forward,true,grip:true);
                        Require(job.Engine.CoolingStep==step && job.HoodOpen,"Pause leaked trigger or grip into the vehicle.");
                    }
                }
                yield return Click(hood?right:left,eye,hood?"English":"Chinese",space);
                Require(WorkshopLocale.Chinese==!hood,"Pause language ray did not change the locale.");
                yield return Click(hood?left:right,eye,"Resume",space);
                Require(!shop.Paused && shop.ActiveJob==job && (eye.transform.position-p).sqrMagnitude<.001f &&
                    job.HoodOpen==hood && job.Engine.CoolingStep==step && Time.timeScale==1,
                    "Resume lost the job, hood state, repair step or eye pose.");
                Record(hood ? "Open hood: right language ray and left Resume passed." : "Desk: left language ray and right Resume passed.");
            }
            finally { InputSystem.RemoveDevice(left); InputSystem.RemoveDevice(right); }
        }
    }

    public sealed class WorkshopInterfaceRunner : MonoBehaviour {}
}
