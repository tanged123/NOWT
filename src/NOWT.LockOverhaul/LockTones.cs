using System;
using UnityEngine;

namespace NOWT.LockOverhaul
{
    /// <summary>
    /// The lock tones, synthesized at startup, no sound files:
    ///   Searching  - raspy 220 Hz growl with a 30 Hz rattle (1 s seamless loop);
    ///   Locked     - 1200 Hz beep, 40 ms on / 30 ms off (1.05 s loop);
    ///   Distracted - wobbling, overdriven buzz with stuttering beeps (flares, 1.5 s loop).
    /// One looping source per tone on the game's interface mixer; only the wanted one plays.
    /// </summary>
    internal static class LockTones
    {
        public enum Tone { None, Searching, Locked, Distracted }

        private const int SR = 44100;
        private static GameObject host;
        private static AudioSource searching, locked, distracted;
        private static bool mixerSet;
        private static Tone playing;

        public static void Play(Tone tone)
        {
            if (host == null) Build();
            if (!mixerSet) TrySetMixer();
            float vol = Plugin.Cfg.ToneVolume.Value;
            Set(searching, tone == Tone.Searching, vol);
            Set(locked, tone == Tone.Locked, vol);
            Set(distracted, tone == Tone.Distracted, vol);
            playing = tone;
        }

        public static void Stop()
        {
            if (host == null || playing == Tone.None) return;
            Play(Tone.None);
        }

        /// <summary>A short "no" when Fire finds nothing to lock.</summary>
        public static void Error()
        {
            try
            {
                var ga = GameAssets.i;
                if (ga != null && ga.errorTone != null) SoundManager.PlayInterfaceOneShot(ga.errorTone);
            }
            catch (Exception) { /* game assets not loaded yet: no sound */ }
        }

        private static void Set(AudioSource s, bool on, float vol)
        {
            s.volume = vol;
            if (on && !s.isPlaying) { s.time = 0f; s.Play(); }
            else if (!on && s.isPlaying) s.Stop();
        }

        private static void Build()
        {
            host = new GameObject("NOWT.LockTones");
            UnityEngine.Object.DontDestroyOnLoad(host);
            searching = Source("lock_searching", Buzz());
            locked = Source("lock_locked", Beep());
            distracted = Source("lock_distracted", FlareInterrupt());
        }

        private static void TrySetMixer()
        {
            try
            {
                var sm = SoundManager.i;
                if (sm == null || sm.InterfaceMixer == null) return;
                searching.outputAudioMixerGroup = locked.outputAudioMixerGroup = distracted.outputAudioMixerGroup = sm.InterfaceMixer;
                mixerSet = true;
            }
            catch (Exception) { /* sound manager not loaded yet: try again next time */ }
        }

        private static AudioSource Source(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, SR, false);
            clip.SetData(data, 0);
            var s = host.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.dopplerLevel = 0f;
            s.ignoreListenerPause = false;
            return s;
        }

        // ---- synthesis -------------------------------------------------------------------------

        private const float TwoPi = Mathf.PI * 2f;

        private static float BuzzAt(double t)
        {
            double p = TwoPi * 220.0 * t, tone = 0;
            for (int k = 1; k <= 8; k++) tone += Math.Sin(k * p) / k;
            return (float)(tone * (0.65 + 0.35 * Math.Sin(TwoPi * 30.0 * t)));
        }

        private static float BeepAt(double t)
        {
            double p = TwoPi * 1200.0 * t;
            return (float)(Math.Sin(p) + 0.3 * Math.Sin(3 * p));
        }

        private static float Gate(double ph, double on)
        {
            if (ph < 0 || ph >= on) return 0f;
            const double edge = 0.004; // 4 ms fades, no clicks
            return (float)Math.Min(1.0, Math.Min(ph / edge, (on - ph) / edge));
        }

        private static float[] Buzz()
        {
            var s = new float[SR];
            for (int i = 0; i < s.Length; i++) s[i] = BuzzAt((double)i / SR);
            return Normalize(s);
        }

        private static float[] Beep()
        {
            var s = new float[(int)(SR * 1.05)];
            for (int i = 0; i < s.Length; i++)
            {
                double t = (double)i / SR;
                s[i] = BeepAt(t) * Gate(t % 0.07, 0.04);
            }
            return Normalize(s);
        }

        private static float[] FlareInterrupt()
        {
            var rng = new System.Random(7);
            const double len = 1.5;
            var gates = new System.Collections.Generic.List<(double a, double b)>();
            for (double t = 0; t < len;)
            {
                double on = 0.02 + rng.NextDouble() * 0.03, gap = 0.02 + rng.NextDouble() * 0.07;
                gates.Add((t, t + on));
                t += on + gap;
            }
            var s = new float[(int)(SR * len)];
            double phase = 0;
            int gi = 0;
            for (int i = 0; i < s.Length; i++)
            {
                double t = (double)i / SR;
                double f = 220 + 35 * Math.Sin(TwoPi * 9 * t) + 20 * Math.Sin(TwoPi * 23 * t);
                phase += TwoPi * f / SR;
                double bz = 0;
                for (int k = 1; k <= 8; k++) bz += Math.Sin(k * phase) / k;
                bz *= 0.6 + 0.4 * Math.Sin(TwoPi * 30 * t);
                while (gi < gates.Count && t > gates[gi].b) gi++;
                float g = gi < gates.Count ? Gate(t - gates[gi].a, gates[gi].b - gates[gi].a) : 0f;
                double x = 1.0 * bz + 0.45 * BeepAt(t) * g;
                x = Math.Tanh(2.2 * x);       // overdrive
                x = Math.Round(x * 10) / 10;  // light bit-crush for grit
                s[i] = (float)x;
            }
            int fade = SR / 100;
            for (int i = 0; i < fade; i++) { float k = (float)i / fade; s[i] *= k; s[s.Length - 1 - i] *= k; }
            return Normalize(s);
        }

        private static float[] Normalize(float[] s)
        {
            float peak = 0f;
            foreach (float x in s) peak = Mathf.Max(peak, Mathf.Abs(x));
            if (peak > 0f) for (int i = 0; i < s.Length; i++) s[i] = s[i] / peak * 0.8f;
            return s;
        }
    }
}
