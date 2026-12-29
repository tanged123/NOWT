using System;
using System.Collections.Generic;
using System.Linq;

namespace NOWT
{
    /// <summary>One side of a main menu battle: one of the flagships, and escorts picked from a list (unit keys).</summary>
    internal sealed class MenuFleet
    {
        public readonly string[] flagships, escorts;

        public MenuFleet(string flagships, string escorts)
        {
            this.flagships = flagships.Split(' ');
            this.escorts = escorts.Split(' ');
        }
    }

    /// <summary>A sea battle for the main menu: which two fleets meet.</summary>
    internal sealed class MenuBattleKind
    {
        public readonly string name;
        public readonly MenuFleet left, right;

        public MenuBattleKind(string name, MenuFleet left, MenuFleet right)
        {
            this.name = name;
            this.left = left;
            this.right = right;
        }
    }

    /// <summary>A battle with its ships picked, each side's flagship first.</summary>
    internal sealed class MenuCast
    {
        public string name;
        public List<string> left, right;
    }

    /// <summary>
    /// The main menu's battles (game-free, unit tested): who meets whom, where the ships go, how much damage they take
    /// and how far the view tilts. Two lines of ships steam the same way, far apart, and fight it out.
    /// </summary>
    internal static class MenuBattlePlan
    {
        /// <summary>
        /// Escorts beside the left flagship, the carrier the menu mostly looks at, and beside the right one. A small battle:
        /// it is a backdrop, and every ship costs frame rate with its guns, radars and missiles.
        /// </summary>
        public const int LeftEscorts = 2, RightEscorts = 1;

        /// <summary>
        /// A frame longer than this (s) means the PC has enough to do already. Well over the 1/60 s of a 60 Hz screen or
        /// stream, where frames can't be any shorter.
        /// </summary>
        private const float SlowFrame = 1f / 50f;

        /// <summary>
        /// The most there may be in the air before more is added: fighters per side, and missiles in all. Fewer while
        /// frames are slow, so that the battle gives way and not the menu.
        /// </summary>
        /// <param name="frame">Usual length of a frame lately (s).</param>
        public static (int fighters, int missiles) MostInTheAir(float frame) => frame > SlowFrame ? (1, 3) : (2, 10);

        /// <summary>
        /// Between the two lines (m), the widest that fits the water. The fleets fight with missiles and jets, out of
        /// sight of each other mostly: at 3 km it looked like a brawl.
        /// </summary>
        public static readonly float[] Gaps = { 12000f, 9000f, 6000f };

        /// <summary>The fleets sail this long (s) before anyone shoots: time for the carrier and its first jets.</summary>
        public const float Calm = 25f;

        /// <summary>A jet that has left a deck is watched for this long (s); one still flying then has made it.</summary>
        public const float ClimbOut = 20f;

        /// <summary>A jet just off a deck is helped to climb until it is this high (m).</summary>
        public const float SafeHeight = 150f;

        /// <summary>
        /// Fuel for a jet launched from a deck, as a share of full: enough for this fight. Its pilot turns back to land
        /// below <paramref name="lowFuel"/>, so it needs a good deal more than that.
        /// </summary>
        public static float DeckFuel(float lowFuel) => Math.Min(Math.Max(lowFuel + 0.25f, 0.5f), 1f);

        /// <summary>A jet lost from below this height (m) while climbing out fell into the sea. Decks are about 20 m up.</summary>
        private const float DeckHeight = 30f;

        /// <summary>
        /// Whether a jet that left a deck <paramref name="since"/> seconds ago has gone into the sea instead of climbing:
        /// it touches the water, or is no longer up and was last seen near it.
        /// </summary>
        public static bool FellIn(bool up, float overSea, float since)
        {
            return since <= ClimbOut && overSea < (up ? 2f : DeckHeight);
        }

        /// <summary>
        /// The push (m/s²) that gets a jet off a carrier safely, on top of its own engines. On the deck it brings the jet to
        /// its take-off speed and no further, for the sake of its wheels on the ramp. Past the bow it speeds the jet up to half
        /// as much again, and holds it up at any speed until it climbs.
        /// </summary>
        public static (float ahead, float up) LaunchPush(float speed, float takeoffSpeed, float climb, bool onDeck)
        {
            float enough = Math.Min(Math.Max(takeoffSpeed, 50f), 100f); // some mods leave the number out, or have it far too high
            if (onDeck) return (speed < enough ? 12f : 0f, 0f);
            return (speed < enough * 1.5f ? 15f : 0f, Math.Min(Math.Max((8f - climb) * 3f, 0f), 14f));
        }

        /// <summary>Where a jet's nose is kept past the bow (degrees above the horizon), at least.</summary>
        public const float NoseUp = 8f;

        /// <summary>
        /// How much to add this frame to the rate (rad/s) at which a jet past the bow raises its nose, so that it doesn't
        /// go below <see cref="NoseUp"/>. Never pushes the nose down.
        /// </summary>
        /// <param name="nose">Degrees above the horizon.</param>
        /// <param name="rate">How fast the nose rises now (rad/s).</param>
        /// <param name="frame">Length of the frame (s).</param>
        public static float NoseHelp(float nose, float rate, float frame)
        {
            float wanted = Math.Min(Math.Max((NoseUp - nose) * 0.04f, -0.35f), 0.35f);
            return Math.Min(Math.Max(wanted - rate, 0f), 3f * frame);
        }

        /// <summary>A line's ships lie this far apart along it (m); ships start to avoid each other below 500 m.</summary>
        public const float Spacing = 800f;

        /// <summary>A battle ends after this long (s) if neither side has lost by then.</summary>
        public const float LongestBattle = 480f;

        /// <summary>
        /// The carrier the menu opens on. Every left fleet can have it: it launched aircraft behind the menu long before
        /// these battles did.
        /// </summary>
        public const string OpeningCarrier = "FleetCarrier1";

        /// <summary>The game's own ships: always installed.</summary>
        public static readonly MenuBattleKind Vanilla = new MenuBattleKind("carrier duel",
            new MenuFleet(OpeningCarrier, "Destroyer1 Frigate1 Corvette1"),
            new MenuFleet("AssaultCarrier1", "Destroyer1 Frigate1 Corvette1"));

        // The left flagship is always a carrier, to have jets taking off to look at.
        // No nuclear Destrier, submarines or superweapons: nothing that whites out the menu.
        public static readonly MenuBattleKind[] Kinds =
        {
            new MenuBattleKind("battleships",
                new MenuFleet("FleetCarrier1 R91CharlesDeGaulle_CVN", "Missouri_BB YamatoAegis_BB SuperAlsace_BB Gravely_DD Ticonderoga_CG"),
                new MenuFleet("Huaqing_BB Teton_BB Defiant_BB", "Type055_DD Type052D_DD Liren_CG Project956EM_DD Type052C_DD")),
            new MenuBattleKind("carrier groups",
                new MenuFleet("FleetCarrier1 R91CharlesDeGaulle_CVN Aryx_Supercarrier1", "Gravely_DD Ticonderoga_CG Constellation_FFG Mogami_FFG AdmiralGorshkov_FFG"),
                new MenuFleet("Reasonix_Carrier004_Graybox", "Type055_DD Type052D_DD Type054B_FFG Liren_CG")),
            new MenuBattleKind("future fleets",
                new MenuFleet("FleetCarrier1 Aryx_Supercarrier1 Aryx_LightCATOBAR1", "Aryx_Battlecruiser1 Aryx_HeavyFrigate1 Destroyer1 1509_Frigate2"),
                new MenuFleet("P_SuperCarrier1 Battlecruiser2000_CG", "P_Cruiser1 P_Corvette1 Destroyer1 1509_Frigate2")),
            new MenuBattleKind("cruisers and battleships",
                new MenuFleet("FleetCarrier1 AssaultCarrier1", "1509_Battleship1 1509_Frigate2 Destroyer1 Aryx_HeavyFrigate1"),
                new MenuFleet("Defiant_BB Battlecruiser2000_CG", "Ticonderoga_CG Gravely_DD Constellation_FFG")),
        };

        /// <summary>The next battle: one that hasn't come up lately and has a flagship and an escort installed on both sides.
        /// The first of a visit has the opening carrier.</summary>
        public static MenuCast Next(ICollection<string> installed, RangePicker picker, bool first)
        {
            MenuBattleKind kind = picker.Fresh(Kinds.Where(k => Ready(k.left, installed) && Ready(k.right, installed)), k => "battle " + k.name);
            if (kind == null && Ready(Vanilla.left, installed) && Ready(Vanilla.right, installed)) kind = Vanilla;
            if (kind == null) return null;
            var cast = new MenuCast { name = kind.name, left = Pick(kind.left, LeftEscorts, installed, picker), right = Pick(kind.right, RightEscorts, installed, picker) };
            if (first && installed.Contains(OpeningCarrier)) cast.left[0] = OpeningCarrier;
            return cast;
        }

        private static bool Ready(MenuFleet f, ICollection<string> installed) => f.flagships.Any(installed.Contains) && f.escorts.Any(installed.Contains);

        private static List<string> Pick(MenuFleet f, int number, ICollection<string> installed, RangePicker picker)
        {
            var ships = new List<string> { picker.Fresh(f.flagships.Where(installed.Contains), x => x) };
            List<string> escorts = f.escorts.Where(installed.Contains).ToList();
            for (int i = 0; i < number; i++) ships.Add(picker.Fresh(escorts, x => x)); // the same class again if few are installed
            return ships;
        }

        /// <summary>
        /// A ship's place from its line's middle (m): along the way it sails, and outward, away from the enemy. The
        /// flagship has the middle, escorts go ahead and astern of it in turn, each further one a little further out.
        /// </summary>
        public static void Place(int index, out float along, out float outward)
        {
            int rank = (index + 1) / 2;
            along = (index % 2 == 1 ? 1f : -1f) * rank * Spacing;
            outward = rank * 150f;
        }

        /// <summary>
        /// Share of a hit a ship feels. A fleet's first salvo can sink a destroyer: at first ships shrug most of it off,
        /// so there is a battle to watch, and from the fourth minute hits count in full so that it ends. A carrier whose
        /// jets the camera is waiting for never feels more than the first share. Before the fight (a negative age) nothing hurts.
        /// </summary>
        public static float DamageShare(float fightAge, bool launching)
        {
            if (fightAge < 0f) return 0f;
            const float Start = 0.2f, From = 40f, Full = 240f;
            if (launching) return Start;
            float t = Math.Max(0f, Math.Min(1f, (fightAge - From) / (Full - From)));
            return Start + (1f - Start) * t;
        }

        /// <summary>The battle is decided: one side has no ship left, or it has gone on long enough.</summary>
        public static bool Over(float age, int left, int right) => age >= LongestBattle || (age > 45f && Math.Min(left, right) <= 0);

        /// <summary>
        /// Degrees to tilt the camera down so that its subject sits in the middle of what the menu's bars leave free
        /// (the lower one is higher), for a vertical field of view in degrees. Bars in units of a 1080 high canvas.
        /// </summary>
        public static float TiltDown(float fov, float topBar, float bottomBar)
        {
            double up = (bottomBar - topBar) / 1080.0; // of half the screen's height
            return (float)(Math.Atan(up * Math.Tan(fov * Math.PI / 360.0)) * 180.0 / Math.PI);
        }
    }

    /// <summary>The main menu camera's ways of showing the battle.</summary>
    internal enum MenuShot
    {
        /// <summary>Slowly round a ship, the enemy line behind it.</summary>
        Orbit,
        /// <summary>Low on the water off a ship's bow, moving with it.</summary>
        Bow,
        /// <summary>Fixed just above the water while a ship goes by.</summary>
        FlyPast,
        /// <summary>Behind a fighter.</summary>
        Chase,
        /// <summary>Fixed in the air while a fighter goes by.</summary>
        Buzz,
        /// <summary>Behind a missile on its way to a ship.</summary>
        Missile,
        /// <summary>Beside a carrier's deck, on a jet that is taking off.</summary>
        Launch,
    }

    /// <summary>Picks the camera's next shot: never the same twice in a row, ships and the air in turn, and a jet about to take off first of all.</summary>
    internal sealed class MenuShotPicker
    {
        private readonly Random random;
        private MenuShot? last;

        public MenuShotPicker(Random random) => this.random = random;

        private static bool OfShip(MenuShot s) => s == MenuShot.Orbit || s == MenuShot.Bow || s == MenuShot.FlyPast;

        /// <summary>A new battle opens on its flagship.</summary>
        public MenuShot Opening()
        {
            last = MenuShot.Orbit;
            return MenuShot.Orbit;
        }

        public MenuShot Next(bool planes, bool missiles, bool launching)
        {
            if (launching && last != MenuShot.Launch)
            {
                last = MenuShot.Launch;
                return MenuShot.Launch;
            }
            var from = new List<MenuShot>();
            bool airTurn = last is MenuShot l && OfShip(l) && (planes || missiles) && random.Next(3) > 0;
            if (!airTurn) from.AddRange(new[] { MenuShot.Orbit, MenuShot.Bow, MenuShot.FlyPast });
            else
            {
                if (planes) { from.Add(MenuShot.Chase); from.Add(MenuShot.Buzz); }
                if (missiles) from.Add(MenuShot.Missile);
            }
            if (last is MenuShot x) from.Remove(x);
            MenuShot pick = from[random.Next(from.Count)];
            last = pick;
            return pick;
        }

        /// <summary>How long a shot runs (s), if nothing ends it sooner.</summary>
        public float Length(MenuShot s)
        {
            switch (s)
            {
                case MenuShot.Orbit: return 16f + 4f * (float)random.NextDouble();
                case MenuShot.Bow: return 13f + 3f * (float)random.NextDouble();
                case MenuShot.FlyPast: return 14f;
                case MenuShot.Chase: return 12f + 3f * (float)random.NextDouble();
                case MenuShot.Buzz: return 7f;
                case MenuShot.Launch: return 40f; // ends sooner, a few seconds after the jet is off
                default: return 20f;
            }
        }
    }
}
