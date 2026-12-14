using UnityEngine;
using UnityEngine.Audio;

namespace Planetarium
{
    /// <summary>
    /// Фоновая музыка и звуки интерфейса. Приглушение музыки в режиме фокуса — переходом
    /// между снапшотами AudioMixer (Normal → Focus).
    /// </summary>
    public class PlanetariumAudio : MonoBehaviour
    {
        public AudioSource musicSource;
        public AudioSource sfxSource;
        public AudioMixerSnapshot normalSnapshot;
        public AudioMixerSnapshot focusSnapshot;

        public AudioClip hoverClip;
        public AudioClip selectClip;
        public AudioClip returnClip;
        public AudioClip panelClip;

        [Range(0f, 1f)] public float hoverVolume = 0.35f;
        [Range(0f, 1f)] public float selectVolume = 0.8f;
        [Range(0f, 1f)] public float returnVolume = 0.8f;
        [Range(0f, 1f)] public float panelVolume = 0.5f;
        public float duckTransition = 0.6f;
        public float musicFadeIn = 3f;

        float m_MusicTargetVolume;
        float m_MusicFade;

        void Start()
        {
            if (musicSource != null && musicSource.clip != null)
            {
                m_MusicTargetVolume = musicSource.volume;
                musicSource.volume = 0f;
                musicSource.loop = true;
                musicSource.Play();
            }
            if (normalSnapshot != null) normalSnapshot.TransitionTo(0f);
        }

        void Update()
        {
            if (musicSource == null || m_MusicFade >= 1f) return;
            m_MusicFade = Mathf.MoveTowards(m_MusicFade, 1f, Time.unscaledDeltaTime / musicFadeIn);
            musicSource.volume = m_MusicTargetVolume * m_MusicFade;
        }

        public void PlayHover() => Play(hoverClip, hoverVolume);
        public void PlaySelect() => Play(selectClip, selectVolume);
        public void PlayReturn() => Play(returnClip, returnVolume);
        public void PlayPanel() => Play(panelClip, panelVolume);

        public void SetDucked(bool ducked)
        {
            var snap = ducked ? focusSnapshot : normalSnapshot;
            if (snap != null) snap.TransitionTo(duckTransition);
        }

        void Play(AudioClip clip, float volume)
        {
            if (sfxSource != null && clip != null) sfxSource.PlayOneShot(clip, volume);
        }
    }
}
