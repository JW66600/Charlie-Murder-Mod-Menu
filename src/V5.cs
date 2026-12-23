// Charlie Murder Mod Menu v5 - photo mode, mutators and the gear editor.
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

partial class ModMenu
{
    // =====================================================================
    // PHOTO MODE
    // =====================================================================
    bool photo, photoFrozen, photoHint = true, photoShot;
    Vector2 camScroll; float camZoom, savedZoom, photoFlash;
    int sPhotoKey = 0;
    string lastPhoto;

    static string PhotoDir()
    {
        string pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrEmpty(pics)) pics = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
        return Path.Combine(pics, "Charlie Murder Photos");
    }

    void StartPhoto()
    {
        if (!InLevel()) { Msg("Get into a level first!", false); return; }
        Close();
        wheelOpen = false; placeMode = 0;
        photo = true; photoFrozen = true; photoHint = true; photoShot = false;
        camScroll = (Vector2)R.SG("MapEdit.ScrollManager", "scroll");
        camZoom = savedZoom = (float)R.SG("MapEdit.ScrollManager", "zoom");
        try { R.SS("CharlieWin.debug.DebugCam", "hideHud", true); } catch { }
    }

    void StopPhoto()
    {
        if (!photo) return;
        photo = false;
        try
        {
            R.SS("CharlieWin.debug.DebugMgr", "stepEnabled", false);
            R.SS("CharlieWin.debug.DebugMgr", "stepping", false);
            R.SS("CharlieWin.debug.DebugCam", "hideHud", tHideHud);
            R.SS("MapEdit.ScrollManager", "zoom", savedZoom);
            R.SC("MapEdit.ScrollManager", "UpdateCannedValues");
        }
        catch { }
    }

    void HandlePhoto(KeyboardState ks, MouseState ms, float dt)
    {
        if (!InGame()) { StopPhoto(); return; }
        if (Pressed(ks, Keys.Escape) || Pressed(ks, MenuKey) || PadPressed(Buttons.B) || PadMenuCombo()) { StopPhoto(); Msg("Photo mode off"); return; }
        if (Pressed(ks, Keys.Space) || PadPressed(Buttons.Y)) { photoFrozen = !photoFrozen; Msg(photoFrozen ? "Frozen" : "Moving"); }
        if (Pressed(ks, Keys.H) || PadPressed(Buttons.X)) photoHint = !photoHint;
        if (Pressed(ks, Keys.R) || PadPressed(Buttons.LeftStick))
        {
            camZoom = savedZoom;
            try { object me = Me(); Vector3 l = (Vector3)R.G(me, "loc"); camScroll = new Vector2(l.X, l.Y - l.Z - 200); } catch { }
        }
        if (Pressed(ks, Keys.Enter) || Pressed(ks, Keys.P) || PadPressed(Buttons.A)) photoShot = true;

        float k = 1f;
        try { k = ((float[])R.SG("MapEdit.ScrollManager", "cannedDepth"))[0]; } catch { }
        if (k < 0.01f) k = 0.01f;
        float speed = 900f * U * dt / k * (ks.IsKeyDown(Keys.LeftShift) || ks.IsKeyDown(Keys.RightShift) ? 2.5f : 1f);
        Vector2 dir = Vector2.Zero;
        if (ks.IsKeyDown(Keys.A) || ks.IsKeyDown(Keys.Left)) dir.X -= 1;
        if (ks.IsKeyDown(Keys.D) || ks.IsKeyDown(Keys.Right)) dir.X += 1;
        if (ks.IsKeyDown(Keys.W) || ks.IsKeyDown(Keys.Up)) dir.Y -= 1;
        if (ks.IsKeyDown(Keys.S) || ks.IsKeyDown(Keys.Down)) dir.Y += 1;
        Vector2 st = PadStick(); dir += new Vector2(st.X, -st.Y);
        camScroll += dir * speed;
        if (ms.LeftButton == ButtonState.Pressed && prevMs.LeftButton == ButtonState.Pressed)
            camScroll -= new Vector2(ms.X - prevMs.X, ms.Y - prevMs.Y) / k;

        int wheel = ms.ScrollWheelValue - prevMs.ScrollWheelValue;
        if (wheel != 0) camZoom += wheel / 120f;
        if (ks.IsKeyDown(Keys.E) || ks.IsKeyDown(Keys.OemPlus) || PadDown(Buttons.RightTrigger)) camZoom += 8f * dt;
        if (ks.IsKeyDown(Keys.Q) || ks.IsKeyDown(Keys.OemMinus) || PadDown(Buttons.LeftTrigger)) camZoom -= 8f * dt;
        camZoom = MathHelper.Clamp(camZoom, -45f, -1f);
    }

    // called every frame after the game has moved its camera
    void PhotoTick(float dt)
    {
        if (photoFlash > 0) photoFlash = Math.Max(0, photoFlash - dt * 3f);
        if (!photo) return;
        R.SS("CharlieWin.debug.DebugMgr", "stepEnabled", photoFrozen && !Locked());
        R.SS("CharlieWin.debug.DebugMgr", "stepping", photoFrozen && !Locked());
        R.SS("CharlieWin.debug.DebugCam", "hideHud", true);
        R.SS("MapEdit.ScrollManager", "scroll", camScroll);
        R.SS("MapEdit.ScrollManager", "zoom", camZoom);
        R.SC("MapEdit.ScrollManager", "UpdateCannedValues");
    }

    // grabs the finished game picture before the menu draws on top of it
    void TakePhotoIfAsked()
    {
        if (!photoShot) return;
        photoShot = false;
        try
        {
            int w = GraphicsDevice.PresentationParameters.BackBufferWidth, h = GraphicsDevice.PresentationParameters.BackBufferHeight;
            Color[] data = new Color[w * h];
            GraphicsDevice.GetBackBufferData(data);
            for (int i = 0; i < data.Length; i++) data[i].A = 255;
            string dir = PhotoDir();
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "Charlie Murder " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png");
            using (Texture2D t = new Texture2D(GraphicsDevice, w, h))
            {
                t.SetData(data);
                using (FileStream fs = File.Create(file)) t.SaveAsPng(fs, w, h);
            }
            lastPhoto = file;
            photoFlash = 1f;
            Msg("Picture saved to Pictures > Charlie Murder Photos");
        }
        catch (Exception e) { Msg("Couldn't save the picture", false); Launcher.Log("photo: " + e); }
    }

    void DrawPhoto(float W, float H)
    {
        if (photoFlash > 0) Rect(0, 0, W, H, Color.White * (photoFlash * photoFlash * 0.6f));
        if (!photo || !photoHint) return;
        string[] parts = padActive
            ? new[] { "PHOTO MODE", "Stick  move", "LT/RT  zoom", "Y  " + (photoFrozen ? "unfreeze" : "freeze"), "A  save picture", "X  hide this", "B  exit" }
            : new[] { "PHOTO MODE", "WASD / drag  move", "Wheel / Q E  zoom", "Space  " + (photoFrozen ? "unfreeze" : "freeze"), "Enter  save picture", "R  reset", "H  hide this", "Esc  exit" };
        float u = H / 1080f, px = 16 * u, gap = 26 * u;
        float w = 36 * u;
        foreach (string s in parts) w += TextW(s, px) + gap;
        w -= gap;
        float x = (W - w) / 2, y = H - 74 * u;
        Shadow(x, y, w, 46 * u, 23 * u, 14 * u, Color.Black * 0.5f);
        Round(x, y, w, 46 * u, 23 * u, PanelBg * 0.92f);
        float tx = x + 18 * u;
        for (int i = 0; i < parts.Length; i++)
        {
            Text(parts[i], tx, y + 13 * u, px, i == 0 ? TextHi : new Color(170, 170, 170));
            tx += TextW(parts[i], px) + gap;
        }
    }

    // =====================================================================
    // MUTATORS
    // =====================================================================
    bool mLowGrav, mExplode, mPinata, mVampire, mGlass;
    float mEnemySize = 1f, mEnemySpeed = 1f;
    Dictionary<object, float> mTrajZ = new Dictionary<object, float>();
    Dictionary<object, float> mHp = new Dictionary<object, float>();
    Dictionary<object, float> mBaseSize = new Dictionary<object, float>(), mLastSize = new Dictionary<object, float>();
    Dictionary<object, float> mBaseRun = new Dictionary<object, float>(), mLastRun = new Dictionary<object, float>();
    Dictionary<object, float> mPlayerHp = new Dictionary<object, float>();

    float EffDmg() { return dmgMul * (mGlass ? 4f : 1f); }

    List<MenuItem> BuildMutatorsPage()
    {
        return new List<MenuItem> {
            MenuItem.Hdr("Rules"),
            MenuItem.Tog("Low gravity (everyone floats)", () => mLowGrav, () => { mLowGrav = !mLowGrav; mTrajZ.Clear(); }),
            MenuItem.Tog("Exploding enemies (they blow up when they die)", () => mExplode, () => mExplode = !mExplode),
            MenuItem.Tog("Pinata enemies (extra loot + hearts)", () => mPinata, () => mPinata = !mPinata),
            MenuItem.Tog("Vampire (kills heal you)", () => mVampire, () => mVampire = !mVampire),
            MenuItem.Tog("Glass cannon (4x damage, one hit kills you)", () => mGlass, () => { mGlass = !mGlass; mPlayerHp.Clear(); }),
            MenuItem.Hdr("Enemies"),
            MenuItem.Sld("Enemy size", () => mEnemySize, v => mEnemySize = v, 0.4f, 3f, 0.1f, v => Math.Abs(v - 1) < 0.001f ? "Normal" : X(v, "0.0") + "x"),
            MenuItem.Sld("Enemy speed", () => mEnemySpeed, v => mEnemySpeed = v, 0.3f, 3f, 0.1f, v => Math.Abs(v - 1) < 0.001f ? "Normal" : X(v, "0.0") + "x"),
            MenuItem.Hdr("Presets"),
            MenuItem.Act("Party mode (low gravity + exploding + pinata)", () => { mLowGrav = mExplode = mPinata = true; mTrajZ.Clear(); Msg("Party mode on"); }),
            MenuItem.Act("Nightmare (giant fast enemies + glass cannon)", () => { mEnemySize = 2f; mEnemySpeed = 1.8f; mGlass = true; mPlayerHp.Clear(); Msg("Good luck"); }),
            MenuItem.Act("Turn all mutators off", () => { MutOff(); Msg("Mutators off"); }),
        };
    }

    void MutOff()
    {
        mLowGrav = mExplode = mPinata = mVampire = mGlass = false;
        mEnemySize = 1f; mEnemySpeed = 1f;
        mTrajZ.Clear(); mPlayerHp.Clear();
    }

    void MutActive(List<string> l)
    {
        if (photo) l.Add("Photo mode");
        if (mLowGrav) l.Add("Low gravity");
        if (mExplode) l.Add("Exploding enemies");
        if (mPinata) l.Add("Pinata");
        if (mVampire) l.Add("Vampire");
        if (mGlass) l.Add("Glass cannon");
        if (Math.Abs(mEnemySize - 1) > 0.001f) l.Add("Enemy size " + X(mEnemySize, "0.0") + "x");
        if (Math.Abs(mEnemySpeed - 1) > 0.001f) l.Add("Enemy speed " + X(mEnemySpeed, "0.0") + "x");
    }

    void MutTick(Array chars)
    {
        if (photo && photoFrozen) return;
        object me = null; try { me = Me(); } catch { }
        HashSet<object> seen = new HashSet<object>();
        List<object> died = new List<object>();
        for (int i = 0; i < chars.Length; i++)
        {
            object c = chars.GetValue(i);
            if (c == null || !R.B(c, "exists")) continue;
            seen.Add(c);

            // low gravity: soften the pull down while in the air
            if (mLowGrav)
            {
                Vector3 tr = (Vector3)R.G(c, "traj");
                float prev;
                if (R.I(c, "state") == 1 && mTrajZ.TryGetValue(c, out prev))
                {
                    float d = tr.Z - prev;
                    if (Math.Abs(d) < 250f && Math.Abs(d) > 0.0001f) { tr.Z = prev + d * 0.35f; R.S(c, "traj", tr); }
                }
                mTrajZ[c] = tr.Z;
            }

            if (i < 4) continue;
            if (!IsEnemy(c)) continue;

            // deaths
            float hp = R.F(c, "hp"), last;
            if (mHp.TryGetValue(c, out last) && last > 0 && hp <= 0) died.Add(c);
            mHp[c] = hp;

            // size / speed
            MutScale(c, "size", mEnemySize, mBaseSize, mLastSize);
            MutScale(c, "runSpeed", mEnemySpeed, mBaseRun, mLastRun);
        }

        foreach (object c in died)
        {
            Vector3 loc = (Vector3)R.G(c, "loc");
            if (mExplode)
            {
                try { R.C(R.SG("CharlieWin.Game1", "pMan"), "MakeExplode", loc + new Vector3(0, 0, 100)); } catch (Exception e) { LogOnce("explode: " + e.Message); }
                if (me != null)
                    for (int i = 4; i < chars.Length; i++)
                    {
                        object o = chars.GetValue(i);
                        if (o == c || !IsEnemy(o) || R.F(o, "hp") <= 0) continue;
                        Vector3 ol = (Vector3)R.G(o, "loc");
                        if (Math.Abs(ol.X - loc.X) > 300 || Math.Abs(ol.Y - loc.Y) > 140) continue;
                        float mhp = 100; try { mhp = (float)R.C(o, "GetMaxHP"); } catch { }
                        float dmg = mhp * (R.B(o, "boss") ? 0.05f : 0.35f);
                        try { R.C(o, "Damage", dmg, me, 0f); } catch (Exception e) { LogOnce("explode dmg: " + e.Message); }
                    }
            }
            if (mPinata)
            {
                try
                {
                    object cu = R.G(c, "charUpdate");
                    R.C(cu, "DropLoot");
                    R.C(cu, "TryDropHeart", 1f);
                }
                catch (Exception e) { LogOnce("pinata: " + e.Message); }
            }
            if (mVampire)
                foreach (object p in LocalPlayers())
                {
                    object pc = CharOf(p);
                    if (pc == null || R.F(pc, "hp") <= 0) continue;
                    float mx = (float)R.C(pc, "GetMaxHP");
                    R.S(pc, "hp", Math.Min(mx, R.F(pc, "hp") + mx * 0.15f));
                }
        }

        // glass cannon: any hit takes you down
        if (mGlass && !tGod)
            foreach (object p in LocalPlayers())
            {
                object pc = CharOf(p);
                if (pc == null || godSet.Contains(pc)) continue;
                float hp = R.F(pc, "hp"), last;
                if (mPlayerHp.TryGetValue(pc, out last) && hp < last - 0.01f && hp > 0)
                {
                    try { R.C(pc, "Damage", 99999f, null, 0f); } catch { R.S(pc, "hp", 0f); }
                    hp = R.F(pc, "hp");
                }
                mPlayerHp[pc] = hp;
            }

        CleanDict(mHp, seen); CleanDict(mTrajZ, seen);
        CleanDict(mBaseSize, seen); CleanDict(mLastSize, seen);
        CleanDict(mBaseRun, seen); CleanDict(mLastRun, seen);
    }

    void MutScale(object c, string field, float mul, Dictionary<object, float> baseV, Dictionary<object, float> lastV)
    {
        float v = R.F(c, field), lv;
        bool had = lastV.TryGetValue(c, out lv);
        if (Math.Abs(mul - 1f) > 0.001f)
        {
            if (!had || Math.Abs(v - lv) > 0.0001f) baseV[c] = v;
            float nv = baseV[c] * mul;
            lastV[c] = nv;
            R.S(c, field, nv);
        }
        else if (had)
        {
            if (Math.Abs(v - lv) < 0.0001f) R.S(c, field, baseV[c]);
            lastV.Remove(c); baseV.Remove(c);
        }
    }

    static void CleanDict(Dictionary<object, float> d, HashSet<object> keep)
    {
        if (d.Count == 0) return;
        List<object> gone = null;
        foreach (object k in d.Keys) if (!keep.Contains(k)) { if (gone == null) gone = new List<object>(); gone.Add(k); }
        if (gone != null) foreach (object k in gone) d.Remove(k);
    }

    // =====================================================================
    // GEAR EDITOR
    // =====================================================================
    static readonly string[] SlotNames = { "Shirt", "Hat", "Gloves", "Shoes" };
    static readonly string[] RarityNames = { "Normal", "Rare", "Super rare", "Epic", "Super epic" };
    static readonly string[] EffectNames = {
        "None", "Fire attack", "Lightning attack", "Poison attack", "Acid attack",
        "Fire defense", "Lightning defense", "Poison defense", "Acid defense",
        "Health steal", "Knockback", "Faster magic cooldown", "Wounding", "Cripple", "Critical hits",
        "Ice attack", "Soul fire attack", "Health boost",
        "Needs strength", "Needs speed", "Needs defense", "Needs AnarChi",
        "Multiplier", "Hit cooldown", "Shockwave", "Shockwave on landing", "Shockwave on counter",
        "Stasis", "Uppercut", "Dive kick", "Blink", "Bruiser" };
    static readonly int[] AddableEffects = { 1, 2, 3, 4, 15, 16, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 17, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31 };
    int[] addPick = new int[4];
    Dictionary<object, object> gearOriginal = new Dictionary<object, object>();

    string EffectName(int t) { return t >= 0 && t < EffectNames.Length ? EffectNames[t] : "Effect " + t; }

    object WornClothes(int slot)
    {
        object st = R.G(Me(), "stats");
        Array cl = (Array)R.G(st, "clothes");
        return slot < cl.Length ? cl.GetValue(slot) : null;
    }

    // the inventory copy of the worn item (that's the one that gets saved)
    object InvClothes(object worn)
    {
        try
        {
            object st = R.G(Me(), "stats");
            int type = R.I(worn, "type");
            int[] idx = (int[])R.G(st, "clothesInvIdx");
            Array loot = (Array)R.G(R.G(MainPlayer(), "inv"), "invLoot");
            if (type >= 0 && type < idx.Length && idx[type] >= 0 && idx[type] < loot.Length)
            {
                object il = loot.GetValue(idx[type]);
                object ic = il == null ? null : R.G(il, "clothes");
                if (ic != null && R.I(ic, "type") == type) return ic;
            }
        }
        catch (Exception e) { LogOnce("inv clothes: " + e.Message); }
        return null;
    }

    // run an edit on both the worn copy and the inventory copy
    void EditGear(int slot, Action<object> edit)
    {
        FairCheck();
        object worn = WornClothes(slot);
        if (worn == null) { Msg("Nothing on that slot", false); return; }
        object inv = InvClothes(worn);
        object key = inv ?? worn;
        if (!gearOriginal.ContainsKey(key))
        {
            object a = R.G(key, "attribs");
            gearOriginal[key] = Activator.CreateInstance(a.GetType(), a);
        }
        edit(R.G(worn, "attribs"));
        if (inv != null) edit(R.G(inv, "attribs"));
    }

    int GearStat(int slot, string f) { try { return R.I(R.G(WornClothes(slot), "attribs"), f); } catch { return 0; } }

    string GearName(object clothes)
    {
        try
        {
            object a = R.G(clothes, "attribs");
            string s = null;
            object dn = R.G(a, "drawName"), nm = R.G(a, "name");
            if (dn != null) s = dn.ToString();
            if (string.IsNullOrEmpty(s) && nm != null) s = nm.ToString();
            if (string.IsNullOrEmpty(s)) { object p = R.G(clothes, "path"); if (p != null) s = Path.GetFileNameWithoutExtension(p.ToString()); }
            return string.IsNullOrEmpty(s) ? "(no name)" : Pretty(s);
        }
        catch { return "(no name)"; }
    }

    List<MenuItem> BuildGearEditPage()
    {
        List<MenuItem> l = new List<MenuItem>();
        object st;
        try { st = R.G(Me(), "stats"); }
        catch { l.Add(MenuItem.Hdr("Get into a level first")); return l; }
        Array cl = (Array)R.G(st, "clothes");
        string[] fields = { "strength", "speed", "defense", "awesome" };
        string[] labels = { "Strength", "Speed", "Defense", "AnarChi" };
        bool any = false;
        for (int s = 0; s < cl.Length; s++)
        {
            object worn = cl.GetValue(s);
            if (worn == null) continue;
            any = true;
            int slot = s;
            int type = R.I(worn, "type");
            string slotName = type >= 0 && type < SlotNames.Length ? SlotNames[type] : "Slot " + s;
            l.Add(MenuItem.Hdr(slotName + ": " + GearName(worn)));
            for (int f = 0; f < 4; f++)
            {
                string fld = fields[f], lab = labels[f];
                l.Add(MenuItem.Val(slotName + " " + lab, () => GearStat(slot, fld).ToString(), () =>
                    AskNumber(slotName + " " + lab, GearStat(slot, fld), 0, 99999, v => { EditGear(slot, a => R.S(a, fld, v)); Msg(slotName + " " + lab + " = " + v); })));
            }
            l.Add(MenuItem.Val(slotName + " rarity", () => { int r = GearStat(slot, "rarity"); return r >= 0 && r < RarityNames.Length ? RarityNames[r] : r.ToString(); }, () =>
                EditGear(slot, a => R.S(a, "rarity", (R.I(a, "rarity") + 1) % RarityNames.Length))));

            // effects
            for (int j = 0; j < 4; j++)
            {
                int jj = j;
                l.Add(MenuItem.Val(slotName + " effect " + (j + 1), () => EffectText(slot, jj), () =>
                {
                    int t = SpecialType(slot, jj);
                    if (t == 0) { Msg("Empty - use 'Add effect' below", false); return; }
                    AskNumber(EffectName(t) + " power (0 removes it)", SpecialPower(slot, jj), 0, 99999, v => { SetSpecial(slot, jj, v == 0 ? 0 : t, v); Msg(v == 0 ? "Effect removed" : EffectName(t) + " = " + v); });
                }));
            }
            l.Add(MenuItem.Val(slotName + " pick effect to add", () => EffectName(AddableEffects[addPick[slot % 4]]), () => addPick[slot % 4] = (addPick[slot % 4] + 1) % AddableEffects.Length));
            l.Add(MenuItem.Act(slotName + " add that effect", () =>
            {
                int t = AddableEffects[addPick[slot % 4]];
                int free = -1;
                for (int j = 0; j < 4; j++) if (SpecialType(slot, j) == 0) { free = j; break; }
                if (free < 0) { Msg("All 4 effect slots are full - set one to 0 first", false); return; }
                AskNumber(EffectName(t) + " power", 10, 1, 99999, v => { SetSpecial(slot, free, t, v); Msg("Added " + EffectName(t)); });
            }));
            l.Add(MenuItem.Act(slotName + " max it out", () => { EditGear(slot, a => { foreach (string fld in fields) R.S(a, fld, 99); R.S(a, "rarity", 4); }); Msg(slotName + " maxed"); }));
            l.Add(MenuItem.Act(slotName + " reset to how it was", () => ResetGear(slot)));
        }
        if (!any) l.Add(MenuItem.Hdr("You're not wearing anything"));
        return l;
    }

    int SpecialType(int slot, int j)
    {
        try { Array sp = (Array)R.G(R.G(WornClothes(slot), "attribs"), "attribSpecial"); return R.I(sp.GetValue(j), "type"); } catch { return 0; }
    }

    int SpecialPower(int slot, int j)
    {
        try { Array sp = (Array)R.G(R.G(WornClothes(slot), "attribs"), "attribSpecial"); return R.I(sp.GetValue(j), "power"); } catch { return 0; }
    }

    string EffectText(int slot, int j)
    {
        int t = SpecialType(slot, j);
        return t == 0 ? "empty" : EffectName(t) + " " + SpecialPower(slot, j);
    }

    void SetSpecial(int slot, int j, int type, int power)
    {
        EditGear(slot, a =>
        {
            Array sp = (Array)R.G(a, "attribSpecial");
            object v = sp.GetValue(j);          // boxed struct
            R.S(v, "type", type);
            R.S(v, "power", type == 0 ? 0 : power);
            sp.SetValue(v, j);
        });
    }

    void ResetGear(int slot)
    {
        FairCheck();
        object worn = WornClothes(slot);
        if (worn == null) return;
        object inv = InvClothes(worn);
        object key = inv ?? worn, orig;
        if (!gearOriginal.TryGetValue(key, out orig)) { Msg("That one hasn't been changed", false); return; }
        R.S(worn, "attribs", Activator.CreateInstance(orig.GetType(), orig));
        if (inv != null) R.S(inv, "attribs", Activator.CreateInstance(orig.GetType(), orig));
        gearOriginal.Remove(key);
        Msg("Put back to normal");
    }
}
