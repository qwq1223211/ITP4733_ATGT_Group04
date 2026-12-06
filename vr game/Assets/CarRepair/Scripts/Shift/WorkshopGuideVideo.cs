using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace CarRepair
{
    /// <summary>Plays the recorded air filter guide on the workshop display, with captions in the chosen language.</summary>
    public sealed class WorkshopGuideVideo : MonoBehaviour
    {
        public const string ClipPath = "Video/Tutorial_AirFilter";
        public const string CuePath = "Video/Tutorial_AirFilter.cues";

        [Serializable] sealed class Cue { public float t; public string en, zh; }
        [Serializable] sealed class CueFile { public List<Cue> cues = new List<Cue>(); }

        VideoPlayer player;
        RenderTexture feed;
        CueFile cues;
        int shown = -2;

        static bool clipChecked, clipExists;
        public static bool HasClip()
        {
            if (!clipChecked)
            {
                clipChecked = true;
                clipExists = Resources.Load<VideoClip>(ClipPath) != null;
            }
            return clipExists;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetClipCheck() { clipChecked = false; clipExists = false; }

        public bool Available { get; private set; }
        public Texture Feed => feed;
        public bool IsPlaying => player && player.isPlaying;
        public long Frame => player ? player.frame : 0;

        public void Initialize()
        {
            var clip = Resources.Load<VideoClip>(ClipPath);
            var text = Resources.Load<TextAsset>(CuePath);
            if (!clip) return;
            cues = text ? JsonUtility.FromJson<CueFile>(text.text) : new CueFile();
            feed = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "Guide video feed", filterMode = FilterMode.Bilinear };
            feed.Create();
            player = gameObject.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.VideoClip;
            player.clip = clip;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = feed;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            player.isLooping = false;
            player.skipOnDrop = true;
            player.Prepare();
            Available = true;
        }

        int CueIndex()
        {
            if (cues == null || cues.cues.Count == 0 || !player) return -1;
            double time = player.time;
            int index = -1;
            for (int i = 0; i < cues.cues.Count; i++) if (cues.cues[i].t <= time) index = i;
            return index;
        }

        /// <summary>The caption for the current moment, without consuming the change flag.</summary>
        public string PeekCaption
        {
            get
            {
                int index = CueIndex();
                if (index < 0) return "";
                var cue = cues.cues[index];
                return WorkshopLocale.Chinese ? cue.zh : cue.en;
            }
        }

        /// <summary>True once whenever the caption changed since the last call.</summary>
        public bool TakeCaptionChange()
        {
            int index = CueIndex();
            if (index == shown) return false;
            shown = index;
            return true;
        }

        public void Play()
        {
            if (!Available) return;
            shown = -2;
            player.time = 0;
            player.Play();
        }

        public void Restart() => Play();

        public void Stop()
        {
            if (!Available) return;
            player.Stop();
            shown = -2;
        }

        void OnDestroy()
        {
            if (player) player.Stop();
            if (feed) { feed.Release(); Destroy(feed); }
        }
    }
}
