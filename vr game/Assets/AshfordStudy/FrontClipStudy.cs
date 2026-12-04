using UnityEngine;

namespace CarRepair.Studies
{
    [ExecuteAlways]
    public sealed class FrontClipStudy : MonoBehaviour
    {
        public enum View { Assembled, Exploded, AlternateBonnet }
        [SerializeField] View view;
        [SerializeField] Transform stock, alternate, left, right, grille;
        [SerializeField, HideInInspector] Vector3 bonnetMount, leftMount, rightMount, grilleMount;

        public void Bind(Transform first, Transform second, Transform wingL, Transform wingR, Transform grilleLamps)
        {
            stock=first; alternate=second; left=wingL; right=wingR; grille=grilleLamps;
            bonnetMount=first.localPosition; leftMount=left.localPosition;
            rightMount=right.localPosition; grilleMount=grille.localPosition;
            Show(View.Assembled);
        }

        public void Show(View next)
        {
            if (!stock || !alternate || !left || !right || !grille) return;
            view=next;
            bool exploded=next==View.Exploded;
            stock.gameObject.SetActive(next!=View.AlternateBonnet);
            alternate.gameObject.SetActive(next==View.AlternateBonnet);
            stock.localPosition=bonnetMount+(exploded?Vector3.up*.87f:Vector3.zero);
            alternate.localPosition=bonnetMount;
            left.localPosition=leftMount+(exploded?Vector3.left*.66f:Vector3.zero);
            right.localPosition=rightMount+(exploded?Vector3.right*.66f:Vector3.zero);
            grille.localPosition=grilleMount+(exploded?Vector3.forward*.85f:Vector3.zero);
        }

        void OnEnable() { Show(view); }
#if UNITY_EDITOR
        void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += RefreshPreview;
        }
        void RefreshPreview()
        {
            if(this && gameObject.scene.IsValid()) Show(view);
        }
#endif
        void OnGUI()
        {
            if(!Application.isPlaying) return;
            GUILayout.BeginArea(new Rect(18,Screen.height-55,470,40));
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("Assembled")) Show(View.Assembled);
            if(GUILayout.Button("Exploded")) Show(View.Exploded);
            if(GUILayout.Button("Alternate bonnet")) Show(View.AlternateBonnet);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
    }
}
