// The window shared by the guide mods: tabs, rows, ticks, search. Each mod adds a Guide with its own contents.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    public delegate bool EachWindow(IntPtr h, IntPtr p);
    [DllImport("user32")] public static extern bool EnumWindows(EachWindow each, IntPtr p);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] public static extern bool SetProcessDPIAware();
    [DllImport("user32")] public static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] public static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32")] public static extern int SetWindowLong(IntPtr h, int index, int value);
    [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
    [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32")] public static extern bool ClipCursor(IntPtr r);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref POINT at, ref POINT size, IntPtr dc, ref POINT from, int key, ref BLEND blend, int flags);
    [DllImport("user32")] public static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] public static extern IntPtr CreateDIBSection(IntPtr dc, int[] head, uint use, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32")] public static extern bool GdiFlush();
    [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr o);
}

// Lies exactly over a window that lets the game shine through and has its text and pictures, so that only the background is transparent.
class Letters : Form
{
    public Letters(Form below) { FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; Owner = below; }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { CreateParams p = base.CreateParams; p.ExStyle |= 0x8 | 0x20 | 0x80 | 0x80000 | 0x08000000; return p; }   // TOPMOST | TRANSPARENT (clicks go through) | TOOLWINDOW | LAYERED | NOACTIVATE
    }
    public void Put(Bitmap picture, Point at)
    {
        IntPtr screen = Native.GetDC(IntPtr.Zero), dc = Native.CreateCompatibleDC(screen), b = picture.GetHbitmap(Color.FromArgb(0)), old = Native.SelectObject(dc, b);
        Native.POINT to = new Native.POINT(), size = new Native.POINT(), from = new Native.POINT(); to.X = at.X; to.Y = at.Y; size.X = picture.Width; size.Y = picture.Height;
        Native.BLEND blend = new Native.BLEND(); blend.Alpha = 255; blend.Format = 1;
        Native.UpdateLayeredWindow(Handle, screen, ref to, ref size, dc, ref from, 0, ref blend, 2);
        Native.SelectObject(dc, old); Native.DeleteObject(b); Native.DeleteDC(dc); Native.ReleaseDC(IntPtr.Zero, screen);
        if (!Visible) Show();
    }

    // A soft light edge around dark letters and a dark one around light letters. "words" are the parts that get one.
    public static Bitmap Picture(Size size, List<Action<Graphics, Color>> parts, List<Action<Graphics, Color>> words, int wide)
    {
        byte[] p = Cut(size, parts);
        if (words != null)
        {
            byte[] w = Cut(size, words); int[] cover = new int[w.Length / 4], light = new int[w.Length / 4];
            for (int i = 0; i < cover.Length; i++) { cover[i] = w[i * 4 + 3]; light[i] = (w[i * 4] + w[i * 4 + 1] * 2 + w[i * 4 + 2]) / 4; }
            for (int n = 0; n < 2; n++) { cover = Blur(Blur(cover, size.Width, 1, wide), size.Width, size.Width, wide); light = Blur(Blur(light, size.Width, 1, wide), size.Width, size.Width, wide); }
            for (int i = 0; i < cover.Length; i++)
            {
                if (cover[i] == 0) continue;
                int alpha = Math.Min(240, cover[i] * 7), at = i * 4, rest = 255 - p[at + 3], tone = light[i] * 2 < cover[i] ? alpha : 0;
                for (int c = 0; c < 3; c++) p[at + c] = (byte)Math.Min(255, p[at + c] + tone * rest / 255);
                p[at + 3] = (byte)Math.Min(255, p[at + 3] + alpha * rest / 255);
            }
        }
        Bitmap b = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        BitmapData d = b.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.WriteOnly, b.PixelFormat); Marshal.Copy(p, 0, d.Scan0, p.Length); b.UnlockBits(d);
        return b;
    }
    // The mean of the points up to "wide" before and after, in a row (step 1) or in a column (step = width).
    static int[] Blur(int[] from, int width, int step, int wide)
    {
        int[] to = new int[from.Length]; int lines = step == 1 ? from.Length / width : width, count = from.Length / lines, all = 2 * wide + 1;
        for (int line = 0; line < lines; line++)
        {
            int first = step == 1 ? line * width : line, sum = 0;
            for (int i = 0; i < Math.Min(wide, count); i++) sum += from[first + i * step];
            for (int i = 0; i < count; i++)
            {
                if (i + wide < count) sum += from[first + (i + wide) * step];
                if (i - wide > 0) sum -= from[first + (i - wide - 1) * step];
                to[first + i * step] = sum / all;
            }
        }
        return to;
    }
    // Drawn on black and on white, a point tells how much of it is covered and with which colour.
    static byte[] Cut(Size size, List<Action<Graphics, Color>> parts)
    {
        byte[] dark = Points(size, parts, Color.Black), light = Points(size, parts, Color.White);
        for (int i = 0; i < dark.Length; i += 4)
        {
            int cover = 255 - (light[i] + light[i + 1] + light[i + 2] - dark[i] - dark[i + 1] - dark[i + 2]) / 3;   // ClearType covers each colour differently
            for (int c = 0; c < 3; c++) { int own = 255 - light[i + c] + dark[i + c]; dark[i + c] = own <= 0 ? (byte)0 : (byte)Math.Min(cover, dark[i + c] * cover / own); }
            dark[i + 3] = (byte)cover;
        }
        return dark;
    }
    // On a real drawing surface: in a Bitmap the edges of the letters would be mixed with a colour of GDI+.
    static byte[] Points(Size size, List<Action<Graphics, Color>> parts, Color back)
    {
        int[] head = { 40, size.Width, -size.Height, 1 | 32 << 16, 0, 0, 0, 0, 0, 0 };   // BITMAPINFOHEADER: 32 bits a point, from the top down
        IntPtr bits, dc = Native.CreateCompatibleDC(IntPtr.Zero), h = Native.CreateDIBSection(dc, head, 0, out bits, IntPtr.Zero, 0), old = Native.SelectObject(dc, h);
        byte[] p = new byte[size.Width * size.Height * 4];
        using (Graphics g = Graphics.FromHdc(dc)) { g.Clear(back); foreach (Action<Graphics, Color> part in parts) part(g, back); g.Flush(FlushIntention.Sync); }
        Native.GdiFlush(); if (bits != IntPtr.Zero) Marshal.Copy(bits, p, 0, p.Length);
        Native.SelectObject(dc, old); Native.DeleteObject(h); Native.DeleteDC(dc); return p;
    }
}

// Never takes the focus from the game.
class QuietForm : Form
{
    // For tests on a desktop nobody sees, where no window is ever in front: the stand-in game counts as being there.
    public static bool Unseen;
    protected static int FrontProcess(Process game) { if (Unseen) return game.Id; int id; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out id); return id; }

    // Windows puts a small input sign of its own on that desktop, as another window of the game; the game is the largest.
    protected static IntPtr WindowOf(Process game)
    {
        if (!Unseen) return game.MainWindowHandle;
        IntPtr best = IntPtr.Zero; int most = 0;
        Native.EnumWindows(delegate(IntPtr h, IntPtr p)
        {
            int id; Native.RECT r; Native.GetWindowThreadProcessId(h, out id);
            if (id == game.Id && Native.IsWindowVisible(h) && Native.GetClientRect(h, out r) && r.R * r.B > most) { best = h; most = r.R * r.B; }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    protected static Color Paper { get { return Style.Now.Paper; } }
    protected static Color Ink { get { return Style.Now.Ink; } }
    protected static Color Faint { get { return Style.Now.Faint; } }
    protected static Color Line { get { return Style.Now.Line; } }
    protected static Color Head { get { return Style.Now.Head; } }
    protected static Color HeadText { get { return Style.Now.HeadText; } }
    protected static Color Marked { get { return Style.Now.Marked; } }
    protected static Color Warn { get { return Style.Now.Warn; } }

    public QuietForm()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true; TopMost = true;
    }
    protected override bool ShowWithoutActivation { get { return true; } }

    // What stays solid while the background is transparent, in the order of painting.
    readonly List<Action<Graphics, Color>> solid = new List<Action<Graphics, Color>>(), words = new List<Action<Graphics, Color>>();
    Letters letters;
    protected void StartPaint() { solid.Clear(); words.Clear(); glow = 9; }
    int glow;   // how wide the shadow is, by the smallest font
    protected void Solid(Graphics g, Action<Graphics> draw) { if (!Style.Now.Apart) draw(g); else solid.Add(delegate(Graphics o, Color back) { draw(o); }); }
    protected void Words(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags flags) { Solid(g, delegate(Graphics o) { TextRenderer.DrawText(o, s, f, r, c, flags); }); if (!Style.Now.Apart) return; words.Add(solid[solid.Count - 1]); glow = Math.Min(glow, Math.Max(1, (int)Math.Round(f.Size * 0.11))); }
    protected void ShadowToo() { if (Style.Now.Apart) words.Add(solid[solid.Count - 1]); }   // for the picture painted just now
    // Something was painted over this place.
    protected void Covered(Rectangle r) { if (!Style.Now.Apart) return; solid.Add(delegate(Graphics o, Color back) { using (SolidBrush b = new SolidBrush(back)) o.FillRectangle(b, r); }); words.Add(solid[solid.Count - 1]); }
    public Bitmap SolidPicture() { return Letters.Picture(ClientSize, solid, Style.Now.Shadow ? words : null, glow); }
    protected void EndPaint()
    {
        if (!Style.Now.Apart || !Visible) { if (letters != null) letters.Hide(); return; }
        if (letters == null) letters = new Letters(this);
        using (Bitmap b = SolidPicture()) letters.Put(b, Location);
    }
    protected override void OnLocationChanged(EventArgs e) { base.OnLocationChanged(e); if (letters != null && letters.Visible) letters.Location = Location; }
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible && letters != null) letters.Hide(); else if (Visible) Invalidate(); }

    protected override CreateParams CreateParams
    {
        get { CreateParams p = base.CreateParams; p.ExStyle |= 0x8 | 0x80 | 0x08000000; return p; }   // TOPMOST | TOOLWINDOW | NOACTIVATE
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; }   // WM_MOUSEACTIVATE: MA_NOACTIVATE
        if (m.Msg == 0x312) { SwitchMouse(); return; }   // WM_HOTKEY
        base.WndProc(ref m);
    }
    // Some games keep the mouse inside their window while they have the focus. F10 takes the focus, or gives it back.
    const int NoActivate = 0x08000000, KeyMouse = 0x79;
    bool watching, free;
    IntPtr behind;
    protected void TakeFocus() { Native.SetWindowLong(Handle, -20, Native.GetWindowLong(Handle, -20) & ~NoActivate); Native.SetForegroundWindow(Handle); }
    protected void GiveFocus(IntPtr game) { Native.SetWindowLong(Handle, -20, Native.GetWindowLong(Handle, -20) | NoActivate); if (game != IntPtr.Zero) Native.SetForegroundWindow(game); }
    // Called again and again; the key belongs to us only while the window can be seen.
    protected void WatchMouse(bool on, IntPtr game)
    {
        behind = game;
        if (on != watching) { watching = on; if (on) Native.RegisterHotKey(Handle, 1, 0x4000, KeyMouse); else Native.UnregisterHotKey(Handle, 1); }
        if (!free) return;
        if (Native.GetForegroundWindow() == Handle) Native.ClipCursor(IntPtr.Zero); else { free = false; GiveFocus(IntPtr.Zero); Invalidate(); }
    }
    void SwitchMouse()
    {
        if (free) { free = false; GiveFocus(behind); }
        else if (Visible) { TakeFocus(); free = true; Native.ClipCursor(IntPtr.Zero); }
        Invalidate();
    }
    // Tells the keys, as many as there is room for between two places of the title bar.
    protected void MouseHint(Graphics g, Font font, Color color, int left, int right, int height)
    {
        string mouse = free ? "F10 回到游戏" : "F10 放开鼠标";
        foreach (string s in new[] { "F9 隐藏 · " + mouse, mouse, "F10" })
        {
            int wide = TextRenderer.MeasureText(g, s, font).Width;
            if (right - left < wide) continue;
            Words(g, s, font, new Rectangle(right - wide, 0, wide, height), color, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            return;
        }
    }
    protected static GraphicsPath Rounded(Rectangle r, int d)
    {
        GraphicsPath p = new GraphicsPath(); d = Math.Max(2, d);
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    // Dragging the border. 1 left, 2 right, 4 top, 8 bottom.
    int held; Rectangle before; Point from;
    protected bool Sizing { get { return held != 0; } }
    protected Rectangle Unsized { get { return before; } }
    int Edge(Point p, int wide, bool high)
    {
        int e = p.X < wide ? 1 : p.X >= Width - wide ? 2 : 0;
        if (!high) return e;
        int near = wide * 3;
        if (p.Y >= Height - wide || (e != 0 && p.Y >= Height - near)) e |= 8; else if (p.Y < wide / 2 || (e != 0 && p.Y < near)) e |= 4;
        if ((e & 12) != 0 && (e & 3) == 0) e |= p.X < near ? 1 : p.X >= Width - near ? 2 : 0;
        return e;
    }
    protected bool TakeEdge(Point p, int wide, bool high) { held = Edge(p, wide, high); before = Bounds; from = PointToScreen(p); return Sizing; }
    protected void LeaveEdge() { held = 0; }
    // The mouse shows what can be dragged or clicked, and the thing that can be clicked gets a little darker.
    Rectangle hot;
    protected Rectangle TextField;   // stays as it is: the text box inside would not get darker with it
    protected void ShowTarget(Point p, int wide, bool sizes, bool high, List<KeyValuePair<Rectangle, Action>> buttons)
    {
        int e = sizes ? Edge(p, wide, high) : 0; Rectangle now = Rectangle.Empty;
        if (e == 0) for (int i = buttons.Count - 1; i >= 0 && now.IsEmpty; i--) if (buttons[i].Key.Contains(p)) now = buttons[i].Key;
        if (now != hot) { hot = now; Invalidate(); }
        Cursor = !now.IsEmpty ? now == TextField ? Cursors.IBeam : Cursors.Hand : e == 0 ? Cursors.Default : e == 5 || e == 10 ? Cursors.SizeNWSE : e == 6 || e == 9 ? Cursors.SizeNESW : e < 4 ? Cursors.SizeWE : Cursors.SizeNS;
    }
    protected void PaintTarget(Graphics g, List<KeyValuePair<Rectangle, Action>> buttons)
    {
        // After scrolling there may be something else below the mouse.
        if (!hot.IsEmpty && hot != TextField && buttons.Exists(delegate(KeyValuePair<Rectangle, Action> b) { return b.Key == hot; })) using (SolidBrush b = new SolidBrush(Color.FromArgb(28, Ink))) g.FillRectangle(b, hot);
    }
    protected override void OnMouseLeave(EventArgs e) { if (!hot.IsEmpty) { hot = Rectangle.Empty; Invalidate(); } base.OnMouseLeave(e); }
    protected Rectangle DragEdge(Point p, Size least)
    {
        p = PointToScreen(p); Rectangle area = Screen.FromRectangle(before).Bounds;
        int l = before.Left, t = before.Top, r = before.Right, b = before.Bottom, x = p.X - from.X, y = p.Y - from.Y;
        if ((held & 1) != 0) l = Math.Max(Math.Min(area.Left, l), Math.Min(l + x, r - least.Width));
        if ((held & 2) != 0) r = Math.Min(Math.Max(area.Right, r), Math.Max(r + x, l + least.Width));
        if ((held & 4) != 0) t = Math.Max(Math.Min(area.Top, t), Math.Min(t + y, b - least.Height));
        if ((held & 8) != 0) b = Math.Min(Math.Max(area.Bottom, b), Math.Max(b + y, t + least.Height));
        return Rectangle.FromLTRB(l, t, r, b);
    }

    // Some fonts have no regular or no bold form.
    protected static Font MakeFont(int size, FontStyle style)
    {
        try { return new Font(Style.Now.Font, size, style, GraphicsUnit.Pixel); }
        catch (ArgumentException) { return new Font(Host.FallbackFont, size, style, GraphicsUnit.Pixel); }
    }
    protected void PutOnTop(Rectangle r) { Native.SetWindowPos(Handle, (IntPtr)(-1), r.X, r.Y, r.Width, r.Height, 0x10); }
}

class Row
{
    public string Text, Note = "", Right = "", Key;
    public bool Heading, Done, Auto, Late;
    public bool Stay;                // the page is not scrolled back to the top after a click on Choices
    public Action Click;             // for rows without a tick
    public Action RightClick;        // for a text at the right that opens something
    public string[] Choices;         // a line of small buttons instead of text
    public int Chosen; public Action<int> Pick; public Predicate<int> On;   // On: for lines where several can be chosen
    public Color[][] Looks;          // background and text of the small buttons, when they are not all the same
    public string Hint;              // for Choices: a question mark after the buttons, and the text shown while the mouse is over it
    public Color Swatch;             // a small field of colour at the right
    public Image Icon; public bool Indent;   // a small picture before the text; Indent: the same place left empty
    public int Y, Height, TextHeight;
}

class Page
{
    public readonly List<Row> Rows = new List<Row>();
    readonly Notes notes;
    public Page(Notes notes) { this.notes = notes; }

    public Row Add(string text) { Row r = new Row(); r.Text = text; Rows.Add(r); return r; }
    public Row Add(string text, string note) { Row r = Add(text); r.Note = note ?? ""; return r; }
    public Row Add(string text, string note, string right) { Row r = Add(text, note); r.Right = right ?? ""; return r; }
    // A tick the user sets.
    public Row Tick(string text, string note, string key) { Row r = Add(text, note); r.Key = key; r.Done = notes.Has(key); return r; }
    // A tick that follows the save.
    public Row Tick(string text, string note, bool done) { Row r = Add(text, note); r.Done = done; r.Auto = true; r.Key = ""; return r; }
    // Goes in front of the rows added since "at"; no heading without rows.
    public Row Heading(int at, string text, string right)
    {
        if (Rows.Count == at) return null;
        Row r = new Row(); r.Text = text; r.Right = right; r.Heading = true; Rows.Insert(at, r); return r;
    }
    public Row Choose(string[] names, int chosen, Action<int> pick) { Row r = Add(""); r.Choices = names; r.Chosen = chosen; r.Pick = pick; return r; }
}

abstract class Guide
{
    public Notes Notes;
    public string Search = "";
    public abstract string[] Tabs { get; }
    public abstract string Title { get; }
    public virtual string State { get { return ""; } }
    public virtual bool Late { get { return false; } }
    // Reads the progress again when it changed; true: something is new. May fail while the game is writing.
    public abstract bool Look();
    public abstract void Build(Page p, int tab);
    public virtual void BuildSmall(Page p) { }   // what stays below the title while the window is folded; nothing: the title only
    public virtual bool CanSearch(int tab) { return false; }
    public virtual string SearchHint(int tab) { return "搜索"; }
    // Text of the button at the bottom, which turns Notes.All on and off; null: no button.
    public virtual string Toggle(int tab) { return null; }

    // Arrows beside the title, for guides with chapters. Move(0) goes back to where the player is.
    public virtual bool HasSteps { get { return false; } }
    public virtual bool Away { get { return false; } }
    public virtual void Move(int by) { }
    // A second button at the bottom.
    public virtual string Extra { get { return null; } }
    public virtual bool ExtraOn { get { return false; } }
    public virtual void DoExtra() { }
    // The right stick of a controller turns and scrolls the pages; only for games that do not use it themselves.
    public virtual bool Pad { get { return false; } }
    // Called 20 times a second.
    public virtual void Poll(bool active, bool shown) { }
    public virtual void Close() { }
    public Form Window;

    public bool Found(params string[] texts)
    {
        if (Search == "") return true;
        foreach (string t in texts) if (t != null && t.IndexOf(Search, StringComparison.CurrentCultureIgnoreCase) >= 0) return true;
        return false;
    }
    public static string Join(params string[] parts) { return string.Join(" · ", Array.FindAll(parts, delegate(string s) { return !string.IsNullOrEmpty(s); })); }
    public static void Open(string url) { try { Process.Start(url); } catch (System.ComponentModel.Win32Exception) { } }
}

class Overlay : QuietForm
{
    const int KeyShow = 0x78;   // F9
    readonly Process game, parent;
    readonly Guide guide;
    readonly Notes notes;
    readonly float screen;
    float scale;
    Font text, small, title, bold;
    readonly Timer timer = new Timer();
    readonly TextBox box = new TextBox();
    readonly List<KeyValuePair<Rectangle, Action>> buttons = new List<KeyValuePair<Rectangle, Action>>();
    List<Row> rows = new List<Row>();
    DateTime nextLook, retryAt;
    int tab, scroll, contentHeight, tall, room = int.MaxValue;
    readonly Dictionary<int, int> places = new Dictionary<int, int>();   // how far each page was scrolled; -1 is the style page
    string part;   // the chapter that is shown
    bool styling, wanted = true, showDown, moving, barDrag;
    Point grab, gameAt;
    IntPtr gameWindow;
    Action changed;   // only set when the window shows nothing but the style page

    // The style page on its own, for windows that are not made with a Guide.
    class StyleGuide : Guide
    {
        public override string[] Tabs { get { return new[] { "" }; } }
        public override string Title { get { return "样式"; } }
        public override bool Look() { return false; }
        public override void Build(Page p, int tab) { }
    }
    public static Overlay ForStyle(float screen, Action changed)
    {
        Guide g = new StyleGuide(); g.Notes = new Notes(null);
        Overlay o = new Overlay(null, null, g, screen); o.styling = true; o.changed = changed;
        return o;
    }
    public void Switch(Rectangle beside, IntPtr game)
    {
        if (Visible) { Hide(); return; }
        Rectangle area = Screen.FromRectangle(beside).Bounds;
        gameWindow = game; room = area.Height; ClientSize = WantedSize(); Build(); Show();
        int x = beside.X - Width - S(6) >= area.X ? beside.X - Width - S(6) : Math.Min(beside.Right + S(6), area.Right - Width);
        PutOnTop(new Rectangle(x, Math.Max(area.Y, Math.Min(beside.Y, area.Bottom - Height)), Width, Height));
    }

    public Overlay(Process game, Process parent, Guide guide, float screen)
    {
        this.game = game; this.parent = parent; this.guide = guide; this.screen = screen; notes = guide.Notes; guide.Window = this;
        Text = guide.Title;
        UseStyle();
        tab = Math.Max(0, Math.Min(guide.Tabs.Length - 1, notes.Number("tab", 0)));
        ClientSize = WantedSize();
        box.BorderStyle = BorderStyle.None; box.Visible = false; box.TabStop = false;
        box.TextChanged += delegate { guide.Search = box.Text.Trim(); scroll = 0; Build(); };
        box.MouseDown += delegate { StartTyping(); Invalidate(); };
        box.LostFocus += delegate { typing = false; ShowBox(); Invalidate(); };
        box.KeyDown += delegate(object o, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter && e.KeyCode != Keys.Escape) return;
            e.SuppressKeyPress = true; if (e.KeyCode == Keys.Escape) box.Text = ""; StopTyping();
        };
        Controls.Add(box);
        timer.Interval = 50; timer.Tick += delegate { Poll(); };
    }

    void UseStyle()
    {
        Style s = Style.Now;
        scale = screen * s.Size / 100f;
        foreach (Font f in new[] { text, bold, small, title }) if (f != null) f.Dispose();
        text = MakeFont(S(14), FontStyle.Regular); bold = MakeFont(S(14), FontStyle.Bold); small = MakeFont(S(12), FontStyle.Regular); title = MakeFont(S(17), FontStyle.Bold);
        BackColor = Paper; box.Font = text; box.BackColor = Paper; box.ForeColor = Ink;
        Opacity = s.Shown;
    }
    void ChangeStyle(Action change)
    {
        change(); Style.Now.Save(); UseStyle(); ClientSize = WantedSize(); Build();
        if (changed != null) changed();
    }
    // Another window of ours opens in front of the game; afterwards the game goes on.
    void Ask(CommonDialog dialog, Action accept)
    {
        using (dialog) if (dialog.ShowDialog(this) == DialogResult.OK) ChangeStyle(accept);
        if (gameWindow != IntPtr.Zero) Native.SetForegroundWindow(gameWindow);
    }

    void BuildStyle(Page p)
    {
        Style s = Style.Now;
        int at = p.Rows.Count;
        List<string> themes = new List<string>(Style.Themes); if (s.Theme == Style.Custom) themes.Add(Style.Custom);
        p.Choose(themes.ToArray(), themes.IndexOf(s.Theme), delegate(int i) { ChangeStyle(delegate { s.Choose(themes[i]); }); })
            .Looks = Array.ConvertAll(themes.ToArray(), delegate(string t) { return new[] { Style.Of(t, 0), Style.Of(t, 1) }; });
        p.Heading(at, "主题", "所有攻略浮窗共用");
        at = p.Rows.Count;
        int known = Array.IndexOf(Style.Fonts, s.Font);
        List<string> fonts = new List<string>(Style.FontNames); fonts.Add(known < 0 ? s.Font : "其他…");
        p.Choose(fonts.ToArray(), known < 0 ? fonts.Count - 1 : known, delegate(int i)
        {
            if (i < Style.Fonts.Length) { ChangeStyle(delegate { s.Font = Style.Fonts[i]; }); return; }
            FontDialog d = new FontDialog(); d.ShowEffects = false; d.AllowVerticalFonts = false; d.Font = text;
            Ask(d, delegate { s.Font = d.Font.Name; });
        });
        p.Heading(at, "字体", "");
        at = p.Rows.Count;
        int[] sizes = { 85, 100, 115, 130, 150 }, solid = { 100, 80, 60, 40, 20, 5 };
        if (!s.Text) solid = Array.FindAll(solid, delegate(int v) { return v >= Style.Least; });
        p.Choose(new[] { "小", "标准", "大", "更大", "特大" }, Array.IndexOf(sizes, s.Size), delegate(int i) { ChangeStyle(delegate { s.Size = sizes[i]; }); });
        p.Heading(at, "大小", "");
        at = p.Rows.Count;
        p.Choose(Array.ConvertAll(solid, delegate(int v) { return v == 100 ? "不透明" : v + "%"; }), Array.IndexOf(solid, (int)Math.Round(s.Shown * 100)), delegate(int i) { ChangeStyle(delegate { s.Opacity = solid[i]; }); });
        Row keep = p.Add("文字始终保持可见", "背景透明时，文字和图标不跟着变淡");
        keep.Key = ""; keep.Done = s.Text; keep.Click = delegate { ChangeStyle(delegate { s.Text = !s.Text; }); };
        Row shadow = p.Add("文字加阴影", "上面一项勾选时才有");
        shadow.Key = ""; shadow.Done = s.Shadow; shadow.Click = delegate { ChangeStyle(delegate { s.Shadow = !s.Shadow; }); };
        p.Heading(at, "透明度", "");
        at = p.Rows.Count;
        p.Add("F9 显示或隐藏");
        p.Add("F10 放开鼠标", "游戏锁住鼠标、点不到浮窗时用；再按一次回到游戏");
        p.Add("拖动标题栏来移动", "双击标题栏收起或展开");
        p.Add("拖动边框改大小", "双击边框恢复原来的大小");
        p.Heading(at, "操作", "");
        at = p.Rows.Count;
        for (int i = 0; i < Style.Parts.Length; i++)
        {
            int part = i;
            Row r = p.Add(Style.Parts[i]); r.Swatch = s[i];
            r.Click = delegate { ColorDialog d = new ColorDialog(); d.FullOpen = true; d.Color = s[part]; Ask(d, delegate { s.Change(part, d.Color); }); };
        }
        p.Heading(at, "配色", "点一项来改颜色");
    }

    bool CanSearch { get { return !styling && guide.CanSearch(tab); } }
    string BottomText { get { return styling ? "完成" : guide.Toggle(tab); } }

    int S(float v) { return (int)Math.Round(v * scale); }
    int Top0 { get { return S(38); } }
    int TabsAt { get { return S(64); } }
    int TabsEnd { get { return TabsAt + (guide.Tabs.Length > 1 ? S(30) : 0); } }
    int BodyTop { get { return notes.Folded ? S(62) : TabsEnd + S(CanSearch ? 42 : 6); } }
    int BodyBottom { get { return ClientSize.Height - (notes.Folded ? S(2) : BottomText == null ? S(6) : S(32)); } }
    Size WantedSize() { return new Size(S(notes.Wide), notes.Folded ? S(62) + Math.Min(contentHeight == 0 ? 0 : contentHeight + S(2), Math.Min(S(notes.Tall), room) - S(62)) : tall > 0 ? tall : Math.Min(S(notes.Tall), room)); }

    // Starts hidden; the timer decides when to show it.
    protected override void SetVisibleCore(bool value)
    {
        if (!IsHandleCreated && game != null) { CreateHandle(); timer.Start(); value = false; }
        base.SetVisibleCore(value);
    }

    // Typing needs the focus, which the window never takes otherwise.
    void StartTyping() { typing = true; ShowBox(); TakeFocus(); box.Focus(); }
    // An empty box is hidden, so that the painted hint can be seen.
    bool typing;
    void ShowBox() { box.Visible = CanSearch && !notes.Folded && (typing || box.Text != ""); }
    void StopTyping() { GiveFocus(gameWindow); }

    void Poll()
    {
        try
        {
            if (game.HasExited || (parent != null && parent.HasExited)) { Close(); return; }
            game.Refresh();
            IntPtr w = WindowOf(game);
            int front = FrontProcess(game);
            bool active = w != IntPtr.Zero && !Native.IsIconic(w) && (front == game.Id || (Visible && front == Process.GetCurrentProcess().Id));
            gameWindow = w;
            bool v = active && Native.GetAsyncKeyState(KeyShow) < 0;
            if (v && !showDown) { if (wanted && box.Focused) StopTyping(); wanted = !wanted; }
            showDown = v;
            WatchMouse(active && wanted, w);
            guide.Poll(active, active && wanted);
            if (guide.Pad && active && wanted && Visible) Steer();
            Look();
            if (!active || !wanted) { if (Visible) Hide(); return; }
            Place(w);
        }
        catch (InvalidOperationException) { }   // the game is just ending
    }

    // Right stick: up and down scroll, left and right turn the page once until it is let go.
    bool turned;
    void Steer()
    {
        float x, y; if (!Stick.Read(out x, out y)) return;
        if (Math.Abs(x) < 0.4f) turned = false;
        if (Math.Abs(x) > 0.7f && Math.Abs(x) > Math.Abs(y))
        {
            if (turned || box.Focused) return; int n = guide.Tabs.Length; turned = true;
            if (n > 1) { Turn(false, styling || notes.Folded ? tab : (tab + (x > 0 ? 1 : n - 1)) % n); notes.Set("tab", tab.ToString()); }
        }
        else if (Math.Abs(y) > 0.3f && !notes.Folded && Math.Abs(y) > Math.Abs(x)) ScrollTo(scroll - (int)(y * S(36)));
    }

    void Place(IntPtr w)
    {
        Native.RECT c; Native.POINT o = new Native.POINT();
        if (!Native.GetClientRect(w, out c) || !Native.ClientToScreen(w, ref o) || c.R == 0) return;
        gameAt = new Point(o.X, o.Y);
        if (moving || Sizing) return;
        Rectangle area = Screen.FromHandle(w).Bounds;
        room = area.Height;
        Size size = WantedSize();
        if (notes.X == int.MinValue)
        {
            // Beside the game when there is room, otherwise over its right edge.
            notes.X = o.X + c.R + size.Width + S(6) <= area.Right ? c.R + S(6) : c.R - size.Width - S(6);
            notes.Y = 0;
        }
        int x = Math.Max(area.X, Math.Min(o.X + notes.X, area.Right - size.Width)), y = Math.Max(area.Y, Math.Min(o.Y + notes.Y, area.Bottom - size.Height));
        Rectangle at = new Rectangle(x, y, size.Width, size.Height);
        if (!Visible) Show();
        else if (Bounds == at) return;
        PutOnTop(at);
        Build();
    }

    void Look()
    {
        if (DateTime.UtcNow < nextLook || DateTime.UtcNow < retryAt) return;
        nextLook = DateTime.UtcNow.AddSeconds(0.4);
        try { if (guide.Look()) Build(); }
        catch (Exception e)
        {
            if (!Host.IsReadError(e)) throw;
            retryAt = DateTime.UtcNow.AddSeconds(2);   // the game may still be writing
        }
    }

    public void Build()
    {
        if (guide.HasSteps && part != guide.Title) { if (part != null) { places.Clear(); if (!styling) scroll = 0; } part = guide.Title; }
        Page p = new Page(notes);
        if (notes.Folded) guide.BuildSmall(p); else if (styling) BuildStyle(p); else guide.Build(p, tab);
        if (p.Rows.Count == 0 && !notes.Folded) p.Add(guide.Search == "" ? "这里暂时没有内容" : "没有找到“" + guide.Search + "”");
        rows = p.Rows;
        ShowBox();
        box.SetBounds(S(18), TabsEnd + S(13), ClientSize.Width - S(56), S(22));
        int y = 0;
        foreach (Row r in rows) { if (r.Heading && y > 0) y += S(8); r.Y = y; MeasureRow(r); y += r.Height; }
        contentHeight = rows.Count == 0 ? 0 : y + S(8);
        ScrollTo(scroll);
    }

    // For pictures in tests: one page in full length.
    public void ShowAll(int newTab, string search)
    {
        if (newTab < 0) { styling = true; newTab = 0; }
        tab = newTab; tall = S(100); ClientSize = WantedSize(); CreateControl();
        if (search != "") box.Text = search;
        Build(); tall = Math.Min(BodyTop + contentHeight + S(40), 6000); ClientSize = WantedSize(); Build();
    }
    public string AsText()
    {
        StringBuilder t = new StringBuilder("[" + guide.Title + "] " + guide.State + (guide.Late ? " !" : "") + "\r\n");
        foreach (Row r in rows)
            t.Append(r.Heading ? "== " : r.Key != null ? (r.Done ? "[x] " : "[ ] ") : "").Append(r.Choices != null ? "< " + string.Join(" | ", r.Choices) + " > " + r.Chosen : r.Text)
                .Append(r.Right == "" ? "" : "  <" + r.Right + ">").Append(r.Late ? " !" : "").Append(r.Note == "" ? "" : "  // " + r.Note.Replace("\n", " / ")).Append("\r\n");
        return t.ToString();
    }

    const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
    static bool HasTick(Row r) { return !r.Heading && r.Key != null; }
    int TextLeft(Row r) { return r.Heading ? S(10) : HasTick(r) ? S(36) : r.Icon != null || r.Indent ? S(44) : S(14); }
    int RightWidth(Row r) { return r.Right == "" ? S(20) : S(28) + TextRenderer.MeasureText(r.Right, small, Size.Empty, TextFormatFlags.NoPrefix).Width; }
    int TextWidth(Row r) { return ClientSize.Width - TextLeft(r) - RightWidth(r); }
    int NoteWidth(Row r) { return ClientSize.Width - TextLeft(r) - S(20); }

    void MeasureRow(Row r)
    {
        if (r.Choices != null) { r.Height = PlaceChoices(r, null, 0) + S(2); return; }
        r.TextHeight = r.Heading ? S(24) : TextRenderer.MeasureText(r.Text, text, new Size(TextWidth(r), 9999), Wrap).Height;
        r.Height = r.TextHeight + S(r.Heading ? 8 : 10) + (r.Note == "" ? 0 : TextRenderer.MeasureText(r.Note, small, new Size(NoteWidth(r), 9999), Wrap).Height + S(1));
        if (r.Icon != null) r.Height = Math.Max(r.Height, S(32));
    }

    // Draws the small buttons, or only measures them without a Graphics.
    int PlaceChoices(Row r, Graphics g, int top)
    {
        int x = S(10), y = S(4), high = S(24);
        for (int i = 0; i < r.Choices.Length; i++)
        {
            int n = i, wide = TextRenderer.MeasureText(r.Choices[i], small, Size.Empty, TextFormatFlags.NoPrefix).Width + S(10);
            if (x > S(10) && x + wide > ClientSize.Width - S(14)) { x = S(10); y += high + S(4); }
            if (g != null)
            {
                Rectangle at = new Rectangle(x, top + y, wide, high);
                bool on = r.On != null ? r.On(i) : i == r.Chosen; Color[] look = r.Looks == null ? null : r.Looks[i];
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = Rounded(at, S(8)))
                {
                    if (on || look != null) using (SolidBrush b = new SolidBrush(look != null ? look[0] : Marked)) g.FillPath(b, path);
                    if (on) Solid(g, delegate(Graphics o) { o.SmoothingMode = SmoothingMode.AntiAlias; using (GraphicsPath edge = Rounded(at, S(8))) using (Pen p = new Pen(look != null ? Ink : Faint, look != null ? Math.Max(2, S(2)) : 1)) o.DrawPath(p, edge); o.SmoothingMode = SmoothingMode.Default; });
                    else using (Pen p = new Pen(Line)) g.DrawPath(p, path);
                }
                g.SmoothingMode = SmoothingMode.Default;
                Words(g, r.Choices[i], small, at, look != null ? look[1] : Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                AddButton(at, delegate { r.Pick(n); if (!styling && !r.Stay) scroll = 0; Build(); });
            }
            x += wide + S(4);
        }
        if (r.Hint != null)
        {
            int side = S(18); if (x > S(10) && x + side > ClientSize.Width - S(14)) { x = S(10); y += high + S(4); }
            if (g != null)
            {
                Rectangle at = new Rectangle(x + S(4), top + y + (high - side) / 2, side, side); bool over = hint != null && hint == r.Hint;
                g.SmoothingMode = SmoothingMode.AntiAlias; using (Pen p = new Pen(over ? Ink : Faint)) g.DrawEllipse(p, at); g.SmoothingMode = SmoothingMode.Default;
                Words(g, "?", small, at, over ? Ink : Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                Rectangle seen = Rectangle.Intersect(Rectangle.Inflate(at, S(4), S(4)), new Rectangle(0, BodyTop + covered, ClientSize.Width, BodyBottom - BodyTop - covered)); if (seen.Height > 0) hints.Add(new KeyValuePair<Rectangle, string>(seen, r.Hint));
            }
        }
        return y + high + S(4);
    }

    // The text of a question mark, its first line in bold, in a box below it or, without room there, above it.
    readonly List<KeyValuePair<Rectangle, string>> hints = new List<KeyValuePair<Rectangle, string>>();
    string hint;
    void FindHint(Point p)
    {
        string now = null; foreach (KeyValuePair<Rectangle, string> h in hints) if (h.Key.Contains(p)) now = h.Value;
        if (now != hint) { hint = now; Invalidate(); } if (now != null) Cursor = Cursors.Help;
    }
    public void ShowFirstHint() { if (hints.Count > 0) hint = hints[0].Value; }   // for pictures
    void PaintHint(Graphics g)
    {
        int i = hint == null ? -1 : hints.FindIndex(delegate(KeyValuePair<Rectangle, string> h) { return h.Value == hint; }); if (i < 0) return;
        int cut = hint.IndexOf('\n'); string head = cut < 0 ? "" : hint.Substring(0, cut), body = hint.Substring(cut + 1);
        Rectangle mark = hints[i].Key; int wide = ClientSize.Width - S(24), top = head == "" ? 0 : TextRenderer.MeasureText(head, bold, new Size(wide - S(20), 9999), Wrap).Height + S(4);
        int high = top + TextRenderer.MeasureText(body, small, new Size(wide - S(20), 9999), Wrap).Height + S(18), y = mark.Bottom + S(2);
        if (y + high > ClientSize.Height - S(6)) y = Math.Max(S(6), mark.Top - high - S(2) > S(6) ? mark.Top - high - S(2) : ClientSize.Height - S(6) - high);
        Rectangle box = new Rectangle(S(12), y, wide, high); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath path = Rounded(box, S(8))) using (SolidBrush b = new SolidBrush(Paper)) using (Pen p = new Pen(Ink)) { g.FillPath(b, path); g.DrawPath(p, path); }
        Covered(box); g.SmoothingMode = SmoothingMode.Default; if (top > 0) Words(g, head, bold, new Rectangle(box.X + S(10), box.Y + S(9), wide - S(20), top), Ink, Wrap);
        Words(g, body, small, new Rectangle(box.X + S(10), box.Y + S(9) + top, wide - S(20), high), Ink, Wrap);
    }
    protected override void OnMouseLeave(EventArgs e) { if (hint != null) { hint = null; Invalidate(); } base.OnMouseLeave(e); }

    void ScrollTo(int y) { scroll = Math.Max(0, Math.Min(y, contentHeight - (BodyBottom - BodyTop))); Invalidate(); }

    // The heading of the rows at the top stays in sight until the next one pushes it away.
    Row Pinned(out int y)
    {
        Row top = null; y = 0;
        foreach (Row r in rows)
        {
            if (!r.Heading) continue;
            if (r.Y < scroll) { top = r; continue; }
            if (top != null) y = Math.Min(0, r.Y - scroll - top.Height);
            break;
        }
        return top;
    }

    void Turn(bool style, int to)
    {
        if (!notes.Folded) places[styling ? -1 : tab] = scroll; box.Text = ""; notes.Folded = false;
        styling = style; tab = to;
        if (!places.TryGetValue(styling ? -1 : tab, out scroll)) scroll = 0;
        Build();
    }
    void Fold()
    {
        int at = styling ? -1 : tab; if (!notes.Folded) places[at] = scroll;
        notes.Folded = !notes.Folded; notes.Save(); scroll = 0; if (!notes.Folded) places.TryGetValue(at, out scroll);
        Build(); if (!notes.Folded) return;
        ClientSize = WantedSize(); Build();
    }

    // Only the part that can be seen reacts to clicks.
    int covered;
    void AddButton(Rectangle r, Action act)
    {
        r = Rectangle.Intersect(r, new Rectangle(0, BodyTop + covered, ClientSize.Width, BodyBottom - BodyTop - covered));
        if (r.Height > 0) buttons.Add(new KeyValuePair<Rectangle, Action>(r, act));
    }

    void Button(Graphics g, Rectangle r, string s, Font f, Color c, Color back, Action act)
    {
        if (back != Color.Empty) using (SolidBrush b = new SolidBrush(back)) g.FillRectangle(b, r);
        Words(g, s, f, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        buttons.Add(new KeyValuePair<Rectangle, Action>(r, act));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        int w = ClientSize.Width, h = ClientSize.Height;
        buttons.Clear(); hints.Clear(); StartPaint();
        g.Clear(Paper);
        if (rows.Count > 0) PaintRows(g);

        TextFormatFlags one = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        using (SolidBrush b = new SolidBrush(Head)) g.FillRectangle(b, 0, 0, w, Top0);
        Covered(new Rectangle(0, 0, w, Top0));
        int after = S(12) + TextRenderer.MeasureText(g, guide.Title, title).Width;
        if (guide.HasSteps)
        {
            Button(g, new Rectangle(0, 0, S(34), Top0), "◀", small, HeadText, Color.Empty, delegate { guide.Move(-1); Build(); });
            Button(g, new Rectangle(S(182), 0, S(34), Top0), "▶", small, HeadText, Color.Empty, delegate { guide.Move(1); Build(); });
            Words(g, guide.Title, title, new Rectangle(S(34), 0, S(148), Top0), HeadText, one | TextFormatFlags.HorizontalCenter);
            after = S(216);
        }
        else Words(g, guide.Title, title, new Rectangle(S(12), 0, w - S(96), Top0), HeadText, one);
        if (changed != null) Button(g, new Rectangle(w - S(34), 0, S(34), Top0), "×", small, HeadText, Color.Empty, delegate { Hide(); });
        else
        {
            Button(g, new Rectangle(w - S(34), 0, S(34), Top0), notes.Folded ? "＋" : "－", text, HeadText, Color.Empty, Fold);
            Button(g, new Rectangle(w - S(80), 0, S(44), Top0), styling && !notes.Folded ? "返回" : "样式", small, HeadText, Color.Empty, delegate { Turn(!styling || notes.Folded, tab); });
            if (guide.Away) Button(g, new Rectangle(S(218), 0, S(76), Top0), "回到当前", small, HeadText, Color.Empty, delegate { guide.Move(0); Build(); });
            else MouseHint(g, small, HeadText, after, w - S(84), Top0);
        }
        Words(g, guide.State, small, new Rectangle(S(12), Top0, w - S(24), S(24)), guide.Late ? Warn : Faint, one);
        if (!notes.Folded)
        {
            string[] tabs = guide.Tabs;
            int tw = w / tabs.Length;
            for (int i = 0; i < tabs.Length && tabs.Length > 1; i++)
            {
                int n = i;
                Button(g, new Rectangle(i * tw, TabsAt, i == tabs.Length - 1 ? w - i * tw : tw, S(30)), tabs[i], text, Ink, i == tab && !styling ? Marked : Color.Empty,
                    delegate { Turn(false, n); notes.Set("tab", "" + n); });
            }
            // The colour of the chosen tab fades with the background.
            if (Style.Now.Apart && tabs.Length > 1 && !styling) { Rectangle under = new Rectangle(tab * tw + S(8), TabsEnd - S(3), tw - S(16), S(2)); Solid(g, delegate(Graphics o) { using (SolidBrush b = new SolidBrush(Ink)) o.FillRectangle(b, under); }); }
            string toggle = BottomText, extra = styling ? null : guide.Extra;
            using (Pen p = new Pen(Line))
            {
                g.DrawLine(p, 0, TabsEnd, w, TabsEnd);
                if (toggle != null) g.DrawLine(p, 0, BodyBottom, w, BodyBottom);
            }
            if (CanSearch)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = Rounded(new Rectangle(S(10), TabsEnd + S(8), w - S(24), S(28)), S(8))) using (Pen p = new Pen(box.Focused ? Ink : Faint)) g.DrawPath(p, path);
                g.SmoothingMode = SmoothingMode.Default;
                Rectangle field = TextField = new Rectangle(S(10), TabsEnd + S(8), w - S(24), S(28));
                if (box.Visible) { if (TextRenderer.MeasureText(box.Text, text, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width < box.Width) Words(g, box.Text, text, box.Bounds, Ink, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding); }
                else Words(g, guide.SearchHint(tab), text, new Rectangle(S(16), field.Y, field.Width - S(12), field.Height), Faint, one);
                buttons.Add(new KeyValuePair<Rectangle, Action>(field, delegate { StartTyping(); Invalidate(); }));
                if (box.Text != "") Button(g, new Rectangle(w - S(38), TabsEnd + S(8), S(24), S(28)), "×", text, Faint, Color.Empty, delegate { box.Text = ""; });
            }
            int half = extra == null ? w : w / 2;
            if (toggle != null) Button(g, new Rectangle(0, BodyBottom + 1, half, h - BodyBottom - 1), toggle, small, Ink, Color.Empty, delegate { if (changed != null) { Hide(); return; } if (styling) Turn(false, tab); else { notes.All = !notes.All; notes.Save(); Build(); } });
            if (toggle != null && extra != null) Button(g, new Rectangle(half, BodyBottom + 1, w - half, h - BodyBottom - 1), extra, small, guide.ExtraOn ? Warn : Ink, Color.Empty, delegate { guide.DoExtra(); Invalidate(); });
        }
        PaintTarget(g, buttons); PaintHint(g);
        using (Pen p = new Pen(Head)) g.DrawRectangle(p, 0, 0, w - 1, h - 1);
        EndPaint();
    }

    void PaintRows(Graphics g)
    {
        int w = ClientSize.Width, view = BodyBottom - BodyTop, up; Row pinned = Pinned(out up);
        covered = pinned == null ? 0 : pinned.Height + up;
        foreach (Row r in rows)
        {
            int y = BodyTop + r.Y - scroll;
            if (y + r.Height < TabsEnd || y > BodyBottom) continue;
            if (r.Choices != null) { PlaceChoices(r, g, y); continue; }
            Row row = r;
            int left = TextLeft(r);
            if (r.Heading) { PaintHeading(g, r, y); continue; }
            Words(g, r.Text, text, new Rectangle(left, y + S(4), TextWidth(r), r.TextHeight), r.Done && (r.Auto || r.Key != "") ? Faint : Ink, Wrap);
            if (r.Right != "") PaintRight(g, r, y, r.Late && r.Note == "" ? Warn : r.RightClick != null ? Ink : Faint);
            if (r.Note != "") Words(g, r.Note, small, new Rectangle(left, y + r.TextHeight + S(5), NoteWidth(r), r.Height), r.Late ? Warn : Faint, Wrap);
            if (r.Icon != null)
            {
                Solid(g, delegate(Graphics o)
                {
                    o.InterpolationMode = InterpolationMode.HighQualityBicubic; o.PixelOffsetMode = PixelOffsetMode.Half;
                    o.DrawImage(row.Icon, new Rectangle(S(12), y + S(3), S(26), S(26))); o.PixelOffsetMode = PixelOffsetMode.Default;
                });
                ShadowToo();
            }
            if (r.Swatch.A != 0)
            {
                Rectangle at = new Rectangle(w - S(54), y + S(5), S(38), S(16));
                Solid(g, delegate(Graphics o) { using (SolidBrush b = new SolidBrush(row.Swatch)) o.FillRectangle(b, at); });
                using (Pen p = new Pen(Faint)) g.DrawRectangle(p, at);
            }
            Rectangle all = new Rectangle(0, y, w - S(10), r.Height);
            if (r.Click != null) AddButton(all, delegate { row.Click(); Build(); });
            if (r.RightClick != null)
            {
                all.Width = w - RightWidth(r) + S(8);
                AddButton(new Rectangle(all.Right, y, w - S(10) - all.Right, r.Height), delegate { row.RightClick(); });
            }
            if (!HasTick(r)) continue;
            Solid(g, delegate(Graphics o) { PaintTick(o, new Rectangle(S(13), y + S(7), S(14), S(14)), row); });
            if (!r.Auto && r.Key != "") AddButton(all, delegate { notes.Toggle(row.Key); Build(); });
        }
        if (pinned != null)
        {
            using (SolidBrush b = new SolidBrush(Paper)) g.FillRectangle(b, 0, BodyTop, w, covered);
            Covered(new Rectangle(0, BodyTop, w, covered));
            PaintHeading(g, pinned, BodyTop + up);
        }
        using (SolidBrush b = new SolidBrush(Paper)) { g.FillRectangle(b, 0, Top0, w, BodyTop - Top0); g.FillRectangle(b, 0, BodyBottom, w, ClientSize.Height - BodyBottom); }
        Covered(new Rectangle(0, Top0, w, BodyTop - Top0)); Covered(new Rectangle(0, BodyBottom, w, ClientSize.Height - BodyBottom));
        if (contentHeight > view)
            using (SolidBrush b = new SolidBrush(Color.FromArgb(barDrag ? 200 : 110, Faint))) g.FillRectangle(b, w - S(8), BodyTop + BarAt(view), S(5), BarSize(view));
        if (contentHeight > view) { Rectangle bar = new Rectangle(w - S(8), BodyTop + BarAt(view), S(5), BarSize(view)); if (Style.Now.Apart) Solid(g, delegate(Graphics o) { using (SolidBrush b = new SolidBrush(Faint)) o.FillRectangle(b, bar); }); }
    }
    int BarSize(int view) { return Math.Max(S(24), (int)((long)view * view / contentHeight)); }
    int BarAt(int view) { return (int)((long)(view - BarSize(view)) * scroll / Math.Max(1, contentHeight - view)); }

    void PaintHeading(Graphics g, Row r, int y)
    {
        int w = ClientSize.Width;
        Words(g, r.Text, bold, new Rectangle(TextLeft(r), y + S(4), w, r.TextHeight + S(4)), Ink, TextFormatFlags.NoPrefix);
        PaintRight(g, r, y, Faint);
        using (Pen p = new Pen(Line)) g.DrawLine(p, S(12), y + r.TextHeight + S(2), w - S(14), y + r.TextHeight + S(2));
        if (r.Note != "") Words(g, r.Note, small, new Rectangle(TextLeft(r), y + r.TextHeight + S(5), NoteWidth(r), r.Height), Faint, Wrap);
    }
    void PaintRight(Graphics g, Row r, int y, Color c) { Words(g, r.Right, small, new Rectangle(0, y + S(5), ClientSize.Width - S(16), S(20)), c, TextFormatFlags.Right | TextFormatFlags.NoPrefix); }

    // Automatic ticks are grey and cannot be changed.
    void PaintTick(Graphics g, Rectangle b, Row r)
    {
        using (Pen p = new Pen(r.Auto ? Line : Faint, Math.Max(1, S(1)))) g.DrawRectangle(p, b);
        if (!r.Done) return;
        using (Pen p = new Pen(r.Auto ? Faint : Ink, S(2)))
            g.DrawLines(p, new[] { new Point(b.X + b.Width / 5, b.Y + b.Height / 2), new Point(b.X + b.Width * 2 / 5, b.Y + b.Height * 3 / 4), new Point(b.X + b.Width * 4 / 5, b.Y + b.Height / 4) });
    }

    // The bar stays under the mouse where it was taken; a click beside it brings it there.
    int barGrab;
    void DragBar(int y) { int view = BodyBottom - BodyTop; ScrollTo((int)((long)(y - barGrab - BodyTop) * (contentHeight - view) / Math.Max(1, view - BarSize(view)))); }
    void TakeBar(int y)
    {
        int view = BodyBottom - BodyTop, at = BodyTop + BarAt(view), size = BarSize(view);
        barGrab = y >= at && y < at + size ? y - at : size / 2; barDrag = true; DragBar(y);
    }

    protected override void OnMouseWheel(MouseEventArgs e) { ScrollTo(scroll - e.Delta * S(90) / 120); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (changed == null && TakeEdge(e.Location, S(5), !notes.Folded)) { if (e.Clicks == 2) { LeaveEdge(); notes.Wide = Notes.Width; notes.Tall = Notes.Height; notes.Save(); } return; }
        if (e.X > ClientSize.Width - S(14) && e.Y > BodyTop && e.Y < BodyBottom && contentHeight > BodyBottom - BodyTop) { TakeBar(e.Y); return; }
        for (int i = buttons.Count - 1; i >= 0; i--) if (buttons[i].Key.Contains(e.Location)) { buttons[i].Value(); return; }
        if (e.Y >= S(62)) return;
        if (e.Clicks == 2 && changed == null) { Fold(); return; }
        moving = true; grab = e.Location;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Sizing)
        {
            Rectangle r = DragEdge(e.Location, new Size(S(280), notes.Folded ? Height : S(220)));
            if (r != Bounds) { Bounds = r; Build(); Update(); }
            return;
        }
        if (!barDrag && !moving) { ShowTarget(e.Location, S(5), changed == null, !notes.Folded, buttons); FindHint(e.Location); }
        if (barDrag) DragBar(e.Y);
        if (moving) Location = new Point(Left + e.X - grab.X, Top + e.Y - grab.Y);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (barDrag) { barDrag = false; Invalidate(); }
        if (Sizing) { LeaveEdge(); notes.Wide = (int)Math.Round(Width / scale); if (!notes.Folded) notes.Tall = (int)Math.Round(Height / scale); }
        else if (!moving) return;
        moving = false; notes.X = Left - gameAt.X; notes.Y = Top - gameAt.Y; notes.Save();
    }
    protected override void OnFormClosed(FormClosedEventArgs e) { timer.Stop(); guide.Close(); base.OnFormClosed(e); }
}
