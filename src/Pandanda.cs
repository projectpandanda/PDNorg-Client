using System;
using System.ComponentModel;
using System.Reflection;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyTitle("Pandanda.org")]
[assembly: AssemblyProduct("Pandanda.org")]
[assembly: AssemblyDescription("Pandanda.org game client")]
[assembly: AssemblyCompany("Pandanda.org")]
[assembly: AssemblyCopyright("Pandanda.org")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

static class Program
{
    [STAThread]
    static void Main()
    {
        Native.UseRealDpi();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Native.timeBeginPeriod(1);
        try
        {
            Application.Run(new MainForm());
        }
        finally
        {
            Native.timeEndPeriod(1);
        }
    }
}

class MainForm : Form
{
    public static readonly float UiScale = ReadScale();
    static readonly int TitleHeight = S(32);
    static readonly int ButtonWidth = S(46);
    static readonly int TopGrip = S(5);
    static readonly int GameWidth = S(935);
    static readonly int GameHeight = S(600);

    public static int S(int v)
    {
        return (int)Math.Round(v * UiScale);
    }

    static float ReadScale()
    {
        try
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                return Math.Max(1f, g.DpiX / 96f);
            }
        }
        catch { return 1f; }
    }

    const string DefaultUrl = "https://play.pandanda.org/pandanda.swf";
    const string UpdateInfoUrl = "https://github.com/projectpandanda/PDNorg-Client/releases/latest/download/version.txt";
    const string ReleaseDownloads = "https://github.com/projectpandanda/PDNorg-Client/releases/download/";
    public static readonly Color[] BarColors = { ColorTranslator.FromHtml("#47b3e9"), ColorTranslator.FromHtml("#008adc"), ColorTranslator.FromHtml("#016aa7") };
    public static readonly Color[] PageColors = { ColorTranslator.FromHtml("#0e5cab"), ColorTranslator.FromHtml("#0a6fc0"), ColorTranslator.FromHtml("#0083d6") };
    static readonly Color BarColor = BarColors[1];
    static readonly Color HoverColor = Color.FromArgb(38, 255, 255, 255);
    static readonly Color CloseHoverColor = ColorTranslator.FromHtml("#e81123");
    readonly TitleBar title;
    readonly Panel host;
    readonly TitleButton maxButton;
    readonly string gameUrl;
    readonly string wmode;
    readonly string statePath;
    FlashHost flash;
    bool fullscreen;
    FormWindowState savedState;
    Rectangle savedBounds;

    public MainForm()
    {
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pandanda.org");
        string ini = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Pandanda.ini");
        if (!File.Exists(ini)) ini = Path.Combine(data, "Pandanda.ini");
        gameUrl = SafeGameUrl(ReadSetting(ini, "url", DefaultUrl));
        wmode = ReadSetting(ini, "wmode", "window");
        statePath = Path.Combine(data, "window.ini");
        Text = "Pandanda.org";
        BackColor = BarColor;
        StartPosition = FormStartPosition.CenterScreen;
        int frame = Native.GetSystemMetrics(Native.SM_CXFRAME) + Native.GetSystemMetrics(Native.SM_CXPADDEDBORDER);
        Size = new Size(GameWidth + 2 * frame, GameHeight + TitleHeight + frame);
        MinimumSize = Size;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        host = new GradientPanel(PageColors);
        host.Dock = DockStyle.Fill;
        host.Resize += delegate { FitPlayer(); };
        Controls.Add(host);
        title = new TitleBar("Pandanda.org");
        title.Dock = DockStyle.Top;
        title.Height = TitleHeight;
        Controls.Add(title);
        TitleButton close = new TitleButton(TitleButton.Kind.Close, CloseHoverColor);
        close.Click += delegate { Close(); };
        maxButton = new TitleButton(TitleButton.Kind.Maximize, HoverColor);
        maxButton.Click += delegate { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; };
        TitleButton min = new TitleButton(TitleButton.Kind.Minimize, HoverColor);
        min.Click += delegate { WindowState = FormWindowState.Minimized; };
        TitleButton full = new TitleButton(TitleButton.Kind.Fullscreen, HoverColor);
        full.Click += delegate { ToggleFullscreen(); };
        foreach (TitleButton b in new TitleButton[] { full, min, maxButton, close })
        {
            b.Dock = DockStyle.Right;
            b.Width = ButtonWidth;
            title.Controls.Add(b);
        }
        LoadWindowState();
        Application.AddMessageFilter(new KeyFilter(this));
    }

    public bool IsFullscreen { get { return fullscreen; } }

    class KeyFilter : IMessageFilter
    {
        readonly MainForm form;
        public KeyFilter(MainForm form) { this.form = form; }
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != Native.WM_KEYDOWN) return false;
            int key = (int)m.WParam;
            if (key == Native.VK_F11)
            {
                form.BeginInvoke((MethodInvoker)form.ToggleFullscreen);
                return true;
            }
            if (key == Native.VK_ESCAPE && form.IsFullscreen)
            {
                form.BeginInvoke((MethodInvoker)delegate { if (form.IsFullscreen) form.ToggleFullscreen(); });
            }
            return false;
        }
    }

    static string SafeGameUrl(string url)
    {
        return IsPandandaHttps(url) ? new Uri(url).AbsoluteUri : DefaultUrl;
    }

    static string ReadSetting(string file, string key, string fallback)
    {
        try
        {
            if (File.Exists(file))
            {
                foreach (string line in File.ReadAllLines(file))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0 && line.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                    {
                        string value = line.Substring(eq + 1).Trim();
                        if (value.Length > 0) return value;
                    }
                }
            }
        }
        catch { }
        return fallback;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (WindowState == FormWindowState.Normal) FitWindowToGame();
        StartPlayer();
        CheckForUpdate();
    }

    static bool IsPandandaHttps(string url)
    {
        Uri u;
        return Uri.TryCreate(url, UriKind.Absolute, out u) && u.Scheme == Uri.UriSchemeHttps
            && (u.Host.Equals("pandanda.org", StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith(".pandanda.org", StringComparison.OrdinalIgnoreCase));
    }

    static HttpWebRequest Request(string url)
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
        req.UserAgent = "Pandanda.org client " + Assembly.GetExecutingAssembly().GetName().Version;
        req.Timeout = 10000;
        req.ReadWriteTimeout = 30000;
        return req;
    }

    void CheckForUpdate()
    {
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                string text;
                using (WebResponse res = Request(UpdateInfoUrl + "?t=" + DateTime.UtcNow.Ticks).GetResponse())
                using (StreamReader r = new StreamReader(res.GetResponseStream()))
                {
                    text = r.ReadToEnd();
                }
                System.Collections.Generic.Dictionary<string, string> info = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string raw in text.Split('\n'))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (eq > 0 && !line.StartsWith(";") && !line.StartsWith("#")) info[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                string v, url, sha, min;
                if (!info.TryGetValue("version", out v) || !info.TryGetValue("url", out url) || !info.TryGetValue("sha256", out sha)) return;
                Version current = Assembly.GetExecutingAssembly().GetName().Version;
                Version latest = new Version(v);
                if (latest <= current || !url.StartsWith(ReleaseDownloads, StringComparison.Ordinal) || !Regex.IsMatch(sha, "^[0-9a-fA-F]{64}$")) return;
                bool required = info.TryGetValue("min", out min) && min.Length > 0 && current < new Version(min);
                BeginInvoke((MethodInvoker)delegate { OfferUpdate(latest, url, sha.ToLowerInvariant(), required); });
            }
            catch { }
        });
    }

    void OfferUpdate(Version latest, string url, string sha, bool required)
    {
        string text = required
            ? "A required update (version " + latest + ") is available. The game needs it to keep working.\n\nUpdate now?"
            : "A new version of Pandanda.org (" + latest + ") is available.\n\nUpdate now? The game restarts after the update.";
        DialogResult answer = MessageBox.Show(this, text, "Pandanda.org update", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (answer != DialogResult.Yes)
        {
            if (required) Close();
            return;
        }
        title.SetText("Pandanda.org - downloading update...");
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            string file = Path.Combine(Path.GetTempPath(), "Pandanda.org-Setup-" + latest + ".exe");
            string error = null;
            try
            {
                using (WebResponse res = Request(url).GetResponse())
                using (Stream s = res.GetResponseStream())
                using (FileStream f = File.Create(file))
                {
                    s.CopyTo(f);
                }
                string have;
                using (FileStream f = File.OpenRead(file))
                using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create())
                {
                    have = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
                }
                if (have != sha)
                {
                    File.Delete(file);
                    error = "The downloaded update was damaged. Please try again later.";
                }
            }
            catch (Exception ex)
            {
                error = "The update couldn't be downloaded:\n" + ex.Message;
            }
            BeginInvoke((MethodInvoker)delegate
            {
                title.SetText("Pandanda.org");
                if (error != null)
                {
                    MessageBox.Show(this, error, "Pandanda.org update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    if (required) Close();
                    return;
                }
                try
                {
                    System.Diagnostics.Process.Start(file, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS");
                    Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "The update couldn't start:\n" + ex.Message, "Pandanda.org update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            });
        });
    }

    void FitWindowToGame()
    {
        int w = ClientSize.Width;
        int h = (int)Math.Round(w * (double)GameHeight / GameWidth);
        Height += h + TitleHeight - ClientSize.Height;
    }

    static string ExtractFlash()
    {
        string target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pandanda.org", "PandandaFlash.ocx");
        using (Stream res = typeof(MainForm).Assembly.GetManifestResourceStream("flash.ocx"))
        {
            if (res == null) throw new FileNotFoundException("The Flash control is missing from this build.");
            byte[] want;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                want = sha.ComputeHash(res);
            }
            if (File.Exists(target) && SameHash(target, want)) return target;
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string temp = target + ".new";
            res.Position = 0;
            using (FileStream f = File.Create(temp))
            {
                res.CopyTo(f);
            }
            if (File.Exists(target)) File.Delete(target);
            File.Move(temp, target);
        }
        return target;
    }

    static bool SameHash(string file, byte[] want)
    {
        try
        {
            using (FileStream f = File.OpenRead(file))
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] have = sha.ComputeHash(f);
                if (have.Length != want.Length) return false;
                for (int i = 0; i < have.Length; i++) if (have[i] != want[i]) return false;
                return true;
            }
        }
        catch { return false; }
    }

    void StartPlayer()
    {
        try
        {
            flash = new FlashHost(ExtractFlash());
            ((ISupportInitialize)flash).BeginInit();
            host.Controls.Add(flash);
            ((ISupportInitialize)flash).EndInit();
            flash.CreateControl();
            int slash = gameUrl.Split('?')[0].LastIndexOf('/');
            flash.Call = OnFlashCall;
            flash.Set("WMode", wmode);
            flash.TrySet("AllowScriptAccess", "always");
            flash.TrySet("ScaleMode", 0);
            flash.TrySet("Menu", false);
            flash.TrySet("BGColor", "#397ACA");
            if (slash > 0) flash.TrySet("Base", gameUrl.Substring(0, slash + 1));
            flash.Set("Movie", gameUrl);
            FitPlayer();
            FocusPlayer();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Couldn't start the game:\n" + ex.Message, "Pandanda.org", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }

    string OnFlashCall(string name, string arg)
    {
        if (name == "pandandaOpenUrl")
        {
            Uri u;
            if (!Uri.TryCreate(arg, UriKind.Absolute, out u) || (u.Scheme != "http" && u.Scheme != "https")) return "<false/>";
            try { System.Diagnostics.Process.Start(u.AbsoluteUri); } catch { return "<false/>"; }
            return "<true/>";
        }
        return "<null/>";
    }

    void FitPlayer()
    {
        if (flash == null) return;
        int w = host.ClientSize.Width, h = host.ClientSize.Height;
        double scale = Math.Min((double)w / GameWidth, (double)h / GameHeight);
        if (Math.Abs(scale - 1) < 0.005) scale = 1;
        int gw = (int)Math.Round(GameWidth * scale), gh = (int)Math.Round(GameHeight * scale);
        Rectangle want = new Rectangle((w - gw) / 2, (h - gh) / 2, gw, gh);
        if (!fullscreen && WindowState == FormWindowState.Normal && Math.Abs(w - gw) <= 2 && Math.Abs(h - gh) <= 2) want = new Rectangle(0, 0, w, h);
        if (flash.Bounds == want) return;
        flash.Bounds = want;
    }

    void FocusPlayer()
    {
        if (flash != null) flash.Focus();
    }

    public void ToggleFullscreen()
    {
        if (!fullscreen)
        {
            savedState = WindowState;
            savedBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            fullscreen = true;
            title.Visible = false;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Normal;
            Bounds = Screen.FromControl(this).Bounds;
        }
        else
        {
            fullscreen = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            title.Visible = true;
            Bounds = savedBounds;
            WindowState = savedState;
        }
        FitPlayer();
        FocusPlayer();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        FocusPlayer();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsHandleCreated) BeginInvoke(new MethodInvoker(FitPlayer));
        if (maxButton != null) maxButton.SetKind(WindowState == FormWindowState.Maximized ? TitleButton.Kind.Restore : TitleButton.Kind.Maximize);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveWindowState();
        base.OnFormClosing(e);
    }

    void LoadWindowState()
    {
        try
        {
            if (!File.Exists(statePath)) return;
            string[] v = File.ReadAllText(statePath).Trim().Split(',');
            Rectangle r = new Rectangle(int.Parse(v[0]), int.Parse(v[1]), int.Parse(v[2]), int.Parse(v[3]));
            foreach (Screen s in Screen.AllScreens)
            {
                if (s.WorkingArea.IntersectsWith(r))
                {
                    StartPosition = FormStartPosition.Manual;
                    Bounds = r;
                    if (v.Length > 4 && v[4] == "1") WindowState = FormWindowState.Maximized;
                    return;
                }
            }
        }
        catch { }
    }

    void SaveWindowState()
    {
        try
        {
            Rectangle r = fullscreen ? savedBounds : WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            bool max = fullscreen ? savedState == FormWindowState.Maximized : WindowState == FormWindowState.Maximized;
            Directory.CreateDirectory(Path.GetDirectoryName(statePath));
            File.WriteAllText(statePath, r.X + "," + r.Y + "," + r.Width + "," + r.Height + "," + (max ? "1" : "0"));
        }
        catch { }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
        {
            Native.NCCALCSIZE_PARAMS p = (Native.NCCALCSIZE_PARAMS)Marshal.PtrToStructure(m.LParam, typeof(Native.NCCALCSIZE_PARAMS));
            int top = p.rgrc0.Top;
            base.WndProc(ref m);
            p = (Native.NCCALCSIZE_PARAMS)Marshal.PtrToStructure(m.LParam, typeof(Native.NCCALCSIZE_PARAMS));
            p.rgrc0.Top = top + (Native.IsZoomed(Handle) && !fullscreen ? Native.GetSystemMetrics(Native.SM_CYFRAME) + Native.GetSystemMetrics(Native.SM_CXPADDEDBORDER) : 0);
            Marshal.StructureToPtr(p, m.LParam, false);
            m.Result = IntPtr.Zero;
            return;
        }
        if (m.Msg == Native.WM_SIZING && !fullscreen)
        {
            Native.RECT r = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
            int edge = (int)m.WParam;
            int fw = Width - ClientSize.Width;
            int fh = Height - ClientSize.Height + TitleHeight;
            int w = r.Right - r.Left - fw, h = r.Bottom - r.Top - fh;
            bool left = edge == Native.WMSZ_LEFT || edge == Native.WMSZ_TOPLEFT || edge == Native.WMSZ_BOTTOMLEFT;
            bool top = edge == Native.WMSZ_TOP || edge == Native.WMSZ_TOPLEFT || edge == Native.WMSZ_TOPRIGHT;
            bool byHeight = edge == Native.WMSZ_TOP || edge == Native.WMSZ_BOTTOM;
            if (byHeight) w = (int)Math.Round(h * (double)GameWidth / GameHeight);
            else h = (int)Math.Round(w * (double)GameHeight / GameWidth);
            if (w < GameWidth || h < GameHeight) { w = GameWidth; h = GameHeight; }
            if (left) r.Left = r.Right - (w + fw); else r.Right = r.Left + w + fw;
            if (top) r.Top = r.Bottom - (h + fh); else r.Bottom = r.Top + h + fh;
            Marshal.StructureToPtr(r, m.LParam, false);
            m.Result = (IntPtr)1;
            return;
        }
        if (m.Msg == Native.WM_NCHITTEST)
        {
            base.WndProc(ref m);
            if ((int)m.Result == Native.HTCLIENT && !fullscreen)
            {
                Point pt = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
                if (pt.Y < TitleHeight)
                {
                    if (pt.Y < TopGrip && WindowState == FormWindowState.Normal)
                    {
                        m.Result = (IntPtr)(pt.X < 8 ? Native.HTTOPLEFT : pt.X > ClientSize.Width - 8 ? Native.HTTOPRIGHT : Native.HTTOP);
                    }
                    else
                    {
                        m.Result = (IntPtr)Native.HTCAPTION;
                    }
                }
            }
            return;
        }
        base.WndProc(ref m);
    }
}

class GradientPanel : Panel
{
    readonly Color[] colors;

    public GradientPanel(Color[] colors)
    {
        this.colors = colors;
        BackColor = colors[1];
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    public static void Fill(Graphics g, Rectangle r, Color[] colors)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        using (LinearGradientBrush brush = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), colors[0], colors[2], LinearGradientMode.Vertical))
        {
            ColorBlend blend = new ColorBlend(3);
            blend.Colors = colors;
            blend.Positions = new float[] { 0f, 0.5f, 1f };
            brush.InterpolationColors = blend;
            g.FillRectangle(brush, r);
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Fill(e.Graphics, ClientRectangle, colors);
    }
}

class TitleBar : GradientPanel
{
    string text;

    public void SetText(string value)
    {
        text = value;
        Invalidate();
    }

    public TitleBar(string text) : base(MainForm.BarColors)
    {
        this.text = text;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (Font f = new Font(SystemFonts.CaptionFont.FontFamily, 10.5f, FontStyle.Bold, GraphicsUnit.Point))
        {
            TextRenderer.DrawText(e.Graphics, text, f, new Rectangle(MainForm.S(10), 0, Width - MainForm.S(204), Height), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_NCHITTEST)
        {
            m.Result = (IntPtr)Native.HTTRANSPARENT;
            return;
        }
        base.WndProc(ref m);
    }
}

class TitleButton : Control
{
    public enum Kind { Minimize, Maximize, Restore, Close, Fullscreen }
    Kind kind;
    readonly Color hover;
    bool over;

    public TitleButton(Kind kind, Color hover)
    {
        this.kind = kind;
        this.hover = hover;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
    }

    public void SetKind(Kind k)
    {
        if (kind != k)
        {
            kind = k;
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { over = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        GradientPanel.Fill(g, ClientRectangle, MainForm.BarColors);
        if (over)
        {
            using (SolidBrush b = new SolidBrush(hover)) g.FillRectangle(b, ClientRectangle);
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(Width / 2f, Height / 2f);
        g.ScaleTransform(MainForm.UiScale, MainForm.UiScale);
        using (Pen pen = new Pen(Color.White, 1.5f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            switch (kind)
            {
                case Kind.Minimize:
                    g.DrawLine(pen, -4.75f, 0, 4.75f, 0);
                    break;
                case Kind.Maximize:
                    pen.Width = 1.1f;
                    DrawRounded(g, pen, new RectangleF(-5f, -5f, 10f, 10f), 1.6f);
                    break;
                case Kind.Restore:
                    pen.Width = 1.1f;
                    DrawRounded(g, pen, new RectangleF(-5f, -3f, 8f, 8f), 1.4f);
                    g.DrawLine(pen, -3f, -5f, 3.6f, -5f);
                    g.DrawLine(pen, 5f, -3.6f, 5f, 3f);
                    g.DrawArc(pen, 2.2f, -5f, 2.8f, 2.8f, 270, 90);
                    break;
                case Kind.Fullscreen:
                    pen.Width = 1.5f;
                    pen.LineJoin = LineJoin.Round;
                    {
                        float s = 5f, a = 3.4f;
                        g.DrawLines(pen, new PointF[] { new PointF(-s, -s + a), new PointF(-s, -s), new PointF(-s + a, -s) });
                        g.DrawLines(pen, new PointF[] { new PointF(s - a, -s), new PointF(s, -s), new PointF(s, -s + a) });
                        g.DrawLines(pen, new PointF[] { new PointF(-s, s - a), new PointF(-s, s), new PointF(-s + a, s) });
                        g.DrawLines(pen, new PointF[] { new PointF(s - a, s), new PointF(s, s), new PointF(s, s - a) });
                    }
                    break;
                case Kind.Close:
                    pen.Width = 1.6f;
                    g.DrawLine(pen, -3.7f, -3.7f, 3.7f, 3.7f);
                    g.DrawLine(pen, 3.7f, -3.7f, -3.7f, 3.7f);
                    break;
            }
        }
    }

    static void DrawRounded(Graphics g, Pen pen, RectangleF r, float radius)
    {
        float d = radius * 2;
        using (GraphicsPath path = new GraphicsPath())
        {
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            g.DrawPath(pen, path);
        }
    }
}

class FlashHost : AxHost
{
    readonly string dll;
    public Func<string, string, string> Call;
    ConnectionPointCookie cookie;

    public FlashHost(string dll) : base("d27cdb6e-ae6d-11cf-96b8-444553540000")
    {
        this.dll = dll;
    }

    protected override object CreateInstanceCore(Guid clsid)
    {
        IntPtr module = Native.LoadLibrary(dll);
        if (module == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "Couldn't load the Flash control");
        IntPtr proc = Native.GetProcAddress(module, "DllGetClassObject");
        if (proc == IntPtr.Zero) throw new InvalidOperationException("The Flash control has no class factory");
        Native.DllGetClassObject get = (Native.DllGetClassObject)Marshal.GetDelegateForFunctionPointer(proc, typeof(Native.DllGetClassObject));
        Guid factoryId = typeof(Native.IClassFactory).GUID;
        object factory;
        int hr = get(ref clsid, ref factoryId, out factory);
        if (hr != 0) Marshal.ThrowExceptionForHR(hr);
        Guid unknown = new Guid("00000000-0000-0000-C000-000000000046");
        object control;
        ((Native.IClassFactory)factory).CreateInstance(null, ref unknown, out control);
        return control;
    }

    public void Set(string name, object value)
    {
        object ocx = GetOcx();
        ocx.GetType().InvokeMember(name, BindingFlags.SetProperty, null, ocx, new object[] { value });
    }

    public void TrySet(string name, object value)
    {
        try { Set(name, value); } catch { }
    }

    protected override void CreateSink()
    {
        try { cookie = new ConnectionPointCookie(GetOcx(), new Sink(this), typeof(IFlashEvents)); } catch { }
    }

    protected override void DetachSink()
    {
        if (cookie != null) { cookie.Disconnect(); cookie = null; }
    }

    internal void OnCall(string request)
    {
        Match m = Regex.Match(request, "<invoke name=\"([^\"]*)\"");
        Match a = Regex.Match(request, "<string>(.*?)</string>", RegexOptions.Singleline);
        string result = "<null/>";
        if (m.Success && Call != null) result = Call(m.Groups[1].Value, a.Success ? WebUtility.HtmlDecode(a.Groups[1].Value) : "");
        try { object ocx = GetOcx(); ocx.GetType().InvokeMember("SetReturnValue", BindingFlags.InvokeMethod, null, ocx, new object[] { result }); } catch { }
    }

    [ComImport, Guid("d27cdb6d-ae6d-11cf-96b8-444553540000"), InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    public interface IFlashEvents
    {
        [DispId(-609)] void OnReadyStateChange(int state);
        [DispId(1958)] void OnProgress(int percent);
        [DispId(150)] void FSCommand(string command, string args);
        [DispId(197)] void FlashCall(string request);
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public class Sink : IFlashEvents
    {
        readonly FlashHost host;
        public Sink(FlashHost host) { this.host = host; }
        public void OnReadyStateChange(int state) { }
        public void OnProgress(int percent) { }
        public void FSCommand(string command, string args) { }
        public void FlashCall(string request) { host.OnCall(request); }
    }
}

static class Native
{
    [ComImport, Guid("00000001-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IClassFactory
    {
        void CreateInstance([MarshalAs(UnmanagedType.IUnknown)] object outer, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        void LockServer(bool lockServer);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    public delegate int DllGetClassObject(ref Guid clsid, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr LoadLibrary(string file);
    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] public static extern IntPtr GetProcAddress(IntPtr module, string name);
    public const int WM_NCCALCSIZE = 0x0083, WM_NCHITTEST = 0x0084;
    public const int HTCLIENT = 1, HTCAPTION = 2, HTTRANSPARENT = -1, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14;
    public const int SM_CXFRAME = 32, SM_CYFRAME = 33, SM_CXPADDEDBORDER = 92;
    public const int WM_KEYDOWN = 0x0100, VK_ESCAPE = 0x1B, VK_F11 = 0x7A;
    public const int WM_SIZING = 0x0214;
    public const int WMSZ_LEFT = 1, WMSZ_TOP = 3, WMSZ_TOPLEFT = 4, WMSZ_TOPRIGHT = 5, WMSZ_BOTTOM = 6, WMSZ_BOTTOMLEFT = 7;
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    public struct NCCALCSIZE_PARAMS { public RECT rgrc0, rgrc1, rgrc2; public IntPtr lppos; }
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("shcore.dll")] static extern int SetProcessDpiAwareness(int value);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    public static void UseRealDpi()
    {
        try { SetProcessDpiAwareness(1); return; } catch { }
        try { SetProcessDPIAware(); } catch { }
    }

    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);

}