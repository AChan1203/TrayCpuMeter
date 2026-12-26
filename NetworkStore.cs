// 网络流量统计的数据层：按小时累计主网络接口的收发字节，持久化为 CSV。
// 口径：程序运行期间，每秒读取主网络接口（默认路由优先级最高且处于活动状态的网卡）累计收发字节并求增量。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TrayCpuMeter
{
    public sealed class TrafficBucket
    {
        public DateTime Hour;
        public double RxBytes;
        public double TxBytes;
        public double Seconds;
        public double TotalBytes { get { return RxBytes + TxBytes; } }
    }

    public static class NetFormat
    {
        private static string Decimals(double v)
        {
            if (v < 10.0) return v.ToString("0.00", CultureInfo.InvariantCulture);
            if (v < 100.0) return v.ToString("0.0", CultureInfo.InvariantCulture);
            return v.ToString("0", CultureInfo.InvariantCulture);
        }

        // 流量大小：B / KB / MB / GB / TB / PB
        public static string FormatBytes(double bytes)
        {
            if (double.IsNaN(bytes) || double.IsInfinity(bytes) || bytes < 0) return "--";
            if (bytes < 1024.0) return ((long)Math.Round(bytes)).ToString(CultureInfo.InvariantCulture) + "B";
            string[] units = new string[] { "KB", "MB", "GB", "TB", "PB" };
            double v = bytes / 1024.0;
            int unit = 0;
            while (v >= 1024.0 && unit < units.Length - 1)
            {
                v /= 1024.0;
                unit++;
            }
            return Decimals(v) + units[unit];
        }

        // 速率：compact=true 用 K/s、M/s（任务栏省宽度）；compact=false 用 KB/s、MB/s（统计窗口）。
        public static string FormatRate(double bytesPerSecond, bool compact)
        {
            if (double.IsNaN(bytesPerSecond) || double.IsInfinity(bytesPerSecond) || bytesPerSecond < 0) return "--";
            if (bytesPerSecond < 1024.0) return ((long)Math.Round(bytesPerSecond)).ToString(CultureInfo.InvariantCulture) + "B/s";
            string[] compactUnits = new string[] { "K/s", "M/s", "G/s", "T/s" };
            string[] fullUnits = new string[] { "KB/s", "MB/s", "GB/s", "TB/s" };
            string[] units = compact ? compactUnits : fullUnits;
            double v = bytesPerSecond / 1024.0;
            int unit = 0;
            while (v >= 1024.0 && unit < units.Length - 1)
            {
                v /= 1024.0;
                unit++;
            }
            return Decimals(v) + units[unit];
        }
    }

    public sealed class TrafficStore
    {
        private readonly object sync = new object();
        private readonly Dictionary<DateTime, TrafficBucket> buckets = new Dictionary<DateTime, TrafficBucket>();
        private readonly string filePath;
        private bool dirty;
        private string lastError = "";

        public const string CsvHeader = "hour,rxbytes,txbytes,seconds";

        public TrafficStore(string path)
        {
            filePath = string.IsNullOrEmpty(path) ? DefaultPath : Path.GetFullPath(path);
            Load();
        }

        public static string DefaultPath
        {
            get
            {
                string overridePath = Environment.GetEnvironmentVariable("TCM_TRAFFIC_FILE");
                if (!string.IsNullOrEmpty(overridePath)) return Path.GetFullPath(overridePath);
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CpuTrayMeter", "traffic.csv");
            }
        }

        public string FilePath { get { return filePath; } }
        public string LastError { get { lock (sync) return lastError; } }
        public bool IsDirty { get { lock (sync) return dirty; } }

        private static DateTime NormalizeHour(DateTime time)
        {
            return new DateTime(time.Year, time.Month, time.Day, time.Hour, 0, 0);
        }

        private static bool TryParseFinite(string text, out double value)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return false;
            return !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0 && value < 1e17;
        }

        private void Load()
        {
            try
            {
                if (!File.Exists(filePath)) return;
                string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    string[] parts = line.Split(',');
                    if (parts.Length < 4) continue;
                    if (parts[0] == "hour") continue;
                    DateTime hour;
                    if (!DateTime.TryParseExact(parts[0], "yyyy-MM-dd HH", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out hour)) continue;
                    // 过滤明显不合理的日期（损坏/伪造的记录），避免“全部”视图按几十年甚至上千年展开。
                    if (hour.Year < 2000 || hour.Year > 2100) continue;
                    double rx, tx, seconds;
                    if (!TryParseFinite(parts[1], out rx)) continue;
                    if (!TryParseFinite(parts[2], out tx)) continue;
                    if (!TryParseFinite(parts[3], out seconds)) continue;

                    TrafficBucket bucket;
                    if (!buckets.TryGetValue(hour, out bucket))
                    {
                        bucket = new TrafficBucket();
                        bucket.Hour = hour;
                        buckets[hour] = bucket;
                    }
                    bucket.RxBytes += rx;
                    bucket.TxBytes += tx;
                    bucket.Seconds += seconds;
                }
            }
            catch (Exception ex)
            {
                lastError = ex.GetType().Name + ": " + ex.Message;
            }
        }

        public void Add(DateTime localTime, double seconds, double rxDeltaBytes, double txDeltaBytes)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0) return;
            if (double.IsNaN(rxDeltaBytes) || double.IsInfinity(rxDeltaBytes) || rxDeltaBytes < 0) return;
            if (double.IsNaN(txDeltaBytes) || double.IsInfinity(txDeltaBytes) || txDeltaBytes < 0) return;
            if (rxDeltaBytes == 0 && txDeltaBytes == 0 && seconds <= 0) return;
            DateTime hour = NormalizeHour(localTime);
            lock (sync)
            {
                TrafficBucket bucket;
                if (!buckets.TryGetValue(hour, out bucket))
                {
                    bucket = new TrafficBucket();
                    bucket.Hour = hour;
                    buckets[hour] = bucket;
                }
                bucket.RxBytes += rxDeltaBytes;
                bucket.TxBytes += txDeltaBytes;
                bucket.Seconds += seconds;
                dirty = true;
            }
        }

        public double TotalRx(DateTime start, DateTime endExclusive)
        {
            double sum = 0;
            lock (sync)
            {
                foreach (KeyValuePair<DateTime, TrafficBucket> pair in buckets)
                    if (pair.Key >= start && pair.Key < endExclusive) sum += pair.Value.RxBytes;
            }
            return sum;
        }

        public double TotalTx(DateTime start, DateTime endExclusive)
        {
            double sum = 0;
            lock (sync)
            {
                foreach (KeyValuePair<DateTime, TrafficBucket> pair in buckets)
                    if (pair.Key >= start && pair.Key < endExclusive) sum += pair.Value.TxBytes;
            }
            return sum;
        }

        public double TotalBytes(DateTime start, DateTime endExclusive)
        {
            // 收发在同一个快照里求和，避免采样线程恰好写入时出现 Rx 旧、Tx 新的不一致。
            double sum = 0;
            lock (sync)
            {
                foreach (KeyValuePair<DateTime, TrafficBucket> pair in buckets)
                    if (pair.Key >= start && pair.Key < endExclusive)
                        sum += pair.Value.RxBytes + pair.Value.TxBytes;
            }
            return sum;
        }

        // 一次加锁同时取回下载/上传总量，保证两者来自同一快照。
        public void GetTotals(DateTime start, DateTime endExclusive, out double rxBytes, out double txBytes)
        {
            double rx = 0;
            double tx = 0;
            lock (sync)
            {
                foreach (KeyValuePair<DateTime, TrafficBucket> pair in buckets)
                {
                    if (pair.Key >= start && pair.Key < endExclusive)
                    {
                        rx += pair.Value.RxBytes;
                        tx += pair.Value.TxBytes;
                    }
                }
            }
            rxBytes = rx;
            txBytes = tx;
        }

        public bool TryGetHour(DateTime hourStart, out double rxBytes, out double txBytes, out double seconds)
        {
            DateTime key = NormalizeHour(hourStart);
            lock (sync)
            {
                TrafficBucket bucket;
                if (buckets.TryGetValue(key, out bucket))
                {
                    rxBytes = bucket.RxBytes;
                    txBytes = bucket.TxBytes;
                    seconds = bucket.Seconds;
                    return true;
                }
            }
            rxBytes = 0;
            txBytes = 0;
            seconds = 0;
            return false;
        }

        public double SecondsInRange(DateTime start, DateTime endExclusive)
        {
            double sum = 0;
            lock (sync)
            {
                foreach (KeyValuePair<DateTime, TrafficBucket> pair in buckets)
                    if (pair.Key >= start && pair.Key < endExclusive) sum += pair.Value.Seconds;
            }
            return sum;
        }

        public int CountDaysWithData(DateTime start, DateTime endExclusive)
        {
            HashSet<DateTime> days = new HashSet<DateTime>();
            lock (sync)
            {
                foreach (KeyValuePair<DateTime, TrafficBucket> pair in buckets)
                {
                    if (pair.Key >= start && pair.Key < endExclusive &&
                        (pair.Value.RxBytes + pair.Value.TxBytes) > 0)
                        days.Add(pair.Key.Date);
                }
            }
            return days.Count;
        }

        // 全部记录的日期范围（按天）：最早有数据的一天 ~ 最后有数据的一天 + 1 天（不含）。
        public bool TryGetDataRange(out DateTime firstDay, out DateTime lastDayExclusive)
        {
            DateTime earliest = DateTime.MaxValue;
            DateTime latest = DateTime.MinValue;
            lock (sync)
            {
                foreach (KeyValuePair<DateTime, TrafficBucket> pair in buckets)
                {
                    TrafficBucket bucket = pair.Value;
                    if (bucket.RxBytes <= 0 && bucket.TxBytes <= 0 && bucket.Seconds <= 0) continue;
                    if (pair.Key < earliest) earliest = pair.Key;
                    if (pair.Key > latest) latest = pair.Key;
                }
            }
            if (latest < earliest)
            {
                firstDay = DateTime.MinValue;
                lastDayExclusive = DateTime.MinValue;
                return false;
            }
            firstDay = earliest.Date;
            lastDayExclusive = latest.Date.AddDays(1);
            return true;
        }

        public bool Save()
        {
            lock (sync)
            {
                if (!dirty) return true;
                string tempPath = filePath + ".tmp";
                string backupPath = filePath + ".bak";
                try
                {
                    string dir = Path.GetDirectoryName(filePath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                    List<DateTime> keys = new List<DateTime>(buckets.Keys);
                    keys.Sort();
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine(CsvHeader);
                    for (int i = 0; i < keys.Count; i++)
                    {
                        TrafficBucket bucket = buckets[keys[i]];
                        sb.Append(keys[i].ToString("yyyy-MM-dd HH", CultureInfo.InvariantCulture));
                        sb.Append(',').Append(bucket.RxBytes.ToString("0.######", CultureInfo.InvariantCulture));
                        sb.Append(',').Append(bucket.TxBytes.ToString("0.######", CultureInfo.InvariantCulture));
                        sb.Append(',').Append(bucket.Seconds.ToString("0.##", CultureInfo.InvariantCulture));
                        sb.AppendLine();
                    }
                    File.WriteAllText(tempPath, sb.ToString(), new UTF8Encoding(false));
                    if (File.Exists(filePath))
                    {
                        try { File.Replace(tempPath, filePath, backupPath); }
                        catch
                        {
                            File.Copy(tempPath, filePath, true);
                            File.Delete(tempPath);
                        }
                        try { if (File.Exists(backupPath)) File.Delete(backupPath); }
                        catch { }
                    }
                    else
                    {
                        File.Move(tempPath, filePath);
                    }
                    dirty = false;
                    lastError = "";
                    return true;
                }
                catch (Exception ex)
                {
                    lastError = ex.GetType().Name + ": " + ex.Message;
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); }
                    catch { }
                    return false;
                }
            }
        }
    }
}
