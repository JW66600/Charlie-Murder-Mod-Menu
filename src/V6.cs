// Charlie Murder Mod Menu v6 - safety stuff:
// one-click updates, automatic save backups, crash protection + crash reports.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

// ---------------- runs outside the menu (launcher side) ----------------
static class Safety
{
    const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    public const int AUTO_KEEP = 5;
    public static string Dir;                 // %APPDATA%\CharlieMurder
    public static bool CrashedLastTime;       // show a toast once the game is up
    public static int Recovered;
    public static bool GaveUp;                // a report for this crash is already written              // how many times we kept the game going this session
    static List<DateTime> recent = new List<DateTime>();

    public static string ReportsDir { get { return Path.Combine(Dir, "ModMenu Crash Reports"); } }
    public static string BackupsDir { get { return Path.Combine(Dir, "ModMenu Backups"); } }
    static string FlagPath { get { return Path.Combine(Dir, "modmenu_crashed.txt"); } }

    // Called first thing in Main: keep the last log, clean up after an update, note a crash from last time.
    public static void Startup(string dir, string[] args)
    {
        Dir = dir;
        // after "Restart now" the new copy waits for the old one to close
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "-waitpid")
            {
                int pid;
                if (int.TryParse(args[i + 1], out pid))
                    try { System.Diagnostics.Process.GetProcessById(pid).WaitForExit(20000); } catch { }
            }
        try { string old = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CharlieMurder_ModMenu.exe.old"); if (File.Exists(old)) File.Delete(old); } catch { }
        try { if (File.Exists(Launcher.LogPath)) File.Copy(Launcher.LogPath, Path.Combine(dir, "modmenu.prev.log"), true); } catch { }
        try { if (File.Exists(FlagPath)) { CrashedLastTime = true; File.Delete(FlagPath); } } catch { }
        AppDomain.CurrentDomain.UnhandledException += (s, e) => { try { WriteReport(e.ExceptionObject as Exception, "the game closed"); } catch { } };
    }

    // ---------- automatic save backups ----------
    public static void AutoBackup()
    {
        try
        {
            string ini = Path.Combine(Dir, "modmenu.ini");
            if (File.Exists(ini)) foreach (string line in File.ReadAllLines(ini)) if (line.Trim() == "autobackup=0") { Launcher.Log("auto backup off"); return; }
            string save = Path.Combine(Launcher.ActiveSaveDir ?? Dir, "game.sav");
            if (!File.Exists(save)) return;
            Directory.CreateDirectory(BackupsDir);
            string prefix = (Launcher.ModSaveActive ? "mod save" : "normal save") + " (auto) ";
            List<string> autos = new List<string>(Directory.GetFiles(BackupsDir, prefix + "*.sav"));
            autos.Sort((a, b) => File.GetLastWriteTime(b).CompareTo(File.GetLastWriteTime(a)));
            byte[] now = File.ReadAllBytes(save);
            if (autos.Count > 0 && SameBytes(now, File.ReadAllBytes(autos[0]))) { Launcher.Log("auto backup: save unchanged"); return; }
            string dst = Path.Combine(BackupsDir, prefix + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".sav");
            File.WriteAllBytes(dst, now);
            autos.Insert(0, dst);
            for (int i = AUTO_KEEP; i < autos.Count; i++) try { File.Delete(autos[i]); } catch { }
            Launcher.Log("auto backup: " + Path.GetFileName(dst));
        }
        catch (Exception e) { Launcher.Log("auto backup: " + e.Message); }
    }

    static bool SameBytes(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    // ---------- crash reports ----------
    public static string WriteReport(Exception e, string what)
    {
        try
        {
            Directory.CreateDirectory(ReportsDir);
            StringBuilder b = new StringBuilder();
            b.AppendLine("Charlie Murder Mod Menu crash report");
            b.AppendLine("What happened: " + what);
            b.AppendLine("Time: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            b.AppendLine("Mod menu: " + ModMenu.VersionText + "   Windows: " + Environment.OSVersion.VersionString + "   64-bit: " + Environment.Is64BitProcess);
            try { if (ModMenu.Current != null) b.AppendLine("Active cheats: " + string.Join(", ", ModMenu.Current.ActiveCheatsPublic().ToArray())); } catch { }
            b.AppendLine();
            b.AppendLine("Error:");
            b.AppendLine(e == null ? "(unknown)" : e.ToString());
            b.AppendLine();
            b.AppendLine("Last lines of the log:");
            try
            {
                string[] log = File.ReadAllLines(Launcher.LogPath);
                for (int i = Math.Max(0, log.Length - 40); i < log.Length; i++) b.AppendLine("  " + log[i]);
            }
            catch { }
            string path = Path.Combine(ReportsDir, "crash " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".txt");
            File.WriteAllText(path, b.ToString());
            List<string> all = new List<string>(Directory.GetFiles(ReportsDir, "crash *.txt"));
            all.Sort((x, y) => File.GetLastWriteTime(y).CompareTo(File.GetLastWriteTime(x)));
            for (int i = 10; i < all.Count; i++) try { File.Delete(all[i]); } catch { }
            Launcher.Log("crash report: " + path);
            return path;
        }
        catch { return null; }
    }

    public static void MarkCrashed() { try { File.WriteAllText(FlagPath, DateTime.Now.ToString()); } catch { } }

    // ---------- keep the game running ----------
    // Same as game.Run(), but if a frame throws we turn every mod thing off and keep going.
    // If it keeps breaking (3 times in 20 seconds) we give up and let the game show its crash screen.
    public static void Run(Game game)
    {
        try { game.Run(); return; }
        catch (Exception e) { if (!Recover(game, e)) throw; }

        FieldInfo running = typeof(Game).GetField("RunApplication", BF);
        while ((bool)running.GetValue(game))
        {
            try { game.Tick(); }
            catch (Exception e) { if (!Recover(game, e)) throw; }
        }
        // what Game.Run does after its loop
        try { typeof(Game).GetMethod("OnExiting", BF).Invoke(game, new object[] { game, EventArgs.Empty }); } catch { }
        try { typeof(Game).GetMethod("EndRun", BF).Invoke(game, null); } catch { }
        try { typeof(Game).GetMethod("AfterLoop", BF).Invoke(game, null); } catch { }
    }

    static bool Recover(Game game, Exception e)
    {
        if (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
        Launcher.Log("GAME ERROR: " + e);
        ModMenu mm = ModMenu.Current;
        // too early (still loading) - nothing to save
        if (mm == null || !mm.Started) { WriteReport(e, "the game crashed while starting"); MarkCrashed(); GaveUp = true; return false; }
        DateTime now = DateTime.Now;
        recent.RemoveAll(t => (now - t).TotalSeconds > 20);
        recent.Add(now);
        if (recent.Count >= 3)
        {
            WriteReport(e, "the game crashed (kept breaking after turning mods off)");
            MarkCrashed(); GaveUp = true;
            return false;
        }
        WriteReport(e, "the game hit an error - the mod menu turned everything off and kept it running");
        // a half-finished draw can leave sprite batches open
        try { SpriteBatch sp = R.SG("CharlieWin.SpriteTools", "sprite") as SpriteBatch; if (sp != null) sp.End(); } catch { }
        try { game.GraphicsDevice.SetRenderTarget(null); } catch { }
        try { mm.SafeMode(); } catch (Exception x) { Launcher.Log("safe mode: " + x.Message); }
        Recovered++;
        return true;
    }
}

// ---------------- menu side ----------------
partial class ModMenu
{
    public static ModMenu Current;
    public static string VersionText { get { return VERSION; } }
    public bool Started { get { return time > 3f; } }
    public List<string> ActiveCheatsPublic() { return ActiveCheats(); }

    bool sAutoBackup = true;
    bool crashToast;

    // Everything off, menu closed, game un-frozen. Used after the game hits an error.
    public void SafeMode()
    {
        try { if (photo) StopPhoto(); } catch { }
        try { AllCheatsOff(); } catch { }
        try { ExtraOff(); } catch { }
        try { pending.Clear(); } catch { }
        try { if (open) Close(); } catch { }
        wheelOpen = false; numOpen = false; bindItem = null; ctxItem = null;
        try { BlockGameInput(false); } catch { }
        try { R.SS("CharlieWin.debug.DebugMgr", "stepEnabled", false); R.SS("CharlieWin.debug.DebugMgr", "stepping", false); } catch { }
        try { sb.End(); } catch { }
        toasts.Clear();
        Msg("The game hit an error - I turned all mods off so it keeps going", false);
        Msg("A crash report was saved (Settings > Help)");
    }

    // ---------- turn off a feature that keeps breaking ----------
    Dictionary<string, int> errStreak = new Dictionary<string, int>();
    Dictionary<string, float> errLast = new Dictionary<string, float>();

    void Guarded(string name, Action a, Action off)
    {
        try { a(); }
        catch (Exception e)
        {
            LogOnce(name + ": " + e.Message);
            int n; float last;
            errStreak.TryGetValue(name, out n);
            errLast.TryGetValue(name, out last);
            n = time - last < 1f ? n + 1 : 1;
            errStreak[name] = n; errLast[name] = time;
            if (n >= 30)
            {
                errStreak[name] = 0;
                try { off(); } catch { }
                Launcher.Log(name + " turned off after errors: " + e);
                Msg(name + " kept breaking, so I turned it off", false);
            }
        }
    }

    volatile string threadMsg;   // messages from background threads ("!" = bad news)

    void SafetyTick()
    {
        string tm = threadMsg;
        if (tm != null) { threadMsg = null; if (tm.StartsWith("!")) Msg(tm.Substring(1), false); else Msg(tm); }
        if (updState == 3 && !updFailShown) { updFailShown = true; Msg("Update didn't work: " + updErr, false); }
        if (updState == 2 && !updDoneShown) { updDoneShown = true; Msg(updTag + " installed! Settings > Updates to restart"); }
        if (!crashToast && introStarted && introT < 0 && time > 2f)
        {
            crashToast = true;
            if (Safety.CrashedLastTime) Msg("The game crashed last time - report saved in Settings > Help", false);
        }
    }

    // ---------- one-click update ----------
    volatile string updAsset;          // zip url from the latest release
    volatile int updState;             // 0 idle, 1 downloading, 2 installed, 3 failed
    volatile int updPct;
    volatile string updErr;
    volatile bool updChecking;
    bool updFailShown, updDoneShown;

    string UpdateLabel()
    {
        switch (updState)
        {
            case 1: return "Downloading " + updTag + "...  " + updPct + "%";
            case 2: return "Installed! Click to restart the game";
            case 3: return "Didn't work - click to try again";
        }
        return "Install " + updTag + " now";
    }

    void ClickUpdate()
    {
        if (updState == 1) { Msg("Still downloading..."); return; }
        if (updState == 2) { RestartGame(); return; }
        if (updAsset == null) { OpenUrl(REPO_URL + "/releases/latest"); return; }
        updState = 1; updPct = 0; updErr = null; updFailShown = false;
        Thread t = new Thread(() =>
        {
            try { InstallUpdate(updAsset); updState = 2; Launcher.Log("update installed: " + updTag); }
            catch (Exception e) { updErr = e.Message; updState = 3; Launcher.Log("update install: " + e); }
        });
        t.IsBackground = true;
        t.Start();
        Msg("Downloading " + updTag + "...");
    }

    void InstallUpdate(string url)
    {
        if (!url.StartsWith("https://github.com/JW66600/Charlie-Murder-Mod-Menu/releases/download/")) throw new Exception("bad download link");
        string tmp = Path.Combine(Path.GetTempPath(), "CharlieMurderModMenuUpdate");
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        Directory.CreateDirectory(tmp);
        string zip = Path.Combine(tmp, "update.zip");

        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
        r.UserAgent = "CharlieMurderModMenu";
        r.Timeout = 20000;
        using (WebResponse resp = r.GetResponse())
        using (Stream s = resp.GetResponseStream())
        using (FileStream f = File.Create(zip))
        {
            long total = resp.ContentLength, got = 0;
            byte[] buf = new byte[65536];
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0)
            {
                f.Write(buf, 0, n); got += n;
                if (total > 0) updPct = (int)(got * 100 / total);
            }
        }
        updPct = 100;

        string x = Path.Combine(tmp, "x");
        ZipFile.ExtractToDirectory(zip, x);
        string[] found = Directory.GetFiles(x, "CharlieMurder_ModMenu.exe", SearchOption.AllDirectories);
        if (found.Length == 0) throw new Exception("the download had no mod menu in it");
        string newExe = found[0];
        if (AssemblyName.GetAssemblyName(newExe).Name != "CharlieMurder_ModMenu") throw new Exception("the download looks wrong");

        string cur = Assembly.GetEntryAssembly().Location;
        string gameDir = Path.GetDirectoryName(cur);
        string old = cur + ".old";
        // Windows lets you rename a running exe, just not overwrite it
        if (File.Exists(old)) File.Delete(old);
        File.Move(cur, old);
        try { File.Copy(newExe, cur); }
        catch { try { File.Move(old, cur); } catch { } throw; }

        string srcMod = Path.Combine(Path.GetDirectoryName(newExe), "ModMenu");
        if (Directory.Exists(srcMod))
        {
            string dstMod = Path.Combine(gameDir, "ModMenu");
            foreach (string f in Directory.GetFiles(srcMod, "*", SearchOption.AllDirectories))
            {
                string rel = f.Substring(srcMod.Length).TrimStart('\\', '/');
                string d = Path.Combine(dstMod, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(d));
                try { File.Copy(f, d, true); } catch (Exception e) { Launcher.Log("update copy " + rel + ": " + e.Message); }
            }
        }
        try { Directory.Delete(tmp, true); } catch { }
    }

    void RestartGame()
    {
        try
        {
            string exe = Assembly.GetEntryAssembly().Location;
            System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(exe, "-waitpid " + System.Diagnostics.Process.GetCurrentProcess().Id);
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            psi.UseShellExecute = false;
            System.Diagnostics.Process.Start(psi);
            Msg("Restarting...");
            exitTimer = 0.4f;
            Close();
        }
        catch (Exception e) { Msg("Couldn't restart - close the game and open it again", false); Launcher.Log("restart: " + e.Message); }
    }

    // pulls the .zip download link out of the GitHub answer
    static string FindZipUrl(string js)
    {
        int i = 0;
        while ((i = js.IndexOf("\"browser_download_url\"", i)) >= 0)
        {
            int q1 = js.IndexOf('"', js.IndexOf(':', i) + 1), q2 = js.IndexOf('"', q1 + 1);
            if (q1 < 0 || q2 < 0) break;
            string u = js.Substring(q1 + 1, q2 - q1 - 1);
            if (u.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return u;
            i = q2;
        }
        return null;
    }

    void CheckUpdatesNow()
    {
        if (updChecking) return;
        if (updTag != null) { Msg(updTag + " is out - click Install"); return; }
        updChecking = true;
        Msg("Checking...");
        StartUpdateCheck(true);
    }

    // ---------- rows ----------
    List<MenuItem> UpdateRows()
    {
        List<MenuItem> l = new List<MenuItem>();
        l.Add(MenuItem.Hdr("Updates"));
        l.Add(MenuItem.Val("Version", () => updTag != null ? VERSION + "  (" + updTag + " is out)" : VERSION + (updChecking ? "  (checking...)" : "  (up to date)"), () => CheckUpdatesNow()));
        l.Add(MenuItem.Act("Install the update (one click)", () => { if (updTag == null) CheckUpdatesNow(); else ClickUpdate(); }));
        l[l.Count - 1].Value = () => updTag == null ? "nothing new" : UpdateLabel();
        l.Add(MenuItem.Act("Check for updates now", () => CheckUpdatesNow()));
        l.Add(MenuItem.Tog("Check for updates when the game starts", () => sUpdates, () => { sUpdates = !sUpdates; SaveSettings(); }));
        l.Add(MenuItem.Act("Open the download page", () => OpenUrl(REPO_URL + "/releases/latest")));
        l.Add(MenuItem.Act("Show what's new", () => { Close(); newsOpen = true; newsAge = 0; }));
        return l;
    }

    List<MenuItem> HelpRows()
    {
        string dir = Path.GetDirectoryName(Launcher.LogPath);
        return new List<MenuItem> {
            MenuItem.Hdr("Help (if something breaks)"),
            MenuItem.Val("Crashes saved this session", () => Safety.Recovered.ToString(), () => Msg("If the game breaks, the menu turns mods off and keeps it running")),
            MenuItem.Act("Open the crash reports folder", () => { Directory.CreateDirectory(Safety.ReportsDir); OpenUrl(Safety.ReportsDir); }),
            MenuItem.Act("Open the error log", () => OpenUrl(Launcher.LogPath)),
            MenuItem.Act("Open last session's log", () => { string p = Path.Combine(dir, "modmenu.prev.log"); if (File.Exists(p)) OpenUrl(p); else Msg("No log from last time yet", false); }),
        };
    }
}
