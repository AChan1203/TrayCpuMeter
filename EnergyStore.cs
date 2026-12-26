// 用电量统计的数据层：按小时累计 Wh，持久化为 CSV。
// 口径：程序运行期间读取到的 CPU 封装 + 独立显卡实时功耗积分（不含屏幕、主板、硬盘等）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TrayCpuMeter
{
    public enum EnergyPeriodKind
    {
        All = -1,
        Day = 0,
        Week = 1,
        Month = 2,
        Quarter = 3,
        Year = 4
    }

    public sealed class EnergyBucket
    {
        public DateTime Hour;
        public double Wh;
        public double Seconds;
    }

    public static class EnergyPeriod
    {
        public static void GetRange(EnergyPeriodKind kind, DateTime anchor,
            out DateTime start, out DateTime endExclusive)
        {
            DateTime day = anchor.Date;
            switch (kind)
            {
                case EnergyPeriodKind.All:
                    start = DateTime.MinValue;
                    endExclusive = DateTime.MaxValue;
                    break;
                case EnergyPeriodKind.Day:
                    start = day;
                    endExclusive = day.AddDays(1);
                    break;
                case EnergyPeriodKind.Week:
                    int offset = ((int)day.DayOfWeek + 6) % 7; // 周一开始
                    start = day.AddDays(-offset);
                    endExclusive = start.AddDays(7);
                    break;
                case EnergyPeriodKind.Month:
                    start = new DateTime(day.Year, day.Month, 1);
                    endExclusive = start.AddMonths(1);
                    break;
                case EnergyPeriodKind.Quarter:
                    int q = (day.Month - 1) / 3;
                    start = new DateTime(day.Year, q * 3 + 1, 1);
                    endExclusive = start.AddMonths(3);
                    break;
                default:
                    start = new DateTime(day.Year, 1, 1);
                    endExclusive = start.AddYears(1);
                    break;
            }
        }

        public static DateTime Move(EnergyPeriodKind kind, DateTime anchor, int direction)
        {
            if (kind == EnergyPeriodKind.All) return anchor;
            DateTime start, end;
            GetRange(kind, anchor, out start, out end);
            switch (kind)
            {
                case EnergyPeriodKind.Day:
                    return start.AddDays(direction);
                case EnergyPeriodKind.Week:
                    return start.AddDays(7 * direction);
                case EnergyPeriodKind.Month:
                    return start.AddMonths(direction);
                case EnergyPeriodKind.Quarter:
                    return start.AddMonths(3 * direction);
                default:
                    return start.AddYears(direction);
            }
        }

        public static string WeekdayZh(DateTime date)
        {
            string[] names = new string[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" };
            return names[(int)date.DayOfWeek];
        }

        public static string Title(EnergyPeriodKind kind, DateTime anchor)
        {
            if (kind == EnergyPeriodKind.All) return "有史以来（全部记录）";
            DateTime start, end;
            GetRange(kind, anchor, out start, out end);
            switch (kind)
            {
                case EnergyPeriodKind.Day:
                    return start.ToString("yyyy-MM-dd") + "  " + WeekdayZh(start);
                case EnergyPeriodKind.Week:
                    return start.ToString("yyyy-MM-dd") + " ~ " + end.AddDays(-1).ToString("yyyy-MM-dd") + "（周一至周日）";
                case EnergyPeriodKind.Month:
                    return start.ToString("yyyy年M月");
                case EnergyPeriodKind.Quarter:
                    return start.Year + "年 第" + ((start.Month - 1) / 3 + 1) + "季度（" +
                           start.Month + "月–" + start.AddMonths(2).Month + "月）";
                default:
                    return start.Year + "年";
            }
        }
    }

    public sealed class EnergyStore
    {
        private readonly object sync = new object();
        private readonly Dictionary<DateTime, EnergyBucket> buckets = new Dictionary<DateTime, EnergyBucket>();
        private readonly string filePath;
        private bool dirty;
        private string lastError = "";

        public const string CsvHeader = "hour,wh,seconds";

        public EnergyStore(string path)
        {
            filePath = string.IsNullOrEmpty(path) ? DefaultPath : Path.GetFullPath(path);
            Load();
        }

        public static string DefaultPath
        {
            get
            {
                string overridePath = Environment.GetEnvironmentVariable("TCM_ENERGY_FILE");
                if (!string.IsNullOrEmpty(overridePath)) return Path.GetFullPath(overridePath);
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CpuTrayMeter", "energy.csv");
            }
        }

        public string FilePath { get { return filePath; } }
        public string LastError { get { lock (sync) return lastError; } }
        public bool IsDirty { get { lock (sync) return dirty; } }

        private static DateTime NormalizeHour(DateTime time)
        {
            return new DateTime(time.Year, time.Month, time.Day, time.Hour, 0, 0);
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
                    if (parts.Length < 3) continue;
                    if (parts[0] == "hour") continue;
                    DateTime hour;
                    if (!DateTime.TryParseExact(parts[0], "yyyy-MM-dd HH", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out hour)) continue;
                    // 过滤明显不合理的日期（损坏/伪造的记录），避免“全部”视图按几十年甚至上千年展开。
                    if (hour.Year < 2000 || hour.Year > 2100) continue;
                    double wh, seconds;
                    if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out wh)) continue;
                    if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds)) continue;
                    if (double.IsNaN(wh) || double.IsInfinity(wh) || wh < 0 || wh > 1000000) continue;
                    if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) continue;

                    EnergyBucket bucket;
                    if (!buckets.TryGetValue(hour, out bucket))
                    {
                        bucket = new EnergyBucket();
                        bucket.Hour = hour;
                        buckets[hour] = bucket;
                    }
                    bucket.Wh += wh;
                    bucket.Seconds += seconds;
                }
            }
            catch (Exception ex)
            {
                lastError = ex.GetType().Name + ": " + ex.Message;
            }
        }

        // 把本次采样间隔内的能耗累计到 localTime 所在的整点桶。
        public void Add(DateTime localTime, double seconds, double watts)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0) return;
            if (double.IsNaN(watts) || double.IsInfinity(watts) || watts < 0) return;
            double wh = watts * seconds / 3600.0;
            DateTime hour = NormalizeHour(localTime);
            lock (sync)
            {
                EnergyBucket bucket;
                if (!buckets.TryGetValue(hour, out bucket))
                {
                    bucket = new EnergyBucket();
                    bucket.Hour = hour;
                    buckets[hour] = bucket;
                }
                bucket.Wh += wh;
                bucket.Seconds += seconds;
                dirty = true;
            }
        }

        public double TotalWh(DateTime start, DateTime endExclusive)
        {
            double sum = 0;
            lock (sync)
            {
                foreach (KeyValuePair<DateTime, EnergyBucket> pair in buckets)
                {
                    if (pair.Key >= start && pair.Key < endExclusive) sum += pair.Value.Wh;
                }
            }
            return sum;
        }

        public bool TryGetHour(DateTime hourStart, out double wh, out double seconds)
        {
            DateTime key = NormalizeHour(hourStart);
            lock (sync)
            {
                EnergyBucket bucket;
                if (buckets.TryGetValue(key, out bucket))
                {
                    wh = bucket.Wh;
                    seconds = bucket.Seconds;
                    return true;
                }
            }
            wh = 0;
            seconds = 0;
            return false;
        }

        public double SecondsInRange(DateTime start, DateTime endExclusive)
        {
            double sum = 0;
            lock (sync)
            {
                foreach (KeyValuePair<DateTime, EnergyBucket> pair in buckets)
                {
                    if (pair.Key >= start && pair.Key < endExclusive) sum += pair.Value.Seconds;
                }
            }
            return sum;
        }

        public int CountDaysWithData(DateTime start, DateTime endExclusive)
        {
            HashSet<DateTime> days = new HashSet<DateTime>();
            lock (sync)
            {
                foreach (KeyValuePair<DateTime, EnergyBucket> pair in buckets)
                {
                    if (pair.Key >= start && pair.Key < endExclusive && pair.Value.Wh > 0)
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
                foreach (KeyValuePair<DateTime, EnergyBucket> pair in buckets)
                {
                    if (pair.Value.Wh <= 0 && pair.Value.Seconds <= 0) continue;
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

        public List<EnergyBucket> Snapshot()
        {
            List<EnergyBucket> copy = new List<EnergyBucket>();
            lock (sync)
            {
                foreach (EnergyBucket bucket in buckets.Values)
                {
                    EnergyBucket item = new EnergyBucket();
                    item.Hour = bucket.Hour;
                    item.Wh = bucket.Wh;
                    item.Seconds = bucket.Seconds;
                    copy.Add(item);
                }
            }
            copy.Sort(delegate(EnergyBucket a, EnergyBucket b) { return a.Hour.CompareTo(b.Hour); });
            return copy;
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
                        EnergyBucket bucket = buckets[keys[i]];
                        sb.Append(keys[i].ToString("yyyy-MM-dd HH", CultureInfo.InvariantCulture));
                        sb.Append(',').Append(bucket.Wh.ToString("0.######", CultureInfo.InvariantCulture));
                        sb.Append(',').Append(bucket.Seconds.ToString("0.##", CultureInfo.InvariantCulture));
                        sb.AppendLine();
                    }
                    File.WriteAllText(tempPath, sb.ToString(), new UTF8Encoding(false));
                    if (File.Exists(filePath))
                    {
                        try
                        {
                            File.Replace(tempPath, filePath, backupPath);
                        }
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
