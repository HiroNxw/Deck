// Deck / Stats - reads how busy the PC is. Every figure comes from Windows itself, the same
// places Task Manager reads them, with no driver and no administrator rights:
//   processor use     GetSystemTimes: the time all cores spent idle between two readings
//   memory            GlobalMemoryStatusEx
//   graphics card use the "GPU Engine" performance counters (the busiest 3D engine)
//   video memory      the "GPU Adapter Memory" performance counters
//   GPU temperature   D3DKMTQueryAdapterInfo: what the graphics driver reports to Windows
//
// There is no processor temperature. Windows does not hand it out; the tools that show it
// (LibreHardwareMonitor and the like) load a kernel driver, WinRing0, to read the chip directly.
// Microsoft Defender flags that driver as vulnerable and an anti-cheat can refuse to start a game
// while it is loaded, so Deck never installs one.
//
// Nothing here opens or reads another program: the counters and the adapter query describe the
// whole graphics card, not a process.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace Deck
{
    // One reading. A value that could not be read is -1.
    class StatsReading
    {
        public float Cpu = -1;            // percent of all cores, since the reading before
        public int MemoryLoad = -1;       // percent of the physical memory in use
        public ulong MemoryTotal, MemoryUsed;   // bytes
        public float Gpu = -1;            // percent, the busiest 3D engine, since the reading before
        public float Temperature = -1;    // degrees Celsius, the hottest graphics adapter
        public long VideoMemory = -1;     // bytes of dedicated video memory in use
    }

    // Takes readings. Processor and graphics card use are measured between two readings, so the
    // first one after a Reset has neither. Read is called from one background thread at a time.
    class StatsReader
    {
        const string EngineCategory = "GPU Engine", MemoryCategory = "GPU Adapter Memory";

        long lastIdle, lastKernel, lastUser;
        bool hasCpu;
        Dictionary<string, CounterSample> lastEngines;   // the 3D engine counters of the reading before
        int engineState, memoryState;                    // 0 not looked for yet, 1 there, -1 missing on this Windows
        volatile bool reset;

        // For the self check: what each graphics adapter answered, and anything that failed.
        public string TemperatureDetail = "";
        public readonly Dictionary<string, string> Problems = new Dictionary<string, string>();

        // Forgets the reading before, so the next use figures don't cover the time in between
        // (the page was closed). May be called from another thread than Read.
        public void Reset() { reset = true; }

        public StatsReading Read()
        {
            if (reset)
            {
                reset = false;
                hasCpu = false;
                lastEngines = null;
            }
            StatsReading r = new StatsReading();
            try { ReadCpu(r); } catch (Exception ex) { Problems["cpu"] = ex.Message; }
            try { ReadMemory(r); } catch (Exception ex) { Problems["memory"] = ex.Message; }
            try { r.Temperature = ReadTemperature(); } catch (Exception ex) { Problems["temperature"] = ex.Message; }
            try { r.Gpu = ReadGpuUse(); }
            catch (Exception ex)
            {
                Problems["gpu use"] = ex.Message;
                engineState = -1;   // counters that fail once keep failing: don't pay for them every time
            }
            try { r.VideoMemory = ReadVideoMemory(); }
            catch (Exception ex)
            {
                Problems["video memory"] = ex.Message;
                memoryState = -1;
            }
            return r;
        }

        // The three totals only grow. Kernel time includes idle time, so busy = kernel + user - idle.
        void ReadCpu(StatsReading r)
        {
            long idle, kernel, user;
            if (!Native.GetSystemTimes(out idle, out kernel, out user)) return;
            if (hasCpu)
            {
                long total = (kernel - lastKernel) + (user - lastUser), idled = idle - lastIdle;
                if (total > 0) r.Cpu = Math.Max(0f, Math.Min(100f, 100f * (total - idled) / total));
            }
            lastIdle = idle; lastKernel = kernel; lastUser = user;
            hasCpu = true;
        }

        void ReadMemory(StatsReading r)
        {
            Native.MEMORYSTATUSEX m = new Native.MEMORYSTATUSEX();
            m.Length = (uint)Marshal.SizeOf(typeof(Native.MEMORYSTATUSEX));
            if (!Native.GlobalMemoryStatusEx(ref m) || m.TotalPhys == 0) return;
            r.MemoryLoad = (int)m.MemoryLoad;
            r.MemoryTotal = m.TotalPhys;
            r.MemoryUsed = m.TotalPhys - m.AvailPhys;
        }

        // Asks every graphics adapter for its performance data and keeps the highest temperature.
        // Adapters without a sensor (the built-in software renderer, some integrated chips)
        // answer 0 or refuse; -1 when none has one.
        //
        // The layouts are Windows' own (d3dkmthk.h), read by offset:
        //   D3DKMT_ADAPTERINFO      20 bytes: handle (4), LUID (8), source count (4), flag (4)
        //   D3DKMT_ADAPTER_PERFDATA 64 bytes: adapter index (4, then 4 unused), five 8-byte
        //                           figures, fan speed (4), power (4), temperature at 56 (4, in
        //                           tenths of a degree), power state (1)
        float ReadTemperature()
        {
            const int InfoSize = 20, PerfSize = 64, TemperatureAt = 56;
            const int PerfData = 62;   // KMTQAITYPE_ADAPTERPERFDATA
            StringBuilder detail = new StringBuilder();
            float best = -1;

            // Without a buffer Windows answers how many adapters there can be.
            Native.D3DKMT_ENUMADAPTERS2 list = new Native.D3DKMT_ENUMADAPTERS2();
            int status = Native.D3DKMTEnumAdapters2(ref list);
            uint room = status == 0 && list.Count > 0 && list.Count <= 64 ? list.Count : 16;

            IntPtr adapters = Marshal.AllocHGlobal((int)room * InfoSize);
            IntPtr perf = Marshal.AllocHGlobal(PerfSize);
            try
            {
                list.Count = room;
                list.Adapters = adapters;
                status = Native.D3DKMTEnumAdapters2(ref list);
                if (status != 0)
                {
                    TemperatureDetail = "listing the adapters failed (0x" + status.ToString("X8") + ")";
                    return -1;
                }
                uint count = Math.Min(list.Count, room);
                for (int i = 0; i < count; i++)
                {
                    // Listing the adapters opened each one: every handle is closed again below.
                    uint handle = (uint)Marshal.ReadInt32(adapters, i * InfoSize);
                    try
                    {
                        for (int b = 0; b < PerfSize; b += 4) Marshal.WriteInt32(perf, b, 0);   // adapter index 0 and a clean answer
                        Native.D3DKMT_QUERYADAPTERINFO query = new Native.D3DKMT_QUERYADAPTERINFO();
                        query.Handle = handle;
                        query.Type = PerfData;
                        query.Data = perf;
                        query.Size = PerfSize;
                        status = Native.D3DKMTQueryAdapterInfo(ref query);
                        if (status != 0)
                        {
                            detail.Append("adapter " + i + ": no performance data (0x" + status.ToString("X8") + "); ");
                            continue;
                        }
                        uint tenths = (uint)Marshal.ReadInt32(perf, TemperatureAt);
                        detail.Append("adapter " + i + ": raw temperature " + tenths + "; ");
                        if (tenths > 0 && tenths < 2000 && tenths / 10f > best) best = tenths / 10f;
                    }
                    catch (Exception ex) { detail.Append("adapter " + i + ": " + ex.Message + "; "); }
                    finally { Native.D3DKMTCloseAdapter(ref handle); }
                }
                detail.Append(best < 0 ? "none has a temperature" : "chosen " + best.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " C");
                TemperatureDetail = count + " adapter(s): " + detail;
                return best;
            }
            finally
            {
                Marshal.FreeHGlobal(perf);
                Marshal.FreeHGlobal(adapters);
            }
        }

        // Windows keeps one "Utilization Percentage" counter per program and graphics engine
        // ("pid_…_luid_…_phys_0_eng_0_engtype_3D"). The use of an engine is the sum over the
        // programs; the card's figure is its busiest 3D engine, as in Task Manager.
        float ReadGpuUse()
        {
            if (engineState == 0) engineState = PerformanceCounterCategory.Exists(EngineCategory) ? 1 : -1;
            if (engineState < 0) return -1;
            InstanceDataCollection use = new PerformanceCounterCategory(EngineCategory).ReadCategory()["Utilization Percentage"];
            if (use == null) return -1;

            Dictionary<string, CounterSample> now = new Dictionary<string, CounterSample>();
            Dictionary<string, float> engines = new Dictionary<string, float>();
            foreach (InstanceData d in use.Values)
            {
                string name = d.InstanceName;
                if (name.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0) continue;
                now[name] = d.Sample;
                CounterSample before;
                if (lastEngines == null || !lastEngines.TryGetValue(name, out before)) continue;
                float value = CounterSample.Calculate(before, d.Sample);
                if (float.IsNaN(value) || float.IsInfinity(value) || value < 0) continue;
                int at = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                string engine = at >= 0 ? name.Substring(at) : name;   // the same engine for every program
                float sum;
                engines.TryGetValue(engine, out sum);
                engines[engine] = sum + value;
            }
            bool first = lastEngines == null;
            lastEngines = now;
            if (first) return -1;
            float busiest = 0;
            foreach (float sum in engines.Values) if (sum > busiest) busiest = sum;
            return Math.Min(100f, busiest);
        }

        // "Dedicated Usage" is in bytes, one counter per adapter: the largest is the card in use.
        long ReadVideoMemory()
        {
            if (memoryState == 0) memoryState = PerformanceCounterCategory.Exists(MemoryCategory) ? 1 : -1;
            if (memoryState < 0) return -1;
            InstanceDataCollection used = new PerformanceCounterCategory(MemoryCategory).ReadCategory()["Dedicated Usage"];
            if (used == null) return -1;
            long most = -1;
            foreach (InstanceData d in used.Values) if (d.RawValue > most) most = d.RawValue;
            return most;
        }

        // The processor's and the graphics cards' names, as Windows knows them ("" when it
        // doesn't say). Takes a moment: call it from a background thread.
        public static string[] Names()
        {
            return new string[] { Ask("Win32_Processor"), Ask("Win32_VideoController") };
        }

        static string Ask(string wmiClass)
        {
            List<string> names = new List<string>();
            try
            {
                using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT Name FROM " + wmiClass))
                using (ManagementObjectCollection found = q.Get())
                {
                    foreach (ManagementBaseObject o in found)
                    {
                        string name = string.Join(" ", Convert.ToString(o["Name"]).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
                        if (name.Length > 0 && !names.Contains(name)) names.Add(name);
                        o.Dispose();
                    }
                }
            }
            catch { }
            return string.Join(", ", names.ToArray());
        }
    }
}
