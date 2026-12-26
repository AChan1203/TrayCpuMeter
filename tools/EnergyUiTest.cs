using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using TrayCpuMeter;

internal static class EnergyUiTest
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("usage: EnergyUiTest.exe sample.csv outDir");
            return 2;
        }
        string sample = Path.GetFullPath(args[0]);
        string outDir = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(outDir);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        EnergyStore store = new EnergyStore(sample);

        // 用电统计默认范围必须是“全部（有史以来）”
        using (EnergyForm defaultForm = new EnergyForm(store))
        {
            if (defaultForm.CurrentPeriod != EnergyPeriodKind.All)
            {
                Console.Error.WriteLine("FAIL: EnergyForm default period is " + defaultForm.CurrentPeriod + ", expected All");
                return 3;
            }
            Console.WriteLine("ok default period = " + defaultForm.CurrentPeriod);
            if (!NavDisabled(defaultForm)) { Console.Error.WriteLine("FAIL: nav controls not disabled in All view"); return 4; }
            Console.WriteLine("ok All view disables prev/next/today/datePicker");
            defaultForm.ShowPeriod(EnergyPeriodKind.Day, DateTime.Today);
            if (NavDisabled(defaultForm)) { Console.Error.WriteLine("FAIL: nav controls still disabled in Day view"); return 5; }
            Console.WriteLine("ok Day view re-enables navigation controls");
        }

        EnergyPeriodKind[] kinds = new EnergyPeriodKind[] {
            EnergyPeriodKind.All, EnergyPeriodKind.Day, EnergyPeriodKind.Week,
            EnergyPeriodKind.Month, EnergyPeriodKind.Quarter, EnergyPeriodKind.Year
        };
        string[] names = new string[] { "all", "day", "week", "month", "quarter", "year" };
        DateTime anchor = new DateTime(2026, 12, 26);

        for (int i = 0; i < kinds.Length; i++)
        {
            Render(store, kinds[i], anchor, Path.Combine(outDir, names[i] + ".png"));
        }

        // 短跨度（<=92 天）的全部视图按天展示
        string shortPath = Path.Combine(outDir, "short-energy-data.csv");
        if (File.Exists(shortPath)) File.Delete(shortPath);
        EnergyStore shortStore = new EnergyStore(shortPath);
        for (int d = 0; d < 10; d++)
        {
            DateTime day = new DateTime(2026, 12, 17).AddDays(d);
            shortStore.Add(day.AddHours(12), 3600, 120 + d * 30);
        }
        shortStore.Save();
        Render(shortStore, EnergyPeriodKind.All, anchor, Path.Combine(outDir, "all-daily.png"));

        // 空数据显示“暂无数据”，不报错
        string emptyPath = Path.Combine(outDir, "empty-energy-data.csv");
        if (File.Exists(emptyPath)) File.Delete(emptyPath);
        Render(new EnergyStore(emptyPath), EnergyPeriodKind.All, anchor, Path.Combine(outDir, "all-empty.png"));
        return 0;
    }

    private static void Render(EnergyStore store, EnergyPeriodKind kind, DateTime anchor, string path)
    {
        using (EnergyForm form = new EnergyForm(store))
        {
            form.ShowPeriod(kind, anchor);
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(30, 30);
            form.Show();
            form.Activate();
            for (int j = 0; j < 10; j++)
            {
                Application.DoEvents();
                Thread.Sleep(50);
            }
            using (Bitmap bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(path, ImageFormat.Png);
            }
            Console.WriteLine(Path.GetFileName(path) + " rendered " + form.Width + "x" + form.Height);
            form.Close();
            Application.DoEvents();
        }
    }

    // 检查导航按钮与日期选择器是否全部禁用。
    private static bool NavDisabled(Control root)
    {
        int found = 0;
        bool allDisabled = true;
        CheckControls(root, ref found, ref allDisabled);
        return found >= 4 && allDisabled;
    }

    private static void CheckControls(Control root, ref int found, ref bool allDisabled)
    {
        foreach (Control c in root.Controls)
        {
            if (c is Button || c is DateTimePicker)
            {
                string text = c is Button ? (c.Text ?? "") : "";
                if (c is DateTimePicker || text == "◀" || text == "▶" || text == "今天")
                {
                    found++;
                    if (c.Enabled) allDisabled = false;
                }
            }
            CheckControls(c, ref found, ref allDisabled);
        }
    }
}
