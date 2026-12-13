using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;

namespace BloxDock
{
    internal sealed class ResourceUsage
    {
        private sealed class Sample
        {
            public long Time, Cpu;
            public string Display;
        }
        private Dictionary<int, Sample> samples = new Dictionary<int, Sample>();

        internal string For(int pid)
        {
            Sample sample;
            return samples.TryGetValue(pid, out sample) ? sample.Display : "Collecting usage…";
        }

        internal string Update(List<GameWindow> games)
        {
            var next = new Dictionary<int, Sample>();
            double totalCpu = 0;
            long memory = 0;
            bool measured = false;
            foreach (var game in games)
            {
                int pid = game.ProcessId;
                if (next.ContainsKey(pid)) continue;
                try
                {
                    using (var process = Process.GetProcessById(pid))
                    {
                        var sample = new Sample { Time = Stopwatch.GetTimestamp(), Cpu = process.TotalProcessorTime.Ticks };
                        long ram = process.WorkingSet64;
                        string cpu = "…";
                        Sample previous;
                        if (samples.TryGetValue(pid, out previous) && sample.Time > previous.Time && sample.Cpu >= previous.Cpu)
                        {
                            double percent = 100.0 * TimeSpan.FromTicks(sample.Cpu - previous.Cpu).TotalSeconds *
                                Stopwatch.Frequency / (sample.Time - previous.Time) / Environment.ProcessorCount;
                            totalCpu += percent; measured = true;
                            cpu = percent.ToString("0.0") + "%";
                        }
                        memory += ram;
                        sample.Display = "CPU " + cpu + " · RAM " + (ram >> 20) + " MiB";
                        next.Add(pid, sample);
                    }
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
            }
            samples = next;
            return "Roblox CPU " + (measured ? totalCpu.ToString("0.0") + "%" : "…") + " · RAM " + (memory >> 20) + " MiB";
        }
    }
}
