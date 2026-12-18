using BepInEx.Configuration;
using UnityEngine;

namespace NOWT
{
    /// <summary>
    /// A module's on/off switch (nowt.core.cfg, "4. Modules"; shown on the Mods tab). A module that is off stays
    /// loaded but does nothing: its patches and hooks check On. A change takes effect straight away out of an
    /// aircraft (menus, spawn screen) and otherwise once the player has left the aircraft, so nothing is cut off
    /// mid-flight (camera, throttle, a lock in progress).
    /// </summary>
    internal sealed class ModuleSwitch
    {
        private const int SettleFrames = 3; // frames out of an aircraft before a change applies: the module's own "no aircraft" path runs first

        private readonly ConfigEntry<bool> entry;
        private readonly string name;
        private bool on;
        private int frame = -1, idle;

        public ModuleSwitch(ConfigEntry<bool> entry, string name)
        {
            this.entry = entry;
            this.name = name;
            on = entry.Value;
            if (!on) NowtCore.Log.LogInfo($"{name} is off (Mods tab, NOWT-Core: Modules). It stays loaded and does nothing.");
        }

        /// <summary>True while the module runs.</summary>
        public bool On
        {
            get
            {
                if (frame != Time.frameCount) Tick();
                return on;
            }
        }

        private void Tick()
        {
            frame = Time.frameCount;
            if (entry.Value == on) { idle = 0; return; }
            bool flying = GameManager.GetLocalAircraft(out Aircraft ac) && ac != null;
            idle = flying ? 0 : idle + 1;
            if (idle < SettleFrames) return;
            on = entry.Value;
            idle = 0;
            NowtCore.Log.LogInfo($"{name} switched {(on ? "on" : "off")}.");
            BindFixer.Restore(); // its keys join or leave the set freed from game binds
        }
    }
}
