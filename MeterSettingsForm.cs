// 「组件与布局」设置对话框：勾选要显示的功能部件，选择横排或竖排。
using System;
using System.Drawing;
using System.Windows.Forms;

namespace TrayCpuMeter
{
    public sealed class MeterSettingsForm : Form
    {
        private readonly RadioButton verticalRadio;
        private readonly RadioButton horizontalRadio;
        private readonly CheckBox weatherBox;
        private readonly CheckBox cpuBox;
        private readonly CheckBox memoryBox;
        private readonly CheckBox powerBox;
        private readonly CheckBox energyBox;
        private readonly CheckBox netBox;
        private readonly CheckBox trafficBox;

        public MeterSettings Result { get; private set; }

        public MeterSettingsForm(MeterSettings current)
        {
            MeterSettings initial = (current ?? MeterSettings.CreateDefault()).Clone();
            Text = "组件与布局 · TrayCpuMeter";
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = Color.FromArgb(246, 246, 246);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(420, 458);

            Label title = new Label();
            title.Text = "任务栏读数显示设置";
            title.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold, GraphicsUnit.Point);
            title.ForeColor = Color.FromArgb(28, 28, 28);
            title.Location = new Point(20, 14);
            title.Size = new Size(380, 28);

            GroupBox orientBox = new GroupBox();
            orientBox.Text = "排列方式";
            orientBox.Location = new Point(20, 50);
            orientBox.Size = new Size(380, 92);

            verticalRadio = new RadioButton();
            verticalRadio.Text = "竖排（多行堆叠，较省横向空间）";
            verticalRadio.Location = new Point(16, 24);
            verticalRadio.Size = new Size(350, 24);
            orientBox.Controls.Add(verticalRadio);

            horizontalRadio = new RadioButton();
            horizontalRadio.Text = "横排（所有部件并排成一行）";
            horizontalRadio.Location = new Point(16, 54);
            horizontalRadio.Size = new Size(350, 24);
            orientBox.Controls.Add(horizontalRadio);

            GroupBox compBox = new GroupBox();
            compBox.Text = "显示的功能部件";
            compBox.Location = new Point(20, 150);
            compBox.Size = new Size(380, 216);

            weatherBox = MakeCheck(compBox, "天气（图标、地点、温度、状况）", 24);
            cpuBox = MakeCheck(compBox, "CPU 温度与占用", 50);
            memoryBox = MakeCheck(compBox, "内存用量与百分比", 76);
            powerBox = MakeCheck(compBox, "实时功耗（CPU 封装 + 独显）", 102);
            energyBox = MakeCheck(compBox, "累计用电（有史以来）", 128);
            netBox = MakeCheck(compBox, "实时网速（↓下载 ↑上传）", 154);
            trafficBox = MakeCheck(compBox, "今日累计流量", 180);

            Label hint = new Label();
            hint.Text = "隐藏的部件不再显示；采样与统计仍照常进行。\r\n至少保留一个显示部件。";
            hint.ForeColor = Color.FromArgb(120, 120, 120);
            hint.Font = new Font("Microsoft YaHei UI", 8f, FontStyle.Regular, GraphicsUnit.Point);
            hint.Location = new Point(20, 368);
            hint.Size = new Size(380, 38);

            Button allButton = MakeButton("全选", 20, 410, 64);
            allButton.Click += delegate
            {
                weatherBox.Checked = true;
                cpuBox.Checked = true;
                memoryBox.Checked = true;
                powerBox.Checked = true;
                energyBox.Checked = true;
                netBox.Checked = true;
                trafficBox.Checked = true;
            };
            Button defaultButton = MakeButton("恢复默认", 92, 410, 88);
            defaultButton.Click += delegate { LoadFrom(MeterSettings.CreateDefault()); };
            Button okButton = MakeButton("确定", 242, 410, 72);
            okButton.Click += OnOk;
            Button cancelButton = MakeButton("取消", 322, 410, 72);
            cancelButton.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };

            Controls.Add(title);
            Controls.Add(orientBox);
            Controls.Add(compBox);
            Controls.Add(hint);
            Controls.Add(allButton);
            Controls.Add(defaultButton);
            Controls.Add(okButton);
            Controls.Add(cancelButton);
            AcceptButton = okButton;
            CancelButton = cancelButton;

            LoadFrom(initial);
        }

        private static CheckBox MakeCheck(GroupBox parent, string text, int y)
        {
            CheckBox box = new CheckBox();
            box.Text = text;
            box.Location = new Point(16, y);
            box.Size = new Size(350, 22);
            box.BackColor = Color.Transparent;
            parent.Controls.Add(box);
            return box;
        }

        private static Button MakeButton(string text, int x, int y, int width)
        {
            Button button = new Button();
            button.Text = text;
            button.Location = new Point(x, y);
            button.Size = new Size(width, 30);
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = Color.FromArgb(205, 205, 205);
            button.UseVisualStyleBackColor = false;
            button.BackColor = Color.White;
            button.ForeColor = Color.FromArgb(32, 32, 32);
            return button;
        }

        private void LoadFrom(MeterSettings s)
        {
            verticalRadio.Checked = s.Orientation == MeterOrientation.Vertical;
            horizontalRadio.Checked = s.Orientation == MeterOrientation.Horizontal;
            weatherBox.Checked = s.ShowWeather;
            cpuBox.Checked = s.ShowCpu;
            memoryBox.Checked = s.ShowMemory;
            powerBox.Checked = s.ShowPower;
            energyBox.Checked = s.ShowEnergy;
            netBox.Checked = s.ShowNetSpeed;
            trafficBox.Checked = s.ShowTraffic;
        }

        private void OnOk(object sender, EventArgs e)
        {
            MeterSettings result = MeterSettings.CreateDefault();
            result.Orientation = horizontalRadio.Checked ? MeterOrientation.Horizontal : MeterOrientation.Vertical;
            result.ShowWeather = weatherBox.Checked;
            result.ShowCpu = cpuBox.Checked;
            result.ShowMemory = memoryBox.Checked;
            result.ShowPower = powerBox.Checked;
            result.ShowEnergy = energyBox.Checked;
            result.ShowNetSpeed = netBox.Checked;
            result.ShowTraffic = trafficBox.Checked;
            if (!result.AnyVisible)
            {
                MessageBox.Show(this, "至少保留一个显示部件。", "组件与布局",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Result = result;
            DialogResult = DialogResult.OK;
            Close();
        }

        // 供自动化测试：直接设置控件状态并确认结果（不弹出模态窗口）。
        public MeterSettings PreviewResult(MeterSettings s)
        {
            LoadFrom(s);
            MeterSettings result = MeterSettings.CreateDefault();
            result.Orientation = horizontalRadio.Checked ? MeterOrientation.Horizontal : MeterOrientation.Vertical;
            result.ShowWeather = weatherBox.Checked;
            result.ShowCpu = cpuBox.Checked;
            result.ShowMemory = memoryBox.Checked;
            result.ShowPower = powerBox.Checked;
            result.ShowEnergy = energyBox.Checked;
            result.ShowNetSpeed = netBox.Checked;
            result.ShowTraffic = trafficBox.Checked;
            return result;
        }
    }
}
