using System;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;

partial class UUControl
{
    sealed class ViewState
    {
        public int step;
        public string title, detail, badge;
        public bool finished, failed;
        public long tick;
        public ViewState(int step, string title, string detail, string badge = "", bool finished = false, bool failed = false)
        {
            this.step = step;
            this.title = title;
            this.detail = detail;
            this.badge = badge;
            this.finished = finished;
            this.failed = failed;
            this.tick = Stopwatch.GetTimestamp();
        }
    }

    static volatile ViewState view = new ViewState(0, "正在启动 UU 加速器", "检查客户端和本机连接");
    static volatile bool done, showRequested, closeRequested;
    static int shownCount, focusCount, rowsSeen;
    static Thread progressThread;
    static long finalMs;
    static void Report(int step, string title, string detail, string badge = "")
    {
        view = new ViewState(step, title, detail, badge);
    }

    static void ScanProgress(List<Sample> rows)
    {
        rowsSeen = rows.Count;
        int fastest = rows.Where(z => z.zero && z.ms > 0).Select(z => z.ms).DefaultIfEmpty(-1).Min();
        string msg = fastest > 0 ? "当前最低 " + fastest + " ms    ·    丢包 0%" : "正在筛选丢包率为 0% 的线路";
        Report(1, "正在扫描港服节点", msg, rowsSeen.ToString("N0") + " 条");
    }

    static void Finish(string title, string info, string badge)
    {
        finalMs = elapsed.ElapsedMilliseconds;
        view = new ViewState(3, title, info, badge, true, false);
    }

    static string Friendly(string raw)
    {
        string msg = (raw ?? "本轮未完成，请重试。").Replace("未提交加速。", "").Replace("已提交，未重试。", "");
        if (msg == "escape" || msg == "stop")
            return "已按 Esc 取消，本次未提交加速。";
        if (msg == "busy" || msg == "window changed" || msg == "bad window")
            return "窗口或鼠标正在操作，请稍后再试。";
        if (msg == "page gap" || msg == "sample changed" || msg == "not expanded" || msg.StartsWith("group count") || msg == "scroll stalled")
            return "列表在扫描时发生变化，已停止以免漏选节点。";
        if (msg == "target not verified")
            return "复核时节点数据已变化，未发起加速。";
        return msg;
    }

    sealed class ProgressCard : Form
    {
        public const int W = 448, H = 234;
        readonly float scale;
        readonly Font head = new Font("Microsoft YaHei UI", 15, FontStyle.Bold, GraphicsUnit.Pixel);
        readonly Font title = new Font("Microsoft YaHei UI", 23, FontStyle.Bold, GraphicsUnit.Pixel);
        readonly Font note = new Font("Microsoft YaHei UI", 14, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font small = new Font("Microsoft YaHei UI", 13, FontStyle.Regular, GraphicsUnit.Pixel);
        readonly Font metric = new Font("Microsoft YaHei UI", 17, FontStyle.Bold, GraphicsUnit.Pixel);
        readonly Font timer = new Font("Consolas", 15, FontStyle.Regular, GraphicsUnit.Pixel);
        static readonly Color ink = Color.FromArgb(239, 245, 255), dim = Color.FromArgb(155, 173, 205), accent = Color.FromArgb(44, 224, 198), bg = Color.FromArgb(19, 28, 51), muted = Color.FromArgb(50, 66, 96), warn = Color.FromArgb(255, 186, 107);
        static readonly string[] steps =
        {
            "启动 UU",
            "节点测速",
            "选择最优",
            "确认连接"
        };
        bool hover, drag;
        Point origin, anchor;
        static GraphicsPath Round(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath();
            float d = r * 2;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static void Pill(Graphics g, float x, float y, float w, float h, float r, Color c)
        {
            using (var path = Round(x, y, w, h, r))
            using (var br = new SolidBrush(c))
                g.FillPath(br, path);
        }

        static void Label(Graphics g, string s, Font f, Color c, int x, int y, int w, int h, int align = 0, bool wrap = false)
        {
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.Alignment = (StringAlignment)align;
                sf.LineAlignment = StringAlignment.Center;
                if (!wrap)
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(s, f, b, new RectangleF(x, y, w, h), sf);
            }
        }

        public ProgressCard()
        {
            Text = "无畏契约港服一键加速";
            AutoScaleMode = AutoScaleMode.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
                scale = Math.Max(1f, Math.Min(1.75f, g.DpiX / 96f));
            ClientSize = new Size((int)Math.Round(W * scale), (int)Math.Round(H * scale));
            var bounds = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(bounds.Right - Width - 18, bounds.Bottom - Height - 18);
            BackColor = bg;
            DoubleBuffered = true;
            using (var p = Round(0, 0, Width, Height, 16 * scale))
                Region = new Region(p);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                head.Dispose();
                title.Dispose();
                note.Dispose();
                small.Dispose();
                metric.Dispose();
                timer.Dispose();
            }

            base.Dispose(disposing);
        }

        protected override bool ShowWithoutActivation
        {
            get
            {
                return true;
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x80;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21)
            {
                m.Result = new IntPtr(3);
                return;
            }

            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!done && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }

            base.OnFormClosing(e);
        }

        bool Hot(Point p)
        {
            return p.X >= 368 * scale && p.Y <= 56 * scale;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
                return;
            if (Hot(e.Location))
            {
                if (view.finished)
                    closeRequested = true;
                Hide();
                return;
            }

            drag = true;
            origin = Cursor.Position;
            anchor = Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (drag && e.Button == MouseButtons.Left)
            {
                var now = Cursor.Position;
                Location = new Point(anchor.X + now.X - origin.X, anchor.Y + now.Y - origin.Y);
            }

            hover = Hot(e.Location);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            drag = false;
        }

        public void Reveal()
        {
            if (!Visible)
                Show();
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x13);
            Interlocked.Increment(ref shownCount);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.ScaleTransform(scale, scale);
            Draw(g, view, view.finished ? finalMs : elapsed.ElapsedMilliseconds);
        }

        public void Draw(Graphics g, ViewState v, long ms)
        {
            g.Clear(bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var p = Round(.7f, .7f, W - 1.5f, H - 1.5f, 15))
            using (var outline = new Pen(Color.FromArgb(62, 81, 114)))
                g.DrawPath(outline, p);
            Pill(g, 22, 17, 30, 30, 9, accent);
            using (var pen = new Pen(bg, 2.9f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                for (int i = 0; i < 2; i++)
                {
                    int dx = i * 7;
                    g.DrawLines(pen, new[] { new Point(30 + dx, 26), new Point(35 + dx, 32), new Point(30 + dx, 38) });
                }
            }

            Label(g, preview ? "无畏契约  ·  港服预览" : "无畏契约  ·  港服加速", head, ink, 60, 14, 222, 35);
            Label(g, String.Format("{0:00}:{1:00}", ms / 60000, ms / 1000 % 60), timer, dim, 292, 15, 70, 33, 1);
            Pill(g, 371, 17, 55, 30, 8, hover ? muted : Color.FromArgb(33, 46, 73));
            Label(g, v.finished ? "关闭" : "收起", small, hover ? ink : dim, 371, 16, 55, 31, 1);
            using (var line = new Pen(Color.FromArgb(41, 56, 85)))
                g.DrawLine(line, 22, 62, 426, 62);
            Color tint = v.failed ? warn : accent;
            Label(g, v.title, title, v.failed ? warn : ink, 21, 75, v.badge == "" ? 406 : 295, 40);
            Label(g, v.badge, metric, tint, 304, 77, 124, 38, 2);
            Label(g, v.detail, note, dim, 22, 114, 406, 44, 0, true);
            for (int i = 0; i < 4; i++)
            {
                int x = 23 + 102 * i;
                bool complete = v.finished && !v.failed || i < v.step;
                bool current = i == v.step && !v.finished;
                Color color = complete ? accent : (v.failed && i == v.step ? warn : muted);
                Pill(g, x, 172, 95, 6, 3, color);
                if (current)
                {
                    double f = (ms % 1600) / 1600.0;
                    float offset = (float)(55 * (0.5 - 0.5 * Math.Cos(2 * Math.PI * f)));
                    Pill(g, x + offset, 172, 40, 6, 3, accent);
                }

                Label(g, steps[i], small, complete ? accent : current ? ink : v.failed && v.step == i ? warn : dim, x, 187, 95, 27, 1);
            }
        }
    }

    static void StartProgress()
    {
        progressThread = new Thread(delegate ()
        {
            try
            {
                using (var card = new ProgressCard())
                using (var icon = new NotifyIcon())
                {
                    icon.Icon = SystemIcons.Information;
                    icon.Text = "无畏契约港服加速";
                    icon.MouseClick += delegate (object sender, MouseEventArgs e)
                    {
                        if (e.Button == MouseButtons.Left)
                            card.Reveal();
                    };
                    icon.Visible = true;
                    card.Reveal();
                    while (!done)
                    {
                        if (showRequested)
                        {
                            showRequested = false;
                            card.Reveal();
                        }

                        var v = view;
                        string tip = v.title + " " + v.badge;
                        if (icon.Text != tip)
                            icon.Text = tip;
                        if (card.Visible)
                        {
                            if (GetForegroundWindow() == card.Handle)
                                Interlocked.Increment(ref focusCount);
                            card.Invalidate();
                        }

                        Application.DoEvents();
                        Thread.Sleep(card.Visible ? 32 : 100);
                    }

                    icon.Visible = false;
                }
            }
            catch (Exception e)
            {
                System.Diagnostics.Debug.WriteLine(e.Message);
            }
        });
        progressThread.SetApartmentState(ApartmentState.STA);
        progressThread.IsBackground = true;
        progressThread.Start();
    }

    static void EndProgress(int code)
    {
        if (code != 0)
        {
            finalMs = elapsed.ElapsedMilliseconds;
            view = new ViewState(view.step, submitted ? "已提交，暂未确认连接" : "本次未加速", Friendly(failure), "", true, true);
        }

        long end = elapsed.ElapsedMilliseconds + (code == 0 ? 4400 : 9500);
        var latestRun = DateTime.UtcNow;
        while (!closeRequested && elapsed.ElapsedMilliseconds < end && progressThread.IsAlive)
        {
            try
            {
                if (latest != null && File.GetLastWriteTimeUtc(latest) > latestRun)
                    break;
            }
            catch
            {
            }

            Thread.Sleep(140);
        }

        done = true;
        progressThread.Join(650);
        if (code != 0 && shownCount == 0 && !api.Playing)
            Notice("港服一键加速", failure ?? "请查看最近一次记录。", true);
    }
}
