using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace CarRepair
{
    public abstract class FleetFixture : WorkshopJob
    {
        protected WorkshopShift shift;
        protected static readonly Color Iron = new Color32(57,69,72,255);
        protected static readonly Color Recess = new Color32(34,40,39,255);
        protected static readonly Color Alloy = new Color32(176,185,176,255);
        protected static readonly Color Amber = new Color32(223,154,59,255);
        protected static readonly Color Teal = new Color32(56,132,124,255);
        protected static readonly Color Red = new Color32(163,70,51,255);
        protected static readonly Color Green = new Color32(110,202,135,255);
        readonly List<GameObject> owned = new List<GameObject>();

        Transform actionSign;
        TextMeshPro actionText;
        protected abstract string ActionText(Transform target);

        protected void LateUpdate()
        {
            // Match Car #1's discovery flow: let the player explore and diagnose faults physically inside
            // the vehicle without spoiling every step; show the floating target tag only when help is requested (X/A or Show me).
            var target=shift && !shift.Paused && !shift.PanelOpen && shift.ShowingHint ? HintAnchor : null;
            var head=shift && shift.Player ? shift.Player.Head : null;
            if (!target || !head)
            {
                if (actionSign) actionSign.gameObject.SetActive(false);
                return;
            }
            // Hide the floating action tag when either hand is right over the target so it never obscures buttons.
            bool handNear = (shift.Player.LeftHand && Vector3.Distance(shift.Player.LeftHand.position, target.position) < .11f) ||
                (shift.Player.RightHand && Vector3.Distance(shift.Player.RightHand.position, target.position) < .11f);
            if (handNear)
            {
                if (actionSign) actionSign.gameObject.SetActive(false);
                return;
            }
            if (!actionSign)
            {
                actionSign=Own(transform,"Part action",Vector3.zero);
                var plate=Box(actionSign,"Action plate",Vector3.zero,V(.178f,.032f,.003f),WorkshopMenuStyle.Inset);
                plate.layer=2;
                plate.GetComponent<Collider>().enabled=false;
                plate.GetComponent<Renderer>().shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                var accent=Box(actionSign,"Action bar",V(0,.0155f,-.001f),V(.178f,.003f,.003f),WorkshopMenuStyle.TealAccent);
                accent.layer=2;
                accent.GetComponent<Collider>().enabled=false;
                accent.GetComponent<Renderer>().shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                var marker=Box(actionSign,"Target marker",V(0,-.019f,0),V(.009f,.009f,.003f),Amber);
                marker.layer=2;
                marker.transform.localRotation=Quaternion.Euler(0,0,45);
                marker.GetComponent<Collider>().enabled=false;
                marker.GetComponent<Renderer>().shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                actionText=Text(actionSign,"",V(0,-.001f,-.0025f),.017f);
                actionText.fontStyle=FontStyles.Bold;
                actionText.color=WorkshopMenuStyle.Paper;
                WorkshopLocale.Apply(actionText);
            }
            actionSign.gameObject.SetActive(true);
            var forward=target.position-head.position;
            if (forward.sqrMagnitude<.0001f) return;
            // Hover cleanly ABOVE the control (no forward intrusion toward face/hand) so it never blocks clicking.
            actionSign.position=target.position+Vector3.up*.112f-forward.normalized*.012f;
            actionSign.rotation=Quaternion.LookRotation(actionSign.position-head.position,Vector3.up);
            SetLocalizedText(actionText,WorkshopMenuText.Display(ActionText(target)));
        }

        protected static void SetLocalizedText(TextMeshPro label,string text)
        {
            var font=WorkshopLocale.Chinese && WorkshopLocale.ChineseFont ?
                WorkshopLocale.ChineseFont : TMP_Settings.defaultFontAsset;
            if(font && label.font!=font) label.font=font;
            if(label.text!=text) label.text=text;
        }

        protected static Vector3 V(float x,float y,float z) => new Vector3(x,y,z);
        protected static Transform Node(Transform parent,string name, Vector3 p) => WorkshopProps.Node(parent,name,p).transform;
        protected Transform Own(Transform parent,string name,Vector3 p)
        {
            var node = Node(parent,name,p);
            owned.Add(node.gameObject);
            return node;
        }

        protected virtual void OnDisable()
        {
            for (int i=owned.Count-1;i>=0;i--)
                if (owned[i]) { owned[i].SetActive(false); Destroy(owned[i]); }
            owned.Clear();
        }

        protected static GameObject Box(Transform p,string name,Vector3 at,Vector3 size,Color color) =>
            WorkshopProps.Box(p,name,at,size,color);
        protected static GameObject Disc(Transform p,string name,Vector3 at,float diameter,float depth,Color color)
        {
            var g=WorkshopProps.Cylinder(p,name,at,V(diameter,depth*.5f,diameter),color);
            g.transform.localRotation=Quaternion.Euler(90,0,0);
            return g;
        }
        protected static Transform Rod(Transform parent,string name,Vector3 a,Vector3 b,float width,float height,Color color)
        {
            var rod=Box(parent,name,(a+b)*.5f,V(width,height,(b-a).magnitude),color).transform;
            rod.localRotation=Quaternion.LookRotation(b-a);
            return rod;
        }
        protected static TextMeshPro Text(Transform p,string s,Vector3 at,float height) => WorkshopProps.Label(p,s,at,height);
        protected static void Tint(GameObject g,Color c) => g.GetComponent<Renderer>().sharedMaterial=WorkshopProps.Finish(c);
        protected static GameObject Key(Transform p,string name,Vector3 at,Vector3 size,Color color,Action action)
        {
            var go=Box(p,name,at,size,color);
            WorkshopProps.Button(go,action);
            return go;
        }
        protected static WorkshopGrab Pickable(Transform root,Collider grip,Action<WorkshopGrab> released)
        {
            // XRI builds its collider registration in OnEnable. Keep separately operable child controls out.
            root.gameObject.SetActive(false);
            var g=WorkshopProps.Grab(root.gameObject,released);
            g.colliders.Clear();
            g.colliders.Add(grip);
            root.gameObject.SetActive(true);
            return g;
        }
        protected static float Distance(Transform a,Transform b) => Vector3.Distance(a.position,b.position);
        protected void Click(Transform at) { if (shift.Player) shift.Player.Pulse(at,.29f,.04f); }
        protected void Fail(string key,string explanation) => shift.ReportAttempt(key,explanation);

    }

    // A stationary control uses the wrist and hand position, and never continues a gesture across tracking loss.
    internal sealed class FleetTurn
    {
        readonly XRSimpleInteractable grip;
        readonly Transform axis;
        Transform lastHand;
        Quaternion previous;
        Vector3 previousOffset;
        int epoch;

        internal FleetTurn(GameObject handle,Transform axis)
        {
            this.axis=axis;
            grip=handle.AddComponent<XRSimpleInteractable>();
        }
        internal bool Held => grip && grip.isSelected;
        internal float Read(WorkshopPlayer player)
        {
            if (!Held || !player) { lastHand=null; return 0; }
            var hand=grip.interactorsSelecting[0].transform;
            if (!player.HandOperational(hand)) { lastHand=null; return 0; }
            var normal=axis.forward;
            var offset=Vector3.ProjectOnPlane(hand.position-axis.position,normal);
            float delta=0;
            if (hand==lastHand && epoch==player.TrackingEpoch)
            {
                var diff=hand.rotation*Quaternion.Inverse(previous);
                diff.ToAngleAxis(out float angle,out var direction);
                if (angle>180) angle-=360;
                float twist=direction.sqrMagnitude>.0001f ? angle*Vector3.Dot(direction,normal) : 0;
                float orbit=offset.magnitude>.055f && previousOffset.magnitude>.055f ?
                    Vector3.SignedAngle(previousOffset,offset,normal) : 0;
                delta=Mathf.Clamp(Mathf.Abs(orbit)>Mathf.Abs(twist)?orbit:twist,-35,35);
            }
            lastHand=hand; epoch=player.TrackingEpoch; previous=hand.rotation; previousOffset=offset;
            return delta;
        }
    }
}
