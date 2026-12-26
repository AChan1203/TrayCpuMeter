using System;
using System.Collections.Generic;
using System.IO;
using TrayCpuMeter;

internal static class SettingsTest
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception("FAIL: " + name);
        Console.WriteLine("ok " + checks + " - " + name);
    }

    private static int Main(string[] args)
    {
        string workDir = Path.Combine(Environment.CurrentDirectory, "tools");
        string path = Path.Combine(workDir, "settings-test.ini");
        try
        {
            if (File.Exists(path)) File.Delete(path);

            MeterSettings d = MeterSettings.Load(path);
            Check(d.Orientation == MeterOrientation.Vertical && d.ShowWeather && d.ShowCpu && d.ShowMemory &&
                  d.ShowPower && d.ShowEnergy && d.ShowNetSpeed && d.ShowTraffic, "defaults: vertical, all visible");

            // 竖排行分组
            List<List<MeterComponent>> rows = MeterForm.BuildRows(d);
            Check(rows.Count == 3 && rows[0].Count == 2 && rows[1].Count == 3 && rows[2].Count == 2,
                "vertical rows: weather+cpu / memory+power+energy / net+traffic");
            Check(rows[0][0] == MeterComponent.Weather && rows[0][1] == MeterComponent.Cpu &&
                  rows[1][0] == MeterComponent.Memory && rows[1][1] == MeterComponent.Power &&
                  rows[1][2] == MeterComponent.Energy &&
                  rows[2][0] == MeterComponent.NetSpeed && rows[2][1] == MeterComponent.Traffic,
                "vertical row contents and order");

            // 横排：单行按固定顺序并排
            MeterSettings h = d.Clone();
            h.Orientation = MeterOrientation.Horizontal;
            List<List<MeterComponent>> hrows = MeterForm.BuildRows(h);
            Check(hrows.Count == 1 && hrows[0].Count == 7, "horizontal is a single row with all seven components");
            Check(hrows[0][0] == MeterComponent.Weather && hrows[0][6] == MeterComponent.Traffic,
                "horizontal order weather ... traffic");

            // 隐藏部件：整组为空时该行消失
            MeterSettings hidden = d.Clone();
            hidden.ShowWeather = false;
            hidden.ShowNetSpeed = false;
            hidden.ShowTraffic = false;
            List<List<MeterComponent>> hrows2 = MeterForm.BuildRows(hidden);
            Check(hrows2.Count == 2 && hrows2[0].Count == 1 && hrows2[0][0] == MeterComponent.Cpu &&
                  hrows2[1].Count == 3, "hiding weather and net group removes the third empty row");
            MeterSettings hidden2 = h.Clone();
            hidden2.ShowWeather = false;
            hidden2.ShowMemory = false;
            List<List<MeterComponent>> hrows3 = MeterForm.BuildRows(hidden2);
            Check(hrows3.Count == 1 && hrows3[0].Count == 5 && hrows3[0][0] == MeterComponent.Cpu &&
                  hrows3[0][1] == MeterComponent.Power, "horizontal skips hidden components");

            // 序列化往返
            MeterSettings s = MeterSettings.CreateDefault();
            s.Orientation = MeterOrientation.Horizontal;
            s.ShowWeather = false;
            s.ShowCpu = true;
            s.ShowMemory = false;
            s.ShowPower = true;
            s.ShowEnergy = false;
            s.ShowNetSpeed = true;
            s.ShowTraffic = false;
            Check(s.Save(path), "save succeeds");
            MeterSettings loaded = MeterSettings.Load(path);
            Check(loaded.Signature() == s.Signature(), "save/load round trip keeps layout and component flags");
            Check(loaded.Orientation == MeterOrientation.Horizontal && !loaded.ShowWeather && loaded.ShowMemory == false &&
                  loaded.ShowTraffic == false && loaded.ShowNetSpeed, "loaded values match");

            // 全隐藏容错回退
            MeterSettings none = MeterSettings.CreateDefault();
            none.ShowWeather = false; none.ShowCpu = false; none.ShowMemory = false; none.ShowPower = false;
            none.ShowEnergy = false; none.ShowNetSpeed = false; none.ShowTraffic = false;
            none.Save(path);
            MeterSettings fallback = MeterSettings.Load(path);
            Check(fallback.AnyVisible && fallback.ShowWeather && fallback.ShowTraffic,
                "all-hidden file falls back to all visible");

            // 行宽随部件数量收缩、横排单行宽度 >= 竖排单行最大宽度
            Check(MeterForm.BuildRows(s).Count == 1, "horizontal config has exactly one row");
            s.EnableAll();
            s.Orientation = MeterOrientation.Vertical;
            Check(MeterForm.BuildRows(s).Count == 3, "vertical all-visible has exactly three rows");

            // 行内注释与手误容错：README 示例里的 `layout=vertical  ; ...` 必须能正确解析
            MeterSettings commented = MeterSettings.FromText(
                "layout=horizontal  ; 横排\nweather=0 ; 隐藏\ncpu=1\npower=maybe\n");
            Check(commented.Orientation == MeterOrientation.Horizontal && !commented.ShowWeather &&
                  commented.ShowCpu && commented.ShowPower, "inline comments and unknown bool values are tolerated");

            Console.WriteLine("ALL PASS (" + checks + " checks)");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
