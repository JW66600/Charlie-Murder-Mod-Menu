// Charlie Murder Mod Menu - launcher + in-game overlay.
// Loads the original CharlieMurder.exe unchanged, adds a menu component, then runs the game.
// Build: csc /platform:anycpu /target:winexe /r:FNA.dll /out:CharlieMurder_ModMenu.exe Core.cs Menu.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

static class Launcher
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool SetDllDirectory(string p);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    public static string LogPath;
    public static bool ModSaveActive;
    public static string RealSaveDir, ActiveSaveDir, RestoredMsg;

    public static void Log(string s)
    {
        try { File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss ") + s + Environment.NewLine); } catch { }
    }

    [STAThread]
    // Makes Steam see this as Charlie Murder (so friends see "Playing Charlie Murder"),
    // starting Steam quietly first if it isn't running.
    static void EnsureSteam()
    {
        try
        {
            Environment.SetEnvironmentVariable("SteamAppId", "405290");
            Environment.SetEnvironmentVariable("SteamGameId", "405290");
            if (System.Diagnostics.Process.GetProcessesByName("steam").Length > 0) return;
            string exe = null;
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                if (k != null) exe = k.GetValue("SteamExe") as string;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) { Log("Steam not found - running without Steam"); return; }
            Log("Starting Steam...");
            System.Diagnostics.Process.Start(exe, "-silent");
            // wait (up to ~40s) until Steam is logged in and ready
            for (int i = 0; i < 80; i++)
            {
                System.Threading.Thread.Sleep(500);
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess"))
                {
                    object u = k == null ? null : k.GetValue("ActiveUser");
                    if (u is int && (int)u != 0) { System.Threading.Thread.Sleep(2000); Log("Steam ready"); return; }
                }
            }
            Log("Steam didn't get ready in time - continuing");
        }
        catch (Exception e) { Log("steam: " + e.Message); }
    }

    // Separate mod save (modsave=1 in modmenu.ini) and restoring a backup picked in the menu.
    static void PrepareSaves(Assembly asm, string appDir)
    {
        try
        {
            FieldInfo sd = asm.GetType("flibitPort").GetField("SaveDir", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            string real = (string)sd.GetValue(null);
            RealSaveDir = real; ActiveSaveDir = real;
            string pend = Path.Combine(appDir, "modmenu_restore.txt");
            if (File.Exists(pend))
            {
                string[] l = File.ReadAllLines(pend);
                File.Delete(pend);
                if (l.Length >= 2 && File.Exists(l[0]))
                {
                    Directory.CreateDirectory(l[1]);
                    string dst = Path.Combine(l[1], "game.sav");
                    if (File.Exists(dst)) File.Copy(dst, dst + ".before-restore", true);
                    File.Copy(l[0], dst, true);
                    RestoredMsg = Path.GetFileNameWithoutExtension(l[0]);
                    Log("restored " + l[0] + " -> " + dst);
                }
            }
            bool mod = false;
            string ini = Path.Combine(appDir, "modmenu.ini");
            if (File.Exists(ini)) foreach (string line in File.ReadAllLines(ini)) if (line.Trim() == "modsave=1") mod = true;
            if (mod)
            {
                string target = Path.Combine(real, "ModSave");
                if (!Directory.Exists(target))
                {
                    Directory.CreateDirectory(target);
                    foreach (string f in new[] { "game.sav", "scores.sav" })
                    {
                        string src = Path.Combine(real, f);
                        if (File.Exists(src)) File.Copy(src, Path.Combine(target, f));
                    }
                }
                sd.SetValue(null, target);
                ActiveSaveDir = target; ModSaveActive = true;
                Log("using mod save: " + target);
            }
        }
        catch (Exception e) { Log("saves: " + e.Message); }
    }

    static void Main(string[] args)
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CharlieMurder");
        try { Directory.CreateDirectory(logDir); } catch { }
        LogPath = Path.Combine(logDir, "modmenu.log");
        Safety.Startup(logDir, args);
        try { File.WriteAllText(LogPath, "Charlie Murder Mod Menu log" + Environment.NewLine); } catch { }

        Environment.CurrentDirectory = baseDir;
        EnsureSteam();
        try { SetProcessDPIAware(); } catch { }
        SetDllDirectory(Path.Combine(baseDir, Environment.Is64BitProcess ? "x64" : "x86"));

        Assembly asm = null;
        try
        {
            asm = Assembly.Load(new AssemblyName("CharlieMurder"));
            Log("Loaded " + asm.FullName + " 64bit=" + Environment.Is64BitProcess);
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-lang" && i + 1 < args.Length)
                {
                    i++;
                    Type ct = asm.GetType("CharlieWin.CharlieText");
                    PropertyInfo pi = ct.GetProperty("Culture", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    pi.SetValue(null, new System.Globalization.CultureInfo(args[i]), null);
                }
                else if (args[i] == "-dsound")
                {
                    Environment.SetEnvironmentVariable("SDL_AUDIODRIVER", "directsound");
                }
            }
            PrepareSaves(asm, logDir);
            Safety.AutoBackup();
            Type g1 = asm.GetType("CharlieWin.Game1");
            using (Game game = (Game)Activator.CreateInstance(g1, true))
            {
                game.Components.Add(new ModMenu(game, asm));
                Safety.Run(game);
            }
        }
        catch (Exception e)
        {
            Log("CRASH: " + e);
            if (!Safety.GaveUp) Safety.WriteReport(e is TargetInvocationException && e.InnerException != null ? e.InnerException : e, "the game crashed");
            Safety.MarkCrashed();
            try
            {
                Exception inner = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                asm.GetType("flibitPort").GetMethod("Crash", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, new object[] { inner });
            }
            catch { }
        }
    }
}

// ---------------- reflection helpers ----------------
static class R
{
    const BindingFlags BF = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>();
    static Dictionary<string, MethodInfo> methods = new Dictionary<string, MethodInfo>();
    public static Assembly Asm;

    public static Type T(string name) { return Asm.GetType(name, true); }

    public static FieldInfo FI(Type t, string n)
    {
        string k = t.FullName + "|" + n;
        FieldInfo f;
        if (fields.TryGetValue(k, out f)) return f;
        for (Type x = t; x != null && f == null; x = x.BaseType) f = x.GetField(n, BF | BindingFlags.DeclaredOnly);
        if (f == null) throw new MissingFieldException(t.FullName, n);
        fields[k] = f;
        return f;
    }
    public static object G(object o, string n) { return FI(o.GetType(), n).GetValue(o); }
    public static void S(object o, string n, object v) { FI(o.GetType(), n).SetValue(o, v); }
    public static object SG(string type, string n) { return FI(T(type), n).GetValue(null); }
    public static void SS(string type, string n, object v) { FI(T(type), n).SetValue(null, v); }
    public static float F(object o, string n) { return (float)G(o, n); }
    public static int I(object o, string n) { return (int)G(o, n); }
    public static bool B(object o, string n) { return (bool)G(o, n); }

    static MethodInfo Find(Type t, string m, object[] a)
    {
        StringBuilder sb = new StringBuilder(t.FullName + "|" + m);
        foreach (object x in a) sb.Append("|" + (x == null ? "null" : x.GetType().FullName));
        string k = sb.ToString();
        MethodInfo mi;
        if (methods.TryGetValue(k, out mi)) return mi;
        for (Type x = t; x != null && mi == null; x = x.BaseType)
        {
            foreach (MethodInfo c in x.GetMethods(BF | BindingFlags.DeclaredOnly))
            {
                if (c.Name != m) continue;
                ParameterInfo[] ps = c.GetParameters();
                if (ps.Length != a.Length) continue;
                bool ok = true;
                for (int i = 0; i < ps.Length && ok; i++)
                {
                    if (a[i] == null) ok = !ps[i].ParameterType.IsValueType;
                    else ok = ps[i].ParameterType.IsAssignableFrom(a[i].GetType());
                }
                if (ok) { mi = c; break; }
            }
        }
        if (mi == null) throw new MissingMethodException(t.FullName, m);
        methods[k] = mi;
        return mi;
    }
    public static object C(object o, string m, params object[] a)
    {
        try { return Find(o.GetType(), m, a).Invoke(o, a); }
        catch (TargetInvocationException e) { throw e.InnerException ?? e; }
    }
    public static object SC(string type, string m, params object[] a)
    {
        try { return Find(T(type), m, a).Invoke(null, a); }
        catch (TargetInvocationException e) { throw e.InnerException ?? e; }
    }
}

