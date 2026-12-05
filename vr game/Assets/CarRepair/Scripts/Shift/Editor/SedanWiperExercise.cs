#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace CarRepair.Editor
{
    public static class SedanWiperExercise
    {
        public static IEnumerator Run(WorkshopShift shop)
        {
            var job=(FirstSedanJob)shop.ActiveJob;
            var wiper=job.Wiper;
            var key=FirstSedanChecks.Find(wiper.transform,"Wiper control");
            var sweep=FirstSedanChecks.Find(wiper.transform,"Wiper sweep test");
            var mount=FirstSedanChecks.Find(wiper.transform,"Blade clip");
            var old=FirstSedanChecks.Find(wiper.transform,"Worn wiper blade").GetComponent<WorkshopGrab>();
            var rest=shop.Cart.Find("Wiper blade rest");
            var spare=FirstSedanChecks.Find(rest,"Replacement wiper blade").GetComponent<WorkshopGrab>();
            var space=shop.Player.RightHand.parent;
            var device=InputSystem.AddDevice<XRSimulatedController>();
            InputSystem.SetDeviceUsage(device,CommonUsages.RightHand);
            try
            {
                yield return Hand(key.position+Vector3.up*.24f,Quaternion.identity);
                yield return Press();
                yield return Press();
                yield return Hand(old.transform.position,Quaternion.identity);
                yield return Hand(old.transform.position,Quaternion.identity,true);
                if(!old.Held) throw new Exception("Wiper retainer did not release worn blade to grip.");
                var away=old.transform.position+Vector3.left*.32f+Vector3.up*.10f;
                yield return Hand(away,Quaternion.identity,true);
                yield return Hand(away,Quaternion.identity);
                if(old.transform.parent!=rest) throw new Exception("The removed blade did not return to the physical cart.");
                var sparePos=spare.transform.position;
                var spareRotation=spare.transform.rotation;
                yield return Hand(sparePos,spareRotation);
                yield return Hand(sparePos,spareRotation,true);
                if(!spare.Held) throw new Exception("Replacement blade could not be held.");
                yield return Hand(mount.position,mount.rotation,true);
                yield return Hand(mount.position,mount.rotation);
                if(spare.transform.parent!=mount) throw new Exception("Replacement blade did not seat at retainer.");
                yield return Press();
                yield return Press(sweep);
                yield return new WaitForSeconds(1.5f);
                if(!wiper.Complete || wiper.GetComponentsInChildren<LineRenderer>().Any(r=>r.name=="Drying streak" && r.enabled))
                    throw new Exception("Wet wipe did not clear the fitted glass.");
                Debug.Log("First sedan wiper passed: lift, release clip, remove, fit, lower and sweep.");
            }
            finally { InputSystem.RemoveDevice(device); }

            IEnumerator Hand(Vector3 p,Quaternion q,bool grip=false)
            {
                float until=Time.realtimeSinceStartup+.17f;
                int frames=0;
                do
                {
                    InputSystem.QueueStateEvent(device,new XRSimulatedControllerState {
                        isTracked=true,trackingState=3,devicePosition=space.InverseTransformPoint(p),
                        deviceRotation=Quaternion.Inverse(space.rotation)*q,grip=grip?1:0,
                        buttons=(ushort)(grip ? 1<<(int)ControllerButton.GripButton : 0)});
                    frames++;
                    yield return null;
                } while(frames<5 || Time.realtimeSinceStartup<until);
            }
            IEnumerator Press(Transform control=null)
            {
                var q=Quaternion.LookRotation(Vector3.down,Vector3.forward);
                Vector3 point=(control ? control : key).position-q*new Vector3(-.026f,-.012f,.111f);
                yield return Hand(point+Vector3.up*.25f,q);
                yield return Hand(point,q);
            }
        }
    }
}
#endif
