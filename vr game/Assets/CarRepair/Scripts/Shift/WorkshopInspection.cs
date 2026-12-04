using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

namespace CarRepair
{
    /// <summary>Copies visible workpiece surfaces into a separate layer for the nearby inspection monitor.</summary>
    public sealed class WorkshopInspection : MonoBehaviour
    {
        const int PreviewLayer = 30;
        readonly List<Renderer> originals = new List<Renderer>();
        readonly List<MeshRenderer> copies = new List<MeshRenderer>();
        readonly List<Mesh> baked = new List<Mesh>();
        readonly List<Renderer> layout = new List<Renderer>(), sampled = new List<Renderer>();
        readonly List<Material> sourceMaterials = new List<Material>(), copyMaterials = new List<Material>();
        WorkshopShift shift;
        void Awake() { shift=GetComponent<WorkshopShift>(); }
        Transform target, studio;
        Camera lens, spectator;
        RenderTexture feed;
        float nextFrame;
        int angle;
        public Texture Feed => feed;
        public bool Spectating => spectator && spectator.enabled;
        public bool ExtraDisplay => Display.displays.Length > 1 || XRSettings.isDeviceActive;
        Vector3 spectatorEye=new Vector3(3.8f,2.7f,-4.3f), spectatorTarget=new Vector3(-.45f,1f,.42f);

        public void Show(Transform workpiece)
        {
            Close();
            target = workpiece;
            if (!target) return;
            studio = WorkshopProps.Node(transform,"Inspection optics",Vector3.zero).transform;
            studio.position = new Vector3(850,850,850);
            var cameraObject = WorkshopProps.Node(studio,"Bench camera",Vector3.zero);
            lens = cameraObject.AddComponent<Camera>();
            lens.enabled = false;
            lens.stereoTargetEye = StereoTargetEyeMask.None;
            lens.GetUniversalAdditionalCameraData().allowXRRendering=false;
            lens.cullingMask = 1 << PreviewLayer;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color32(27,41,44,255);
            lens.orthographic = true;
            lens.nearClipPlane = .002f;
            lens.farClipPlane = 35f;
            lens.allowHDR = false;
            lens.allowMSAA = false;
            feed = new RenderTexture(512,320,16) { name="Workpiece inspection feed", antiAliasing=1 };
            feed.Create();
            lens.targetTexture = feed;
            workpiece.GetComponentsInChildren<Renderer>(true,layout);
            foreach (var src in layout)
            {
                if (src.GetComponent<TMPro.TMP_Text>() || src is ParticleSystemRenderer) continue;
                Mesh mesh = null;
                if (src is SkinnedMeshRenderer skin)
                {
                    mesh = new Mesh();
                    skin.BakeMesh(mesh);
                    baked.Add(mesh);
                }
                else if (src.TryGetComponent<MeshFilter>(out var filter)) mesh = filter.sharedMesh;
                if (!mesh) continue;
                var model = WorkshopProps.Node(studio,src.name,Vector3.zero);
                model.layer = PreviewLayer;
                model.AddComponent<MeshFilter>().sharedMesh = mesh;
                var copy = model.AddComponent<MeshRenderer>();
                copy.sharedMaterials = src.sharedMaterials;
                copy.shadowCastingMode = ShadowCastingMode.Off;
                originals.Add(src);
                copies.Add(copy);
            }
            angle = 0;
            nextFrame = 0;
            RefreshImage();
            GetComponent<WorkshopBoard>()?.SetFeed(feed);
        }

        public void SetAngle(int value) { angle = value; if (target) RefreshImage(); }
        void LateUpdate()
        {
            if (!lens || Time.unscaledTime < nextFrame) return;
            var current=shift && shift.ActiveJob ? shift.ActiveJob.InspectTarget : null;
            if(!current) { if(shift) shift.CloseInspect(); return; }
            current.GetComponentsInChildren<Renderer>(true,sampled);
            bool changed=current!=target || sampled.Count!=layout.Count;
            for(int i=0;!changed && i<sampled.Count;i++) changed=sampled[i]!=layout[i];
            if(changed) { int keep=angle; Show(current); SetAngle(keep); }
            else RefreshImage();
        }

        void RefreshImage()
        {
            nextFrame = Time.unscaledTime + .16f;
            var bounds = new Bounds(studio.position,Vector3.zero);
            bool any = false;
            for (int i=0;i<copies.Count;i++)
            {
                var src = originals[i];
                var dst = copies[i];
                dst.enabled = src && src.enabled && src.gameObject.activeInHierarchy;
                if (!dst.enabled) continue;
                dst.transform.SetPositionAndRotation(studio.position + (src.transform.position - target.position),src.transform.rotation);
                dst.transform.localScale = src.transform.lossyScale;
                src.GetSharedMaterials(sourceMaterials); dst.GetSharedMaterials(copyMaterials);
                bool changed=sourceMaterials.Count!=copyMaterials.Count;
                for(int j=0;!changed && j<sourceMaterials.Count;j++) changed=sourceMaterials[j]!=copyMaterials[j];
                if(changed) dst.SetSharedMaterials(sourceMaterials);
                if (any) bounds.Encapsulate(dst.bounds);
                else { any = true; bounds = dst.bounds; }
            }
            var direction = angle == 1 ? Vector3.up : angle == 2 ? target.right : (target.right + target.up*1.6f - target.forward*.7f).normalized;
            float radius = Mathf.Clamp(bounds.extents.magnitude,.04f,6f);
            lens.transform.position = bounds.center + direction * (radius * 2.5f + .3f);
            lens.transform.LookAt(bounds.center, angle == 1 ? Vector3.forward : Vector3.up);
            lens.orthographicSize = radius * 1.06f;
            lens.enabled = true;
        }

        void OnEnable() { RenderPipelineManager.endCameraRendering += AfterCamera; }
        void OnDisable() { RenderPipelineManager.endCameraRendering -= AfterCamera; Close(); }
        void AfterCamera(ScriptableRenderContext context,Camera cam)
        {
            if (cam == lens) lens.enabled = false;
        }

        public void Close()
        {
            if (lens) { lens.enabled = false; lens.targetTexture = null; }
            if (studio) { studio.gameObject.SetActive(false); Destroy(studio.gameObject); }
            foreach (var mesh in baked) if (mesh) Destroy(mesh);
            baked.Clear(); originals.Clear(); copies.Clear(); layout.Clear(); sampled.Clear();
            if (feed) { feed.Release(); Destroy(feed); }
            feed = null; studio = null; lens = null; target = null;
        }

        public void FrameStation(ServiceStation station,Transform bench,Transform bay)
        {
            bool workbench=station==ServiceStation.Bench;
            spectatorTarget=workbench?bench.position+Vector3.up*.15f : bay.position+Vector3.up*.88f;
            spectatorEye=workbench?spectatorTarget+new Vector3(1.2f,.84f,-1.3f):spectatorTarget+new Vector3(3.7f,1.55f,3.8f);
            if(spectator) { spectator.transform.position=spectatorEye; spectator.transform.LookAt(spectatorTarget); }
        }

        public void ToggleSpectator()
        {
            if (!ExtraDisplay) return;
            if (!spectator)
            {
                var point = WorkshopProps.Node(transform,"Workshop spectator camera",Vector3.zero);
                point.transform.position = spectatorEye;
                point.transform.LookAt(spectatorTarget);
                spectator = point.AddComponent<Camera>();
                spectator.stereoTargetEye = StereoTargetEyeMask.None;
                spectator.GetUniversalAdditionalCameraData().allowXRRendering=false;
                spectator.depth = Camera.main ? Camera.main.depth+10 : 10;
                spectator.targetDisplay = Display.displays.Length>1?1:0;
                spectator.fieldOfView = 57f;
                spectator.cullingMask &= ~(1 << PreviewLayer);
                spectator.enabled = false;
                if(spectator.targetDisplay==1) Display.displays[1].Activate();
            }
            spectator.enabled = !spectator.enabled;
        }
    }
}
