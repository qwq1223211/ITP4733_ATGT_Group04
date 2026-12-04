using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace CarRepair.Editor
{
    // Optional capture of the real simulated-controller interaction during the scene acceptance run.
    internal sealed class WorkshopShiftCapture : IDisposable
    {
        readonly Camera camera;
        readonly RenderTexture surface;
        readonly Texture2D pixels;
        readonly string folder;
        int frames;
        float nextTime;
        string caption;
        public WorkshopShiftCapture(string output)
        {
            folder=output;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder,"captions.tsv"),"");
            camera=new GameObject("Workshop demonstration camera").AddComponent<Camera>();
            camera.enabled=false;
            camera.stereoTargetEye=StereoTargetEyeMask.None;
            camera.fieldOfView=48;
            camera.nearClipPlane=.035f;
            surface=new RenderTexture(960,540,24);
            surface.Create();
            camera.targetTexture=surface;
            pixels=new Texture2D(960,540,TextureFormat.RGB24,false);
        }

        internal void Sample(WorkshopShift shift)
        {
            if(Time.unscaledTime<nextTime || frames>=450 || !shift.ActiveJob) return;
            nextTime=Time.unscaledTime+.065f;
            Vector3 target,eye;
            if(shift.Station==ServiceStation.Bench)
            {
                target=shift.Bench.position+new Vector3(.10f,.10f,-.015f);
                eye=target+new Vector3(.76f,.43f,-.40f);
                if (shift.ActiveJob is BracketJob job && job.LoadRig &&
                    (job.ShowingInitialFault || job.LoadRig.Braced || job.LoadRig.SeatedFlat))
                {
                    var rig=job.LoadRig.transform;
                    target=rig.TransformPoint(new Vector3(.045f,.065f,.04f));
                    eye=target+rig.TransformVector(new Vector3(.13f,.215f,-.41f));
                }
            }
            else
            {
                var work=shift.ActiveJob.HoodTarget;
                if(!work) return;
                target=work.position;
                float side=Mathf.Sign(target.x-shift.Bay.position.x);
                eye=target+new Vector3(.14f*side,.77f,-.11f);
            }
            camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Vector3.up));
            camera.Render();
            var prior=RenderTexture.active;
            RenderTexture.active=surface;
            pixels.ReadPixels(new Rect(0,0,surface.width,surface.height),0,0);
            pixels.Apply();
            RenderTexture.active=prior;
            File.WriteAllBytes(Path.Combine(folder,frames.ToString("D4")+".jpg"),pixels.EncodeToJPG(84));
            var prompt=typeof(WorkshopShift).GetProperty("Objective",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(shift) as string;
            if(prompt!=caption)
            {
                caption=prompt;
                File.AppendAllText(Path.Combine(folder,"captions.tsv"),frames+"\t"+prompt+"\n",Encoding.UTF8);
            }
            frames++;
        }
        public void Dispose()
        {
            camera.targetTexture=null;
            UnityEngine.Object.DestroyImmediate(camera.gameObject);
            surface.Release();
            UnityEngine.Object.DestroyImmediate(surface);
            UnityEngine.Object.DestroyImmediate(pixels);
            File.WriteAllText(Path.Combine(folder,"count.txt"),frames.ToString());
        }
    }
}
