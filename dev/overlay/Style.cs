// Colours, font and size of the window. One file for all guide mods, so a change applies to every game.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

class Style
{
    public const string Custom = "自定义";
    public static readonly string[] Parts = { "背景", "文字", "次要文字", "线条", "标题栏", "标题栏文字", "选中", "提醒" };
    public static readonly string[] Themes = { "羊皮纸", "素白", "夜间", "墨绿", "樱花", "海蓝" };
    static readonly string[] Colours =
    {
        "FAF5E8 463424 7C6952 DED0B4 685036 FAF5E8 D6E6F4 B04A20",
        "FFFFFF 222222 6E6E6E DADADA 3C4650 FFFFFF DCE9F7 B03A1E",
        "23252B E6E3DC A09C94 41444D 15171B E6E3DC 3A4A60 F0905A",
        "EEF3EA 24382B 566B5A C6D5C3 2F5540 F2F7EF CFE3CE A8481E",
        "FFF6F7 4A2C36 865F6C EFD2D9 A3566C FFF6F7 F9DCE4 A83A1E",
        "F2F7FB 1F3345 52697D C9DAE7 27506F F2F7FB CDE3F4 A8481E"
    };
    public static readonly string[] Fonts = { "Noto Serif SC", "Noto Sans SC", "STKaiti", "DengXian", "Microsoft YaHei UI" };
    public static readonly string[] FontNames = { "思源宋体", "思源黑体", "华文楷体", "等线", "微软雅黑" };

    public static Style Now = new Style(null, Fonts[0]);

    readonly string file;
    public string Theme = Themes[0], Font;
    public int Size = 100, Opacity = 100;   // percent
    public bool Text = true, Shadow = true; // the text stays solid when the background is transparent, and has a shadow then
    public bool Apart { get { return Text && Opacity < 100; } }
    public const int Least = 60;            // text that fades along could not be read below this
    public double Shown { get { return (Text ? Opacity : Math.Max(Least, Opacity)) / 100.0; } }
    Color[] colours = Parse(Colours[0]);

    public Color Paper { get { return colours[0]; } }
    public Color Ink { get { return colours[1]; } }
    public Color Faint { get { return Apart ? Color.FromArgb((colours[1].R + colours[2].R) / 2, (colours[1].G + colours[2].G) / 2, (colours[1].B + colours[2].B) / 2) : colours[2]; } }   // easier to read on the game
    public Color Line { get { return colours[3]; } }
    public Color Head { get { return colours[4]; } }
    public Color HeadText { get { return colours[5]; } }
    public Color Marked { get { return colours[6]; } }
    public Color Warn { get { return colours[7]; } }
    public Color this[int part] { get { return colours[part]; } }

    public Style(string file, string font)
    {
        this.file = file; Font = font;
        if (file == null || !File.Exists(file)) return;
        foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
        {
            int at = line.IndexOf('='); if (at < 0) continue;
            string key = line.Substring(0, at), value = line.Substring(at + 1); int n;
            if (key == "theme") Choose(value);
            else if (key == "font" && value != "") Font = value;
            else if (key == "size" && int.TryParse(value, out n)) Size = Math.Max(70, Math.Min(200, n));
            else if (key == "opacity" && int.TryParse(value, out n)) Opacity = Math.Max(5, Math.Min(100, n));
            else if (key == "text") Text = value != "0";
            else if (key == "shadow") Shadow = value != "0";
            else if (key == "colours" && Theme == Custom) { Color[] c = Parse(value); if (c != null) colours = c; }
        }
    }

    // One colour of a theme; the present one for the user's own.
    public static Color Of(string theme, int part) { int at = Array.IndexOf(Themes, theme); return at < 0 ? Now[part] : Parse(Colours[at])[part]; }

    // Eight colours as RRGGBB; null when something is wrong.
    static Color[] Parse(string text)
    {
        string[] p = text.Split(' '); Color[] c = new Color[Parts.Length]; int v;
        if (p.Length != c.Length) return null;
        for (int i = 0; i < c.Length; i++) { if (!int.TryParse(p[i], NumberStyles.HexNumber, null, out v)) return null; c[i] = Color.FromArgb(255, v >> 16 & 255, v >> 8 & 255, v & 255); }
        return c;
    }

    public void Choose(string theme)
    {
        int at = Array.IndexOf(Themes, theme);
        if (at >= 0) { Theme = theme; colours = Parse(Colours[at]); } else if (theme == Custom) Theme = Custom;
    }
    public void Change(int part, Color c) { Theme = Custom; colours = (Color[])colours.Clone(); colours[part] = Color.FromArgb(255, c); }

    public void Save()
    {
        if (file == null) return;
        string[] c = Array.ConvertAll(colours, delegate(Color x) { return (x.ToArgb() & 0xffffff).ToString("X6"); });
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllLines(file, new[] { "theme=" + Theme, "font=" + Font, "size=" + Size, "opacity=" + Opacity, "text=" + (Text ? 1 : 0), "shadow=" + (Shadow ? 1 : 0), "colours=" + string.Join(" ", c) }, Encoding.UTF8);
    }
}
