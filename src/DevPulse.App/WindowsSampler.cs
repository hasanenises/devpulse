using System.Diagnostics;
using System.Runtime.InteropServices;
using DevPulse.Core;

namespace DevPulse.App;

// A read-only collector. All handles are closed promptly; no services or processes are changed.
internal sealed class WindowsSampler : IDisposable
{
    private readonly DiskCounters disk = new();
    private (ulong Idle, ulong Kernel, ulong User)? lastCpu;
    private Dictionary<int, Point> previous = new();
    private readonly record struct Point(long StartTicks, double CpuSeconds, ulong Read, ulong Write, bool Io, long Timestamp);

    public Snapshot Collect()
    {
        var time = DateTimeOffset.Now;
        double? cpu = null;
        if (Native.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            var current = (Idle: idle.Ticks, Kernel: kernel.Ticks, User: user.Ticks);
            if (lastCpu is { } old) cpu = Diagnostics.CpuUsage(old.Idle, old.Kernel, old.User, current.Idle, current.Kernel, current.User);
            lastCpu = current;
        }
        var mem = new Native.MemoryStatus { Length = (uint)Marshal.SizeOf<Native.MemoryStatus>() };
        bool memoryOk = Native.GlobalMemoryStatusEx(ref mem) && mem.TotalPhysical > 0;
        var d = disk.Read();
        var rows = new List<ProcessSample>();
        var next = new Dictionary<int, Point>();
        foreach (Process p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    string name = p.ProcessName;
                    int id = p.Id;
                    if (id <= 0) continue;
                    double? memory = null, processCpu = null, read = null, write = null;
                    try { memory = Math.Max(0, p.WorkingSet64) / 1048576d; } catch (Exception ex) when (IsProcessError(ex)) { }
                    try
                    {
                        long start = p.StartTime.ToUniversalTime().Ticks;
                        double seconds = p.TotalProcessorTime.TotalSeconds;
                        Native.IoCounters io = default;
                        bool ioOk = false;
                        try { ioOk = Native.GetProcessIoCounters(p.SafeHandle.DangerousGetHandle(), out io); } catch (Exception ex) when (IsProcessError(ex)) { }
                        long now = Stopwatch.GetTimestamp();
                        if (previous.TryGetValue(id, out var old) && old.StartTicks == start)
                        {
                            double elapsed = Stopwatch.GetElapsedTime(old.Timestamp, now).TotalSeconds;
                            if (elapsed > 0 && seconds >= old.CpuSeconds)
                                processCpu = Math.Clamp((seconds - old.CpuSeconds) / elapsed / Environment.ProcessorCount * 100, 0, 100);
                            if (ioOk && old.Io) { read = Diagnostics.RateMiB(old.Read, io.ReadTransferCount, elapsed); write = Diagnostics.RateMiB(old.Write, io.WriteTransferCount, elapsed); }
                        }
                        next[id] = new(start, seconds, io.ReadTransferCount, io.WriteTransferCount, ioOk, now);
                    }
                    catch (Exception ex) when (IsProcessError(ex)) { /* protected or exited */ }
                    rows.Add(new(id, name, processCpu, memory, read, write));
                }
                catch (Exception ex) when (IsProcessError(ex)) { }
            }
        }
        previous = next;
        return new(time, cpu, memoryOk ? 100 * (1 - (double)mem.AvailPhysical / mem.TotalPhysical) : null,
            memoryOk ? mem.AvailPhysical / 1048576d : null, memoryOk ? mem.TotalPhysical / 1048576d : null,
            d.Busy, d.Queue, d.Read, d.Write, d.ReadLatency, d.WriteLatency, rows);
    }
    private static bool IsProcessError(Exception ex) => ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException or ArgumentException;
    public void Dispose() => disk.Dispose();
}
internal sealed class DiskCounters : IDisposable
{
    private IntPtr query;
    private readonly Dictionary<string, IntPtr> counters = new();
    private const uint FormatDoubleNoCap = 0x00000200 | 0x00008000;
    internal DiskCounters()
    {
        if (Native.PdhOpenQuery(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
        Add("idle", @"\PhysicalDisk(_Total)\% Idle Time");
        Add("queue", @"\PhysicalDisk(_Total)\Current Disk Queue Length");
        Add("read", @"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
        Add("write", @"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
        Add("readLatency", @"\PhysicalDisk(_Total)\Avg. Disk sec/Read");
        Add("writeLatency", @"\PhysicalDisk(_Total)\Avg. Disk sec/Write");
        Native.PdhCollectQueryData(query);
    }
    private void Add(string key, string path)
    {
        if (Native.PdhAddEnglishCounter(query, path, IntPtr.Zero, out var handle) == 0) counters[key] = handle;
    }
    private double? Value(string key)
    {
        if (!counters.TryGetValue(key, out var c)) return null;
        uint result = Native.PdhGetFormattedCounterValue(c, FormatDoubleNoCap, IntPtr.Zero, out var v);
        return result == 0 && (v.Status == 0 || v.Status == 1) && double.IsFinite(v.Value) && v.Value >= 0 ? v.Value : null;
    }
    public (double? Busy, double? Queue, double? Read, double? Write, double? ReadLatency, double? WriteLatency) Read()
    {
        if (query == IntPtr.Zero || Native.PdhCollectQueryData(query) != 0) return (null, null, null, null, null, null);
        var idle = Value("idle");
        return (idle.HasValue ? Math.Clamp(100 - idle.Value, 0, 100) : null, Value("queue"),
            Value("read") / 1048576d, Value("write") / 1048576d, Value("readLatency") * 1000, Value("writeLatency") * 1000);
    }
    public void Dispose() { if (query != IntPtr.Zero) { Native.PdhCloseQuery(query); query = IntPtr.Zero; } }
}
internal static class Native
{
    [StructLayout(LayoutKind.Sequential)] internal struct FileTime
    {
        public uint Low, High;
        public readonly ulong Ticks => ((ulong)High << 32) | Low;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailPhysical, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct IoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }
    [StructLayout(LayoutKind.Explicit, Size=16)] internal struct PdhValue
    {
        [FieldOffset(0)] public uint Status;
        [FieldOffset(8)] public double Value;
    }
    [DllImport("kernel32.dll", SetLastError=true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);
    [DllImport("kernel32.dll", SetLastError=true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("kernel32.dll", SetLastError=true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetProcessIoCounters(IntPtr handle, out IoCounters counters);
    [DllImport("pdh.dll", EntryPoint="PdhOpenQueryW", CharSet=CharSet.Unicode)]
    internal static extern uint PdhOpenQuery(string? source, IntPtr userData, out IntPtr query);
    [DllImport("pdh.dll", EntryPoint="PdhAddEnglishCounterW", CharSet=CharSet.Unicode)]
    internal static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);
    [DllImport("pdh.dll")] internal static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] internal static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out PdhValue value);
    [DllImport("pdh.dll")] internal static extern uint PdhCloseQuery(IntPtr query);
}
