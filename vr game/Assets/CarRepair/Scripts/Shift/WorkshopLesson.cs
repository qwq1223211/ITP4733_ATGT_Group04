using UnityEngine;

namespace CarRepair
{
    public readonly struct WorkshopLesson
    {
        public readonly string Action, Reason, Next, Tag;
        public readonly Transform Focus, Destination;
        public readonly bool PreviewBracket, Validated;
        public readonly bool CartReady;
        public WorkshopLesson(string action,string reason,string next,Transform focus,string tag,bool cartReady=false,Transform destination=null,bool previewBracket=false,bool validated=false)
        {
            Action=action; Reason=reason; Next=next; Focus=focus; Tag=tag; CartReady=cartReady; Destination=destination; PreviewBracket=previewBracket; Validated=validated;
        }
    }
}
