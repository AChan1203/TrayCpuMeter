// 流量统计窗口：与用电统计同风格，按 日/周/月/季/年 查询，并可选取任意一天。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace TrayCpuMeter
{
    public sealed class TrafficPoint
    {
        public string Label = "";
        public string FullLabel = "";
        public string AxisLabel = "";
        public double RxBytes;
        public double TxBytes;
        public double TotalBytes { get { return RxBytes + TxBytes; } }
    }

    // 下载/上传堆叠柱状图：底部蓝色为下载（接收），顶部橙色为上传（发送）。
    public sealed class TrafficChart : Control
    {
        private const int Divisions = 4;
        private readonly List<TrafficPoint> points = new List<TrafficPoint>();
        private int hoverIndex = -1;
        private float hoverX;
        private RectangleF plotRect;

        public TrafficChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        public void SetPoints(List<TrafficPoint> source)
        {
            points.Clear();
            if (source != null) points.AddRange(source);
            hoverIndex = -1;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int found = -1;
            if (plotRect.Width > 0 && plotRect.Height > 0 && e.X >= plotRect.Left &&
                e.X <= plotRect.Right && e.Y >= plotRect.Top && e.Y <= plotRect.Bottom + 26)
            {
                double slot = plotRect.Width / Math.Max(1, points.Count);
                found = (int)((e.X - plotRect.Left) / slot);
                if (found < 0 || found >= points.Count) found = -1;
            }
            if (found != hoverIndex)
            {
                hoverIndex = found;
                hoverX = e.X;
                Invalidate();
            }
            else if (found >= 0)
            {
                hoverX = e.X;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverIndex != -1)
            {
                hoverIndex = -1;
                Invalidate();
            }
        }

        private static double NiceMax(double max, int divisions)
        {
            if (max <= 0) return 1.0;
            double raw = max / divisions;
            double mag = Math.Pow(10.0, Math.Floor(Math.Log10(raw)));
            double norm = raw / mag;
            double nice;
            if (norm <= 1.0) nice = 1.0;
            else if (norm <= 2.0) nice = 2.0;
            else if (norm <= 2.5) nice = 2.5;
            else if (norm <= 5.0) nice = 5.0;
            else nice = 10.0;
            return nice * mag * divisions;
        }

        private static string AxisFormat(double step)
        {
            if (step >= 1.0) return "0";
            if (step >= 0.1) return "0.0";
            if (step >= 0.01) return "0.00";
            return "0.000";
        }

        private static double ChooseUnit(double maxBytes)
        {
            double unit = 1.0;
            double[] units = new double[] { 1.0, 1024.0, 1024.0 * 1024, 1024.0 * 1024 * 1024, 1024.0 * 1024 * 1024 * 1024 };
            foreach (double candidate in units)
            {
                unit = candidate;
                if (maxBytes / candidate < 1024.0) break;
            }
            return unit;
        }

        private static string UnitName(double unit)
        {
            if (unit >= 1024.0 * 1024 * 1024 * 1024) return "TB";
            if (unit >= 1024.0 * 1024 * 1024) return "GB";
            if (unit >= 1024.0 * 1024) return "MB";
            if (unit >= 1024.0) return "KB";
            return "B";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.White);
            float s = Math.Max(1f, DeviceDpi / 96f);
            using (Pen border = new Pen(Color.FromArgb(226, 226, 226)))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

            using (Font titleFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold, GraphicsUnit.Point))
            using (Font tickFont = new Font("Microsoft YaHei UI", 8f, FontStyle.Regular, GraphicsUnit.Point))
            using (Font labelFont = new Font("Microsoft YaHei UI", 8f, FontStyle.Regular, GraphicsUnit.Point))
            using (SolidBrush titleBrush = new SolidBrush(Color.FromArgb(38, 38, 38)))
            using (SolidBrush tickBrush = new SolidBrush(Color.FromArgb(110, 110, 110)))
            using (SolidBrush axisBrush = new SolidBrush(Color.FromArgb(70, 70, 70)))
            using (SolidBrush emptyBrush = new SolidBrush(Color.FromArgb(140, 140, 140)))
            using (Pen gridPen = new Pen(Color.FromArgb(238, 238, 238)))
            using (Pen axisPen = new Pen(Color.FromArgb(210, 210, 210)))
            using (SolidBrush downloadBrush = new SolidBrush(Color.FromArgb(47, 127, 216)))
            using (SolidBrush uploadBrush = new SolidBrush(Color.FromArgb(224, 122, 57)))
            using (StringFormat titleFormat = new StringFormat())
            using (StringFormat rightFormat = new StringFormat())
            using (StringFormat centerFormat = new StringFormat())
            {
                titleFormat.Alignment = StringAlignment.Near;
                titleFormat.LineAlignment = StringAlignment.Center;
                rightFormat.Alignment = StringAlignment.Far;
                rightFormat.LineAlignment = StringAlignment.Center;
                centerFormat.Alignment = StringAlignment.Center;
                centerFormat.LineAlignment = StringAlignment.Center;

                double max = 0;
                for (int i = 0; i < points.Count; i++)
                    if (points[i].TotalBytes > max) max = points[i].TotalBytes;
                double unit = ChooseUnit(max);
                string unitName = UnitName(unit);
                g.DrawString("流量趋势（" + unitName + "）", titleFont, titleBrush,
                    new PointF(16 * s, 16 * s), titleFormat);

                // 图例（右对齐，从右往左依次：上传、下载）
                float legendRight = Width - 18f * s;
                float legendY = 16f * s;
                using (SolidBrush legendText = new SolidBrush(Color.FromArgb(70, 70, 70)))
                {
                    float sw = 10f * s;
                    float gapAfterSquare = 4f * s;
                    float gapBetween = 12f * s;
                    float wUpload = g.MeasureString("上传", tickFont).Width;
                    float wDownload = g.MeasureString("下载", tickFont).Width;
                    float xUploadText = legendRight - wUpload;
                    g.DrawString("上传", tickFont, legendText, new PointF(xUploadText, legendY), titleFormat);
                    g.FillRectangle(uploadBrush, xUploadText - gapAfterSquare - sw, legendY + 3 * s, sw, sw);
                    float xDownloadText = xUploadText - gapAfterSquare - sw - gapBetween - wDownload;
                    g.DrawString("下载", tickFont, legendText, new PointF(xDownloadText, legendY), titleFormat);
                    g.FillRectangle(downloadBrush, xDownloadText - gapAfterSquare - sw, legendY + 3 * s, sw, sw);
                }

                float left = 62f * s, top = 40f * s, right = Width - 18f * s, bottom = Height - 30f * s;
                if (right - left < 30 || bottom - top < 30)
                {
                    plotRect = RectangleF.Empty;
                    return;
                }
                plotRect = new RectangleF(left, top, right - left, bottom - top);

                if (points.Count == 0 || max <= 0)
                {
                    g.DrawLine(axisPen, left, bottom, right, bottom);
                    g.DrawString("暂无流量记录", labelFont, emptyBrush,
                        new RectangleF(left, top, right - left, bottom - top), centerFormat);
                    return;
                }

                double yMax = NiceMax(max / unit, Divisions);
                double step = yMax / Divisions;
                string yFormat = AxisFormat(step);
                for (int i = 0; i <= Divisions; i++)
                {
                    float y = bottom - (bottom - top) * i / Divisions;
                    if (i > 0) g.DrawLine(gridPen, left, y, right, y);
                    string text = (step * i).ToString(yFormat, CultureInfo.InvariantCulture);
                    g.DrawString(text, tickFont, tickBrush,
                        new RectangleF(4 * s, y - 9 * s, left - 12 * s, 18 * s), rightFormat);
                }
                g.DrawLine(axisPen, left, bottom, right, bottom);

                double slot = (right - left) / points.Count;
                float barWidth = (float)Math.Min(34.0 * s, Math.Max(2.0 * s, slot * 0.62));
                for (int i = 0; i < points.Count; i++)
                {
                    double total = points[i].TotalBytes;
                    if (total <= 0) continue;
                    float h = (float)((bottom - top) * (total / unit) / yMax);
                    if (h < 0.6f * s) h = 0.6f * s;
                    float x = (float)(left + slot * i + (slot - barWidth) / 2.0);
                    float rxH = (float)(h * (points[i].RxBytes / total));
                    float txH = h - rxH;
                    g.FillRectangle(downloadBrush, x, bottom - rxH, barWidth, rxH);
                    if (txH > 0) g.FillRectangle(uploadBrush, x, bottom - h, barWidth, txH);
                }

                for (int i = 0; i < points.Count; i++)
                {
                    string axis = points[i].AxisLabel;
                    if (string.IsNullOrEmpty(axis)) continue;
                    float cx = (float)(left + slot * (i + 0.5));
                    g.DrawString(axis, tickFont, axisBrush,
                        new RectangleF(cx - 32 * s, bottom + 4 * s, 64 * s, 20 * s), centerFormat);
                }

                if (hoverIndex >= 0 && hoverIndex < points.Count)
                {
                    TrafficPoint hp = points[hoverIndex];
                    string tip = hp.FullLabel + "  总 " + NetFormat.FormatBytes(hp.TotalBytes) +
                                 "  ↓" + NetFormat.FormatBytes(hp.RxBytes) +
                                 "  ↑" + NetFormat.FormatBytes(hp.TxBytes);
                    SizeF size = g.MeasureString(tip, labelFont);
                    float tx = hoverX - size.Width / 2f;
                    if (tx < left) tx = left;
                    if (tx + size.Width + 14 * s > right) tx = right - size.Width - 14 * s;
                    float ty = top + 2 * s;
                    using (SolidBrush bg = new SolidBrush(Color.FromArgb(236, 32, 32, 32)))
                    using (SolidBrush fg = new SolidBrush(Color.White))
                    {
                        g.FillRectangle(bg, tx, ty, size.Width + 14 * s, size.Height + 8 * s);
                        g.DrawString(tip, labelFont, fg, new PointF(tx + 7 * s, ty + 4 * s));
                    }
                }
            }
        }
    }

    public sealed class TrafficForm : Form
    {
        private readonly TrafficStore store;
        private readonly List<Button> periodButtons = new List<Button>();
        private readonly ToolTip toolTip = new ToolTip();
        private EnergyPeriodKind kind = EnergyPeriodKind.Day;
        private DateTime anchor = DateTime.Today;
        private bool suppressDateEvent;
        private Button prevButton, nextButton, todayButton, refreshButton;
        private DateTimePicker datePicker;
        private Label titleLabel, footerLabel;
        private StatCard[] cards = new StatCard[3];
        private TrafficChart chart;
        private ListView listView;

        public TrafficForm(TrafficStore store)
        {
            this.store = store ?? new TrafficStore(TrafficStore.DefaultPath);
            Text = "流量统计 · TrayCpuMeter";
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = Color.FromArgb(243, 243, 243);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(820, 750);
            MinimumSize = new Size(720, 640);
            ShowInTaskbar = true;
            DoubleBuffered = true;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            BuildUi();
            UpdatePeriodButtons();
            SyncDatePicker();
            RefreshData();
        }

        private void BuildUi()
        {
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 6;
            root.Padding = new Padding(14, 12, 14, 10);
            root.BackColor = BackColor;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 94f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 238f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26f));

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.Dock = DockStyle.Fill;
            bar.WrapContents = false;
            bar.FlowDirection = FlowDirection.LeftToRight;
            bar.BackColor = BackColor;
            bar.Margin = new Padding(0);
            bar.Padding = new Padding(0, 0, 0, 0);
            AddPeriodButton(bar, "日", EnergyPeriodKind.Day);
            AddPeriodButton(bar, "周", EnergyPeriodKind.Week);
            AddPeriodButton(bar, "月", EnergyPeriodKind.Month);
            AddPeriodButton(bar, "季", EnergyPeriodKind.Quarter);
            AddPeriodButton(bar, "年", EnergyPeriodKind.Year);

            Panel spacer = new Panel();
            spacer.Width = 10;
            spacer.Height = 30;
            spacer.Margin = new Padding(0, 3, 0, 0);
            spacer.BackColor = BackColor;
            bar.Controls.Add(spacer);

            prevButton = MakeNavButton("◀", 34, delegate { Shift(-1); });
            bar.Controls.Add(prevButton);

            datePicker = new DateTimePicker();
            datePicker.Format = DateTimePickerFormat.Custom;
            datePicker.CustomFormat = "yyyy-MM-dd";
            datePicker.Width = 134;
            datePicker.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            datePicker.Margin = new Padding(0, 3, 6, 0);
            datePicker.ValueChanged += delegate
            {
                if (suppressDateEvent) return;
                DateTime picked = datePicker.Value.Date;
                if (picked > DateTime.Today) picked = DateTime.Today;
                anchor = picked;
                RefreshData();
            };
            bar.Controls.Add(datePicker);

            nextButton = MakeNavButton("▶", 34, delegate { Shift(1); });
            bar.Controls.Add(nextButton);
            todayButton = MakeNavButton("今天", 62, delegate
            {
                anchor = DateTime.Today;
                SyncDatePicker();
                RefreshData();
            });
            bar.Controls.Add(todayButton);
            refreshButton = MakeNavButton("刷新", 62, delegate { RefreshData(); });
            bar.Controls.Add(refreshButton);

            titleLabel = new Label();
            titleLabel.Dock = DockStyle.Fill;
            titleLabel.AutoSize = false;
            titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            titleLabel.Font = new Font("Microsoft YaHei UI", 11.5f, FontStyle.Bold, GraphicsUnit.Point);
            titleLabel.ForeColor = Color.FromArgb(30, 30, 30);
            titleLabel.Margin = new Padding(2, 0, 0, 0);
            titleLabel.Text = "";

            TableLayoutPanel cardsPanel = new TableLayoutPanel();
            cardsPanel.Dock = DockStyle.Fill;
            cardsPanel.ColumnCount = 3;
            cardsPanel.RowCount = 1;
            cardsPanel.Margin = new Padding(0);
            cardsPanel.Padding = new Padding(0);
            cardsPanel.BackColor = BackColor;
            cardsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333f));
            cardsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333f));
            cardsPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3334f));
            cardsPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            for (int i = 0; i < 3; i++)
            {
                StatCard card = new StatCard();
                card.Dock = DockStyle.Fill;
                card.Margin = new Padding(0, 0, i < 2 ? 8 : 0, 8);
                cards[i] = card;
                cardsPanel.Controls.Add(card, i, 0);
            }

            chart = new TrafficChart();
            chart.Dock = DockStyle.Fill;
            chart.Margin = new Padding(0, 0, 0, 10);

            listView = new ListView();
            listView.Dock = DockStyle.Fill;
            listView.View = View.Details;
            listView.FullRowSelect = true;
            listView.MultiSelect = false;
            listView.HideSelection = false;
            listView.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            listView.BorderStyle = BorderStyle.FixedSingle;
            listView.BackColor = Color.White;
            listView.ForeColor = Color.FromArgb(32, 32, 32);
            listView.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            listView.Margin = new Padding(0, 0, 0, 4);
            listView.Columns.Add("时段", 320, HorizontalAlignment.Left);
            listView.Columns.Add("下载", 180, HorizontalAlignment.Right);
            listView.Columns.Add("上传", 180, HorizontalAlignment.Right);
            listView.Columns.Add("合计", 180, HorizontalAlignment.Right);
            listView.Resize += delegate { LayoutListColumns(); };

            footerLabel = new Label();
            footerLabel.Dock = DockStyle.Fill;
            footerLabel.AutoSize = false;
            footerLabel.AutoEllipsis = true;
            footerLabel.TextAlign = ContentAlignment.MiddleLeft;
            footerLabel.Font = new Font("Microsoft YaHei UI", 8f, FontStyle.Regular, GraphicsUnit.Point);
            footerLabel.ForeColor = Color.FromArgb(120, 120, 120);
            footerLabel.Margin = new Padding(2, 0, 0, 0);
            footerLabel.Text = "";

            root.Controls.Add(bar, 0, 0);
            root.Controls.Add(titleLabel, 0, 1);
            root.Controls.Add(cardsPanel, 0, 2);
            root.Controls.Add(chart, 0, 3);
            root.Controls.Add(listView, 0, 4);
            root.Controls.Add(footerLabel, 0, 5);
            Controls.Add(root);
        }

        private void AddPeriodButton(FlowLayoutPanel bar, string text, EnergyPeriodKind value)
        {
            Button button = new Button();
            button.Text = text;
            button.Width = 50;
            button.Height = 30;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.UseVisualStyleBackColor = false;
            button.BackColor = Color.White;
            button.ForeColor = Color.FromArgb(32, 32, 32);
            button.Cursor = Cursors.Hand;
            button.Margin = new Padding(0, 3, 4, 0);
            button.TabStop = false;
            button.Tag = value;
            button.Click += delegate
            {
                kind = (EnergyPeriodKind)button.Tag;
                UpdatePeriodButtons();
                RefreshData();
            };
            periodButtons.Add(button);
            bar.Controls.Add(button);
        }

        private Button MakeNavButton(string text, int width, EventHandler onClick)
        {
            Button button = new Button();
            button.Text = text;
            button.Width = width;
            button.Height = 30;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = Color.FromArgb(212, 212, 212);
            button.UseVisualStyleBackColor = false;
            button.BackColor = Color.White;
            button.ForeColor = Color.FromArgb(32, 32, 32);
            button.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            button.Padding = new Padding(0);
            button.TextAlign = ContentAlignment.MiddleCenter;
            button.Cursor = Cursors.Hand;
            button.Margin = new Padding(0, 3, 6, 0);
            button.TabStop = false;
            button.Click += onClick;
            return button;
        }

        private void UpdatePeriodButtons()
        {
            for (int i = 0; i < periodButtons.Count; i++)
            {
                Button button = periodButtons[i];
                bool selected = (EnergyPeriodKind)button.Tag == kind;
                button.BackColor = selected ? Color.FromArgb(0, 103, 192) : Color.White;
                button.ForeColor = selected ? Color.White : Color.FromArgb(32, 32, 32);
                button.Font = new Font("Microsoft YaHei UI", 9f,
                    selected ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
            }
        }

        private void SyncDatePicker()
        {
            suppressDateEvent = true;
            try
            {
                DateTime value = anchor.Date;
                if (value > DateTime.Today) value = DateTime.Today;
                if (value < datePicker.MinDate) value = datePicker.MinDate;
                datePicker.MaxDate = DateTime.Today;
                datePicker.Value = value;
            }
            finally
            {
                suppressDateEvent = false;
            }
        }

        private void Shift(int direction)
        {
            anchor = EnergyPeriod.Move(kind, anchor, direction);
            if (anchor.Date > DateTime.Today) anchor = DateTime.Today;
            SyncDatePicker();
            RefreshData();
        }

        // 供命令行/自动化测试切换查询周期与基准日期。
        public void ShowPeriod(EnergyPeriodKind period, DateTime date)
        {
            kind = period;
            anchor = date.Date;
            UpdatePeriodButtons();
            SyncDatePicker();
            RefreshData();
        }

        public void RefreshData()
        {
            if (InvokeRequired)
            {
                BeginInvoke(new MethodInvoker(RefreshData));
                return;
            }
            DateTime today = DateTime.Today;
            if (anchor.Date > today) anchor = today;
            DateTime start, endExclusive;
            EnergyPeriod.GetRange(kind, anchor, out start, out endExclusive);
            titleLabel.Text = EnergyPeriod.Title(kind, anchor);

            List<TrafficPoint> points = new List<TrafficPoint>();
            double rxTotal = store.TotalRx(start, endExclusive);
            double txTotal = store.TotalTx(start, endExclusive);
            double totalBytes = rxTotal + txTotal;
            int totalDays = (int)(endExclusive - start).TotalDays;
            int recordedDays = store.CountDaysWithData(start, endExclusive);
            double recordedSeconds = store.SecondsInRange(start, endExclusive);

            cards[0].SetText("区间总流量", NetFormat.FormatBytes(totalBytes),
                "↓ " + NetFormat.FormatBytes(rxTotal) + "   ↑ " + NetFormat.FormatBytes(txTotal));

            if (kind == EnergyPeriodKind.Day)
            {
                for (int h = 0; h < 24; h++)
                {
                    DateTime hour = start.AddHours(h);
                    double rx, tx, sec;
                    store.TryGetHour(hour, out rx, out tx, out sec);
                    TrafficPoint point = new TrafficPoint();
                    point.Label = hour.ToString("HH:00") + "–" + hour.AddHours(1).ToString("HH:00");
                    point.FullLabel = point.Label;
                    point.AxisLabel = (h % 3 == 0) ? h + "时" : "";
                    point.RxBytes = rx;
                    point.TxBytes = tx;
                    points.Add(point);
                }
                double averageRate = recordedSeconds > 0 ? totalBytes / recordedSeconds : double.NaN;
                cards[1].SetText("平均速率（有记录时段）",
                    double.IsNaN(averageRate) ? "--" : NetFormat.FormatRate(averageRate, false),
                    "有记录 " + FormatDuration(recordedSeconds));
                int peakHour = FindPeak(points);
                cards[2].SetText("峰值时段",
                    peakHour >= 0 ? NetFormat.FormatBytes(points[peakHour].TotalBytes) : "--",
                    peakHour >= 0 ? points[peakHour].Label : "暂无流量记录");
                chart.SetPoints(points);
                FillTable(points, "时段");
                UpdateFooter();
                return;
            }

            if (kind == EnergyPeriodKind.Year)
            {
                for (int m = 1; m <= 12; m++)
                {
                    DateTime monthStart = new DateTime(start.Year, m, 1);
                    TrafficPoint point = new TrafficPoint();
                    point.Label = start.Year + "年" + m + "月";
                    point.FullLabel = point.Label;
                    point.AxisLabel = m + "月";
                    point.RxBytes = store.TotalRx(monthStart, monthStart.AddMonths(1));
                    point.TxBytes = store.TotalTx(monthStart, monthStart.AddMonths(1));
                    points.Add(point);
                }
            }
            else
            {
                int dayCount = (int)(endExclusive - start).TotalDays;
                for (int i = 0; i < dayCount; i++)
                {
                    DateTime day = start.AddDays(i);
                    TrafficPoint point = new TrafficPoint();
                    point.Label = day.ToString("yyyy-MM-dd") + " " + EnergyPeriod.WeekdayZh(day);
                    point.FullLabel = point.Label;
                    if (kind == EnergyPeriodKind.Week)
                        point.AxisLabel = EnergyPeriod.WeekdayZh(day);
                    else if (kind == EnergyPeriodKind.Month)
                        point.AxisLabel = (day.Day == 1 || day.Day % 5 == 0) ? day.Day + "日" : "";
                    else
                        point.AxisLabel = (day.Day == 1) ? day.Month + "月" : "";
                    point.RxBytes = store.TotalRx(day, day.AddDays(1));
                    point.TxBytes = store.TotalTx(day, day.AddDays(1));
                    points.Add(point);
                }
            }

            double averageDayBytes = recordedDays > 0 ? totalBytes / recordedDays : 0;
            cards[1].SetText("日均流量（按有记录天数）",
                recordedDays > 0 ? NetFormat.FormatBytes(averageDayBytes) : "--",
                recordedDays + " / " + totalDays + " 天有记录");
            int peak = FindPeak(points);
            cards[2].SetText(kind == EnergyPeriodKind.Year ? "峰值月份" : "峰值日",
                peak >= 0 ? NetFormat.FormatBytes(points[peak].TotalBytes) : "--",
                peak >= 0 ? points[peak].FullLabel : "暂无流量记录");
            chart.SetPoints(points);
            FillTable(points, kind == EnergyPeriodKind.Year ? "月份" : "日期");
            UpdateFooter();
        }

        private static int FindPeak(List<TrafficPoint> points)
        {
            int peak = -1;
            for (int i = 0; i < points.Count; i++)
            {
                if (points[i].TotalBytes <= 0) continue;
                if (peak < 0 || points[i].TotalBytes > points[peak].TotalBytes) peak = i;
            }
            return peak;
        }

        private static string FormatDuration(double seconds)
        {
            if (seconds < 60) return ((int)Math.Round(seconds)) + " 秒";
            if (seconds < 3600) return (seconds / 60.0).ToString("0.0") + " 分钟";
            return (seconds / 3600.0).ToString("0.00") + " 小时";
        }

        private void FillTable(List<TrafficPoint> points, string firstHeader)
        {
            listView.BeginUpdate();
            try
            {
                listView.Items.Clear();
                listView.Columns[0].Text = firstHeader;
                for (int i = 0; i < points.Count; i++)
                {
                    ListViewItem item = new ListViewItem(points[i].Label);
                    item.SubItems.Add(NetFormat.FormatBytes(points[i].RxBytes));
                    item.SubItems.Add(NetFormat.FormatBytes(points[i].TxBytes));
                    item.SubItems.Add(NetFormat.FormatBytes(points[i].TotalBytes));
                    listView.Items.Add(item);
                }
            }
            finally
            {
                listView.EndUpdate();
            }
            LayoutListColumns();
        }

        private void LayoutListColumns()
        {
            if (listView == null || listView.Columns.Count < 4) return;
            int width = listView.ClientSize.Width - 4;
            if (width < 220) return;
            int first = (int)(width * 0.34f);
            int each = (width - first) / 3;
            listView.Columns[0].Width = first;
            listView.Columns[1].Width = each;
            listView.Columns[2].Width = each;
            listView.Columns[3].Width = width - first - each * 2;
        }

        private void UpdateFooter()
        {
            string text = "统计口径：主网络接口每秒下行/上行字节增量（仅统计程序运行期间，休眠与断网时段不计；不含回环/虚拟网卡）   ·   数据文件：" +
                          store.FilePath;
            if (!string.IsNullOrEmpty(store.LastError)) text += "   ·   写入异常：" + store.LastError;
            footerLabel.Text = text;
            toolTip.SetToolTip(footerLabel, text);
        }
    }
}
