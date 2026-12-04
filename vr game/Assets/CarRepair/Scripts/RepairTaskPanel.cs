using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CarRepair
{
    [DisallowMultipleComponent]
    public sealed class RepairTaskPanel : MonoBehaviour
    {
        [SerializeField] RepairTask task;
        [SerializeField] TMP_Text[] labels;
        [SerializeField] Image[] highlights;
        [SerializeField] GameObject[] checks;
        [SerializeField] GameObject completed;
        [SerializeField] TMP_Text instructions;
        [SerializeField] TMP_Text marker;
        [SerializeField] PartSocket socket;
        [SerializeField] BoxCollider hoodLatch;
        [SerializeField] BoxCollider discardTray;

        static readonly Color Done = new Color32(161, 176, 175, 255);
        static readonly Color Pending = new Color32(210, 222, 221, 255);
        static readonly string[] Instructions =
        {
            "Use grip on the yellow latch at the front of the car.",
            "Grip the cracked valve cover and release it over the marked tray.",
            "Pick up the new cover. Release it over the empty mount.",
            "Use grip on the front latch again to close the hood.",
            "Repair complete. The new valve cover is installed."
        };

        static readonly string[] StepNames = {
            "1/4  Open the hood", "2/4  Remove the damaged cover",
            "3/4  Fit the replacement cover", "4/4  Close the hood"
        };
        Camera viewer;

        public void Bind(RepairTask target, TMP_Text[] rowLabels, Image[] rowHighlights,
                         GameObject[] rowChecks, GameObject completion)
        {
            if (task != null) task.StateChanged -= Refresh;
            task = target;
            labels = rowLabels;
            highlights = rowHighlights;
            checks = rowChecks;
            completed = completion;
            if (isActiveAndEnabled && task != null) task.StateChanged += Refresh;
            Refresh();
        }

        public void BindGuide(TMP_Text details, TMP_Text targetMarker, PartSocket coverSocket,
                              BoxCollider latch, BoxCollider scrapTray)
        {
            instructions = details;
            marker = targetMarker;
            socket = coverSocket;
            hoodLatch = latch;
            discardTray = scrapTray;
            Refresh();
        }

        void OnEnable()
        {
            if (task == null) return;
            task.StateChanged += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            if (task != null) task.StateChanged -= Refresh;
            HideMarker();
        }

        void Refresh()
        {
            if (task == null || labels == null || completed == null) return;
            int current = (int)task.Current;
            for (int i = 0; i < labels.Length; i++)
            {
                labels[i].color = i < current ? Done : i == current ? Color.white : Pending;
                labels[i].fontStyle = i == current ? FontStyles.Bold : FontStyles.Normal;
                highlights[i].enabled = i == current;
                checks[i].SetActive(i < current);
            }
            completed.SetActive(task.IsComplete);
            if (instructions != null) instructions.text = task.IsComplete
                ? "Valve cover fitted. Hood closed.\n"+task.ResultText+"\nPress A to repair again."
                : Instructions[current];
        }

        internal void HideMarker()
        {
            if (marker) marker.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (!marker || !task || !socket || task.IsComplete)
            {
                HideMarker();
                return;
            }

            Collider target=hoodLatch;
            if (task.Current==RepairTask.Step.RemoveCover)
                target=socket.DamagedPart ? socket.DamagedPart.Shape : null;
            else if (task.Current==RepairTask.Step.InstallCover)
                target=socket.GetComponent<BoxCollider>();
            if (!target || !target.enabled || !target.gameObject.activeInHierarchy)
            {
                HideMarker();
                return;
            }

            if (!marker.fontSharedMaterial && marker.font) marker.fontSharedMaterial=marker.font.material;
            var bounds=target.bounds;
            float bob=.03f*Mathf.Sin(Time.time*2f*Mathf.PI/1.5f);
            var position=new Vector3(bounds.center.x,bounds.max.y+.11f+bob,bounds.center.z);
            marker.transform.position=position;
            if (!viewer) viewer=Camera.main;
            if (viewer && (position-viewer.transform.position).sqrMagnitude>.0001f)
                marker.transform.rotation=Quaternion.LookRotation(position-viewer.transform.position,Vector3.up);
            string caption=StepNames[(int)task.Current];
            if (marker.text!=caption) marker.text=caption;
            if (!marker.gameObject.activeSelf) marker.gameObject.SetActive(true);
        }
    }
}
