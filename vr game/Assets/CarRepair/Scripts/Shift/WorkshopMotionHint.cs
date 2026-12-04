using UnityEngine;

namespace CarRepair
{
    /// <summary>A short local demonstration attached to the actual part selected by the active work order.</summary>
    public sealed class WorkshopMotionHint : MonoBehaviour
    {
        Transform anchor, dot;
        WorkshopJob job;
        LineRenderer track, ring;
        Material ink;
        float started;
        const float Duration=3.2f;

        public void Play(WorkshopJob work)
        {
            Stop();
            if(!work || !work.HintAnchor) return;
            if(!track) Build();
            job=work;
            anchor=work.HintAnchor;
            started=Time.unscaledTime;
            track.enabled=true;
            ring.enabled=true;
            dot.gameObject.SetActive(true);
            Draw();
        }

        void Build()
        {
            ink=new Material(Resources.Load<Material>("WorkshopDisplayInk"));
            ink.color=new Color32(255,191,92,255);
            track=Stroke("Suggested tool motion",.0035f,22);
            ring=Stroke("Grip location",.0024f,32);
            ring.loop=true;
            var tip=GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tip.name="Demonstration point";
            tip.transform.SetParent(transform,false);
            var collider=tip.GetComponent<Collider>();
            collider.enabled=false; Destroy(collider);
            tip.GetComponent<Renderer>().sharedMaterial=ink;
            dot=tip.transform;
        }

        LineRenderer Stroke(string title,float width,int points)
        {
            var line=WorkshopProps.Node(transform,title,Vector3.zero).AddComponent<LineRenderer>();
            line.useWorldSpace=true; line.positionCount=points; line.widthMultiplier=width;
            line.sharedMaterial=ink; line.numCornerVertices=2; line.numCapVertices=3;
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows=false;
            return line;
        }

        void LateUpdate()
        {
            if(!anchor) { if(ring && ring.enabled) Stop(); return; }
            if (!job || !job.isActiveAndEnabled || Time.unscaledTime > started + Duration) { Stop(); return; }
            var target = job.HintAnchor;
            if (target != anchor && job is SedanMountJob sedan && sedan.HelpVisible) anchor = target;
            if (!anchor || target != anchor || !anchor.gameObject.activeInHierarchy) { Stop(); return; }
            Draw();
        }

        void Draw()
        {
            float phase=Mathf.Repeat((Time.unscaledTime-started)/1.5f,1f);
            var offset=Vector3.ClampMagnitude(job.HintTravel,.18f);
            var center=anchor.position;
            var head=Camera.main;
            Quaternion facing=head ? Quaternion.LookRotation(center-head.transform.position,Vector3.up) : Quaternion.identity;
            float radius=.034f+.005f*Mathf.Sin(phase*Mathf.PI*2);
            for(int i=0;i<ring.positionCount;i++)
            {
                float a=i*2*Mathf.PI/ring.positionCount;
                ring.SetPosition(i,center+facing*new Vector3(Mathf.Cos(a)*radius,Mathf.Sin(a)*radius,0));
            }
            bool rotate=job.HintRotate;
            track.enabled=rotate || offset.sqrMagnitude>.0001f;
            for(int i=0;i<track.positionCount;i++)
            {
                float t=(float)i/(track.positionCount-1);
                track.SetPosition(i,rotate?center+Quaternion.AngleAxis(job.HintRotationDegrees*t,anchor.up)*(anchor.right*.083f):center+offset*t);
            }
            float travel=Mathf.SmoothStep(0,1,Mathf.Clamp01(phase*1.45f));
            dot.position=rotate?center+Quaternion.AngleAxis(job.HintRotationDegrees*travel,anchor.up)*(anchor.right*.083f):center+offset*travel;
            dot.localScale=Vector3.one*.011f;
        }

        public void Stop()
        {
            job=null; anchor=null;
            if(track) track.enabled=false;
            if(ring) ring.enabled=false;
            if(dot) dot.gameObject.SetActive(false);
        }
        void OnDestroy() { if(ink) Destroy(ink); }
    }
}
