using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// KaceyTronic RWR's scope in the missile radar's place at the top right, and its billboard (TGT / MSL / SEEN /
    /// HI-LO lights) left of it, under the altitude block. The panels stay on the game's HUD canvas where the RWR
    /// built them; each frame, after the RWR has placed them from its own settings, they are moved and scaled onto
    /// slots here. Both canvases are screen-space overlays, so a world position is a screen position on either.
    /// Nothing is kept between frames: once this stops (setting off, RWR missing, NOWT's HUD off) the RWR puts its
    /// panels back where its own settings say on its next frame.
    /// </summary>
    internal class KaceyRwrSlot
    {
        // Slots, in the missile radar card's units (220 x 260, top-left origin). The scope sits under the header
        // line, as wide as the card; the billboards sit left of the card, their tops level with the altitude
        // block's bottom (FlightDataPanel: altitude at y 80, 110 tall, the card's top is 16).
        private const float HeaderH = 44f, ScopeSize = 216f;
        private const float BillboardGap = 12f, BillboardTop = 80f + 110f + 12f - 16f;
        private const float BillboardW = 220f, BillboardH = 220f * 110f / 260f; // the RWR's full billboard is 260 x 110
        private const float CompactW = 80f, CompactH = 80f * 136f / 90f;      // its compact one is 90 x 136

        private readonly RectTransform scopeSlot, billboardSlot, compactSlot;
        private readonly Vector3[] corners = new Vector3[4];

        public KaceyRwrSlot(RectTransform card, float cardWidth)
        {
            // All anchored to the card's top-left; the pivot says which point of the slot the position names.
            scopeSlot = Slot(card, "KaceyRwrScope", new Vector2(0.5f, 1f), new Vector2(cardWidth / 2f, -HeaderH), ScopeSize, ScopeSize);
            billboardSlot = Slot(card, "KaceyRwrBillboard", new Vector2(1f, 1f), new Vector2(-BillboardGap, -BillboardTop), BillboardW, BillboardH);
            compactSlot = Slot(card, "KaceyRwrCompact", new Vector2(1f, 1f), new Vector2(-BillboardGap, -BillboardTop), CompactW, CompactH);
        }

        private static RectTransform Slot(RectTransform card, string name, Vector2 pivot, Vector2 pos, float w, float h) =>
            Ui.Place(Ui.Rect(name, card), new Vector2(0, 1), pivot, pos, new Vector2(w, h));

        /// <summary>Moves the RWR's panels onto the slots; false when it isn't there (then the missile radar shows).</summary>
        public bool Update()
        {
            if (!Plugin.Cfg.HudKaceyRwr.Value || !ModCompat.KaceyTronic.TryGetPanels(out var panels)) return false;
            if (!panels.Scope.gameObject.activeInHierarchy) return false; // its HUD canvas is hidden: nothing to move
            Fit(panels.Scope, scopeSlot);
            if (panels.Billboard != null && panels.Billboard.gameObject.activeSelf) Fit(panels.Billboard, billboardSlot);
            if (panels.CompactBillboard != null && panels.CompactBillboard.gameObject.activeSelf) Fit(panels.CompactBillboard, compactSlot);
            return true;
        }

        /// <summary>Scales <paramref name="panel"/> evenly to fit inside <paramref name="slot"/>, centred in it.</summary>
        private void Fit(RectTransform panel, RectTransform slot)
        {
            var parent = panel.parent as RectTransform;
            Vector2 size = panel.rect.size;
            if (parent == null || size.x <= 0f || size.y <= 0f) return;

            slot.GetWorldCorners(corners); // bottom-left, top-left, top-right, bottom-right
            Vector3 min = corners[0], max = corners[2];
            float slotW = max.x - min.x, slotH = max.y - min.y;
            Vector3 parentScale = parent.lossyScale;
            if (slotW <= 0f || slotH <= 0f || parentScale.x <= 0f || parentScale.y <= 0f) return;

            // The panel's world size at local scale 1, fitted into the slot.
            var (s, x, y) = HudLayoutMath.FitCentered(min.x, min.y, slotW, slotH,
                size.x * parentScale.x, size.y * parentScale.y, panel.pivot.x, panel.pivot.y);
            if (s <= 0f) return;
            panel.localScale = new Vector3(s, s, 1f);
            panel.position = new Vector3(x, y, panel.position.z);
        }
    }
}
