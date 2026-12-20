// Charlie Murder Mod Menu v4 - extra features:
// controller, emotes, players 2-4, revive, damage sliders, chaos / horde / boss rush,
// mod save + backups, exact values, spawn amount / at mouse, quick wheel, HUD overlays,
// update check and what's-new popup.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

partial class ModMenu
{
    const string VERSION = "v9";
    const int VERSION_NUM = 9;
    const string REPO_URL = "https://github.com/JW66600/Charlie-Murder-Mod-Menu";
    const string REPO_API = "https://api.github.com/repos/JW66600/Charlie-Murder-Mod-Menu/releases/latest";

    static readonly string[] NEWS = {
        "Pictures next to weapons, gear, food, drinks, relics and enemies",
        "Fixed the crash when a controller is plugged in",
        "   (it crashed when the menu opened during a button prompt)",
        "Works properly online: the host can do everything and it syncs,",
        "   other players get 'host only' tags on world stuff",
        "(v8) Demon shriek + new gun sounds in the intro"
    };

    // ---------- extra settings ----------
    bool sModSave = false, sUpdates = true, sFps = false, sTimer = false, sKills = false, sCheatList = false, sEmotes = true, sPad = true, sMidTp = false, sItemPics = true;
    int sWaveKey = (int)Keys.G, sHoorayKey = (int)Keys.H, sShrugKey = (int)Keys.N, sWheelKey = (int)Keys.C, lastVer = 0, hordeBest = 0;
    HashSet<int> learnedBoss = new HashSet<int>(), learnedNotBoss = new HashSet<int>();
    static readonly Keys[] FreeKeys = { Keys.G, Keys.H, Keys.N, Keys.T, Keys.Y, Keys.B, Keys.V, Keys.C, Keys.M, Keys.P, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0 };

    Keys FreeKey(int i) { return i <= 0 ? Keys.None : (Keys)i; }
    static int OldKey(int i) { return i < 0 || i >= FreeKeys.Length ? 0 : (int)FreeKeys[i]; }
    string FreeKeyName(int i) { return KeyName(FreeKey(i)); }

    static string JoinInts(IEnumerable<int> l) { List<string> s = new List<string>(); foreach (int i in l) s.Add(i.ToString()); return string.Join(",", s.ToArray()); }
    static HashSet<int> SplitInts(string v) { HashSet<int> h = new HashSet<int>(); foreach (string x in v.Split(',')) { int n; if (int.TryParse(x, out n)) h.Add(n); } return h; }

    bool LoadExtra(string k, string v)
    {
        int n;
        switch (k)
        {
            case "modsave": sModSave = v == "1"; return true;
            case "updates": sUpdates = v == "1"; return true;
            case "autobackup": sAutoBackup = v == "1"; return true;
            case "fps": sFps = v == "1"; return true;
            case "timer": sTimer = v == "1"; return true;
            case "kills": sKills = v == "1"; return true;
            case "cheatlist": sCheatList = v == "1"; return true;
            case "emotes": sEmotes = v == "1"; return true;
            case "pad": sPad = v == "1"; return true;
            case "midtp": sMidTp = v == "1"; return true;
            case "wavekey": if (int.TryParse(v, out n)) sWaveKey = OldKey(n); return true;
            case "hooraykey": if (int.TryParse(v, out n)) sHoorayKey = OldKey(n); return true;
            case "shrugkey": if (int.TryParse(v, out n)) sShrugKey = OldKey(n); return true;
            case "wheelkey": if (int.TryParse(v, out n)) sWheelKey = OldKey(n); return true;
            case "k_wave": if (int.TryParse(v, out n)) sWaveKey = n; return true;
            case "k_hooray": if (int.TryParse(v, out n)) sHoorayKey = n; return true;
            case "k_shrug": if (int.TryParse(v, out n)) sShrugKey = n; return true;
            case "k_wheel": if (int.TryParse(v, out n)) sWheelKey = n; return true;
            case "k_photo": if (int.TryParse(v, out n)) sPhotoKey = n; return true;
            case "lastver": if (int.TryParse(v, out n)) lastVer = n; return true;
            case "hordebest": if (int.TryParse(v, out n)) hordeBest = n; return true;
            case "bosses": learnedBoss = SplitInts(v); return true;
            case "notbosses": learnedNotBoss = SplitInts(v); return true;
        }
        return false;
    }

    void SaveExtra(StringBuilder b)
    {
        b.Append("modsave=" + (sModSave ? 1 : 0) + "\n");
        b.Append("updates=" + (sUpdates ? 1 : 0) + "\n");
        b.Append("autobackup=" + (sAutoBackup ? 1 : 0) + "\n");
        b.Append("fps=" + (sFps ? 1 : 0) + "\n");
        b.Append("timer=" + (sTimer ? 1 : 0) + "\n");
        b.Append("kills=" + (sKills ? 1 : 0) + "\n");
        b.Append("cheatlist=" + (sCheatList ? 1 : 0) + "\n");
        b.Append("emotes=" + (sEmotes ? 1 : 0) + "\n");
        b.Append("pad=" + (sPad ? 1 : 0) + "\n");
        b.Append("midtp=" + (sMidTp ? 1 : 0) + "\n");
        b.Append("k_wave=" + sWaveKey + "\n");
        b.Append("k_hooray=" + sHoorayKey + "\n");
        b.Append("k_shrug=" + sShrugKey + "\n");
        b.Append("k_wheel=" + sWheelKey + "\n");
        b.Append("k_photo=" + sPhotoKey + "\n");
        b.Append("lastver=" + lastVer + "\n");
        b.Append("hordebest=" + hordeBest + "\n");
        b.Append("bosses=" + JoinInts(learnedBoss) + "\n");
        b.Append("notbosses=" + JoinInts(learnedNotBoss) + "\n");
    }

    // ---------- names ----------
    static string Pretty(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        s = s.Replace('_', ' ').Trim();
        if (s.ToLowerInvariant() != s) return s;
        StringBuilder b = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (char.IsDigit(c) && i > 0 && !char.IsDigit(s[i - 1]) && s[i - 1] != ' ') b.Append(' ');
            b.Append(i == 0 || s[i - 1] == ' ' ? char.ToUpperInvariant(c) : c);
        }
        return b.ToString();
    }

    static readonly Dictionary<string, string> NiceNames = new Dictionary<string, string> {
        {"internet","The Internet"},{"pdemo1","Demo Level"},{"livedevil0","Live Devil 1"},{"livedevil1","Live Devil 2"},
        {"evilstreet","Evil Street"},{"fastfood","Fast Food"},{"cdshop","CD Shop"},{"groceryfront","Grocery Store (front)"},
        {"grocerywarein","Grocery Store (warehouse)"},{"homehall","Home Hall"},{"barfront","Bar (outside)"},{"dyeshop","Dye Shop"},
        {"tatshop","Tattoo Shop"},{"castletat","Castle Tattoo Shop"},{"malltat","Mall Tattoo Shop"},{"cavetat","Cave Tattoo Shop"},
        {"shiptat","Ship Tattoo Shop"},{"beachcliffs","Beach Cliffs"},{"castletop","Castle Top"},{"castleboat1","Castle Boat 1"},
        {"castleboat3","Castle Boat 3"},{"barnring","Barn Ring"},{"woodruins","Wood Ruins"},{"woodshame0","Wood Shame 1"},
        {"woodshame4","Wood Shame 2"},{"asylum4","Asylum"},{"asylumyard","Asylum Yard"},{"oceanin","Ocean"},{"ship0","Ship"},
        {"flesh0","Flesh"},{"hell1","Hell"},{"cem","Cemetery"},{"brooms","Broom Closet"},
        {"zomcop","Zombie Cop"},{"elitezom","Elite Zombie"},{"elitehockey","Elite Hockey"},{"eliteswampie","Elite Swampie"},
        {"witchdoctor","Witch Doctor"},{"darkpriest","Dark Priest"},{"mortighost","Morti Ghost"},{"impstool","Imp Stool"},
        {"darkphantom","Dark Phantom"},{"dollspider","Doll Spider"},{"zombienurse","Zombie Nurse"},{"vampbabe","Vamp Babe"},
        {"fleshbeast","Flesh Beast"},{"bossvan","Boss Van"},{"landshark","Land Shark"},{"jellymech","Jelly Mech"},
        {"fpirate","Flying Pirate"},{"eggsuit","Egg Suit"},{"bodypile","Body Pile"},
    };
    static string Nice(string s) { string n; return NiceNames.TryGetValue(s, out n) ? n : Pretty(s); }

    static readonly string[][] MapGroups = {
        new[] { "Town & streets", "alley", "evilstreet", "park", "pets", "construction", "burned", "homehall", "church", "fastfood", "coffee", "cdshop", "dyeshop", "groceryfront", "grocerywarein", "mall", "hotel", "brooms" },
        new[] { "Bars, clubs & shows", "bar", "barfront", "club", "opera", "ring", "battle", "mashup", "livedevil0", "livedevil1", "birdemic" },
        new[] { "Tattoo shops", "tatshop", "castletat", "malltat", "cavetat", "shiptat" },
        new[] { "Spooky places", "cem", "asylum4", "asylumyard", "sewer", "cave", "flesh0", "hell1", "cult", "sawed" },
        new[] { "Woods & farm", "forest", "woodruins", "woodshame0", "woodshame4", "barnring" },
        new[] { "Beach & sea", "beach", "beachcliffs", "surf", "oceanin", "ship0", "moat" },
        new[] { "Castle", "castle", "castle2", "castletop", "castleboat1", "castleboat3", "fortress", "dojo" },
    };

    static readonly HashSet<string> GuessBosses = new HashSet<string> { "jellymech", "scarecrow", "boatman", "landshark", "ogre", "mother", "beastie",
        "witchdoctor", "brainder", "darkpriest", "tepes", "circe", "baal", "slender", "butcher", "vlad", "fleshbeast", "smockula", "mermer",
        "mortighost", "guts", "burger", "darkphantom" };
    static readonly HashSet<string> NoSpawnPool = new HashSet<string> { "bodypile", "bus", "bossvan", "idol" };

    List<string> enemyNames;
    List<string> EnemyNames() { if (enemyNames == null) enemyNames = DebugNames(2); return enemyNames; }
    bool IsBossIdx(int i)
    {
        if (learnedBoss.Contains(i)) return true;
        if (learnedNotBoss.Contains(i)) return false;
        List<string> n = EnemyNames();
        return i < n.Count && GuessBosses.Contains(n[i]);
    }
    List<int> BossList()
    {
        List<int> l = new List<int>(); List<string> n = EnemyNames();
        for (int i = 0; i < n.Count; i++) if (IsBossIdx(i) && !NoSpawnPool.Contains(n[i])) l.Add(i);
        return l;
    }
    List<int> RegularEnemies()
    {
        List<int> l = new List<int>(); List<string> n = EnemyNames();
        for (int i = 0; i < n.Count; i++) if (!IsBossIdx(i) && !NoSpawnPool.Contains(n[i])) l.Add(i);
        return l;
    }

    // ---------- item pictures (Weapons + Gear rows) ----------
    // weapons: cut straight out of the game's weapon sheet. gear: drawn by the game's own inventory-icon code
    // (it draws with SpriteTools.sprite, so that's pointed at our batch for the call)
    Dictionary<int, Rectangle> weapRect = new Dictionary<int, Rectangle>();
    object weapSheet; bool picsBroken;
    void DrawWeaponIcon(int catIdx, float cx, float cy, float box, float a)
    {
        if (picsBroken) return;
        try
        {
            if (weapSheet == null) weapSheet = R.C(R.SG("CharlieWin.Game1", "drawMgr"), "GetWeaponsTexture");
            Texture2D t = (Texture2D)R.C(weapSheet, "GetTexture");
            if (t == null || t.IsDisposed) return;
            Rectangle r;
            if (!weapRect.TryGetValue(catIdx, out r))
            {
                object w = ((System.Collections.IList)R.G(R.SG("CharlieWin.Game1", "weapons"), "catalog"))[catIdx];
                r = (Rectangle)R.C(weapSheet, "GetSpriteRect", R.I(w, "idx"));
                weapRect[catIdx] = r;
            }
            if (r.Width <= 0 || r.Height <= 0) return;
            // tall sprites lie down so long weapons fill the box
            bool tall = r.Height > r.Width * 1.25f;
            float bw = box * 1.5f, bh = box;
            float k = tall ? Math.Min(bw / r.Height, bh / r.Width) : Math.Min(bw / r.Width, bh / r.Height);
            sb.Draw(t, new Vector2(cx, cy), r, new Color(255, 255, 255, (int)(255 * MathHelper.Clamp(a, 0, 1))), tall ? -MathHelper.PiOver2 : 0, new Vector2(r.Width / 2f, r.Height / 2f), k, SpriteEffects.None, 0);
        }
        catch (Exception e) { picsBroken = true; Launcher.Log("weapon pics: " + e.Message); }
    }

    Dictionary<object, object> invLoots = new Dictionary<object, object>();
    void DrawClothesIcon(object clothes, float cx, float cy, float box, float a) { DrawLootIcon(clothes, () => new object[] { clothes, 0 }, cx, cy, box, a); }
    // anything the game's inventory can hold (gear, food, drinks, relics): built as an inventory slot and drawn by the game
    void DrawLootIcon(object key, Func<object[]> ctorArgs, float cx, float cy, float box, float a)
    {
        if (picsBroken || a < 0.5f) return;
        FieldInfo spr = null; object old = null;
        try
        {
            object il;
            if (!invLoots.TryGetValue(key, out il))
            {
                try { il = Activator.CreateInstance(R.T("CharlieWin.player.inv.InvLoot"), ctorArgs()); }
                catch (Exception e) { Launcher.Log("loot pic " + key + ": " + e.Message); il = null; }
                invLoots[key] = il;
            }
            if (il == null) return;
            spr = R.FI(R.T("CharlieWin.SpriteTools"), "sprite");
            old = spr.GetValue(null);
            spr.SetValue(null, sb);
            // the game's inventory slot is 60 units across at scale 1
            R.C(il, "Draw", new Vector2(cx, cy - box * 0.08f), box / 60f * 1.15f);
        }
        catch (Exception e) { picsBroken = true; Launcher.Log("gear pics: " + e.Message); }
        finally { if (spr != null) spr.SetValue(null, old); }
    }

    // enemies: their standing pose, put together from the game's own character rig + texture sheet
    class EnemyPic { public Texture2D Tex; public List<Rectangle> Src = new List<Rectangle>(); public List<Vector2> Org = new List<Vector2>(), Pos = new List<Vector2>(), Scl = new List<Vector2>(); public List<float> Rot = new List<float>(); public List<SpriteEffects> Fx = new List<SpriteEffects>(); public RectangleF Bounds; }
    struct RectangleF { public float X0, Y0, X1, Y1; }
    Dictionary<string, EnemyPic> enemyPics = new Dictionary<string, EnemyPic>();
    EnemyPic BuildEnemyPic(string name)
    {
        object mDef = R.C(R.SG("CharlieWin.Game1", "monsterMgr"), "GetMonsterDef", name);
        if (mDef == null) return null;
        System.Collections.IDictionary cdl = (System.Collections.IDictionary)R.G(R.SG("CharlieWin.Game1", "charDefList"), "list");
        string cdName = (string)R.G(mDef, "charDef");
        if (cdName == null || !cdl.Contains(cdName)) return null;
        object cDef = ((Array)R.SG("CharlieWin.Game1", "charDef")).GetValue((int)cdl[cdName]);
        if (cDef == null) return null;
        if (!R.B(cDef, "loaded"))
        {
            // the game reads a rig's file the first time that enemy spawns; do the same, one per frame so the menu never stutters
            if (lastRigLoad == time) return null;
            lastRigLoad = time;
            R.C(cDef, "Load");
            if (!R.B(cDef, "loaded")) return null;
        }
        System.Collections.IList texNames = (System.Collections.IList)R.G(mDef, "tex");
        System.Collections.IDictionary texs = (System.Collections.IDictionary)R.SG("CharlieWin.Game1", "textures");
        if (texNames == null || texNames.Count == 0 || !texs.Contains(texNames[0])) return null;
        object xt = texs[texNames[0]];
        // the idle animation's first frame (or frame 0 if it has none)
        int frameIdx = 0;
        foreach (object an in (Array)R.G(cDef, "animation"))
        {
            if (an == null || !"idle".Equals(R.G(an, "name") as string, StringComparison.OrdinalIgnoreCase)) continue;
            Array keys = (Array)R.G(an, "keyFrame");
            if (keys != null && keys.Length > 0 && keys.GetValue(0) != null) frameIdx = R.I(keys.GetValue(0), "frameRef");
            break;
        }
        object frame = R.C(cDef, "GetFrame", frameIdx);
        Array parts = (Array)R.G(frame, "part");
        EnemyPic pic = new EnemyPic();
        pic.Tex = (Texture2D)R.C(xt, "GetTexture");
        if (pic.Tex == null) return null;
        float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
        for (int i = 0; i < parts.Length; i++)
        {
            object p = parts.GetValue(i);
            int idx = R.I(p, "idx");
            if (idx < 0 || (idx >= 64 && idx < 256) || idx >= 1000) continue;   // only the monster's own body parts (no held weapons / clothes)
            int cell = idx < 64 ? idx : idx - 256;
            Rectangle r = (Rectangle)R.C(xt, "GetSpriteRect", cell);
            if (r.Width <= 0 || r.Height <= 0) continue;
            Vector2 org = (Vector2)R.C(xt, "GetSpriteOrigin", cell) - new Vector2(r.X, r.Y);
            bool plain = R.I(p, "flip") == 0;
            if (!plain) org.X = r.Width - org.X;
            Vector2 loc = (Vector2)R.G(p, "location"), sc = (Vector2)R.G(p, "scaling");
            if (float.IsNaN(loc.X) || float.IsNaN(loc.Y)) continue;
            float rot = R.F(p, "rotation");
            pic.Src.Add(r); pic.Org.Add(org); pic.Pos.Add(loc); pic.Scl.Add(sc); pic.Rot.Add(rot); pic.Fx.Add(plain ? SpriteEffects.None : SpriteEffects.FlipHorizontally);
            // bounds: the four corners of the part after scale + rotate
            float c = (float)Math.Cos(rot), s = (float)Math.Sin(rot);
            foreach (Vector2 k in new[] { new Vector2(0, 0), new Vector2(r.Width, 0), new Vector2(0, r.Height), new Vector2(r.Width, r.Height) })
            {
                Vector2 d = (k - org) * sc;
                float px = loc.X + d.X * c - d.Y * s, py = loc.Y + d.X * s + d.Y * c;
                x0 = Math.Min(x0, px); y0 = Math.Min(y0, py); x1 = Math.Max(x1, px); y1 = Math.Max(y1, py);
            }
        }
        if (pic.Src.Count == 0) return null;
        pic.Bounds = new RectangleF { X0 = x0, Y0 = y0, X1 = x1, Y1 = y1 };
        return pic;
    }
    void DrawEnemyIcon(string name, float cx, float cy, float box, float a)
    {
        if (picsBroken) return;
        try
        {
            EnemyPic pic;
            if (!enemyPics.TryGetValue(name, out pic) || (pic == null && (time - enemyMissAt > 2f || lastRigLoad != time)))
            {
                try { pic = BuildEnemyPic(name); } catch (Exception e) { Launcher.Log("enemy pic " + name + ": " + e.Message); pic = null; }
                if (pic == null && lastRigLoad != time) enemyMissAt = time;
                enemyPics[name] = pic;
            }
            if (pic == null || pic.Tex.IsDisposed) { if (pic != null) enemyPics.Remove(name); return; }
            float bw = box * 1.5f, bh = box * 1.1f;
            float w = pic.Bounds.X1 - pic.Bounds.X0, h = pic.Bounds.Y1 - pic.Bounds.Y0;
            float k = Math.Min(bw / Math.Max(w, 1), bh / Math.Max(h, 1));
            Vector2 mid = new Vector2((pic.Bounds.X0 + pic.Bounds.X1) / 2, (pic.Bounds.Y0 + pic.Bounds.Y1) / 2);
            Color col = new Color(255, 255, 255, (int)(255 * MathHelper.Clamp(a, 0, 1)));
            for (int i = 0; i < pic.Src.Count; i++)
                sb.Draw(pic.Tex, new Vector2(cx, cy) + (pic.Pos[i] - mid) * k, pic.Src[i], col, pic.Rot[i], pic.Org[i], pic.Scl[i] * k, pic.Fx[i], 0);
        }
        catch (Exception e) { picsBroken = true; Launcher.Log("enemy pics: " + e.Message); }
    }
    float enemyMissAt = -99, lastRigLoad = -99;

    // ---------- online ----------
    // Charlie Murder online is host-run: the host's game owns the enemies, the level and the world, and every player's
    // game sends its own character (gear, inventory, money, stats, relics). The game already syncs everything the host
    // does, and anything a player does to their own character. A non-host spawning enemies or changing world rules only
    // changes their own screen (or the game refuses it), so those are blocked for non-hosts with a message instead.
    int netRoleNow; float netRoleAt = -99;
    int NetRole()      // 0 offline, 1 host, 2 joined someone else's game
    {
        if (time - netRoleAt < 0.5f) return netRoleNow;
        netRoleAt = time;
        try
        {
            bool host = (bool)R.SC("CharlieWin.netplay.NetSession", "IsHost"), client = (bool)R.SC("CharlieWin.netplay.NetSession", "IsClient");
            netRoleNow = client ? 2 : host ? 1 : 0;
        }
        catch { netRoleNow = 0; }
#if TESTBUILD
        string fake = Environment.GetEnvironmentVariable("CM_NETROLE");
        if (!string.IsNullOrEmpty(fake)) netRoleNow = int.Parse(fake);
#endif
        return netRoleNow;
    }
    static readonly HashSet<string> HostOnlyPages = new HashSet<string> { "Enemies", "Teleport", "World", "Fun", "Mutators" };
    static readonly HashSet<string> HostOnlyRows = new HashSet<string> {
        "One-hit kills", "Freeze enemies in place", "Slow motion", "Enemy toughness", "Spawn crate", "Spawn barrel", "Spawn acid barrel", "Spawn body parts", "Spawn money", "Spawn heart",
        "Add follower", "Add 5 followers", "Unlock all levels" };
    bool IsHostOnly(string page, string label) { return HostOnlyPages.Contains(page) || HostOnlyRows.Contains(label); }
    // world cheats that were left on (e.g. from offline) get switched off when you join someone else's game
    void OnlineTick()
    {
        int r = NetRole();
        if (r != 2) return;
        List<string> off = new List<string>();
        if (tOneHit) { tOneHit = false; off.Add("one-hit kills"); }
        if (tFreezeEnemies) { tFreezeEnemies = false; frozenLoc.Clear(); off.Add("freeze enemies"); }
        if (tSlowmo) { tSlowmo = false; off.Add("slow motion"); }
        if (toughMul > 1.001f) { toughMul = 1f; off.Add("enemy toughness"); }
        if (off.Count > 0) Msg("Online: turned off " + string.Join(", ", off.ToArray()) + " (host only)", false);
    }

    // ---------- pages ----------
    List<MenuItem> BuildWeaponsPage()
    {
        object cat = R.SG("CharlieWin.Game1", "weapons");
        System.Collections.IList list = (System.Collections.IList)R.G(cat, "catalog");
        Type wt = R.T("WeaponEdit.weapons.Weapon");
        Func<string, int> T = n => { try { return Convert.ToInt32(wt.GetField(n, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).GetValue(null)); } catch { return -999; } };
        HashSet<int> guns = new HashSet<int> { T("TYPE_GUN"), T("TYPE_SMG"), T("TYPE_SHOTTY"), T("TYPE_ASSAULT"), T("TYPE_RIFLE"), T("TYPE_XBOW") };
        HashSet<int> heavy = new HashSet<int> { T("TYPE_RPG"), T("TYPE_GLAUNCHER"), T("TYPE_FLAMETHROWER") };
        int saw = T("TYPE_CHAINSAW"), box = T("TYPE_BOX"), dbl = T("TYPE_DOUBLE");
        HashSet<int> boom = new HashSet<int> { T("FLAGS_EXPLODING"), T("FLAGS_GRENADE"), T("FLAGS_MOLOTOV"), T("FLAGS_BOMB") };
        string[] groups = { "Guns", "Explosives & flamethrower", "Big two-handed weapons", "Melee", "Power tools", "Throwables", "Boxes & objects" };
        List<string>[] g = new List<string>[groups.Length];
        for (int i = 0; i < g.Length; i++) g[i] = new List<string>();
        HashSet<string> seen = new HashSet<string>();
        Dictionary<string, int> catIdx = new Dictionary<string, int>();
        int wi = -1;
        foreach (object w in list)
        {
            wi++;
            string n = (string)R.G(w, "name");
            if (string.IsNullOrEmpty(n) || !seen.Add(n)) continue;
            catIdx[n] = wi;
            int type = R.I(w, "type"), flags = R.I(w, "flags");
            bool thrown = R.B(w, "thrown");
            int gi;
            if (heavy.Contains(type) || boom.Contains(flags)) gi = 1;
            else if (guns.Contains(type)) gi = 0;
            else if (type == dbl) gi = 2;
            else if (type == saw) gi = 4;
            else if (thrown) gi = 5;
            else if (type == box) gi = 6;
            else gi = 3;
            g[gi].Add(n);
        }
        List<MenuItem> l = new List<MenuItem>();
        for (int i = 0; i < groups.Length; i++)
        {
            if (g[i].Count == 0) continue;
            g[i].Sort((a, b) => string.Compare(Pretty(a), Pretty(b), StringComparison.OrdinalIgnoreCase));
            l.Add(MenuItem.Hdr(groups[i]));
            foreach (string n in g[i])
            {
                string nn = n; int ci = catIdx[n];
                MenuItem it = MenuItem.Act(Pretty(nn), () => SpawnWeapon(nn));
                it.Icon = (x, y, b, al) => DrawWeaponIcon(ci, x, y, b, al);
                l.Add(it);
            }
        }
        return l;
    }

    List<MenuItem> BuildTeleportPage()
    {
        List<MenuItem> l = new List<MenuItem>();
        l.Add(MenuItem.Hdr("Quick"));
        l.Add(MenuItem.Act("Teleport to where I click", () => ArmPlace(2, -1, 1, "")));
        List<string> names = DebugNames(1);
        HashSet<int> used = new HashSet<int>();
        foreach (string[] grp in MapGroups)
        {
            List<MenuItem> items = new List<MenuItem>();
            for (int k = 1; k < grp.Length; k++)
            {
                int i = names.IndexOf(grp[k]);
                if (i < 0 || !used.Add(i)) continue;
                items.Add(MapItem(i, names[i]));
            }
            if (items.Count == 0) continue;
            items.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase));
            l.Add(MenuItem.Hdr(grp[0]));
            l.AddRange(items);
        }
        List<MenuItem> rest = new List<MenuItem>();
        for (int i = 0; i < names.Count; i++) if (!used.Contains(i)) rest.Add(MapItem(i, names[i]));
        if (rest.Count > 0) { l.Add(MenuItem.Hdr("Other")); l.AddRange(rest); }
        return l;
    }

    MenuItem MapItem(int i, string raw)
    {
        int ii = i; string nn = Nice(raw);
        return MenuItem.Act(nn, () => { Me(); Close(); Debug(1, ii); Msg("Teleported to " + nn); });
    }

    int spawnCount = 1; bool spawnAtMouse;

    List<MenuItem> BuildEnemiesPage()
    {
        List<MenuItem> l = new List<MenuItem> {
            MenuItem.Hdr("Spawn options"),
            MenuItem.Sld("How many", () => spawnCount, v => spawnCount = (int)Math.Round(v), 1, 20, 1, v => ((int)Math.Round(v)).ToString()),
            MenuItem.Val("Where", () => spawnAtMouse ? "Where I click" : "Next to me", () => spawnAtMouse = !spawnAtMouse),
        };
        List<string> names = EnemyNames();
        List<MenuItem> bosses = new List<MenuItem>(), normal = new List<MenuItem>();
        for (int i = 0; i < names.Count; i++)
        {
            int ii = i; string nn = Nice(names[i]);
            MenuItem it = MenuItem.Act(nn, () => SpawnEnemyAction(ii, nn));
            string raw = names[i];
            it.Icon = (x, y, b, al) => DrawEnemyIcon(raw, x, y, b, al);
            (IsBossIdx(i) ? bosses : normal).Add(it);
        }
        bosses.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase));
        normal.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase));
        if (bosses.Count > 0) { l.Add(MenuItem.Hdr("Bosses & big guys")); l.AddRange(bosses); }
        l.Add(MenuItem.Hdr("Enemies")); l.AddRange(normal);
        return l;
    }

    void SpawnEnemyAction(int idx, string name)
    {
        Me();
        if (spawnAtMouse) ArmPlace(1, idx, spawnCount, name);
        else { SpawnN(idx, spawnCount, null); Msg("Spawned " + name + (spawnCount > 1 ? " x" + spawnCount : "")); }
    }

    // Players on this PC
    bool[] pGod = new bool[4], pMagic = new bool[4];
    bool tAutoRevive;
    HashSet<object> godSet = new HashSet<object>(), magicSet = new HashSet<object>();
    Dictionary<object, float> downTime = new Dictionary<object, float>();

    List<object> LocalPlayers()
    {
        List<object> l = new List<object>();
        try
        {
            object pm = PlayerMgr(); if (pm == null) return l;
            foreach (object p in (Array)R.G(pm, "player"))
            {
                if (p == null) continue;
                try { if (R.B(p, "remote")) continue; if (CharOf(p) != null) l.Add(p); } catch { }
            }
        }
        catch { }
        return l;
    }

    List<MenuItem> BuildPlayersPage()
    {
        List<MenuItem> l = new List<MenuItem> {
            MenuItem.Hdr("Everyone"),
            MenuItem.Act("Revive everyone", () => { int n = ReviveAll(); Msg(n > 0 ? "Revived " + n : "Nobody is down"); }),
            MenuItem.Act("Heal everyone", () => { foreach (object p in LocalPlayers()) Heal(CharOf(p)); Msg("Everyone healed"); }),
            MenuItem.Tog("Auto-revive (instant solo, 2 sec in co-op)", () => tAutoRevive, () => tAutoRevive = !tAutoRevive),
        };
        List<object> ps = LocalPlayers();
        foreach (object p in ps)
        {
            object pp = p;
            int id = R.I(p, "ID");
            string tag = "P" + (id + 1) + "  ";
            int lvl = PlayerLevel(p);
            l.Add(MenuItem.Hdr("Player " + (id + 1) + (pp == MainPlayer() ? " (you)" : "") + "  -  level " + lvl));
            l.Add(MenuItem.Tog(tag + "God mode", () => pGod[id], () => pGod[id] = !pGod[id]));
            l.Add(MenuItem.Tog(tag + "Infinite magic", () => pMagic[id], () => pMagic[id] = !pMagic[id]));
            l.Add(MenuItem.Act(tag + "Heal", () => { Heal(CharOf(pp)); Msg("P" + (id + 1) + " healed"); }));
            l.Add(MenuItem.Act(tag + "Revive", () => { object c = CharOf(pp); if (c != null && R.F(c, "hp") <= 0) { Revive(c); Msg("P" + (id + 1) + " revived"); } else Msg("P" + (id + 1) + " isn't down", false); }));
            l.Add(MenuItem.Act(tag + "+ $100,000", () => { R.C(pp, "AddCash", 100000f); Msg("P" + (id + 1) + " +$100,000"); }));
            l.Add(MenuItem.Act(tag + "Level up", () => { DebugP(pp, 0, 10); Msg("P" + (id + 1) + " leveled up"); }));
            l.Add(MenuItem.Act(tag + "MAX EVERYTHING", () => { DebugP(pp, 0, 21); Msg("P" + (id + 1) + " maxed out"); }));
        }
        if (ps.Count <= 1) l.Add(MenuItem.Act("No other players on this PC yet", () => Msg("Plug in a controller and press Start in game to add a player")));
        return l;
    }

    void Heal(object c) { if (c != null && R.F(c, "hp") > 0) R.S(c, "hp", (float)R.C(c, "GetMaxHP")); }

    void Revive(object c)
    {
        try { R.C(R.G(c, "cAnim"), "SetAnimation", "paddled", true); } catch { }
        R.S(c, "ethereal", true);
        R.S(c, "dyingFrame", 0f);
        R.S(c, "hp", (float)R.C(c, "GetMaxHP"));
        try { R.C(R.SG("CharlieWin.Game1", "pMan"), "MakeHeartGlows", c); } catch { }
    }

    int ReviveAll()
    {
        int n = 0;
        foreach (object p in LocalPlayers()) { object c = CharOf(p); if (c != null && R.F(c, "hp") <= 0) { Revive(c); n++; } }
        return n;
    }

    void RefreshPlayerSets()
    {
        godSet.Clear(); magicSet.Clear();
        bool any = false; for (int i = 0; i < 4; i++) any |= pGod[i] || pMagic[i];
        if (!any) return;
        foreach (object p in LocalPlayers())
        {
            int id = R.I(p, "ID"); if (id < 0 || id > 3) continue;
            object c = CharOf(p);
            if (pGod[id]) godSet.Add(c);
            if (pMagic[id]) magicSet.Add(c);
        }
    }

    // Exact values
    void AskNumber(string title, int cur, int min, int max, Action<int> done)
    {
        numTitle = title; numText = ""; numCur = cur; numMin = min; numMax = max; numDone = done; numOpen = true; numT = 0;
    }

    string StatName(int i) { string[] n = { "Strength", "Speed", "Defense", "AnarChi" }; return i < n.Length ? n[i] : "Stat " + i; }
    int StatIdx(string field) { try { return Convert.ToInt32(R.SG("CharlieWin.character.CharStats", field)); } catch { return -1; } }

    List<MenuItem> ExactItems()
    {
        List<MenuItem> l = new List<MenuItem> {
            MenuItem.Hdr("Type exact values"),
            MenuItem.Act("Set money...", () => { object p = MainPlayer(); Me(); AskNumber("Money", (int)R.F(p, "cash"), 0, 99999999, v => { R.S(MainPlayer(), "cash", (float)v); Msg("Money set to $" + v.ToString("N0", Inv)); }); }),
            MenuItem.Act("Set level...", () => { Me(); int cur = PlayerLevel(MainPlayer()); AskNumber("Level (can only go up)", cur, cur, 50, v => SetLevel(v)); }),
            MenuItem.Act("Set skill points...", () => { object lu = R.G(MainPlayer(), "levUp"); Me(); AskNumber("Skill points", R.I(lu, "skillPoints"), 0, 999, v => { R.S(R.G(MainPlayer(), "levUp"), "skillPoints", v); Msg("Skill points: " + v); }); }),
        };
        string[] f = { "STAT_STRENGTH", "STAT_SPEED", "STAT_DEFENSE", "STAT_ANARCHI" };
        for (int k = 0; k < 4; k++)
        {
            int kk = k;
            l.Add(MenuItem.Act("Set " + StatName(k) + "...", () =>
            {
                int si = StatIdx(f[kk]); if (si < 0) si = kk;
                int[] st = (int[])R.G(R.G(Me(), "stats"), "stat");
                AskNumber(StatName(kk), st[si], 0, 200, v => { ((int[])R.G(R.G(Me(), "stats"), "stat"))[si] = v; Msg(StatName(kk) + " set to " + v); });
            }));
        }
        return l;
    }

    int PlayerLevel(object p) { try { return (int)R.C(R.G(p, "squiddlus"), "GetLevel"); } catch { return 0; } }

    void SetLevel(int target)
    {
        Me();
        object p = MainPlayer();
        int guard = 0;
        while (PlayerLevel(p) < target && guard++ < 60) Debug(0, 10);
        Msg("Level " + PlayerLevel(p));
    }

    List<MenuItem> EmoteItems()
    {
        return new List<MenuItem> {
            MenuItem.Hdr("Emotes  (keyboard: " + FreeKeyName(sWaveKey) + " / " + FreeKeyName(sShrugKey) + " / " + FreeKeyName(sHoorayKey) + ")"),
            MenuItem.Act("Wave", () => Emote("wave")),
            MenuItem.Act("Shrug", () => Emote("shrug")),
            MenuItem.Act("Hooray", () => Emote("hooray")),
        };
    }

    void Emote(string anim)
    {
        object c = Me();
        if (R.F(c, "hp") <= 0) return;
        try { int ground = Convert.ToInt32(R.SG("CharlieWin.character.Character", "STATE_GROUND")); if (R.I(c, "state") != ground) return; } catch { }
        R.C(R.G(c, "cAnim"), "SetAnimation", anim);
    }

    // ---------- fun: chaos, horde, boss rush ----------
    Random rnd = new Random();
    bool tChaos, tHorde, tBossRush;
    float chaosEvery = 20f, chaosTimer = 5f, chaosEffT, chaosShow;
    string chaosName = "";
    float cSpeed = 1f, cSize = 1f; bool cSlow, cFreeze, cOneHit;
    int hordeWave, hordeAlive, bossIdx; float hordeWait = -1, hordeGrace, bossTime; string bossName = "";
    int lastChaos = -1;

    List<MenuItem> BuildFunPage()
    {
        return new List<MenuItem> {
            MenuItem.Hdr("Photo mode"),
            MenuItem.Act("Start photo mode", () => StartPhoto()),
            MenuItem.Act("Open my photos folder", () => { try { Directory.CreateDirectory(PhotoDir()); System.Diagnostics.Process.Start(PhotoDir()); } catch { Msg("Couldn't open it", false); } }),
            MenuItem.Hdr("Chaos mode"),
            MenuItem.Tog("Chaos mode (random stuff keeps happening)", () => tChaos, () => { tChaos = !tChaos; ChaosEnd(); chaosTimer = 3f; }),
            MenuItem.Sld("Something happens every", () => chaosEvery, v => chaosEvery = v, 10, 60, 5, v => ((int)v) + " sec"),
            MenuItem.Act("Make something happen now", () => { Me(); ChaosRandom(); chaosTimer = chaosEvery; }),
            MenuItem.Hdr("Horde mode"),
            MenuItem.Tog("Horde mode (endless waves)", () => tHorde, () => { tHorde = !tHorde; if (tHorde) { tBossRush = false; hordeWave = 0; hordeWait = -1; hordeGrace = 0; } }),
            MenuItem.Val("Best wave", () => hordeBest == 0 ? "none yet" : hordeBest.ToString(), () => Msg("Best horde wave: " + hordeBest)),
            MenuItem.Hdr("Boss rush"),
            MenuItem.Tog("Boss rush (every boss, one after another)", () => tBossRush, () => { tBossRush = !tBossRush; if (tBossRush) { tHorde = false; bossIdx = 0; bossTime = 0; hordeWait = -1; hordeGrace = 0; } }),
            MenuItem.Hdr("Move around"),
            MenuItem.Act("Teleport to where I click", () => ArmPlace(2, -1, 1, "")),
            MenuItem.Tog("Middle mouse button teleports me", () => sMidTp, () => { sMidTp = !sMidTp; SaveSettings(); }),
        };
    }

    static readonly string[] ChaosNames = { "Enemy ambush!", "Slow motion", "GIANT MODE", "Tiny mode", "Zoomies", "Free weapon", "Money rain",
        "Boss fight!", "Free heal", "Loot shower", "Barrel party", "FREEZE!", "One punch", "Wipeout", "New friends" };
    static readonly float[] ChaosLen = { 0, 8, 10, 10, 10, 0, 0, 0, 0, 0, 0, 6, 10, 0, 0 };

    void ChaosRandom()
    {
        ChaosEnd();
        int e = rnd.Next(ChaosNames.Length);
        if (e == lastChaos) e = (e + 1 + rnd.Next(ChaosNames.Length - 1)) % ChaosNames.Length;
        lastChaos = e;
        chaosName = ChaosNames[e];
        chaosEffT = ChaosLen[e];
        chaosShow = 2.5f;
        try
        {
            switch (e)
            {
                case 0: { List<int> pool = RegularEnemies(); for (int i = 0; i < 3 && pool.Count > 0; i++) SpawnN(pool[rnd.Next(pool.Count)], 1, null); break; }
                case 1: cSlow = true; break;
                case 2: cSize = 2.2f; break;
                case 3: cSize = 0.5f; break;
                case 4: cSpeed = 3f; break;
                case 5:
                    {
                        System.Collections.IList list = (System.Collections.IList)R.G(R.SG("CharlieWin.Game1", "weapons"), "catalog");
                        string n = (string)R.G(list[rnd.Next(list.Count)], "name");
                        if (!string.IsNullOrEmpty(n)) { SpawnWeapon(n); chaosName = "Free weapon: " + Pretty(n); }
                        break;
                    }
                case 6: for (int i = 0; i < 8; i++) Debug(0, 4); break;
                case 7: { List<int> b = BossList(); if (b.Count > 0) { int bi = b[rnd.Next(b.Count)]; SpawnN(bi, 1, null); chaosName = "Boss fight: " + Nice(EnemyNames()[bi]) + "!"; } break; }
                case 8: foreach (object p in LocalPlayers()) Heal(CharOf(p)); break;
                case 9: for (int i = 0; i < 6; i++) Debug(0, 18); break;
                case 10: for (int i = 0; i < 3; i++) Debug(0, 15); for (int i = 0; i < 2; i++) Debug(0, 16); break;
                case 11: cFreeze = true; frozenLoc.Clear(); break;
                case 12: cOneHit = true; break;
                case 13: Debug(3, 0); break;
                case 14: Debug(0, 9); Debug(0, 9); break;
            }
        }
        catch (Exception ex) { Launcher.Log("chaos: " + ex.Message); }
        Msg("CHAOS: " + chaosName);
    }

    void ChaosEnd()
    {
        cSpeed = 1f; cSize = 1f; cSlow = false; cOneHit = false;
        if (cFreeze) { cFreeze = false; frozenLoc.Clear(); }
        chaosEffT = 0;
    }

    void ChaosTick(float dt)
    {
        if (chaosShow > 0) chaosShow -= dt;
        if (!tChaos) { if (chaosEffT > 0) ChaosEnd(); return; }
        if (!InLevel()) return;
        if (chaosEffT > 0) { chaosEffT -= dt; if (chaosEffT <= 0) ChaosEnd(); }
        chaosTimer -= dt;
        if (chaosTimer <= 0) { chaosTimer = chaosEvery; ChaosRandom(); }
    }

    // In a level and actually playing (not the world map, not paused)
    bool InLevel()
    {
        if (!InGame()) return false;
        try
        {
            if ((bool)R.SG("CharlieWin.GameStateManager", "pause")) return false;
            object menu = R.SG("CharlieWin.Game1", "menu");
            int cur = R.I(menu, "curLev");
            if (cur == Convert.ToInt32(R.SG("CharlieWin.menu.Menu", "LEVEL_WORLD_MAP"))) return false;
        }
        catch { }
        return true;
    }

    bool IsEnemy(object c)
    {
        if (c == null || !R.B(c, "exists")) return false;
        if (Convert.ToInt32(R.G(c, "team")) == 0) return false;
        if (R.B(c, "charmed") || R.B(c, "minion")) return false;
        return true;
    }

    int AliveEnemies()
    {
        Array chars = Chars(); int n = 0;
        for (int i = 4; i < chars.Length; i++) { object c = chars.GetValue(i); if (IsEnemy(c) && R.F(c, "hp") > 0) n++; }
        return n;
    }

    void HordeTick(float dt)
    {
        if (!tHorde && !tBossRush) return;
        if (!InLevel()) return;
        if (tBossRush) bossTime += dt;
        if (hordeGrace > 0) { hordeGrace -= dt; return; }
        int alive = AliveEnemies(); hordeAlive = alive;
        if (alive > 0) { hordeWait = -1; return; }
        if (hordeWait < 0)
        {
            bool started = tHorde ? hordeWave > 0 : bossIdx > 0;
            hordeWait = started ? 4f : 2f;
            if (started)
            {
                if (tHorde) { if (hordeWave > hordeBest) { hordeBest = hordeWave; SaveSettings(); } Msg("Wave " + hordeWave + " cleared!"); }
                else Msg("Boss down!");
            }
        }
        hordeWait -= dt;
        if (hordeWait > 0) return;
        hordeWait = -1;
        try
        {
            if (tHorde)
            {
                hordeWave++;
                List<int> pool = RegularEnemies();
                int n = Math.Min(2 + hordeWave * 2, 18);
                for (int i = 0; i < n && pool.Count > 0; i++) SpawnN(pool[rnd.Next(pool.Count)], 1, null);
                if (hordeWave % 5 == 0) { List<int> b = BossList(); if (b.Count > 0) SpawnN(b[rnd.Next(b.Count)], 1, null); }
                Msg("WAVE " + hordeWave + (hordeWave % 5 == 0 ? " - boss wave!" : ""));
            }
            else
            {
                List<int> b = BossList();
                if (bossIdx >= b.Count) { Msg("Boss rush done in " + FmtTime(bossTime) + "!"); tBossRush = false; return; }
                bossName = Nice(EnemyNames()[b[bossIdx]]);
                SpawnN(b[bossIdx], 1, null);
                bossIdx++;
                Msg("Boss " + bossIdx + "/" + b.Count + ": " + bossName);
            }
        }
        catch (Exception e) { Launcher.Log("horde: " + e.Message); }
        hordeGrace = 2f;
    }

    static string FmtTime(float s)
    {
        int m = (int)(s / 60); float r = s - m * 60;
        return m + ":" + r.ToString("00.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    // ---------- spawning / placing / teleport ----------
    class PendingSpawn { public HashSet<object> Before; public Vector3? At; public int Idx; public int Count; public int Frames; public Vector3 Origin; public HashSet<object> Done = new HashSet<object>(); public Dictionary<object, KeyValuePair<Vector3, int>> Hold = new Dictionary<object, KeyValuePair<Vector3, int>>(); }
    List<PendingSpawn> pending = new List<PendingSpawn>();

    HashSet<object> ExistingChars()
    {
        HashSet<object> h = new HashSet<object>(); Array chars = Chars();
        for (int i = 4; i < chars.Length; i++) { object c = chars.GetValue(i); if (c != null && R.B(c, "exists")) h.Add(c); }
        return h;
    }

    void SpawnN(int idx, int count, Vector3? at)
    {
        Me();
        PendingSpawn ps = new PendingSpawn { Before = ExistingChars(), At = at, Idx = idx, Count = count, Frames = 150, Origin = (Vector3)R.G(Me(), "loc") };
        for (int i = 0; i < count; i++) Debug(2, idx);
        pending.Add(ps);
        CheckPending(ps);
    }

    void CheckPending(PendingSpawn ps)
    {
        // keep freshly placed enemies on the spot for a few frames (the game may still be positioning them)
        foreach (object c in new List<object>(ps.Hold.Keys))
        {
            KeyValuePair<Vector3, int> h = ps.Hold[c];
            R.S(c, "loc", h.Key); R.S(c, "traj", Vector3.Zero);
            if (h.Value <= 1) ps.Hold.Remove(c); else ps.Hold[c] = new KeyValuePair<Vector3, int>(h.Key, h.Value - 1);
        }
        Array chars = Chars(); int k = ps.Done.Count;
        for (int i = 4; i < chars.Length; i++)
        {
            object c = chars.GetValue(i);
            if (ps.Done.Count >= ps.Count * 4) break;
            if (c == null || !R.B(c, "exists") || ps.Before.Contains(c) || ps.Done.Contains(c)) continue;
            bool claimed = false;
            foreach (PendingSpawn o in pending) if (o != ps && o.Done.Contains(c)) claimed = true;
            if (claimed) continue;
            Vector3 cl = (Vector3)R.G(c, "loc");
            if (Math.Abs(cl.X - ps.Origin.X) > 1600 || Math.Abs(cl.Y - ps.Origin.Y) > 900) continue;
            ps.Done.Add(c);
            if (ps.At.HasValue)
            {
                Vector3 a = ps.At.Value;
                Vector3 at = new Vector3(a.X + (k % 5 - 2) * 45f, a.Y + (k / 5) * 35f, a.Z);
                R.S(c, "loc", at);
                R.S(c, "traj", Vector3.Zero);
                ps.Hold[c] = new KeyValuePair<Vector3, int>(at, 30);
            }
            k++;
            if (pending.Count <= 1) try
            {
                bool boss = R.B(c, "boss") || R.B(c, "miniboss");
                if (boss && learnedBoss.Add(ps.Idx)) { learnedNotBoss.Remove(ps.Idx); SaveSettings(); }
                else if (!boss && !learnedBoss.Contains(ps.Idx) && learnedNotBoss.Add(ps.Idx)) SaveSettings();
            }
            catch { }
        }
    }

    void PendingTick()
    {
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            try { CheckPending(pending[i]); } catch { pending.RemoveAt(i); continue; }
            PendingSpawn ps = pending[i];
            if (--ps.Frames <= 0 || (ps.Done.Count >= ps.Count * 4 && ps.Hold.Count == 0)) pending.RemoveAt(i);
        }
    }

    int placeMode, placeIdx, placeCount; string placeName = "";

    void ArmPlace(int mode, int idx, int count, string name)
    {
        Me();
        placeMode = mode; placeIdx = idx; placeCount = count; placeName = name;
        Close();
        Msg(mode == 2 ? "Click where you want to go" : "Click to spawn " + name + " - right-click to stop");
    }

    Vector3 ScreenToWorld(Vector2 m, float z)
    {
        Vector2 ss = (Vector2)R.SG("MapEdit.ScrollManager", "screenSize");
        Vector2 scroll = (Vector2)R.SG("MapEdit.ScrollManager", "scroll");
        float k = ((float[])R.SG("MapEdit.ScrollManager", "cannedDepth"))[0];
        Vector2 bb = BackBufferSize();
        Vector2 s = new Vector2(m.X * ss.X / bb.X, m.Y * ss.Y / bb.Y);
        Vector2 w = (s - ss / 2) / k + scroll;
        return new Vector3(w.X, w.Y + z, z);
    }

    void TeleportTo(Vector2 screen)
    {
        object me = Me();
        Vector3 cur = (Vector3)R.G(me, "loc");
        R.S(me, "loc", ScreenToWorld(screen, cur.Z));
        R.S(me, "traj", Vector3.Zero);
    }

    bool prevMid, prevPlaceL, prevPlaceR;

    void HandlePlacement(KeyboardState ks, MouseState ms)
    {
        bool l = ms.LeftButton == ButtonState.Pressed, r = ms.RightButton == ButtonState.Pressed;
        bool click = (l && !prevPlaceL) || evL || PadPressed(Buttons.A);
        bool cancel = (r && !prevPlaceR) || evR || Pressed(ks, Keys.Escape) || PadPressed(Buttons.B);
        prevPlaceL = l; prevPlaceR = r; evL = evR = false;
        if (!InGame()) { placeMode = 0; return; }
        if (cancel) { placeMode = 0; Msg("Done placing", false); return; }
        if (!click) return;
        try
        {
            Vector2 m = new Vector2(ms.X, ms.Y);
            if (placeMode == 1)
            {
                SpawnN(placeIdx, placeCount, ScreenToWorld(m, 0));
                Msg("Spawned " + placeName + (placeCount > 1 ? " x" + placeCount : ""));
            }
            else { TeleportTo(m); placeMode = 0; Msg("Teleported"); }
        }
        catch (Exception e) { placeMode = 0; Msg("Can't do that here", false); Launcher.Log("place: " + e.Message); }
    }

    void HandleMidTp(MouseState ms)
    {
        bool mid = ms.MiddleButton == ButtonState.Pressed;
        if (sMidTp && mid && !prevMid && InGame()) { try { TeleportTo(new Vector2(ms.X, ms.Y)); } catch { } }
        prevMid = mid;
    }

    void HandleEmoteKeys(KeyboardState ks)
    {
        if (!sEmotes || !InGame()) return;
        try { if ((bool)R.SG("CharlieWin.GameStateManager", "pause")) return; } catch { }
        try
        {
            if (FreeKey(sWaveKey) != Keys.None && Pressed(ks, FreeKey(sWaveKey))) Emote("wave");
            else if (FreeKey(sShrugKey) != Keys.None && Pressed(ks, FreeKey(sShrugKey))) Emote("shrug");
            else if (FreeKey(sHoorayKey) != Keys.None && Pressed(ks, FreeKey(sHoorayKey))) Emote("hooray");
        }
        catch { }
    }

    // ---------- per-frame extras (called from ApplyCheats) ----------
    Dictionary<object, float> lastHp = new Dictionary<object, float>();
    int kills;
    float dmgMul = 1f, toughMul = 1f;

    void ApplyExtra(Array chars)
    {
        // god / magic per player
        foreach (object c in godSet) if (c != null && R.F(c, "hp") > -0.5f) R.S(c, "hp", (float)R.C(c, "GetMaxHP"));
        foreach (object c in magicSet) if (c != null) R.S(c, "mp", (float)R.C(c, "GetMaxMP"));

        // auto revive
        if (tAutoRevive)
            foreach (object p in LocalPlayers())
            {
                object c = CharOf(p);
                if (c == null) continue;
                if (R.F(c, "hp") <= 0)
                {
                    float t; downTime.TryGetValue(c, out t); t += lastDt; downTime[c] = t;
                    if (t > (LocalPlayers().Count <= 1 ? 0f : 2f)) { Revive(c); downTime.Remove(c); Msg("P" + (R.I(p, "ID") + 1) + " auto-revived"); }
                }
                else downTime.Remove(c);
            }

        // damage / toughness and kill counting
        HashSet<object> seen = new HashSet<object>();
        bool scale = Math.Abs(EffDmg() - 1) > 0.001f || Math.Abs(toughMul - 1) > 0.001f;
        for (int i = 4; i < chars.Length; i++)
        {
            object c = chars.GetValue(i);
            if (!IsEnemy(c)) continue;
            seen.Add(c);
            float hp = R.F(c, "hp"), last;
            if (lastHp.TryGetValue(c, out last))
            {
                if (scale && hp < last && hp > 0)
                {
                    float nh = last - (last - hp) * EffDmg() / toughMul;
                    if (nh < 0.5f) nh = 0.5f;
                    R.S(c, "hp", nh); hp = nh;
                }
                if (last > 0 && hp <= 0) kills++;
            }
            lastHp[c] = hp;
        }
        if (lastHp.Count > seen.Count)
        {
            List<object> gone = new List<object>();
            foreach (object k in lastHp.Keys) if (!seen.Contains(k)) gone.Add(k);
            foreach (object k in gone) lastHp.Remove(k);
        }
        Guarded("Mutators", () => MutTick(chars), () => MutOff());
    }

    // ---------- input blocking / holding pad players ----------
    Dictionary<object, Vector3> holdLoc = new Dictionary<object, Vector3>();
    bool cursorHidden, savedMouseVis;

    bool WantBlock() { return open || placeMode != 0 || wheelOpen || newsOpen || numOpen || photo; }
    bool WantCursor() { return open || placeMode != 0 || newsOpen || (photo && photoHint); }

    // the game is on one of its own menus (title / pause / options)
    bool GameMenuShowing()
    {
        try
        {
            if (Convert.ToInt32(R.SG("CharlieWin.GameStateManager", "gameState")) == 0) return true;
            object p = R.SG("CharlieWin.GameStateManager", "pause");
            return p is bool ? (bool)p : Convert.ToInt32(p) != 0;
        }
        catch { return false; }
    }

    void UpdateBlocking()
    {
        bool want = WantBlock();
        try
        {
            if (want && savedKb == null) BlockGameInput(true);
            else if (!want && savedKb != null) BlockGameInput(false);
        }
        catch (Exception e) { LogOnce("block2: " + e.Message); }
        // cursor: the custom one in the mod menu (or the normal one if it's turned off), and on the game's own menus
        MouseState cms = Mouse.GetState();
        Vector2 mp = new Vector2(cms.X, cms.Y);
        if ((mp - lastMousePos).LengthSquared() > 4 || cms.LeftButton == ButtonState.Pressed) { lastMouseMove = time; lastMousePos = mp; }
        bool gameCur = !WantCursor() && sCursor && sCursorGame && introT < 0 && Game.IsActive && GameMenuShowing()
            && (!sCursorHide || time - lastMouseMove < 2.5f);
        gameCurA = Approach(gameCurA, gameCur ? 1 : 0, gameCur ? 14f : 5f, 1f / 60f);
        bool wc = WantCursor() || gameCurA > 0.01f;
        if (wc && !cursorHidden) { savedMouseVis = Game.IsMouseVisible; cursorHidden = true; }
        if (wc) Game.IsMouseVisible = WantCursor() && !sCursor;      // custom cursor off = normal windows cursor in the mod menu
        else if (cursorHidden) { Game.IsMouseVisible = savedMouseVis; cursorHidden = false; }

        // controller players can't be blocked through bindings for the sticks, so hold them in place
        if (savedKb != null && InGame())
        {
            try
            {
                bool[] kb = (bool[])R.SG("flibitPort", "isKeyboard");
                foreach (object p in LocalPlayers())
                {
                    int id = R.I(p, "ID");
                    if (id >= 0 && id < kb.Length && kb[id]) continue;
                    object c = CharOf(p);
                    Vector3 cur = (Vector3)R.G(c, "loc"), l;
                    if (!holdLoc.TryGetValue(c, out l)) { l = cur; holdLoc[c] = l; }
                    R.S(c, "loc", new Vector3(l.X, l.Y, cur.Z));
                }
            }
            catch { }
        }
        else if (holdLoc.Count > 0) holdLoc.Clear();
    }

    // ---------- controller ----------
    GamePadState[] padNow = new GamePadState[4], padPrev = new GamePadState[4];
    bool padActive;
    float[] repT = new float[8]; bool[] repPrev = new bool[8];

    void PollPads()
    {
        for (int i = 0; i < 4; i++)
        {
            padPrev[i] = padNow[i];
            try { padNow[i] = GamePad.GetState((PlayerIndex)i); } catch { }
        }
    }
    bool PadPressed(Buttons b)
    {
        if (!sPad) return false;
        for (int i = 0; i < 4; i++) if (padNow[i].IsConnected && padNow[i].IsButtonDown(b) && !padPrev[i].IsButtonDown(b)) return true;
        return false;
    }
    bool PadDown(Buttons b)
    {
        if (!sPad) return false;
        for (int i = 0; i < 4; i++) if (padNow[i].IsConnected && padNow[i].IsButtonDown(b)) return true;
        return false;
    }
    Vector2 PadStick()
    {
        Vector2 best = Vector2.Zero;
        if (!sPad) return best;
        for (int i = 0; i < 4; i++) if (padNow[i].IsConnected) { Vector2 v = padNow[i].ThumbSticks.Left; if (v.LengthSquared() > best.LengthSquared()) best = v; }
        return best;
    }
    bool PadMenuCombo()
    {
        if (!sPad) return false;
        for (int i = 0; i < 4; i++)
        {
            GamePadState n = padNow[i], p = padPrev[i];
            if (!n.IsConnected) continue;
            bool both = n.IsButtonDown(Buttons.LeftStick) && n.IsButtonDown(Buttons.RightStick);
            bool bothBefore = p.IsButtonDown(Buttons.LeftStick) && p.IsButtonDown(Buttons.RightStick);
            if (both && !bothBefore) return true;
        }
        return false;
    }
    bool Rep(int i, bool down, float dt)
    {
        if (!down) { repPrev[i] = false; return false; }
        bool r = false;
        if (!repPrev[i]) { repT[i] = 0.38f; r = true; }
        else { repT[i] -= dt; if (repT[i] <= 0) { repT[i] = 0.07f; r = true; } }
        repPrev[i] = true;
        return r;
    }
    bool Edge(int i, bool down) { bool r = down && !repPrev[i]; repPrev[i] = down; return r; }

    void PadDirs(out bool up, out bool down, out bool left, out bool right)
    {
        Vector2 st = PadStick();
        up = PadDown(Buttons.DPadUp) || st.Y > 0.55f;
        down = PadDown(Buttons.DPadDown) || st.Y < -0.55f;
        left = PadDown(Buttons.DPadLeft) || st.X < -0.55f;
        right = PadDown(Buttons.DPadRight) || st.X > 0.55f;
    }

    void HandlePadMenu(float dt)
    {
        if (!sPad || !open) return;
        bool up, down, left, right;
        PadDirs(out up, out down, out left, out right);
        bool any = up || down || left || right;
        foreach (Buttons b in new[] { Buttons.A, Buttons.B, Buttons.X, Buttons.Y, Buttons.LeftShoulder, Buttons.RightShoulder, Buttons.LeftTrigger, Buttons.RightTrigger, Buttons.Start, Buttons.Back })
            if (PadPressed(b)) any = true;
        if (any) padActive = true;
        if (mouseMoved) padActive = false;

        if (ctxItem != null)
        {
            List<KeyValuePair<string, Action>> opts = CtxOptions(ctxItem);
            if (opts.Count == 0) { ctxItem = null; return; }
            if (Rep(0, up, dt)) ctxKeySel = (ctxKeySel + opts.Count - 1) % opts.Count;
            if (Rep(1, down, dt)) ctxKeySel = (ctxKeySel + 1) % opts.Count;
            if (PadPressed(Buttons.A)) { int pick = ctxKeySel; ctxItem = null; if (pick < opts.Count) opts[pick].Value(); }
            else if (PadPressed(Buttons.B) || PadPressed(Buttons.Y)) ctxItem = null;
            return;
        }

        if (PadPressed(Buttons.LeftShoulder)) StepPage(-1);
        if (PadPressed(Buttons.RightShoulder)) StepPage(1);
        Page p = Cur();
        MenuItem sel = (p.View.Count > 0 && p.Sel < p.View.Count) ? p.View[p.Sel] : null;
        if (sel != null && sel.IsSlider)
        {
            if (Rep(2, left, dt)) sel.Set(MathHelper.Clamp(sel.Get() - sel.Step, sel.Min, sel.Max));
            if (Rep(3, right, dt)) sel.Set(MathHelper.Clamp(sel.Get() + sel.Step, sel.Min, sel.Max));
        }
        else
        {
            if (Edge(2, left)) StepPage(-1);
            if (Edge(3, right)) StepPage(1);
        }
        p = Cur();
        if (p.View.Count > 0)
        {
            if (Rep(0, up, dt)) { p.Sel = (p.Sel + p.View.Count - 1) % p.View.Count; SkipHeader(p, -1); EnsureVisible(p); }
            if (Rep(1, down, dt)) { p.Sel = (p.Sel + 1) % p.View.Count; SkipHeader(p, 1); EnsureVisible(p); }
            if (PadPressed(Buttons.LeftTrigger)) { p.Sel = Math.Max(0, p.Sel - visibleRows); SkipHeader(p, -1); EnsureVisible(p); }
            if (PadPressed(Buttons.RightTrigger)) { p.Sel = Math.Min(p.View.Count - 1, p.Sel + visibleRows); SkipHeader(p, 1); EnsureVisible(p); }
            sel = p.View[p.Sel];
            if (PadPressed(Buttons.A)) Activate(sel);
            if (PadPressed(Buttons.X) && sel.Key != null) ToggleFav(sel);
            if (PadPressed(Buttons.Y) && sel.Key != null) OpenCtx(sel, new Vector2(listR.Right - 300 * U, listR.Y + (p.Sel + 1) * rowH - p.Scroll));
        }
        if (PadPressed(Buttons.B)) { if (p.Search.Length > 0) { p.Search = ""; Refilter(p); } else Close(); }
        else if (PadPressed(Buttons.Start) || PadPressed(Buttons.Back)) Close();
    }

    // ---------- quick wheel ----------
    bool wheelOpen; float wheelT; int wheelSel = -1; Vector2 wheelOrigin; List<MenuItem> wheelItems = new List<MenuItem>();
    static readonly string[] WheelDefaults = { "Cheats|God mode", "Cheats|One-hit kills", "Player|Heal fully", "World|Kill all enemies",
        "Players|Revive everyone", "Cheats|Slow motion", "Fun|Chaos mode (random stuff keeps happening)", "Player|Wave" };

    List<MenuItem> WheelItems()
    {
        List<MenuItem> l = new List<MenuItem>();
        HashSet<string> used = new HashSet<string>();
        foreach (string k in favorites) { if (l.Count >= 8) break; MenuItem it = FindItem(k); if (it != null && !it.IsSlider && used.Add(k)) l.Add(it); }
        foreach (string k in WheelDefaults) { if (l.Count >= 8) break; if (used.Contains(k)) continue; MenuItem it = FindItem(k); if (it != null && used.Add(k)) l.Add(it); }
        return l;
    }

    void HandleWheel(KeyboardState ks, MouseState ms)
    {
        Keys k = FreeKey(sWheelKey);
        bool held = k != Keys.None && ks.IsKeyDown(k);
        if (held && !wheelOpen && !prevKs.IsKeyDown(k) && InGame())
        {
            wheelItems = WheelItems();
            if (wheelItems.Count > 0) { wheelOpen = true; wheelT = 0; wheelSel = -1; wheelOrigin = new Vector2(ms.X, ms.Y); }
        }
        if (!wheelOpen) return;
        Vector2 d = new Vector2(ms.X, ms.Y) - wheelOrigin;
        int n = wheelItems.Count;
        if (d.Length() > 30 * U && n > 0)
        {
            double ang = Math.Atan2(d.Y, d.X) + Math.PI / 2;
            if (ang < 0) ang += Math.PI * 2;
            wheelSel = (int)Math.Round(ang / (Math.PI * 2 / n)) % n;
        }
        bool click = (ms.LeftButton == ButtonState.Pressed && prevMs.LeftButton == ButtonState.Released) || evL;
        evL = false;
        if (!held || click)
        {
            wheelOpen = false;
            if (wheelSel >= 0 && wheelSel < n)
            {
                MenuItem it = wheelItems[wheelSel];
                Activate(it);
                if (it.IsOn == null && it.Value == null) Msg(it.Label);
            }
        }
    }

    // ---------- number entry ----------
    bool numOpen; float numT; string numTitle = "", numText = ""; int numCur, numMin, numMax; Action<int> numDone;

    void HandleNumber(KeyboardState ks, float dt)
    {
        if (Pressed(ks, Keys.Escape) || PadPressed(Buttons.B)) { numOpen = false; Msg("Cancelled", false); return; }
        foreach (Keys k in ks.GetPressedKeys())
        {
            if (prevKs.IsKeyDown(k)) continue;
            int d = -1;
            if (k >= Keys.D0 && k <= Keys.D9) d = k - Keys.D0;
            else if (k >= Keys.NumPad0 && k <= Keys.NumPad9) d = k - Keys.NumPad0;
            if (d >= 0 && numText.Length < 9) numText = (numText == "0" ? "" : numText) + d;
        }
        if (PressedRepeat(ks, Keys.Back, dt) && numText.Length > 0) numText = numText.Substring(0, numText.Length - 1);
        bool up, down, left, right;
        PadDirs(out up, out down, out left, out right);
        int cur = NumValue();
        int step = 0;
        if (Rep(0, up, dt)) step = 1; if (Rep(1, down, dt)) step = -1;
        if (PadPressed(Buttons.RightShoulder)) step = 10; if (PadPressed(Buttons.LeftShoulder)) step = -10;
        if (Rep(2, right, dt)) step = 100; if (Rep(3, left, dt)) step = -100;
        if (step != 0) numText = Math.Max(numMin, Math.Min(numMax, cur + step)).ToString();
        if (Pressed(ks, Keys.Enter) || PadPressed(Buttons.A))
        {
            numOpen = false;
            int v = Math.Max(numMin, Math.Min(numMax, NumValue()));
            try { numDone(v); }
            catch (Exception e) { Msg(e is InvalidOperationException ? e.Message : "Can't do that right now", false); Launcher.Log("num: " + e); }
        }
    }
    int NumValue() { long v; return numText.Length > 0 && long.TryParse(numText, out v) ? (int)Math.Min(int.MaxValue, v) : numCur; }

    // ---------- saves ----------
    string BackupsDir { get { return Path.Combine(Path.GetDirectoryName(Launcher.LogPath), "ModMenu Backups"); } }
    string confirmKey; float confirmUntil;

    List<MenuItem> BuildSavesPage()
    {
        List<MenuItem> l = new List<MenuItem> {
            MenuItem.Hdr("Separate mod save"),
            MenuItem.Tog("Use a separate save while modding (restart to switch)", () => sModSave, () => { sModSave = !sModSave; SaveSettings(); Msg("Restart the game to switch saves"); }),
            MenuItem.Val("Save in use right now", () => Launcher.ModSaveActive ? "Mod save" : "Normal save", () => Msg(Launcher.ModSaveActive ? "Your normal save is safe - this is a copy" : "This is your normal save")),
            MenuItem.Hdr("Backups"),
            MenuItem.Tog("Back up automatically when the game starts (keeps " + Safety.AUTO_KEEP + ")", () => sAutoBackup, () => { sAutoBackup = !sAutoBackup; SaveSettings(); }),
            MenuItem.Act("Back up my save now", () => DoBackup()),
            MenuItem.Act("Open the backups folder", () => { Directory.CreateDirectory(BackupsDir); OpenUrl(BackupsDir); }),
        };
        List<string> files = new List<string>();
        try { if (Directory.Exists(BackupsDir)) files.AddRange(Directory.GetFiles(BackupsDir, "*.sav")); } catch { }
        files.Sort((a, b) => File.GetLastWriteTime(b).CompareTo(File.GetLastWriteTime(a)));
        if (files.Count > 0) l.Add(MenuItem.Hdr("Restore a backup (the game closes, start it again)"));
        for (int i = 0; i < files.Count && i < 15; i++)
        {
            string f = files[i];
            string nm = Path.GetFileNameWithoutExtension(f);
            l.Add(MenuItem.Act("Restore  " + nm, () => RestoreBackup(f)));
        }
        return l;
    }

    void DoBackup()
    {
        string src = Path.Combine(Launcher.ActiveSaveDir ?? Path.GetDirectoryName(Launcher.LogPath), "game.sav");
        if (!File.Exists(src)) { Msg("No save file yet", false); return; }
        Directory.CreateDirectory(BackupsDir);
        string name = (Launcher.ModSaveActive ? "mod save " : "normal save ") + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".sav";
        File.Copy(src, Path.Combine(BackupsDir, name), true);
        Msg("Backed up: " + Path.GetFileNameWithoutExtension(name));
        pages[page].Items = null;
    }

    void RestoreBackup(string file)
    {
        if (confirmKey != file || time > confirmUntil) { confirmKey = file; confirmUntil = time + 4f; Msg("Click again to restore - the game will close", false); return; }
        confirmKey = null;
        string real = Launcher.RealSaveDir ?? Path.GetDirectoryName(Launcher.LogPath);
        string target = Path.GetFileName(file).StartsWith("mod save") ? Path.Combine(real, "ModSave") : real;
        Directory.CreateDirectory(target);
        File.WriteAllLines(Path.Combine(Path.GetDirectoryName(Launcher.LogPath), "modmenu_restore.txt"), new[] { file, target });
        Msg("Restoring - start the game again in a sec");
        exitTimer = 1.5f;
        Close();
    }

    float exitTimer = -1;

    // ---------- update check / what's new ----------
    volatile string updTag; bool updToast, newsShown, restoredToast;
    bool newsOpen; float newsT, newsAge;

    void StartUpdateCheck() { StartUpdateCheck(false); }
    void StartUpdateCheck(bool force)
    {
        if (!sUpdates && !force) { updChecking = false; return; }
        Thread t = new Thread(() =>
        {
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create(REPO_API);
                r.UserAgent = "CharlieMurderModMenu";
                r.Accept = "application/vnd.github+json";
                r.Timeout = 8000;
                using (WebResponse resp = r.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                {
                    string js = sr.ReadToEnd();
                    int i = js.IndexOf("\"tag_name\"");
                    if (i < 0) return;
                    int q1 = js.IndexOf('"', js.IndexOf(':', i) + 1), q2 = js.IndexOf('"', q1 + 1);
                    string tag = js.Substring(q1 + 1, q2 - q1 - 1);
                    StringBuilder digits = new StringBuilder();
                    foreach (char c in tag) { if (char.IsDigit(c)) digits.Append(c); else if (digits.Length > 0) break; }
                    int n;
                    if (int.TryParse(digits.ToString(), out n) && n > VERSION_NUM) { updAsset = FindZipUrl(js); updTag = tag; }
                    else if (force) threadMsg = "You're on the newest version";
                }
            }
            catch (Exception e) { Launcher.Log("update check: " + e.Message); if (force) threadMsg = "!Couldn't check - no internet?"; }
            updChecking = false;
        });
        t.IsBackground = true;
        t.Start();
    }

    bool updStarted;

    void ExtraTick(float dt)
    {
        if (!updStarted) { updStarted = true; StartUpdateCheck(); }
        bool introDone = introStarted && introT < 0;
        if (introDone && !restoredToast) { restoredToast = true; if (Launcher.RestoredMsg != null) Msg("Backup restored: " + Launcher.RestoredMsg); }
        if (introDone && updTag != null && !updToast && !newsOpen) { updToast = true; Msg("Update " + updTag + " is out! Settings > Updates > Install"); }
        if (introDone && !newsShown && lastVer < VERSION_NUM && time > 1.5f) { newsShown = true; newsOpen = true; newsAge = 0; }
        newsT = Approach(newsT, newsOpen ? 1 : 0, 14f, dt);
        wheelT = Approach(wheelT, wheelOpen ? 1 : 0, 20f, dt);
        numT = Approach(numT, numOpen ? 1 : 0, 18f, dt);
        if (newsOpen) newsAge += dt;
        if (exitTimer > 0) { exitTimer -= dt; if (exitTimer <= 0) { try { BlockGameInput(false); } catch { } Game.Exit(); } }
        Guarded("Chaos mode", () => ChaosTick(dt), () => { tChaos = false; ChaosEnd(); });
        Guarded("Horde mode", () => HordeTick(dt), () => { tHorde = false; tBossRush = false; });
        try { if (pending.Count > 0 && InGame()) PendingTick(); } catch { }
        if (sTimer && InLevel()) runTime += dt;
        Guarded("Photo mode", () => PhotoTick(dt), () => StopPhoto());
        try { UpdateBlocking(); } catch (Exception e) { LogOnce("blocking: " + e.Message); }
    }

    RectF NewsLinkRect(float W, float H)
    {
        float w = 640 * U, h = (150 + NEWS.Length * 32 + 96) * U;
        float x = (W - w) / 2, y = (H - h) / 2;
        return new RectF(x + 28 * U, y + h - 84 * U, w - 56 * U, 44 * U);
    }

    void HandleNews(KeyboardState ks, MouseState ms)
    {
        bool click = (ms.LeftButton == ButtonState.Pressed && prevMs.LeftButton == ButtonState.Released) || evL;
        evL = evR = false;
        if (newsAge < 0.5f) return;
        Vector2 bb = BackBufferSize();
        mouse = new Vector2(ms.X, ms.Y);
        if (click && NewsLinkRect(bb.X, bb.Y).Contains(mouse)) { OpenUrl(CREDIT_SOUNDCLOUD); return; }
        bool key = ks.GetPressedKeys().Length > 0 && prevKs.GetPressedKeys().Length == 0;
        if (click || key || PadPressed(Buttons.A) || PadPressed(Buttons.B) || PadPressed(Buttons.Start))
        {
            newsOpen = false;
            if (lastVer < VERSION_NUM) { lastVer = VERSION_NUM; SaveSettings(); }
        }
    }

    // ---------- HUD ----------
    float runTime; int fpsFrames; float fpsTime; int fps;

    System.Diagnostics.Stopwatch fpsWatch = System.Diagnostics.Stopwatch.StartNew();
    void CountFrame() { fpsFrames++; double t = fpsWatch.Elapsed.TotalSeconds; if (t >= 1) { fps = (int)Math.Round(fpsFrames / t); fpsFrames = 0; fpsWatch.Restart(); } }

    void DrawHud(float W, float H)
    {
        float u = H / 1080f;
        float y = 22 * u + (hintTime > 0 ? 58 * u : 0);
        List<string> lines = new List<string>();
        if (sFps) lines.Add("FPS  " + fps);
        if (sTimer) lines.Add("TIME  " + FmtTime(runTime));
        if (sKills) lines.Add("KILLS  " + kills);
        if (lines.Count > 0)
        {
            float px = 17 * u, w = 0;
            foreach (string s in lines) w = Math.Max(w, TextW(s, px));
            float h = lines.Count * 26 * u + 16 * u;
            Round(22 * u, y, w + 32 * u, h, 12 * u, PanelBg * 0.8f);
            for (int i = 0; i < lines.Count; i++) Text(lines[i], 38 * u, y + 9 * u + i * 26 * u, px, TextHi);
        }
        if (sBadge && sCheatList)
        {
            List<string> act = ActiveCheats();
            if (act.Count > 0)
            {
                float px = 19 * u, w = TextW("ACTIVE CHEATS", 13 * u);
                foreach (string s in act) w = Math.Max(w, TextW(s, px));
                float bw = w + 40 * u, bh = 40 * u + act.Count * 30 * u;
                float bx = W - bw - 22 * u, by = 22 * u;
                Round(bx, by, bw, bh, 14 * u, PanelBg * 0.82f);
                Logo(bx + 16 * u, by + 12 * u, 16 * u, Accent);
                Text("ACTIVE CHEATS", bx + 20 * u + LogoW(16 * u) + 6 * u, by + 13 * u, 13 * u, TextLo);
                for (int i = 0; i < act.Count; i++) Text(act[i], bx + 20 * u, by + 38 * u + i * 30 * u, px, TextHi);
            }
        }
    }

    void DrawBanners(float W, float H)
    {
        float u = H / 1080f;
        float y = 22 * u;
        bool lvl = InLevel();
        if (tChaos && lvl)
        {
            string s = "CHAOS" + (chaosEffT > 0 || chaosShow > 0 ? "   " + chaosName : "");
            float px = 18 * u, w = Math.Max(260 * u, TextW(s, px) + 44 * u);
            float x = (W - w) / 2;
            Round(x, y, w, 46 * u, 14 * u, PanelBg * 0.88f);
            Text(s, x + 22 * u, y + 8 * u, px, TextHi);
            float f = MathHelper.Clamp(chaosTimer / Math.Max(1, chaosEvery), 0, 1);
            Round(x + 22 * u, y + 34 * u, (w - 44 * u), 4 * u, 2 * u, Track);
            Round(x + 22 * u, y + 34 * u, (w - 44 * u) * f, 4 * u, 2 * u, Accent);
            y += 56 * u;
        }
        if ((tHorde || tBossRush) && lvl)
        {
            string s;
            if (tHorde) s = hordeWave == 0 ? "HORDE   get ready..." : (hordeWait > 0 ? "HORDE   wave " + (hordeWave + 1) + " in " + (int)Math.Ceiling(hordeWait) : "HORDE   wave " + hordeWave + "   " + hordeAlive + " left");
            else s = "BOSS RUSH   " + (bossIdx == 0 ? "get ready..." : bossIdx + "/" + BossCountSafe() + "  " + bossName) + "   " + FmtTime(bossTime);
            float px = 18 * u, w = TextW(s, px) + 44 * u, x = (W - w) / 2;
            Round(x, y, w, 40 * u, 14 * u, PanelBg * 0.88f);
            Text(s, x + 22 * u, y + 9 * u, px, TextHi);
        }
    }
    int bossCountCache = -1;
    int BossCountSafe() { if (bossCountCache < 0) try { bossCountCache = BossList().Count; } catch { bossCountCache = 0; } return bossCountCache; }

    void DrawPlacement(float W, float H)
    {
        if (placeMode == 0) return;
        float u = H / 1080f;
        MouseState ms = Mouse.GetState();
        Vector2 m = new Vector2(ms.X, ms.Y);
        float pulse = 0.5f + 0.5f * (float)Math.Sin(time * 6);
        Circle(m.X, m.Y, (16 + 4 * pulse) * u, Color.White * 0.15f);
        Rect(m.X - 18 * u, m.Y - 1 * u, 36 * u, 2 * u, Color.White);
        Rect(m.X - 1 * u, m.Y - 18 * u, 2 * u, 36 * u, Color.White);
        Circle(m.X, m.Y, 3 * u, Color.Black);
        string s = placeMode == 2 ? "Click to teleport   -   right-click to cancel" : "Click to spawn " + placeName + (placeCount > 1 ? " x" + placeCount : "") + "   -   right-click to stop";
        float px = 15 * u, w = TextW(s, px) + 28 * u;
        Round(m.X + 24 * u, m.Y + 20 * u, w, 32 * u, 10 * u, PanelBg * 0.9f);
        Text(s, m.X + 38 * u, m.Y + 26 * u, px, TextHi);
    }

    void DrawWheel(float W, float H)
    {
        if (wheelT < 0.01f || wheelItems.Count == 0) return;
        float e = EaseOut(wheelT), u = H / 1080f;
        float cx = W / 2, cy = H / 2;
        Rect(0, 0, W, H, Color.Black * (0.35f * e));
        float big = 300 * u * (0.85f + 0.15f * e);
        sb.Draw(shadow, RR(cx - big * 1.3f, cy - big * 1.3f, big * 2.6f, big * 2.6f), Color.Black * (0.6f * e));
        Circle(cx, cy, big, PanelBg * (0.9f * e));
        Circle(cx, cy, 70 * u, new Color(26, 26, 26) * e);
        int n = wheelItems.Count;
        float rad = 205 * u * (0.85f + 0.15f * e);
        for (int i = 0; i < n; i++)
        {
            double ang = -Math.PI / 2 + i * Math.PI * 2 / n;
            float px = cx + (float)Math.Cos(ang) * rad, py = cy + (float)Math.Sin(ang) * rad;
            MenuItem it = wheelItems[i];
            bool sel = i == wheelSel;
            string label = it.Label.Length > 22 ? it.Label.Substring(0, 21) + "..." : it.Label;
            float tp = 15 * u, w = TextW(label, tp) + 30 * u, h = 40 * u;
            bool on = false; try { on = it.IsOn != null && it.IsOn(); } catch { }
            if (it.IsOn != null) w += 16 * u;
            Round(px - w / 2, py - h / 2, w, h, h / 2, (sel ? Accent : new Color(34, 34, 34)) * e);
            float tx = px - w / 2 + 15 * u;
            if (it.IsOn != null) { Circle(tx + 4 * u, py, 4 * u, (on ? (sel ? Ink : Accent) : TextLo) * e); tx += 16 * u; }
            Text(label, tx, py - 9 * u, tp, (sel ? Ink : TextHi) * e);
        }
        if (logo != null) { float lh = 52 * u; Logo(cx - LogoW(lh) / 2, cy - lh / 2 - (wheelSel >= 0 ? 10 * u : 0), lh, Accent * e); }
        string mid = wheelSel >= 0 ? "release" : "move mouse";
        Text(mid, cx - TextW(mid, 12 * u) / 2, cy + 26 * u, 12 * u, TextLo * e);
    }

    void DrawNumber(float W, float H)
    {
        if (numT < 0.01f) return;
        float e = EaseOut(numT);
        Rect(0, 0, W, H, Color.Black * (0.55f * e));
        float w = 520 * U, h = 230 * U;
        float x = (W - w) / 2, y = (H - h) / 2 + (1 - e) * 20 * U;
        Shadow(x, y, w, h, 20 * U, 30 * U, Color.Black * (0.6f * e));
        Round(x, y, w, h, 20 * U, new Color(20, 20, 20) * e);
        Logo(x + 26 * U, y + 26 * U, 36 * U, Accent * e);
        Text(numTitle, x + 26 * U + (logo != null ? LogoW(36 * U) + 14 * U : 0), y + 28 * U, 26 * U, TextHi * e);
        Round(x + 26 * U, y + 84 * U, w - 52 * U, 60 * U, 14 * U, new Color(30, 30, 30) * e);
        string v = numText.Length > 0 ? numText : numCur.ToString();
        Text(v, x + 46 * U, y + 96 * U, 32 * U, (numText.Length > 0 ? TextHi : TextLo) * e);
        if ((time * 2) % 2 < 1.2f && numText.Length > 0) Rect(x + 48 * U + TextW(v, 32 * U), y + 98 * U, 3 * U, 32 * U, Accent * e);
        Text("Type a number, Enter to set, Esc to cancel   (" + numMin + " - " + numMax.ToString("N0", Inv) + ")", x + 26 * U, y + 160 * U, 14 * U, TextLo * e);
        Text("Controller: up/down +1, LB/RB 10, left/right 100, A set, B cancel", x + 26 * U, y + 186 * U, 14 * U, TextLo * e);
    }

    void DrawNews(float W, float H)
    {
        if (newsT < 0.01f) return;
        float e = EaseOut(newsT);
        Rect(0, 0, W, H, Color.Black * (0.65f * e));
        float w = 640 * U, h = (150 + NEWS.Length * 32 + 96) * U;
        float x = (W - w) / 2, y = (H - h) / 2 + (1 - e) * 24 * U;
        Shadow(x, y, w, h, 22 * U, 40 * U, Color.Black * (0.6f * e));
        Round(x, y, w, h, 22 * U, new Color(18, 18, 18) * e);
        float lh = 64 * U;
        Logo(x + 28 * U, y + 28 * U, lh, Accent * e);
        float tx = x + 28 * U + (logo != null ? LogoW(lh) + 18 * U : 0);
        Text("What's new in " + VERSION, tx, y + 32 * U, 30 * U, TextHi * e);
        Text("Charlie Murder Mod Menu", tx, y + 70 * U, 16 * U, TextLo * e);
        float ly = y + 128 * U;
        for (int i = 0; i < NEWS.Length; i++)
        {
            if (!NEWS[i].StartsWith(" ")) Circle(x + 40 * U, ly + i * 32 * U + 11 * U, 3.5f * U, Accent * e);
            Text(NEWS[i].Trim(), x + 56 * U, ly + i * 32 * U, 17 * U, TextMid * e);
        }
        RectF lr = NewsLinkRect(W, H);
        lr.Y += (1 - e) * 24 * U;
        bool hot = lr.Contains(mouse);
        Round(lr.X, lr.Y, lr.W, lr.H, 12 * U, new Color(255, 255, 255) * ((hot ? 0.12f : 0.06f) * e));
        float ax = pfp != null ? 50 * U : 16 * U;
        if (pfp != null) Avatar(lr.X + 26 * U, lr.Y + lr.H / 2, 15 * U, e);
        Text("Made by qtjw  -  go listen: " + CREDIT_SC_SHORT, lr.X + ax, lr.Y + 12 * U, 16 * U, (hot ? TextHi : TextMid) * e);
        string hint = newsAge < 0.5f ? "" : "Press any key or click to close";
        Text(hint, x + w / 2 - TextW(hint, 13 * U) / 2, y + h - 30 * U, 13 * U, TextLo * e);
    }

    void DrawExtras(float W, float H)
    {
        DrawPhoto(W, H);
        if (photo) return;
        if (openT <= 0.001f) { DrawHud(W, H); DrawBanners(W, H); }
        DrawPlacement(W, H);
        DrawWheel(W, H);
        DrawNumber(W, H);
        DrawNews(W, H);
    }

    void ExtraActive(List<string> l)
    {
        for (int i = 0; i < 4; i++) { if (pGod[i]) l.Add("P" + (i + 1) + " God"); if (pMagic[i]) l.Add("P" + (i + 1) + " Magic"); }
        if (tAutoRevive) l.Add("Auto-revive");
        if (Math.Abs(dmgMul - 1) > 0.001f) l.Add("Damage " + X(dmgMul, "0.#") + "x");
        if (Math.Abs(toughMul - 1) > 0.001f) l.Add("Tough " + X(toughMul, "0.#") + "x");
        if (tChaos) l.Add("Chaos");
        if (tHorde) l.Add("Horde");
        if (tBossRush) l.Add("Boss rush");
        MutActive(l);
    }

    void ExtraOff()
    {
        for (int i = 0; i < 4; i++) { pGod[i] = false; pMagic[i] = false; }
        tAutoRevive = false; dmgMul = 1f; toughMul = 1f;
        tChaos = false; ChaosEnd(); tHorde = false; tBossRush = false; placeMode = 0;
        MutOff();
    }

    float lastDt;
}
