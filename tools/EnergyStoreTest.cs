using System;
using System.IO;
using TrayCpuMeter;

internal static class EnergyStoreTest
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
        string path = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "energy-store-test.csv");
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
        EnergyStore store = new EnergyStore(path);
        store.Add(new DateTime(2026, 12, 21, 9, 0, 0), 3600, 100);   // 100 Wh
        store.Add(new DateTime(2026, 12, 21, 9, 30, 0), 1800, 200);  // 100 Wh
        store.Add(new DateTime(2026, 12, 22, 23, 30, 0), 1800, 60);  // 30 Wh
        store.Add(new DateTime(2026, 12, 23, 0, 10, 0), 600, 120);   // 20 Wh
        store.Add(new DateTime(2026, 12, 25, 12, 0, 0), 3600, 80);   // 80 Wh
        store.Add(new DateTime(2026, 12, 28, 0, 0, 0), 3600, 100);   // 100 Wh (next week)
        store.Add(new DateTime(2026, 12, 25, 12, 0, 0), 3600, -5);   // ignored
        store.Add(new DateTime(2026, 12, 25, 12, 0, 0), 0, 50);      // ignored

        double wh; double sec;
        Check(store.TryGetHour(new DateTime(2026, 12, 21, 9, 15, 0), out wh, out sec) && Near(wh, 200) && Near(sec, 5400),
            "hourly buckets merge within the same hour");
        Check(Near(store.TotalWh(new DateTime(2026, 12, 22), new DateTime(2026, 12, 23)), 30), "day total");
        Check(Near(store.TotalWh(new DateTime(2026, 12, 21), new DateTime(2026, 12, 28)), 330),
            "week total excludes next Monday 00:00");
        Check(Near(store.TotalWh(new DateTime(2026, 12, 1), new DateTime(2027, 1, 1)), 430), "month total");
        Check(Near(store.TotalWh(new DateTime(2026, 10, 1), new DateTime(2027, 1, 1)), 430), "quarter total");
        Check(Near(store.TotalWh(new DateTime(2026, 1, 1), new DateTime(2027, 1, 1)), 430), "year total");
        Check(store.CountDaysWithData(new DateTime(2026, 12, 21), new DateTime(2026, 12, 29)) == 5,
            "recorded day count");
        Check(Near(store.SecondsInRange(new DateTime(2026, 12, 21), new DateTime(2026, 12, 29)), 15000),
            "recorded seconds");

        DateTime start, end;
        EnergyPeriod.GetRange(EnergyPeriodKind.Week, new DateTime(2026, 12, 23), out start, out end);
        Check(start == new DateTime(2026, 12, 21) && end == new DateTime(2026, 12, 28), "week starts on Monday");
        EnergyPeriod.GetRange(EnergyPeriodKind.Quarter, new DateTime(2026, 11, 15), out start, out end);
        Check(start == new DateTime(2026, 10, 1) && end == new DateTime(2027, 1, 1), "Q4 range");
        Check(EnergyPeriod.Move(EnergyPeriodKind.Month, new DateTime(2026, 1, 31), 1) == new DateTime(2026, 2, 1),
            "month navigation is normalized");
        Check(EnergyPeriod.Move(EnergyPeriodKind.Week, new DateTime(2026, 12, 23), 1) == new DateTime(2026, 12, 28),
            "week navigation");
        Check(EnergyPeriod.Move(EnergyPeriodKind.Quarter, new DateTime(2026, 11, 15), 1) == new DateTime(2027, 1, 1),
            "quarter navigation crosses year");
        Check(EnergyPeriod.Move(EnergyPeriodKind.Year, new DateTime(2026, 6, 1), -1) == new DateTime(2025, 1, 1),
            "year navigation");

        Check(store.Save(), "save succeeds");
        EnergyStore reloaded = new EnergyStore(path);
        Check(Near(reloaded.TotalWh(new DateTime(2026, 1, 1), new DateTime(2027, 1, 1)), 430),
            "reload preserves totals");
        Check(File.ReadAllText(path).StartsWith("hour,wh,seconds"), "csv header written");

        File.AppendAllText(path, "garbage line\n2026-12-31 10,nan,10\n2026-12-31 11,-5,10\n");
        EnergyStore tolerant = new EnergyStore(path);
        Check(Near(tolerant.TotalWh(new DateTime(2026, 1, 1), new DateTime(2027, 1, 1)), 430),
            "malformed csv lines ignored");

        // “全部（有史以来）”范围：标题、不翻页、无界区间、数据起止日与总累计
        Check(EnergyPeriod.Title(EnergyPeriodKind.All, new DateTime(2026, 12, 26)) == "有史以来（全部记录）",
            "all-time title");
        Check(EnergyPeriod.Move(EnergyPeriodKind.All, new DateTime(2026, 12, 26), 1) ==
              EnergyPeriod.Move(EnergyPeriodKind.All, new DateTime(2026, 12, 26), -1),
            "all-time period does not navigate");
        DateTime allStart, allEnd;
        EnergyPeriod.GetRange(EnergyPeriodKind.All, new DateTime(2026, 12, 26), out allStart, out allEnd);
        Check(allStart == DateTime.MinValue && allEnd == DateTime.MaxValue, "all-time range is unbounded");
        DateTime firstDay, lastDayExclusive;
        Check(tolerant.TryGetDataRange(out firstDay, out lastDayExclusive) &&
              firstDay == new DateTime(2026, 12, 21) && lastDayExclusive == new DateTime(2026, 12, 29),
            "all-time data range bounds");
        Check(Near(tolerant.TotalWh(DateTime.MinValue, DateTime.MaxValue), 430), "all-time total");
        Check(tolerant.CountDaysWithData(DateTime.MinValue, DateTime.MaxValue) == 5, "all-time recorded days");

        // 异常年份被过滤，避免“全部”视图按上千年展开
        File.AppendAllText(path, "0001-01-01 00,999,3600\n9999-12-31 23,999,3600\n");
        EnergyStore filtered = new EnergyStore(path);
        Check(Near(filtered.TotalWh(DateTime.MinValue, DateTime.MaxValue), 430), "implausible years ignored");

        // 空库：全部视图没有数据范围，总计为 0
        if (File.Exists(path + ".empty")) File.Delete(path + ".empty");
        EnergyStore emptyStore = new EnergyStore(path + ".empty");
        DateTime dummyFirst, dummyLast;
        Check(!emptyStore.TryGetDataRange(out dummyFirst, out dummyLast) &&
              Near(emptyStore.TotalWh(DateTime.MinValue, DateTime.MaxValue), 0), "empty store has no data range");
    }

    private static void GenerateSample(string path)
    {
        if (File.Exists(path)) File.Delete(path);
        string dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        EnergyStore store = new EnergyStore(path);
        DateTime day = new DateTime(2026, 1, 1);
        DateTime lastDay = new DateTime(2026, 12, 26);
        float[] profile = new float[] {
            0.20f, 0.16f, 0.14f, 0.14f, 0.14f, 0.18f, 0.35f, 0.60f, 0.85f, 0.95f, 1.00f, 1.05f,
            1.10f, 1.05f, 0.95f, 0.90f, 0.95f, 1.10f, 1.30f, 1.45f, 1.50f, 1.30f, 0.90f, 0.45f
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
            double dailyKwh = 2.1 + r1 * 1.3 + (weekend ? 0.9 : 0) + 0.4 * Math.Sin(day.DayOfYear / 18.0);
            int maxHour = 24;
            double factor = 1.0;
            if (day == lastDay)
            {
                maxHour = 4;
                factor = 0.55;
            }
            for (int h = 0; h < maxHour; h++)
            {
                double hourKwh = dailyKwh * factor * profile[h] / sum;
                double watts = hourKwh * 1000.0;
                store.Add(day.AddHours(h), 3600, watts);
            }
            day = day.AddDays(1);
        }
        if (!store.Save()) throw new Exception("sample save failed: " + store.LastError);
        Console.WriteLine("sample written: " + Path.GetFullPath(path));
    }
}
