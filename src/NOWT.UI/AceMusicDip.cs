using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// The game's music, which NO Aces High plays its squadrons' themes through, gets quieter while one of its recorded
    /// lines plays (<see cref="MusicDip"/>). The game fades each source from the volume it has, so that is put back before
    /// every step of it and lowered again after: fades, and a track that ends when it reaches silence, work as before.
    /// </summary>
    [HarmonyPatch(typeof(MusicManager), "Update")]
    internal static class AceMusicDip
    {
        private static readonly MusicDip dip = new MusicDip();
        private static readonly Lowered current = new Lowered(), fading = new Lowered();

        /// <summary>A source left at less than its own volume, until the next frame.</summary>
        private sealed class Lowered
        {
            private AudioSource source;
            private float own, set;

            public void Lower(AudioSource music, float gain)
            {
                source = null;
                if (gain >= 1f || !music || !music.isPlaying) return;
                source = music;
                own = music.volume;
                music.volume = own * gain;
                set = music.volume;
            }

            /// <summary>Puts the volume back, unless something else has set one since (a new track starts at its own).</summary>
            public void Restore()
            {
                if (source && Mathf.Approximately(source.volume, set)) source.volume = own;
                source = null;
            }
        }

        private static bool Prepare() => LoadedTypes.Find("NOAcesHigh.VoiceLines") != null;

        private static void Prefix()
        {
            current.Restore();
            fading.Restore();
        }

        private static void Postfix(AudioSource ___currentSource, AudioSource ___fadeSource)
        {
            float gain = dip.Step(AceVoice.LinePlaying && RadioVolume.Share > 0f, Time.unscaledDeltaTime);
            current.Lower(___currentSource, gain);
            fading.Lower(___fadeSource, gain);
        }
    }
}
