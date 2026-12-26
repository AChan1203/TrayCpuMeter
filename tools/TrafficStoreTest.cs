using System;
using System.IO;
using TrayCpuMeter;

internal static class TrafficStoreTest
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception("FAIL: " + name);
        Console.WriteLine("ok " + checks + " - " + name);
    }

    private static bool Near(double a, double b)
    {
        return Math.Abs(a - b) < 1e-6;
    }

    private static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--sample")
        {
            GenerateSample(args[1]);
            return 0;
        }
        string path = args.Length > 0 ? args[0] : "traffic-store-test.csv";
        try
        {
            if (File.Exists(path)) File.Delete(path);
            RunTests(path);
            Console.WriteLine("ALL PASS (" + checks + " checks)");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static void RunTests(string path)
    {
        TrafficStore store = new TrafficStore(path);
        store.Add(new DateTime(2026, 12, 21, 9, 0, 0), 3600, 1000, 100);
        store.Add(new DateTime(2026, 12, 21, 9, 30, 0), 1800, 500, 50);
        store.Add(new DateTime(2026, 12, 22, 23, 30, 0), 1800, 300, 30);
        store.Add(new DateTime(2026, 12, 23, 0, 10, 0), 600, 200, 20);
        store.Add(new DateTime(2026, 12, 25, 12, 0, 0), 3600, 800, 80);
        store.Add(new DateTime(2026, 12, 28, 0, 0, 0), 3600, 1000, 100);
        store.Add(new DateTime(2026, 12, 25, 12, 0, 0), 3600, -5, 10);
        store.Add(new DateTime(2026, 12, 25, 12, 0, 0), 0, -10, -10);
        store.Add(new DateTime(2026, 12, 25, 12, 0, 0), 10, 0, 0);

        double rx, tx, sec;
        Check(store.TryGetHour(new DateTime(2026, 12, 21, 9, 15, 0), out rx, out tx, out sec) &&
              Near(rx, 1500) && Near(tx, 150) && Near(sec, 5400), "hourly buckets merge within the same hour");
        Check(Near(store.TotalBytes(new DateTime(2026, 12, 22), new DateTime(2026, 12, 23)), 330), "day total");
        Check(Near(store.TotalRx(new DateTime(2026, 12, 21), new DateTime(2026, 12, 28)), 2800) &&
              Near(store.TotalTx(new DateTime(2026, 12, 21), new DateTime(2026, 12, 28)), 280), "week rx/tx excludes next Monday");
        Check(Near(store.TotalBytes(new DateTime(2026, 12, 1), new DateTime(2027, 1, 1)), 4180), "month total");
        Check(Near(store.TotalBytes(new DateTime(2026, 10, 1), new DateTime(2027, 1, 1)), 4180), "quarter total");
        Check(Near(store.TotalBytes(new DateTime(2026, 1, 1), new DateTime(2027, 1, 1)), 4180), "year total");
        Check(store.CountDaysWithData(new DateTime(2026, 12, 21), new DateTime(2026, 12, 29)) == 5, "recorded day count");
        Check(Near(store.SecondsInRange(new DateTime(2026, 12, 21), new DateTime(2026, 12, 29)), 15010), "recorded seconds");

        DateTime start, end;
        EnergyPeriod.GetRange(EnergyPeriodKind.Week, new DateTime(2026, 12, 23), out start, out end);
        Check(start == new DateTime(2026, 12, 21) && end == new DateTime(2026, 12, 28), "week starts on Monday");
        Check(EnergyPeriod.Move(EnergyPeriodKind.Quarter, new DateTime(2026, 11, 15), 1) == new DateTime(2027, 1, 1),
            "quarter navigation crosses year");

        Check(store.Save(), "save succeeds");
        TrafficStore reloaded = new TrafficStore(path);
        Check(Near(reloaded.TotalBytes(new DateTime(2026, 1, 1), new DateTime(2027, 1, 1)), 4180), "reload preserves totals");
        Check(File.ReadAllText(path).StartsWith("hour,rxbytes,txbytes,seconds"), "csv header written");

        File.AppendAllText(path, "garbage line\n2026-12-31 10,nan,10,10\n2026-12-31 11,-5,10,10\n");
        TrafficStore tolerant = new TrafficStore(path);
        Check(Near(tolerant.TotalBytes(new DateTime(2026, 1, 1), new DateTime(2027, 1, 1)), 4180), "malformed csv lines ignored");

        Check(NetFormat.FormatBytes(0) == "0B" && NetFormat.FormatBytes(1023) == "1023B" &&
              NetFormat.FormatBytes(1024) == "1.00KB" && NetFormat.FormatBytes(1536) == "1.50KB" &&
              NetFormat.FormatBytes(1048576 * 2.45) == "2.45MB" && NetFormat.FormatBytes(1073741824.0 * 1.28) == "1.28GB",
            "byte formatting");
        Check(NetFormat.FormatRate(1024 * 156, true) == "156K/s" && NetFormat.FormatRate(1024 * 1024 * 2.45, true) == "2.45M/s" &&
              NetFormat.FormatRate(1024 * 156, false) == "156KB/s" && NetFormat.FormatRate(-1, true) == "--",
            "rate formatting");

        // “全部（有史以来）”范围：数据起止日、收发同一快照的累计总量
        DateTime firstDay, lastDayExclusive;
        Check(tolerant.TryGetDataRange(out firstDay, out lastDayExclusive) &&
              firstDay == new DateTime(2026, 12, 21) && lastDayExclusive == new DateTime(2026, 12, 29),
            "all-time data range bounds");
        double allRx, allTx;
        tolerant.GetTotals(DateTime.MinValue, DateTime.MaxValue, out allRx, out allTx);
        Check(Near(allRx, 3800) && Near(allTx, 380) && Near(tolerant.TotalBytes(DateTime.MinValue, DateTime.MaxValue), 4180),
            "all-time rx/tx totals");
        Check(tolerant.CountDaysWithData(DateTime.MinValue, DateTime.MaxValue) == 5, "all-time recorded days");
        Check(Near(tolerant.SecondsInRange(DateTime.MinValue, DateTime.MaxValue), 15010), "all-time recorded seconds");

        // 异常年份被过滤，避免“全部”视图按上千年展开
        File.AppendAllText(path, "0001-01-01 00,999,999,3600\n9999-12-31 23,999,999,3600\n");
        TrafficStore filtered = new TrafficStore(path);
        Check(Near(filtered.TotalBytes(DateTime.MinValue, DateTime.MaxValue), 4180), "implausible years ignored");

        // 空库：全部视图没有数据范围，总计为 0
        if (File.Exists(path + ".empty")) File.Delete(path + ".empty");
        TrafficStore emptyStore = new TrafficStore(path + ".empty");
        DateTime dummyFirst, dummyLast;
        double emptyRx, emptyTx;
        Check(!emptyStore.TryGetDataRange(out dummyFirst, out dummyLast), "empty store has no data range");
        emptyStore.GetTotals(DateTime.MinValue, DateTime.MaxValue, out emptyRx, out emptyTx);
        Check(Near(emptyRx, 0) && Near(emptyTx, 0), "empty store all-time totals are zero");
    }

    private static void GenerateSample(string path)
    {
        if (File.Exists(path)) File.Delete(path);
        string dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        TrafficStore store = new TrafficStore(path);
        DateTime day = new DateTime(2026, 1, 1);
        DateTime lastDay = new DateTime(2026, 12, 26);
        float[] profile = new float[] {
            0.15f, 0.10f, 0.08f, 0.06f, 0.06f, 0.08f, 0.20f, 0.45f, 0.70f, 0.85f, 0.95f, 1.00f,
            1.05f, 1.00f, 0.95f, 0.90f, 0.95f, 1.10f, 1.35f, 1.60f, 1.85f, 1.75f, 1.20f, 0.55f
        };
        float sum = 0;
        for (int i = 0; i < profile.Length; i++) sum += profile[i];
        int seed = 20261226;
        while (day <= lastDay)
        {
            seed = seed * 1103515245 + 12345;
            double r1 = ((seed >> 8) & 0xFFFF) / 65535.0;
            seed = seed * 1103515245 + 12345;
            double r2 = ((seed >> 8) & 0xFFFF) / 65535.0;
            bool weekend = day.DayOfWeek == DayOfWeek.Saturday || day.DayOfWeek == DayOfWeek.Sunday;
            double dailyGb = 3.0 + r1 * 7.5 + (weekend ? 3.0 : 0) + 1.0 * Math.Sin(day.DayOfYear / 24.0);
            double dailyBytes = dailyGb * 1024.0 * 1024.0 * 1024.0;
            int maxHour = 24;
            double factor = 1.0;
            if (day == lastDay)
            {
                maxHour = 10;
                factor = 0.35 + r2 * 0.25;
            }
            for (int h = 0; h < maxHour; h++)
            {
                double total = dailyBytes * factor * profile[h] / sum;
                double down = total * (0.80 + 0.06 * Math.Sin(h * 1.7 + day.DayOfYear));
                double up = total - down;
                store.Add(day.AddHours(h), 3600, down, up);
            }
            day = day.AddDays(1);
        }
        if (!store.Save()) throw new Exception("sample save failed: " + store.LastError);
        Console.WriteLine("sample written: " + Path.GetFullPath(path) + " total=" +
                          NetFormat.FormatBytes(store.TotalBytes(new DateTime(2026, 1, 1), new DateTime(2027, 1, 1))));
    }
}
