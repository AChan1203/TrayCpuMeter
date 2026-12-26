using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using TrayCpuMeter;

internal static class SettingsUiTest
{
    [STAThread]
    private static int Main(string[] args)
    {
        string outPath = Path.GetFullPath(args.Length > 0 ? args[0] : "settings-dialog.png");
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        MeterSettings current = MeterSettings.CreateDefault();
        current.Orientation = MeterOrientation.Horizontal;
        current.ShowPower = false;
        current.ShowTraffic = false;

        using (MeterSettingsForm form = new MeterSettingsForm(current))
        {
            // 校验对话框按传入设置初始化，并能通过选项产生新的配置
            MeterSettings expected = new MeterSettings();
            expected.Orientation = MeterOrientation.Horizontal;
            expected.ShowWeather = true;
            expected.ShowCpu = true;
            expected.ShowMemory = true;
            expected.ShowPower = false;
            expected.ShowEnergy = true;
            expected.ShowNetSpeed = true;
            expected.ShowTraffic = false;
            MeterSettings roundTrip = form.PreviewResult(current);
            if (roundTrip.Signature() != expected.Signature())
            {
                Console.Error.WriteLine("FAIL dialog round trip: " + roundTrip.Signature() + " vs " + expected.Signature());
                return 1;
            }
            MeterSettings vertical = new MeterSettings();
            vertical.Orientation = MeterOrientation.Vertical;
            vertical.ShowCpu = false;
            vertical.ShowWeather = false;
            vertical.ShowTraffic = false;
            MeterSettings roundTrip2 = form.PreviewResult(vertical);
            if (roundTrip2.Signature() != "V0011110")
            {
                Console.Error.WriteLine("FAIL dialog vertical toggle: " + roundTrip2.Signature());
                return 1;
            }
            form.PreviewResult(current);
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(40, 40);
            form.Show();
            for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(50); }
            using (Bitmap bmp = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                bmp.Save(outPath, ImageFormat.Png);
            }
            Console.WriteLine("dialog rendered " + form.Width + "x" + form.Height + " dpi=" + form.DeviceDpi + " client=" + form.ClientSize.Width + "x" + form.ClientSize.Height + " -> " + outPath); foreach (Control c in form.Controls) { Console.WriteLine("  " + c.GetType().Name + " bounds=" + c.Bounds + " font=" + c.Font.SizeInPoints); }
            form.Close();
        }
        Console.WriteLine("UI PASS");
        return 0;
    }
}
