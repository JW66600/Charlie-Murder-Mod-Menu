// Charlie Murder Mod Menu v4 - monochrome animated overlay (mouse + keyboard),
// logo, favorites, hideable items/pages, hotkeys.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Audio;

class MenuItem
{
    public string Label, Key, PageTitle;
    public Func<bool> IsOn;
    public Action Do;
    public Func<string> Value;
    public Func<float> Get;
    public Action<float> Set;
    public float Min, Max, Step;
    public Func<float, string> Fmt;
    public bool Header;
    public Action<float, float, float, float> Icon;
    public bool HostOnly;      // online: only the host's game runs this (enemies, levels, world rules)   // draws the item's picture: centre x, centre y, box size, alpha
    public float hoverA, onA, flashA;
    public bool IsSlider { get { return Get != null; } }

    public static MenuItem Act(string l, Action d) { MenuItem m = new MenuItem(); m.Label = l; m.Do = d; return m; }
    public static MenuItem Tog(string l, Func<bool> on, Action d) { MenuItem m = new MenuItem(); m.Label = l; m.IsOn = on; m.Do = d; return m; }
    public static MenuItem Val(string l, Func<string> v, Action d) { MenuItem m = new MenuItem(); m.Label = l; m.Value = v; m.Do = d; return m; }
    public static MenuItem Sld(string l, Func<float> g, Action<float> s, float min, float max, float step, Func<float, string> fmt)
    { MenuItem m = new MenuItem(); m.Label = l; m.Get = g; m.Set = s; m.Min = min; m.Max = max; m.Step = step; m.Fmt = fmt; return m; }
    public static MenuItem Hdr(string l) { MenuItem m = new MenuItem(); m.Label = l; m.Header = true; return m; }
}

class Page
{
    public string Title, Note;
    public bool Searchable, Dynamic;
    public Func<List<MenuItem>> Build;
    public List<MenuItem> Items;
    public List<MenuItem> View = new List<MenuItem>();
    public string Search = "";
    public int Sel;
    public float Scroll, ScrollTarget;
    public string Error;
    public bool Rebuild;
}

class Toast { public string Text; public float Age; public float Life = 2.6f; public bool Good = true; }

struct RectF
{
    public float X, Y, W, H;
    public RectF(float x, float y, float w, float h) { X = x; Y = y; W = w; H = h; }
    public bool Contains(Vector2 p) { return p.X >= X && p.X < X + W && p.Y >= Y && p.Y < Y + H; }
    public float Right { get { return X + W; } }
    public float Bottom { get { return Y + H; } }
}

partial class ModMenu : DrawableGameComponent
{
    // ---------- state ----------
    SpriteBatch sb;
    Texture2D white, circle, shadow, logo, arrow;
    float cursorPress;
    // custom cursor settings
    bool sCursor = true, sCursorGame = true, sCursorBadge = true, sCursorHide = true;
    float sCursorSize = 1f, gameCurA, lastMouseMove = -99; Vector2 lastMousePos;
    SpriteFont font;
    HashSet<char> fontChars;
    KeyboardState prevKs;
    MouseState prevMs;
    bool open;
    float openT, time;
    int page = 1;
    float tabHL = -1, selHL = -1;
    List<Page> pages = new List<Page>();
    List<Toast> toasts = new List<Toast>();
    float hintTime = 30f;
    double repeatTimer; Keys repeatKey = Keys.None;
    bool draggingSlider, draggingScroll;
    MenuItem dragItem;
    Vector2 mouse; bool mouseMoved;
    bool prevMouseVisible;

    // context menu / hotkey binding
    MenuItem ctxItem; Vector2 ctxPos; float ctxT; int ctxKeySel;
    MenuItem bindItem; float bindT; Action<Keys> bindSetter; bool bindAllowOff;

    MenuItem KeyRow(string label, Func<Keys> get, Action<Keys> set, bool allowOff)
    {
        MenuItem it = null;
        it = MenuItem.Val(label, () => KeyName(get()), () => { bindItem = it; bindSetter = set; bindAllowOff = allowOff; bindT = 0; });
        return it;
    }

    // settings (persisted)
    bool sGameIcon = false; float iconRetry = 0; int iconTries = 0; bool iconDone;
    bool sFreeze = false, sBadge = true, sToInv = true, sShowHidden = false, sIntro = true, sIntroSound = true;
    // launch intro
    float introT = -1; bool introStarted, introSkip;
    SoundEffect introSfx; SoundEffectInstance introInst;
    int sShade = 0; Keys menuKey = Keys.F1;
    float sScale = 1f;
    HashSet<string> hidden = new HashSet<string>();
    HashSet<string> hiddenPages = new HashSet<string>();
    List<string> favorites = new List<string>();
    Dictionary<Keys, string> hotkeys = new Dictionary<Keys, string>();

    static readonly string[] ShadeNames = { "White", "Silver", "Grey" };
    static readonly Color[] Shades = { new Color(245, 245, 245), new Color(200, 200, 200), new Color(150, 150, 150) };
    static readonly Keys[] MenuKeys = { Keys.F1, Keys.Insert, Keys.Home, Keys.F10, Keys.OemTilde };
    static readonly string[] MenuKeyNames = { "F1", "Insert", "Home", "F10", "~" };
    static readonly Keys[] BindableKeys = { Keys.F2, Keys.F3, Keys.F4, Keys.F5, Keys.F6, Keys.F7, Keys.F8, Keys.F9, Keys.F10, Keys.F11, Keys.F12,
        Keys.NumPad0, Keys.NumPad1, Keys.NumPad2, Keys.NumPad3, Keys.NumPad4, Keys.NumPad5, Keys.NumPad6, Keys.NumPad7, Keys.NumPad8, Keys.NumPad9,
        Keys.Insert, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown, Keys.Delete, Keys.Multiply, Keys.Divide, Keys.Add, Keys.Subtract };
    Color Accent { get { return Shades[sShade]; } }
    Keys MenuKey { get { return menuKey; } }

    // cheats
    bool tGod, tMagic, tOneHit, tWeapons, tSlowmo, tNoCooldown, tTeamup, tMoney, tHideHud, tFreezeEnemies, tSkillPts;
    float speedMul = 1f, sizeMul = 1f;
    float[] baseRun = new float[4], lastRun = new float[4];
    float[] baseSize = new float[4], lastSize = new float[4];
    Dictionary<object, Vector3> frozenLoc = new Dictionary<object, Vector3>();
    const float GOD_HP = 1000000f;

    Keys[] savedKb; int[] savedM; Buttons[] savedGp;
    volatile bool evL, evR;
    float clickCool;

    static readonly Color TextHi = new Color(240, 240, 240);
    static readonly Color TextMid = new Color(160, 160, 160);
    static readonly Color TextLo = new Color(105, 105, 105);
    static readonly Color PanelBg = new Color(16, 16, 16);
    static readonly Color SideBg = new Color(9, 9, 9);
    static readonly Color Ink = new Color(16, 16, 16);
    static readonly Color Track = new Color(60, 60, 60);
    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    string SettingsPath { get { return Path.Combine(Path.GetDirectoryName(Launcher.LogPath), "modmenu.ini"); } }

    public ModMenu(Game g, Assembly asm) : base(g)
    {
        R.Asm = asm;
        Current = this;
        DrawOrder = 100000;
        UpdateOrder = 100000;
        LoadSettings();
        BuildPages();
        g.Exiting += (s, e) => { try { BlockGameInput(false); } catch { } };
        // catch every click, even ones too quick to show up in a single frame
        try { Mouse.ClickedEXT += b => { if (b == 0) evL = true; else if (b == 2) evR = true; }; } catch { }
    }

    // ---------- settings ----------
    static string Esc(string s) { return s.Replace("\\", "\\\\").Replace(";", "\\s").Replace("\n", " "); }
    static string Unesc(string s) { return s.Replace("\\s", ";").Replace("\\\\", "\\"); }
    static List<string> SplitList(string v)
    {
        List<string> l = new List<string>();
        foreach (string x in v.Split(';')) if (x.Length > 0) l.Add(Unesc(x));
        return l;
    }
    static string JoinList(IEnumerable<string> l)
    {
        StringBuilder b = new StringBuilder();
        foreach (string x in l) { if (b.Length > 0) b.Append(';'); b.Append(Esc(x)); }
        return b.ToString();
    }

    void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            foreach (string line in File.ReadAllLines(SettingsPath))
            {
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                int n; float f;
                if (LoadExtra(k, v)) continue;
                if (k == "pause") sFreeze = v == "1";
                else if (k == "gameicon") sGameIcon = v == "1";
                else if (k == "badge") sBadge = v == "1";
                else if (k == "toinv") sToInv = v == "1";
                else if (k == "showhidden") sShowHidden = v == "1";
                else if (k == "intro") sIntro = v == "1";
                else if (k == "introsound") sIntroSound = v == "1";
                else if (k == "cursor") sCursor = v == "1";
                else if (k == "cursorgame") sCursorGame = v == "1";
                else if (k == "cursorbadge") sCursorBadge = v == "1";
                else if (k == "itempics") sItemPics = v == "1";
                else if (k == "cursorhide") sCursorHide = v == "1";
                else if (k == "cursorsize" && float.TryParse(v, System.Globalization.NumberStyles.Float, Inv, out f)) sCursorSize = MathHelper.Clamp(f, 0.6f, 1.8f);
                else if ((k == "shade" || k == "accent") && int.TryParse(v, out n) && n >= 0 && n < Shades.Length) sShade = n;
                else if (k == "menukey" && int.TryParse(v, out n) && n >= 0 && n < MenuKeys.Length) menuKey = MenuKeys[n];
                else if (k == "k_menu" && int.TryParse(v, out n) && n > 0) menuKey = (Keys)n;
                else if (k == "scale" && float.TryParse(v, System.Globalization.NumberStyles.Float, Inv, out f)) sScale = MathHelper.Clamp(f, 0.75f, 1.35f);
                else if (k == "hidden") hidden = new HashSet<string>(SplitList(v));
                else if (k == "hiddenpages") hiddenPages = new HashSet<string>(SplitList(v));
                else if (k == "favorites") favorites = SplitList(v);
                else if (k == "hotkeys")
                    foreach (string hk in SplitList(v))
                    {
                        int c = hk.IndexOf(':');
                        Keys key;
                        if (c > 0 && Enum.TryParse(hk.Substring(0, c), out key)) hotkeys[key] = hk.Substring(c + 1);
                    }
            }
        }
        catch (Exception e) { Launcher.Log("settings load: " + e.Message); }
    }

    void SaveSettings()
    {
        try
        {
            List<string> hk = new List<string>();
            foreach (KeyValuePair<Keys, string> kv in hotkeys) hk.Add(kv.Key + ":" + kv.Value);
            StringBuilder b = new StringBuilder();
            b.Append("pause=" + (sFreeze ? 1 : 0) + "\n");
            b.Append("gameicon=" + (sGameIcon ? 1 : 0) + "\n");
            b.Append("badge=" + (sBadge ? 1 : 0) + "\n");
            b.Append("toinv=" + (sToInv ? 1 : 0) + "\n");
            b.Append("showhidden=" + (sShowHidden ? 1 : 0) + "\n");
            b.Append("intro=" + (sIntro ? 1 : 0) + "\n");
            b.Append("introsound=" + (sIntroSound ? 1 : 0) + "\n");
            b.Append("cursor=" + (sCursor ? 1 : 0) + "\n");
            b.Append("cursorgame=" + (sCursorGame ? 1 : 0) + "\n");
            b.Append("cursorbadge=" + (sCursorBadge ? 1 : 0) + "\n");
            b.Append("itempics=" + (sItemPics ? 1 : 0) + "\n");
            b.Append("cursorhide=" + (sCursorHide ? 1 : 0) + "\n");
            b.Append("cursorsize=" + sCursorSize.ToString(Inv) + "\n");
            b.Append("shade=" + sShade + "\n");
            b.Append("k_menu=" + (int)menuKey + "\n");
            b.Append("scale=" + sScale.ToString(Inv) + "\n");
            b.Append("hidden=" + JoinList(hidden) + "\n");
            b.Append("hiddenpages=" + JoinList(hiddenPages) + "\n");
            b.Append("favorites=" + JoinList(favorites) + "\n");
            b.Append("hotkeys=" + JoinList(hk) + "\n");
            SaveExtra(b);
            File.WriteAllText(SettingsPath, b.ToString());
        }
        catch (Exception e) { Launcher.Log("settings save: " + e.Message); }
    }

    // ---------- content ----------
    protected override void LoadContent()
    {
        sb = new SpriteBatch(GraphicsDevice);
        white = new Texture2D(GraphicsDevice, 1, 1);
        white.SetData(new[] { Color.White });
        circle = MakeCircle(128);
        shadow = MakeShadow(128);
        arrow = MakeArrow();
        try { logo = LoadLogo(Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ModMenu"), "logo.png")); }
        catch (Exception e) { Launcher.Log("logo: " + e.Message); }
        try { pfp = LoadAvatar(Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ModMenu"), "pfp.png")); }
        catch (Exception e) { Launcher.Log("pfp: " + e.Message); }
        try { Game.Window.Title = "Charlie Murder (Mod Menu)"; } catch { }
        Launcher.Log("Mod menu (" + VERSION + ") loaded, logo=" + (logo != null));
    }

    // Turns the black-on-white logo into a white silhouette with alpha, cropped and downscaled.
    Texture2D LoadLogo(string path)
    {
        if (!File.Exists(path)) return null;
        Texture2D src;
        using (FileStream fs = File.OpenRead(path)) src = Texture2D.FromStream(GraphicsDevice, fs);
        int w = src.Width, h = src.Height;
        Color[] d = new Color[w * h];
        src.GetData(d);
        src.Dispose();
        float[] a = new float[w * h];
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int i = 0; i < d.Length; i++)
        {
            Color c = d[i];
            float al = c.A / 255f;
            // FromStream may give premultiplied colors; un-premultiply before judging darkness
            float r = al > 0 ? Math.Min(1f, c.R / 255f / al) : 1, gg = al > 0 ? Math.Min(1f, c.G / 255f / al) : 1, bb = al > 0 ? Math.Min(1f, c.B / 255f / al) : 1;
            float lum = (r + gg + bb) / 3f;
            float v = (1f - lum) * al;
            if (al < 0.05f) v = 0;
            a[i] = v;
            if (v > 0.1f) { int x = i % w, y = i / w; if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y; }
        }
        if (maxX < 0) return null;
        int pad = 4;
        minX = Math.Max(0, minX - pad); minY = Math.Max(0, minY - pad); maxX = Math.Min(w - 1, maxX + pad); maxY = Math.Min(h - 1, maxY + pad);
        int cw = maxX - minX + 1, ch = maxY - minY + 1;
        int f = Math.Max(1, ch / 256);
        int ow = cw / f, oh = ch / f;
        Color[] o = new Color[ow * oh];
        for (int y = 0; y < oh; y++)
            for (int x = 0; x < ow; x++)
            {
                float s = 0;
                for (int yy = 0; yy < f; yy++)
                    for (int xx = 0; xx < f; xx++)
                        s += a[(minY + y * f + yy) * w + (minX + x * f + xx)];
                byte b = (byte)(MathHelper.Clamp(s / (f * f), 0, 1) * 255);
                o[y * ow + x] = new Color(b, b, b, b);
            }
        Texture2D t = new Texture2D(GraphicsDevice, ow, oh);
        t.SetData(o);
        return t;
    }


    // Arrow pointer: white fill with a black outline, anti-aliased (drawn at 2x for sharpness).
    Texture2D MakeArrow()
    {
        const int S = 2, W = 24 * S, H = 32 * S;
        Vector2[] poly = { new Vector2(2, 2), new Vector2(2, 24), new Vector2(7.5f, 19), new Vector2(11.5f, 27.5f), new Vector2(15, 26), new Vector2(11, 17.5f), new Vector2(18.5f, 17.5f) };
        for (int i = 0; i < poly.Length; i++) poly[i] *= S;
        float[] m = new float[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int hit = 0;
                for (int sy = 0; sy < 4; sy++)
                    for (int sx = 0; sx < 4; sx++)
                        if (Inside(poly, x + (sx + 0.5f) / 4f, y + (sy + 0.5f) / 4f)) hit++;
                m[y * W + x] = hit / 16f;
            }
        Color[] d = new Color[W * H];
        int r = 2 * S / 2 + 1;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float o = 0;
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= W || yy >= H || dx * dx + dy * dy > r * r) continue;
                        o = Math.Max(o, m[yy * W + xx]);
                    }
                float f = m[y * W + x];
                float a = Math.Max(f, o);
                byte c = (byte)(f * 255), al = (byte)(a * 255);
                d[y * W + x] = new Color(c, c, c, al);
            }
        Texture2D t = new Texture2D(GraphicsDevice, W, H); t.SetData(d); return t;
    }

    static bool Inside(Vector2[] p, float x, float y)
    {
        bool c = false;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            if (((p[i].Y > y) != (p[j].Y > y)) && (x < (p[j].X - p[i].X) * (y - p[i].Y) / (p[j].Y - p[i].Y) + p[i].X)) c = !c;
        return c;
    }

    // Custom cursor: arrow + a small logo badge that follows it.
    void DrawCursor(float a)
    {
        if (arrow == null) return;
        MouseState ms = Mouse.GetState();
        Vector2 at = new Vector2(ms.X, ms.Y);
#if TESTBUILD
        if (Environment.GetEnvironmentVariable("CM_MENU") != null) at = new Vector2(GraphicsDevice.Viewport.Width * 0.62f, GraphicsDevice.Viewport.Height * 0.45f);
#endif
        bool down = ms.LeftButton == ButtonState.Pressed || ms.RightButton == ButtonState.Pressed;
        cursorPress = Approach(cursorPress, down ? 1 : 0, 25f, 1f / 60f);
        float k = (H1080() * 1.05f * sCursorSize) * (1f - 0.12f * cursorPress);
        float sc = k / 2f;
        sb.Draw(arrow, at + new Vector2(2, 3) * k, null, Color.Black * (0.35f * a), 0, Vector2.Zero, sc, SpriteEffects.None, 0);
        sb.Draw(arrow, at, null, Color.White * a, 0, Vector2.Zero, sc, SpriteEffects.None, 0);
        if (logo != null && sCursorBadge)
        {
            float lh = 22 * k;
            float lw = LogoW(lh);
            Vector2 c = at + new Vector2(22 * k, 26 * k);
            Circle(c.X + lw / 2, c.Y + lh / 2, lh * 0.72f, new Color(14, 14, 14) * (0.9f * a));
            Logo(c.X, c.Y, lh, Accent * a);
        }
    }

    float H1080() { return GraphicsDevice.PresentationParameters.BackBufferHeight / 1080f * sScale; }

    Texture2D MakeCircle(int n)
    {
        Color[] d = new Color[n * n];
        float r = n / 2f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                byte b = (byte)(MathHelper.Clamp(r - (float)Math.Sqrt(dx * dx + dy * dy) + 0.5f, 0, 1) * 255);
                d[y * n + x] = new Color(b, b, b, b);
            }
        Texture2D t = new Texture2D(GraphicsDevice, n, n); t.SetData(d); return t;
    }

    Texture2D MakeShadow(int n)
    {
        Color[] d = new Color[n * n];
        float r = n / 2f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                float a = MathHelper.Clamp(1f - (float)Math.Sqrt(dx * dx + dy * dy) / r, 0, 1);
                a = a * a * (3 - 2 * a);
                byte b = (byte)(a * 255);
                d[y * n + x] = new Color(b, b, b, b);
            }
        Texture2D t = new Texture2D(GraphicsDevice, n, n); t.SetData(d); return t;
    }

    // ---------- toasts ----------
    void Msg(string s) { Msg(s, true); }
    void Msg(string s, bool good)
    {
        Toast t = new Toast(); t.Text = s; t.Good = good;
        toasts.Add(t);
        if (toasts.Count > 4) toasts.RemoveAt(0);
        Launcher.Log("status: " + s);
    }

    // ---------- game access ----------
    object PlayerMgr() { return R.SG("CharlieWin.Game1", "player"); }
    object MainPlayer() { object pm = PlayerMgr(); return pm == null ? null : R.C(pm, "GetMainPlayer"); }
    object CharOf(object player)
    {
        if (player == null) return null;
        object map = R.SG("CharlieWin.Game1", "gamerPlayerMap");
        if (map == null) return null;
        object c = R.C(map, "GetLocalPlayerGamer", player);
        if (c == null || !R.B(c, "exists")) return null;
        return c;
    }
    Array Chars() { return (Array)R.SG("CharlieWin.Game1", "character"); }
    bool InGame() { try { return CharOf(MainPlayer()) != null; } catch { return false; } }
    object Me()
    {
        object c = CharOf(MainPlayer());
        if (c == null) throw new InvalidOperationException("Get into a level first!");
        return c;
    }
    Vector3 MyLoc() { return (Vector3)R.G(Me(), "loc"); }

    void Debug(int category, int index) { DebugP(MainPlayer(), category, index); }

    void DebugP(object p, int category, int index)
    {
        Me();
        if (CharOf(p) == null) throw new InvalidOperationException("That player isn't in the game");
        object dbg = R.SG("CharlieWin.Game1", "debug");
        Array arr = (Array)R.G(dbg, "playerDebug");
        int id = R.I(p, "ID");
        object pd = arr.GetValue(id);
        if (pd == null)
        {
            pd = Activator.CreateInstance(R.T("CharlieWin.debug.PlayerDebug"), BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, new object[] { id, p }, null);
            arr.SetValue(pd, id);
        }
        R.S(pd, "player", p);
        R.S(pd, "category", category);
        ((int[])R.G(pd, "sel"))[category] = index;
        R.C(pd, "Click");
        R.S(pd, "active", false);
    }

    List<string> DebugNames(int category)
    {
        object dbg = R.SG("CharlieWin.Game1", "debug");
        System.Collections.IDictionary cats = (System.Collections.IDictionary)R.G(dbg, "debugOptions");
        System.Collections.IDictionary opts = (System.Collections.IDictionary)R.G(cats[category], "debugOptions");
        List<string> l = new List<string>();
        for (int i = 0; i < opts.Count; i++) l.Add(opts.Contains(i) ? opts[i].ToString() : "?");
        return l;
    }

    void AddCash(float v) { Me(); R.C(MainPlayer(), "AddCash", v); }

    void DropLoot(object item)
    {
        Vector3 loc = MyLoc() + new Vector3(0, 0, 50);
        R.C(R.SG("CharlieWin.Game1", "lootMgr"), "AddLoot", loc, new Vector3(0, 0, 300), item);
    }

    // Puts an item straight into the inventory; returns false if it didn't fit.
    bool GiveToInv(object clothes, object food, int relic)
    {
        object inv = R.G(MainPlayer(), "inv");
        Type lt = R.T("CharlieWin.loot.Loot");
        object loot = Activator.CreateInstance(lt, true);
        MethodInfo init = lt.GetMethod("Init", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        init.Invoke(loot, new object[] { MyLoc(), Vector3.Zero, clothes, food, null, relic });
        MethodInfo add = null;
        foreach (MethodInfo m in inv.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            if (m.Name == "AddLoot" && m.GetParameters().Length == 1) add = m;
        int r = (int)add.Invoke(inv, new object[] { loot });
        return r > -1;
    }

    void Give(object clothes, object food, int relic, string name)
    {
        Me();
        if (sToInv)
        {
            bool ok = false;
            try { ok = GiveToInv(clothes, food, relic); } catch (Exception e) { Launcher.Log("give: " + e); }
            if (ok) { Msg("Added to inventory: " + name); return; }
        }
        DropLoot(clothes ?? (food ?? (object)relic));
        Msg((sToInv ? "Inventory full - dropped " : "Dropped ") + name);
    }

    string RelicName(object desc, int i)
    {
        if (desc != null)
            foreach (FieldInfo f in desc.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                object v = f.GetValue(desc);
                if (v is string && ((string)v).Length > 0) return (string)v;
                if (v is StringBuilder && v.ToString().Length > 0) return v.ToString();
                if (v is StringBuilder[] && ((StringBuilder[])v).Length > 0 && ((StringBuilder[])v)[0] != null) return ((StringBuilder[])v)[0].ToString();
                if (v is string[] && ((string[])v).Length > 0) return ((string[])v)[0];
            }
        return "Relic #" + (i + 1);
    }

    // Only the first TOTAL_RELICS (55) slots are real relics; the rest are empty and crash the inventory screen.
    int RelicCount()
    {
        int n = 55;
        try
        {
            FieldInfo f = R.T("CharlieWin.loot.RelicMgr").GetField("TOTAL_RELICS", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (f != null) n = Convert.ToInt32(f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null));
        }
        catch { }
        try { n = Math.Min(n, ((Array)R.SG("CharlieWin.loot.RelicMgr", "relicDesc")).Length); } catch { }
        return n;
    }

    void GiveAllRelics()
    {
        Me();
        int n = RelicCount(), inInv = 0, dropped = 0;
        for (int i = 0; i < n; i++)
        {
            bool ok = false;
            try { ok = GiveToInv(null, null, i); } catch (Exception e) { if (i == 0) Launcher.Log("relic inv: " + e); }
            if (ok) inInv++;
            else if (dropped < 40) { DropLoot(i); dropped++; }
        }
        Msg("Relics: " + inInv + " in inventory" + (dropped > 0 ? ", " + dropped + " dropped" : ""));
    }

    object CopyClothes(object src)
    {
        try { object c = Activator.CreateInstance(src.GetType(), true); R.C(c, "CopyFrom", src); return c; }
        catch { return src; }
    }

    void SpawnWeapon(string name)
    {
        object me = Me();
        int idx = (int)R.C(R.SG("CharlieWin.Game1", "weapons"), "GetWeapon", name);
        if (idx < 0) { Msg("Unknown weapon", false); return; }
        object pMan = R.SG("CharlieWin.Game1", "pMan");
        Vector3 loc = (Vector3)R.G(me, "loc") + new Vector3(0, 0, 50);
        int pidx = (int)R.C(pMan, "AddParticle", 5, loc, Vector3.Zero, 0f, 0f, idx, -1);
        if (pidx > -1) R.S(((Array)R.G(pMan, "particle")).GetValue(pidx), "hp", -1);
        Msg("Spawned " + name);
    }

    void LevelUp(int times)
    {
        for (int i = 0; i < times; i++) Debug(0, 10);
        Msg(times == 1 ? "Level up!" : "Leveled up x" + times);
    }

    void UnlockAllSkills()
    {
        Me();
        bool[] u = (bool[])R.G(R.G(MainPlayer(), "levUp"), "unlock");
        for (int i = 0; i < u.Length; i++) u[i] = true;
        Msg("All " + u.Length + " skills unlocked");
    }

    void AddSkillPoints(int n)
    {
        Me();
        object lu = R.G(MainPlayer(), "levUp");
        R.S(lu, "skillPoints", R.I(lu, "skillPoints") + n);
        Msg("+" + n + " skill points (spend them on the level-up screen)");
    }

    void UnlockBand()
    {
        Me();
        bool[] b = (bool[])R.G(MainPlayer(), "unlockedBand");
        for (int i = 0; i < b.Length; i++) b[i] = true;
        Msg("All band members unlocked");
    }

    string PlaythroughName()
    {
        try
        {
            int p = (int)R.SG("CharlieWin.GameStateManager", "playthrough");
            return p == 0 ? "Normal" : (p == 1 ? "Chaos" : "Total Anarchy");
        }
        catch { return "?"; }
    }

    static string X(float v, string f) { return v.ToString(f, Inv); }

    // ---------- window / taskbar icon ----------
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, int n);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr h);
    delegate bool EnumProc(IntPtr h, IntPtr l);

    bool ApplyWindowIcon()
    {
        try
        {
            string file = sGameIcon ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CharlieMurder.exe") : Assembly.GetEntryAssembly().Location;
            IntPtr[] big = new IntPtr[1], small = new IntPtr[1];
            if (ExtractIconEx(file, 0, big, small, 1) <= 0) return false;
            int me = System.Diagnostics.Process.GetCurrentProcess().Id;
            bool any = false;
            EnumWindows((h, l) =>
            {
                int pid; GetWindowThreadProcessId(h, out pid);
                if (pid == me && IsWindowVisible(h))
                {
                    SendMessage(h, 0x80, (IntPtr)1, big[0]);    // WM_SETICON, ICON_BIG (taskbar)
                    SendMessage(h, 0x80, (IntPtr)0, small[0]);  // ICON_SMALL (title bar)
                    any = true;
                }
                return true;
            }, IntPtr.Zero);
            return any;
        }
        catch (Exception e) { LogOnce("icon: " + e.Message); return false; }
    }

    // ---------- credits ----------
    const string CREDIT_DISCORD = "killallwhores";
    const string CREDIT_STEAM = "https://steamcommunity.com/id/hqjw/";
    const string CREDIT_SOUNDCLOUD = "https://soundcloud.com/qtjw";
    const string CREDIT_SC_SHORT = "soundcloud.com/qtjw";

    void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(url); Msg("Opened in your browser"); }
        catch (Exception e) { Msg("Couldn't open the browser", false); Launcher.Log("url: " + e.Message); }
    }

    void CopyText(string text, string what)
    {
        try
        {
            Type sdl = typeof(Game).Assembly.GetType("SDL2.SDL");
            sdl.GetMethod("SDL_SetClipboardText", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { text });
            Msg(what + " copied: " + text);
        }
        catch (Exception e) { Msg(what + ": " + text); Launcher.Log("clipboard: " + e.Message); }
    }

    // ---------- pages ----------
    Page AddPage(string title, string note, bool search, Func<List<MenuItem>> build)
    {
        Page p = new Page { Title = title, Note = note, Searchable = search, Build = build };
        pages.Add(p);
        return p;
    }

    void BuildPages()
    {
        Page fav = AddPage("Favorites", "Right-click anything and pick 'Add to favorites'.", true, () =>
        {
            List<MenuItem> l = new List<MenuItem>();
            foreach (string k in favorites) { MenuItem it = FindItem(k); if (it != null) l.Add(it); }
            return l;
        });
        fav.Dynamic = true;

        AddPage("Cheats", "Flip a switch - it stays on until you turn it off.", true, () => new List<MenuItem> {
            MenuItem.Hdr("Survival"),
            MenuItem.Tog("God mode", () => tGod, () => tGod = !tGod),
            MenuItem.Tog("Infinite magic", () => tMagic, () => tMagic = !tMagic),
            MenuItem.Tog("No magic cooldown", () => tNoCooldown, () => tNoCooldown = !tNoCooldown),
            MenuItem.Tog("Team-up always ready", () => tTeamup, () => tTeamup = !tTeamup),
            MenuItem.Hdr("Combat"),
            MenuItem.Tog("One-hit kills", () => tOneHit, () => tOneHit = !tOneHit),
            MenuItem.Tog("Freeze enemies in place", () => tFreezeEnemies, () => { tFreezeEnemies = !tFreezeEnemies; frozenLoc.Clear(); }),
            MenuItem.Tog("Unbreakable weapons + infinite ammo", () => tWeapons, () => tWeapons = !tWeapons),
            MenuItem.Sld("Your damage", () => dmgMul, v => dmgMul = v, 1f, 10f, 0.5f, v => v <= 1.001f ? "Normal" : X(v, "0.#") + "x"),
            MenuItem.Sld("Enemy toughness", () => toughMul, v => toughMul = v, 1f, 10f, 0.5f, v => v <= 1.001f ? "Normal" : X(v, "0.#") + "x"),
            MenuItem.Hdr("Money & XP"),
            MenuItem.Tog("Infinite money", () => tMoney, () => tMoney = !tMoney),
            MenuItem.Tog("Endless skill points", () => tSkillPts, () => tSkillPts = !tSkillPts),
            MenuItem.Hdr("Movement & body"),
            MenuItem.Sld("Run speed", () => speedMul, v => speedMul = v, 1f, 4f, 0.25f, v => v <= 1.001f ? "Normal" : X(v, "0.##") + "x"),
            MenuItem.Sld("Player size", () => sizeMul, v => sizeMul = v, 0.5f, 2.5f, 0.1f, v => Math.Abs(v - 1) < 0.001f ? "Normal" : X(v, "0.0") + "x"),
            MenuItem.Tog("Slow motion", () => tSlowmo, () => tSlowmo = !tSlowmo),
            MenuItem.Hdr("Visuals"),
            MenuItem.Tog("Hide HUD", () => tHideHud, () => { tHideHud = !tHideHud; R.SS("CharlieWin.debug.DebugCam", "hideHud", tHideHud); }),
            MenuItem.Tog("Motion blur", () => (bool)R.SG("CharlieWin.draw.FXDraw", "motionBlurEnable"), () => Debug(5, 0)),
            MenuItem.Tog("Bloom glow", () => (bool)R.SG("CharlieWin.draw.FXDraw", "bloomEnable"), () => Debug(5, 1)),
            MenuItem.Act("Toggle light glows", () => { Debug(5, 3); Msg("Glows toggled"); }),
            MenuItem.Act("Toggle falling leaves", () => { Debug(5, 4); Msg("Leaves toggled"); }),
        });

        AddPage("Player", "Levels, money, skills and unlocks. These save like normal progress.", true, () => new List<MenuItem> {
            MenuItem.Hdr("Quick"),
            MenuItem.Act("Heal fully", () => { Debug(0, 0); Msg("Healed up"); }),
            MenuItem.Act("MAX EVERYTHING  (lvl 35, stats, tattoos, levels, $1M)", () => { Debug(0, 21); Msg("Maxed out everything"); }),
            MenuItem.Hdr("Money"),
            MenuItem.Act("+ $10,000", () => { AddCash(10000f); Msg("+$10,000"); }),
            MenuItem.Act("+ $100,000", () => { AddCash(100000f); Msg("+$100,000"); }),
            MenuItem.Act("+ $1,000,000", () => { AddCash(1000000f); Msg("+$1,000,000"); }),
            MenuItem.Hdr("Level & stats"),
            MenuItem.Act("Level up", () => LevelUp(1)),
            MenuItem.Act("Level up x5", () => LevelUp(5)),
            MenuItem.Act("Max stats for my level", () => { object s = R.G(Me(), "stats"); int[] st = (int[])R.G(s, "stat"); int m = (int)R.C(s, "GetLevdStatMax"); for (int i = 0; i < 4; i++) st[i] = m; Msg("Stats maxed (" + m + ")"); }),
            MenuItem.Act("Unlock every skill", () => UnlockAllSkills()),
            MenuItem.Act("+10 skill points", () => AddSkillPoints(10)),
            MenuItem.Hdr("Unlocks"),
            MenuItem.Act("Unlock all band members", () => UnlockBand()),
            MenuItem.Act("Unlock all levels", () => { Me(); R.C(R.SG("CharlieWin.Game1", "worldMap"), "UnlockAllMaps", MainPlayer()); Msg("All levels unlocked"); }),
            MenuItem.Act("Get all tattoos (all magic)", () => { object s = R.G(Me(), "stats"); for (int i = 0; i < 7; i++) R.C(s, "AddTattoo", i, MainPlayer()); Msg("All tattoos added"); }),
            MenuItem.Act("Randomize tattoos (replaces yours)", () => { Debug(0, 6); Msg("Tattoos randomized"); }),
            MenuItem.Hdr("Followers"),
            MenuItem.Act("Add follower", () => { Debug(0, 9); Msg("Follower added"); }),
            MenuItem.Act("Add 5 followers", () => { for (int i = 0; i < 5; i++) Debug(0, 9); Msg("5 followers added"); }),
            MenuItem.Hdr("Other"),
            MenuItem.Act("Kill me", () => { Debug(0, 14); Msg("Oof"); Close(); }),
        });
        {
            Page pl = pages[pages.Count - 1];
            Func<List<MenuItem>> b0 = pl.Build;
            pl.Build = () => { List<MenuItem> l = b0(); int oi = l.FindIndex(x => x.Header && x.Label == "Other"); l.InsertRange(oi < 0 ? l.Count : oi, EmoteItems()); int at = l.FindIndex(x => x.Header && x.Label == "Money"); l.InsertRange(at < 0 ? l.Count : at, ExactItems()); return l; };
        }

        AddPage("Players", "Everyone playing on this PC. Online friends need their own copy of the menu.", true, () => BuildPlayersPage()).Rebuild = true;

        AddPage("Items", "Relics, loot and pickups.", true, () => new List<MenuItem> {
            MenuItem.Hdr("Relics"),
            MenuItem.Act("Give ALL relics", () => GiveAllRelics()),
            MenuItem.Act("Drop a pile of relics", () => { Debug(0, 22); Msg("Relics dropped - grab them!"); }),
            MenuItem.Act("Drop random relic", () => { Debug(0, 7); Msg("Relic dropped"); }),
            MenuItem.Hdr("Loot"),
            MenuItem.Act("Fill inventory with random stuff", () => { Debug(0, 1); Msg("Inventory filled"); }),
            MenuItem.Act("Drop random item", () => { Debug(0, 18); Msg("Item dropped"); }),
            MenuItem.Act("Drop 10 random items", () => { for (int i = 0; i < 10; i++) Debug(0, 18); Msg("10 items dropped"); }),
            MenuItem.Tog("Items go straight to inventory", () => sToInv, () => { sToInv = !sToInv; SaveSettings(); }),
            MenuItem.Hdr("Spawn"),
            MenuItem.Act("Spawn heart", () => { Debug(0, 17); Msg("Heart spawned"); }),
            MenuItem.Act("Spawn money", () => { Debug(0, 4); Msg("Money spawned"); }),
            MenuItem.Act("Spawn crate", () => { Debug(0, 2); Msg("Crate spawned"); }),
            MenuItem.Act("Spawn barrel", () => { Debug(0, 15); Msg("Barrel spawned"); }),
            MenuItem.Act("Spawn acid barrel", () => { Debug(0, 16); Msg("Acid barrel spawned"); }),
            MenuItem.Act("Spawn body parts", () => { Debug(0, 5); Msg("Body parts spawned"); }),
        });

        AddPage("Weapons", "Spawns the weapon at your feet.", true, () => BuildWeaponsPage());

        AddPage("Gear", "Clothes, hats, gloves and shoes.", true, () =>
        {
            Array cat = (Array)R.G(R.SG("CharlieWin.Game1", "clothes"), "catalog");
            List<KeyValuePair<string, object>> items = new List<KeyValuePair<string, object>>();
            foreach (object c in cat)
            {
                if (c == null) continue;
                object at = R.G(c, "attribs");
                if (at == null) continue;
                object dn = R.G(at, "drawName");
                if (dn == null || dn.ToString().Trim().Length == 0) dn = R.G(at, "name");
                if (dn == null || dn.ToString().Trim().Length == 0) continue;
                items.Add(new KeyValuePair<string, object>(dn.ToString().Trim() + "   lvl " + R.I(at, "level"), c));
            }
            items.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));
            List<MenuItem> l = new List<MenuItem>();
            foreach (KeyValuePair<string, object> kv in items)
            {
                KeyValuePair<string, object> k2 = kv;
                MenuItem it = MenuItem.Act(k2.Key, () => Give(CopyClothes(k2.Value), null, -1, k2.Key));
                it.Icon = (x, y, b, al) => DrawClothesIcon(k2.Value, x, y, b, al);
                l.Add(it);
            }
            return l;
        });

        AddPage("Gear editor", "Change the stats and effects on what you're wearing. Saves with your game.", true, () => BuildGearEditPage()).Rebuild = true;

        AddPage("Food & Drink", "Food and beer.", true, () =>
        {
            System.Collections.IList list = (System.Collections.IList)R.G(R.SG("CharlieWin.Game1", "food"), "food");
            List<KeyValuePair<string, object>> items = new List<KeyValuePair<string, object>>();
            foreach (object f in list)
            {
                if (f == null) continue;
                object n = R.G(f, "drawName"); if (n == null || n.ToString().Length == 0) n = R.G(f, "name");
                items.Add(new KeyValuePair<string, object>(n == null ? "food" : n.ToString(), f));
            }
            items.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));
            List<MenuItem> l = new List<MenuItem>();
            foreach (KeyValuePair<string, object> kv in items)
            {
                KeyValuePair<string, object> k2 = kv;
                MenuItem it = MenuItem.Act(k2.Key, () => Give(null, k2.Value, -1, k2.Key));
                it.Icon = (x, y, b, al) => DrawLootIcon(k2.Value, () => new object[] { k2.Value, 0 }, x, y, b, al);
                l.Add(it);
            }
            return l;
        });

        AddPage("Relics", "Every relic in the game.", true, () =>
        {
            List<MenuItem> l = new List<MenuItem>();
            l.Add(MenuItem.Act("Give ALL relics", () => GiveAllRelics()));
            Array rd = (Array)R.SG("CharlieWin.loot.RelicMgr", "relicDesc");
            for (int i = 0, n = RelicCount(); i < n; i++)
            {
                int ii = i; string nm = RelicName(rd.GetValue(i), i);
                MenuItem it = MenuItem.Act(nm, () => Give(null, null, ii, nm));
                it.Icon = (x, y, b, al) => DrawLootIcon("relic" + ii, () => new object[] { ii, 0 }, x, y, b, al);
                l.Add(it);
            }
            return l;
        });

        AddPage("Enemies", "Spawn enemies and bosses - next to you or where you click.", true, () => BuildEnemiesPage());
        AddPage("Teleport", "Jump straight to a level. Can skip story parts!", true, () => BuildTeleportPage());

        AddPage("World", "Level controls, difficulty and the game's hidden scripted events.", true, () =>
        {
            List<MenuItem> l = new List<MenuItem> {
                MenuItem.Hdr("Level"),
                MenuItem.Act("Kill all enemies", () => { Debug(3, 0); Msg("Everyone's dead"); }),
                MenuItem.Act("Skip to next level", () => { Debug(3, 1); Msg("Next level"); Close(); }),
                MenuItem.Val("Playthrough difficulty", () => PlaythroughName(), () => { Me(); Debug(0, 19); }),
                MenuItem.Act("Toggle music", () => { Debug(3, 18); Msg("Music toggled"); }),
                MenuItem.Hdr("Hidden events (experimental - can get weird)"),
            };
            List<string> names = DebugNames(3);
            for (int ev = 2; ev <= 15; ev++)
            {
                if (ev >= names.Count) continue;
                int e2 = ev; string nm = names[ev].TrimEnd('!');
                l.Add(MenuItem.Act("Event: " + nm, () => { Debug(3, e2); Msg("Started " + nm); Close(); }));
            }
            return l;
        });

        AddPage("Fun", "Chaos mode, horde mode, boss rush and moving around.", true, () => BuildFunPage());
        AddPage("Mutators", "Crazy rules you can mix and match. They reset when you close the game.", true, () => BuildMutatorsPage());
        AddPage("Saves", "Keep your real save safe while you mess around.", false, () => BuildSavesPage()).Rebuild = true;

        AddPage("Credits", "Mod menu made by qtjw. Click a link to open it.", false, () => new List<MenuItem> {
            MenuItem.Hdr("Made by"),
            MenuItem.Val("SoundCloud - listen to my music", () => CREDIT_SC_SHORT, () => OpenUrl(CREDIT_SOUNDCLOUD)),
            MenuItem.Val("Steam - add me", () => "hqjw", () => OpenUrl(CREDIT_STEAM)),
            MenuItem.Val("Discord - click to copy", () => CREDIT_DISCORD, () => CopyText(CREDIT_DISCORD, "Discord")),
            MenuItem.Hdr("Thanks"),
            MenuItem.Act("Charlie Murder by Ska Studios - go buy their games", () => Msg("Unofficial fan mod - not affiliated with Ska Studios")),
        });

        AddPage("Settings", "Menu settings are remembered between sessions.", false, () =>
        {
            List<MenuItem> l = new List<MenuItem> {
                MenuItem.Hdr("Menu"),
                KeyRow("Open/close key", () => menuKey, k => menuKey = k, false),
                MenuItem.Tog("Pause the game while the menu is open", () => sFreeze, () => { sFreeze = !sFreeze; SaveSettings(); }),
                MenuItem.Sld("Menu size", () => sScale, v => { sScale = v; SaveSettings(); }, 0.75f, 1.35f, 0.05f, v => ((int)Math.Round(v * 100)) + "%"),
                MenuItem.Val("Highlight shade", () => ShadeNames[sShade], () => { sShade = (sShade + 1) % Shades.Length; SaveSettings(); }),
                MenuItem.Tog("Show active-cheats badge", () => sBadge, () => { sBadge = !sBadge; SaveSettings(); }),
                MenuItem.Tog("Show pictures of weapons and gear", () => sItemPics, () => { sItemPics = !sItemPics; SaveSettings(); }),
                MenuItem.Val("Taskbar icon", () => sGameIcon ? "Original game" : "Mod logo", () => { sGameIcon = !sGameIcon; SaveSettings(); ApplyWindowIcon(); }),
                MenuItem.Hdr("Cursor"),
                MenuItem.Tog("Custom cursor", () => sCursor, () => { sCursor = !sCursor; SaveSettings(); }),
                MenuItem.Tog("Also on the game's own menus (title + pause)", () => sCursorGame, () => { sCursorGame = !sCursorGame; SaveSettings(); }),
                MenuItem.Tog("Hide it on game menus when the mouse stops", () => sCursorHide, () => { sCursorHide = !sCursorHide; SaveSettings(); }),
                MenuItem.Tog("Logo badge on the cursor", () => sCursorBadge, () => { sCursorBadge = !sCursorBadge; SaveSettings(); }),
                MenuItem.Sld("Cursor size", () => sCursorSize, v => { sCursorSize = v; SaveSettings(); }, 0.6f, 1.8f, 0.1f, v => ((int)Math.Round(v * 100)) + "%"),
                MenuItem.Hdr("Intro"),
                MenuItem.Tog("Logo intro when the game starts", () => sIntro, () => { sIntro = !sIntro; SaveSettings(); }),
                MenuItem.Tog("Intro sound", () => sIntroSound, () => { sIntroSound = !sIntroSound; SaveSettings(); }),
                MenuItem.Act("Play the intro now", () => { Close(); StartIntro(); }),
                MenuItem.Hdr("Controls"),
                MenuItem.Tog("Controller support (L3 + R3 opens the menu)", () => sPad, () => { sPad = !sPad; SaveSettings(); }),
                KeyRow("Photo mode key", () => (Keys)sPhotoKey, k => sPhotoKey = (int)k, true),
                KeyRow("Quick wheel (hold)", () => (Keys)sWheelKey, k => sWheelKey = (int)k, true),
                MenuItem.Tog("Middle mouse button teleports me", () => sMidTp, () => { sMidTp = !sMidTp; SaveSettings(); }),
                MenuItem.Hdr("Emotes"),
                MenuItem.Tog("Emote keys", () => sEmotes, () => { sEmotes = !sEmotes; SaveSettings(); }),
                KeyRow("Wave key", () => (Keys)sWaveKey, k => sWaveKey = (int)k, true),
                KeyRow("Shrug key", () => (Keys)sShrugKey, k => sShrugKey = (int)k, true),
                KeyRow("Hooray key", () => (Keys)sHoorayKey, k => sHoorayKey = (int)k, true),
                MenuItem.Hdr("On screen"),
                MenuItem.Tog("FPS counter", () => sFps, () => { sFps = !sFps; SaveSettings(); }),
                MenuItem.Tog("Speedrun timer", () => sTimer, () => { sTimer = !sTimer; SaveSettings(); }),
                MenuItem.Act("Reset the timer", () => { runTime = 0; Msg("Timer reset"); }),
                MenuItem.Tog("Kill counter", () => sKills, () => { sKills = !sKills; SaveSettings(); }),
                MenuItem.Act("Reset the kill counter", () => { kills = 0; Msg("Kills reset"); }),
                MenuItem.Tog("Big active-cheats list (good for videos)", () => sCheatList, () => { sCheatList = !sCheatList; SaveSettings(); }),
                MenuItem.Hdr("Items"),
                MenuItem.Tog("Items go straight to inventory", () => sToInv, () => { sToInv = !sToInv; SaveSettings(); }),
                MenuItem.Hdr("Hidden stuff, favorites & hotkeys"),
                MenuItem.Tog("Show hidden items (greyed out)", () => sShowHidden, () => { sShowHidden = !sShowHidden; SaveSettings(); RefilterAll(); }),
                MenuItem.Act("Unhide everything", () => { hidden.Clear(); hiddenPages.Clear(); SaveSettings(); RefilterAll(); Msg("Everything visible again"); }),
                MenuItem.Act("Clear favorites", () => { favorites.Clear(); SaveSettings(); pages[0].Items = null; Msg("Favorites cleared"); }),
                MenuItem.Act("Clear all hotkeys", () => { hotkeys.Clear(); SaveSettings(); Msg("Hotkeys cleared"); }),
                MenuItem.Hdr("Show pages in the sidebar"),
            };
            foreach (Page pg in pages)
            {
                if (pg.Title == "Settings" || pg.Title == "Credits") continue;
                string t = pg.Title;
                l.Add(MenuItem.Tog("Show '" + t + "'", () => !hiddenPages.Contains(t), () => { if (hiddenPages.Contains(t)) hiddenPages.Remove(t); else hiddenPages.Add(t); SaveSettings(); }));
            }
            l.AddRange(UpdateRows());
            l.AddRange(HelpRows());
            l.Add(MenuItem.Hdr("Reset"));
            l.Add(MenuItem.Act("Turn every cheat off", () => AllCheatsOff()));
            return l;
        });
    }

    void AllCheatsOff()
    {
        tGod = tMagic = tOneHit = tWeapons = tSlowmo = tNoCooldown = tTeamup = tMoney = tFreezeEnemies = tSkillPts = false;
        speedMul = 1f; sizeMul = 1f; frozenLoc.Clear();
        ExtraOff();
        if (tHideHud) { tHideHud = false; try { R.SS("CharlieWin.debug.DebugCam", "hideHud", false); } catch { } }
        Msg("All cheats off");
    }

    // ---------- item lookup / filtering ----------
    bool EnsureBuilt(Page p)
    {
        if (p.Items != null) return true;
        try
        {
            List<MenuItem> items = p.Build();
            if (!p.Dynamic)
                foreach (MenuItem it in items)
                {
                    it.PageTitle = p.Title;
                    it.Key = p.Title + "|" + it.Label;
                    it.HostOnly = !it.Header && IsHostOnly(p.Title, it.Label);
                    if (it.IsOn != null) { try { it.onA = it.IsOn() ? 1 : 0; } catch { } }
                }
            p.Items = items;
            p.Error = null;
            return true;
        }
        catch (Exception e)
        {
            p.Items = null;
            p.Error = "Not ready yet - get into a level first.";
            Launcher.Log("build " + p.Title + ": " + e.Message);
            return false;
        }
    }

    MenuItem FindItem(string key)
    {
        int bar = key.IndexOf('|');
        if (bar < 0) return null;
        string title = key.Substring(0, bar);
        foreach (Page p in pages)
        {
            if (p.Title != title || p.Dynamic) continue;
            if (!EnsureBuilt(p)) return null;
            foreach (MenuItem it in p.Items) if (it.Key == key) return it;
        }
        return null;
    }

    void Refilter(Page p)
    {
        p.View.Clear();
        if (p.Items == null) return;
        string s = p.Search.Trim().ToLowerInvariant();
        foreach (MenuItem it in p.Items)
        {
            if (it.Header) { if (s.Length == 0) p.View.Add(it); continue; }
            if (!sShowHidden && it.Key != null && hidden.Contains(it.Key)) continue;
            if (s.Length == 0 || it.Label.ToLowerInvariant().Contains(s)) p.View.Add(it);
        }
        for (int i = p.View.Count - 1; i >= 0; i--)
            if (p.View[i].Header && (i == p.View.Count - 1 || p.View[i + 1].Header)) p.View.RemoveAt(i);
        if (p.Sel >= p.View.Count) p.Sel = Math.Max(0, p.View.Count - 1);
        SkipHeader(p, 1);
    }

    void RefilterAll() { foreach (Page p in pages) Refilter(p); }

    void SkipHeader(Page p, int dir)
    {
        if (p.View.Count == 0) return;
        int guard = 0;
        while (p.View[p.Sel].Header && guard++ < p.View.Count * 2)
        {
            p.Sel += dir;
            if (p.Sel >= p.View.Count) { p.Sel = p.View.Count - 1; dir = -1; }
            if (p.Sel < 0) { p.Sel = 0; dir = 1; }
        }
    }

    Page Cur()
    {
        Page p = pages[page];
        if (p.Items == null) { EnsureBuilt(p); Refilter(p); }
        return p;
    }

    List<int> VisiblePages()
    {
        List<int> l = new List<int>();
        for (int i = 0; i < pages.Count; i++) if (pages[i].Title == "Settings" || pages[i].Title == "Credits" || !hiddenPages.Contains(pages[i].Title)) l.Add(i);
        return l;
    }

    // ---------- per-frame cheats ----------
    void ApplyCheats()
    {
        if (!InGame()) return;
        Array chars = Chars();
        object player = MainPlayer();
        RefreshPlayerSets();

        if (tMoney && R.F(player, "cash") < 999999f) R.S(player, "cash", 999999f);
        if (tSlowmo || cSlow) R.SS("CharlieWin.Game1", "slowTime", 1f);
        if (tSkillPts) { object lu = R.G(player, "levUp"); if (R.I(lu, "skillPoints") < 10) R.S(lu, "skillPoints", 10); }
        if (tNoCooldown)
        {
            float[] cd = (float[])R.G(R.G(player, "magic"), "coolDown");
            for (int i = 0; i < cd.Length; i++) if (cd[i] > 0) cd[i] = 0;
        }

        for (int i = 0; i < 4 && i < chars.Length; i++)
        {
            object c = chars.GetValue(i);
            if (c == null || !R.B(c, "exists") || !LocalHuman(c)) continue;
            if (tGod && R.F(c, "hp") > -0.5f) R.S(c, "hp", (float)R.C(c, "GetMaxHP"));
            if (tMagic || magicSet.Contains(c)) R.S(c, "mp", (float)R.C(c, "GetMaxMP"));
            if (tTeamup) R.S(R.G(c, "charTeamup"), "canTeam", true);
            Scale(c, "runSpeed", speedMul * cSpeed, baseRun, lastRun, i);
            Scale(c, "size", sizeMul * cSize, baseSize, lastSize, i);
            if (tWeapons) KeepWeapon(c);
        }

        bool oneHit = tOneHit || cOneHit, freezeE = tFreezeEnemies || cFreeze;
        if (oneHit || freezeE)
        {
            HashSet<object> seen = new HashSet<object>();
            for (int i = 4; i < chars.Length; i++)
            {
                object c = chars.GetValue(i);
                if (c == null || !R.B(c, "exists")) continue;
                if (Convert.ToInt32(R.G(c, "team")) == 0) continue;
                if (R.B(c, "charmed") || R.B(c, "minion")) continue;
                if (oneHit && !R.B(c, "boss"))
                {
                    int cr = R.I(c, "creature");
                    if (cr != 13 && cr != 14 && R.F(c, "hp") > 0.5f) R.S(c, "hp", 0.5f);
                }
                if (freezeE && R.F(c, "hp") > 0)
                {
                    seen.Add(c);
                    Vector3 cur = (Vector3)R.G(c, "loc");
                    Vector3 l;
                    if (!frozenLoc.TryGetValue(c, out l)) { l = cur; frozenLoc[c] = l; }
                    R.S(c, "loc", new Vector3(l.X, l.Y, Math.Min(cur.Z, l.Z)));
                    R.S(c, "traj", Vector3.Zero);
                }
            }
            if (freezeE)
            {
                List<object> gone = new List<object>();
                foreach (object k in frozenLoc.Keys) if (!seen.Contains(k)) gone.Add(k);
                foreach (object k in gone) frozenLoc.Remove(k);
            }
        }
        ApplyExtra(chars);
    }

    void Scale(object c, string field, float mul, float[] baseV, float[] lastV, int i)
    {
        if (Math.Abs(mul - 1f) > 0.001f)
        {
            float v = R.F(c, field);
            if (v != lastV[i]) baseV[i] = v;
            lastV[i] = baseV[i] * mul;
            R.S(c, field, lastV[i]);
        }
        else if (lastV[i] != 0)
        {
            if (R.F(c, field) == lastV[i]) R.S(c, field, baseV[i]);
            lastV[i] = 0;
        }
    }

    bool LocalHuman(object c)
    {
        try { return !(bool)R.C(R.G(c, "charUpdate"), "IsRemoteCharacter"); } catch { return true; }
    }

    void KeepWeapon(object c)
    {
        int w = R.I(c, "weapon");
        if (w < 0) return;
        System.Collections.IList list = (System.Collections.IList)R.G(R.SG("CharlieWin.Game1", "weapons"), "catalog");
        if (w >= list.Count) return;
        object def = list[w];
        int mhp = R.I(def, "hp"), mammo = R.I(def, "ammo");
        int h = R.I(c, "weaphealth"), a = R.I(c, "weapammo");
        if (h > 0 && mhp > 0 && h < mhp) R.S(c, "weaphealth", mhp);
        if (a > 0 && mammo > 0 && a < mammo) R.S(c, "weapammo", mammo);
    }

    void BoostGodHp()
    {
        if ((!tGod && godSet.Count == 0) || !InGame()) return;
        foreach (object c in godSet) if (c != null && R.F(c, "hp") > -0.5f) R.S(c, "hp", GOD_HP);
        if (!tGod) return;
        Array chars = Chars();
        for (int i = 0; i < 4 && i < chars.Length; i++)
        {
            object c = chars.GetValue(i);
            if (c == null || !R.B(c, "exists") || !LocalHuman(c)) continue;
            if (R.F(c, "hp") > -0.5f) R.S(c, "hp", GOD_HP);
        }
    }

    List<string> ActiveCheats()
    {
        List<string> l = new List<string>();
        if (tGod) l.Add("God"); if (tOneHit) l.Add("One-hit"); if (tFreezeEnemies) l.Add("Freeze");
        if (tMagic) l.Add("Magic"); if (tNoCooldown) l.Add("No CD"); if (tTeamup) l.Add("Team-up");
        if (tWeapons) l.Add("Weapons"); if (tMoney) l.Add("Money"); if (tSkillPts) l.Add("Skill pts");
        if (speedMul > 1.001f) l.Add("Speed " + X(speedMul, "0.##") + "x");
        if (Math.Abs(sizeMul - 1) > 0.001f) l.Add("Size " + X(sizeMul, "0.0") + "x");
        if (tSlowmo) l.Add("Slow-mo"); if (tHideHud) l.Add("No HUD");
        ExtraActive(l);
        return l;
    }

    // ---------- open / close / input blocking ----------
    void Open()
    {
        open = true; hintTime = 0;
        wheelOpen = false; placeMode = 0;
        if (pages[page].Dynamic || pages[page].Rebuild) pages[page].Items = null;
        try { BlockGameInput(true); } catch (Exception e) { Launcher.Log("block: " + e); }
    }
    void Close()
    {
        if (!open) return;
        open = false;
        ctxItem = null; bindItem = null; bindSetter = null;
        draggingSlider = draggingScroll = false;
        try { if (!WantBlock()) BlockGameInput(false); } catch (Exception e) { Launcher.Log("unblock: " + e); }
        try { R.SS("CharlieWin.debug.DebugMgr", "stepEnabled", false); R.SS("CharlieWin.debug.DebugMgr", "stepping", false); } catch { }
    }

    void BlockGameInput(bool block)
    {
        Keys[] kb = (Keys[])R.SG("flibitPort", "kbBindings");
        int[] mb = (int[])R.SG("flibitPort", "mBindings");
        if (block && savedKb == null)
        {
            savedKb = (Keys[])kb.Clone(); savedM = (int[])mb.Clone();
            for (int i = 0; i < kb.Length; i++) kb[i] = Keys.None;
            for (int i = 0; i < mb.Length; i++) mb[i] = -1;
            try
            {
                // the game draws button prompts ("press A to revive") by looking each bound button up in its picture lists,
                // and has no picture for BigButton - so give it a blank one first, or the HUD crashes while a controller is plugged in
#if TESTBUILD
                if (Environment.GetEnvironmentVariable("CM_NOFIX") == null)
#endif
                foreach (string dn in new[] { "buttonAttribs", "ps4Attribs" })
                {
                    System.Collections.IDictionary d = R.SG("flibitPort", dn) as System.Collections.IDictionary;
                    if (d != null && !d.Contains(Buttons.BigButton)) d[Buttons.BigButton] = Rectangle.Empty;
                }
                Buttons[] gb = (Buttons[])R.SG("flibitPort", "gpBindings"); savedGp = (Buttons[])gb.Clone(); for (int i = 0; i < gb.Length; i++) gb[i] = Buttons.BigButton;
            }
            catch (Exception e) { Launcher.Log("block pad: " + e.Message); savedGp = null; }
        }
        else if (!block && savedKb != null)
        {
            Array.Copy(savedKb, kb, Math.Min(kb.Length, savedKb.Length));
            Array.Copy(savedM, mb, Math.Min(mb.Length, savedM.Length));
            if (savedGp != null) { try { Buttons[] gb = (Buttons[])R.SG("flibitPort", "gpBindings"); Array.Copy(savedGp, gb, Math.Min(gb.Length, savedGp.Length)); } catch { } }
            savedKb = null; savedM = null; savedGp = null;
        }
    }

    // ---------- layout ----------
    float U;
    RectF panel, side, content, listR, searchR, scrollR;
    float rowH, tabY0, tabH, groupH;
    List<float> tabYs = new List<float>();
    List<KeyValuePair<float, string>> groupHdrs = new List<KeyValuePair<float, string>>();

    // sidebar sections
    static string GroupOf(string t)
    {
        switch (t)
        {
            case "Favorites": case "Cheats": case "Player": case "Players": return "YOU";
            case "Items": case "Weapons": case "Gear": case "Gear editor": case "Food & Drink": case "Relics": return "LOOT";
            case "Enemies": case "Teleport": case "World": case "Fun": case "Mutators": return "WORLD";
            default: return "MOD";
        }
    }
    float TabY(int i) { return i >= 0 && i < tabYs.Count ? tabYs[i] : tabY0 + i * tabH; }
    float TabYf(float f)
    {
        if (tabYs.Count == 0) return tabY0 + f * tabH;
        int a = (int)Math.Floor(f); a = Math.Max(0, Math.Min(tabYs.Count - 1, a));
        int b = Math.Min(tabYs.Count - 1, a + 1);
        return MathHelper.Lerp(TabY(a), TabY(b), MathHelper.Clamp(f - a, 0, 1));
    }
    int visibleRows;

    void DoLayout(float W, float H, float slide)
    {
        U = H / 1080f * sScale;
        float pw = Math.Min(W - 40 * U, 1080 * U), ph = Math.Min(H - 40 * U, 800 * U);
        panel = new RectF((W - pw) / 2, (H - ph) / 2 + slide, pw, ph);
        side = new RectF(panel.X, panel.Y, 240 * U, ph);
        content = new RectF(side.Right, panel.Y, pw - side.W, ph);
        tabY0 = panel.Y + 120 * U;
        List<int> vp = VisiblePages();
        int ng = 0; string lg = null;
        foreach (int pi in vp) { string g = GroupOf(pages[pi].Title); if (g != lg) { ng++; lg = g; } }
        groupH = 22 * U;
        tabH = Math.Min(38 * U, (ph - 120 * U - 104 * U - ng * groupH) / Math.Max(1, vp.Count));
        tabYs.Clear(); groupHdrs.Clear(); lg = null;
        float ty = tabY0;
        foreach (int pi in vp)
        {
            string g = GroupOf(pages[pi].Title);
            if (g != lg) { groupHdrs.Add(new KeyValuePair<float, string>(ty, g)); ty += groupH; lg = g; }
            tabYs.Add(ty); ty += tabH;
        }
        rowH = 50 * U;
        float listTop = content.Y + 112 * U, listBottom = content.Bottom - 64 * U;
        listR = new RectF(content.X + 26 * U, listTop, content.W - 52 * U, listBottom - listTop);
        visibleRows = Math.Max(1, (int)(listR.H / rowH));
        searchR = new RectF(content.Right - 26 * U - 280 * U, content.Y + 30 * U, 280 * U, 42 * U);
        scrollR = new RectF(listR.Right + 8 * U, listR.Y, 6 * U, listR.H);
    }

    Vector2 BackBufferSize()
    {
        PresentationParameters pp = GraphicsDevice.PresentationParameters;
        return new Vector2(pp.BackBufferWidth, pp.BackBufferHeight);
    }

    // ---------- update ----------
    static float Approach(float cur, float target, float speed, float dt) { return cur + (target - cur) * (1f - (float)Math.Exp(-speed * dt)); }
    static float EaseOut(float t) { t = MathHelper.Clamp(t, 0, 1); return 1 - (1 - t) * (1 - t) * (1 - t); }

    bool Pressed(KeyboardState ks, Keys k) { return ks.IsKeyDown(k) && !prevKs.IsKeyDown(k); }
    bool PressedRepeat(KeyboardState ks, Keys k, double dt)
    {
        if (!ks.IsKeyDown(k)) { if (repeatKey == k) repeatKey = Keys.None; return false; }
        if (!prevKs.IsKeyDown(k)) { repeatKey = k; repeatTimer = 0.38; return true; }
        if (repeatKey == k) { repeatTimer -= dt; if (repeatTimer <= 0) { repeatTimer = 0.055; return true; } }
        return false;
    }

    void Activate(MenuItem it)
    {
        if (it == null || it.IsSlider || it.Header) return;
        if (it.HostOnly && NetRole() == 2 && !(it.IsOn != null && it.IsOn()))
        {
            Msg("Online, only the host can do that", false);
            return;
        }
        try
        {
            it.Do();
            it.flashA = 1f;
            if (it.IsOn != null) Msg(it.Label + (it.IsOn() ? "  ON" : "  OFF"), it.IsOn());
            else if (it.Value != null && it.PageTitle != "Credits") Msg(it.Label + ": " + it.Value());
        }
        catch (Exception e)
        {
            Exception x = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
            Msg(x is InvalidOperationException ? x.Message : "Can't do that right now", false);
            Launcher.Log(it.Label + ": " + e);
        }
    }

    void SetPage(int i)
    {
        page = i;
        selHL = -1;
        ctxItem = null;
        if (pages[page].Dynamic || pages[page].Rebuild) pages[page].Items = null;
        Cur();
    }

    void StepPage(int dir)
    {
        List<int> vis = VisiblePages();
        int at = vis.IndexOf(page);
        if (at < 0) at = 0;
        SetPage(vis[(at + dir + vis.Count) % vis.Count]);
    }

    void EnsureVisible(Page p)
    {
        float top = p.Sel * rowH, bottom = top + rowH;
        if (p.Sel > 0 && p.View[p.Sel - 1].Header) top -= rowH;
        if (top < p.ScrollTarget) p.ScrollTarget = top;
        if (bottom > p.ScrollTarget + listR.H) p.ScrollTarget = bottom - listR.H;
        ClampScroll(p);
    }
    void ClampScroll(Page p)
    {
        float max = Math.Max(0, p.View.Count * rowH - listR.H);
        p.ScrollTarget = MathHelper.Clamp(p.ScrollTarget, 0, max);
    }

    char? KeyToChar(Keys k, bool shift)
    {
        if (k >= Keys.A && k <= Keys.Z) return (char)((shift ? 'A' : 'a') + (k - Keys.A));
        if (k >= Keys.D0 && k <= Keys.D9) return (char)('0' + (k - Keys.D0));
        if (k == Keys.OemMinus) return '-';
        return null;
    }

    List<KeyValuePair<string, Action>> CtxOptions(MenuItem it)
    {
        List<KeyValuePair<string, Action>> l = new List<KeyValuePair<string, Action>>();
        if (it == null || it.Key == null) return l;
        string key = it.Key;
        l.Add(new KeyValuePair<string, Action>(favorites.Contains(key) ? "Remove from favorites" : "Add to favorites", () => ToggleFav(it)));
        l.Add(new KeyValuePair<string, Action>(hidden.Contains(key) ? "Unhide" : "Hide from menu", () => ToggleHidden(it)));
        if (!it.IsSlider)
        {
            Keys hk = HotkeyFor(key);
            l.Add(new KeyValuePair<string, Action>(hk == Keys.None ? "Set hotkey..." : "Change hotkey (" + KeyName(hk) + ")", () => { bindItem = it; bindT = 0; }));
            if (hk != Keys.None) l.Add(new KeyValuePair<string, Action>("Remove hotkey", () => { hotkeys.Remove(hk); SaveSettings(); Msg("Hotkey removed"); }));
        }
        return l;
    }

    void ToggleFav(MenuItem it)
    {
        if (favorites.Contains(it.Key)) { favorites.Remove(it.Key); Msg("Removed from favorites"); }
        else { favorites.Add(it.Key); Msg("Added to favorites"); }
        SaveSettings();
        pages[0].Items = null;
        if (pages[page].Dynamic) Cur();
    }

    void ToggleHidden(MenuItem it)
    {
        if (hidden.Contains(it.Key)) { hidden.Remove(it.Key); Msg("Unhidden: " + it.Label); }
        else { hidden.Add(it.Key); Msg("Hidden (Settings > Unhide everything)"); }
        SaveSettings();
        Refilter(pages[page]);
    }

    Keys HotkeyFor(string key)
    {
        foreach (KeyValuePair<Keys, string> kv in hotkeys) if (kv.Value == key) return kv.Key;
        return Keys.None;
    }

    static string KeyName(Keys k)
    {
        if (k == Keys.None) return "Off";
        string s = k.ToString();
        if (s.StartsWith("NumPad")) return "Num " + s.Substring(6);
        if (s.Length == 2 && s[0] == 'D' && char.IsDigit(s[1])) return s.Substring(1);
        switch (k)
        {
            case Keys.OemTilde: return "~"; case Keys.OemMinus: return "-"; case Keys.OemPlus: return "=";
            case Keys.OemOpenBrackets: return "["; case Keys.OemCloseBrackets: return "]"; case Keys.OemPipe: return "\\";
            case Keys.OemSemicolon: return ";"; case Keys.OemQuotes: return "'"; case Keys.OemComma: return ",";
            case Keys.OemPeriod: return "."; case Keys.OemQuestion: return "/"; case Keys.Back: return "Backspace";
            case Keys.LeftShift: return "Left Shift"; case Keys.RightShift: return "Right Shift";
            case Keys.LeftControl: return "Left Ctrl"; case Keys.RightControl: return "Right Ctrl";
            case Keys.LeftAlt: return "Left Alt"; case Keys.RightAlt: return "Right Alt"; case Keys.CapsLock: return "Caps Lock";
        }
        if (k == Keys.PageUp) return "PgUp"; if (k == Keys.PageDown) return "PgDn";
        if (k == Keys.Multiply) return "Num *"; if (k == Keys.Divide) return "Num /"; if (k == Keys.Add) return "Num +"; if (k == Keys.Subtract) return "Num -";
        return s;
    }

    void HandleHotkeys(KeyboardState ks)
    {
        foreach (KeyValuePair<Keys, string> kv in new List<KeyValuePair<Keys, string>>(hotkeys))
        {
            if (!Pressed(ks, kv.Key) || kv.Key == MenuKey) continue;
            MenuItem it = FindItem(kv.Value);
            if (it == null) { Msg("Hotkey: get into a level first", false); continue; }
            Activate(it);
            if (it.IsOn == null && it.Value == null && it.flashA > 0.5f && toasts.Count == 0) Msg(it.Label);
        }
    }

    public override void Update(GameTime gameTime)
    {
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        if (dt > 0.1f) dt = 0.1f;
        time += dt;
        if (hintTime > 0) hintTime -= dt;
        for (int i = toasts.Count - 1; i >= 0; i--) { toasts[i].Age += dt; if (toasts[i].Age > toasts[i].Life) toasts.RemoveAt(i); }

        KeyboardState ks = Keyboard.GetState();
        MouseState ms = Mouse.GetState();
        if (!iconDone) { iconRetry -= dt; if (iconRetry <= 0) { iconRetry = 0.5f; iconTries++; iconDone = ApplyWindowIcon() || iconTries > 20; } }
        if (!introStarted && sb != null && IntroReadyToStart(dt)) { introStarted = true; if (sIntro) StartIntro(); }
        if ((!introStarted && sIntro) || introT >= 0) HoldLoader();
        bool inIntro = introT >= 0;
        if (inIntro) UpdateIntro(ks, ms, dt);
        lastDt = dt;
        PollPads();
        try
        {
            if (Game.IsActive && !inIntro)
            {
                if (newsOpen) HandleNews(ks, ms);
                else if (numOpen) HandleNumber(ks, dt);
                else if (bindItem != null && open) HandleBinding(ks);
                else if (photo) HandlePhoto(ks, ms, dt);
                else if (Pressed(ks, MenuKey) || PadMenuCombo()) { if (open) Close(); else { padActive = !Pressed(ks, MenuKey); Open(); } }
                else if (open) { HandleMenuInput(ks, ms, dt); HandlePadMenu(dt); }
                else if (placeMode != 0) HandlePlacement(ks, ms);
                else
                {
                    HandleWheel(ks, ms);
                    if (!wheelOpen) { HandleHotkeys(ks); HandleEmoteKeys(ks); HandleMidTp(ms); if (sPhotoKey > 0 && Pressed(ks, (Keys)sPhotoKey)) StartPhoto(); }
                }
            }
            else if (!Game.IsActive) wheelOpen = false;

            if (open && sFreeze && InGame() && NetRole() == 0)
            {
                R.SS("CharlieWin.debug.DebugMgr", "stepEnabled", true);
                R.SS("CharlieWin.debug.DebugMgr", "stepping", true);
            }
            else if (open && (!sFreeze || NetRole() != 0))
            {
                R.SS("CharlieWin.debug.DebugMgr", "stepEnabled", false);
                R.SS("CharlieWin.debug.DebugMgr", "stepping", false);
            }
        }
        catch (Exception e) { Launcher.Log("update: " + e); }
        try { OnlineTick(); } catch { }
        Guarded("Cheats", ApplyCheats, () => AllCheatsOff());
        ExtraTick(dt);
        SafetyTick();

        openT = Approach(openT, open ? 1f : 0f, open ? 14f : 18f, dt);
        if (Math.Abs(openT - (open ? 1 : 0)) < 0.001f) openT = open ? 1 : 0;
        ctxT = Approach(ctxT, ctxItem != null ? 1 : 0, 22f, dt);
        bindT = Approach(bindT, bindItem != null ? 1 : 0, 18f, dt);

        Page cp = pages[page];
        if (cp.Items != null)
            foreach (MenuItem it in cp.Items)
            {
                if (it.IsOn != null) { bool on = false; try { on = it.IsOn(); } catch { } it.onA = Approach(it.onA, on ? 1 : 0, 16f, dt); }
                it.flashA = Approach(it.flashA, 0, 5f, dt);
            }
        List<int> vis = VisiblePages();
        int vi = Math.Max(0, vis.IndexOf(page));
        if (tabHL < 0) tabHL = vi; else tabHL = Approach(tabHL, vi, 18f, dt);
        cp.Scroll = Approach(cp.Scroll, cp.ScrollTarget, 16f, dt);

        if (!open) evL = evR = false;
        prevKs = ks;
        prevMs = ms;
        base.Update(gameTime);
    }

    HashSet<string> logged = new HashSet<string>();
    void LogOnce(string s) { if (logged.Add(s)) Launcher.Log(s); }

    void HandleBinding(KeyboardState ks)
    {
        if (Pressed(ks, Keys.Escape)) { bindItem = null; bindSetter = null; Msg("Cancelled", false); return; }
        Keys k = Keys.None;
        foreach (Keys x in ks.GetPressedKeys()) if (!prevKs.IsKeyDown(x) && x != Keys.None) { k = x; break; }
        if (k == Keys.None || bindT < 0.3f) return;
        if (bindSetter != null)
        {
            if (k == Keys.Back && bindAllowOff) { bindSetter(Keys.None); SaveSettings(); Msg(bindItem.Label + " turned off"); }
            else if (k == MenuKey && bindItem.Label != "Open/close key") { Msg("That key opens the menu - pick another", false); return; }
            else { bindSetter(k); SaveSettings(); Msg(bindItem.Label + " = " + KeyName(k)); }
            bindItem = null; bindSetter = null;
            return;
        }
        if (k == MenuKey) { Msg("That key opens the menu - pick another", false); return; }
        Keys old = HotkeyFor(bindItem.Key);
        if (old != Keys.None) hotkeys.Remove(old);
        if (hotkeys.ContainsKey(k)) Msg(KeyName(k) + " moved from another cheat", false);
        hotkeys[k] = bindItem.Key;
        SaveSettings();
        Msg(KeyName(k) + " = " + bindItem.Label);
        bindItem = null;
    }

    void HandleMenuInput(KeyboardState ks, MouseState ms, float dt)
    {
        Vector2 bb = BackBufferSize();
        DoLayout(bb.X, bb.Y, 0);
        Page p = Cur();
        bool shift = ks.IsKeyDown(Keys.LeftShift) || ks.IsKeyDown(Keys.RightShift);
        bool ctrl = ks.IsKeyDown(Keys.LeftControl) || ks.IsKeyDown(Keys.RightControl);

        // FNA already scales mouse coordinates to the backbuffer size
        float mx = ms.X, my = ms.Y;
        Vector2 newMouse = new Vector2(mx, my);
        mouseMoved = (newMouse - mouse).LengthSquared() > 0.5f;
        mouse = newMouse;
        bool click = (ms.LeftButton == ButtonState.Pressed && prevMs.LeftButton == ButtonState.Released) || evL;
        bool rclick = (ms.RightButton == ButtonState.Pressed && prevMs.RightButton == ButtonState.Released) || evR;
        evL = evR = false;
        // one physical click must only count once (the event and the button state can arrive a frame apart)
        if (clickCool > 0) { clickCool -= dt; click = false; rclick = false; }
        else if (click || rclick) clickCool = 0.12f;
        bool held = ms.LeftButton == ButtonState.Pressed;
        if (!held) { draggingSlider = false; draggingScroll = false; dragItem = null; }

        // ---- context menu has focus ----
        if (ctxItem != null)
        {
            List<KeyValuePair<string, Action>> opts = CtxOptions(ctxItem);
            RectF box = CtxBox(opts.Count);
            int hover = -1;
            for (int i = 0; i < opts.Count; i++)
                if (new RectF(box.X, box.Y + 8 * U + i * 40 * U, box.W, 40 * U).Contains(mouse)) hover = i;
            if (Pressed(ks, Keys.Up)) ctxKeySel = (ctxKeySel + opts.Count - 1) % opts.Count;
            if (Pressed(ks, Keys.Down)) ctxKeySel = (ctxKeySel + 1) % opts.Count;
            if (mouseMoved && hover >= 0) ctxKeySel = hover;
            if ((click && hover >= 0) || Pressed(ks, Keys.Enter))
            {
                int pick = click ? hover : ctxKeySel;
                ctxItem = null;
                if (pick >= 0 && pick < opts.Count) opts[pick].Value();
                return;
            }
            if (click || rclick || Pressed(ks, Keys.Escape) || Pressed(ks, Keys.Back)) ctxItem = null;
            return;
        }

        // ---- keyboard ----
        MenuItem selItem = (p.View.Count > 0 && p.Sel < p.View.Count) ? p.View[p.Sel] : null;
        if (Pressed(ks, Keys.Tab)) StepPage(shift ? -1 : 1);
        if (selItem != null && selItem.IsSlider)
        {
            if (PressedRepeat(ks, Keys.Left, dt)) selItem.Set(MathHelper.Clamp(selItem.Get() - selItem.Step, selItem.Min, selItem.Max));
            if (PressedRepeat(ks, Keys.Right, dt)) selItem.Set(MathHelper.Clamp(selItem.Get() + selItem.Step, selItem.Min, selItem.Max));
        }
        else
        {
            if (Pressed(ks, Keys.Left)) StepPage(-1);
            if (Pressed(ks, Keys.Right)) StepPage(1);
        }
        p = Cur();
        if (p.View.Count > 0)
        {
            if (PressedRepeat(ks, Keys.Up, dt)) { p.Sel = (p.Sel + p.View.Count - 1) % p.View.Count; SkipHeader(p, -1); EnsureVisible(p); }
            if (PressedRepeat(ks, Keys.Down, dt)) { p.Sel = (p.Sel + 1) % p.View.Count; SkipHeader(p, 1); EnsureVisible(p); }
            if (Pressed(ks, Keys.PageUp)) { p.Sel = Math.Max(0, p.Sel - visibleRows); SkipHeader(p, -1); EnsureVisible(p); }
            if (Pressed(ks, Keys.PageDown)) { p.Sel = Math.Min(p.View.Count - 1, p.Sel + visibleRows); SkipHeader(p, 1); EnsureVisible(p); }
            if (Pressed(ks, Keys.Home)) { p.Sel = 0; SkipHeader(p, 1); EnsureVisible(p); }
            if (Pressed(ks, Keys.End)) { p.Sel = p.View.Count - 1; SkipHeader(p, -1); EnsureVisible(p); }
            selItem = p.View[p.Sel];
            if (ctrl && selItem.Key != null)
            {
                if (Pressed(ks, Keys.F)) ToggleFav(selItem);
                if (Pressed(ks, Keys.H)) ToggleHidden(selItem);
                if (Pressed(ks, Keys.K) && !selItem.IsSlider) { bindItem = selItem; bindT = 0; return; }
            }
            if (Pressed(ks, Keys.Apps) && selItem.Key != null) { OpenCtx(selItem, new Vector2(listR.Right - 300 * U, listR.Y + (p.Sel + 1) * rowH - p.Scroll)); return; }
            bool spaceAct = Pressed(ks, Keys.Space) && (!p.Searchable || p.Search.Length == 0);
            if (Pressed(ks, Keys.Enter) || Pressed(ks, Keys.RightShift) || Pressed(ks, Keys.RightControl) || spaceAct)
                Activate(selItem);
        }

        // ---- search typing ----
        if (p.Searchable && p.Items != null && !ctrl)
        {
            bool changed = false;
            foreach (Keys k in ks.GetPressedKeys())
            {
                if (prevKs.IsKeyDown(k) || ks.IsKeyDown(Keys.LeftAlt)) continue;
                char? c = KeyToChar(k, shift);
                if (c.HasValue && p.Search.Length < 24) { p.Search += c.Value; changed = true; }
                else if (k == Keys.Space && p.Search.Length > 0 && p.Search.Length < 24) { p.Search += ' '; changed = true; }
            }
            if (PressedRepeat(ks, Keys.Back, dt) && p.Search.Length > 0) { p.Search = p.Search.Substring(0, p.Search.Length - 1); changed = true; }
            if ((Pressed(ks, Keys.Delete) || Pressed(ks, Keys.Escape)) && p.Search.Length > 0) { p.Search = ""; changed = true; }
            if (changed) { p.Sel = 0; p.ScrollTarget = 0; Refilter(p); selHL = -1; }
        }

        if (openT < 0.6f) return;

        int wheel = ms.ScrollWheelValue - prevMs.ScrollWheelValue;
        if (wheel != 0 && panel.Contains(mouse)) { p.ScrollTarget -= wheel / 120f * rowH * 2.5f; ClampScroll(p); }

        List<int> vis = VisiblePages();
        for (int i = 0; i < vis.Count; i++)
        {
            RectF tr = new RectF(side.X + 14 * U, TabY(i), side.W - 28 * U, tabH - 4 * U);
            if (click && tr.Contains(mouse)) { SetPage(vis[i]); return; }
        }

        if (click && ScLinkRect().Contains(mouse)) { OpenUrl(CREDIT_SOUNDCLOUD); return; }

        if (p.Searchable && click && p.Search.Length > 0 && new RectF(searchR.Right - 40 * U, searchR.Y, 40 * U, searchR.H).Contains(mouse))
        { p.Search = ""; Refilter(p); p.Sel = 0; p.ScrollTarget = 0; }

        float contentH = p.View.Count * rowH;
        if (contentH > listR.H)
        {
            RectF sbHit = new RectF(scrollR.X - 8 * U, scrollR.Y, scrollR.W + 16 * U, scrollR.H);
            if (click && sbHit.Contains(mouse)) draggingScroll = true;
            if (draggingScroll)
            {
                float f = MathHelper.Clamp((mouse.Y - listR.Y) / listR.H, 0, 1);
                p.ScrollTarget = f * (contentH - listR.H); p.Scroll = p.ScrollTarget;
            }
        }

        if (draggingSlider && dragItem != null) SetSliderFromMouse(dragItem);
        else if (listR.Contains(mouse) && !draggingScroll)
        {
            int idx = (int)((mouse.Y - listR.Y + p.Scroll) / rowH);
            if (idx >= 0 && idx < p.View.Count && !p.View[idx].Header)
            {
                MenuItem it = p.View[idx];
                if (mouseMoved || click || rclick) p.Sel = idx;
                if (rclick && it.Key != null) { OpenCtx(it, mouse); return; }
                if (click)
                {
                    if (it.IsSlider) { draggingSlider = true; dragItem = it; SetSliderFromMouse(it); }
                    else Activate(it);
                }
            }
        }
    }

    void OpenCtx(MenuItem it, Vector2 at) { ctxItem = it; ctxPos = at; ctxT = 0; ctxKeySel = 0; }

    RectF ScLinkRect() { return new RectF(side.X + 14 * U, side.Bottom - 96 * U, side.W - 28 * U, 52 * U); }

    RectF CtxBox(int n)
    {
        float w = 300 * U, h = n * 40 * U + 16 * U;
        Vector2 bb = BackBufferSize();
        float x = Math.Min(ctxPos.X, bb.X - w - 10 * U), y = Math.Min(ctxPos.Y, bb.Y - h - 10 * U);
        return new RectF(x, y, w, h);
    }

    RectF SliderTrack()
    {
        float w = 230 * U;
        return new RectF(listR.Right - 18 * U - w - 90 * U, 0, w, 6 * U);
    }

    void SetSliderFromMouse(MenuItem it)
    {
        RectF t = SliderTrack();
        float f = MathHelper.Clamp((mouse.X - t.X) / t.W, 0, 1);
        float v = it.Min + f * (it.Max - it.Min);
        v = (float)Math.Round(v / it.Step) * it.Step;
        it.Set(MathHelper.Clamp(v, it.Min, it.Max));
    }

    // ---------- drawing helpers ----------
    string Safe(string s)
    {
        if (fontChars == null) return s;
        StringBuilder b = new StringBuilder(s.Length);
        foreach (char ch in s) b.Append(fontChars.Contains(ch) ? ch : (fontChars.Contains('?') ? '?' : ' '));
        return b.ToString();
    }
    float TextW(string s, float px) { return font.MeasureString(Safe(s)).X * px / font.LineSpacing; }
    void Text(string s, float x, float y, float px, Color c)
    {
        sb.DrawString(font, Safe(s), new Vector2((float)Math.Round(x), (float)Math.Round(y)), c, 0, Vector2.Zero, px / font.LineSpacing, SpriteEffects.None, 0);
    }
    void TextFit(string s, float x, float y, float px, Color c, float maxW)
    {
        if (TextW(s, px) <= maxW) { Text(s, x, y, px, c); return; }
        while (s.Length > 1 && TextW(s + "...", px) > maxW) s = s.Substring(0, s.Length - 1);
        Text(s + "...", x, y, px, c);
    }
    void Rect(float x, float y, float w, float h, Color c) { if (w > 0 && h > 0) sb.Draw(white, RR(x, y, w, h), c); }

    static Rectangle RR(float x, float y, float w, float h)
    {
        int ix = (int)Math.Round(x), iy = (int)Math.Round(y);
        return new Rectangle(ix, iy, Math.Max(0, (int)Math.Round(x + w) - ix), Math.Max(0, (int)Math.Round(y + h) - iy));
    }

    void Nine(Texture2D tex, float x, float y, float w, float h, float r, Color c)
    {
        r = Math.Min(r, Math.Min(w, h) / 2f);
        if (r < 1) { Rect(x, y, w, h, c); return; }
        int hn = tex.Width / 2;
        float x2 = x + w - r, y2 = y + h - r;
        sb.Draw(tex, RR(x, y, r, r), new Rectangle(0, 0, hn, hn), c);
        sb.Draw(tex, RR(x2, y, r, r), new Rectangle(hn, 0, hn, hn), c);
        sb.Draw(tex, RR(x, y2, r, r), new Rectangle(0, hn, hn, hn), c);
        sb.Draw(tex, RR(x2, y2, r, r), new Rectangle(hn, hn, hn, hn), c);
        sb.Draw(tex, RR(x + r, y, w - 2 * r, r), new Rectangle(hn, 0, 1, hn), c);
        sb.Draw(tex, RR(x + r, y2, w - 2 * r, r), new Rectangle(hn, hn, 1, hn), c);
        sb.Draw(tex, RR(x, y + r, r, h - 2 * r), new Rectangle(0, hn, hn, 1), c);
        sb.Draw(tex, RR(x2, y + r, r, h - 2 * r), new Rectangle(hn, hn, hn, 1), c);
        sb.Draw(tex, RR(x + r, y + r, w - 2 * r, h - 2 * r), new Rectangle(hn, hn, 1, 1), c);
    }
    void Round(float x, float y, float w, float h, float r, Color c) { Nine(circle, x, y, w, h, r, c); }
    void Shadow(float x, float y, float w, float h, float r, float spread, Color c) { Nine(shadow, x - spread, y - spread + spread * 0.35f, w + 2 * spread, h + 2 * spread, r + spread, c); }
    void Circle(float cx, float cy, float rad, Color c) { sb.Draw(circle, RR(cx - rad, cy - rad, rad * 2, rad * 2), c); }
    void Logo(float x, float y, float h, Color c)
    {
        if (logo == null) return;
        sb.Draw(logo, new Vector2(x, y), null, c, 0, Vector2.Zero, h / logo.Height, SpriteEffects.None, 0);
    }
    float LogoW(float h) { return logo == null ? 0 : h * logo.Width / logo.Height; }

    void Star(float cx, float cy, float r, Color c)
    {
        for (int i = 0; i < 5; i++)
        {
            float ang = -MathHelper.PiOver2 + i * MathHelper.TwoPi / 5;
            sb.Draw(white, new Vector2(cx, cy), null, c, ang, new Vector2(0, 0.5f), new Vector2(r, r * 0.42f), SpriteEffects.None, 0);
        }
        Circle(cx, cy, r * 0.38f, c);
    }

    static Color Mix(Color a, Color b, float t)
    {
        t = MathHelper.Clamp(t, 0, 1);
        return new Color((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), (byte)(a.A + (b.A - a.A) * t));
    }

    void Keycap(string key, string label, ref float x, float y, float alpha)
    {
        float px = 14 * U;
        float kw = TextW(key, px) + 14 * U;
        Round(x, y, kw, 24 * U, 6 * U, new Color(255, 255, 255) * (0.09f * alpha));
        Text(key, x + 7 * U, y + 4 * U, px, TextHi * alpha);
        x += kw + 7 * U;
        Text(label, x, y + 4 * U, px, TextLo * alpha);
        x += TextW(label, px) + 18 * U;
    }

    // ---------- draw ----------
    RasterizerState scissorRs;

    public override void Draw(GameTime gameTime)
    {
        try
        {
            if (font == null)
            {
                font = R.SG("CharlieWin.Game1", "font") as SpriteFont;
                if (font != null && font.Characters != null) fontChars = new HashSet<char>(font.Characters);
            }
            if (font != null && sb != null)
            {
                GraphicsDevice.SetRenderTarget(null);
                Vector2 bb = BackBufferSize();
                GraphicsDevice.Viewport = new Viewport(0, 0, (int)bb.X, (int)bb.Y);
                TakePhotoIfAsked();
                DrawAll(bb.X, bb.Y);
            }
        }
        catch (Exception e) { LogOnce("draw: " + e); try { sb.End(); } catch { } }
        CountFrame();
        try { BoostGodHp(); } catch (Exception e) { LogOnce("god: " + e.Message); }
        base.Draw(gameTime);
    }



    void BeginNormal() { sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone); }

    void DrawAll(float W, float H)
    {
        float e = EaseOut(openT);
        DoLayout(W, H, (1 - e) * 36 * H / 1080f);
        BeginNormal();
        if (openT <= 0.001f && !photo) DrawClosedOverlay(W, H);
        if (openT > 0.001f) DrawPanel(W, H, e);
        DrawExtras(W, H);
        DrawToasts(W, H);
        bool menuCur = (open && openT > 0.05f && !padActive && !numOpen) || newsOpen;
        if (menuCur) { if (sCursor) DrawCursor(newsOpen ? EaseOut(newsT) : EaseOut(openT)); }
        else if (gameCurA > 0.01f && introT < 0) DrawCursor(gameCurA);      // on the game's own menus
        if (introT >= 0) DrawIntro(W, H);
        else if (!introStarted && sIntro) Rect(0, 0, W, H, Color.Black);   // a split second while the intro sound gets built
        sb.End();
#if TESTBUILD
        IntroTestShot();
#endif
    }

    void DrawClosedOverlay(float W, float H)
    {
        float u = H / 1080f;
        float x = 22 * u, y = 22 * u;
        if (hintTime > 0)
        {
            float a = MathHelper.Clamp(hintTime / 1.5f, 0, 1) * MathHelper.Clamp((30f - hintTime) * 2, 0, 1);
            string s = "Mod menu ready";
            string k = KeyName(MenuKey);
            float px = 17 * u;
            float lw = LogoW(26 * u);
            float w = 18 * u + (lw > 0 ? lw + 12 * u : 0) + TextW(s, px) + 12 * u + TextW(k, 15 * u) + 14 * u + 12 * u;
            Shadow(x, y, w, 44 * u, 22 * u, 14 * u, Color.Black * (0.5f * a));
            Round(x, y, w, 44 * u, 22 * u, PanelBg * (0.94f * a));
            Logo(x + 18 * u, y + 9 * u, 26 * u, Accent * a);
            float tx = x + 18 * u + (lw > 0 ? lw + 12 * u : 0);
            Text(s, tx, y + 12 * u, px, TextHi * a);
            float kx = tx + TextW(s, px) + 12 * u;
            Round(kx, y + 10 * u, TextW(k, 15 * u) + 14 * u, 24 * u, 6 * u, Accent * (0.95f * a));
            Text(k, kx + 7 * u, y + 13 * u, 15 * u, Ink * a);
            return;
        }
        if (sBadge && !sCheatList)
        {
            List<string> act = ActiveCheats();
            if (act.Count == 0) return;
            string s = string.Join("   ", act.ToArray());
            float px = 14 * u;
            float lw = LogoW(18 * u);
            float w = TextW(s, px) + (lw > 0 ? lw + 10 * u : 0) + 30 * u;
            float bx = W - w - 22 * u;
            Round(bx, y, w, 32 * u, 16 * u, PanelBg * 0.8f);
            Logo(bx + 14 * u, y + 7 * u, 18 * u, Accent * (0.8f + 0.2f * (float)Math.Sin(time * 3)));
            Text(s, bx + 14 * u + (lw > 0 ? lw + 10 * u : 0), y + 8 * u, px, TextMid);
        }
    }

    void DrawPanel(float W, float H, float a)
    {
        Rect(0, 0, W, H, Color.Black * (0.5f * a));

        float rad = 22 * U;
        Shadow(panel.X, panel.Y, panel.W, panel.H, rad, 40 * U, Color.Black * (0.6f * a));
        Round(panel.X, panel.Y, panel.W, panel.H, rad, PanelBg * (0.97f * a));
        Round(side.X, side.Y, side.W + rad, side.H, rad, SideBg * a);
        Rect(content.X, content.Y, rad * 2, content.H, PanelBg * a);
        Rect(content.X, content.Y + 20 * U, 1, content.H - 40 * U, new Color(255, 255, 255) * (0.05f * a));
        Nine(shadow, side.X - 120 * U, side.Y - 140 * U, 380 * U, 320 * U, 160 * U, Accent * (0.07f * a));

        // faint logo watermark in the content area
        if (logo != null)
        {
            float wh = content.H * 0.7f;
            Logo(content.Right - LogoW(wh) * 0.8f, content.Bottom - wh * 0.9f, wh, Color.White * (0.025f * a));
        }

        // brand
        float lh = 64 * U;
        float bx = side.X + 26 * U;
        if (logo != null) { Logo(side.X + 22 * U, side.Y + 26 * U, lh, Accent * a); bx = side.X + 22 * U + LogoW(lh) + 14 * U; }
        Text("CHARLIE", bx, side.Y + 30 * U, 24 * U, TextHi * a);
        Text("MURDER", bx, side.Y + 54 * U, 24 * U, TextMid * a);
        Round(bx, side.Y + 84 * U, TextW("MOD MENU", 11 * U) + 16 * U, 20 * U, 10 * U, Accent * (0.95f * a));
        Text("MOD MENU", bx + 8 * U, side.Y + 87 * U, 11 * U, Ink * a);

        // tabs
        List<int> vis = VisiblePages();
        float hy = TabYf(tabHL);
        foreach (KeyValuePair<float, string> gh in groupHdrs)
        {
            Text(gh.Value, side.X + 30 * U, gh.Key + 4 * U, 12 * U, TextMid * (0.8f * a));
            float gw = TextW(gh.Value, 12 * U);
            Rect(side.X + 38 * U + gw, gh.Key + 11 * U, side.W - 66 * U - gw, Math.Max(1, U), new Color(255, 255, 255) * (0.07f * a));
        }
        Round(side.X + 14 * U, hy, side.W - 28 * U, tabH - 4 * U, 10 * U, Accent * (0.12f * a));
        Round(side.X + 14 * U, hy + tabH * 0.25f, 4 * U, tabH * 0.5f - 4 * U, 2 * U, Accent * a);
        for (int i = 0; i < vis.Count; i++)
        {
            int pi = vis[i];
            RectF tr = new RectF(side.X + 14 * U, TabY(i), side.W - 28 * U, tabH - 4 * U);
            float fs = Math.Min(18 * U, tr.H * 0.72f);
            bool hov = tr.Contains(mouse) && open && ctxItem == null;
            if (hov && pi != page) Round(tr.X, tr.Y, tr.W, tr.H, 12 * U, new Color(255, 255, 255) * (0.04f * a));
            Color dc = pi == page ? Accent : (hov ? TextMid : TextLo);
            if (pages[pi].Title == "Favorites") Star(tr.X + 24 * U, tr.Y + tr.H / 2, 7 * U, dc * a);
            else Circle(tr.X + 24 * U, tr.Y + tr.H / 2, 4 * U, dc * a);
            Text(pages[pi].Title, tr.X + 42 * U, tr.Y + tr.H / 2 - fs * 0.56f, fs, (pi == page || hov ? TextHi : TextMid) * a);
            if (pages[pi].Title == "Favorites" && favorites.Count > 0)
            {
                string n = favorites.Count.ToString();
                float nw = TextW(n, 12 * U) + 14 * U;
                Round(tr.Right - nw - 8 * U, tr.Y + tr.H / 2 - 10 * U, nw, 20 * U, 10 * U, new Color(255, 255, 255) * (0.08f * a));
                Text(n, tr.Right - nw - 1 * U, tr.Y + tr.H / 2 - 7 * U, 12 * U, TextMid * a);
            }
        }
        {
            RectF lr = ScLinkRect();
            bool hot = lr.Contains(mouse) && open && ctxItem == null;
            Round(lr.X, lr.Y, lr.W, lr.H, 10 * U, new Color(255, 255, 255) * ((hot ? 0.10f : 0.05f) * a));
            float ax = pfp != null ? 46 * U : 12 * U;
            if (pfp != null) Avatar(lr.X + 24 * U, lr.Y + lr.H / 2, 15 * U, a);
            Text("by qtjw", lr.X + ax, lr.Y + 7 * U, 13 * U, TextMid * a);
            Text(CREDIT_SC_SHORT, lr.X + ax, lr.Y + 25 * U, 13 * U, (hot ? TextHi : TextLo) * a);
            Text(VERSION + "   " + (updTag != null ? "update " + updTag + " is out!" : KeyName(MenuKey) + " to close"), side.X + 26 * U, side.Bottom - 30 * U, 12 * U, (updTag != null ? TextHi : TextLo) * a);
        }

        // page header
        Page p = Cur();
        Text(p.Title, content.X + 30 * U, content.Y + 26 * U, 34 * U, TextHi * a);
        if (netRoleNow != 0) Tag(netRoleNow == 1 ? "ONLINE  -  you're the host" : "ONLINE  -  not the host", content.X + 46 * U + TextW(p.Title, 34 * U), content.Y + 44 * U - rowH / 2, a);
        if (!string.IsNullOrEmpty(p.Note)) TextFit(p.Note, content.X + 31 * U, content.Y + 68 * U, 15 * U, TextLo * a, (p.Searchable ? searchR.X - 20 * U : content.Right - 30 * U) - (content.X + 31 * U));

        if (p.Searchable && p.Items != null)
        {
            bool active = p.Search.Length > 0;
            Color field = new Color(28, 28, 28);
            Round(searchR.X - 1, searchR.Y - 1, searchR.W + 2, searchR.H + 2, 21 * U, (active ? Accent * 0.7f : new Color(255, 255, 255) * 0.08f) * a);
            Round(searchR.X, searchR.Y, searchR.W, searchR.H, 20 * U, field * a);
            float mx = searchR.X + 22 * U, my = searchR.Y + searchR.H / 2 - 1 * U;
            Circle(mx, my, 7 * U, TextLo * a); Circle(mx, my, 5 * U, field * a);
            sb.Draw(white, new Vector2(mx + 4 * U, my + 4 * U), null, TextLo * a, MathHelper.PiOver4, Vector2.Zero, new Vector2(6 * U, 2 * U), SpriteEffects.None, 0);
            if (active)
            {
                Text(p.Search, searchR.X + 40 * U, searchR.Y + 11 * U, 17 * U, TextHi * a);
                if ((time * 2) % 2 < 1.2f) Rect(searchR.X + 41 * U + TextW(p.Search, 17 * U), searchR.Y + 11 * U, 2 * U, 20 * U, Accent * a);
                float cx = searchR.Right - 20 * U, cy = searchR.Y + searchR.H / 2;
                Circle(cx, cy, 9 * U, new Color(255, 255, 255) * (0.1f * a));
                Text("x", cx - TextW("x", 14 * U) / 2, cy - 9 * U, 14 * U, TextMid * a);
            }
            else Text("Type to search...", searchR.X + 40 * U, searchR.Y + 11 * U, 17 * U, TextLo * a);
        }

        // list (clipped)
        sb.End();
        Rectangle sc = RR(listR.X - 6 * U, listR.Y, listR.W + 30 * U, listR.H);
        sc = Rectangle.Intersect(sc, new Rectangle(0, 0, (int)W, (int)H));
        if (scissorRs == null) scissorRs = new RasterizerState { CullMode = CullMode.None, ScissorTestEnable = true };
        GraphicsDevice.ScissorRectangle = sc;
        sb.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, scissorRs);
        iconQ.Clear();
        DrawList(p, a);
        sb.End();
        if (iconQ.Count > 0)
        {
            // the game's own art is drawn the way the game draws it (non-premultiplied alpha), or it gets white boxes around it
            sb.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.LinearClamp, DepthStencilState.None, scissorRs);
            foreach (KeyValuePair<MenuItem, Vector4> q in iconQ) q.Key.Icon(q.Value.X, q.Value.Y, q.Value.Z, q.Value.W);
            sb.End();
        }
        BeginNormal();

        int itemsCount = 0; foreach (MenuItem it in p.View) if (!it.Header) itemsCount++;
        if (p.Items != null && p.View.Count > visibleRows)
        {
            string cnt = itemsCount + " items";
            Text(cnt, content.Right - 30 * U - TextW(cnt, 13 * U), listR.Y - 26 * U, 13 * U, TextLo * a);
        }
        float fy = content.Bottom - 44 * U;
        Rect(content.X + 26 * U, fy - 14 * U, content.W - 52 * U, 1, new Color(255, 255, 255) * (0.06f * a));
        float kx = content.X + 30 * U;
        if (padActive)
        {
            Keycap("A", "do it", ref kx, fy, a);
            Keycap("B", "back", ref kx, fy, a);
            Keycap("LB / RB", "page", ref kx, fy, a);
            Keycap("X", "favorite", ref kx, fy, a);
            Keycap("Y", "more", ref kx, fy, a);
        }
        else
        {
            Keycap("Click", "do it", ref kx, fy, a);
            Keycap("Right-click", "favorite / hide / hotkey", ref kx, fy, a);
            Keycap("Tab", "page", ref kx, fy, a);
            if (p.Searchable) Keycap("A-Z", "search", ref kx, fy, a);
        }

        DrawContextMenu(a);
        DrawBindOverlay(W, H, a);
    }

    List<KeyValuePair<MenuItem, Vector4>> iconQ = new List<KeyValuePair<MenuItem, Vector4>>();
    void DrawList(Page p, float a)
    {
        if (p.Items == null)
        {
            Text(p.Error ?? "Loading...", listR.X + 6 * U, listR.Y + 10 * U, 19 * U, TextMid * a);
            return;
        }
        if (p.View.Count == 0)
        {
            string empty = p.Search.Length > 0 ? "Nothing matches \"" + p.Search + "\"" :
                (p.Dynamic ? "No favorites yet. Right-click any cheat and pick 'Add to favorites'." : "Everything here is hidden. Settings > Unhide everything.");
            Text(empty, listR.X + 6 * U, listR.Y + 10 * U, 18 * U, TextLo * a);
            return;
        }

        if (selHL < 0) selHL = p.Sel; else selHL = Approach(selHL, p.Sel, 22f, 1f / 60f);
        float hy = listR.Y + selHL * rowH - p.Scroll;
        Round(listR.X, hy + 3 * U, listR.W, rowH - 6 * U, 14 * U, Accent * (0.12f * a));
        Round(listR.X, hy + 15 * U, 4 * U, rowH - 30 * U, 2 * U, Accent * a);

        int first = Math.Max(0, (int)(p.Scroll / rowH) - 1);
        int last = Math.Min(p.View.Count - 1, (int)((p.Scroll + listR.H) / rowH) + 1);
        RectF track = SliderTrack();
        for (int i = first; i <= last; i++)
        {
            MenuItem it = p.View[i];
            float y = listR.Y + i * rowH - p.Scroll;
            if (it.Header)
            {
                string hl = it.Label.ToUpperInvariant();
                float hw = TextW(hl, 13 * U);
                Text(hl, listR.X + 8 * U, y + rowH - 26 * U, 13 * U, TextLo * a);
                Rect(listR.X + 18 * U + hw, y + rowH - 18 * U, listR.W - 30 * U - hw, 1, new Color(255, 255, 255) * (0.06f * a));
                continue;
            }
            bool hov = open && ctxItem == null && listR.Contains(mouse) && mouse.Y >= y && mouse.Y < y + rowH;
            it.hoverA = Approach(it.hoverA, hov ? 1 : 0, 20f, 1f / 60f);
            if (it.hoverA > 0.01f && i != p.Sel) Round(listR.X, y + 3 * U, listR.W, rowH - 6 * U, 14 * U, new Color(255, 255, 255) * (0.045f * it.hoverA * a));
            if (it.flashA > 0.01f) Round(listR.X, y + 3 * U, listR.W, rowH - 6 * U, 14 * U, Accent * (0.3f * it.flashA * a));

            bool sel = i == p.Sel;
            bool isHidden = it.Key != null && hidden.Contains(it.Key);
            float ia = isHidden ? 0.4f : 1f;
            float tx = listR.X + 22 * U + (sel ? 4 * U : 0);
            if (it.Key != null && favorites.Contains(it.Key) && !p.Dynamic) { Star(tx + 7 * U, y + rowH / 2, 6 * U, TextMid * (a * ia)); tx += 22 * U; }
            if (it.Icon != null && sItemPics)
            {
                float ib = rowH - 16 * U;          // leaves a gap above and below so rows don't touch
                iconQ.Add(new KeyValuePair<MenuItem, Vector4>(it, new Vector4(tx + ib * 0.75f, y + rowH / 2, ib, a * ia)));
                tx += ib * 1.5f + 22 * U;
            }
            float rightW = it.IsSlider ? 360 * U : (it.IsOn != null ? 90 * U : 150 * U);
            float maxLabel = listR.W - rightW - (tx - listR.X) - 40 * U;
            TextFit(it.Label, tx, y + rowH / 2 - 11 * U, 20 * U, (sel ? TextHi : Mix(TextMid, TextHi, it.hoverA)) * (a * ia), maxLabel);
            float lx = tx + Math.Min(TextW(it.Label, 20 * U), maxLabel) + 12 * U;

            if (p.Dynamic && it.PageTitle != null) lx = Tag(it.PageTitle, lx, y, a);
            Keys hk = it.Key != null ? HotkeyFor(it.Key) : Keys.None;
            if (hk != Keys.None) lx = Tag(KeyName(hk), lx, y, a);
            if (isHidden) lx = Tag("hidden", lx, y, a);
            if (it.HostOnly && netRoleNow == 2) { lx = Tag("host only", lx, y, a); ia *= 0.45f; }

            float rx = listR.Right - 18 * U;
            if (it.IsOn != null)
            {
                float sw = 52 * U, sh = 28 * U;
                float sx = rx - sw, sy = y + (rowH - sh) / 2;
                Round(sx, sy, sw, sh, sh / 2, Mix(Track, Accent, it.onA) * (a * ia));
                float kx = sx + 3 * U + it.onA * (sw - sh);
                float kr = (sh - 6 * U) / 2;
                Circle(kx + kr, sy + sh / 2 + 1 * U, kr + 1 * U, Color.Black * (0.25f * a));
                Circle(kx + kr, sy + sh / 2, kr, Mix(new Color(230, 230, 230), Ink, it.onA) * (a * ia));
            }
            else if (it.IsSlider)
            {
                float v = it.Get();
                float f = (v - it.Min) / (it.Max - it.Min);
                float ty = y + rowH / 2 - track.H / 2;
                Round(track.X, ty, track.W, track.H, track.H / 2, Track * a);
                Round(track.X, ty, Math.Max(track.H, track.W * f), track.H, track.H / 2, Accent * a);
                float kr = (draggingSlider && dragItem == it ? 11 : 9) * U;
                Circle(track.X + track.W * f, ty + track.H / 2 + 1 * U, kr + 2 * U, Color.Black * (0.45f * a));
                Circle(track.X + track.W * f, ty + track.H / 2, kr, Color.White * a);
                Circle(track.X + track.W * f, ty + track.H / 2, kr * 0.35f, Track * a);
                string vs = it.Fmt(v);
                Text(vs, rx - TextW(vs, 17 * U), y + rowH / 2 - 10 * U, 17 * U, TextHi * a);
            }
            else if (it.Value != null)
            {
                string vs = "?"; try { vs = it.Value(); } catch { }
                float vw = TextW(vs, 15 * U) + 34 * U;
                Round(rx - vw, y + rowH / 2 - 14 * U, vw, 28 * U, 14 * U, new Color(255, 255, 255) * (0.08f * a));
                Circle(rx - vw + 14 * U, y + rowH / 2, 4 * U, Accent * a);
                Text(vs, rx - vw + 24 * U, y + rowH / 2 - 9 * U, 15 * U, TextHi * a);
            }
            else
            {
                float ga = Math.Max(sel ? 1f : 0f, it.hoverA);
                string go = "RUN";
                float gw = TextW(go, 13 * U) + 22 * U;
                Round(rx - gw, y + rowH / 2 - 13 * U, gw, 26 * U, 13 * U, Mix(new Color(255, 255, 255) * 0.06f, Accent, ga) * (a * ia));
                Text(go, rx - gw + 11 * U, y + rowH / 2 - 8 * U, 13 * U, Mix(TextLo, Ink, ga) * (a * ia));
            }
        }

        float contentH = p.View.Count * rowH;
        if (contentH > listR.H)
        {
            Round(scrollR.X, scrollR.Y, scrollR.W, scrollR.H, scrollR.W / 2, new Color(255, 255, 255) * (0.05f * a));
            float th = Math.Max(40 * U, listR.H * listR.H / contentH);
            float ty = scrollR.Y + (listR.H - th) * (p.Scroll / (contentH - listR.H));
            bool hot = draggingScroll || new RectF(scrollR.X - 8 * U, scrollR.Y, scrollR.W + 16 * U, scrollR.H).Contains(mouse);
            Round(scrollR.X, ty, scrollR.W, th, scrollR.W / 2, (hot ? Accent : new Color(255, 255, 255) * 0.25f) * a);
        }
    }

    float Tag(string t, float x, float y, float a)
    {
        float px = 12 * U;
        float w = TextW(t, px) + 14 * U;
        Round(x, y + rowH / 2 - 10 * U, w, 20 * U, 6 * U, new Color(255, 255, 255) * (0.08f * a));
        Text(t, x + 7 * U, y + rowH / 2 - 7 * U, px, TextMid * a);
        return x + w + 6 * U;
    }

    void DrawContextMenu(float a)
    {
        if (ctxT < 0.01f || ctxItem == null) return;
        List<KeyValuePair<string, Action>> opts = CtxOptions(ctxItem);
        if (opts.Count == 0) return;
        float e = EaseOut(ctxT) * a;
        RectF box = CtxBox(opts.Count);
        float dy = (1 - e) * -8 * U;
        Shadow(box.X, box.Y + dy, box.W, box.H, 14 * U, 22 * U, Color.Black * (0.55f * e));
        Round(box.X - 1, box.Y + dy - 1, box.W + 2, box.H + 2, 15 * U, new Color(255, 255, 255) * (0.1f * e));
        Round(box.X, box.Y + dy, box.W, box.H, 14 * U, new Color(24, 24, 24) * e);
        for (int i = 0; i < opts.Count; i++)
        {
            RectF r = new RectF(box.X + 8 * U, box.Y + dy + 8 * U + i * 40 * U, box.W - 16 * U, 40 * U);
            bool hot = i == ctxKeySel;
            if (hot) Round(r.X, r.Y + 2 * U, r.W, r.H - 4 * U, 10 * U, new Color(255, 255, 255) * (0.08f * e));
            Text(opts[i].Key, r.X + 14 * U, r.Y + 10 * U, 17 * U, (hot ? TextHi : TextMid) * e);
        }
    }

    void DrawBindOverlay(float W, float H, float a)
    {
        if (bindT < 0.01f) return;
        float e = EaseOut(bindT) * a;
        Rect(0, 0, W, H, Color.Black * (0.55f * e));
        float w = 540 * U, h = 190 * U;
        float x = (W - w) / 2, y = (H - h) / 2 + (1 - e) * 20 * U;
        Shadow(x, y, w, h, 20 * U, 30 * U, Color.Black * (0.6f * e));
        Round(x, y, w, h, 20 * U, new Color(20, 20, 20) * e);
        Logo(x + 26 * U, y + 26 * U, 40 * U, Accent * e);
        Text("Press a key", x + 26 * U + (logo != null ? LogoW(40 * U) + 14 * U : 0), y + 30 * U, 28 * U, TextHi * e);
        string nm = bindItem != null ? bindItem.Label : "";
        TextFit("for: " + nm, x + 26 * U, y + 86 * U, 17 * U, TextMid * e, w - 52 * U);
        Text(bindSetter != null && bindAllowOff ? "Any key works.  Backspace = turn it off" : "Any key works", x + 26 * U, y + 118 * U, 14 * U, TextLo * e);
        Text("Esc to cancel", x + 26 * U, y + 146 * U, 14 * U, TextLo * e);
        float pulse = 0.5f + 0.5f * (float)Math.Sin(time * 5);
        Circle(x + w - 34 * U, y + 40 * U, 7 * U, Accent * (e * (0.4f + 0.6f * pulse)));
    }

    void DrawToasts(float W, float H)
    {
        float u = H / 1080f;
        float y = H - 40 * u;
        for (int i = toasts.Count - 1; i >= 0; i--)
        {
            Toast t = toasts[i];
            float inT = EaseOut(t.Age / 0.28f);
            float outT = MathHelper.Clamp((t.Life - t.Age) / 0.35f, 0, 1);
            float a = inT * outT;
            float px = 17 * u;
            float lw = logo != null ? LogoW(22 * u) : 10 * u;
            float w = TextW(t.Text, px) + lw + 50 * u, h = 44 * u;
            float x = (W - w) / 2;
            float yy = y - h + (1 - inT) * 24 * u;
            Color dot = (t.Good ? Accent : new Color(120, 120, 120)) * a;
            Shadow(x, yy, w, h, h / 2, 16 * u, Color.Black * (0.45f * a));
            Round(x, yy, w, h, h / 2, new Color(22, 22, 22) * (0.97f * a));
            if (logo != null) Logo(x + 18 * u, yy + 11 * u, 22 * u, dot);
            else Circle(x + 23 * u, yy + h / 2, 5 * u, dot);
            Text(t.Text, x + 18 * u + lw + 14 * u, yy + 12 * u, px, TextHi * a);
            y -= (h + 10 * u) * a;
        }
    }
}
