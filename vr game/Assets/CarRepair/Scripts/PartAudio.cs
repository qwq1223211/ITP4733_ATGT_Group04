using UnityEngine;

namespace CarRepair
{
    [DisallowMultipleComponent, RequireComponent(typeof(AudioSource))]
    public sealed class PartAudio : MonoBehaviour
    {
        public AudioClip grab, release, socketIn, socketOut, error, complete;
        AudioSource source;

        void Play(AudioClip clip)
        {
            if (!WorkshopAtmosphere.SoundEnabled) return;
            if (source == null) source = GetComponent<AudioSource>();
            if (clip != null && source.isActiveAndEnabled) source.PlayOneShot(clip);
        }

        public void PlayGrab() => Play(grab);
        public void PlayRelease() => Play(release);
        public void PlaySocketIn() => Play(socketIn);
        public void PlaySocketOut() => Play(socketOut);
        public int ErrorCount { get; private set; }
        public void PlayError()
        {
            ErrorCount++;
            Play(error);
        }
        public void PlayComplete() => Play(complete);
    }
}
