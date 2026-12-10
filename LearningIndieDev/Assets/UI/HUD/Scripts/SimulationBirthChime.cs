using System.Collections.Generic;
using UnityEngine;

namespace SaltyGame
{
    internal enum SimulationSound
    {
        Selection, Upgrade, Hunt, Success, Failure, Birth, Loss, Camouflage,
        HuntSucceeded, Hit, Block, Escape, MutationWorked, PhaseComplete,
    }

    internal static class SimulationSoundPalette
    {
        const int SampleRate = 11025;
        const float MinimumFieldCueSpacing = 0.45f;
        static readonly Dictionary<SimulationSound, AudioClip> cues = new Dictionary<SimulationSound, AudioClip>();
        static readonly Dictionary<SimulationSound, float> lastPlayedAt = new Dictionary<SimulationSound, float>();
        static float lastFieldCueAt = float.NegativeInfinity;
        static AudioClip ambience;
        static AudioClip music;

        public static void Play(GameObject owner, SimulationSound sound)
        {
            if (owner == null || !Application.isPlaying || AudioListener.volume <= 0f || AudioListener.pause) return;
            var now = Time.unscaledTime;
            var fieldCue = FieldPriority(sound) > 0;
            if ((lastPlayedAt.TryGetValue(sound, out var previous) && now - previous < MinimumSpacing(sound))
                || (fieldCue && now - lastFieldCueAt < MinimumFieldCueSpacing))
            {
                return;
            }
            var source = owner.GetComponent<AudioSource>();
            if (source == null)
            {
                source = owner.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.volume = 0.36f;
            }
            if (!cues.TryGetValue(sound, out var clip) || clip == null)
            {
                clip = CreateCue(sound);
                cues[sound] = clip;
            }
            source.PlayOneShot(clip);
            lastPlayedAt[sound] = now;
            if (fieldCue) lastFieldCueAt = now;
        }

        public static void StartBed(GameObject owner)
        {
            if (owner == null || !Application.isPlaying) return;
            if (owner.GetComponent<AudioSource>() == null)
            {
                var effects = owner.AddComponent<AudioSource>();
                effects.playOnAwake = false;
                effects.spatialBlend = 0f;
                effects.volume = 0.36f;
            }
            var bed = owner.transform.Find("Simulation Audio Bed");
            if (bed == null)
            {
                bed = new GameObject("Simulation Audio Bed").transform;
                bed.SetParent(owner.transform, false);
                StartLoop(bed.gameObject, ambience ??= CreateBed(false), 0.09f);
                StartLoop(bed.gameObject, music ??= Resources.Load<AudioClip>("Audio/CozyPond") ?? CreateBed(true), 0.32f);
            }
            foreach (var source in bed.GetComponents<AudioSource>())
                if (!source.isPlaying) source.Play();
        }

        public static void StopBed(GameObject owner)
        {
            var bed = owner == null ? null : owner.transform.Find("Simulation Audio Bed");
            if (bed == null) return;
            foreach (var source in bed.GetComponents<AudioSource>()) source.Stop();
        }

        static void StartLoop(GameObject owner, AudioClip clip, float volume)
        {
            var source = owner.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.loop = true;
            source.volume = volume;
            source.clip = clip;
        }

        internal static int FieldPriority(SimulationSound sound) => sound switch
        {
            SimulationSound.Loss => 9,
            SimulationSound.PhaseComplete => 8,
            SimulationSound.HuntSucceeded => 7,
            SimulationSound.MutationWorked => 6,
            SimulationSound.Camouflage => 5,
            SimulationSound.Escape or SimulationSound.Birth => 4,
            SimulationSound.Hit or SimulationSound.Block => 3,
            SimulationSound.Hunt => 2,
            _ => 0,
        };

        static float MinimumSpacing(SimulationSound sound) => sound switch
        {
            SimulationSound.Selection => 0.12f,
            SimulationSound.Upgrade => 0.25f,
            SimulationSound.Birth => 0.6f,
            SimulationSound.Camouflage => 0.8f,
            SimulationSound.Hunt or SimulationSound.Loss => 1.5f,
            SimulationSound.Success or SimulationSound.Failure or SimulationSound.PhaseComplete => 2f,
            _ => MinimumFieldCueSpacing,
        };

        static AudioClip CreateCue(SimulationSound sound)
        {
            if (sound == SimulationSound.Camouflage) return CreateCamouflageWhoosh();

            float[] notes;
            var noteLength = 0.16f;
            switch (sound)
            {
                case SimulationSound.Selection: notes = new[] { 880f }; noteLength = 0.13f; break;
                case SimulationSound.Upgrade: notes = new[] { 523.25f, 659.25f, 783.99f }; break;
                case SimulationSound.Hunt: notes = new[] { 587.33f, 440f }; noteLength = 0.085f; break;
                case SimulationSound.Birth: notes = new[] { 659.25f, 783.99f, 987.77f }; noteLength = 0.10f; break;
                case SimulationSound.Loss: notes = new[] { 349.23f, 293.66f }; noteLength = 0.12f; break;
                case SimulationSound.Success: notes = new[] { 523.25f, 659.25f, 783.99f, 1046.5f }; break;
                case SimulationSound.HuntSucceeded: notes = new[] { 293.66f, 329.63f }; noteLength = 0.10f; break;
                case SimulationSound.Hit: notes = new[] { 146.83f }; noteLength = 0.09f; break;
                case SimulationSound.Block: notes = new[] { 329.63f, 261.63f }; noteLength = 0.06f; break;
                case SimulationSound.Escape: notes = new[] { 440f, 659.25f }; noteLength = 0.08f; break;
                case SimulationSound.MutationWorked: notes = new[] { 659.25f, 987.77f }; noteLength = 0.11f; break;
                case SimulationSound.PhaseComplete: notes = new[] { 392f, 523.25f, 659.25f }; noteLength = 0.12f; break;
                default: notes = new[] { 392f, 329.63f, 261.63f }; break;
            }
            var gain = sound == SimulationSound.Loss ? 0.15f : FieldPriority(sound) > 0 ? 0.23f : 0.28f;
            var samples = new float[Mathf.CeilToInt(SampleRate * notes.Length * noteLength)];
            for (var i = 0; i < samples.Length; i++)
            {
                var time = i / (float)SampleRate;
                var note = Mathf.Min(notes.Length - 1, (int)(time / noteLength));
                var localTime = time - note * noteLength;
                var envelope = Mathf.Sin(Mathf.PI * localTime / noteLength);
                envelope *= envelope;
                samples[i] = envelope * gain * (Mathf.Sin(2f * Mathf.PI * notes[note] * localTime)
                    + Mathf.Sin(4f * Mathf.PI * notes[note] * localTime) * 0.14f);
            }
            var clip = AudioClip.Create("Field station " + sound, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        static AudioClip CreateCamouflageWhoosh()
        {
            var samples = new float[Mathf.CeilToInt(SampleRate * 0.28f)];
            uint noise = 8547391;
            var filtered = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var progress = i / (float)(samples.Length - 1);
                noise = unchecked(noise * 1664525u + 1013904223u);
                var sample = (noise >> 16) / 32767.5f - 1f;
                filtered = Mathf.Lerp(filtered, sample, Mathf.Lerp(0.58f, 0.13f, progress));
                var envelope = Mathf.Sin(Mathf.PI * Mathf.Pow(progress, 0.65f));
                samples[i] = filtered * envelope * envelope * 0.34f;
            }

            var clip = AudioClip.Create("Field station Camouflage", samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        static AudioClip CreateBed(bool melodic)
        {
            var samples = new float[SampleRate * 4];
            var notes = new[] { 261.63f, 329.63f, 392f, 329.63f, 293.66f, 349.23f, 392f, 523.25f };
            uint noise = 123456789;
            float wind = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var time = i / (float)SampleRate;
                if (melodic)
                {
                    var note = Mathf.Min(notes.Length - 1, (int)(time * 2f));
                    var localTime = time - note * 0.5f;
                    var envelope = Mathf.Exp(-7f * localTime) * Mathf.Sin(Mathf.PI * localTime / 0.5f);
                    samples[i] = envelope * Mathf.Sin(2f * Mathf.PI * notes[note] * localTime) * 0.22f;
                }
                else
                {
                    noise = unchecked(noise * 1664525u + 1013904223u);
                    wind = Mathf.Lerp(wind, ((noise >> 16) / 65535f) * 2f - 1f, 0.012f);
                    samples[i] = wind * (0.4f + 0.15f * Mathf.Sin(2f * Mathf.PI * time / 4f));
                }
            }
            var clip = AudioClip.Create(melodic ? "Forest Edge music" : "Forest Edge wind", samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }

}
