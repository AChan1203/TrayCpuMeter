// 天气数据：Open-Meteo（免账号、免 API Key），后台每 10 分钟刷新一次，并缓存到磁盘。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace TrayCpuMeter
{
    public sealed class WeatherReading
    {
        public double TemperatureC;
        public double ApparentC;
        public double MaxC;
        public double MinC;
        public double Humidity;
        public double WindKmh;
        public int Code;
        public string Condition = "";
        public string Place = "";
        public DateTime FetchedUtc;
    }

    public static class WeatherCodes
    {
        public static string Describe(int code)
        {
            switch (code)
            {
                case 0: return "晴朗";
                case 1: return "晴间多云";
                case 2: return "多云";
                case 3: return "阴";
                case 45:
                case 48: return "雾";
                case 51:
                case 53:
                case 55:
                case 56:
                case 57: return "毛毛雨";
                case 61:
                case 63:
                case 65:
                case 66:
                case 67:
                case 80:
                case 81:
                case 82: return "雨";
                case 71:
                case 73:
                case 75:
                case 77:
                case 85:
                case 86: return "雪";
                case 95:
                case 96:
                case 99: return "雷雨";
                default: return "未知";
            }
        }

        // 0 晴 / 1 晴间多云 / 2 多云 / 3 阴 / 4 雾 / 5 雨 / 6 雪 / 7 雷雨
        public static int IconKind(int code)
        {
            if (code == 0) return 0;
            if (code == 1) return 1;
            if (code == 2) return 2;
            if (code == 3) return 3;
            if (code == 45 || code == 48) return 4;
            if (code >= 51 && code <= 67) return 5;
            if (code >= 80 && code <= 82) return 5;
            if (code >= 71 && code <= 77) return 6;
            if (code == 85 || code == 86) return 6;
            if (code >= 95) return 7;
            return 2;
        }
    }

    public sealed class WeatherService : IDisposable
    {
        public const double DefaultLatitude = 30.9248;
        public const double DefaultLongitude = 113.9165;
        public const string DefaultPlace = "孝感";
        public const int RefreshMinutes = 10;

        private readonly object sync = new object();
        private readonly ManualResetEvent stopSignal = new ManualResetEvent(false);
        private readonly ManualResetEvent refreshSignal = new ManualResetEvent(false);
        private readonly Thread worker;
        private readonly string cachePath;
        private WeatherReading reading;
        private string status = "初始化";
        private volatile bool disposed;

        public WeatherService() : this(DefaultCachePath)
        {
        }

        public WeatherService(string cachePath)
        {
            this.cachePath = cachePath;
            LoadCache();
            worker = new Thread(Run);
            worker.IsBackground = true;
            worker.Name = "TrayCpuMeter.Weather";
            worker.Start();
        }

        public static string DefaultCachePath
        {
            get
            {
                string overridePath = Environment.GetEnvironmentVariable("TCM_WEATHER_CACHE");
                if (!string.IsNullOrEmpty(overridePath)) return Path.GetFullPath(overridePath);
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CpuTrayMeter", "weather-cache.json");
            }
        }

        public WeatherReading Read()
        {
            lock (sync)
            {
                if (reading == null) return null;
                WeatherReading copy = new WeatherReading();
                copy.TemperatureC = reading.TemperatureC;
                copy.ApparentC = reading.ApparentC;
                copy.MaxC = reading.MaxC;
                copy.MinC = reading.MinC;
                copy.Humidity = reading.Humidity;
                copy.WindKmh = reading.WindKmh;
                copy.Code = reading.Code;
                copy.Condition = reading.Condition;
                copy.Place = reading.Place;
                copy.FetchedUtc = reading.FetchedUtc;
                return copy;
            }
        }

        public string Status
        {
            get { lock (sync) return status; }
        }

        public void RefreshNow()
        {
            refreshSignal.Set();
        }

        private void LoadCache()
        {
            try
            {
                if (!File.Exists(cachePath)) return;
                string text = File.ReadAllText(cachePath, Encoding.UTF8).Trim();
                if (text.Length == 0) return;
                WeatherReading cached;
                if (text.StartsWith("{"))
                {
                    // 新格式：合法的 JSON 缓存（与 .json 扩展名一致）。
                    cached = new JavaScriptSerializer().Deserialize<WeatherReading>(text);
                    if (cached == null || cached.FetchedUtc == default(DateTime)) return;
                }
                else
                {
                    // 兼容旧版本写入的管道分隔缓存，避免升级后首次启动丢失缓存。
                    string[] parts = text.Split('|');
                    if (parts.Length < 9) return;
                    cached = new WeatherReading();
                    cached.TemperatureC = double.Parse(parts[0], CultureInfo.InvariantCulture);
                    cached.ApparentC = double.Parse(parts[1], CultureInfo.InvariantCulture);
                    cached.MaxC = double.Parse(parts[2], CultureInfo.InvariantCulture);
                    cached.MinC = double.Parse(parts[3], CultureInfo.InvariantCulture);
                    cached.Humidity = double.Parse(parts[4], CultureInfo.InvariantCulture);
                    cached.WindKmh = double.Parse(parts[5], CultureInfo.InvariantCulture);
                    cached.Code = int.Parse(parts[6], CultureInfo.InvariantCulture);
                    cached.FetchedUtc = new DateTime(long.Parse(parts[7], CultureInfo.InvariantCulture), DateTimeKind.Utc);
                    cached.Place = parts[8];
                }
                cached.Condition = WeatherCodes.Describe(cached.Code);
                lock (sync)
                {
                    reading = cached;
                    status = "缓存";
                }
            }
            catch (Exception ex)
            {
                Diag.Log("weather cache: " + ex.Message);
            }
        }

        private void SaveCache(WeatherReading value)
        {
            try
            {
                string dir = Path.GetDirectoryName(cachePath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string json = new JavaScriptSerializer().Serialize(value);
                File.WriteAllText(cachePath, json, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                Diag.Log("weather cache write: " + ex.Message);
            }
        }

        private void Run()
        {
            while (!disposed)
            {
                DateTime started = DateTime.UtcNow;
                try
                {
                    WeatherReading fresh = Fetch();
                    lock (sync)
                    {
                        reading = fresh;
                        status = "正常";
                    }
                    SaveCache(fresh);
                }
                catch (Exception ex)
                {
                    lock (sync) status = ex.GetType().Name + ": " + ex.Message;
                    Diag.Log("weather fetch: " + ex.Message);
                }
                int waitMs = RefreshMinutes * 60 * 1000;
                bool hasReading;
                lock (sync) hasReading = reading != null;
                if (!hasReading) waitMs = 60 * 1000;
                int elapsed = (int)(DateTime.UtcNow - started).TotalMilliseconds;
                if (elapsed < waitMs) waitMs -= elapsed;
                if (waitMs < 5000) waitMs = 5000;
                int signal = WaitHandle.WaitAny(new WaitHandle[] { stopSignal, refreshSignal }, waitMs);
                if (signal == 1) refreshSignal.Reset();
            }
        }

        private static double SettingDouble(string name, double fallback)
        {
            string raw = Environment.GetEnvironmentVariable(name);
            double value;
            if (!string.IsNullOrEmpty(raw) &&
                double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value))
                return value;
            return fallback;
        }

        public static string BuildUrl()
        {
            string custom = Environment.GetEnvironmentVariable("TCM_WEATHER_URL");
            if (!string.IsNullOrEmpty(custom)) return custom;
            double lat = SettingDouble("TCM_WEATHER_LAT", DefaultLatitude);
            double lon = SettingDouble("TCM_WEATHER_LON", DefaultLongitude);
            return string.Format(CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}" +
                "&current=temperature_2m,relative_humidity_2m,apparent_temperature,weather_code,wind_speed_10m" +
                "&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=1", lat, lon);
        }

        public static string ResolvePlace()
        {
            string place = Environment.GetEnvironmentVariable("TCM_WEATHER_PLACE");
            return string.IsNullOrEmpty(place) ? DefaultPlace : place;
        }

        private WeatherReading Fetch()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)(3072 | 12288);
            }
            catch
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            }
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(BuildUrl());
            request.Method = "GET";
            request.Timeout = 12000;
            request.ReadWriteTimeout = 12000;
            request.UserAgent = "TrayCpuMeter/1.0";
            string json;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                json = reader.ReadToEnd();
            }
            return ParseOpenMeteo(json);
        }

        public static WeatherReading ParseOpenMeteo(string json)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            Dictionary<string, object> root = serializer.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new InvalidOperationException("weather: empty response");
            Dictionary<string, object> current = root["current"] as Dictionary<string, object>;
            if (current == null) throw new InvalidOperationException("weather: missing current");
            WeatherReading result = new WeatherReading();
            result.TemperatureC = ToDouble(current, "temperature_2m");
            result.ApparentC = ToDouble(current, "apparent_temperature");
            result.Humidity = ToDouble(current, "relative_humidity_2m");
            result.WindKmh = ToDouble(current, "wind_speed_10m");
            result.Code = (int)Math.Round(ToDouble(current, "weather_code"));
            result.Condition = WeatherCodes.Describe(result.Code);
            result.Place = ResolvePlace();
            Dictionary<string, object> daily = root["daily"] as Dictionary<string, object>;
            if (daily != null)
            {
                result.MaxC = FirstDouble(daily, "temperature_2m_max");
                result.MinC = FirstDouble(daily, "temperature_2m_min");
            }
            result.FetchedUtc = DateTime.UtcNow;
            return result;
        }

        private static double ToDouble(Dictionary<string, object> dict, string key)
        {
            object value;
            if (dict == null || !dict.TryGetValue(key, out value) || value == null)
                throw new InvalidOperationException("weather: missing " + key);
            return Convert.ToDouble(value, CultureInfo.InvariantCulture);
        }

        private static double FirstDouble(Dictionary<string, object> dict, string key)
        {
            object raw;
            if (dict == null || !dict.TryGetValue(key, out raw) || raw == null) return double.NaN;
            System.Collections.IEnumerable list = raw as System.Collections.IEnumerable;
            if (list == null) return double.NaN;
            foreach (object item in list)
                return Convert.ToDouble(item, CultureInfo.InvariantCulture);
            return double.NaN;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            stopSignal.Set();
            try { worker.Join(600); } catch { }
        }
    }
}
