// Deck / Stats - how busy the PC is: processor, memory, graphics card and its temperature.
// The figures are only read while the page is open; with the page closed this module does
// nothing at all. Where each figure comes from, and why there is no processor temperature, is
// at the top of StatsReader.cs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Deck
{
    class StatsModule : IModule
    {
        public string Id { get { return "stats"; } }
        public string Title { get { return L.T("Système"); } }
        public string Glyph { get { return "\uE950"; } }

        public void Start(DeckApp app) { }
        public void Stop() { }

        public Control CreatePage() { return new StatsPage(); }
        public void AddSettings(SettingsBuilder settings) { }
        public void AddTrayItems(TrayMenu menu) { }

        // For the self check: two readings one second apart, with every raw value, to compare
        // with Task Manager. Blocks for that second.
        public static string SelfCheck()
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            StatsReader reader = new StatsReader();
            reader.Read();
            Thread.Sleep(1000);
            StatsReading r = reader.Read();
            string[] names = StatsReader.Names();
            StringBuilder t = new StringBuilder();
            t.AppendLine("processor: " + (names[0].Length > 0 ? names[0] : "(no name)") + ", " + Environment.ProcessorCount + " threads");
            t.AppendLine("processor use over 1 s: " + (r.Cpu < 0 ? "not read" : r.Cpu.ToString("0.0", inv) + " %"));
            t.AppendLine("memory: " + (r.MemoryLoad < 0 ? "not read" : r.MemoryUsed + " of " + r.MemoryTotal + " bytes in use (" + r.MemoryLoad + " %)"));
            t.AppendLine("graphics: " + (names[1].Length > 0 ? names[1] : "(no name)"));
            t.AppendLine("graphics use over 1 s (busiest 3D engine): " + (r.Gpu < 0 ? "not read" : r.Gpu.ToString("0.0", inv) + " %"));
            t.AppendLine("dedicated video memory in use: " + (r.VideoMemory < 0 ? "not read" : r.VideoMemory + " bytes"));
            t.AppendLine("GPU temperature: " + (r.Temperature < 0 ? "not read" : r.Temperature.ToString("0.0", inv) + " C"));
            t.AppendLine("  " + reader.TemperatureDetail);
            foreach (KeyValuePair<string, string> problem in reader.Problems) t.AppendLine("problem reading " + problem.Key + ": " + problem.Value);
            return t.ToString();
        }
    }
}
