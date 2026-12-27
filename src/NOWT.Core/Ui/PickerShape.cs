using System;

namespace NOWT
{
    /// <summary>
    /// How large the weapon picker is over a running battle: only what an aircraft's loadouts, stations and weapons need,
    /// and never more than the free part of the screen. Worked out when it opens, for the station with the most weapons,
    /// so that it keeps its size from one station to the next. In units of the panel's canvas. No game or Unity types.
    /// </summary>
    internal sealed class PickerShape
    {
        public const float Widest = 900f, NeedH = 700f;
        public const float Top = 60f, FootH = 122f, LabelH = 28f, HeadH = 28f, SearchRow = 50f;
        public const float CardPitch = 42f, CardGap = 6f, StationPitch = 54f, StationGap = 6f, RowH = 42f, InfoH = 200f;
        public const float Between = 12f;
        private const float OutlineLeast = 120f, OutlineWanted = 170f, OutlineMost = 260f, NoCards = 34f, Lowest = 600f;
        private const int MostCards = 3, MostStations = 5, MostRows = 8, Searched = 8;

        public float W { get; private set; }
        public float H { get; private set; }
        /// <summary>The heights of the saved loadouts and of the drawing of the aircraft; the stations have the rest.</summary>
        public float CardsH { get; private set; }
        public float OutlineH { get; private set; }
        /// <summary>Whether a list is long enough to be worth searching.</summary>
        public bool Search { get; private set; }

        public static bool WorthSearching(int weapons) => weapons > Searched;

        /// <summary>roomW and roomH: the free space, at least Widest by NeedH. longest: the most weapons any station offers.</summary>
        public static PickerShape Of(float roomW, float roomH, int cards, int stations, int longest)
        {
            var s = new PickerShape { W = Math.Min(roomW, Widest), Search = WorthSearching(longest) };
            s.CardsH = cards == 0 ? NoCards : Math.Min(cards, MostCards) * CardPitch - CardGap;
            float stationsH = Math.Min(stations, MostStations) * StationPitch - StationGap;
            float others = 2 * LabelH + 2 * Between + s.CardsH;
            float right = (s.Search ? SearchRow : 0f) + HeadH + Math.Min(longest + 1, MostRows) * RowH + Between + InfoH;
            float around = Top + Between + FootH;
            s.H = (float)Math.Floor(Math.Min(roomH, Math.Max(Lowest, around + Math.Max(others + OutlineWanted + stationsH, right))));
            s.OutlineH = Math.Max(OutlineLeast, Math.Min(OutlineMost, s.H - around - others - stationsH));
            return s;
        }
    }
}
