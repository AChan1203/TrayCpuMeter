// 用电统计窗口：按 日/周/月/季/年 查询，并可选取任意一天。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace TrayCpuMeter
{
    public sealed class EnergyPoint
    {
        public string Label = "";
        public string FullLabel = "";
        public string AxisLabel = "";
        public double Kwh;
    }

    // 自绘柱状图：自适应 Y 轴、高亮峰值、鼠标悬停显示数值。
    public sealed class EnergyChart : Control
    {
        private readonly List<EnergyPoint> points = new List<EnergyPoint>();
        private int hoverIndex = -1;
        private float hoverX;
        private RectangleF plotRect;

        public EnergyChart()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        public void SetPoints(List<EnergyPoint> source)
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

                g.DrawString("用电趋势（kWh）", titleFont, titleBrush, new PointF(16 * s, 16 * s), titleFormat);

                float left = 62f * s, top = 40f * s, right = Width - 18f * s, bottom = Height - 30f * s;
                if (right - left < 30 || bottom - top < 30)
                {
                    plotRect = RectangleF.Empty;
                    return;
                }
                plotRect = new RectangleF(left, top, right - left, bottom - top);

                double max = 0;
                for (int i = 0; i < points.Count; i++)
                    if (points[i].Kwh > max) max = points[i].Kwh;

                if (points.Count == 0 || max <= 0)
                {
                    g.DrawLine(axisPen, left, bottom, right, bottom);
                    g.DrawString("暂无用电记录", labelFont, emptyBrush,
                        new RectangleF(left, top, right - left, bottom - top), centerFormat);
                    return;
                }

                const int divisions = 4;
                double yMax = NiceMax(max, divisions);
                double step = yMax / divisions;
                string yFormat = AxisFormat(step);
                for (int i = 0; i <= divisions; i++)
                {
                    float y = bottom - (bottom - top) * i / divisions;
                    if (i > 0) g.DrawLine(gridPen, left, y, right, y);
                    string text = (step * i).ToString(yFormat, CultureInfo.InvariantCulture);
                    g.DrawString(text, tickFont, tickBrush,
                        new RectangleF(4 * s, y - 9 * s, left - 12 * s, 18 * s), rightFormat);
                }
                g.DrawLine(axisPen, left, bottom, right, bottom);

                double slot = (right - left) / points.Count;
                float barWidth = (float)Math.Min(34.0 * s, Math.Max(2.0 * s, slot * 0.62));
                int peak = 0;
                for (int i = 1; i < points.Count; i++)
                    if (points[i].Kwh > points[peak].Kwh) peak = i;

                using (SolidBrush normalBrush = new SolidBrush(Color.FromArgb(47, 127, 216)))
                using (SolidBrush peakBrush = new SolidBrush(Color.FromArgb(224, 122, 57)))
                {
                    for (int i = 0; i < points.Count; i++)
                    {
                        double value = points[i].Kwh;
                        if (value <= 0) continue;
                        float h = (float)((bottom - top) * value / yMax);
                        if (h < 0.6f * s) h = 0.6f * s;
                        float x = (float)(left + slot * i + (slot - barWidth) / 2.0);
                        g.FillRectangle(i == peak ? peakBrush : normalBrush, x, bottom - h, barWidth, h);
                    }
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
                    EnergyPoint hp = points[hoverIndex];
                    string tip = hp.FullLabel + "   " + hp.Kwh.ToString("0.000") + " kWh";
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

    public sealed class StatCard : Control
    {
        private string title = "";
        private string valueText = "";
        private string subText = "";

        public StatCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
        }

        public void SetText(string titleText, string value, string sub)
        {
            title = titleText ?? "";
            valueText = value ?? "";
            subText = sub ?? "";
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.White);
            float s = Math.Max(1f, DeviceDpi / 96f);
            using (Pen border = new Pen(Color.FromArgb(230, 230, 230)))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
            using (Font titleFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point))
            using (Font valueFont = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold, GraphicsUnit.Point))
            using (Font subFont = new Font("Microsoft YaHei UI", 8f, FontStyle.Regular, GraphicsUnit.Point))
            using (SolidBrush titleBrush = new SolidBrush(Color.FromArgb(110, 110, 110)))
            using (SolidBrush valueBrush = new SolidBrush(Color.FromArgb(28, 28, 28)))
            using (SolidBrush subBrush = new SolidBrush(Color.FromArgb(120, 120, 120)))
            using (StringFormat format = new StringFormat())
            {
                format.Alignment = StringAlignment.Near;
                format.LineAlignment = StringAlignment.Near;
                format.Trimming = StringTrimming.EllipsisCharacter;
                format.FormatFlags = StringFormatFlags.NoWrap;
                float left = 14 * s;
                g.DrawString(title, titleFont, titleBrush,
                    new RectangleF(left, 10 * s, Width - 28 * s, 18 * s), format);
                g.DrawString(valueText, valueFont, valueBrush,
                    new RectangleF(left - 1 * s, 28 * s, Width - 26 * s, 32 * s), format);
                g.DrawString(subText, subFont, subBrush,
                    new RectangleF(left, Height - 24 * s, Width - 28 * s, 18 * s), format);
            }
        }
    }

    public sealed class EnergyForm : Form
    {
        // “全部”视图下数据跨度超过该天数时改按月聚合，避免柱状图/明细表过长。
        private const int AllDailyMaxDays = 92;

        private readonly EnergyStore store;
        private readonly List<Button> periodButtons = new List<Button>();
        private readonly ToolTip toolTip = new ToolTip();
        private EnergyPeriodKind kind = EnergyPeriodKind.All;
        private DateTime anchor = DateTime.Today;
        private bool suppressDateEvent;
        private Font periodBoldFont;
        private Font periodRegularFont;
        private Button prevButton, nextButton, todayButton, refreshButton;
        private DateTimePicker datePicker;
        private Label titleLabel, footerLabel;
        private StatCard[] cards = new StatCard[3];
        private EnergyChart chart;
        private ListView listView;

        // 当前查询范围（只读，供测试与外部检查）。
        public EnergyPeriodKind CurrentPeriod { get { return kind; } }

        public EnergyForm(EnergyStore store)
        {
            this.store = store ?? new EnergyStore(EnergyStore.DefaultPath);
            Text = "用电统计 · TrayCpuMeter";
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = Color.FromArgb(243, 243, 243);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(820, 750);
            MinimumSize = new Size(720, 640);
            ShowInTaskbar = true;
            DoubleBuffered = true;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            periodBoldFont = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold, GraphicsUnit.Point);
            periodRegularFont = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            BuildUi();
            UpdatePeriodButtons();
            UpdateNavState();
            SyncDatePicker();
            RefreshData();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                if (periodBoldFont != null) periodBoldFont.Dispose();
                if (periodRegularFont != null) periodRegularFont.Dispose();
                toolTip.Dispose();
            }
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
            AddPeriodButton(bar, "全部", EnergyPeriodKind.All);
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

            chart = new EnergyChart();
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
            listView.Columns.Add("用电 (kWh)", 180, HorizontalAlignment.Right);
            listView.Columns.Add("占比", 160, HorizontalAlignment.Right);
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
                UpdateNavState();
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
            button.Font = periodRegularFont;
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
                button.Font = selected ? periodBoldFont : periodRegularFont;
            }
        }

        // “全部”视图不按日期筛选，翻页与日期选择器禁用。
        private void UpdateNavState()
        {
            bool all = kind == EnergyPeriodKind.All;
            SetNavButton(prevButton, !all);
            SetNavButton(nextButton, !all);
            SetNavButton(todayButton, !all);
            if (datePicker != null) datePicker.Enabled = !all;
        }

        private static void SetNavButton(Button button, bool enabled)
        {
            if (button == null) return;
            button.Enabled = enabled;
            button.ForeColor = enabled ? Color.FromArgb(32, 32, 32) : Color.FromArgb(168, 168, 168);
            button.Cursor = enabled ? Cursors.Hand : Cursors.Default;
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
            if (kind == EnergyPeriodKind.All) return;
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
            UpdateNavState();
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
            bool all = kind == EnergyPeriodKind.All;
            DateTime start, endExclusive;
            EnergyPeriod.GetRange(kind, anchor, out start, out endExclusive);

            // “全部”视图覆盖库里所有记录：时间范围取实际数据起止日，没有数据时当天占位。
            DateTime firstDay = start;
            DateTime lastDayExclusive = endExclusive;
            bool hasData = true;
            if (all)
            {
                hasData = store.TryGetDataRange(out firstDay, out lastDayExclusive);
                if (hasData)
                {
                    int span = (int)(lastDayExclusive - firstDay).TotalDays;
                    titleLabel.Text = "有史以来（全部记录）  " + firstDay.ToString("yyyy-MM-dd") + " ~ " +
                                      lastDayExclusive.AddDays(-1).ToString("yyyy-MM-dd") + "  共 " + span + " 天";
                }
                else
                {
                    firstDay = today;
                    lastDayExclusive = today.AddDays(1);
                    titleLabel.Text = "有史以来（全部记录）  暂无数据";
                }
            }
            else
            {
                titleLabel.Text = EnergyPeriod.Title(kind, anchor);
            }

            DateTime scopeStart = all ? DateTime.MinValue : start;
            DateTime scopeEnd = all ? DateTime.MaxValue : endExclusive;
            List<EnergyPoint> points = new List<EnergyPoint>();
            double totalWh = store.TotalWh(scopeStart, scopeEnd);
            double totalKwh = totalWh / 1000.0;
            int totalDays = all ? (int)(lastDayExclusive - firstDay).TotalDays : (int)(endExclusive - start).TotalDays;
            int recordedDays = store.CountDaysWithData(scopeStart, scopeEnd);
            double recordedSeconds = store.SecondsInRange(scopeStart, scopeEnd);

            cards[0].SetText(all ? "有史以来总用电" : "区间总用电", totalKwh.ToString("0.000") + " kWh",
                "约 " + totalKwh.ToString("0.000") + " 度");

            if (all && !hasData)
            {
                cards[1].SetText("日均用电（按有记录天数）", "--", "0 天有记录");
                cards[2].SetText("峰值日", "--", "暂无用电记录");
                chart.SetPoints(points);
                FillTable(points, "日期", 0);
                UpdateFooter();
                return;
            }

            if (kind == EnergyPeriodKind.Day)
            {
                for (int h = 0; h < 24; h++)
                {
                    DateTime hour = start.AddHours(h);
                    double wh, sec;
                    store.TryGetHour(hour, out wh, out sec);
                    EnergyPoint point = new EnergyPoint();
                    point.Label = hour.ToString("HH:00") + "–" + hour.AddHours(1).ToString("HH:00");
                    point.FullLabel = point.Label;
                    point.AxisLabel = (h % 3 == 0) ? h + "时" : "";
                    point.Kwh = wh / 1000.0;
                    points.Add(point);
                }
                double averageW = recordedSeconds > 0 ? totalWh / recordedSeconds * 3600.0 : double.NaN;
                cards[1].SetText("平均功率（有记录时段）",
                    double.IsNaN(averageW) ? "-- W" : ((int)Math.Round(averageW)) + " W",
                    "有记录 " + FormatDuration(recordedSeconds));
                int peakHour = FindPeak(points);
                cards[2].SetText("峰值时段",
                    peakHour >= 0 ? points[peakHour].Kwh.ToString("0.000") + " kWh" : "--",
                    peakHour >= 0 ? points[peakHour].Label : "暂无用电记录");
                chart.SetPoints(points);
                FillTable(points, "时段", totalKwh);
                UpdateFooter();
                return;
            }

            bool monthly = false;
            if (kind == EnergyPeriodKind.Year)
            {
                monthly = true;
                for (int m = 1; m <= 12; m++)
                {
                    DateTime monthStart = new DateTime(start.Year, m, 1);
                    double wh = store.TotalWh(monthStart, monthStart.AddMonths(1));
                    EnergyPoint point = new EnergyPoint();
                    point.Label = start.Year + "年" + m + "月";
                    point.FullLabel = point.Label;
                    point.AxisLabel = m + "月";
                    point.Kwh = wh / 1000.0;
                    points.Add(point);
                }
            }
            else if (all)
            {
                // 有史以来：跨度不大时按天展示；跨度超过阈值改按月聚合，避免柱状图与明细表失控。
                int spanDays = (int)(lastDayExclusive - firstDay).TotalDays;
                if (spanDays <= AllDailyMaxDays)
                {
                    for (DateTime day = firstDay; day < lastDayExclusive; day = day.AddDays(1))
                    {
                        double wh = store.TotalWh(day, day.AddDays(1));
                        EnergyPoint point = new EnergyPoint();
                        point.Label = day.ToString("yyyy-MM-dd") + " " + EnergyPeriod.WeekdayZh(day);
                        point.FullLabel = point.Label;
                        point.AxisLabel = AllDailyAxisLabel(day, spanDays);
                        point.Kwh = wh / 1000.0;
                        points.Add(point);
                    }
                }
                else
                {
                    monthly = true;
                    DateTime lastDay = lastDayExclusive.AddDays(-1);
                    DateTime firstMonth = new DateTime(firstDay.Year, firstDay.Month, 1);
                    DateTime lastMonth = new DateTime(lastDay.Year, lastDay.Month, 1);
                    int monthCount = (lastMonth.Year - firstMonth.Year) * 12 + (lastMonth.Month - firstMonth.Month) + 1;
                    for (int i = 0; i < monthCount; i++)
                    {
                        DateTime monthStart = firstMonth.AddMonths(i);
                        double wh = store.TotalWh(monthStart, monthStart.AddMonths(1));
                        EnergyPoint point = new EnergyPoint();
                        point.Label = monthStart.ToString("yyyy年M月");
                        point.FullLabel = point.Label;
                        point.AxisLabel = (monthCount <= 12 || i == 0 || monthStart.Month == 1)
                            ? monthStart.ToString(monthCount <= 12 ? "M月" : "yy年M月") : "";
                        point.Kwh = wh / 1000.0;
                        points.Add(point);
                    }
                }
            }
            else
            {
                int dayCount = (int)(endExclusive - start).TotalDays;
                for (int i = 0; i < dayCount; i++)
                {
                    DateTime day = start.AddDays(i);
                    double wh = store.TotalWh(day, day.AddDays(1));
                    EnergyPoint point = new EnergyPoint();
                    point.Label = day.ToString("yyyy-MM-dd") + " " + EnergyPeriod.WeekdayZh(day);
                    point.FullLabel = point.Label;
                    if (kind == EnergyPeriodKind.Week)
                        point.AxisLabel = EnergyPeriod.WeekdayZh(day);
                    else if (kind == EnergyPeriodKind.Month)
                        point.AxisLabel = (day.Day == 1 || day.Day % 5 == 0) ? day.Day + "日" : "";
                    else
                        point.AxisLabel = (day.Day == 1) ? day.Month + "月" : "";
                    point.Kwh = wh / 1000.0;
                    points.Add(point);
                }
            }

            double averageDayKwh = recordedDays > 0 ? totalKwh / recordedDays : 0;
            cards[1].SetText("日均用电（按有记录天数）",
                recordedDays > 0 ? averageDayKwh.ToString("0.000") + " kWh" : "--",
                all ? recordedDays + " 天有记录" : recordedDays + " / " + totalDays + " 天有记录");
            int peak = FindPeak(points);
            cards[2].SetText(monthly ? "峰值月份" : "峰值日",
                peak >= 0 ? points[peak].Kwh.ToString("0.000") + " kWh" : "--",
                peak >= 0 ? points[peak].Label : "暂无用电记录");
            chart.SetPoints(points);
            FillTable(points, monthly ? "月份" : "日期", totalKwh);
            UpdateFooter();
        }

        private static string AllDailyAxisLabel(DateTime day, int spanDays)
        {
            if (spanDays <= 7) return day.ToString("M/d");
            if (spanDays <= 31) return (day.Day == 1 || day.Day % 5 == 0) ? day.Day + "日" : "";
            return (day.Day == 1) ? day.Month + "月" : "";
        }

        private static int FindPeak(List<EnergyPoint> points)
        {
            int peak = -1;
            for (int i = 0; i < points.Count; i++)
            {
                if (points[i].Kwh <= 0) continue;
                if (peak < 0 || points[i].Kwh > points[peak].Kwh) peak = i;
            }
            return peak;
        }

        private static string FormatDuration(double seconds)
        {
            if (seconds < 60) return ((int)Math.Round(seconds)) + " 秒";
            if (seconds < 3600) return (seconds / 60.0).ToString("0.0") + " 分钟";
            return (seconds / 3600.0).ToString("0.00") + " 小时";
        }

        private static string PercentText(double value, double total)
        {
            if (total <= 0 || value <= 0) return "—";
            double percent = value / total * 100.0;
            return percent.ToString(percent < 1.0 ? "0.00" : "0.0") + "%";
        }

        private void FillTable(List<EnergyPoint> points, string firstHeader, double totalKwh)
        {
            listView.BeginUpdate();
            try
            {
                listView.Items.Clear();
                listView.Columns[0].Text = firstHeader;
                listView.Columns[1].Text = "用电 (kWh)";
                listView.Columns[2].Text = "占比";
                for (int i = 0; i < points.Count; i++)
                {
                    ListViewItem item = new ListViewItem(points[i].Label);
                    item.SubItems.Add(points[i].Kwh.ToString("0.000"));
                    item.SubItems.Add(PercentText(points[i].Kwh, totalKwh));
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
            if (listView == null || listView.Columns.Count < 3) return;
            int width = listView.ClientSize.Width - 4;
            if (width < 180) return;
            int first = (int)(width * 0.44f);
            int second = (int)(width * 0.28f);
            listView.Columns[0].Width = first;
            listView.Columns[1].Width = second;
            listView.Columns[2].Width = width - first - second;
        }

        private void UpdateFooter()
        {
            string text = "统计口径：CPU 封装 + 独立显卡实时功耗积分（估算，不含屏幕、主板、硬盘与电源损耗）   ·   数据文件：" +
                          store.FilePath;
            if (!string.IsNullOrEmpty(store.LastError)) text += "   ·   写入异常：" + store.LastError;
            footerLabel.Text = text;
            toolTip.SetToolTip(footerLabel, text);
        }
    }
}
