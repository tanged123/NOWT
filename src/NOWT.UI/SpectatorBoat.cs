using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// How deep the watched submarine is, how it holds up and what its crew is doing. The Submarine Pack's boats are
    /// aircraft to the game and Undertow's are ships, so neither has a depth of its own there: both are read from their
    /// mod, by reflection, as neither is a dependency. A mod whose classes changed has its boats shown like any other
    /// aircraft or ship.
    /// </summary>
    internal sealed class SpectatorBoat
    {
        private static bool looked;
        private static Pack pack;
        private static Undertow undertow;

        private Component boat;
        private bool packs;
        private Unit unit;

        /// <summary>Metres of water over the deck, 0 on the surface.</summary>
        public float Depth { get; private set; }
        /// <summary>What is left of the hull, 0 to 1; NaN when its parts tell, as on any ship.</summary>
        public float Hull { get; private set; }
        /// <summary>How much of it is under water inside, 0 to 1.</summary>
        public float Flooded { get; private set; }
        /// <summary>One plain phrase; empty when only the game's own state can tell.</summary>
        public string Doing { get; private set; }
        /// <summary>What its crew attacks now, or null.</summary>
        public Unit Target { get; private set; }

        /// <summary>Whether this unit is a submarine. Read it before asking for its figures.</summary>
        public bool Watch(Unit watched)
        {
            Look();
            unit = watched;
            boat = null;
            if (unit is Aircraft && pack != null) boat = unit.GetComponent(pack.Boat);
            packs = boat != null;
            if (unit is Ship && undertow != null) boat = unit.GetComponent(undertow.Boat);
            return boat != null;
        }

        public void Read()
        {
            Target = null;
            if (boat == null) return;
            if (packs) ReadPack(); else ReadUndertow();
        }

        private void ReadPack()
        {
            Depth = Mathf.Max(0f, (float)pack.Depth.GetValue(boat, null));
            object damage = pack.Damage.GetValue(boat);
            bool there = damage as Component != null, sinking = false, holed = false;
            Hull = there ? Mathf.Clamp01((float)pack.Hull.GetValue(damage)) : 1f;
            Flooded = there ? Mathf.Clamp01((float)pack.Flood.GetValue(damage)) : 0f;
            if (there)
            {
                sinking = (bool)pack.Sinking.GetValue(damage);
                holed = (int)pack.Breaches.GetValue(damage, null) > 0;
            }
            object crew = pack.Crew.GetValue(boat);
            if (crew as Component == null)
            {
                Doing = sinking ? "Sinking" : ((Aircraft)unit).Player != null ? "Sailed by a player" : "No crew";
                return;
            }
            string state = pack.State.GetValue(crew, null).ToString();
            Doing = SpectatorText.Boat(state, (bool)pack.Submerged.GetValue(crew, null), holed, Depth, sinking);
            if (SpectatorText.BoatAttacks(state)) Target = pack.Target.GetValue(crew) as Unit;
        }

        private void ReadUndertow()
        {
            Depth = Mathf.Max(0f, (float)undertow.Depth.GetValue(boat, null) - (float)undertow.Draft.GetValue(boat, null));
            Hull = float.NaN;
            object flooding = undertow.Flooding.GetValue(boat, null);
            Flooded = flooding != null ? Mathf.Clamp01((float)undertow.Flood.GetValue(flooding, null)) : 0f;
            object crew = undertow.Crew.GetValue(boat, null);
            string state = crew as Component != null ? undertow.State.GetValue(crew, null).ToString() : "";
            Doing = SpectatorText.Boat(state, true, false, Depth, (bool)undertow.Sinking.GetValue(boat, null));
        }

        // ---------- the mods' own classes ----------

        /// <summary>Finds the two mods' classes, once.</summary>
        public static void Look()
        {
            if (looked) return;
            looked = true;
            pack = Find<Pack>("Akula941.SubController", "the Submarine Pack");
            undertow = Find<Undertow>("Undertow.Platform.SubmarinePlatform", "Undertow");
        }

        private static T Find<T>(string boatClass, string mod) where T : Members, new()
        {
            Type type = LoadedTypes.Find(boatClass);
            if (type == null) return null; // not installed
            var members = new T { Boat = type };
            if (members.Fill()) return members;
            Plugin.Log.LogWarning($"Spectator panel: {mod}'s classes changed, its submarines are shown without their depth.");
            return null;
        }

        private abstract class Members
        {
            public Type Boat;

            /// <summary>False when something is missing.</summary>
            public abstract bool Fill();

            protected static PropertyInfo Property(Type of, string name, Type kind = null)
            {
                PropertyInfo p = of == null ? null : AccessTools.Property(of, name);
                return p != null && (kind == null || p.PropertyType == kind) ? p : null;
            }

            protected static FieldInfo Field(Type of, string name, Type kind = null)
            {
                FieldInfo f = of == null ? null : AccessTools.Field(of, name);
                return f != null && (kind == null || f.FieldType == kind) ? f : null;
            }
        }

        private sealed class Pack : Members
        {
            public PropertyInfo Depth, Breaches, State, Submerged;
            public FieldInfo Damage, Hull, Flood, Sinking, Crew, Target;

            public override bool Fill()
            {
                Depth = Property(Boat, "DeckDepth", typeof(float));
                Damage = Field(Boat, "damage");
                Crew = Field(Boat, "ai");
                Hull = Field(Damage?.FieldType, "hullIntegrity", typeof(float));
                Flood = Field(Damage?.FieldType, "floodLevel", typeof(float));
                Sinking = Field(Damage?.FieldType, "sinking", typeof(bool));
                Breaches = Property(Damage?.FieldType, "BreachCount", typeof(int));
                State = Property(Crew?.FieldType, "State");
                Submerged = Property(Crew?.FieldType, "WantSubmerged", typeof(bool));
                Target = Field(Crew?.FieldType, "currentTarget", typeof(Unit));
                return Depth != null && Hull != null && Flood != null && Sinking != null && Breaches != null && State != null && Submerged != null && Target != null;
            }
        }

        private sealed class Undertow : Members
        {
            public PropertyInfo Depth, Draft, Flooding, Flood, Sinking, Crew, State;

            public override bool Fill()
            {
                Depth = Property(Boat, "Depth", typeof(float));
                Draft = Property(Boat, "SurfacedDraft", typeof(float));
                Sinking = Property(Boat, "Foundering", typeof(bool));
                Flooding = Property(Boat, "Flooding");
                Flood = Property(Flooding?.PropertyType, "TotalFloodFraction", typeof(float));
                Crew = Property(Boat, "TacticalAI");
                State = Property(Crew?.PropertyType, "State");
                return Depth != null && Draft != null && Sinking != null && Flood != null && State != null;
            }
        }
    }
}
