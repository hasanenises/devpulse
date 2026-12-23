using System.Globalization;
using System.Text;

namespace DevPulse.Core;

public sealed record ProcessSample(int Id, string Name, double? CpuPercent, double? MemoryMiB, double? ReadMiBs, double? WriteMiBs)
{
    public double? IoMiBs => ReadMiBs is double r && WriteMiBs is double w ? r + w : null;
}
public sealed record Snapshot(DateTimeOffset Time, double? CpuPercent, double? MemoryPercent, double? FreeMemoryMiB,
    double? TotalMemoryMiB, double? DiskBusyPercent, double? DiskQueue, double? DiskReadMiBs, double? DiskWriteMiBs,
    double? ReadLatencyMs, double? WriteLatencyMs, IReadOnlyList<ProcessSample> Processes);
public sealed record Finding(string Title, string Detail, bool Elevated);
public static class Diagnostics
{
    // Deliberately require multiple samples: startup spikes alone are not evidence of a chronic problem.
    public static Finding Analyze(IReadOnlyList<Snapshot> history)
    {
        if (history.Count == 0) return new("Ölçüm bekleniyor", "İlk örnekler alınıyor.", false);
        var recent = history.TakeLast(3).ToArray();
        if (recent.Length < 3) return new("Ölçüm bekleniyor", "Sağlam bir değerlendirme için üç örnek gerekiyor.", false);
        bool All(Func<Snapshot, bool> test) => recent.All(test);
        if (All(x => x.DiskBusyPercent is >= 80 && (x.DiskQueue is >= 2 || x.ReadLatencyMs is >= 30 || x.WriteLatencyMs is >= 30)))
            return new("Disk darboğazı olası", "Disk uzun süre meşgul ve bekleme oluşuyor. Önce gereksiz uygulamaları kapat; HDD ise Windows Sürücüleri İyileştir ile analiz et. İşlem I/O'su yalnızca ipucudur, fiziksel disk kullanımını kesin olarak göstermez.", true);
        if (All(x => x.FreeMemoryMiB is < 700 || x.MemoryPercent is >= 92))
            return new("Bellek baskısı olası", "Kullanılabilir RAM düşük. Kullanmadığın uygulama ve tarayıcı sekmelerini kapat. Sayfa dosyasını kapatma.", true);
        if (All(x => x.CpuPercent is >= 85))
            return new("İşlemci yükü yüksek", "CPU birkaç örnek boyunca yoğun. CPU sütunundan yüksek tüketen uygulamaları incele.", true);
        if (recent.All(x => x.CpuPercent is null || x.DiskBusyPercent is null || x.MemoryPercent is null))
            return new("Bazı sayaçlar kullanılamıyor", "Veri alınamayan sayaçlar çizgiyle gösterilir; sıfır kabul edilmez.", false);
        return new("Sürekli darboğaz saptanmadı", "Son üç ölçümde kalıcı yüksek yük tespit edilmedi. Yavaşlayan programı açarken burada izle.", false);
    }

    public static double? CpuUsage(ulong oldIdle, ulong oldKernel, ulong oldUser, ulong idle, ulong kernel, ulong user)
    {
        if (idle < oldIdle || kernel < oldKernel || user < oldUser) return null;
        var total = (double)(kernel - oldKernel) + (user - oldUser);
        if (total <= 0) return null;
        return Math.Clamp(100d * (total - (idle - oldIdle)) / total, 0, 100);
    }
    public static double? RateMiB(ulong before, ulong after, double elapsedSeconds) =>
        elapsedSeconds > 0 && double.IsFinite(elapsedSeconds) && after >= before ? (after - before) / 1048576d / elapsedSeconds : null;

    public static string ExportCsv(IEnumerable<Snapshot> snapshots)
    {
        static string N(double? v) => v?.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
        static string Q(string v)
        {
            if (v.Length > 0 && "=+-@\t\r\n".Contains(v[0])) v = "'" + v;
            return "\"" + v.Replace("\"", "\"\"") + "\"";
        }
        var sb = new StringBuilder("timestamp,cpu_percent,memory_percent,free_memory_mib,disk_busy_percent,disk_queue,disk_read_mib_s,disk_write_mib_s,read_latency_ms,write_latency_ms,top_io_process,top_io_mib_s\r\n");
        foreach (var s in snapshots)
        {
            var top = s.Processes.Where(p => p.IoMiBs.HasValue).OrderByDescending(p => p.IoMiBs).FirstOrDefault();
            sb.AppendJoin(',', Q(s.Time.ToString("O", CultureInfo.InvariantCulture)), N(s.CpuPercent), N(s.MemoryPercent), N(s.FreeMemoryMiB), N(s.DiskBusyPercent), N(s.DiskQueue), N(s.DiskReadMiBs), N(s.DiskWriteMiBs), N(s.ReadLatencyMs), N(s.WriteLatencyMs), Q(top?.Name ?? ""), N(top?.IoMiBs));
            sb.Append("\r\n");
        }
        return sb.ToString();
    }
}
