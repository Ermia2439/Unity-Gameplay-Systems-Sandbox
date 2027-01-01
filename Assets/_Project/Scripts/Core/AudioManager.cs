using UnityEngine;

namespace Sandbox.Core
{
    [DisallowMultipleComponent]
    public sealed class AudioManager : MonoBehaviour
    {
        public enum Cue { Shot, Reload, DryFire, SurfaceImpact, Keycard, DoorOpen, DoorClose, BarrelExplosion }

        [SerializeField] private AudioClip shot;
        [SerializeField] private AudioClip reload;
        [SerializeField] private AudioClip dryFire;
        [SerializeField] private AudioClip surfaceImpact;
        [SerializeField] private AudioClip keycard;
        [SerializeField] private AudioClip doorOpen;
        [SerializeField] private AudioClip doorClose;
        [SerializeField] private AudioClip barrelExplosion;
        [SerializeField] private AudioClip[] footsteps = new AudioClip[0];
        [SerializeField, Min(1)] private int voiceCount = 24;

        private AudioSource[] voices;
        private int nextVoice;

        public float MasterVolume
        {
            get => AudioListener.volume;
            set => AudioListener.volume = Mathf.Clamp01(value);
        }

        private void Awake()
        {
            voices = new AudioSource[Mathf.Max(1, voiceCount)];
            for (int i = 0; i < voices.Length; i++)
            {
                var voice = new GameObject("SFX Voice").AddComponent<AudioSource>();
                voice.transform.SetParent(transform, false);
                voice.playOnAwake = false;
                voice.spatialBlend = 1f;
                voice.dopplerLevel = 0f;
                voice.rolloffMode = AudioRolloffMode.Linear;
                voices[i] = voice;
            }
        }

        public void Play(Cue cue, Vector3 position)
        {
            if (!isActiveAndEnabled)
                return;
            AudioClip clip = cue switch
            {
                Cue.Shot => shot,
                Cue.Reload => reload,
                Cue.DryFire => dryFire,
                Cue.SurfaceImpact => surfaceImpact,
                Cue.Keycard => keycard,
                Cue.DoorOpen => doorOpen,
                Cue.DoorClose => doorClose,
                Cue.BarrelExplosion => barrelExplosion,
                _ => null
            };
            if (cue == Cue.BarrelExplosion)
            {
                PlayClip(clip, position, 1f, Random.Range(0.96f, 1.04f), 28f, 150f, false, 0.35f);
                PlayClip(clip, position, 0.85f, 0.90f, 1f, 200f, false, 0f);
                return;
            }
            PlayClip(clip, position, cue == Cue.SurfaceImpact ? 0.65f : 1f,
                cue is Cue.Shot or Cue.SurfaceImpact ? Random.Range(0.95f, 1.05f) : 1f,
                cue == Cue.Shot ? 5f : 1.5f,
                cue == Cue.Shot ? 48f : 20f, false, 1f);
        }

        public void PlayFootstep(Vector3 position, float volume, ref int previous)
        {
            if (footsteps.Length == 0) return;
            bool exclude = previous >= 0 && previous < footsteps.Length && footsteps.Length > 1;
            int index = Random.Range(0, footsteps.Length - (exclude ? 1 : 0));
            if (exclude && index >= previous) index++;
            previous = index;
            PlayClip(footsteps[index], position, volume, Random.Range(0.93f, 1.07f), 1.2f, 13f, false);
        }

        private void PlayClip(AudioClip clip, Vector3 position, float volume, float pitch, float near, float far, bool logarithmic, float spatialBlend = 1f)
        {
            if (!isActiveAndEnabled || voices == null || clip == null)
                return;

            int index = nextVoice;
            for (int i = 0; i < voices.Length; i++)
            {
                int candidate = (nextVoice + i) % voices.Length;
                if (voices[candidate].isPlaying)
                    continue;
                index = candidate;
                break;
            }
            nextVoice = (index + 1) % voices.Length;
            AudioSource source = voices[index];
            source.Stop();
            source.transform.position = position;
            source.clip = clip;
            source.pitch = pitch;
            source.spatialBlend = Mathf.Clamp01(spatialBlend);
            source.minDistance = near;
            source.maxDistance = far;
            source.rolloffMode = logarithmic ? AudioRolloffMode.Logarithmic : AudioRolloffMode.Linear;
            source.volume = volume;
            source.Play();
        }
    }

    internal struct FootstepCadence
    {
        private float distance;
        private int lastPlusOne;

        public void Tick(AudioManager audio, Vector3 position, float traveled, float stride, float volume)
        {
            if (traveled <= 0f) { distance = 0f; return; }
            distance += traveled;
            if (audio == null || distance < stride) return;
            distance %= stride;
            int last = lastPlusOne - 1;
            audio.PlayFootstep(position, volume, ref last);
            lastPlusOne = last + 1;
        }
    }
}
