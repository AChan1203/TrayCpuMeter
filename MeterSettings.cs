// 任务栏读数显示设置：各功能部件可选装（显示/隐藏），整体排列可选横排或竖排。
// 保存在 %LOCALAPPDATA%\CpuTrayMeter\settings.ini（可用 TCM_SETTINGS_FILE 覆盖，便于测试）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace TrayCpuMeter
{
    public enum MeterOrientation
    {
        Vertical = 0,
        Horizontal = 1
    }

    public enum MeterComponent
    {
        Weather = 0,
        Cpu = 1,
        Memory = 2,
        Power = 3,
        Energy = 4,
        NetSpeed = 5,
        Traffic = 6
    }

    public sealed class MeterSettings
    {
        public MeterOrientation Orientation = MeterOrientation.Vertical;
        public bool ShowWeather = true;
        public bool ShowCpu = true;
        public bool ShowMemory = true;
        public bool ShowPower = true;
        public bool ShowEnergy = true;
        public bool ShowNetSpeed = true;
        public bool ShowTraffic = true;

        public static MeterSettings CreateDefault()
        {
            return new MeterSettings();
        }

        public static string DefaultPath
        {
            get
            {
                string overridePath = Environment.GetEnvironmentVariable("TCM_SETTINGS_FILE");
                if (!string.IsNullOrEmpty(overridePath)) return Path.GetFullPath(overridePath);
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CpuTrayMeter", "settings.ini");
            }
        }

        public MeterSettings Clone()
        {
            MeterSettings copy = new MeterSettings();
            copy.Orientation = Orientation;
            copy.ShowWeather = ShowWeather;
            copy.ShowCpu = ShowCpu;
            copy.ShowMemory = ShowMemory;
            copy.ShowPower = ShowPower;
            copy.ShowEnergy = ShowEnergy;
            copy.ShowNetSpeed = ShowNetSpeed;
            copy.ShowTraffic = ShowTraffic;
            return copy;
        }

        public bool IsVisible(MeterComponent component)
        {
            switch (component)
            {
                case MeterComponent.Weather: return ShowWeather;
                case MeterComponent.Cpu: return ShowCpu;
                case MeterComponent.Memory: return ShowMemory;
                case MeterComponent.Power: return ShowPower;
                case MeterComponent.Energy: return ShowEnergy;
                case MeterComponent.NetSpeed: return ShowNetSpeed;
                case MeterComponent.Traffic: return ShowTraffic;
                default: return false;
            }
        }

        public void SetVisible(MeterComponent component, bool visible)
        {
            switch (component)
            {
                case MeterComponent.Weather: ShowWeather = visible; break;
                case MeterComponent.Cpu: ShowCpu = visible; break;
                case MeterComponent.Memory: ShowMemory = visible; break;
                case MeterComponent.Power: ShowPower = visible; break;
                case MeterComponent.Energy: ShowEnergy = visible; break;
                case MeterComponent.NetSpeed: ShowNetSpeed = visible; break;
                case MeterComponent.Traffic: ShowTraffic = visible; break;
            }
        }

        public bool AnyVisible
        {
            get
            {
                return ShowWeather || ShowCpu || ShowMemory || ShowPower ||
                       ShowEnergy || ShowNetSpeed || ShowTraffic;
            }
        }

        public void EnableAll()
        {
            ShowWeather = true;
            ShowCpu = true;
            ShowMemory = true;
            ShowPower = true;
            ShowEnergy = true;
            ShowNetSpeed = true;
            ShowTraffic = true;
        }

        // 用于窗口重绘键：部件开关或排列方式变化必须触发重绘与重新测量。
        public string Signature()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(Orientation == MeterOrientation.Horizontal ? "H" : "V");
            foreach (MeterComponent c in new MeterComponent[] {
                MeterComponent.Weather, MeterComponent.Cpu, MeterComponent.Memory, MeterComponent.Power,
                MeterComponent.Energy, MeterComponent.NetSpeed, MeterComponent.Traffic })
                sb.Append(IsVisible(c) ? '1' : '0');
            return sb.ToString();
        }

        public static string ToText(MeterSettings s)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# TrayCpuMeter settings");
            sb.AppendLine("layout=" + (s.Orientation == MeterOrientation.Horizontal ? "horizontal" : "vertical"));
            sb.AppendLine("weather=" + (s.ShowWeather ? "1" : "0"));
            sb.AppendLine("cpu=" + (s.ShowCpu ? "1" : "0"));
            sb.AppendLine("memory=" + (s.ShowMemory ? "1" : "0"));
            sb.AppendLine("power=" + (s.ShowPower ? "1" : "0"));
            sb.AppendLine("energy=" + (s.ShowEnergy ? "1" : "0"));
            sb.AppendLine("net=" + (s.ShowNetSpeed ? "1" : "0"));
            sb.AppendLine("traffic=" + (s.ShowTraffic ? "1" : "0"));
            return sb.ToString();
        }

        private static bool TryParseBool(string value, out bool result)
        {
            string v = (value ?? "").Trim().ToLowerInvariant();
            if (v == "1" || v == "true" || v == "on" || v == "yes" || v == "显示" || v == "开")
            {
                result = true;
                return true;
            }
            if (v == "0" || v == "false" || v == "off" || v == "no" || v == "隐藏" || v == "关")
            {
                result = false;
                return true;
            }
            result = false;
            return false;
        }

        public static MeterSettings FromText(string text)
        {
            MeterSettings s = CreateDefault();
            if (string.IsNullOrEmpty(text)) return s;
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string value = line.Substring(eq + 1).Trim();
                // 支持行内注释：`weather=1  ; 显示`（README 示例即此写法）。
                int comment = value.IndexOfAny(new char[] { ';', '#' });
                if (comment >= 0) value = value.Substring(0, comment).Trim();
                bool flag;
                switch (key)
                {
                    case "layout":
                        string v = value.ToLowerInvariant();
                        if (v == "horizontal" || v == "h" || v == "横排") s.Orientation = MeterOrientation.Horizontal;
                        else if (v == "vertical" || v == "v" || v == "竖排") s.Orientation = MeterOrientation.Vertical;
                        break;
                    // 无法识别的取值保持默认（true），不因手误把部件隐藏掉。
                    case "weather":
                        if (TryParseBool(value, out flag)) s.ShowWeather = flag;
                        break;
                    case "cpu":
                        if (TryParseBool(value, out flag)) s.ShowCpu = flag;
                        break;
                    case "memory":
                        if (TryParseBool(value, out flag)) s.ShowMemory = flag;
                        break;
                    case "power":
                        if (TryParseBool(value, out flag)) s.ShowPower = flag;
                        break;
                    case "energy":
                        if (TryParseBool(value, out flag)) s.ShowEnergy = flag;
                        break;
                    case "net":
                    case "netspeed":
                        if (TryParseBool(value, out flag)) s.ShowNetSpeed = flag;
                        break;
                    case "traffic":
                        if (TryParseBool(value, out flag)) s.ShowTraffic = flag;
                        break;
                }
            }
            return s;
        }

        public static MeterSettings Load(string path)
        {
            MeterSettings s = CreateDefault();
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    s = FromText(File.ReadAllText(path, Encoding.UTF8));
            }
            catch
            {
                s = CreateDefault();
            }
            // 防御：外部编辑把部件全部隐藏时回退为全显示，避免读数窗口消失后无法再打开右键菜单。
            if (!s.AnyVisible) s.EnableAll();
            return s;
        }

        public bool Save(string path)
        {
            string full = null;
            string temp = null;
            try
            {
                full = Path.GetFullPath(string.IsNullOrEmpty(path) ? DefaultPath : path);
                string dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                temp = full + ".tmp";
                File.WriteAllText(temp, ToText(this), new UTF8Encoding(false));
                if (File.Exists(full))
                {
                    try
                    {
                        File.Replace(temp, full, null);
                    }
                    catch
                    {
                        // 某些文件系统不支持 Replace（或安全软件占用）：退化为覆盖复制，最后再删临时文件。
                        File.Copy(temp, full, true);
                        File.Delete(temp);
                    }
                }
                else
                {
                    File.Move(temp, full);
                }
                temp = null;
                return true;
            }
            catch
            {
                if (temp != null)
                {
                    try { if (File.Exists(temp)) File.Delete(temp); }
                    catch { }
                }
                return false;
            }
        }
    }
}
