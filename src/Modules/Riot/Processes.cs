// Deck / Riot - finding and closing the Riot Client's and the Riot games' processes.
//
// Each process is opened once, when it is found, and the handle is kept until it has been
// checked, waited for and, if need be, ended. A handle pins the process, so one that exits in the
// meantime can never be confused with a new one that reuses its id.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Deck
{
    // A running process, held open.
    class RunningProcess : IDisposable
    {
        public readonly uint Pid;
        public readonly string Name;    // the executable's file name
        public readonly string Image;   // the executable's full path, or null when Windows won't say
        IntPtr handle;

        public RunningProcess(uint pid, string snapshotName)
        {
            Pid = pid;
            // Only the right to ask its path and to wait for it to exit, like Task Manager.
            handle = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION | Native.SYNCHRONIZE, false, pid);
            if (handle != IntPtr.Zero)
            {
                StringBuilder path = new StringBuilder(1024);
                uint size = (uint)path.Capacity;
                if (Native.QueryFullProcessImageNameW(handle, 0, path, ref size)) Image = path.ToString();
            }
            Name = Image != null ? Path.GetFileName(Image) : snapshotName;
        }

        public bool Is(string exe) { return string.Equals(exe, Name, StringComparison.OrdinalIgnoreCase); }

        public bool IsAnyOf(string[] exes)
        {
            foreach (string exe in exes) if (Is(exe)) return true;
            return false;
        }

        // Its executable lies inside folder.
        public bool IsInside(string folder)
        {
            if (Image == null) return false;
            string f = folder.TrimEnd('\\');
            return Image.Length > f.Length && Image.StartsWith(f, StringComparison.OrdinalIgnoreCase) && Image[f.Length] == '\\';
        }

        // Waits up to milliseconds for it to exit. True once it has.
        public bool WaitForExit(int milliseconds)
        {
            return handle != IntPtr.Zero && Native.WaitForSingleObject(handle, (uint)Math.Max(0, milliseconds)) == Native.WAIT_OBJECT_0;
        }

        // The right to end a process is only asked for here, for one Deck is really about to end.
        public void Terminate()
        {
            if (handle == IntPtr.Zero) return;   // while this handle is open the id can't pass to another process
            IntPtr end = Native.OpenProcess(Native.PROCESS_TERMINATE, false, Pid);
            if (end == IntPtr.Zero) return;
            Native.TerminateProcess(end, 1);
            Native.CloseHandle(end);
        }

        public void Dispose()
        {
            if (handle != IntPtr.Zero) Native.CloseHandle(handle);
            handle = IntPtr.Zero;
        }
    }

    static class Processes
    {
        // Running processes whose executable is named one of names, opened. Dispose them when
        // done (see DisposeAll).
        //
        // The names come from Windows' process list, which needs no access to the processes
        // themselves. Only the ones that match are opened, so Deck never touches any other
        // program: in particular not a game from another publisher or its anti-cheat.
        public static List<RunningProcess> Named(ICollection<string> names)
        {
            List<RunningProcess> list = new List<RunningProcess>();
            foreach (Process p in Process.GetProcesses())
            {
                try
                {
                    string exe = p.ProcessName + ".exe";
                    if (p.Id > 4 && names.Contains(exe)) list.Add(new RunningProcess((uint)p.Id, exe));   // 0 and 4 are Windows itself
                }
                catch { }
                finally { p.Dispose(); }
            }
            return list;
        }

        // Running processes named one of exes and inside folder.
        public static List<RunningProcess> Find(string[] exes, string folder)
        {
            List<RunningProcess> found = new List<RunningProcess>();
            foreach (RunningProcess p in Named(new HashSet<string>(exes, StringComparer.OrdinalIgnoreCase)))
            {
                if (p.IsInside(folder)) found.Add(p); else p.Dispose();
            }
            return found;
        }

        public static void DisposeAll(List<RunningProcess> processes)
        {
            foreach (RunningProcess p in processes) p.Dispose();
        }

        // Visible top-level windows owned by these processes.
        public static List<IntPtr> WindowsOf(List<RunningProcess> processes)
        {
            List<IntPtr> windows = new List<IntPtr>();
            Native.EnumWindowsProc each = delegate(IntPtr hwnd, IntPtr unused)
            {
                uint pid;
                Native.GetWindowThreadProcessId(hwnd, out pid);
                if (!Native.IsWindowVisible(hwnd)) return true;
                foreach (RunningProcess p in processes)
                {
                    if (p.Pid == pid) { windows.Add(hwnd); break; }
                }
                return true;
            };
            Native.EnumWindows(each, IntPtr.Zero);
            GC.KeepAlive(each);
            return windows;
        }

        static bool WaitAll(List<RunningProcess> processes, int milliseconds)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
            foreach (RunningProcess p in processes)
            {
                if (!p.WaitForExit((int)(deadline - DateTime.UtcNow).TotalMilliseconds)) return false;
            }
            return true;
        }

        // Asks each process's windows to close (like clicking X), waits up to graceMs, then ends
        // whatever is still running. True when every process is gone afterwards.
        public static bool Close(List<RunningProcess> processes, int graceMs)
        {
            if (processes.Count == 0) return true;
            if (graceMs > 0)
            {
                foreach (IntPtr hwnd in WindowsOf(processes)) Native.PostMessageW(hwnd, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                if (WaitAll(processes, graceMs)) return true;
            }
            foreach (RunningProcess p in processes)
            {
                if (!p.WaitForExit(0)) p.Terminate();
            }
            return WaitAll(processes, 10000);
        }
    }
}
