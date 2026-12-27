using System;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Air refuelling guidance from the Mercator Family mod, three lines above the speed at (310, 418): the hose or boom and
    /// what to do, the gap and closing speed, then the fuel flow. The mod writes it beside the game's fuel gauge, which
    /// <see cref="GameHudHider"/> hides, so it is asked for the same text here. The mod speaks for the Vortex's
    /// buddy pods as well when both are installed. Hidden while there is nothing to say.
    /// </summary>
    internal class RefuelCue
    {
        private const float X = 310, Y = 418, W = 240, H = 66, Size = 15;
        private const float HeliX = 430, HeliY = 306; // over a helicopter's altimeter, which takes the room beside its speed
        private const float Every = 0.08f;           // seconds between readings, the mod's own pace

        private readonly TextMeshProUGUI label;
        private readonly Guide guide = new Guide();
        private float next;
        private bool? heli;

        public RefuelCue(Transform parent)
        {
            label = HudB.Label(HudB.ScreenBox(parent, "Refuel", X, Y, W, H), "Text", Size, TextAlignmentOptions.BottomLeft);
            Ui.Fill(label.rectTransform, 0, 0, 0, 0);
            Show(false);
        }

        private RectTransform Root => (RectTransform)label.transform.parent;

        public void Update(Aircraft ac)
        {
            if (!guide.Ready || !Plugin.Cfg.HudHideGameFlight.Value) { Show(false); return; }
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + Every;
            string text = guide.Read(ac);
            Show(text.Length > 0);
            if (text.Length == 0) return;
            if (heli != HeliHud.Active)
            {
                heli = HeliHud.Active;
                Root.anchoredPosition = heli == true ? new Vector2(HeliX, -HeliY) : new Vector2(X, -Y);
            }
            Ui.SetText(label, text);
        }

        private void Show(bool on)
        {
            if (Root.gameObject.activeSelf != on) Root.gameObject.SetActive(on);
        }

        /// <summary>
        /// The mod's own writer of the text (JP.MercatorVtol.RefuelHud, from 0.1.5), on an object that never runs: only its
        /// text is wanted, for the aircraft it is told. Older versions draw their text themselves.
        /// </summary>
        private sealed class Guide
        {
            private const string Writer = "JP.MercatorVtol.RefuelHud";

            private readonly FieldInfo plane;
            private readonly Func<string> guidance;
            private readonly Func<string, string> compact;
            private readonly Component writer;
            private Aircraft reading;

            public bool Ready { get; private set; }

            public Guide()
            {
                Type type = LoadedTypes.Find(Writer);
                if (type == null) return;
                try
                {
                    plane = AccessTools.DeclaredField(type, "plane");
                    MethodInfo say = AccessTools.DeclaredMethod(type, "Guidance"), cut = AccessTools.DeclaredMethod(type, "Compact");
                    if (plane == null || say == null || cut == null) throw new MissingMemberException(Writer);
                    var holder = new GameObject("NOWT.RefuelGuide");
                    holder.SetActive(false);
                    UnityEngine.Object.DontDestroyOnLoad(holder);
                    writer = holder.AddComponent(type);
                    guidance = (Func<string>)Delegate.CreateDelegate(typeof(Func<string>), writer, say);
                    compact = (Func<string, string>)Delegate.CreateDelegate(typeof(Func<string, string>), cut);
                    Ready = true;
                    Plugin.Log.LogInfo("HUD: air refuelling guidance comes from the Mercator Family mod.");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"HUD: no air refuelling guidance, the Mercator Family mod has changed: {e.Message}");
                }
            }

            /// <summary>The text for this aircraft; empty when it isn't refuelling.</summary>
            public string Read(Aircraft ac)
            {
                try
                {
                    if (reading != ac)
                    {
                        reading = ac;
                        plane.SetValue(writer, ac);
                    }
                    string text = guidance();
                    return string.IsNullOrWhiteSpace(text) ? "" : compact(text).Trim();
                }
                catch (Exception e)
                {
                    Ready = false;
                    Plugin.Log.LogWarning($"HUD: air refuelling guidance turned off after an error: {e}");
                    return "";
                }
            }
        }
    }
}
