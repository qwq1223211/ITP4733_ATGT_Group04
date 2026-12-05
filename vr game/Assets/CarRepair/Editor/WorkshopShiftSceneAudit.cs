using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace CarRepair.Editor
{
    /// <summary>Batch integration checks for the actual scene, menu routes, evidence board and job cleanup.</summary>
    [InitializeOnLoad]
    public static class WorkshopShiftSceneAudit
    {
        const string Key="CarRepair.WorkshopAudit";
        static int step, due, errors, liftPhase;
        static WorkshopShift shift;
        static bool failed, driving, exerciseDone, firstTicketStarted;
        static string exerciseError;
        static WorkshopShiftCapture capture;
        static double deadline;
        static readonly BindingFlags Surface=BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static WorkshopShiftSceneAudit()
        {
            EditorApplication.update+=Tick;
            Application.logMessageReceived+=OnLog;
        }
        static void OnLog(string message,string trace,LogType type)
        {
            if(SessionState.GetBool(Key,false) && EditorApplication.isPlaying &&
               (type==LogType.Exception || type==LogType.Assert || type==LogType.Error))
            { errors++; File.AppendAllText(LogPath,message+"\n"+trace+"\n"); }
        }
        static string DirectoryPath => Environment.GetEnvironmentVariable("WORKSHOP_EVIDENCE") ?? Path.GetFullPath("Temp/WorkshopAudit");
        static string LogPath => Path.Combine(DirectoryPath,"scene-audit.txt");
        static void Record(string text) { File.AppendAllText(LogPath,text+"\n"); Debug.Log("Workshop audit: "+text); }

        public static void FleetCycle() { SessionState.SetBool(Key+".fleet",true); Run(); }
        public static void HandCycle() { SessionState.SetBool(Key+".input",true); Run(); }
        public static void LayoutCycle() { SessionState.SetBool(Key+".layout",true); Run(); }

        public static void Run()
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(LogPath,"Workshop scene integration audit\n");
            EditorSceneManager.OpenScene(WorkshopShiftBuild.ScenePath);
            AshfordWorkshopChecks.ParkedBeforePlay();
            // Avoid taking exclusive headset focus during scripted desktop checks. The Windows build uses the project OpenXR settings.
            if(XRGeneralSettings.Instance) XRGeneralSettings.Instance.InitManagerOnStart=false;
            Application.runInBackground=true;
            SessionState.SetBool(Key,true);
            EditorApplication.EnterPlaymode();
        }

        static void Require(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
        }
        static object Call(string name,params object[] value) => typeof(WorkshopShift).GetMethod(name,Surface).Invoke(shift,value);
        static void PressHardware(string name)
        {
            foreach(var key in Object.FindObjectsOfType<WorkshopPushButton>())
                if(key.name==name) { key.Pressed(); return; }
            throw new InvalidOperationException("Missing hardware "+name);
        }
        static void Press(string name)
        {
            var board=shift.GetComponent<WorkshopBoard>();
            var buttons=Object.FindObjectsOfType<WorkshopPushButton>();
            foreach(var b in buttons) if(board.Owns(b.transform) && b.name==name)
            { b.Pressed.Invoke(); return; }
            throw new InvalidOperationException("Missing visible display button "+name);
        }
        internal static void Render(string file,Vector3 eye,Vector3 target,float fov,bool menuOnly=false)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var obj=new GameObject("Workshop audit camera");
            var camera=obj.AddComponent<Camera>();
            camera.stereoTargetEye=StereoTargetEyeMask.None;
            camera.enabled=false;
            camera.fieldOfView=fov;
            if(menuOnly)
            {
                camera.cullingMask=WorkshopMenuStyle.Mask;
                camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=new Color32(13,24,28,255);
            }
            camera.nearClipPlane=.03f;
            obj.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Vector3.up));
            var previous=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(1200,800,24);
            camera.targetTexture=rt;
            camera.Render();
            RenderTexture.active=rt;
            var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(DirectoryPath,file),image.EncodeToPNG());
            RenderTexture.active=previous;
            camera.targetTexture=null;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(image); Object.DestroyImmediate(obj);
        }
        static void CheckPauseScene()
        {
            var job=shift.ActiveJob;
            var camera=shift.Player.Head.GetComponent<Camera>();
            int originalMask=camera.cullingMask;
            var eye=camera.transform.position;
            shift.TogglePause();
            var board=shift.GetComponent<WorkshopBoard>();
            Require(SceneManager.GetActiveScene().name=="Pause Menu" && camera.cullingMask==(originalMask & ~WorkshopMenuStyle.Mask) &&
                camera.GetUniversalAdditionalCameraData().cameraStack.Exists(c=>c && c.cullingMask==WorkshopMenuStyle.Mask) &&
                board.Display.gameObject.scene==SceneManager.GetActiveScene() && Time.timeScale==0f,
                "Pause must preserve the workshop view, overlay the menu and pause the active ticket.");
            var resume=board.Display.Find("Resume");
            Require(resume,"Pause scene needs a resume target.");
            var direction=(resume.position-eye).normalized;
            var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.name="Audit desktop occluder";
            blocker.transform.position=eye+direction*.25f;
            blocker.transform.localScale=Vector3.one*.19f;
            Physics.SyncTransforms();
            var aim=new Ray(eye,direction);
            Require(Physics.Raycast(aim,out var hit,.46f) && hit.collider.gameObject==blocker,
                "Fixture did not establish that the desktop blocks a normal ray.");
            Require(WorkshopMenuStyle.Pick(aim,out var key,out _) && key.name=="Resume",
                "Menu pointer should ignore an object between the user and the menu.");
            Render("pause-behind-computer.png",eye,board.Display.position,59,true);
            key.Pressed.Invoke();
            Object.Destroy(blocker);
            Require(!shift.Paused && shift.ActiveJob==job && Time.timeScale==1f &&
                camera.cullingMask==originalMask && SceneManager.GetActiveScene()==shift.gameObject.scene &&
                Vector3.Distance(eye,camera.transform.position)<.001f,"Resume lost the job, view, or player position.");
            Record("Pause scene: foreground geometry ignored by menu ray; resumed the same job and player pose.");
        }

        static void BoardPicture(string file)
        {
            var board=shift.GetComponent<WorkshopBoard>().Display;
            Require(board,"Station display not constructed.");
            bool folded=!board.gameObject.activeSelf;
            if(folded) Press("Stations");
            Vector3 eye=shift.GetComponent<WorkshopBoard>().ViewerPosition;
            float distance=Vector3.Distance(eye,board.position);
            Render(file,eye,board.position,Mathf.Atan(.34f/distance)*Mathf.Rad2Deg*2f,shift.PanelOpen);
            foreach(var label in board.GetComponentsInChildren<TextMeshPro>(false))
            {
                label.ForceMeshUpdate();
                Require(!label.isTextOverflowing,"Text exceeds its display area: "+label.text);
            }
            if(folded) Press("Back");
        }

        static void Tick()
        {
            if(!SessionState.GetBool(Key,false) || failed || !EditorApplication.isPlaying || EditorApplication.isCompiling ||
               EditorApplication.isPlayingOrWillChangePlaymode!=EditorApplication.isPlaying || Time.frameCount<due) return;
            if(!shift)
            {
                shift=Object.FindObjectOfType<WorkshopShift>();
                if(!shift || !shift.ActiveJob) { if(Time.frameCount<180) return; }
            }
            try
            {
                if (SessionState.GetBool(Key+".layout",false))
                {
                    if (!shift || !shift.ActiveJob || Time.frameCount<25) return;
                    if (shift.Paused) shift.TogglePause();
                    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WORKSHOP_PREVIEW_DIR")))
                        global::ShopPreviewRenderer.RenderAll();
                    WorkshopLayoutChecks.Tour(shift, Record);
                    Require(errors==0,"Runtime error during physical layout tour.");
                    Finish(0); return;
                }
                if(SessionState.GetBool(Key+".input",false))
                {
                    if (!shift || !shift.ActiveJob || Time.frameCount<25) return;
                    if (!driving)
                    {
                        driving=true;
                        deadline=EditorApplication.timeSinceStartup+180;
                        if(shift.Paused) shift.TogglePause();
                        Call("BeginJob",0,false);
                        shift.StartCoroutine(DriveHands());
                    }
                    if(exerciseError!=null) throw new InvalidOperationException(exerciseError);
                    if(exerciseDone)
                    {
                        Require(errors==0,"Runtime error during controller exercise.");
                        Finish(0);
                    }
                    else Require(EditorApplication.timeSinceStartup<deadline,"Simulated hand exercise timed out.");
                    return;
                }
                Require(shift && shift.Player && shift.ActiveJob || step==4 || step==7 || step==10 || step==11,"The normal scene did not start the workshop.");
                switch(step)
                {
                    case 0:
                        Require(shift.ActiveJob is FirstSedanJob && shift.Station==ServiceStation.Hood,"First ticket must start at the closed hood.");
                        AshfordWorkshopChecks.FirstTicketUsesParked(shift);
                        WorkshopLayoutChecks.Check(shift);
                        Require(shift.Sedan && shift.Cart && shift.Player.LeftHand && shift.Player.RightHand,"Missing tracked rig, vehicle, or cart.");
                        if(shift.Paused) shift.TogglePause();
                        Require(!shift.transform.Find("Workshop display").gameObject.activeSelf,"Reading a work order must be optional on arrival.");
                        Call("HandOver");
                        Require(shift.ActiveJob is FirstSedanJob,"Unverified job delivered.");
                        CheckPauseScene();
                        shift.ShowHint();
                        Press("Stations");
                        Press("Controls");
                        BoardPicture("controls.png");
                        Press("Back");
                        Press("Stations"); Press("Inspect part"); break;
                    case 1:
                        Require(shift.GetComponent<WorkshopInspection>().Feed,"Missing inspection feed.");
                        Press("Top"); Press("Side");
                        BoardPicture("inspection.png");
                        Press("Close");
                        Call("BeginJob",0,true);
                        BoardPicture("work-order.png");
                        Render("hood-arrival.png",shift.Player.Head.position,shift.ActiveJob.HoodTarget.position+Vector3.up*.05f,68);
                        Record("Guided startup, left/right hands, negative handover, hint, controls and three camera views passed.");
                        shift.GoTo(ServiceStation.Hood);
                        break;
                    case 2:
                        Require(shift.Station==ServiceStation.Hood && !((FirstSedanJob)shift.ActiveJob).HoodOpen,"A fresh inspection must leave the hood closed.");
                        Require(!shift.transform.Find("Object guidance/Bracket landing outline").gameObject.activeInHierarchy,"A bench cue leaked into the vehicle.");
                        shift.GoTo(ServiceStation.Bench);
                        Require(shift.Station==ServiceStation.Hood,"In-situ repair should not send the player to a bench.");
                        var old=shift.ActiveJob;
                        var previousCar=((FirstSedanJob)old).Car;
                        shift.TogglePause(); Press("Restart job"); Press("Restart job");
                        Require(shift.ActiveJob!=old && !old.gameObject.activeSelf && !shift.Paused,"Job reset left a live old job or paused clock.");
                        Require(shift.ActiveJob is FirstSedanJob fresh && fresh.Car!=previousCar && !previousCar.gameObject.activeSelf &&
                            Object.FindObjectsOfType<AshfordServiceCar>().Length==1,"The replaced sedan or its repair targets survived restart.");
                        break;
                    case 3:
                        if(SessionState.GetBool(Key+".fleet",false))
                        {
                            Record("Fleet-only fixture: opening the two new vehicle tickets.");
                            shift.SetVerified(true); Press("Hand over"); break;
                        }
                        if(!firstTicketStarted)
                        {
                            firstTicketStarted=true;
                            string output=Environment.GetEnvironmentVariable("WORKSHOP_RECORD");
                            if(!string.IsNullOrEmpty(output)) capture=new WorkshopShiftCapture(output);
                            deadline=EditorApplication.timeSinceStartup+220;
                            shift.StartCoroutine(DriveHands());
                            return;
                        }
                        capture?.Sample(shift);
                        Require(EditorApplication.timeSinceStartup<deadline,"First ticket hand exercise timed out.");
                        if(exerciseError!=null) throw new InvalidOperationException(exerciseError);
                        if(!exerciseDone) return;
                        Record("Ashford wash, heat shield, filter, lamp, radiator extraction/refit and wiper passed with simulated controllers.");
                        BoardPicture("sedan-verified.png");
                        capture?.Dispose(); capture=null;
                        Press("Hand over");
                        Require(!shift.ActiveJob && shift.Station==ServiceStation.Desk,"Verified sedan handover failed.");
                        break;
                    case 4:
                        Press("Next vehicle");
                        Require(shift.ActiveJob is CabinJob && shift.Station==ServiceStation.Cabin && !shift.Sedan.gameObject.activeSelf,"Cabin job or vehicle swap failed.");
                        Require(Object.FindObjectsOfType<AshfordServiceCar>().Length==0,"First-ticket Ashford remained visible in the hatchback bay.");
                        Record("Sedan restart, handover, unlock and hatchback cabin startup passed.");
                        break;
                    case 5:
                        shift.GoTo(ServiceStation.Bench); shift.GoTo(ServiceStation.Cabin);
                        WorkshopLayoutChecks.Check(shift);
                        FleetSceneChecks.VerifyActive(shift);
                        BoardPicture("cabin-work-order.png");
                        Render("hatchback.png",shift.Bay.position+new Vector3(3.1f,1.9f,3.5f),shift.Bay.position+Vector3.up*.82f,48);
                        Call("HandOver");
                        Require(shift.ActiveJob is CabinJob,"Unverified hatchback delivered.");
                        break;
                    case 6:
                        FleetSceneChecks.ExerciseActive(shift);
                        Record("Installed repair passed from job callbacks: "+shift.ActiveJob.GetType().Name);
                        BoardPicture(shift.ActiveJob is CabinJob ? "cabin-verified.png":"van-verified.png");
                        Press("Hand over"); break;
                    case 7:
                        Press("Next vehicle");
                        Require(shift.ActiveJob is WheelJob && shift.Station==ServiceStation.Lift,"Van or lift job failed to start.");
                        Record("Cabin station, negative handover and van unlock passed.");
                        break;
                    case 8:
                        if(liftPhase==0)
                        {
                            PressHardware("WHEEL lift stop");
                            shift.ToggleMenu();
                            Require(!shift.ActiveJob.CanTravel,"Lift must block travel while moving.");
                            deadline=EditorApplication.timeSinceStartup+20;
                            liftPhase=1; return;
                        }
                        if(liftPhase==1)
                        {
                            Require(EditorApplication.timeSinceStartup<deadline,"Lift stalled behind the station menu.");
                            if(!shift.ActiveJob.CanTravel) return;
                            Press("Rear wheel");
                            Require(shift.Station==ServiceStation.Wheel,"Station key did not travel after lift lock.");
                            deadline=EditorApplication.timeSinceStartup+150;
                            shift.StartCoroutine(MechanicalSceneExercise.RunWheel(shift));
                            liftPhase=3; return;
                        }
                        if(liftPhase==3)
                        {
                            Require(EditorApplication.timeSinceStartup<deadline,"Wheel controller exercise timed out.");
                            if(MechanicalSceneExercise.Result=="Running") return;
                            Require(MechanicalSceneExercise.Result=="Passed",MechanicalSceneExercise.Result);
                            Record("All four wheel lugs loosened and refitted from the aisle with controller-driven 14-degree sweeps; the wheel released only after the fourth lug.");
                            shift.GoTo(ServiceStation.Lift);
                            PressHardware("LOW lift stop");
                            deadline=EditorApplication.timeSinceStartup+20;
                            liftPhase=2; return;
                        }
                        Require(EditorApplication.timeSinceStartup<deadline,"Lift failed to return to delivery height.");
                        if(!shift.ActiveJob.CanTravel) return;
                        Record("Lift completed its motion with Stations open; guarded travel resumed at the stop.");
                        shift.GoTo(ServiceStation.Wheel); shift.GoTo(ServiceStation.Bench); shift.GoTo(ServiceStation.Lift);
                        WorkshopLayoutChecks.Check(shift);
                        FleetSceneChecks.VerifyActive(shift);
                        BoardPicture("van-work-order.png");
                        Render("service-van.png",shift.Bay.position+new Vector3(3.4f,2.1f,3.6f),shift.Bay.position+Vector3.up*1.03f,49);
                        break;
                    case 9:
                        FleetSceneChecks.ExerciseActive(shift);
                        Record("Installed repair passed from job callbacks: "+shift.ActiveJob.GetType().Name);
                        BoardPicture(shift.ActiveJob is CabinJob ? "cabin-verified.png":"van-verified.png");
                        Press("Hand over"); break;
                    case 10:
                        Press("Returning sedan");
                        Require(shift.ActiveJob is CoverJob && shift.Sedan.gameObject.activeSelf,"Returning sedan and original lift restoration failed.");
                        Require(!shift.Sedan.GetComponent<AshfordServiceCar>() && Object.FindObjectsOfType<AshfordServiceCar>().Length==0,
                            "Returning ticket must retain its own cover-repair vehicle.");
                        shift.GoTo(ServiceStation.Cabin);
                        Require(shift.Station==ServiceStation.Cabin,"Returning sedan lacks an ignition landing.");
                        shift.GoTo(ServiceStation.Hood);
                        deadline=EditorApplication.timeSinceStartup+220;
                        WorkshopLayoutChecks.Check(shift);
                        shift.StartCoroutine(MechanicalSceneExercise.RunCombined(shift));
                        break;
                    case 11:
                        Require(EditorApplication.timeSinceStartup<deadline,"Combined ticket hand exercise timed out.");
                        if(MechanicalSceneExercise.Result=="Running") return;
                        Require(MechanicalSceneExercise.Result=="Passed",MechanicalSceneExercise.Result);
                        Record("Returning sedan: wet and dry engine runs, original cracked cover, four gasket corners, captive bolts and independent bracket recheck passed with simulated hands.");
                        BoardPicture("returning-sedan-verified.png");
                        Call("RestartShift");
                        Require(shift.ActiveJob is FirstSedanJob && shift.Station==ServiceStation.Hood,"Restart shift failed.");
                        Record("Three vehicle roots, alternative combined ticket, station transitions and restart shift passed.");
                        Require(errors==0,"Runtime logged "+errors+" errors; see audit log.");
                        Finish(0); return;
                }
                step++; due=Time.frameCount+12;
            }
            catch(Exception ex)
            {
                Record("FAIL step "+step+" "+ex);
                Finish(1);
            }
        }
        static IEnumerator DriveHands()
        {
            // The free-work setup travels twice before any simulated controller is attached.
            var transit=typeof(WorkshopPlayer).GetField("transit",Surface);
            while(transit.GetValue(shift.Player)!=null) yield return null;
            var stack=new Stack<IEnumerator>();
            stack.Push(FirstSedanChecks.Exercise(shift));
            while(stack.Count>0)
            {
                var current=stack.Peek();
                bool more=false;
                try { more=current.MoveNext(); }
                catch(Exception ex) { exerciseError=ex.ToString(); }
                if(exerciseError!=null) yield break;
                if(!more) { (current as IDisposable)?.Dispose(); stack.Pop(); }
                else if(current.Current is IEnumerator child) stack.Push(child);
                else yield return current.Current;
            }
            Record("Tracked controllers completed the wash, engine repairs and wiper test.");
            exerciseDone=true;
        }
        static void Finish(int code)
        {
            capture?.Dispose(); capture=null;
            failed=true; SessionState.SetBool(Key,false); SessionState.SetBool(Key+".input",false); SessionState.SetBool(Key+".fleet",false);
            SessionState.SetBool(Key+".layout",false);
            EditorApplication.Exit(code);
        }
    }
}
