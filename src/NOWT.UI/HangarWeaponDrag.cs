using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using C = NOWT.UI.Compact;
using Fc = NOWT.UI.SortieKit.Face;
using S = NOWT.UI.SortieKit;

namespace NOWT.UI
{
    /// <summary>
    /// Hangar step 2, shortcuts on the stations' cards: drag a card onto another to fit the same weapon there, right-click
    /// one to empty it. The idea is UI Plus's (deworadityapanji-ai, MIT).
    ///
    /// While a card is dragged, the stations that can carry its weapon stay bright and the others fade. A station that has
    /// the weapon only in another number gets the nearest one (PylonCopy), and the name at the pointer says which. Both
    /// shortcuts go through the game's own dropdown, so linked pairs, prices and saving work as for a click in the list.
    /// </summary>
    internal static partial class HangarScreen
    {
        private static int dragFrom = -1;               // the card in the hand, -1 = none
        private static AircraftDefinition dragAircraft; // the aircraft it belongs to
        private static readonly List<int> dropOptions = new List<int>(); // per card what a drop would fit, -1 = nothing
        private static Vector2 dragAt;                  // the pointer, in the page's space
        private static RectTransform dragPage, dragTag;
        private static TextMeshProUGUI dragName;

        private static void BuildWeaponDrag(RectTransform page)
        {
            dragPage = page;
            Image back = MenuKit.Box(page, "DraggedWeapon", 0, 0, 200, 44, S.ButtonOn);
            back.raycastTarget = false; // the card under it must feel the pointer
            dragTag = back.rectTransform;
            dragName = S.Label(dragTag, "Name", Fc.Text, C.Reading, S.White, 14, 0, 600, 44);
            dragTag.gameObject.SetActive(false);
        }

        private static void WireWeaponDrag(Slot s, int idx)
        {
            s.hit.drag = e => DragCard(idx, e);
            s.hit.rightClick = _ => EmptyStation(idx);
        }

        private static void DragCard(int idx, PointerEventData e)
        {
            if (!e.dragging) return; // only pressed so far
            if (dragFrom < 0 && !PickUp(idx)) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(dragPage, e.position, e.pressEventCamera, out Vector2 at);
            dragAt = new Vector2(at.x - dragPage.rect.xMin, dragPage.rect.yMax - at.y);
        }

        private static bool PickUp(int idx)
        {
            WeaponMount mount = FittedMount(idx);
            if (mount == null) return false;
            CloseCargo();
            dragFrom = idx;
            dragAircraft = slotsFor;
            dropOptions.Clear();
            for (int i = 0; i < slots.Count; i++) dropOptions.Add(i == idx ? -1 : OptionLike(i, mount));
            return true;
        }

        private static WeaponMount FittedMount(int idx)
        {
            TMP_Dropdown dd = SlotDropdown(idx);
            return dd != null ? MountAt(idx, dd.value) : null;
        }

        /// <summary>What the station would carry of this weapon, as an option of its dropdown, or -1.</summary>
        private static int OptionLike(int idx, WeaponMount mount)
        {
            TMP_Dropdown dd = SlotDropdown(idx);
            if (idx < 1 || dd == null || !slots[idx].usable || !slots[idx].rt.gameObject.activeSelf) return -1;
            var offered = new List<WeaponMount>();
            for (int i = 0; i < dd.options.Count; i++) offered.Add(MountAt(idx, i));
            return PylonCopy.Best(mount, offered, (a, b) => a.info != null && a.info == b.info, m => m.ammo);
        }

        private static bool Dragging => dragFrom >= 0;

        /// <summary>True while a card is dragged that this station can't take.</summary>
        private static bool Refuses(int idx) => Dragging && idx != dragFrom && DropOption(idx) < 0;

        /// <summary>True while a card is held over this station, which can take it.</summary>
        private static bool WouldTake(int idx) => Dragging && slots[idx].hit.hover && DropOption(idx) >= 0;

        private static int DropOption(int idx) => idx < dropOptions.Count ? dropOptions[idx] : -1;

        private static void EndDrag()
        {
            dragFrom = -1;
            if (dragTag != null && dragTag.gameObject.activeSelf) dragTag.gameObject.SetActive(false);
        }

        /// <summary>Moves the dragged weapon's name with the pointer, and fits the weapon where the button is let go.</summary>
        private static void DrawWeaponDrag()
        {
            if (!Dragging) return;
            if (dragAircraft != slotsFor || dragFrom >= slots.Count) { EndDrag(); return; }
            int over = -1;
            for (int i = 1; i < slots.Count; i++)
                if (WouldTake(i)) over = i;
            if (!Input.GetMouseButton(0))
            {
                EndDrag();
                if (over > 0) FitOption(over, DropOption(over));
                return;
            }
            string text = slots[dragFrom].valueText;
            if (over > 0) text = Pretty(SlotDropdown(over).options[DropOption(over)].text);
            Ui.SetText(dragName, text);
            if (!dragTag.gameObject.activeSelf) dragTag.gameObject.SetActive(true);
            dragTag.SetAsLastSibling();
            MenuKit.Move(dragTag, dragAt.x + 20f, dragAt.y + 12f, S.Width(dragName) + 28f, 44f);
        }

        /// <summary>Fits the option and opens the station, so the list shows what it carries now.</summary>
        private static void FitOption(int idx, int option)
        {
            SelectSlot(idx);
            selType = null; // the open station may have changed its type of weapon
            if (selSlot == idx) PickOption(option);
        }

        private static void EmptyStation(int idx)
        {
            if (Dragging || FittedMount(idx) == null) return;
            TMP_Dropdown dd = SlotDropdown(idx);
            int empty = dd.options.FindIndex(o => o.text == "Empty");
            if (empty >= 0) FitOption(idx, empty);
        }
    }
}
