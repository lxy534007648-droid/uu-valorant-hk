using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;

partial class UUControl
{
    class Sample
    {
        public string name, mode, hash;
        public int y, ms;
        public bool zero, selected;
        public string Key
        {
            get
            {
                return hash + mode;
            }
        }

        public override string ToString()
        {
            return name + "\t" + mode + "\t" + hash + "\t" + ms + "\t" + (zero ? 1 : 0) + "\t" + (selected ? 1 : 0);
        }
    }

    class Tag
    {
        public int w, h, x, y;
        public byte[] data;
    }

    static Dictionary<string, Tag> symbols = new Dictionary<string, Tag>();
    static void InitTags()
    {
        if (symbols.Count > 0)
            return;
        using (var r = new BinaryReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("hkread.dat")))
        {
            while (r.BaseStream.Position < r.BaseStream.Length)
            {
                string name = r.ReadString();
                Tag t = new Tag
                {
                    x = r.ReadInt32(),
                    y = r.ReadInt32(),
                    w = r.ReadInt32(),
                    h = r.ReadInt32()
                };
                t.data = r.ReadBytes(t.w * t.h);
                symbols.Add(name, t);
            }
        }
    }

    unsafe class Sheet
    {
        byte* a;
        public Sheet(Surface s)
        {
            InitTags();
            a = (byte*)s.bits.ToPointer();
        }

        public int R(int x, int y)
        {
            return a[(x + (y + yAdjust) * 720) * 4 + 2];
        }

        public int B(int x, int y)
        {
            return a[(x + (y + yAdjust) * 720) * 4];
        }

        int Norm(int x, int y, int w, int h, byte* data)
        {
            int low = 255, high = 0;
            byte* q = data;
            for (int i = 0; i < h; i++)
            {
                byte* p = a + ((y + yAdjust + i) * 720 + x) * 4 + 2;
                for (int j = 0; j < w; j++, p += 4)
                {
                    int v = *p;
                    if (v < low)
                        low = v;
                    if (v > high)
                        high = v;
                    *q++ = *p;
                }
            }

            int range = high - low;
            if (range < 20)
                return 0;
            for (int j = 0; j < w * h; j++)
                data[j] = (byte)(((int)data[j] - low) * 255 / range);
            return range;
        }

        public bool Fits(string k, int x, int y, int rms = 23)
        {
            var t = symbols[k];
            int len = t.w * t.h;
            byte* tmp = stackalloc byte[len];
            if (Norm(x, y, t.w, t.h, tmp) == 0)
                return false;
            int total = 0, bound = rms * rms * len;
            for (int j = 0; j < len; j++)
            {
                int v = tmp[j] - t.data[j];
                total += v * v;
                if (total >= bound)
                    return false;
            }

            return true;
        }

        public bool At(string name, int rms = 23)
        {
            var t = symbols[name];
            return Fits(name, t.x, t.y, rms);
        }

        public string Digits(int x, int y, int n)
        {
            if (n <= 0 || n > 7)
                return null;
            byte* tmp = stackalloc byte[88];
            string text = "";
            for (int j = 0; j < n; j++)
            {
                if (Norm(x + 8 * j, y, 8, 11, tmp) < 45)
                    return null;
                int top = 99999, other = 99999;
                string digit = null;
                for (int z = 0; z < 10; z++)
                {
                    string k = z.ToString();
                    byte[] t = symbols[k].data;
                    int err = 0;
                    for (int i = 0; i < 88; i++)
                        err += Math.Abs((int)tmp[i] - t[i]);
                    if (err < top)
                    {
                        other = top;
                        top = err;
                        digit = k;
                    }
                    else
                        other = Math.Min(err, other);
                }

                if (top > 88 * 49 || other - top < 88 * 2)
                    return null;
                text += digit;
            }

            return text;
        }

        public int Delay(int y)
        {
            foreach (int n in new[]
            {
                2,
                3,
                1,
                4
            }

            )
                if (Fits("ms", 290 + 8 * n, y + 13))
                {
                    string text = Digits(290, y + 13, n);
                    if (text != null && text[0] != '0')
                        return int.Parse(text);
                }

            return -1;
        }

        public List<Sample> Rows()
        {
            var list = new List<Sample>();
            int start = 0, last = 0;
            int end = End();
            for (int v = 211; v <= end + 4; v++)
            {
                bool glyph = false;
                if (v >= 212 && v < end)
                    for (int x = 557; x < 645; x++)
                        if (R(x, v) >= 129)
                        {
                            glyph = true;
                            break;
                        }

                if (glyph)
                {
                    if (start == 0)
                        start = v;
                    last = v;
                }

                if (!glyph && start > 0 && v - last > 3)
                {
                    int h = last - start, y = start - 13;
                    start = 0;
                    if (h < 11 || h > 12 || y < 210 || y > end - 31)
                        continue;
                    string mode = Fits("modeP", 562, y + 9) ? "P" : (Fits("modeR", 562, y + 9) ? "R" : "");
                    if (mode == "")
                        continue;
                    var row = new Sample
                    {
                        mode = mode,
                        ms = Delay(y),
                        y = y,
                        zero = Fits("zero", 425, y + 9, 22),
                        selected = B(76, y + 18) > 165
                    };
                    Identify(row);
                    list.Add(row);
                }
            }

            return list;
        }

        void Identify(Sample r)
        {
            byte* tmp = stackalloc byte[179 * 19];
            Need(Norm(96, r.y + 9, 179, 19, tmp) > 30, "empty label");
            int right = 0;
            ulong id = 14695981039346656037UL;
            for (int j = 0; j < 179 * 19; j++)
            {
                byte bit = (byte)(tmp[j] >= 127 ? 1 : 0);
                if (bit != 0)
                    right = Math.Max(right, j % 179 + 1);
                id = (id ^ bit) * 1099511628211UL;
            }

            r.hash = id.ToString("X16");
            int w = 0;
            if (Fits("speed", 100, r.y + 9))
            {
                w = 84;
                r.name = "香港高速专网";
            }
            else if (Fits("mobile", 100, r.y + 9))
            {
                w = 56;
                r.name = "香港移动";
            }
            else if (Fits("northm", 100, r.y + 9))
            {
                w = 84;
                r.name = "香港北方移动";
            }
            else if (Fits("unicom", 100, r.y + 9))
            {
                w = 56;
                r.name = "香港联通";
            }
            else if (Fits("telecom", 100, r.y + 9))
            {
                w = 56;
                r.name = "香港电信";
            }
            else if (Fits("northt", 100, r.y + 9))
            {
                w = 84;
                r.name = "香港北方电信";
            }
            else if (Fits("northu", 100, r.y + 9))
            {
                w = 84;
                r.name = "香港北方联通";
            }

            if (w > 0)
            {
                string d = Digits(100 + w, r.y + 13, (right - 4 - w + 4) / 8);
                if (d != null)
                {
                    r.name += d;
                    return;
                }
            }

            int nd = 0;
            for (int j = 0; j < 7; j++)
            {
                int x = 100 + (int)Math.Round((right - 4) / 2.0) * 2 - 8 * (j + 1);
                if (x < 144 || Digits(x, r.y + 13, 1) == null)
                    break;
                nd++;
            }

            r.name = "?" + (nd > 0 ? Digits(100 + (int)Math.Round((right - 4) / 2.0) * 2 - 8 * nd, r.y + 13, nd) : "");
        }

        public int End()
        {
            return At("go", 26) ? 428 : 464;
        }

        public bool More()
        {
            return Fits("more", 319, End() - 30, 21);
        }

        public int Bottom()
        {
            for (int i = End() - 1; i >= 212; i--)
                if (R(696, i) > 58)
                    return i;
            return -1;
        }

        public int BarTop()
        {
            for (int i = 212; i < End(); i++)
                if (R(696, i) > 58)
                    return i;
            return -1;
        }

        public bool Check()
        {
            return At("game") && (At("zone") || Fits("zone", 430, 108)) && At("tab", 26) && At("search", 26);
        }
    }

    static int Overlap(List<Sample> all, List<Sample> rows)
    {
        for (int n = Math.Min(all.Count, rows.Count); n > 0; n--)
        {
            bool ok = true;
            for (int k = 0; k < n; k++)
                if (all[all.Count - n + k].Key != rows[k].Key)
                {
                    ok = false;
                    break;
                }

            if (ok)
                return n;
        }

        return 0;
    }
}
