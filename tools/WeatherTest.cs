using System;
using System.IO;
using System.Threading;
using TrayCpuMeter;

internal static class WeatherTest
{
    private static int Main(string[] args)
    {
        string workDir = Path.Combine(Environment.CurrentDirectory, "tools");
        Diag.InitFrom(Path.Combine(workDir, "weather-test.diag.log"));
        string json = "{\"current\":{\"temperature_2m\":-1.8,\"relative_humidity_2m\":51," +
                      "\"apparent_temperature\":-5.2,\"weather_code\":0,\"wind_speed_10m\":11.0}," +
                      "\"daily\":{\"temperature_2m_max\":[5.6],\"temperature_2m_min\":[-4.4]}}";
        WeatherReading parsed = WeatherService.ParseOpenMeteo(json);
        if (Math.Abs(parsed.TemperatureC + 1.8) > 1e-6) { Console.WriteLine("FAIL temp"); return 1; }
        if (Math.Abs(parsed.ApparentC + 5.2) > 1e-6) { Console.WriteLine("FAIL apparent"); return 1; }
        if (Math.Abs(parsed.Humidity - 51) > 1e-6) { Console.WriteLine("FAIL humidity"); return 1; }
        if (Math.Abs(parsed.WindKmh - 11.0) > 1e-6) { Console.WriteLine("FAIL wind"); return 1; }
        if (parsed.Code != 0 || parsed.Condition != "晴朗") { Console.WriteLine("FAIL code"); return 1; }
        if (Math.Abs(parsed.MaxC - 5.6) > 1e-6 || Math.Abs(parsed.MinC + 4.4) > 1e-6) { Console.WriteLine("FAIL daily"); return 1; }
        Console.WriteLine("ok parse: " + parsed.Place + " " + parsed.TemperatureC + "C " + parsed.Condition);

        int[][] map = new int[][] {
            new int[] { 0, 0 }, new int[] { 1, 1 }, new int[] { 2, 2 }, new int[] { 3, 3 }, new int[] { 45, 4 },
            new int[] { 61, 5 }, new int[] { 80, 5 }, new int[] { 71, 6 }, new int[] { 86, 6 }, new int[] { 95, 7 }
        };
        foreach (int[] pair in map)
        {
            if (WeatherCodes.IconKind(pair[0]) != pair[1]) { Console.WriteLine("FAIL icon " + pair[0]); return 1; }
        }
        Console.WriteLine("ok icon mapping");

        string cache = Path.Combine(workDir, "weather-test-cache.txt");
        Console.WriteLine("cache path: " + cache);
        if (File.Exists(cache)) File.Delete(cache);
        using (WeatherService service = new WeatherService(cache))
        {
            DateTime end = DateTime.UtcNow.AddSeconds(20);
            while (DateTime.UtcNow < end && service.Read() == null) Thread.Sleep(200);
            WeatherReading live = service.Read();
            if (live == null) { Console.WriteLine("FAIL live fetch: " + service.Status); return 2; }
            Console.WriteLine("ok live: " + live.Place + " " + live.TemperatureC.ToString("0.0") + "C " +
                              live.Condition + " (code " + live.Code + ", " + service.Status + ")");
            DateTime cacheEnd = DateTime.UtcNow.AddSeconds(3);
            while (DateTime.UtcNow < cacheEnd && !File.Exists(cache)) Thread.Sleep(100);
            if (!File.Exists(cache)) { Console.WriteLine("FAIL cache file missing"); return 3; }
        }
        using (WeatherService cached = new WeatherService(cache))
        {
            WeatherReading r = cached.Read();
            if (r == null) { Console.WriteLine("FAIL cache not loaded"); return 4; }
            Console.WriteLine("ok cache reload: " + r.TemperatureC.ToString("0.0") + "C " + r.Condition);
        }
        Console.WriteLine("ALL PASS");
        return 0;
    }
}
