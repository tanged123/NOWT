using UnityEngine;
using UnityEngine.UI;

namespace NOWT.UI
{
    /// <summary>
    /// CNO-EVIL's tactical display (TSD) in the missile radar's place at the top right, while CNO-EVIL is on and
    /// its cockpit screens use the PortalMFD preset. The page is CNO-EVIL's own (a copy, as its HMD windows
    /// use), so it shows its tracks, threat rings and EM scan ring with its own data. It follows the range of
    /// a cockpit screen showing the TSD. Anything missing or failing and the missile radar comes back.
    /// </summary>
    internal class CnoTsdPanel
    {
        private const float Size = 200f, Scale = 1.25f; // built at 200, drawn at 250 so its small text stays readable
        private const float BgAlpha = 0.6f;

        private readonly RectTransform holder;
        private ModCompat.CnoEvil.TsdPage page;
        private float nextTick;

        public CnoTsdPanel(RectTransform parent)
        {
            holder = Ui.Place(Ui.Rect("CnoTsd", parent), new Vector2(0.5f, 1), new Vector2(0.5f, 1), Vector2.zero, new Vector2(Size, Size));
            holder.localScale = new Vector3(Scale, Scale, 1f);
            holder.gameObject.SetActive(false);
        }

        /// <summary>Shows and ticks the TSD; false when it can't show (then the missile radar should).</summary>
        public bool Update(Aircraft ac)
        {
            object portal = Plugin.Cfg.HudCnoTsd.Value ? ModCompat.CnoEvil.PortalFor(ac) : null;
            if (page != null && (page.Broken || page.Portal != portal)) Drop();
            if (portal == null) { Hide(); return false; }

            float now = Time.time;
            if (page == null)
            {
                page = ModCompat.CnoEvil.CreateTsd(portal, holder, Size, Size);
                if (page == null || page.Root == null) { Drop(); Hide(); return false; }
                Image bg = page.Root.Find("Bg")?.GetComponent<Image>();
                if (bg != null) bg.color = new Color(0f, 0f, 0f, BgAlpha); // see-through, like the rest of the HUD
                page.Show();
                page.Tick(now);
                nextTick = now + 0.1f;
            }
            if (!holder.gameObject.activeSelf) holder.gameObject.SetActive(true);
            if (now >= nextTick)
            {
                nextTick = now + 0.1f;
                page.Tick(now);
            }
            page.FrameTick();
            if (page.Broken) { Drop(); Hide(); return false; }
            return true;
        }

        private void Hide()
        {
            if (holder.gameObject.activeSelf) holder.gameObject.SetActive(false);
        }

        private void Drop()
        {
            try { page?.Dispose(); }
            catch (System.Exception e) { Plugin.Log.LogWarning($"CNO-EVIL TSD cleanup: {e.Message}"); }
            page = null;
        }
    }
}
