using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace CarRepair
{
    // Constructed only for an explicitly requested workshop field check.
    internal sealed class WorkshopXrTimings
    {
        const int Window = 180;
        sealed class Metric
        {
            readonly float[] values = new float[Window];
            public int Count { get; private set; }
            public void Clear() { Count=0; }
            public void Add(float value) { if(value>0 && !float.IsInfinity(value) && Count<Window) values[Count++]=value; }
            public MetricSummary Summarize() {
                var summary=new MetricSummary{validSamples=Count};
                if(Count==0) return summary;
                Array.Sort(values,0,Count);
                double sum=0;for(int i=0;i<Count;i++)sum+=values[i];
                summary.meanMs=(float)(sum/Count);summary.p50Ms=values[(Count-1)/2];summary.p95Ms=values[Mathf.CeilToInt(Count*.95f)-1];
                return summary;
            }
        }
        [Serializable] class MetricSummary {public int validSamples;public float meanMs=-1,p50Ms=-1,p95Ms=-1;}
        [Serializable] class Report {
            public string platformPath,loader,display,station,task;
            public bool stereoCamera,headTracked,frameTimingsEnabled;
            public int renderPasses,renderViews,samples;
            public int droppedProviderSamples,presentProviderSamples,lastDroppedRaw=-1,lastPresentRaw=-1;
            public float refreshHz=-1,unityUpdateHz=-1;
            public MetricSummary updateInterval,cpuMainThread,cpuRenderThread,appGpu,compositorGpu;
        }
        readonly Metric update=new Metric(),cpu=new Metric(),render=new Metric(),gpu=new Metric(),compositor=new Metric();
        readonly FrameTiming[] timings=new FrameTiming[1];
        readonly List<XRDisplaySubsystem> displays=new List<XRDisplaySubsystem>();
        XRDisplaySubsystem display;
        Report report;
        int count;
        float wake;
        ServiceStation station;
        bool hoodOpen;
        ulong lastTiming;

        public void Sample(WorkshopShift shop)
        {
            if(Time.unscaledTime<wake)return;
            var hmd=InputDevices.GetDeviceAtXRNode(XRNode.Head);
            bool tracked=hmd.isValid && hmd.TryGetFeatureValue(CommonUsages.isTracked,out bool tracking) && tracking;
            if(!XRSettings.isDeviceActive || !tracked || shop.Paused || !Application.isFocused) { Reset();wake=Time.unscaledTime+.5f;return; }
            var first=shop.ActiveJob as FirstSedanJob;
            bool open=first && first.HoodOpen;
            if(report!=null && (station!=shop.Station || open!=hoodOpen))Reset();
            if(report==null) {
                SubsystemManager.GetInstances(displays);
                display=displays.Find(d=>d.running);
                if(display==null){wake=Time.unscaledTime+.5f;return;}
                var cam=shop.Player.Head.GetComponent<Camera>();
                if(!cam)cam=Camera.main;
                string loader=XRGeneralSettings.Instance?.Manager?.activeLoader?.name??"unavailable";
                report=new Report{station=shop.Station.ToString(),task=first?(open?"sedan open":"sedan closed"):shop.ActiveJob?.GetType().Name,
                    platformPath=Application.platform==RuntimePlatform.Android?"Android standalone":"PC XR (Link when Meta is active)",
                    loader=loader,display=display.SubsystemDescriptor.id,headTracked=tracked,stereoCamera=cam && cam.stereoEnabled,
                    frameTimingsEnabled=FrameTimingManager.IsFeatureEnabled()};
                if(display.TryGetDisplayRefreshRate(out float hz) && hz>0)report.refreshHz=hz;
                report.renderPasses=display.GetRenderPassCount();
                for(int i=0;i<report.renderPasses;i++){display.GetRenderPass(i,out var pass);report.renderViews+=pass.GetRenderParameterCount();}
                hoodOpen=open;station=shop.Station;
            }
            if(!display.running){Reset();return;}
            update.Add(Time.unscaledDeltaTime*1000);
            if(report.frameTimingsEnabled) {
                FrameTimingManager.CaptureFrameTimings();
                if(FrameTimingManager.GetLatestTimings(1,timings)>0 && timings[0].frameStartTimestamp!=lastTiming) {
                    lastTiming=timings[0].frameStartTimestamp;
                    cpu.Add((float)timings[0].cpuMainThreadFrameTime);render.Add((float)timings[0].cpuRenderThreadFrameTime);
                }
            }
            if(display.TryGetAppGPUTimeLastFrame(out float g))gpu.Add(g*1000);
            if(display.TryGetCompositorGPUTimeLastFrame(out float c))compositor.Add(c*1000);
            if(display.TryGetDroppedFrameCount(out int dropped)) {report.lastDroppedRaw=dropped;report.droppedProviderSamples++;}
            if(display.TryGetFramePresentCount(out int present)) {report.lastPresentRaw=present;report.presentProviderSamples++;}
            if(++count<Window)return;
            report.samples=count;report.updateInterval=update.Summarize();report.cpuMainThread=cpu.Summarize();
            report.cpuRenderThread=render.Summarize();report.appGpu=gpu.Summarize();report.compositorGpu=compositor.Summarize();
            if(report.updateInterval.meanMs>0)report.unityUpdateHz=1000/report.updateInterval.meanMs;
            Debug.Log("Workshop XR window "+JsonUtility.ToJson(report));
            Reset();wake=Time.unscaledTime+6;
        }
        void Reset() {
            count=0;report=null;display=null;lastTiming=0;
            update.Clear();cpu.Clear();render.Clear();gpu.Clear();compositor.Clear();
        }
    }
}
