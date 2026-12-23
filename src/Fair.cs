// Charlie Murder Mod Menu v10 - fair play online.
// Offline: everything works. In any online session (host or not): only things that give no advantage work,
// every cheat is forced off, and gear with edited stats is worn as plain cosmetic clothing.
using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;

partial class ModMenu
{
    const string LOCK_MSG = "Turned off online to keep it fair (emotes and visuals still work)";

    // True from the moment the game starts creating/joining a session until it's fully closed.
    // If the state can't be read it counts as online, so breaking the check doesn't unlock anything.
    bool Locked()
    {
#if TESTBUILD
        string fake = Environment.GetEnvironmentVariable("CM_NETROLE");
        if (!string.IsNullOrEmpty(fake)) return fake != "0";
#endif
        try { return Convert.ToInt32(R.SG("CharlieWin.netplay.NetSession", "state")) != 0 || R.SG("CharlieWin.netplay.NetSession", "session") != null; }
        catch { return true; }
    }

    void FairCheck() { if (Locked()) throw new InvalidOperationException(LOCK_MSG); }

    // ---------- what's allowed online: a list of harmless things, everything else is locked ----------
    static readonly HashSet<string> SafePages = new HashSet<string> { "Settings", "Credits", "Saves" };
    static readonly HashSet<string> SafeRows = new HashSet<string> {
        "Cheats|Hide HUD", "Cheats|Motion blur", "Cheats|Bloom glow", "Cheats|Toggle light glows", "Cheats|Toggle falling leaves",
        "Player|Wave", "Player|Shrug", "Player|Hooray", "Player|Kill me",
        "Players|No other players on this PC yet",
        "Items|Items go straight to inventory",
        "World|Toggle music",
        "Fun|Start photo mode", "Fun|Open my photos folder", "Fun|Best wave",
        "Mutators|Turn all mutators off" };
    static readonly HashSet<string> UnsafeRows = new HashSet<string> { "Settings|Middle mouse button teleports me" };

    bool IsFairOnline(string page, string label)
    {
        string k = page + "|" + label;
        return SafeRows.Contains(k) || (SafePages.Contains(page) && !UnsafeRows.Contains(k));
    }

    // Wraps the item itself, so clicks, sliders, hotkeys, favorites, the wheel and controllers all hit the same lock.
    void LockItem(MenuItem it)
    {
        if (!it.OnlineLocked) return;
        if (it.Do != null) { Action d = it.Do; it.Do = () => { FairCheck(); d(); }; }
        if (it.Set != null) { Action<float> s = it.Set; it.Set = v => { if (!Locked()) s(v); else if (time - lockMsgAt > 3f) { lockMsgAt = time; Msg(LOCK_MSG, false); } }; }
    }
    float lockMsgAt = -99;

    // the game's own debug actions: only visuals, music and "kill me"
    static bool DebugFair(int cat, int idx) { return cat == 5 || (cat == 3 && idx == 18) || (cat == 0 && idx == 14); }

    // ---------- every frame, before cheats run ----------
    // Leaderboards: the game skips uploading scores while this switch of its own is on. It stays on the whole time the
    // mod is running (offline too), so nothing done with the menu can end up on the leaderboards.
    void BlockScores()
    {
        object lb = R.SG("CharlieWin.Game1", "leader");
        if (lb != null) R.S(lb, "writingIsFucked", true);
    }

    bool wasLocked;
    void OnlineTick()
    {
        try { BlockScores(); } catch (Exception e) { LogOnce("scores: " + e.Message); }
        NetRole();
        bool now = Locked();
        if (now)
        {
            bool any = CheatsRunning();
            ForceCheatsOff();
            if (any) Msg("Online: cheats turned off to keep it fair", false);
            try { CleanPlayers(); } catch (Exception e) { LogOnce("fair gear: " + e); }
        }
        else if (wasLocked) { try { PutGearBack(); } catch (Exception e) { LogOnce("fair restore: " + e); } }
        wasLocked = now;
    }

    bool CheatsRunning()
    {
        List<string> l = ActiveCheats();
        l.Remove("No HUD"); l.Remove("Photo mode");
        return l.Count > 0 || placeMode != 0 || pending.Count > 0;
    }

    void ForceCheatsOff()
    {
        tGod = tMagic = tOneHit = tWeapons = tSlowmo = tNoCooldown = tTeamup = tMoney = tFreezeEnemies = tSkillPts = false;
        speedMul = 1f; sizeMul = 1f;
        ExtraOff();
        pending.Clear();
    }

    // ---------- modded gear ----------
    // The game works out a piece of gear's price from its stats when it's rolled and never changes the stats again.
    // So the price is a fingerprint: edited stats don't match it any more, whichever version or tool edited them.
    // The game's netcode replaces effect powers with the effect's type on items that came from another player,
    // so for those only the plain stats are compared (effects can only ever add to a price).
    static bool IsModdedGear(object a)
    {
        int str = R.I(a, "strength"), spd = R.I(a, "speed"), def = R.I(a, "defense"), awe = R.I(a, "awesome");
        float price = R.F(a, "price");
        Array sp = (Array)R.G(a, "attribSpecial");
        int req = 0; bool effects = false, netCopy = true;
        for (int i = 0; i < sp.Length; i++)
        {
            object s = sp.GetValue(i);
            int t = R.I(s, "type"), p = R.I(s, "power");
            if (t == 0) continue;
            if (t < 0 || t > 31 || p < 0) return true;
            effects = true;
            if (p != t) netCopy = false;
            if (t >= 18 && t <= 21) req = Math.Max(req, p);
        }
        long sum = (long)str + spd + def + awe;
        if (str < 0 || spd < 0 || def < 0 || awe < 0 || float.IsNaN(price)) return true;
        if (sum <= 1 && !effects) return false;                      // plain clothes: starter gear and spawned gear

        float slack = 1.5f + Math.Abs(price) * 0.002f;
        if (effects && netCopy) return Math.Pow(sum * 0.5, 1.1) > price + slack;

        float real = (float)R.C(a, "MakePrice", 1);
        if (Math.Abs(real - price) > slack) return true;

        // even with a matching price, stats can't be higher than the item's level allows (the level shows in its requirement)
        int lvl = req > 0 ? Math.Max(8, (req - 60) / 5) : 2;
        double top = 7 * Math.Pow(2, (lvl + 1) * 0.25) * 1.4642 + 6;
        return str > top || def > top || awe > top || spd > 7 * lvl + 1;
    }

    static object PlainCopy(object a)
    {
        object c = Activator.CreateInstance(a.GetType(), a);
        foreach (string f in new[] { "strength", "speed", "defense", "awesome" }) R.S(c, f, 0);
        Array sp = (Array)R.G(c, "attribSpecial");
        for (int i = 0; i < sp.Length; i++) { object s = sp.GetValue(i); R.S(s, "type", 0); R.S(s, "power", 0); sp.SetValue(s, i); }
        return c;
    }

    class SwappedGear { public object Clothes, Real, Plain; }
    List<SwappedGear> swappedGear = new List<SwappedGear>();
    class CutStat { public int[] Stat; public int Idx, Extra; }
    List<CutStat> cutStats = new List<CutStat>();
    HashSet<object> warnedAbout = new HashSet<object>();

    // Swaps modded stats on worn clothes for plain ones. The inventory copy (the one that's saved) isn't touched.
    int CleanWorn(Array clothes, bool remember)
    {
        int n = 0;
        foreach (object w in clothes)
        {
            object a = w == null ? null : R.G(w, "attribs");
            if (a == null || !IsModdedGear(a)) continue;
            object plain = PlainCopy(a);
            R.S(w, "attribs", plain);
            if (remember) swappedGear.Add(new SwappedGear { Clothes = w, Real = a, Plain = plain });
            n++;
        }
        return n;
    }

    // Skill stats stop at 5 per level in the real game.
    int CutStats(int[] st, int level)
    {
        int n = 0, max = 5 * level + 10;
        if (level <= 0) return 0;
        for (int i = 0; i < 4 && i < st.Length; i++)
            if (st[i] > max) { cutStats.Add(new CutStat { Stat = st, Idx = i, Extra = st[i] - max }); st[i] = max; n++; }
        return n;
    }

    void CleanPlayers()
    {
        if (!InGame()) return;
        Array chars = Chars();
        Dictionary<object, object> owner = new Dictionary<object, object>();
        foreach (object p in LocalPlayers()) { object pc = CharOf(p); if (pc != null) owner[pc] = p; }
        for (int i = 0; i < 4 && i < chars.Length; i++)
        {
            object c = chars.GetValue(i);
            if (c == null || !R.B(c, "exists")) continue;
            object stats = R.G(c, "stats"), p;
            bool mine = owner.TryGetValue(c, out p);
            int gear = CleanWorn((Array)R.G(stats, "clothes"), mine);
            if (mine)
            {
                int cut = CutStats((int[])R.G(stats, "stat"), PlayerLevel(p));
                if (gear > 0) { R.S(R.G(p, "net"), "needsNetWriteClothes", true); Msg("Modded gear doesn't work online - it's just for looks here", false); }
                if (cut > 0) { R.S(R.G(p, "net"), "needsNetWriteStats", true); Msg("Modded stats are capped online", false); }
            }
            else if (gear > 0 && warnedAbout.Add(c)) Msg("Player " + (i + 1) + " is wearing modded gear", false);
        }
        // modded gear dropped on the floor loses its stats too, so it can't be handed to someone else
        foreach (object l in (Array)R.G(R.SG("CharlieWin.Game1", "lootMgr"), "loot")) CleanLoot(l);
        System.Collections.IList sending = R.G(R.SG("CharlieWin.Game1", "lootMgr"), "clientNetSendLoot") as System.Collections.IList;
        if (sending != null) foreach (object l in sending) CleanLoot(l);
    }

    void CleanLoot(object loot)
    {
        object w = loot == null || !R.B(loot, "exists") ? null : R.G(loot, "clothes");
        if (w != null && IsModdedGear(R.G(w, "attribs"))) R.S(w, "attribs", PlainCopy(R.G(w, "attribs")));
    }

    void PutGearBack()
    {
        foreach (SwappedGear g in swappedGear) if (R.G(g.Clothes, "attribs") == g.Plain) R.S(g.Clothes, "attribs", g.Real);
        foreach (CutStat s in cutStats) s.Stat[s.Idx] += s.Extra;
        if (swappedGear.Count + cutStats.Count > 0) Msg("Offline again - your modded gear works");
        swappedGear.Clear(); cutStats.Clear(); warnedAbout.Clear();
    }

#if TESTBUILD
    void FairTest()
    {
        Type at = R.T("ClothesEdit.clothes.ClothesAttribs");
        MethodInfo roll = at.GetMethod("Randomize", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(int), typeof(int), typeof(int) }, null);
        Array cat = (Array)R.G(R.SG("CharlieWin.Game1", "clothes"), "catalog");
        int templ = 0, templBad = 0, legit = 0, legitBad = 0, net = 0, netBad = 0, ed = 0, edMiss = 0, netEd = 0, netEdMiss = 0, fx = 0, fxMiss = 0, forged = 0, forgedMiss = 0;
        List<object> baseA = new List<object>(), baseC = new List<object>();
        foreach (object c in cat) { if (c == null) continue; object a = R.G(c, "attribs"); if (a == null || R.G(a, "name") == null) continue; templ++; if (IsModdedGear(a)) { templBad++; if (templBad < 4) Launcher.Log("FAIR template flagged: " + R.G(a, "name")); } baseA.Add(a); baseC.Add(c); }
        for (int lvl = 1; lvl <= 60; lvl++) for (int rar = 0; rar <= 4; rar++) for (int k = 0; k < baseA.Count; k++)
        {
            object a = Activator.CreateInstance(at, baseA[k]);
            roll.Invoke(a, new object[] { lvl, R.I(baseC[k], "type"), rar });
            legit++; if (IsModdedGear(a)) { if (legitBad++ < 6) Launcher.Log("FAIR legit flagged lvl " + lvl + " rar " + rar + " " + Desc(a)); }
            object n = Activator.CreateInstance(at, a); Array sp = (Array)R.G(n, "attribSpecial");
            for (int i = 0; i < sp.Length; i++) { object s = sp.GetValue(i); R.S(s, "power", R.I(s, "type")); sp.SetValue(s, i); }
            net++; if (IsModdedGear(n)) { if (netBad++ < 6) Launcher.Log("FAIR net copy flagged lvl " + lvl + " " + Desc(n)); }
            foreach (string f in new[] { "strength", "defense", "awesome", "speed" })
            {
                int big = (R.I(a, "strength") + R.I(a, "defense") + R.I(a, "awesome") + R.I(a, "speed")) * 2 + 99;
                object e = Activator.CreateInstance(at, a); R.S(e, f, big); ed++; if (!IsModdedGear(e)) { if (edMiss++ < 4) Launcher.Log("FAIR edit missed " + Desc(e)); }
                object e2 = Activator.CreateInstance(at, n); R.S(e2, f, big); netEd++; if (!IsModdedGear(e2)) netEdMiss++;
                object e3 = Activator.CreateInstance(at, e); R.S(e3, "price", (float)R.C(e3, "MakePrice", 1)); forged++; if (!IsModdedGear(e3)) forgedMiss++;
            }
            object x = Activator.CreateInstance(at, a); Array xs = (Array)R.G(x, "attribSpecial"); object x0 = xs.GetValue(0); R.S(x0, "type", 9); R.S(x0, "power", 500); xs.SetValue(x0, 0);
            fx++; if (!IsModdedGear(x)) fxMiss++;
        }
        Launcher.Log("FAIR honest gear wrongly flagged: templates " + templBad + "/" + templ + ", rolled " + legitBad + "/" + legit + ", net copies " + netBad + "/" + net);
        Launcher.Log("FAIR modded gear missed: stats " + edMiss + "/" + ed + ", net stats " + netEdMiss + "/" + netEd + ", effects " + fxMiss + "/" + fx + ", forged price " + forgedMiss + "/" + forged);

        // clean + put back
        object cl = CopyClothes(baseC[0]); object ca = R.G(cl, "attribs"); R.S(ca, "strength", 5000);
        Array worn = Array.CreateInstance(cl.GetType(), 4); worn.SetValue(cl, 0);
        int cleaned = CleanWorn(worn, true); int during = R.I(R.G(cl, "attribs"), "strength"); bool again = CleanWorn(worn, true) == 0;
        int[] st = { 200, 10, 10, 10 }; CutStats(st, 5); int cutTo = st[0];
        PutGearBack();
        Launcher.Log("FAIR swap: cleaned " + cleaned + ", strength online " + during + ", stable " + again + ", offline again " + R.I(R.G(cl, "attribs"), "strength") + "; stat 200 online " + cutTo + ", offline " + st[0]);

        object lb = R.SG("CharlieWin.Game1", "leader");
        if (lb == null || !R.B(lb, "writingIsFucked")) Launcher.Log("FAIR scores: NOT BLOCKED, upload not tried");
        else
        {
            long[] z = new long[4];
            R.C(lb, "Write", 0, z, z, z, z, z);
            Launcher.Log("FAIR scores: switch " + R.B(lb, "writingIsFucked") + ", upload started: " + (R.G(lb, "writerThread") != null));
        }

        // turn everything on and poke every row; locked rows must do nothing
        tGod = tOneHit = tMoney = tSlowmo = tChaos = tHorde = mGlass = mLowGrav = tAutoRevive = true; speedMul = 4; dmgMul = 10; mEnemySize = 3; pGod[0] = true;
        OnlineTick();
        Launcher.Log("FAIR locked=" + Locked() + " netstate=" + R.SG("CharlieWin.netplay.NetSession", "state") + " cheats still on after a tick: [" + string.Join(", ", ActiveCheats().ToArray()) + "]");
        int blocked = 0, open2 = 0; List<string> allowed = new List<string>(), leaked = new List<string>();
        foreach (Page p in pages)
        {
            if (p.Dynamic || !EnsureBuilt(p)) { if (!p.Dynamic) Launcher.Log("FAIR page not built here: " + p.Title); continue; }
            foreach (MenuItem it in p.Items)
            {
                if (it.Header) continue;
                if (!it.OnlineLocked) { open2++; if (!SafePages.Contains(p.Title)) allowed.Add(it.Key); continue; }
                if (it.Set != null) { float b = it.Get(); it.Set(it.Max); if (it.Get() != b) leaked.Add(it.Key); else blocked++; }
                else { try { it.Do(); leaked.Add(it.Key); } catch (InvalidOperationException e) { if (e.Message == LOCK_MSG) blocked++; else leaked.Add(it.Key); } catch { leaked.Add(it.Key); } }
            }
        }
        Launcher.Log("FAIR rows: blocked " + blocked + ", leaked [" + string.Join(", ", leaked.ToArray()) + "], allowed " + open2 + " incl. " + string.Join(", ", allowed.ToArray()));
        Launcher.Log("FAIRTEST done");
    }
    static string Desc(object a)
    {
        string s = R.G(a, "name") + " s" + R.I(a, "strength") + " sp" + R.I(a, "speed") + " d" + R.I(a, "defense") + " a" + R.I(a, "awesome") + " price " + R.F(a, "price") + " calc " + R.C(a, "MakePrice", 1);
        foreach (object x in (Array)R.G(a, "attribSpecial")) s += " " + R.I(x, "type") + ":" + R.I(x, "power");
        return s;
    }
#endif
}
