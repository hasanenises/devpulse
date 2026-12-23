using DevPulse.Core;
int passed = 0;
void Check(bool v, string s) { if(!v) throw new Exception(s); Console.WriteLine($"PASS {s}"); passed++; }
Snapshot S(double? cpu=20, double? mem=50, double? free=3000, double? disk=10, double? queue=0, double? latency=5, string name="test") =>
    new(DateTimeOffset.UnixEpoch,cpu,mem,free,8000,disk,queue,1,0,latency,latency,new[]{new ProcessSample(1,name,10,20,2,1)});
Check(Diagnostics.CpuUsage(100,200,100,150,300,100)==50,"CPU excludes idle time");
Check(Diagnostics.CpuUsage(0,0,0,0,0,0)==null,"CPU zero interval");
Check(Diagnostics.CpuUsage(100,200,100,99,300,120)==null,"CPU reset");
Check(Diagnostics.CpuUsage(100,200,100,250,300,100)==0,"CPU clamps");
Check(Diagnostics.RateMiB(0,2097152,2)==1,"I/O rate");
Check(Diagnostics.RateMiB(10,2,1)==null,"Counter reset");
Check(Diagnostics.RateMiB(10,20,0)==null,"I/O zero interval");
Check(!Diagnostics.Analyze(new[]{S(disk:100,queue:9)}).Elevated,"One spike is not sustained");
Check(Diagnostics.Analyze(Enumerable.Repeat(S(disk:95,queue:3),3).ToArray()).Title.StartsWith("Disk"),"Sustained disk pressure");
Check(Diagnostics.Analyze(Enumerable.Repeat(S(mem:96,free:300),3).ToArray()).Title.StartsWith("Bellek"),"Memory pressure");
Check(Diagnostics.Analyze(Enumerable.Repeat(S(cpu:98),3).ToArray()).Title.StartsWith("İşlemci"),"CPU pressure");
Check(!Diagnostics.Analyze(Enumerable.Repeat(S(cpu:null,mem:null,disk:null),3).ToArray()).Elevated,"Missing counters not treated as load");
Check(!Diagnostics.Analyze(new[]{S(disk:100,queue:9),S(),S()}).Elevated,"Transient disk spike not a warning");
Check(Diagnostics.Analyze(Enumerable.Repeat(S(),3).ToArray()).Title.Contains("saptanmadı"),"Normal workload");
Check(Diagnostics.ExportCsv(new[]{S(name:"=1+1")}).Contains("\"'=1+1\""),"Spreadsheet formula neutralized");
Check(Diagnostics.ExportCsv(new[]{S(name:"a,\"b")}).Contains("\"a,\"\"b\""),"CSV quote escaping");
Check(new ProcessSample(1,"x",null,3,null,2).IoMiBs==null,"Unknown process I/O remains unknown");
if (OperatingSystem.IsWindows())
{
    using var sampler = new DevPulse.App.WindowsSampler();
    _ = sampler.Collect();
    Thread.Sleep(1100);
    var live = sampler.Collect();
    Check(live.CpuPercent is >= 0 and <= 100, "Live CPU counter");
    Check(live.TotalMemoryMiB > 0 && live.FreeMemoryMiB >= 0 && live.FreeMemoryMiB <= live.TotalMemoryMiB, "Live memory counter");
    Check(live.Processes.Any(p => p.Id == Environment.ProcessId), "Live process enumeration");
    Check(live.DiskBusyPercent is null or (>= 0 and <= 100), "Disk counter is bounded or unavailable");
    Console.WriteLine($"Live CPU: {live.CpuPercent:F1}% | RAM free: {live.FreeMemoryMiB:F0} MiB | disk busy: {live.DiskBusyPercent?.ToString("F1") ?? "unavailable"}% | processes: {live.Processes.Count}");
}
else Console.WriteLine("Windows-only live sampler checks skipped on this operating system.");
Console.WriteLine($"{passed} tests passed.");
