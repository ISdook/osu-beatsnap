using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace OsuBeatsnap.App.Theme
{
    internal static class GraphicsHelpers
    {
        /// <summary>Rounded rectangle path (original: <c>JunUtils.RoundedRect</c>). Caller disposes the path.</summary>
        public static GraphicsPath RoundedRect(float x, float y, float width, float height, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(width, height));
            if (d <= 0f)
            {
                path.AddRectangle(new RectangleF(x, y, width, height));
                return path;
            }
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + width - d, y, d, d, 270, 90);
            path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
            path.AddArc(x, y + height - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static GraphicsPath RoundedRect(RectangleF r, float radius) => RoundedRect(r.X, r.Y, r.Width, r.Height, radius);

        /// <summary>
        /// Exact re-implementation of System.Windows.Forms.ControlPaint.Dark/Light (HLSColor), so the
        /// triangle-button palette is identical on every platform / runtime.
        /// </summary>
        public static Color ControlPaintDark(Color baseColor, float percOfDarkDark) => new Hls(baseColor).Darker(percOfDarkDark);

        public static Color ControlPaintLight(Color baseColor, float percOfLightLight) => new Hls(baseColor).Lighter(percOfLightLight);

        private sealed class Hls
        {
            private const int ShadowAdj = -333;
            private const int HilightAdj = 500;
            private const int HlsMax = 240;
            private const int RgbMax = 255;
            private const int Undefined = HlsMax * 2 / 3;

            private readonly int _hue;
            private readonly int _saturation;
            private readonly int _luminosity;

            public Hls(Color c)
            {
                int r = c.R, g = c.G, b = c.B;
                int max = Math.Max(Math.Max(r, g), b);
                int min = Math.Min(Math.Min(r, g), b);
                int sum = max + min;
                _luminosity = ((sum * HlsMax) + RgbMax) / (2 * RgbMax);
                int dif = max - min;
                if (dif == 0)
                {
                    _saturation = 0;
                    _hue = Undefined;
                }
                else
                {
                    if (_luminosity <= HlsMax / 2)
                        _saturation = ((dif * HlsMax) + (sum / 2)) / sum;
                    else
                        _saturation = ((dif * HlsMax) + ((2 * RgbMax - sum) / 2)) / (2 * RgbMax - sum);

                    int rDist = (((max - r) * (HlsMax / 6)) + (dif / 2)) / dif;
                    int gDist = (((max - g) * (HlsMax / 6)) + (dif / 2)) / dif;
                    int bDist = (((max - b) * (HlsMax / 6)) + (dif / 2)) / dif;

                    int hue;
                    if (r == max) hue = bDist - gDist;
                    else if (g == max) hue = (HlsMax / 3) + rDist - bDist;
                    else hue = ((2 * HlsMax) / 3) + gDist - rDist;
                    if (hue < 0) hue += HlsMax;
                    if (hue > HlsMax) hue -= HlsMax;
                    _hue = hue;
                }
            }

            private Hls(int hue, int luminosity, int saturation)
            {
                _hue = hue;
                _luminosity = Math.Max(0, Math.Min(HlsMax, luminosity));
                _saturation = saturation;
            }

            private int NewLuma(int n)
            {
                if (n == 0) return _luminosity;
                if (n > 0) return (int)(((long)_luminosity * (1000 - n) + (HlsMax + 1L) * n) / 1000);
                return (int)(((long)_luminosity * (n + 1000)) / 1000);
            }

            public Color Darker(float percDarker)
            {
                int oneLum = 0;
                int zeroLum = NewLuma(ShadowAdj);
                return new Hls(_hue, zeroLum - (int)((zeroLum - oneLum) * percDarker), _saturation).ToColor();
            }

            public Color Lighter(float percLighter)
            {
                int zeroLum = _luminosity;
                int oneLum = NewLuma(HilightAdj);
                return new Hls(_hue, zeroLum + (int)((oneLum - zeroLum) * percLighter), _saturation).ToColor();
            }

            private static int HueToRgb(int n1, int n2, int hue)
            {
                if (hue < 0) hue += HlsMax;
                if (hue > HlsMax) hue -= HlsMax;
                if (hue < HlsMax / 6) return n1 + (((n2 - n1) * hue + (HlsMax / 12)) / (HlsMax / 6));
                if (hue < HlsMax / 2) return n2;
                if (hue < (HlsMax * 2) / 3) return n1 + (((n2 - n1) * (((HlsMax * 2) / 3) - hue) + (HlsMax / 12)) / (HlsMax / 6));
                return n1;
            }

            private Color ToColor()
            {
                int r, g, b;
                if (_saturation == 0)
                {
                    r = g = b = (_luminosity * RgbMax) / HlsMax;
                }
                else
                {
                    int magic2;
                    if (_luminosity <= HlsMax / 2)
                        magic2 = (_luminosity * (HlsMax + _saturation) + (HlsMax / 2)) / HlsMax;
                    else
                        magic2 = _luminosity + _saturation - (((_luminosity * _saturation) + (HlsMax / 2)) / HlsMax);
                    int magic1 = 2 * _luminosity - magic2;

                    r = (HueToRgb(magic1, magic2, _hue + (HlsMax / 3)) * RgbMax + (HlsMax / 2)) / HlsMax;
                    g = (HueToRgb(magic1, magic2, _hue) * RgbMax + (HlsMax / 2)) / HlsMax;
                    b = (HueToRgb(magic1, magic2, _hue - (HlsMax / 3)) * RgbMax + (HlsMax / 2)) / HlsMax;
                }
                return Color.FromArgb(Clamp255(r), Clamp255(g), Clamp255(b));
            }

            private static int Clamp255(int v) => v < 0 ? 0 : (v > 255 ? 255 : v);
        }
    }
}
