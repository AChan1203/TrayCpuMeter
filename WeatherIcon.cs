// 天气矢量图标：由右侧两行读数和预览共用。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace TrayCpuMeter
{
    internal static class WeatherIconPainter
    {
        public static void Draw(Graphics g, int kind, bool darkTheme, float bx, float by, float s)
        {
            Color sunColor = darkTheme ? Color.FromArgb(255, 250, 200, 70) : Color.FromArgb(255, 240, 152, 20);
            Color cloudColor = darkTheme ? Color.FromArgb(255, 205, 214, 226) : Color.FromArgb(255, 105, 117, 133);
            Color rainColor = darkTheme ? Color.FromArgb(255, 130, 185, 245) : Color.FromArgb(255, 40, 110, 200);
            Color snowColor = darkTheme ? Color.FromArgb(255, 220, 235, 250) : Color.FromArgb(255, 90, 120, 160);
            switch (kind)
            {
                case 0:
                    DrawSun(g, sunColor, bx + s * 0.5f, by + s * 0.5f, s * 0.24f);
                    break;
                case 1:
                    DrawSun(g, sunColor, bx + s * 0.64f, by + s * 0.36f, s * 0.18f);
                    DrawCloud(g, cloudColor, bx, by + s * 0.30f, s * 0.74f);
                    break;
                case 4:
                    DrawCloud(g, cloudColor, bx, by + s * 0.02f, s * 0.92f);
                    using (Pen p = new Pen(cloudColor, Math.Max(1.4f, s * 0.07f)))
                    {
                        p.StartCap = LineCap.Round;
                        p.EndCap = LineCap.Round;
                        g.DrawLine(p, bx + s * 0.12f, by + s * 0.72f, bx + s * 0.88f, by + s * 0.72f);
                        g.DrawLine(p, bx + s * 0.22f, by + s * 0.88f, bx + s * 0.78f, by + s * 0.88f);
                    }
                    break;
                case 5:
                    DrawCloud(g, cloudColor, bx + s * 0.04f, by, s * 0.92f);
                    using (Pen p = new Pen(rainColor, Math.Max(1.4f, s * 0.075f)))
                    {
                        p.StartCap = LineCap.Round;
                        p.EndCap = LineCap.Round;
                        g.DrawLine(p, bx + s * 0.28f, by + s * 0.70f, bx + s * 0.22f, by + s * 0.92f);
                        g.DrawLine(p, bx + s * 0.52f, by + s * 0.70f, bx + s * 0.46f, by + s * 0.92f);
                        g.DrawLine(p, bx + s * 0.76f, by + s * 0.70f, bx + s * 0.70f, by + s * 0.92f);
                    }
                    break;
                case 6:
                    DrawCloud(g, cloudColor, bx + s * 0.04f, by, s * 0.92f);
                    using (SolidBrush b = new SolidBrush(snowColor))
                    {
                        float r = Math.Max(1.2f, s * 0.06f);
                        g.FillEllipse(b, bx + s * 0.30f - r, by + s * 0.84f - r, r * 2, r * 2);
                        g.FillEllipse(b, bx + s * 0.52f - r, by + s * 0.90f - r, r * 2, r * 2);
                        g.FillEllipse(b, bx + s * 0.74f - r, by + s * 0.82f - r, r * 2, r * 2);
                    }
                    break;
                case 7:
                    DrawCloud(g, cloudColor, bx, by - s * 0.02f, s * 0.90f);
                    using (SolidBrush b = new SolidBrush(sunColor))
                    {
                        g.FillPolygon(b, new PointF[]
                        {
                            new PointF(bx + s * 0.56f, by + s * 0.48f), new PointF(bx + s * 0.34f, by + s * 0.78f),
                            new PointF(bx + s * 0.50f, by + s * 0.78f), new PointF(bx + s * 0.40f, by + s * 0.98f),
                            new PointF(bx + s * 0.72f, by + s * 0.66f), new PointF(bx + s * 0.55f, by + s * 0.66f),
                            new PointF(bx + s * 0.66f, by + s * 0.48f)
                        });
                    }
                    break;
                default:
                    DrawCloud(g, cloudColor, bx, by + s * 0.14f, s);
                    break;
            }
        }

        private static void DrawSun(Graphics g, Color color, float cx, float cy, float r)
        {
            using (SolidBrush b = new SolidBrush(color))
            using (Pen p = new Pen(color, Math.Max(1.4f, r * 0.30f)))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    float x1 = cx + (float)(Math.Cos(a) * r * 1.42);
                    float y1 = cy + (float)(Math.Sin(a) * r * 1.42);
                    float x2 = cx + (float)(Math.Cos(a) * r * 1.92);
                    float y2 = cy + (float)(Math.Sin(a) * r * 1.92);
                    g.DrawLine(p, x1, y1, x2, y2);
                }
            }
        }

        private static void DrawCloud(Graphics g, Color color, float x, float y, float w)
        {
            float h = w * 0.68f;
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillEllipse(b, x, y + h * 0.40f, w * 0.40f, h * 0.60f);
                g.FillEllipse(b, x + w * 0.18f, y, w * 0.50f, h * 0.82f);
                g.FillEllipse(b, x + w * 0.48f, y + h * 0.28f, w * 0.44f, h * 0.72f);
                g.FillRectangle(b, x + w * 0.16f, y + h * 0.58f, w * 0.62f, h * 0.42f);
            }
        }
    }
}
