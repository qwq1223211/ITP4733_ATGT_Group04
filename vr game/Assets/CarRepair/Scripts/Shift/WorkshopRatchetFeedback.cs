using TMPro;
using UnityEngine;

namespace CarRepair
{
    internal sealed class WorkshopRatchetFeedback : MonoBehaviour
    {
        TextMeshPro label;
        LineRenderer arrow, leader;
        Material ink;
        float labelSide;
        int lastSample=-10;
        Transform lastSocket;
        bool playtest;
        void Awake() { playtest=System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-workshop-playtest")>=0; }
        const int ArcPoints=13;

        internal void Show(Transform socket,Transform tip,Transform eye,string message,float sweep,Transform point=null,
            Vector3? sweepAxis=null,bool showLabel=true)
        {
            if (!label)
            {
                label=WorkshopProps.Label(transform,"",Vector3.zero,.023f);
                label.name="Ratchet contact feedback";
                ink=new Material(Resources.Load<Material>("WorkshopDisplayInk"));
                ink.color=WorkshopMenuStyle.Amber;
                arrow=Line("Ratchet swing arc",.005f,ArcPoints+3);
                leader=Line("Socket pointer",.0016f,2);
            }
            lastSample=Time.frameCount;
            var up=sweepAxis ?? socket.up;
            var pivot=socket.position+up*.034f;
            var view=pivot-eye.position;
            var side=Vector3.Cross(Vector3.up,view).normalized;
            if(side.sqrMagnitude<.5f) side=eye.right;
            if(socket!=lastSocket || (showLabel && !label.gameObject.activeSelf))
                labelSide=Vector3.Dot(tip.right,side)>.25f ? -1f : 1f;
            side*=labelSide;
            label.transform.position=pivot+Vector3.up*.12f+side*.125f;
            leader.enabled=showLabel;
            leader.SetPosition(0,label.transform.position-Vector3.up*.017f);
            leader.SetPosition(1,point ? point.position : pivot+side*.016f);
            label.transform.rotation=Quaternion.LookRotation(label.transform.position-eye.position,Vector3.up);
            if(label.text!=message || socket!=lastSocket)
            {
                label.text=message??"";
                WorkshopLocale.Apply(label);
                label.color=WorkshopMenuStyle.Paper;
                lastSocket=socket;
                if(playtest) Debug.Log("Ratchet | "+socket.name+" | "+message);
            }
            label.gameObject.SetActive(showLabel);
            // Put the motion cue beside the socket, clear of the glove and the handle.
            Vector3 radial=Vector3.ProjectOnPlane(side,up).normalized;
            if(radial.sqrMagnitude<.5f) radial=Vector3.ProjectOnPlane(tip.right,up).normalized;
            radial=Quaternion.AngleAxis(-32f*Mathf.Sign(sweep),up)*radial;
            pivot+=up*.073f;
            arrow.enabled=sweep!=0 && radial.sqrMagnitude>.5f;
            if(!arrow.enabled) return;
            Vector3 end=Vector3.zero;
            for(int i=0;i<ArcPoints;i++)
            {
                Vector3 spoke=Quaternion.AngleAxis(sweep*i/(ArcPoints-1),up)*radial;
                end=pivot+spoke*.105f;
                arrow.SetPosition(i,end);
            }
            Vector3 outward=(end-pivot).normalized;
            Vector3 back=-Vector3.Cross(up,outward)*Mathf.Sign(sweep)*.014f;
            arrow.SetPosition(ArcPoints,end+back+outward*.007f);
            arrow.SetPosition(ArcPoints+1,end);
            arrow.SetPosition(ArcPoints+2,end+back-outward*.007f);
        }

        LineRenderer Line(string title,float width,int points)
        {
            var line=WorkshopProps.Node(transform,title,Vector3.zero).AddComponent<LineRenderer>();
            line.useWorldSpace=true;
            line.sharedMaterial=ink;
            line.widthMultiplier=width;
            line.positionCount=points;
            line.numCapVertices=3;
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows=false;
            return line;
        }

        void OnDestroy() { if(ink) Destroy(ink); }

        void LateUpdate()
        {
            if(label && Time.frameCount-lastSample>1)
            {
                label.gameObject.SetActive(false);
                leader.enabled=arrow.enabled=false;
            }
        }
    }
}
