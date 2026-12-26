using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using TrayCpuMeter;

internal static class TrafficUiTest
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("usage: TrafficUiTest.exe sample.csv outDir");
            return 2;
        }
        string sample = Path.GetFullPath(args[0]);
        string outDir = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(outDir);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        TrafficStore store = new TrafficStore(sample);
        EnergyPeriodKind[] kinds = new EnergyPeriodKind[] {
            EnergyPeriodKind.Day, EnergyPeriodKind.Week, EnergyPeriodKind.Month,
            EnergyPeriodKind.Quarter, EnergyPeriodKind.Year
        };
        string[] names = new string[] { "day", "week", "month", "quarter", "year" };
        DateTime anchor = new DateTime(2026, 12, 26);

        for (int i = 0; i < kinds.Length; i++)
        {
            using (TrafficForm form = new TrafficForm(store))
            {
                form.ShowPeriod(kinds[i], anchor);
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
                    bmp.Save(Path.Combine(outDir, names[i] + ".png"), ImageFormat.Png);
                }
                Console.WriteLine(names[i] + " rendered " + form.Width + "x" + form.Height);
                form.Close();
                Application.DoEvents();
            }
        }
        return 0;
    }
}
