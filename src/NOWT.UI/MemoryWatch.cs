using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace NOWT.UI
{
    /// <summary>
    /// Writes the game's and the PC's memory use to the log once a minute, and warns on the HUD, at most every five
    /// minutes, when the PC has almost none left (see <see cref="MemoryReport"/>).
    /// </summary>
    internal static class MemoryWatch
    {
        private const float Every = 60f, WarnEvery = 300f;
        private static float next, nextWarning;
        private static bool failed;

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public uint Length, Load;
            public ulong Ram, RamFree, Limit, Left, Virtual, VirtualFree, ExtendedFree;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessMemory
        {
            public uint Length, PageFaults;
            public UIntPtr PeakWorkingSet, WorkingSet, PeakPagedPool, PagedPool, PeakNonPagedPool, NonPagedPool, Committed, PeakCommitted;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        [DllImport("kernel32.dll")]
        private static extern bool K32GetProcessMemoryInfo(IntPtr process, ref ProcessMemory memory, uint size);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        internal static void LateUpdate()
        {
            if (failed || Time.unscaledTime < next) return;
            next = Time.unscaledTime + Every;
            try
            {
                if (!Read(out MemoryReport report)) return;
                Plugin.Log.LogInfo(report.Line);
                if (!report.Low || Time.unscaledTime < nextWarning) return;
                nextWarning = Time.unscaledTime + WarnEvery;
                Plugin.Log.LogWarning(report.Warning);
                GameMessages.Add("<color=red>" + report.Warning + "</color>", 0f);
            }
            catch (Exception e) // not Windows
            {
                failed = true;
                Plugin.Log.LogInfo("Memory use can't be read here: " + e.Message);
            }
        }

        private static bool Read(out MemoryReport report)
        {
            var pc = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
            var game = new ProcessMemory { Length = (uint)Marshal.SizeOf(typeof(ProcessMemory)) };
            bool ok = GlobalMemoryStatusEx(ref pc) & K32GetProcessMemoryInfo(GetCurrentProcess(), ref game, game.Length);
            report = new MemoryReport(game.Committed.ToUInt64(), pc.Limit, pc.Left, pc.Ram, pc.RamFree);
            return ok;
        }
    }
}
