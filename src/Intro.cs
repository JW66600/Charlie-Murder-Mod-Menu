// Charlie Murder Mod Menu v7 - the big launch intro.
// Charge up (heartbeats, particles sucked in) -> IMPACT (flash, shockwaves,
// cracks, flying debris, logo slam) -> title letters slam in -> MOD MENU stamp -> blinds open.
// Black / white / grey only. Sound is synthesized to match the same timeline.
using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

partial class ModMenu
{
    // ---- timeline (seconds) ----
    const float I_CHARGE = 0.15f;      // charge-up starts
    const float I_HIT = 2.70f;         // the big slam
    const float I_TITLE = 3.05f;       // title letters start
    const float I_LETTER = 0.05f;      // gap between letters
    const float I_STAMP = 3.958f;      // MOD MENU stamp (2 beats after the drop)
    const float I_EXIT = 6.2f;         // blinds open (no-song version only)
    const float INTRO_LEN = 7.05f;     // no-song version only
    const float I_OUT = 2.92f;         // how long the exit animation takes (gun draw -> rack -> scream -> bang, cut to the game)
    const float X_POP = 0.12f;         // exit: the 'inhale' before everything blasts out
    // exit (cut-out puppet style, pose to pose): squash -> gun pops into the hand -> swing up ->
    // snap to aiming at the camera -> BANG -> bullet hole + cracked glass -> glass splits open
    const float G_POP = 0.22f, G_SWING = 0.58f, G_FACE = 0.82f, G_COCK = 1.06f, G_SCREAM = 1.62f, G_BANG = 2.34f, G_SHATTER = 2.34f;
    const float SHOULDER_X = 0.045f, SHOULDER_Y = 0.065f;  // the demon's right shoulder, as a fraction of the logo's height from its center
    const int AUTO_BARS = 8;                          // the continue page plays this many bars, then the demon shoots
    float holeX, holeY, promptAt = -1; bool holeSet;
    const float I_COLLAPSE = 0.14f;    // everything sucks to a dot right before the hit

    static readonly float[] Beats = { 0.18f, 0.81f };
    // hits that come faster and faster before the drop (light bursts, no text)
    // (on the song's beat grid, closing in on the drop)
    static readonly float[] WordT = { 1.441f, 1.756f, 2.071f, 2.228f, 2.386f, 2.464f };
    // no-song version: the logo kicks to a beat after the stamp
    static readonly float[] Pulses = { 4.587f, 5.216f, 5.845f };

    // ---- the song (ModMenu/intro_song.wav, by qtjw) ----
    // the intro itself uses the synth sound effects; the song starts on the "continue" page,
    // right at its drop, and loops (64 beats) until the player presses a key
    const float SONG_DROP = 2.666f, SONG_BEAT = 0.6667f;
    const float HOLD_T = I_STAMP + 0.8f;    // when the continue page (and the song) starts
    const float SONG_VOL = 0.3f;            // quieter + muffled, it's background music
    const float SONG_FADE = 2.0f;           // fades in over this long
    const int BANDS = 32;
    byte[] songPcm; int songRate, songLoopStart; float songLen;
    float[] bassEnv;            // 808 level every 10ms, about 0..1
    float[] spec;               // 32-band spectrum every 10ms, about 0..1 (for the visualizer)
    float[] kicks, snares;      // when each kick / snare hits (seconds into the file)
    bool songMode, songTried, songStarted;
    float exitAt = float.MaxValue, introOffset;
    SoundEffect songSfx, whooshSfx; SoundEffectInstance songInst;
    System.Diagnostics.Stopwatch introSw = new System.Diagnostics.Stopwatch(), songSw = new System.Diagnostics.Stopwatch();

    static void Fft(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { float t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len;
            float wr = (float)Math.Cos(ang), wi = (float)Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                float cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = a + len / 2;
                    float xr = re[b] * cr - im[b] * ci, xi = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - xr; im[b] = im[a] - xi; re[a] += xr; im[a] += xi;
                    float ncr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = ncr;
                }
            }
        }
    }

    // picks sharp jumps out of a per-10ms level curve
    static float[] Onsets(float[] v, float k, int minGap)
    {
        int m = v.Length;
        float[] flux = new float[m];
        for (int i = 2; i < m; i++) flux[i] = Math.Max(0, v[i] - Math.Max(v[i - 1], v[i - 2] * 0.98f));
        var o = new System.Collections.Generic.List<float>();
        int last = -1000;
        for (int i = 1; i < m - 1; i++)
        {
            if (flux[i] < flux[i - 1] || flux[i] < flux[i + 1] || i - last < minGap) continue;
            float mean = 0, sq = 0; int c = 0;
            for (int j = Math.Max(0, i - 50); j < Math.Min(m, i + 50); j++) { mean += flux[j]; sq += flux[j] * flux[j]; c++; }
            mean /= c; float sd = (float)Math.Sqrt(Math.Max(0, sq / c - mean * mean));
            if (flux[i] > mean + k * sd && flux[i] > 0.05f) { o.Add(i / 100f); last = i; }
        }
        return o.ToArray();
    }

    // reads the wav, works out kicks / snares / 808s / spectrum, then muffles + quiets the audio
    // (runs on a background thread)
    void LoadSong()
    {
        string path = Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ModMenu"), "intro_song.wav");
        if (!File.Exists(path)) return;
        byte[] f = File.ReadAllBytes(path);
        int ch = 0, rate = 0, bits = 0, dataOff = -1, dataLen = 0;
        for (int i = 12; i + 8 <= f.Length; )
        {
            string id = System.Text.Encoding.ASCII.GetString(f, i, 4);
            int len = BitConverter.ToInt32(f, i + 4);
            if (id == "fmt ") { ch = BitConverter.ToInt16(f, i + 10); rate = BitConverter.ToInt32(f, i + 12); bits = BitConverter.ToInt16(f, i + 22); }
            else if (id == "data") { dataOff = i + 8; dataLen = Math.Min(len, f.Length - dataOff); break; }
            i += 8 + len + (len & 1);
        }
        if (ch != 2 || bits != 16 || dataOff < 0) { Launcher.Log("intro song: needs 16-bit stereo wav"); return; }
        byte[] pcm = new byte[dataLen - dataLen % 4];
        Buffer.BlockCopy(f, dataOff, pcm, 0, pcm.Length);
        int n = pcm.Length / 4;
        float[] mono = new float[n];
        for (int i = 0; i < n; i++) mono[i] = (BitConverter.ToInt16(pcm, i * 4) + BitConverter.ToInt16(pcm, i * 4 + 2)) / 65536f;
        int step = rate / 100, m = n / step;

        // 808 level: low-pass (~100Hz, two stages) -> envelope follower
        float a = 1 - (float)Math.Exp(-MathHelper.TwoPi * 100 / rate), rel = (float)Math.Exp(-1.0 / (0.09 * rate));
        float y1 = 0, y2 = 0, e = 0;
        float[] env = new float[m];
        for (int i = 0; i < n; i++)
        {
            y1 += (mono[i] - y1) * a; y2 += (y1 - y2) * a;
            float v = Math.Abs(y2); e = v > e ? v : e * rel;
            if (i % step == 0 && i / step < m) env[i / step] = e;
        }
        Normalize(env, 0.97f, 1.2f);

        // spectrum (1024-point FFT every 10ms) -> 32 log bands + kick / snare bands
        const int N = 1024;
        float[] win = new float[N];
        for (int i = 0; i < N; i++) win[i] = 0.5f - 0.5f * (float)Math.Cos(MathHelper.TwoPi * i / (N - 1));
        int[] edge = new int[BANDS + 1];
        for (int b = 0; b <= BANDS; b++) edge[b] = Math.Max(1, Math.Min(N / 2, (int)Math.Round(40 * Math.Pow(12000 / 40.0, b / (double)BANDS) * N / rate)));
        float[] sp = new float[m * BANDS], kickV = new float[m], snareV = new float[m];
        float[] re = new float[N], im = new float[N];
        int kLo = 40 * N / rate, kHi = Math.Max(kLo + 1, 150 * N / rate), sLo = 1500 * N / rate, sHi = 6000 * N / rate;
        for (int fr = 0; fr < m; fr++)
        {
            int c0 = fr * step - N / 2;
            for (int i = 0; i < N; i++) { int si = c0 + i; re[i] = si >= 0 && si < n ? mono[si] * win[i] : 0; im[i] = 0; }
            Fft(re, im);
            for (int b = 0; b < BANDS; b++)
            {
                float sum = 0; int hi = Math.Max(edge[b] + 1, edge[b + 1]);
                for (int k = edge[b]; k < hi; k++) sum += (float)Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
                sp[fr * BANDS + b] = (float)Math.Log(1 + sum / (hi - edge[b]));
            }
            float ks = 0, ss = 0;
            for (int k = kLo; k <= kHi; k++) ks += (float)Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
            for (int k = sLo; k <= sHi; k++) ss += (float)Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
            kickV[fr] = (float)Math.Log(1 + ks); snareV[fr] = (float)Math.Log(1 + ss / (sHi - sLo + 1) * 8);
        }
        // each band scaled so its loud parts sit near 1, quiet floor pushed down
        float[] col = new float[m];
        for (int b = 0; b < BANDS; b++)
        {
            for (int fr = 0; fr < m; fr++) col[fr] = sp[fr * BANDS + b];
            float[] srt = (float[])col.Clone(); Array.Sort(srt);
            float lo = srt[(int)(m * 0.20f)], hi = Math.Max(lo + 1e-3f, srt[(int)(m * 0.97f)]);
            float prev = 0;
            for (int fr = 0; fr < m; fr++)
            {
                float v = MathHelper.Clamp((col[fr] - lo) / (hi - lo), 0, 1.2f);
                prev = v > prev ? v : prev * 0.82f;            // fast up, smooth fall
                sp[fr * BANDS + b] = prev;
            }
        }
        // lock hits to the track's grid (180 BPM -> one SONG_BEAT = 2 beats, a bar = 2 SONG_BEATs)
        float bar = 2 * SONG_BEAT, six = SONG_BEAT / 8;
        // kicks: detected kicks snapped to the nearest 16th
        var kl = new System.Collections.Generic.List<float>();
        foreach (float kt in Onsets(kickV, 2.8f, 25))
        {
            float g = SONG_DROP + (float)Math.Round((kt - SONG_DROP) / six) * six;
            if (kl.Count == 0 || g - kl[kl.Count - 1] > six * 1.5f) kl.Add(g);
        }
        kicks = kl.ToArray();
        // claps: beat 3 of each bar, only in bars where the clap is actually playing
        int bars = (int)((n / (float)rate - SONG_DROP) / bar);
        float[] rise = new float[Math.Max(0, bars)];
        for (int i = 0; i < bars; i++)
        {
            int fi = (int)Math.Round((SONG_DROP + i * bar + SONG_BEAT) * 100);
            float pk = 0, pre = 0; int pc = 0;
            for (int j = fi - 3; j <= fi + 5; j++) if (j >= 0 && j < m) pk = Math.Max(pk, snareV[j]);
            for (int j = fi - 10; j <= fi - 4; j++) if (j >= 0 && j < m) { pre += snareV[j]; pc++; }
            rise[i] = pk - (pc > 0 ? pre / pc : 0);
        }
        float[] rs = (float[])rise.Clone(); Array.Sort(rs);
        float cut = rs.Length > 0 ? 0.35f * rs[(int)(rs.Length * 0.9f)] : 1;
        var cl = new System.Collections.Generic.List<float>();
        for (int i = 0; i < bars; i++) if (rise[i] > cut) cl.Add(SONG_DROP + i * bar + SONG_BEAT);
        snares = cl.ToArray();
        { var pat = new System.Text.StringBuilder(); for (int i = 0; i < bars; i++) pat.Append(rise[i] > cut ? "X" : "."); Launcher.Log("intro claps by bar: " + pat); }

        // muffle: two-stage low-pass ~1.6kHz on each channel (sounds like the next room over)
        float la = 1 - (float)Math.Exp(-MathHelper.TwoPi * 1600 / rate);
        float l1 = 0, l2 = 0, r1 = 0, r2 = 0;
        for (int i = 0; i < n; i++)
        {
            float L = BitConverter.ToInt16(pcm, i * 4), R = BitConverter.ToInt16(pcm, i * 4 + 2);
            l1 += (L - l1) * la; l2 += (l1 - l2) * la; r1 += (R - r1) * la; r2 += (r1 - r2) * la;
            short sl = (short)MathHelper.Clamp(l2, -32768, 32767), sr = (short)MathHelper.Clamp(r2, -32768, 32767);
            pcm[i * 4] = (byte)sl; pcm[i * 4 + 1] = (byte)(sl >> 8); pcm[i * 4 + 2] = (byte)sr; pcm[i * 4 + 3] = (byte)(sr >> 8);
        }

        bassEnv = env; spec = sp;
        songRate = rate; songLen = n / (float)rate; songLoopStart = (int)Math.Round(SONG_DROP * rate);
        songPcm = pcm;
        Launcher.Log("intro song: " + songLen.ToString("0.0") + "s, " + kicks.Length + " kicks, " + snares.Length + " claps");
    }

    static void Normalize(float[] v, float pct, float max)
    {
        float[] srt = (float[])v.Clone(); Array.Sort(srt);
        float top = Math.Max(1e-4f, srt[(int)(srt.Length * pct)]);
        for (int i = 0; i < v.Length; i++) v[i] = Math.Min(max, v[i] / top);
    }

    // where the song is right now (seconds into the file; it loops after the drop)
    float SongPos()
    {
        float loop = songLen - SONG_DROP;
        return SONG_DROP + (float)(songSw.Elapsed.TotalSeconds % loop);
    }
    float Bass(float p)
    {
        int i = (int)(p * 100);
        return bassEnv != null && i >= 0 && i < bassEnv.Length ? bassEnv[i] : 0;
    }
    float Band(float p, int b)
    {
        int i = (int)(p * 100);
        return spec != null && i >= 0 && i * BANDS + b < spec.Length ? spec[i * BANDS + b] : 0;
    }
    // seconds since the last hit in a list (and which hit it was)
    static float Since(float[] hits, float p, out int idx)
    {
        idx = -1;
        if (hits == null || hits.Length == 0) return 99;
        int lo = 0, hi = hits.Length - 1;
        while (lo <= hi) { int mid = (lo + hi) / 2; if (hits[mid] <= p) { idx = mid; lo = mid + 1; } else hi = mid - 1; }
        return idx < 0 ? 99 : p - hits[idx];
    }
    const string TitleText = "CHARLIE MURDER";

    Texture2D ringTex, pfp;

    // the creator's profile picture: square crop, black & white, round with soft edges
    Texture2D LoadAvatar(string path)
    {
        if (!File.Exists(path)) return null;
        Texture2D src;
        using (FileStream fs = File.OpenRead(path)) src = Texture2D.FromStream(GraphicsDevice, fs);
        int w = src.Width, h = src.Height;
        Color[] d = new Color[w * h];
        src.GetData(d);
        src.Dispose();
        int side = Math.Min(w, h), ox = (w - side) / 2, oy = (h - side) / 2;
        const int N = 160;
        Color[] o = new Color[N * N];
        float r = N / 2f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                int x0 = ox + x * side / N, x1 = Math.Max(x0 + 1, ox + (x + 1) * side / N);
                int y0 = oy + y * side / N, y1 = Math.Max(y0 + 1, oy + (y + 1) * side / N);
                float sum = 0; int n = 0;
                for (int yy = y0; yy < y1 && yy < h; yy++)
                    for (int xx = x0; xx < x1 && xx < w; xx++) { Color c = d[yy * w + xx]; sum += (c.R * 0.3f + c.G * 0.59f + c.B * 0.11f) / 255f; n++; }
                float lum = n > 0 ? sum / n : 0;
                lum = MathHelper.Clamp((float)Math.Pow(lum, 0.65) * 1.2f, 0, 1);   // the photo is dark, lift it
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                float a = MathHelper.Clamp(r - (float)Math.Sqrt(dx * dx + dy * dy), 0, 1);
                byte v = (byte)(lum * a * 255), al = (byte)(a * 255);
                o[y * N + x] = new Color(v, v, v, al);
            }
        Texture2D t = new Texture2D(GraphicsDevice, N, N); t.SetData(o); return t;
    }
    void Avatar(float cx, float cy, float rad, float alpha)
    {
        if (pfp == null) return;
        Circle(cx, cy, rad + Math.Max(1.5f, rad * 0.08f), Color.White * (0.85f * alpha));
        sb.Draw(pfp, RR(cx - rad, cy - rad, rad * 2, rad * 2), Color.White * alpha);
    }

    void AvatarRot(float cx, float cy, float rad, float alpha, float rot)
    {
        if (pfp == null || rad <= 0.5f) return;
        Circle(cx, cy, rad + Math.Max(1.5f, rad * 0.08f), Color.White * (0.85f * alpha));
        sb.Draw(pfp, new Vector2(cx, cy), null, Color.White * alpha, rot, new Vector2(pfp.Width / 2f, pfp.Height / 2f), rad * 2 / pfp.Width, SpriteEffects.None, 0);
    }

    static float Hash(int a, int b)
    {
        unchecked
        {
            uint x = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ 0x9e3779b9u;
            x ^= x >> 13; x *= 0x5bd1e995u; x ^= x >> 15; x *= 0x27d4eb2du; x ^= x >> 16;
            return (x & 0xffffff) / 16777216f;
        }
    }
    static float EaseIn(float t) { t = MathHelper.Clamp(t, 0, 1); return t * t * t; }
    static float Smooth(float t) { t = MathHelper.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    // time each title letter slams (spaces get -1)
    static float LetterTime(int idx)
    {
        int n = 0;
        for (int i = 0; i < idx; i++) if (TitleText[i] != ' ') n++;
        return TitleText[idx] == ' ' ? -1 : I_TITLE + n * I_LETTER;
    }

    Texture2D MakeRing(int n)
    {
        Color[] d = new Color[n * n];
        float r = n / 2f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                float dist = (float)Math.Sqrt(dx * dx + dy * dy) / r;          // 0..1
                float a = 1 - Math.Abs(dist - 0.95f) / 0.03f;                // sharp edge ring
                float glow = 1 - Math.Abs(dist - 0.92f) / 0.18f;             // soft inner glow
                a = Math.Max(MathHelper.Clamp(a, 0, 1), MathHelper.Clamp(glow, 0, 1) * 0.25f);
                if (dist > 1) a = 0;
                byte b = (byte)(Smooth(a) * 255);
                d[y * n + x] = new Color(b, b, b, b);
            }
        Texture2D t = new Texture2D(GraphicsDevice, n, n); t.SetData(d); return t;
    }

    // ---------- start / update ----------
    void StartIntro()
    {
        introT = 0; introSkip = false; introOffset = 0; songStarted = false; promptAt = -1;
        songMode = songPcm != null;
        exitAt = songMode ? float.MaxValue : I_EXIT;
        Launcher.Log("intro start: waited " + introWait.ToString("0.00") + "s, song=" + songMode);
        if (ringTex == null) { try { ringTex = MakeRing(512); } catch (Exception e) { Launcher.Log("ring: " + e.Message); } }
        try
        {
            if (songMode && songSfx == null)
            {
                // only the part from the drop on; it loops as a whole
                byte[] loop = new byte[songPcm.Length - songLoopStart * 4];
                Buffer.BlockCopy(songPcm, songLoopStart * 4, loop, 0, loop.Length);
                songSfx = new SoundEffect(loop, songRate, AudioChannels.Stereo);
                whooshSfx = new SoundEffect(MakeWhooshPcm(), 44100, AudioChannels.Stereo);
#if TESTBUILD
                string dumpTo = Environment.GetEnvironmentVariable("CM_DUMPSFX");
                if (!string.IsNullOrEmpty(dumpTo))
                {
                    byte[] d = MakeWhooshPcm();
                    using (var bw = new BinaryWriter(File.Create(dumpTo)))
                    {
                        bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + d.Length); bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                        bw.Write(16); bw.Write((short)1); bw.Write((short)2); bw.Write(44100); bw.Write(44100 * 4); bw.Write((short)4); bw.Write((short)16);
                        bw.Write(System.Text.Encoding.ASCII.GetBytes("data")); bw.Write(d.Length); bw.Write(d);
                    }
                }
#endif
            }
            if (sIntroSound)
            {
                if (introSfx == null) introSfx = MakeIntroSound();
                if (introInst != null) introInst.Dispose();
                introInst = introSfx.CreateInstance();
                introInst.Volume = 0.9f;
                introInst.Play();
            }
        }
        catch (Exception e) { Launcher.Log("intro sound: " + e.Message); if (songSfx == null) { songMode = false; exitAt = I_EXIT; } }
        LoadImp();
        introSw.Restart();
    }

    void UpdateIntro(KeyboardState ks, MouseState ms, float dt)
    {
        // time comes from the clock so the visuals stay locked to the sound
        introT = (float)introSw.Elapsed.TotalSeconds + introOffset;
        // no skipping: the whole intro plays, then after AUTO_BARS bars a continue prompt shows up;
        // pressing it sets off the demon's gun exit
        if (songMode && promptAt < 0 && introT >= I_STAMP + 0.95f) promptAt = introT;
        bool any = ks.GetPressedKeys().Length > 0 && prevKs.GetPressedKeys().Length == 0;
        bool clicked = (ms.LeftButton == ButtonState.Pressed && prevMs.LeftButton == ButtonState.Released) || evL || evR;
#if TESTBUILD
        if (promptAt >= 0 && introT > Math.Max(promptAt + 0.6f, TestPressAt())) any = true;      // test: 'press a key'
#endif
        if (promptAt >= 0 && introT > promptAt + 0.3f && introT < exitAt && (any || clicked))
        {
            exitAt = introT; holeSet = false;
            if (sIntroSound && whooshSfx != null) whooshSfx.Play(0.85f, 0, 0);
        }
        // the song kicks in when the continue page shows
        if (songMode && !songStarted && introT >= HOLD_T)
        {
            songStarted = true;
            songSw.Restart();
            if (sIntroSound && songSfx != null)
            {
                try { songInst = songSfx.CreateInstance(); songInst.IsLooped = true; songInst.Volume = 0; songInst.Play(); }
                catch (Exception e) { Launcher.Log("song: " + e.Message); }
            }
        }
        if (songInst != null && introT <= exitAt)
        {
            float fi = MathHelper.Clamp((float)songSw.Elapsed.TotalSeconds / SONG_FADE, 0, 1);
            songInst.Volume = SONG_VOL * fi * fi;          // eases in instead of hitting all at once
        }
        if (introT > exitAt)
        {
            float v = MathHelper.Clamp(1 - (introT - exitAt) / I_OUT, 0, 1);
            float sv = 1 - Smooth((introT - exitAt - (G_SCREAM - 0.80f)) / 0.63f);   // the song fades out while he racks it, gone by the time he breathes in to scream
            if (songInst != null) { songInst.Volume = Math.Min(songInst.Volume, SONG_VOL * sv); if (sv <= 0) songInst.Pause(); }
            if (!songMode && introInst != null) introInst.Volume = 0.9f * v;
        }
        if (introT >= exitAt + I_OUT)
        {
            introT = -1;
            if (songInst != null) { songInst.Stop(); songInst.Dispose(); songInst = null; }
            if (!songMode && introInst != null) introInst.Stop();
        }
    }

    // ---------- drawing helpers ----------
    void Streak(float x, float y, float ang, float len, float thick, Color c)
    {
        sb.Draw(white, new Vector2(x, y), null, c, ang, new Vector2(0, 0.5f), new Vector2(len, thick), SpriteEffects.None, 0);
    }
    void Ring(float cx, float cy, float r, Color c)
    {
        if (ringTex == null || r < 1) return;
        sb.Draw(ringTex, RR(cx - r, cy - r, r * 2, r * 2), c);
    }
    void Glow(float cx, float cy, float r, Color c) { if (r > 0) sb.Draw(shadow, RR(cx - r, cy - r, r * 2, r * 2), c); }
    void TextCS(string s, float cx, float cy, float px, float scale, Color c)
    {
        s = Safe(s);
        Vector2 m = font.MeasureString(s);
        sb.DrawString(font, s, new Vector2(cx, cy), c, 0, m / 2, px / font.LineSpacing * scale, SpriteEffects.None, 0);
    }
    static float BackOut(float t) { t = MathHelper.Clamp(t, 0, 1); float c = 1.9f, x = t - 1; return 1 + (c + 1) * x * x * x + c * x * x; }

    // whole logo as one cut-out piece, rotated/squashed around its feet
    void LogoPose(float cx, float cy, float h, Color c, float rot, float sx, float sy)
    {
        if (logo == null) return;
        float sc = h / logo.Height;
        sb.Draw(logo, new Vector2(cx, cy + h / 2), null, c, rot, new Vector2(logo.Width / 2f, logo.Height), new Vector2(sc * sx, sc * sy), SpriteEffects.None, 0);
    }

    // cut-out limb piece: dark outline then white fill (like the game's puppets)
    void Limb(float x, float y, float ang, float len, float th, float ol, Color fill, Color edge)
    {
        float dx = (float)Math.Cos(ang), dy = (float)Math.Sin(ang);
        Streak(x - dx * ol, y - dy * ol, ang, len + ol * 2, th + ol * 2, edge);
        Circle(x, y, th / 2 + ol, edge); Circle(x + dx * len, y + dy * len, th / 2 + ol, edge);
        Streak(x, y, ang, len, th, fill);
        Circle(x, y, th / 2, fill); Circle(x + dx * len, y + dy * len, th / 2, fill);
    }

    // the demon's other arm pulls a pistol and shoots the camera (white cut-out, dark outline)
    void DrawGun(float sx0, float sy0, float h, float xe, float a)
    {
        if (a <= 0.01f) return;
        Color wc = Color.White * a, dark = Color.Black * a, edge = new Color(25, 25, 25) * a;
        float ol = 0.011f * h;
        // arm keyframes (screen angles: 0 = right, +pi/2 = down)
        // rest: hanging behind the body -> reach to the hip -> swing across the chest -> point at the camera
        float reach = BackOut(xe / G_POP);
        float swing = BackOut((xe - G_POP) / (G_SWING - G_POP));
        float face = BackOut((xe - G_FACE) / 0.10f);
        float up = MathHelper.Lerp(MathHelper.Lerp(1.45f, 1.30f, reach), 2.55f, swing);
        float fo = MathHelper.Lerp(MathHelper.Lerp(1.60f, 1.85f, reach), MathHelper.Pi + 0.35f, swing);
        float uLen = 0.13f * h, fLen = 0.12f * h;
        float rk = xe >= G_BANG ? (float)Math.Exp(-(xe - G_BANG) * 10) : 0;   // recoil
        if (xe >= G_FACE)
        {
            // foreshortened: the arm points into the screen, the fist comes toward the camera
            up = MathHelper.Lerp(up, 2.25f, face);
            fo = MathHelper.Lerp(fo, 2.6f - 1.2f * rk, face);
            uLen *= 1 - 0.30f * face; fLen *= 1 - 0.70f * face;
        }
        float ex = sx0 + (float)Math.Cos(up) * uLen, ey = sy0 + (float)Math.Sin(up) * uLen;
        float hx = ex + (float)Math.Cos(fo) * fLen, hy = ey + (float)Math.Sin(fo) * fLen;
        float ai = Smooth(xe / 0.06f);                     // arm slides out from behind the body
        float th = 0.05f * h, fist = 0.034f * h * (1 + 0.35f * (xe >= G_FACE ? face : 0));
        Color wa = wc * ai, ea = edge * ai;
        Limb(sx0, sy0, up, uLen, th, ol, wa, ea);
        Limb(ex, ey, fo, fLen, th * 0.85f, ol, wa, ea);

        float mx = hx, my = hy;
        if (xe >= G_POP && xe < G_FACE)
        {
            // side view pistol in the fist: pops in pointing down, swings up to aim
            float pop = BackOut((xe - G_POP) / 0.06f);
            float ang = MathHelper.Lerp(1.75f, MathHelper.Pi + 0.30f, swing);
            float L = 0.15f * h * pop, T = 0.045f * h * pop;
            float dx = (float)Math.Cos(ang), dy = (float)Math.Sin(ang), ga = ang - 1.85f;
            float gx = hx - dx * 0.02f * h, gy = hy - dy * 0.02f * h;
            Limb(gx, gy, ga, 0.06f * h * pop, 0.032f * h * pop, ol, wc, edge);                   // grip
            Limb(gx - dx * 0.01f * h, gy - dy * 0.01f * h, ang, L, T, ol, wc, edge);           // slide + barrel
            Circle(gx + dx * 0.035f * h + (float)Math.Cos(ga) * 0.028f * h, gy + dy * 0.035f * h + (float)Math.Sin(ga) * 0.028f * h, 0.008f * h * pop, dark);   // trigger guard
            mx = gx + dx * L; my = gy + dy * L;
        }
        else if (xe >= G_FACE)
        {
            // front view: barrel pointed straight at the camera
            float bw = 0.105f * h * (0.8f + 0.2f * face), bh = 0.09f * h * (0.8f + 0.2f * face);
            mx = hx; my = hy - 0.035f * h - 0.06f * h * rk;
            Round(mx - bw / 2 - ol, my - bh / 2 - ol, bw + ol * 2, bh + ol * 2, bh * 0.25f, edge);
            Round(mx - bw / 2, my - bh / 2, bw, bh, bh * 0.22f, wc);                               // slide, seen from the front
            Circle(mx, my - bh * 0.06f, bh * 0.30f, new Color(60, 60, 60) * a);                    // muzzle
            Circle(mx, my - bh * 0.06f, bh * 0.17f, dark);                                         // the barrel hole
            if (!holeSet) { holeX = mx; holeY = my - bh * 0.06f; holeSet = true; }
        }
        // the fist on top, holding it
        Circle(hx, hy, fist + ol, ea); Circle(hx, hy, fist, wa);
        BangFx(mx, my, h, xe, a);
    }

    // ===== the imp puppet: the game's own cut-out pieces (gfx/imp + the pistol from gfx/weapons), loaded from the
    // player's install at runtime and turned grey to match the mod. Nothing from the game is copied or shipped. =====
    Texture2D impTex, impSil, gunTex, gunSil; bool impTried;
    static readonly Rectangle R_HEAD = new Rectangle(1, 1, 189, 213), R_HEADEYE = new Rectangle(200, 2, 201, 218), R_HEADGRIN = new Rectangle(411, 1, 189, 233);
    static readonly Rectangle R_TORSO = new Rectangle(13, 240, 89, 119), R_LEGS = new Rectangle(233, 258, 115, 96);
    static readonly Rectangle R_ARMBACK = new Rectangle(305, 394, 39, 127), R_ARMGUN = new Rectangle(180, 392, 101, 132);
    static readonly Rectangle R_PISTOL = new Rectangle(294, 1105, 133, 72);

    void LoadImp()
    {
        if (impTried) return; impTried = true;
        try
        {
            Texture2D sheet = Game.Content.Load<Texture2D>("gfx/imp"), weps = Game.Content.Load<Texture2D>("gfx/weapons");
            GreyCopy(sheet, new Rectangle(0, 0, sheet.Width, sheet.Height), out impTex, out impSil);
            GreyCopy(weps, R_PISTOL, out gunTex, out gunSil);
            Launcher.Log("intro: imp puppet loaded");
        }
        catch (Exception e) { Launcher.Log("intro: imp puppet unavailable (" + e.Message + ")"); impTex = null; gunTex = null; }
    }

    // draws src into a plain render target (works for compressed textures), then makes a grey copy + a white silhouette
    void GreyCopy(Texture2D src, Rectangle r, out Texture2D grey, out Texture2D sil)
    {
        var gd = GraphicsDevice;
        var old = gd.GetRenderTargets();
        var rt = new RenderTarget2D(gd, r.Width, r.Height, false, SurfaceFormat.Color, DepthFormat.None);
        gd.SetRenderTarget(rt); gd.Clear(Color.Transparent);
        using (var b = new SpriteBatch(gd)) { b.Begin(SpriteSortMode.Immediate, BlendState.Opaque); b.Draw(src, Vector2.Zero, r, Color.White); b.End(); }
        gd.SetRenderTargets(old);
        Color[] px = new Color[r.Width * r.Height], sp = new Color[px.Length];
        rt.GetData(px); rt.Dispose();
        for (int i = 0; i < px.Length; i++)
        {
            Color c = px[i]; float a = c.A / 255f;
            if (a < 0.01f) { px[i] = Color.Transparent; sp[i] = Color.Transparent; continue; }
            float l = (0.30f * c.R + 0.59f * c.G + 0.11f * c.B) / 255f / a;      // colors come premultiplied
            float g = MathHelper.Clamp((float)Math.Pow(MathHelper.Clamp(l, 0, 1), 0.6f) * 1.45f, 0, 1);
            byte v = (byte)(g * a * 255), A = c.A;
            px[i] = new Color(v, v, v, A); sp[i] = new Color(A, A, A, A);
        }
        grey = new Texture2D(gd, r.Width, r.Height); grey.SetData(px);
        sil = new Texture2D(gd, r.Width, r.Height); sil.SetData(sp);
    }

    struct PPiece { public Texture2D t, s; public Rectangle r; public Vector2 pos, org, scl; public float rot; }
    readonly PPiece[] pp = new PPiece[12]; int ppN;
    void PAdd(Texture2D t, Texture2D sil, Rectangle r, Vector2 org, Vector2 pos, float rot, Vector2 scl)
    { pp[ppN].t = t; pp[ppN].s = sil; pp[ppN].r = r; pp[ppN].org = org; pp[ppN].pos = pos; pp[ppN].rot = rot; pp[ppN].scl = scl; ppN++; }

    // puppet with its feet at (rx, ry); h = how tall it stands on screen
    void DrawImp(float rx, float ry, float h, float xe, float a, float lean, float sqx, float sqy)
    {
        if (impTex == null || a <= 0.01f) return;
        Vector2 mz; float gunAng, aimOpen;
        // motion blur: faint copies of the pose a few ms back - parts that don't move hide under the real one
        for (int g = 5; g >= 1; g--)
        {
            float xg = xe - g * 0.009f;
            if (xg < 0) continue;
            if ((xg < G_BANG && xe >= G_BANG) || (xg < G_FACE && xe >= G_FACE)) continue;   // no smear across the hard cuts
            PoseImp(rx, ry, h, xg, lean, sqx, sqy, false, out mz, out gunAng, out aimOpen);
            float ga = a * 0.15f * (6 - g) / 5f;
            for (int i = 0; i < ppN; i++) { var q = pp[i]; sb.Draw(q.s, q.pos, q.r, Color.White * ga, q.rot, q.org, q.scl, SpriteEffects.None, 0); }
        }
        PoseImp(rx, ry, h, xe, lean, sqx, sqy, true, out mz, out gunAng, out aimOpen);
        for (int i = 0; i < ppN; i++)
        {
            var q = pp[i];
            Texture2D qt = q.s;          // all white, like the logo
#if TESTBUILD
            if (Environment.GetEnvironmentVariable("CM_GREY") != null) qt = q.t;
#endif
            sb.Draw(qt, q.pos, q.r, Color.White * a, q.rot, q.org, q.scl, SpriteEffects.None, 0);
        }
        float scr = ScreamAmt(xe);
        if (scr > 0.01f)
            for (int i = 0; i < 4; i++)
            {
                float ph = ((xe - G_SCREAM) * 3.4f + i / 4f) % 1f;
                if (xe - G_SCREAM < i / 4f / 3.4f) continue;
                Ring(mouthPos.X - ph * h * 0.22f, mouthPos.Y + ph * h * 0.03f, h * (0.05f + 0.32f * EaseOut(ph)), Color.White * (a * scr * (1 - ph) * 0.6f));
            }
        if (xe >= G_POP) BangFx(mz.X, mz.Y, h * 0.65f, xe, a, gunAng, aimOpen > 0);
    }

    // 0..1: how hard the demon is screaming (after the rack, right before the shot)
    static float ScreamAmt(float xe) { return Smooth((xe - G_SCREAM) / 0.07f) * (1 - Smooth((xe - G_SCREAM - 0.50f) / 0.10f)); }
    // the breath in right before the scream
    static float InhaleAmt(float xe) { float x = (xe - G_SCREAM + 0.16f) / 0.16f; return x <= 0 || x >= 1 ? 0 : (float)Math.Sin(x * Math.PI * 0.5f) * (1 - Smooth((xe - G_SCREAM) / 0.04f)) + 0; }
    Vector2 mouthPos;

    static float AngLerp(float a, float b, float t)
    {
        float d = b - a;
        while (d > MathHelper.Pi) d -= MathHelper.TwoPi;
        while (d < -MathHelper.Pi) d += MathHelper.TwoPi;
        return a + d * t;
    }

    // arms cut in two at the elbow (the white hides the cut): upper arm + forearm, measured off the sheet
    static readonly Rectangle R_GA_UP = new Rectangle(180, 392, 101, 66), R_GA_LO = new Rectangle(180, 446, 101, 78);
    static readonly Rectangle R_BA_UP = new Rectangle(305, 394, 39, 60), R_BA_LO = new Rectangle(305, 442, 39, 85);
    const float GA_A1 = 0.946f, GA_L1 = 61.6f, GA_A2 = 1.066f, GA_L2 = 66.2f, GA_L = GA_L1 + GA_L2;   // gun arm: shoulder->elbow->claw
    const float BA_A1 = 1.441f, BA_L1 = 46.4f, BA_A2 = 1.823f, BA_L2 = 55.8f, BA_L = BA_L1 + BA_L2;   // free arm

    // two-bone arm: bends at the elbow so the hand lands on tgt; the elbow points down / outward
    void Arm2(Rectangle up, Vector2 upO, float upA, float L1, Rectangle lo, Vector2 loO, float loA, float L2, Vector2 sh, Vector2 tgt, float s)
    {
        Vector2 d = tgt - sh;
        float dist = d.Length(), bas = (float)Math.Atan2(d.Y, d.X);
        float st = MathHelper.Clamp(dist / ((L1 + L2) * s), 1, 1.25f);     // a little cartoon stretch if it can't reach
        float l1 = L1 * s * st, l2 = L2 * s * st;
        dist = MathHelper.Clamp(dist, Math.Abs(l1 - l2) + 0.5f, l1 + l2 - 0.01f);
        float a1 = (float)Math.Acos(MathHelper.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2 * l1 * dist), -1, 1));
        float sg = MathHelper.Clamp((float)Math.Cos(bas) * 3, -1, 1);
        float t1 = bas + sg * a1;
        Vector2 el = sh + new Vector2((float)Math.Cos(t1), (float)Math.Sin(t1)) * l1;
        Vector2 e2 = tgt - el;
        float t2 = (float)Math.Atan2(e2.Y, e2.X);
        Vector2 sc = new Vector2(s * st, s * st);
        PAdd(impTex, impSil, up, upO, sh, t1 - upA, sc);
        PAdd(impTex, impSil, lo, loO, el, t2 - loA, sc);
    }

    // works out where every puppet piece goes at time xe (fills pp); live = the real frame, not a blur copy
    void PoseImp(float rx, float ry, float h, float xe, float lean, float sqx, float sqy, bool live, out Vector2 mz, out float gunAng, out float aimOpen)
    {
        float s = h / 370f;                                   // sheet px -> screen
        // Charlie Murder style motion: snappy hop on the draw, squash on landing, knocked back by the recoil
        float rk0 = xe >= G_BANG ? (float)Math.Exp(-(xe - G_BANG) * 6) : 0;
        float hopT = (xe - G_POP + 0.06f) / 0.34f, landT = xe - G_POP + 0.06f - 0.34f;
        if (hopT > 0 && hopT < 1) ry -= (float)Math.Sin(hopT * Math.PI) * 16 * s;
        if (landT > 0) { float lk = (float)Math.Exp(-landT * 9) * (float)Math.Cos(landT * 22); sqy *= 1 - 0.09f * lk; sqx *= 1 + 0.06f * lk; }
        if (xe >= G_BANG) { ry -= 10 * s * rk0 * Math.Min(1, (xe - G_BANG) / 0.03f); lean += 0.10f * rk0; sqy *= 1 + 0.05f * rk0; }

        // the rack: gun tips up by his face, the other hand grabs the slide, yanks it back, lets it snap, gun drops onto the player
        float cT = xe - G_COCK;
        float tip = cT <= 0 ? 0 : cT < 0.13f ? BackOut(cT / 0.13f) : cT < 0.31f ? 1 : 1 - BackOut((cT - 0.31f) / 0.17f);
        float reach = cT <= 0.05f ? 0 : Smooth((cT - 0.05f) / 0.10f) * (1 - Smooth((cT - 0.29f) / 0.12f));
        float slide = cT < 0.17f ? 0 : cT < 0.22f ? EaseOut((cT - 0.17f) / 0.05f) : cT < 0.275f ? 1 : 1 - Smooth((cT - 0.275f) / 0.02f);
        float rackJolt = cT > 0.275f && cT < 0.5f ? (float)Math.Exp(-(cT - 0.275f) * 18) : 0;   // the slide slamming home jolts the gun
        lean += -0.04f * tip;                                // leans into it a little
        float scr = ScreamAmt(xe), inh = InhaleAmt(xe);
        float jit = scr * (float)Math.Sin(xe * 83), jit2 = scr * (float)Math.Sin(xe * 61 + 1.3f);
        sqy *= 1 + 0.07f * scr - 0.04f * inh; sqx *= 1 - 0.035f * scr + 0.03f * inh;   // stretches up into it
        lean += 0.05f * inh - 0.03f * scr;

        float cl = (float)Math.Cos(lean), sl = (float)Math.Sin(lean);
        Func<float, float, Vector2> P = (lx, ly) => { lx *= s * sqx; ly *= s * sqy; return new Vector2(rx + lx * cl - ly * sl, ry + lx * sl + ly * cl); };
        Vector2 S = new Vector2(s * sqx, s * sqy);
        float bob = (float)Math.Sin(xe * 9) * 2;
        // loose secondary motion: head lags + wobbles, the free arm swings like a pendulum
        float kickA = xe >= G_POP ? (float)Math.Exp(-(xe - G_POP) * 3) : 0, kickB = xe >= G_BANG ? (float)Math.Exp(-(xe - G_BANG) * 3.5f) : 0;
        float headRot = lean * 1.15f + 0.10f * kickA * (float)Math.Sin((xe - G_POP) * 16) - 0.09f * kickB * (float)Math.Sin((xe - G_BANG) * 16) - 0.10f * tip
            - 0.08f * inh + 0.06f * scr + 0.05f * jit;            // breath in, then shakes while it screams
        float armSwing = 0.40f * kickA * (float)Math.Sin((xe - G_POP) * 12) + 0.55f * kickB * (float)Math.Sin((xe - G_BANG) * 14) + 0.05f * (float)Math.Sin(xe * 5);

        // arm keyframes: hang -> reach to the hip -> whip it out and up -> level it at the player -> rack -> recoil
        Func<float, float> D = x => MathHelper.Lerp(MathHelper.Lerp(1.45f, 1.95f, BackOut(x / G_POP)), -0.30f, BackOut((x - G_POP) / (G_SWING - G_POP)));
        float face = BackOut((xe - G_FACE) / 0.18f);
        float rk = xe >= G_BANG ? (float)Math.Exp(-(xe - G_BANG) * 6) : 0;
        float dir = D(xe);                                    // where the arm points (0 = right)
        float armLen = 1;
        const float AIM = 3.02f;                              // held straight out to his side, level
        if (xe >= G_FACE)
        {
            dir = AngLerp(dir, AIM, face) - 0.38f * tip + 0.30f * rk + 0.05f * rackJolt + 0.025f * jit2;
            armLen = MathHelper.Lerp(1, 0.97f, face) - 0.04f * tip - 0.08f * rk;
        }
        Vector2 shoulder = P(36, -146 + bob);
        Vector2 hand = shoulder + new Vector2((float)Math.Cos(dir + lean), (float)Math.Sin(dir + lean)) * (GA_L * s * 0.97f * armLen);

        Rectangle head = scr > 0.25f ? R_HEADGRIN : (xe >= G_FACE ? R_HEADEYE : R_HEAD);
        // the 3 head drawings line up exactly: the big-eye one is drawn tilted + a bit bigger on the sheet, so undo that
        // (fitted to the plain head's outline); the grin one is the plain head with fangs, same spot
        Vector2 headOrg = head == R_HEADEYE ? new Vector2(73.6f, 189.2f) : new Vector2(102, 196);      // pivot = where the jaw meets the neck
        float headFix = head == R_HEADEYE ? -0.30f : 0, headK = head == R_HEADEYE ? 0.965f : 1;

        // the gun (worked out first so the free hand can grab the slide)
        mz = hand; gunAng = 0; aimOpen = 0;
        bool gun = xe >= G_POP;
        Vector2 grip = new Vector2(108, 45);
        float gr = 0, k = 0, fx = 1; Vector2 gsc = Vector2.Zero;
        if (gun)
        {
            if (xe < G_FACE)
            {
                // side view, mirrored so the barrel points along the arm
                float pop = BackOut((xe - G_POP) / 0.10f);
                gr = dir + lean - 0.12f; gunAng = gr - 0.05f;
                k = s * 1.15f * pop; gsc = new Vector2(-k, k);
                float c2 = (float)Math.Cos(gr), s2 = (float)Math.Sin(gr);
                Vector2 o = new Vector2(106 * k, -31 * k);
                mz = hand + new Vector2(o.X * c2 - o.Y * s2, o.X * s2 + o.Y * c2);
            }
            else
            {
                // levelled at the player: a bit closer to the camera (bigger) and slightly turned toward us
                float snap = BackOut((xe - G_FACE) / 0.14f);
                k = s * 1.32f * (0.88f + 0.12f * snap); fx = MathHelper.Lerp(0.86f, 1f, tip);
                gr = (dir + lean) - MathHelper.Pi + 0.06f + 1.30f * tip + 0.40f * rk - 0.06f * rackJolt;
                gunAng = gr + MathHelper.Pi;
                gsc = new Vector2(k * fx, k);
                float c2 = (float)Math.Cos(gr), s2 = (float)Math.Sin(gr);
                Vector2 o = new Vector2(-104 * k * fx, -29 * k);
                mz = hand + new Vector2(o.X * c2 - o.Y * s2, o.X * s2 + o.Y * c2);
                aimOpen = k;
            }
            if (live && xe >= G_FACE && xe < G_BANG) { holeX = mz.X; holeY = mz.Y; holeSet = true; }
        }

        // free arm: hangs and swings, or reaches over to rack the slide
        Vector2 bShoulder = P(-33, -148 + bob);
        float bBase = lean + 0.10f + armSwing + 1.65f;          // where it hangs
        bBase += 0.75f * scr + 0.08f * jit;                     // screaming: the free claw flares out
        float bFlex = 0.93f - 0.08f * Math.Abs(armSwing) + 0.05f * scr;       // elbow gives a little as it swings
        Vector2 bT = bShoulder + new Vector2((float)Math.Cos(bBase), (float)Math.Sin(bBase)) * (BA_L * s * bFlex);
        if (reach > 0 && gun && xe >= G_FACE)
        {
            float c2 = (float)Math.Cos(gr), s2 = (float)Math.Sin(gr);
            Vector2 lo = new Vector2((72 + 18 * slide - grip.X) * k * fx, (12 - grip.Y) * k);      // grab point on the slide
            Vector2 tgt = hand + new Vector2(lo.X * c2 - lo.Y * s2, lo.X * s2 + lo.Y * c2);
            bT = Vector2.Lerp(bT, tgt, reach);
        }

        ppN = 0;
        bool bFront = reach > 0.02f;                             // racking: the free hand goes over the gun
        if (!bFront) Arm2(R_BA_UP, new Vector2(24, 8), BA_A1, BA_L1, R_BA_LO, new Vector2(30, 6), BA_A2, BA_L2, bShoulder, bT, s);
        PAdd(impTex, impSil, R_LEGS, new Vector2(57, 94), P(0, 0), lean, S);
        PAdd(impTex, impSil, R_TORSO, new Vector2(44, 112), P(2, -78 + bob), lean, S);
        Vector2 headAt = P(-12 + 2.5f * jit2, -174 + bob * 1.5f - 3 * scr + 3 * inh);      // centered on the neck
        PAdd(impTex, impSil, head, headOrg, headAt, headRot + headFix + 0.04f * (float)Math.Sin(xe * 7), S * headK * new Vector2(1 - 0.03f * scr, 1 + 0.07f * scr));
        if (live) mouthPos = headAt + new Vector2((float)Math.Cos(lean + headRot - MathHelper.PiOver2), (float)Math.Sin(lean + headRot - MathHelper.PiOver2)) * (30 * s) + new Vector2(-14 * s, 0);
        Arm2(R_GA_UP, new Vector2(12, 10), GA_A1, GA_L1, R_GA_LO, new Vector2(48, 6), GA_A2, GA_L2, shoulder, hand, s);
        if (gun)
        {
            if (xe < G_FACE) PAdd(gunTex, gunSil, new Rectangle(0, 0, R_PISTOL.Width, R_PISTOL.Height), grip, hand, gr, gsc);
            else
            {
                // frame + slide as two pieces, so the slide really racks back
                PAdd(gunTex, gunSil, new Rectangle(0, 26, R_PISTOL.Width, R_PISTOL.Height - 26), grip - new Vector2(0, 26), hand, gr, gsc);
                PAdd(gunTex, gunSil, new Rectangle(0, 0, R_PISTOL.Width, 30), grip - new Vector2(18 * slide, 0), hand, gr, gsc);
            }
        }
        if (bFront) Arm2(R_BA_UP, new Vector2(24, 8), BA_A1, BA_L1, R_BA_LO, new Vector2(30, 6), BA_A2, BA_L2, bShoulder, bT, s);
    }

    // muzzle flash + smoke + shell casing (shared by both gun versions)
    // stretched soft blob / crisp ellipse, centered at (x, y), long axis along ang
    void Blob(Texture2D tex, float x, float y, float ang, float len, float w, Color c)
    {
        if (tex == null || len <= 0 || w <= 0) return;
        sb.Draw(tex, new Vector2(x, y), null, c, ang, new Vector2(tex.Width / 2f, tex.Height / 2f), new Vector2(len / tex.Width, w / tex.Height), SpriteEffects.None, 0);
    }
    // muzzle flame: soft outer plume + bright inner plume + crisp white core, all along the barrel
    void Flame(float x, float y, float ang, float len, float w, Color c)
    {
        float dx = (float)Math.Cos(ang), dy = (float)Math.Sin(ang);
        Blob(shadow, x + dx * len * 0.45f, y + dy * len * 0.45f, ang, len * 1.15f, w * 1.6f, c * 0.8f);
        Blob(shadow, x + dx * len * 0.32f, y + dy * len * 0.32f, ang, len * 0.75f, w, c);
        Blob(circle, x + dx * len * 0.22f, y + dy * len * 0.22f, ang, len * 0.48f, w * 0.42f, c);
        Blob(circle, x + dx * len * 0.42f, y + dy * len * 0.42f, ang, len * 0.30f, w * 0.20f, c);
    }

    void BangFx(float mx, float my, float h, float xe, float a, float ang = -MathHelper.PiOver2, bool atCam = false)
    {
        if (xe >= G_BANG)
        {
            float r = xe - G_BANG;
            float dx = (float)Math.Cos(ang), dy = (float)Math.Sin(ang);
            // muzzle blast out of the barrel: two quick frames, then gone
            if (r < 0.075f)
            {
                bool f2 = r >= 0.035f;
                float fa = f2 ? 0.75f : 1, L = (f2 ? 0.80f : 0.58f) * h, Wd = (f2 ? 0.13f : 0.21f) * h;
                Glow(mx + dx * L * 0.3f, my + dy * L * 0.3f, 0.55f * h, Color.White * (0.75f * fa));
                if (atCam)
                {
                    // blast coming straight at the camera: a burst in every direction + the bullet growing toward the lens
                    for (int i = 0; i < 7; i++) Flame(mx, my, i / 7f * MathHelper.TwoPi + 0.4f + Hash(5, i) * 0.4f, L * (0.30f + 0.25f * Hash(6, i)), Wd * 0.55f, Color.White * fa);
                    Blob(shadow, mx, my, 0, L * 1.2f, L * 1.2f, Color.White * (0.8f * fa));
                }
                Flame(mx, my, ang, atCam ? L * 0.35f : L, Wd, Color.White * fa);
                Flame(mx, my, ang + 1.15f, L * 0.36f, Wd * 0.55f, Color.White * fa);
                Flame(mx, my, ang - 1.15f, L * 0.36f, Wd * 0.55f, Color.White * fa);
                Flame(mx, my, ang + 0.35f, L * 0.55f, Wd * 0.45f, Color.White * (0.8f * fa));
                Flame(mx, my, ang - 0.35f, L * 0.55f, Wd * 0.45f, Color.White * (0.8f * fa));
                Circle(mx, my, (f2 ? 0.06f : 0.09f) * h, Color.White * fa);
            }
            if (atCam && r < 0.05f)
            {
                float bg = r / 0.05f;                                   // the bullet, rushing at the glass
                Circle(mx, my, (0.01f + 0.07f * bg * bg) * h, Color.White * a);
            }
            // smoke puffs drifting up out of the barrel
            for (int i = 0; i < 4; i++)
            {
                float st = r - i * 0.06f;
                if (st <= 0 || st > 1.1f) continue;
                float push = 0.22f * h * EaseOut(st / 0.5f);                     // blown out of the barrel, then rises
                float sx2 = mx + dx * push + (Hash(7, i) - 0.5f) * 0.05f * h;
                float sy2 = my + dy * push - st * st * (0.25f + 0.1f * Hash(9, i)) * h;
                Glow(sx2, sy2, (0.05f + 0.22f * EaseOut(st / 1.1f)) * h, Color.White * (0.22f * (1 - st / 1.1f) * a));
            }
            // shell casing flips out and falls
            if (r < 0.9f)
            {
                float bx = mx - dx * 0.10f * h, by = my - dy * 0.10f * h;            // ejects from the slide, up and back
                float cx2 = bx - dx * r * 0.35f * h, cy2 = by - r * 0.95f * h + r * r * 2.6f * h;
                Streak(cx2, cy2, r * 30, 0.022f * h, 0.011f * h, Color.White * a);
            }
        }
    }

    // bullet hole + cracked glass on the lens; the halves fall apart on the shatter
    void DrawCracks(float W, float H, float xe, float u)
    {
        return;      // (no glass any more: the shot cuts straight to the game)
#pragma warning disable 0162
        float grow = EaseOut((xe - G_BANG - 0.045f) / 0.07f); if (xe < G_BANG + 0.045f) grow = 0;
        float open = EaseIn((xe - G_SHATTER) / 0.62f), gapH = open * H * 0.52f;
        float fade = 1 - Smooth((xe - G_SHATTER - 0.15f) / 0.35f);
        if (fade <= 0) return;
        Color cc = Color.White * (0.85f * fade);
        const int R = 13;
        float[] rx = new float[R * 4], ry = new float[R * 4];      // points along each crack, for the rings
        for (int i = 0; i < R; i++)
        {
            float an = i / (float)R * MathHelper.TwoPi + (Hash(21, i) - 0.5f) * 0.35f;
            float total = (200 + 650 * Hash(22, i)) * u * grow, x = holeX, y = holeY;
            for (int sgi = 0; sgi < 4; sgi++)
            {
                float seg = total * (0.18f + 0.12f * sgi), a2 = an + (Hash(23, i * 7 + sgi) - 0.5f) * 0.45f;
                float nx = x + (float)Math.Cos(a2) * seg, ny = y + (float)Math.Sin(a2) * seg;
                float off = y < H / 2 ? -gapH : gapH;
                Streak(x, y + off, (float)Math.Atan2(ny - y, nx - x), seg, Math.Max(1, (2.6f - sgi * 0.5f) * u), cc);
                if (Hash(24, i * 7 + sgi) > 0.6f)   // little side branch
                {
                    float ba = a2 + (Hash(25, i * 7 + sgi) > 0.5f ? 0.7f : -0.7f);
                    Streak(nx, ny + off, ba, seg * 0.4f, Math.Max(1, 1.2f * u), cc * 0.7f);
                }
                x = nx; y = ny; rx[i * 4 + sgi] = x; ry[i * 4 + sgi] = y;
            }
        }
        // the broken rings between neighbouring cracks
        for (int ring = 0; ring < 2; ring++)
            for (int i = 0; i < R; i++)
            {
                if (Hash(26, i + ring * 31) < 0.3f) continue;
                int j = (i + 1) % R;
                float x1 = rx[i * 4 + ring], y1 = ry[i * 4 + ring], x2 = rx[j * 4 + ring], y2 = ry[j * 4 + ring];
                float off = y1 < H / 2 ? -gapH : gapH;
                float d = (float)Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
                Streak(x1, y1 + off, (float)Math.Atan2(y2 - y1, x2 - x1), d, Math.Max(1, 1.5f * u), cc * 0.8f);
            }
        // the hole itself
        float hoff = holeY < H / 2 ? -gapH : gapH;
        Circle(holeX, holeY + hoff, 16 * u * grow, Color.White * (0.6f * fade));
        // white flash for a frame or two on the bang
        float r = xe - G_BANG - 0.045f;     // the bullet hits the glass
        if (r > 0 && r < 0.25f) Rect(0, 0, W, H, Color.White * ((r < 0.035f ? 0.9f : 0.5f * (float)Math.Exp(-(r - 0.035f) * 14))));
    }

    // logo cut into horizontal strips; glitch > 0 shoves some strips sideways
    void LogoGlitch(float cx, float cy, float h, Color c, float glitch, int seed)
    {
        if (logo == null) return;
        float sc = h / logo.Height, w = logo.Width * sc;
        int n = glitch > 0.5f ? 12 : 1;
        for (int i = 0; i < n; i++)
        {
            int y0 = logo.Height * i / n, y1 = logo.Height * (i + 1) / n;
            float off = 0;
            if (glitch > 0.5f && Hash(seed, i) > 0.55f) off = (Hash(seed, i + 50) - 0.5f) * 2 * glitch;
            sb.Draw(logo, new Vector2(cx - w / 2 + off, cy - h / 2 + y0 * sc), new Rectangle(0, y0, logo.Width, y1 - y0), c, 0, Vector2.Zero, sc, SpriteEffects.None, 0);
        }
    }

    // ---------- the intro ----------
    void DrawIntro(float W, float H)
    {
#if TESTBUILD
        if (Environment.GetEnvironmentVariable("CM_POSE") != null && introT > 0.3f)
        {
            LoadImp();
            Rect(0, 0, W, H, Color.Black);
            float[] xs = { 0.12f, 0.32f, 0.45f, 0.90f, 1.22f, 1.40f, 1.62f, 1.80f };
            string xse = Environment.GetEnvironmentVariable("CM_XS");
            if (xse != null) xs = Array.ConvertAll(xse.Split(','), v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
            for (int i = 0; i < xs.Length; i++)
            {
                float px = W * (i % 4 + 0.5f) / 4, py = H * (i / 4 + 1) / 2 - 20;
                float tt = xs[i];
                float sw = Smooth(tt / 0.10f);
                DrawImp(px, py, H * 0.36f, tt, 1, 0, 1, 1);
                TextCS(tt.ToString("0.00"), px, py + 12, 18, 1, Color.White);
            }
            return;
        }
#endif
        float t = introT, u = H / 1080f;
        float cx = W / 2, cy = H / 2 - 70 * u;
        float diag = (float)Math.Sqrt(W * W + H * H);
        int fi = (int)(t * 60);

        // camera shake
        float shake = 0;
        if (t > I_CHARGE && t < I_HIT) { float r = (t - I_CHARGE) / (I_HIT - I_CHARGE); shake = 9 * u * r * r; }
        if (t >= I_HIT) shake += 46 * u * (float)Math.Exp(-(t - I_HIT) * 5.5f);
        for (int i = 0; i < TitleText.Length; i++) { float lt = LetterTime(i); if (lt > 0 && t >= lt) shake += 7 * u * (float)Math.Exp(-(t - lt) * 22); }
        if (t >= I_STAMP) shake += 22 * u * (float)Math.Exp(-(t - I_STAMP) * 9);
        for (int i = 0; i < WordT.Length; i++) if (t >= WordT[i] && t < I_HIT) shake += (8 + i * 2) * u * (float)Math.Exp(-(t - WordT[i]) * 18);
        if (!songMode) foreach (float pt in Pulses) if (t >= pt) shake += 7 * u * (float)Math.Exp(-(t - pt) * 16);
        { float x0 = t - exitAt;
          if (x0 >= G_BANG) shake += 28 * u * (float)Math.Exp(-(x0 - G_BANG) * 11);
          if (x0 > 0) shake += 7 * u * ScreamAmt(x0); }
        // ---- the continue page reacts to the song ----
        bool live = songMode && songStarted && t >= HOLD_T;
        float spos = live ? SongPos() : 0, dropAgo = live ? t - HOLD_T : 99;
        int kIdx = 0, sIdx = 0;
        float kickAgo = live ? Since(kicks, spos, out kIdx) : 99;
        float snareAgo = live ? Since(snares, spos, out sIdx) : 99;
        float bass = live ? Bass(spos) : 0;
        float fadeIn = live ? Smooth(dropAgo / SONG_FADE) : 0;          // reactions grow in with the music
        bass *= fadeIn;
        float kick = 0.5f * (float)Math.Exp(-kickAgo * 6) * fadeIn, snare = 0.4f * (float)Math.Exp(-snareAgo * 10) * fadeIn;   // chill: soft + slow
        // chill: no camera shake on kicks
        float sx = (Hash(fi, 1) - 0.5f) * 2 * shake, sy = (Hash(fi, 2) - 0.5f) * 2 * shake;
        cx += sx; cy += sy;

        // background: solid black, then blinds that slide away at the end
        // ---- exit: inhale -> flash -> everything blasts out -> a seam slices the middle -> screen splits open ----
        float content = 1, xe = t - exitAt;          // xe: seconds since the player pressed continue
        float inhale = 0, blast = 0;
        if (xe >= 0)
        {
            inhale = Smooth((xe - G_SHATTER + 0.12f) / 0.12f) * (1 - Smooth((xe - G_SHATTER) / 0.06f));
            blast = Math.Max(0, xe - G_SHATTER);
            content = 1 - Smooth((xe - G_BANG) / 0.06f);
            float seam = EaseOut((xe - G_SHATTER + 0.03f) / 0.10f);     // the crack runs across the glass
            float open = xe >= G_BANG ? 1 : 0;                           // the shot cuts straight to the game
            float gapH = open * H * 0.52f;
            Rect(0, -gapH, W, H / 2 + 1, Color.Black);
            Rect(0, H / 2 + gapH, W, H / 2 + 1, Color.Black);
            if (seam > 0 && open < 1)
            {
                float sw = W * seam, sa = 1 - open;
                if (gapH < 1) Rect(W / 2 - sw / 2, H / 2 - 1.5f * u, sw, 3 * u, Color.White * sa);
                else
                {
                    Rect(0, H / 2 - gapH - 2 * u, W, 2 * u, Color.White * (0.9f * sa));
                    Rect(0, H / 2 + gapH, W, 2 * u, Color.White * (0.9f * sa));
                }
                if (gapH < 1) Glow(W / 2, H / 2, W * 0.35f * seam, Color.White * 0.10f);
            }
        }
        else Rect(0, 0, W, H, Color.Black);

        // ===== 2. CHARGE =====
        if (t >= I_CHARGE && t < I_HIT)
        {
            float r = (t - I_CHARGE) / (I_HIT - I_CHARGE);
            float collapse = t > I_HIT - I_COLLAPSE ? 1 - (I_HIT - t) / I_COLLAPSE : 0;   // everything sucked to a dot
            // particles pulled into the centre
            for (int i = 0; i < 55; i++)
            {
                float st = I_CHARGE + Hash(i, 3) * 0.75f;
                if (t < st) continue;
                float p = MathHelper.Clamp((t - st) / (I_HIT - 0.05f - st), 0, 1);
                float ang = Hash(i, 4) * MathHelper.TwoPi + p * 0.6f;
                float R0 = (0.35f + Hash(i, 5) * 0.75f) * diag * 0.6f;
                float rad = R0 * (1 - p * p);
                float px2 = cx + (float)Math.Cos(ang) * rad, py2 = cy + (float)Math.Sin(ang) * rad;
                float len = (6 + 90 * p * p) * u * (0.5f + Hash(i, 6));
                float a = Math.Min(1, (t - st) / 0.15f) * (0.35f + 0.65f * Hash(i, 7));
                Streak(px2, py2, ang + MathHelper.Pi, len, (1.5f + Hash(i, 8) * 2) * u, Color.White * a);
            }
            // core that pumps with each heartbeat
            float beat = 0;
            foreach (float b in Beats) if (t >= b) beat = Math.Max(beat, (float)Math.Exp(-(t - b) * 9));
            float core = (18 + 120 * r * r + 60 * beat) * u * (1 - collapse);
            float dim = 1;
            Glow(cx, cy, core * 3.2f, Color.White * (0.18f + 0.25f * beat) * (1 - collapse) * dim);
            Circle(cx, cy, core * 0.35f, Color.White * (0.6f + 0.4f * r) * dim);
            // each heartbeat throws a ring outward
            foreach (float b in Beats)
            {
                float k = t - b; if (k < 0 || k > 0.5f) continue;
                Ring(cx, cy, (60 + k * 1500) * u, Color.White * (0.45f * (1 - k / 0.5f)));
            }
            // build-up hits: the core flares, throws a ring and a burst of streaks
            if (collapse <= 0)
                for (int w = 0; w < WordT.Length; w++)
                {
                    float k = t - WordT[w];
                    if (k < 0 || k > 0.45f) continue;
                    float pw = 1 + w * 0.15f;
                    float fa = (float)Math.Exp(-k * 9);
                    Glow(cx, cy, (140 + 90 * w) * u * (0.6f + 0.4f * fa), Color.White * (0.35f * fa));
                    Ring(cx, cy, (50 + k * 1700 * pw) * u, Color.White * (0.5f * Math.Max(0, 1 - k / 0.45f)));
                    for (int j2 = 0; j2 < 14; j2++)
                    {
                        float ang = (j2 + Hash(w, j2) * 0.8f) / 14f * MathHelper.TwoPi;
                        float d0 = (30 + k * 1400 * pw) * u, len = (40 + 160 * fa) * u * pw;
                        Streak(cx + (float)Math.Cos(ang) * d0, cy + (float)Math.Sin(ang) * d0, ang, len, 2.2f * u, Color.White * (0.7f * fa));
                    }
                    float fl = (0.10f + 0.02f * w) * (float)Math.Exp(-k * 22);
                    if (fl > 0.01f) Rect(0, 0, W, H, Color.White * fl);
                }
        }

        // ===== 3. IMPACT + TITLE =====
        if (t >= I_HIT)
        {
            float k = t - I_HIT;
            // shockwave rings
            for (int i = 0; i < 2; i++)
            {
                float kk = k - i * 0.12f;
                if (kk <= 0 || kk > 1.1f) continue;
                float rr = EaseOut(kk / 1.1f) * diag * (0.55f + i * 0.12f);
                Ring(cx, cy, rr, Color.White * ((i == 0 ? 0.9f : 0.5f) * (1 - kk / 1.1f) * content));
            }
            // cracks shooting out from the centre
            for (int i = 0; i < 10; i++)
            {
                float ang = (i + Hash(i, 30) * 0.7f) / 10f * MathHelper.TwoPi;
                float grow = EaseOut(k / 0.14f);
                float len = grow * diag * (0.25f + Hash(i, 31) * 0.4f);
                float a = Math.Max(0, 1 - k / 0.9f) * content;
                // jagged: 3 segments with small turns
                float x = cx, y = cy, seg = len / 3;
                for (int s = 0; s < 3; s++)
                {
                    float aa = ang + (Hash(i, 40 + s) - 0.5f) * 0.35f;
                    Streak(x, y, aa, seg, (3.2f - s) * u, Color.White * (a * (0.9f - s * 0.2f)));
                    x += (float)Math.Cos(aa) * seg; y += (float)Math.Sin(aa) * seg;
                }
            }
            // flying debris
            for (int i = 0; i < 45; i++)
            {
                float ang = Hash(i, 50) * MathHelper.TwoPi;
                float spd = (700 + Hash(i, 51) * 2300) * u, drag = 2.2f + Hash(i, 52) * 2;
                float dist = spd * (1 - (float)Math.Exp(-k * drag)) / drag;
                float x = cx + (float)Math.Cos(ang) * dist;
                float y = cy + (float)Math.Sin(ang) * dist + 260 * u * k * k;
                float life = 0.8f + Hash(i, 53) * 1.0f;
                float a = Math.Max(0, 1 - k / life) * content;
                if (a <= 0) continue;
                float sz = (4 + Hash(i, 54) * 12) * u;
                float rot = Hash(i, 55) * 6 + k * (Hash(i, 56) - 0.5f) * 22;
                Color c = Hash(i, 57) > 0.5f ? Color.White : new Color(150, 150, 150);
                sb.Draw(white, new Vector2(x, y), null, c * a, rot, new Vector2(0.5f, 0.5f), new Vector2(sz, sz * (0.25f + Hash(i, 58) * 0.6f)), SpriteEffects.None, 0);
            }
            // slow drifting embers afterwards
            for (int i = 0; i < 24; i++)
            {
                float st = 0.15f + Hash(i, 60) * 0.5f;
                if (k < st) continue;
                float kk = (k - st) % 9f;   // embers keep drifting up forever while the song holds
                float x = Hash(i, 61) * W + (float)Math.Sin(kk * (1 + Hash(i, 62)) + i) * 30 * u;
                float y = H * (0.55f + Hash(i, 63) * 0.5f) - kk * (40 + Hash(i, 64) * 90) * u;
                float a = Math.Min(1, kk / 0.4f) * 0.5f * Hash(i, 65) * content;
                Circle(x, y, (1.2f + Hash(i, 66) * 2.2f) * u, Color.White * a);
            }

            float lh = 330 * u;
            if (live)
            {
                float ca = content * fadeIn;
                // whole background breathes with the 808s
                Glow(cx, cy, diag * 0.5f, Color.White * ((0.03f + 0.08f * bass + 0.05f * kick) * ca));
                // circular visualizer around the logo (64 bars, mirrored, slowly turning)
                float R0 = lh * 0.64f * (1 + 0.05f * kick);
                for (int i = 0; i < 64; i++)
                {
                    int b = i < 32 ? i : 63 - i;
                    float v = Band(spos, b);
                    float ang = i / 64f * MathHelper.TwoPi + t * 0.12f - MathHelper.PiOver2;
                    float len = (5 + 95 * v * v) * u * (1 + 0.35f * kick);
                    Streak(cx + (float)Math.Cos(ang) * R0, cy + (float)Math.Sin(ang) * R0, ang, len, 5 * u, Color.White * ((0.25f + 0.6f * v) * ca));
                }
                // 808 halo
                Ring(cx, cy, lh * (0.95f + 0.16f * bass + 0.08f * kick), Color.White * ((0.10f + 0.30f * bass) * ca));
                // kick: spark burst flying out from the logo
                if (kickAgo < 0.5f)
                    for (int i = 0; i < 20; i++)
                    {
                        float ang = (i + Hash(kIdx, i) * 0.9f) / 20f * MathHelper.TwoPi;
                        float d0 = R0 + (60 + kickAgo * (380 + 220 * Hash(kIdx, i + 40))) * u;
                        Streak(cx + (float)Math.Cos(ang) * d0, cy + (float)Math.Sin(ang) * d0, ang, (18 + 40 * kick) * u, 2.5f * u, Color.White * (0.22f * (float)Math.Exp(-kickAgo * 5) * ca));
                    }
            }

            // the logo slams in
            float slam = k < 0.10f ? 3.4f - 2.4f * EaseIn(k / 0.10f) * 1.0f : 1;
            if (k >= 0.10f) { float kk = k - 0.10f; slam = 1 - 0.07f * (float)Math.Exp(-kk * 9) * (float)Math.Cos(kk * 38); }
            float pulse = 0;
            if (songMode) pulse = Math.Max(bass * 0.8f, kick);      // pumps with the 808s, punches on kicks
            else foreach (float pt in Pulses) if (t >= pt) pulse = Math.Max(pulse, (float)Math.Exp(-(t - pt) * 9));
            slam *= 1 + 0.035f * pulse + 0.02f * kick;
            // exit: the logo shoots at the camera (accelerates, fills the screen, passes the lens)
            float la = Math.Min(1, k / 0.05f) * content;
            // puppet pose for the gun exit
            float pRot = 0, pSx = 1, pSy = 1, pLift = 0;
            if (xe >= 0)
            {
                float antic = Smooth(xe / G_POP) * (1 - Smooth((xe - G_POP) / 0.05f));          // squash down first
                pSx += 0.04f * antic; pSy -= 0.06f * antic; pRot += 0.04f * antic;
                float sw = BackOut((xe - G_POP) / (G_SWING - G_POP));                             // leans into the swing
                pRot -= 0.05f * sw * (1 - Smooth((xe - G_FACE) / 0.06f));
                float lunge = BackOut((xe - G_FACE) / 0.22f);                                     // snaps toward the camera
                slam *= 1 + 0.12f * lunge + 0.16f * Smooth((xe - G_FACE) / (G_BANG - G_FACE)) * (1 - Smooth((xe - G_BANG - 0.25f) / 0.6f));
                if (xe >= G_BANG)
                {
                    float r = xe - G_BANG, rk = (float)Math.Exp(-r * 6);
                    pRot += 0.14f * rk * (float)Math.Cos(r * 14) * (r < 0.04f ? r / 0.04f : 1);    // recoil kicks it back, wobbles
                    pLift = -0.05f * rk; pSy += 0.05f * rk; pSx -= 0.03f * rk;
                }
            }
            float glitch = 0;
            if (k < 0.35f) glitch = 60 * u * (1 - k / 0.35f);
            // chill: no snare glitch
            if (logo != null)
            {
                float ghost = 22 * u * (float)Math.Exp(-k * 4) + (glitch > 0 ? 8 * u : 0) + 6 * u * kick;
                if (live && xe < 0) LogoGlitch(cx + ghost, cy, lh * slam, new Color(70, 70, 70) * (0.5f * la * kick), glitch, fi + 7);
                Glow(cx, cy, lh * 1.1f * slam, Color.White * ((0.10f + 0.12f * pulse) * la));
                if (songMode) { if (kickAgo < 0.6f) Ring(cx, cy, (lh * 0.6f + kickAgo * 1400 * u), Color.White * (0.14f * (1 - kickAgo / 0.6f) * content * fadeIn)); }
                else foreach (float pt in Pulses) { float pk = t - pt; if (pk >= 0 && pk < 0.6f) Ring(cx, cy, (lh * 0.6f + pk * 1400 * u), Color.White * (0.4f * (1 - pk / 0.6f) * content)); }
                if (xe >= 0)
                {
                    float lhs = lh * slam, ly = cy + pLift * lhs;
                    if (impTex != null)
                    {
                        // the white logo fills in to the real imp puppet, which pops out of it
                        float swap = Smooth(xe / 0.22f);
                        if (swap < 1) LogoPose(cx, ly, lhs, Color.White * (la * (1 - swap)), pRot, pSx, pSy);
                        float ipop = 0.85f + 0.15f * BackOut(xe / 0.30f);
                        DrawImp(cx, ly + lhs / 2, lhs * 1.08f * ipop, xe, la * swap, pRot, pSx, pSy);
                        goto logoDone;
                    }
                    LogoPose(cx + 10 * u, ly, lhs, new Color(90, 90, 90) * (0.5f * la), pRot, pSx, pSy);   // drop shadow copy
                    LogoPose(cx, ly, lhs, Color.White * la, pRot, pSx, pSy);
                    // the shoulder, after the pose (pivot = feet)
                    float px = cx, py = ly + lhs / 2;
                    float lx = SHOULDER_X * lhs * pSx, lyy = (SHOULDER_Y - 0.5f) * lhs * pSy;
                    float cr = (float)Math.Cos(pRot), sr = (float)Math.Sin(pRot);
                    DrawGun(px + lx * cr - lyy * sr, py + lx * sr + lyy * cr, lhs, xe, la);
                    logoDone:;
                }
                else
                {
                    LogoGlitch(cx - ghost, cy, lh * slam, new Color(120, 120, 120) * (0.5f * la), glitch, fi);
                    LogoGlitch(cx, cy, lh * slam, Color.White * la, glitch, fi + 3);
                }
            }

            // title letters slam in one by one
            float tpx = 58 * u, gap = 16 * u;
            float total = 0;
            for (int i = 0; i < TitleText.Length; i++) total += (TitleText[i] == ' ' ? 26 * u : TextW(TitleText[i].ToString(), tpx)) + (i < TitleText.Length - 1 ? gap : 0);
            float tx = cx - total / 2, ty = cy + lh / 2 + 70 * u;
            for (int i = 0; i < TitleText.Length; i++)
            {
                char ch = TitleText[i];
                float cw = ch == ' ' ? 26 * u : TextW(ch.ToString(), tpx);
                float lt = LetterTime(i);
                if (lt > 0 && t >= lt)
                {
                    float p = (t - lt) / 0.09f;
                    float s = p < 1 ? 2.6f - 1.6f * EaseIn(p) : 1;
                    float a = Math.Min(1, p * 1.5f) * (xe >= 0 ? 1 - Smooth(blast / 0.06f) : 1);
                    // exit: letters get pulled in, then blast out sideways (outer ones fastest)
                    float off = (tx + cw / 2 - cx) / Math.Max(1, total / 2);
                    float fly = xe >= 0 ? off * (-14 * u * inhale + W * 0.75f * EaseIn(blast / 0.42f) * (0.6f + 0.4f * Math.Abs(off))) : 0;
                    float lift = xe >= 0 ? -60 * u * EaseIn(blast / 0.42f) * (1 - Math.Abs(off)) : 0;
                    float hop = live ? -4 * u * (float)Math.Exp(-Math.Max(0, kickAgo - i * 0.012f) * 14) * (kickAgo >= i * 0.012f ? 1 : 0) * fadeIn : 0;
                    TextCS(ch.ToString(), tx + cw / 2 + fly, ty + hop + lift, tpx, s * (1 + 0.4f * EaseIn(blast / 0.42f)), Color.White * a);
                }
                tx += cw + gap;
            }

            // MOD MENU stamp
            if (t >= I_STAMP)
            {
                float kk = t - I_STAMP;
                float s = kk < 0.08f ? 2.2f - 1.2f * EaseIn(kk / 0.08f) : 1 + 0.05f * (float)Math.Exp(-(kk - 0.08f) * 10) * (float)Math.Cos((kk - 0.08f) * 45);
                float a = Math.Min(1, kk / 0.05f) * content;
                string sub = "M O D   M E N U";
                float spx = 22 * u * s;
                float pw = TextW(sub, spx) + 40 * u * s, ph = 42 * u * s;
                float py = ty + 70 * u + (xe >= 0 ? 320 * u * EaseIn(blast / 0.4f) - 8 * u * inhale : 0);   // exit: badge drops away
                if (kk < 0.6f) Ring(cx, py, (40 + kk * 900) * u, Color.White * (0.6f * (1 - kk / 0.6f) * content));
                Round(cx - pw / 2, py - ph / 2, pw, ph, ph / 2, Color.White * a);
                TextCS(sub, cx, py, 22 * u, s, Ink * a);
                // credits
                float ca = MathHelper.Clamp((kk - 0.35f) / 0.5f, 0, 1) * content;
                string cr = "by qtjw   -   " + CREDIT_SC_SHORT + "   -   " + VERSION;
                float ar = pfp != null ? 30 * u : 0, gapA = pfp != null ? 16 * u : 0;
                float crw = ar * 2 + gapA + TextW(cr, 19 * u);
                float crx = cx - crw / 2, cry = py + 74 * u + (1 - EaseOut(ca)) * 10 * u;
                if (pfp != null)
                {
                    // pfp: spins + pops in like a cut-out, sways to the bar, hops on kicks, flinches at the bang
                    float pk = kk - 0.35f;
                    float pop = BackOut(pk / 0.35f), rot = -0.9f * (1 - BackOut(pk / 0.45f));
                    float avx = crx + ar, avy = cry + 2 * u * (float)Math.Sin(t * 2.2f);
                    if (live)
                    {
                        rot += 0.08f * (float)Math.Sin(spos / (2 * SONG_BEAT) * MathHelper.TwoPi) * fadeIn;
                        avy -= 10 * u * kick;
                        if (snareAgo < 0.5f) Ring(avx, avy, ar * (1.15f + snareAgo * 2.4f), Color.White * (0.35f * (1 - snareAgo / 0.5f) * ca * fadeIn));
                    }
                    if (xe >= G_BANG)
                    {
                        float r = xe - G_BANG, flc = (float)Math.Exp(-r * 9);
                        rot += 0.3f * flc * (float)Math.Cos(r * 30); pop *= 1 - 0.18f * flc; avx += 5 * u * flc * (float)Math.Sin(r * 60);
                    }
                    AvatarRot(avx, avy, ar * Math.Max(0, pop), ca, rot);
                }
                Text(cr, crx + ar * 2 + gapA, cry - 12 * u, 19 * u, TextHi * ca);
            }

            // a light sweep across everything after the stamp
            float sweepT = t - I_STAMP - 0.25f;
            if (songMode && sweepT > 0) sweepT %= 8 * SONG_BEAT;      // again every 2 bars while the song holds
            if (sweepT > 0 && sweepT < 0.7f)
            {
                float sp = sweepT / 0.7f;
                float sxp = -300 * u + (W + 600 * u) * Smooth(sp);
                for (int b = 0; b < 5; b++) Streak(sxp + b * 14 * u, -50 * u, MathHelper.PiOver2 + 0.35f, H + 200 * u, (22 - b * 4) * u, Color.White * (0.035f * content));
            }

            // the white flash on the hit (on top of everything)
            float fl = k < 0.04f ? 1 : (float)Math.Exp(-(k - 0.04f) * 9);
            if (fl > 0.01f) Rect(0, 0, W, H, Color.White * (fl * 0.95f));
            if (t >= I_STAMP && t < I_STAMP + 0.35f) Rect(0, 0, W, H, Color.White * (0.22f * (float)Math.Exp(-(t - I_STAMP) * 14)));
            // exit: flash + shockwave the moment everything blasts out
            if (xe >= G_SHATTER)
            {
                float bf = blast < 0.05f ? 1 : (float)Math.Exp(-(blast - 0.05f) * 6.5f);     // the shot: white out, then the game
                Rect(0, 0, W, H, Color.White * bf);
            }
            if (live)
            {
                float kf = 0;   // chill: no kick flash
                if (kf > 0.01f) Rect(0, 0, W, H, Color.White * (kf * content));
                if (snare > 0.05f)   // snares: a few thin lines tear across the screen
                    for (int i = 0; i < 3; i++)
                        Rect(0, H * (0.1f + 0.8f * Hash(sIdx, i + 70)), W, (1 + 3 * Hash(sIdx, i + 80)) * u, Color.White * (0.12f * snare * content));
            }
        }

        // continue prompt, only once the whole intro has played (turn the intro off in Settings > Intro)
        if (promptAt >= 0 && t < exitAt + 0.25f)
        {
            float pa = Smooth((t - promptAt) / 0.8f) * (t >= exitAt ? 1 - Smooth((t - exitAt) / 0.25f) : 1);
            float breathe = 0.70f + 0.30f * (float)Math.Sin((t - promptAt) * 2.6f);
            TextCS("PRESS ANY KEY TO CONTINUE", W / 2, H - 70 * u + (1 - EaseOut((t - promptAt) / 0.8f)) * 14 * u, 18 * u, 1, Color.White * (pa * breathe));
        }
        if (t >= exitAt) DrawCracks(W, H, t - exitAt, u);
    }

    // ---------- the sound (stereo, synthesized on the same timeline) ----------
    SoundEffect MakeIntroSound()
    {
        byte[] pcm = introPcm ?? MakeIntroPcm(songPcm != null);
        return new SoundEffect(pcm, 44100, AudioChannels.Stereo);
    }

    // ---- waiting for the game + holding its music ----
    volatile byte[] introPcm;
    bool introPcmStarted, holdLogged;
    float introWait;

    // the game's own loading screen (Game1.loader) is finished
    bool GameReady()
    {
        try { object ld = R.SG("CharlieWin.Game1", "loader"); return ld != null && R.B(ld, "isDone"); } catch { return true; }
    }

    // called every frame before the intro starts: build the sound in the background and
    // start as soon as it's ready (the game's loading screen is held still meanwhile)
    bool IntroReadyToStart(float dt)
    {
        if (!sIntro) return true;
        introWait += dt;
        if (!introPcmStarted)
        {
            introPcmStarted = true;
            new System.Threading.Thread(() =>
            {
                try { LoadSong(); } catch (Exception e) { Launcher.Log("intro song: " + e.Message); }
                try { introPcm = MakeIntroPcm(songPcm != null); } catch (Exception e) { Launcher.Log("intro pcm: " + e.Message); }
                songTried = true;
            }) { IsBackground = true }.Start();
        }
        bool soundOk = (songTried && introPcm != null) || introWait > 8f;
        return soundOk;
    }

    // freezes the game's loading screen on its first frame (its music starts once it moves),
    // so it plays normally right after the intro
    void HoldLoader()
    {
        try
        {
            object ld = R.SG("CharlieWin.Game1", "loader");
            if (ld != null && !R.B(ld, "isDone")) R.S(ld, "loadFrame", 0f);
        }
        catch (Exception e) { if (!holdLogged) { holdLogged = true; Launcher.Log("hold loader: " + e.Message); } }
    }

    // songAfter: the song takes over on the continue page, so leave out the end beat + exit whoosh
    byte[] MakeIntroPcm(bool songAfter)
    {
        const int SR = 44100;
        float len = songAfter ? HOLD_T + 1.6f : INTRO_LEN + 0.6f;
        int n = (int)(SR * len);
        float[] L = new float[n], Rr = new float[n], wL = new float[n], wR = new float[n];
        Random rnd = new Random(1337);

        var letters = new System.Collections.Generic.List<float>();
        var letterPan = new System.Collections.Generic.List<float>();
        for (int i = 0; i < TitleText.Length; i++) { float lt = LetterTime(i); if (lt > 0) { letters.Add(lt); letterPan.Add(i / (float)(TitleText.Length - 1) * 2 - 1); } }

        float lpA = 0, lpB = 0, lpC = 0, lpD = 0, drPh1 = 0, drPh2 = 0, swPh = 0, subPh = 0, midPh = 0, stSubPh = 0, hbPh = 0, prevN = 0;
        float[] mf = { 523.3f, 1187f, 1761f, 2637f, 3322f, 4186f };
        float[] ma = { 0.30f, 0.22f, 0.18f, 0.12f, 0.08f, 0.05f };
        float[] mp = new float[mf.Length];
                for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float nL = (float)(rnd.NextDouble() * 2 - 1), nR = (float)(rnd.NextDouble() * 2 - 1);
            float hp = nL - prevN; prevN = nL;            // high-passed noise for clicks
            float l = 0, r = 0, wl = 0, wr = 0;

            // --- low drone that builds until the hit ---
            if (t < I_HIT - 0.07f)
            {
                float g = 0.04f + 0.30f * Smooth(t / I_HIT) * Smooth(t / I_HIT);
                drPh1 += 41.2f / SR; drPh2 += 41.75f / SR;
                float saw = (drPh1 % 1) * 2 - 1 + (drPh2 % 1) * 2 - 1;
                lpA += (saw - lpA) * (0.01f + 0.06f * t / I_HIT);
                l += lpA * g; r += lpA * g;
            }

            // --- heartbeats ---
            foreach (float b in Beats)
            {
                float k = t - b;
                if (k < 0 || k > 0.35f) continue;
                if (k < 1f / SR) hbPh = 0;
                float f = 42 + 40 * (float)Math.Exp(-k * 30);
                hbPh += MathHelper.TwoPi * f / SR;
                float v = (float)Math.Sin(hbPh) * ((float)Math.Exp(-k * 13) + 0.45f * (k > 0.11f ? (float)Math.Exp(-(k - 0.11f) * 16) : 0)) * 0.85f;
                l += v; r += v;
            }

            // --- riser: noise opening up + rising tone ---
            if (t >= I_CHARGE && t < I_HIT - 0.07f)
            {
                float rr = (t - I_CHARGE) / (I_HIT - 0.07f - I_CHARGE);
                float a = 0.01f + 0.5f * rr * rr;
                lpB += (nL - lpB) * a; lpC += (nR - lpC) * a;
                float g = rr * rr * 0.28f;
                l += lpB * g; r += lpC * g; wl += lpB * g * 0.6f; wr += lpC * g * 0.6f;
                swPh += MathHelper.TwoPi * (140 * (float)Math.Pow(2, rr * 3.6f)) / SR;
                float tone = (float)Math.Sin(swPh) * rr * rr * 0.08f;
                l += tone; r += tone;
            }

            // --- THE HIT ---
            if (t >= I_HIT)
            {
                float k = t - I_HIT;
                float subF = 36 + 150 * (float)Math.Exp(-k * 9);
                subPh += MathHelper.TwoPi * subF / SR;
                float sub = (float)Math.Sin(subPh) * (float)Math.Exp(-k * 1.3f) * 1.05f;
                float midF = 90 + 170 * (float)Math.Exp(-k * 22);
                midPh += MathHelper.TwoPi * midF / SR;
                float mid = (float)Math.Tanh(Math.Sin(midPh) * 4) * (float)Math.Exp(-k * 6) * 0.42f;
                float crack = nL * (float)Math.Exp(-k * 32) * 0.95f, crackR = nR * (float)Math.Exp(-k * 32) * 0.95f;
                lpD += (nL - lpD) * 0.02f;
                float rumble = lpD * (float)Math.Exp(-k * 1.6f) * 1.4f;
                float metal = 0;
                for (int j = 0; j < mf.Length; j++) { mp[j] += MathHelper.TwoPi * mf[j] / SR; metal += (float)Math.Sin(mp[j]) * ma[j]; }
                metal *= (float)Math.Exp(-k * 2.0f) * 0.24f;
                l += sub + mid + crack + rumble + metal; r += sub + mid + crackR + rumble + metal;
                wl += crack * 0.8f + metal * 1.5f + mid * 0.3f; wr += crackR * 0.8f + metal * 1.5f + mid * 0.3f;
            }

            // --- build-up hits (pitch climbs each one, cut for the silence before the drop) ---
            if (t < I_HIT - 0.07f)
                for (int w = 0; w < WordT.Length; w++)
                {
                    float k = t - WordT[w];
                    if (k < 0 || k > 0.45f) continue;
                    float pm = 1 + w * 0.07f;
                    bool last = w == WordT.Length - 1;
                    double ph = MathHelper.TwoPi * (55 * pm * k + 170 * pm * (1 - Math.Exp(-k * 35)) / 35);
                    float v = (float)Math.Tanh(Math.Sin(ph) * 1.6f) * (float)Math.Exp(-k * (last ? 6 : 10)) * (last ? 0.8f : 0.6f);
                    float snapL = hp * (float)Math.Exp(-k * 70) * 0.45f, snapR = (nR - nL) * 0.5f * (float)Math.Exp(-k * 70) * 0.45f;
                    l += v + snapL; r += v + snapR;
                    wl += v * 0.35f + snapL; wr += v * 0.35f + snapR;
                }

            // --- kick + hat beat after the stamp ---
            if (!songAfter) foreach (float pt in Pulses)
            {
                float k = t - pt;
                if (k >= 0 && k < 0.5f)
                {
                    double ph = MathHelper.TwoPi * (45 * k + 130 * (1 - Math.Exp(-k * 30)) / 30);
                    float v = (float)Math.Sin(ph) * (float)Math.Exp(-k * 7) * 0.85f + hp * (float)Math.Exp(-k * 200) * 0.3f;
                    l += v; r += v; wl += v * 0.15f; wr += v * 0.15f;
                }
                float k2 = t - pt - 0.225f;
                if (k2 >= 0 && k2 < 0.12f) { float hh = hp * (float)Math.Exp(-k2 * 90) * 0.2f; l += hh * 0.6f; r += hh * 1.2f; }
            }

            // --- letter thumps ---
            for (int j = 0; j < letters.Count; j++)
            {
                float k = t - letters[j];
                if (k < 0 || k > 0.18f) continue;
                float f = 70 + 110 * (float)Math.Exp(-k * 40);
                float v = (float)Math.Sin(MathHelper.TwoPi * (70 * k + 110 * (1 - (float)Math.Exp(-k * 40)) / 40)) * (float)Math.Exp(-k * 28) * 0.36f;
                v += hp * (float)Math.Exp(-k * 160) * 0.35f;
                float pan = letterPan[j] * 0.6f;
                l += v * (1 - pan); r += v * (1 + pan);
                wl += v * 0.3f; wr += v * 0.3f;
            }

            // --- MOD MENU stamp ---
            if (t >= I_STAMP)
            {
                float k = t - I_STAMP;
                stSubPh += MathHelper.TwoPi * (40 + 100 * (float)Math.Exp(-k * 14)) / SR;
                float v = (float)Math.Sin(stSubPh) * (float)Math.Exp(-k * 3.2f) * 0.75f;
                float c = nL * (float)Math.Exp(-k * 45) * 0.6f;
                float bell = ((float)Math.Sin(MathHelper.TwoPi * 880 * k) * 0.5f + (float)Math.Sin(MathHelper.TwoPi * 1320 * k) * 0.3f) * (float)Math.Exp(-k * 3) * 0.12f;
                l += v + c + bell; r += v + c + bell; wl += c + bell * 2; wr += c + bell * 2;
            }

            // --- exit whoosh, left to right ---
            if (!songAfter && t >= I_EXIT && t < I_EXIT + 0.75f)
            {
                float rr = (t - I_EXIT) / 0.75f;
                float env = (float)Math.Sin(rr * Math.PI) * 0.3f;
                float a = 0.25f - 0.2f * rr;
                lpA += (nL - lpA) * a;
                l += lpA * env * (1.2f - rr); r += lpA * env * (0.2f + rr);
                wl += lpA * env * 0.5f; wr += lpA * env * 0.5f;
            }

            L[i] = l; Rr[i] = r; wL[i] = wl; wR[i] = wr;
        }

        // reverb: feedback combs per channel (different lengths = wide stereo)
        float[] revL = Comb(wL, new[] { 1557, 1617, 1491, 1422, 1277, 1356 });
        float[] revR = Comb(wR, new[] { 1580, 1640, 1510, 1440, 1300, 1380 });

        byte[] pcm = new byte[n * 4];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)SR;
            float fade = t > len - 0.4f ? (len - t) / 0.4f : 1;
            float a = (float)Math.Tanh((L[i] + revL[i]) * 1.1f) * 0.93f * fade;
            float b = (float)Math.Tanh((Rr[i] + revR[i]) * 1.1f) * 0.93f * fade;
            short sa = (short)(MathHelper.Clamp(a, -1, 1) * 32000), sbv = (short)(MathHelper.Clamp(b, -1, 1) * 32000);
            pcm[i * 4] = (byte)(sa & 0xff); pcm[i * 4 + 1] = (byte)((sa >> 8) & 0xff);
            pcm[i * 4 + 2] = (byte)(sbv & 0xff); pcm[i * 4 + 3] = (byte)((sbv >> 8) & 0xff);
        }
#if TESTBUILD
        string sd = Environment.GetEnvironmentVariable("CM_SHOTS");
        if (sd != null) using (var bw = new BinaryWriter(File.Create(Path.Combine(sd, "intro.wav"))))
        { bw.Write(new[] { 'R','I','F','F' }); bw.Write(36 + pcm.Length); bw.Write(new[] { 'W','A','V','E','f','m','t',' ' }); bw.Write(16); bw.Write((short)1); bw.Write((short)2); bw.Write(SR); bw.Write(SR * 4); bw.Write((short)4); bw.Write((short)16); bw.Write(new[] { 'd','a','t','a' }); bw.Write(pcm.Length); bw.Write(pcm); }
#endif
        return pcm;
    }

    // the swoosh when the blinds open (song version: played on its own)
    byte[] MakeWhooshPcm()
    {
        // the gun exit: draw swish -> slide rack -> BANG (+ tail) -> glass cracks -> glass shatters
        const int SR = 44100;
        const float LEN = 6.0f;
        int n = (int)(SR * LEN);
        float[] L = new float[n], R = new float[n];
        Random rnd = new Random(9);
        Func<float> nz = () => (float)(rnd.NextDouble() * 2 - 1);
        // short noise burst through a one-pole filter
        Action<float, float, float, float, float, float> burst = (t0, dur, bright, vol, pan, decay) =>
        {
            int i0 = (int)(t0 * SR), cnt = (int)(dur * SR); float lp = 0, hp = 0;
            for (int i = 0; i < cnt && i0 + i < n; i++)
            {
                float tt = i / (float)SR, x = nz();
                lp += (x - lp) * bright; hp = x - lp;
                float v = (bright > 0.5f ? hp : lp) * vol * (float)Math.Exp(-tt * decay) * Math.Min(1, tt * 2000);
                L[i0 + i] += v * (1 - pan); R[i0 + i] += v * (1 + pan);
            }
        };
        // a metallic click: two damped high sines + noise
        Action<float, float, float> click = (t0, f, vol) =>
        {
            int i0 = (int)(t0 * SR);
            for (int i = 0; i < SR / 20 && i0 + i < n; i++)
            {
                float tt = i / (float)SR, e = (float)Math.Exp(-tt * 90);
                float v = ((float)Math.Sin(MathHelper.TwoPi * f * tt) * 0.6f + (float)Math.Sin(MathHelper.TwoPi * f * 1.47f * tt) * 0.4f + nz() * 0.5f) * e * vol;
                L[i0 + i] += v; R[i0 + i] += v;
            }
        };
        // ringing metal: a few inharmonic partials that die off (gun parts, shell casing)
        Action<float, float, float, float, float> ping = (t0, f, vol, decay, pan) =>
        {
            int i0 = (int)(t0 * SR); float[] pr = { 1f, 2.76f, 5.40f, 8.93f }, pa = { 1f, 0.55f, 0.35f, 0.2f };
            for (int i = 0; i < SR / 2 && i0 + i < n; i++)
            {
                if (i0 + i < 0) continue;
                float tt = i / (float)SR, v = 0;
                for (int k = 0; k < 4; k++) v += (float)Math.Sin(MathHelper.TwoPi * f * pr[k] * tt) * pa[k] * (float)Math.Exp(-tt * decay * (1 + k * 0.6f));
                v *= vol * Math.Min(1, tt * 4000);
                L[i0 + i] += v * (1 - pan); R[i0 + i] += v * (1 + pan);
            }
        };
        // metal sliding on metal: noise through a sweeping band-pass
        Action<float, float, float, float, float> scrape = (t0, dur, f1, f2, vol) =>
        {
            int i0 = (int)(t0 * SR), cnt = (int)(dur * SR); float lo = 0, bd = 0;
            for (int i = 0; i < cnt && i0 + i < n; i++)
            {
                float x = i / (float)cnt, fc = f1 + (f2 - f1) * x;
                float ff = 2 * (float)Math.Sin(Math.PI * fc / SR);
                lo += ff * bd; float hi = nz() - lo - 0.15f * bd; bd += ff * hi;
                float grit = 0.6f + 0.4f * (float)Math.Sin(i * 0.05f) * (float)Math.Sin(i * 0.013f);
                float v = bd * vol * grit * (float)Math.Sin(Math.PI * x);
                L[i0 + i] += v; R[i0 + i] += v * 0.9f;
            }
        };
        // a heavy low knock (parts slamming together)
        Action<float, float, float> thunk = (t0, f, vol) =>
        {
            int i0 = (int)(t0 * SR); float ph = 0;
            for (int i = 0; i < SR / 8 && i0 + i < n; i++)
            {
                float tt = i / (float)SR;
                ph += MathHelper.TwoPi * f * (1 + 1.5f * (float)Math.Exp(-tt * 60)) / SR;
                float v = (float)Math.Sin(ph) * (float)Math.Exp(-tt * 38) * vol;
                L[i0 + i] += v; R[i0 + i] += v;
            }
        };

        // ---- the draw ----
        burst(G_POP - 0.08f, 0.10f, 0.05f, 0.20f, -0.4f, 25);          // hand slaps the holster
        scrape(G_POP - 0.04f, 0.11f, 1800, 4200, 0.55f);                // gun scraping out of the holster
        burst(G_POP - 0.04f, 0.16f, 0.08f, 0.35f, -0.3f, 20);           // cloth swish
        click(G_POP + 0.02f, 2400, 0.30f);
        burst(G_POP + 0.04f, 0.22f, 0.12f, 0.25f, 0.2f, 14);            // swing
        burst(G_SWING, 0.20f, 0.10f, 0.22f, 0.3f, 12);                  // whips it round
        ping(G_SWING + 0.06f, 1650, 0.05f, 22, 0.2f);                   // parts rattle
        // ---- snaps onto the player: safety off + hammer back ----
        click(G_FACE, 1500, 0.30f); thunk(G_FACE, 140, 0.35f);
        click(G_FACE + 0.09f, 3100, 0.35f); click(G_FACE + 0.12f, 2200, 0.40f);
        // ---- the rack ----
        click(G_COCK + 0.15f, 3300, 0.25f);                                     // fingers grab the slide
        scrape(G_COCK + 0.17f, 0.05f, 2600, 1400, 0.90f);                       // slide yanked back
        click(G_COCK + 0.19f, 1900, 0.60f); thunk(G_COCK + 0.19f, 170, 0.35f);  // hits the stop
        ping(G_COCK + 0.19f, 2900, 0.10f, 18, 0);                               // spring rings
        scrape(G_COCK + 0.255f, 0.025f, 1600, 3200, 0.80f);                     // slams forward
        click(G_COCK + 0.285f, 2700, 0.70f); thunk(G_COCK + 0.285f, 120, 0.55f); // CLACK
        ping(G_COCK + 0.285f, 2150, 0.14f, 12, 0);
        // ---- trigger ----
        click(G_BANG - 0.035f, 3800, 0.30f);
        // BANG
        {
            int i0 = (int)(G_BANG * SR); float lp = 0, ph = 0;
            for (int i = 0; i < SR && i0 + i < n; i++)
            {
                float tt = i / (float)SR, x = nz();
                lp += (x - lp) * (0.6f * (float)Math.Exp(-tt * 18) + 0.03f);
                float crack = x * (float)Math.Exp(-tt * 140) * 1.4f;               // the snap
                float body = lp * (float)Math.Exp(-tt * 7) * 1.2f;                 // the blast + tail
                ph += MathHelper.TwoPi * (45 + 90 * (float)Math.Exp(-tt * 25)) / SR;
                float boom = (float)Math.Sin(ph) * (float)Math.Exp(-tt * 5) * 1.0f;  // the low thump
                float v = crack + body + boom;
                L[i0 + i] += v; R[i0 + i] += v * 0.95f;
                // echoes off the walls
                for (int e = 1; e <= 6; e++)
                {
                    int j = i0 + i + (int)(e * 0.14f * SR);
                    if (j < n) { float ev = (body + boom * 0.6f) * 0.34f * (float)Math.Pow(0.68f, e - 1); L[j] += ev * (e % 2 == 0 ? 1.2f : 0.8f); R[j] += ev * (e % 2 == 0 ? 0.8f : 1.2f); }
                }
            }
        }
        ping(G_BANG, 1300, 0.12f, 10, 0);                               // the gun rings
        // the long rumble the shot leaves behind, slowly dying away
        {
            int i0 = (int)((G_BANG + 0.02f) * SR); float lp = 0, lp2 = 0;
            for (int i = 0; i < SR * 3.4f && i0 + i < n; i++)
            {
                float tt = i / (float)SR;
                lp += (nz() - lp) * (0.02f + 0.05f * (float)Math.Exp(-tt * 1.5f));
                lp2 += (lp - lp2) * 0.05f;
                float v = lp2 * 2.4f * Smooth(tt / 0.08f) * (float)Math.Exp(-tt * 1.25f);
                L[i0 + i] += v * (1 + 0.3f * (float)Math.Sin(tt * 1.7f)); R[i0 + i] += v * (1 - 0.3f * (float)Math.Sin(tt * 1.7f));
            }
        }
        click(G_BANG + 0.05f, 2000, 0.45f); thunk(G_BANG + 0.05f, 130, 0.3f);   // slide cycles
        click(G_BANG + 0.08f, 2600, 0.40f);
        // the empty shell flying out and bouncing on the floor
        ping(G_BANG + 0.42f, 4600, 0.14f, 14, 0.5f);
        ping(G_BANG + 0.58f, 4700, 0.09f, 16, 0.55f);
        ping(G_BANG + 0.68f, 4650, 0.06f, 20, 0.6f);
        ping(G_BANG + 0.74f, 4700, 0.035f, 26, 0.6f);
        ping(G_BANG + 0.78f, 4680, 0.02f, 30, 0.6f);
        // ears ringing after the shot
        {
            int i0 = (int)((G_BANG + 0.05f) * SR);
            for (int i = 0; i < SR * 2.6f && i0 + i < n; i++)
            {
                float tt = i / (float)SR;
                float v = (float)Math.Sin(MathHelper.TwoPi * 3950 * tt) * 0.032f * Smooth(tt / 0.2f) * (float)Math.Exp(-tt * 1.5f);
                L[i0 + i] += v; R[i0 + i] += v;
            }
        }
        // the scream: a high-pitched demon shriek - a stack of detuned screeching throats, harsh FM on top,
        // a fluttering rasp, a second voice a fifth above, and a rough growl buried underneath
        {
            float sd = 0.66f; int i0 = (int)(G_SCREAM * SR), cnt = (int)(sd * SR);
            float[] ph = new float[10];
            float[] dt = { 1f, 1.013f, 0.987f, 1.027f, 0.974f };
            float[] fc = { 1100, 2600, 3700, 5200 }, fg = { 0.9f, 1f, 0.7f, 0.4f };
            float[] lo = new float[4], bd = new float[4];
            float glo = 0, gbd = 0, hp = 0, jitV = 0, held = 0; int crushN = 0;
            burst(G_SCREAM - 0.17f, 0.17f, 0.55f, 0.20f, 0, 2);     // a sharp hiss of breath in
            for (int i = 0; i < cnt && i0 + i < n; i++)
            {
                float tt = i / (float)SR;
                float env = Math.Min(1, tt / 0.02f) * (1 - Smooth((tt - sd + 0.12f) / 0.12f));
                // shoots up, wavers, then shrieks even higher at the end
                if (i % 220 == 0) jitV = nz();
                float f0 = 620 + 420 * EaseOut(tt / 0.09f) + 260 * EaseIn((tt - 0.40f) / 0.20f);
                f0 *= 1 + 0.045f * (float)Math.Sin(tt * MathHelper.TwoPi * 9) + 0.035f * jitV;
                // the throats: detuned saws
                float ch = 0;
                for (int v = 0; v < 5; v++) { ph[v] += f0 * dt[v] / SR; ch += 2 * (ph[v] % 1) - 1; }
                // a raspy flutter, like the throat tearing
                float rasp = 1 + 0.9f * (float)Math.Sin(tt * MathHelper.TwoPi * 57) * (float)Math.Sin(tt * MathHelper.TwoPi * 83 + 1);
                float x = ch * 0.28f * rasp + nz() * 0.45f * rasp;
                float v1 = 0;
                for (int k = 0; k < 4; k++)
                {
                    float ff = 2 * (float)Math.Sin(Math.PI * Math.Min(fc[k] * (0.85f + 0.25f * Smooth(tt / 0.08f)), 8000) / SR);
                    lo[k] += ff * bd[k]; float hi = x - lo[k] - 0.18f * bd[k]; bd[k] += ff * hi;
                    v1 += bd[k] * fg[k];
                }
                // the screech: harsh FM a fifth up, slightly out of tune so it beats against the rest
                ph[5] += f0 * 1.51f / SR;
                float mod = (float)Math.Sin(ph[5] * MathHelper.TwoPi * 1.41f) * (3.5f + 2f * rasp);
                float screech = (float)Math.Sin(ph[5] * MathHelper.TwoPi + mod) * 0.30f * Smooth((tt - 0.03f) / 0.06f);
                // a whistle-thin top shriek
                ph[6] += f0 * 3.0f / SR;
                float top = (float)Math.Sin(ph[6] * MathHelper.TwoPi + 1.5f * (float)Math.Sin(ph[6] * MathHelper.TwoPi * 0.5f)) * 0.12f;
                // the demon underneath: a growl two octaves down, crushed
                ph[7] += f0 * 0.25f / SR;
                float gx = Math.Sign((float)Math.Sin(ph[7] * MathHelper.TwoPi)) * rasp + nz() * 0.4f;
                float gf = 2 * (float)Math.Sin(Math.PI * 500 / SR);
                glo += gf * gbd; float ghi = gx - glo - 0.5f * gbd; gbd += gf * ghi;
                float growl = (float)Math.Tanh(glo * 3f) * 0.30f;
                float raw = (float)Math.Tanh((v1 * 1.4f + screech + top + growl) * 3.0f);
                // grit: a touch of sample-rate crush, then cut the mud so it stays piercing
                if (crushN-- <= 0) { held = raw; crushN = 2; }
                float s = raw * 0.7f + held * 0.3f;
                hp += (s - hp) * 0.06f; s -= hp * 0.7f;
                float val = s * 0.62f * env;
                L[i0 + i] += val; R[i0 + i] += val * 0.92f;
                // two quick echoes so it sounds like it fills the room
                int j = i0 + i + (int)(0.038f * SR);
                if (j < n) { L[j] += val * 0.25f; R[j] += val * 0.38f; }
                j = i0 + i + (int)(0.091f * SR);
                if (j < n) { L[j] += val * 0.20f; R[j] += val * 0.12f; }
            }
        }
        // nothing ever stops dead: ease the very end down to silence
        for (int i = 0; i < n; i++) { float fo = 1 - Smooth((i / (float)SR - (LEN - 0.8f)) / 0.8f); L[i] *= fo; R[i] *= fo; }
        byte[] pcm = new byte[n * 4];
        for (int i = 0; i < n; i++)
        {
            short sa = (short)((float)Math.Tanh(L[i] * 0.9f) * 27000), sbv = (short)((float)Math.Tanh(R[i] * 0.9f) * 27000);
            pcm[i * 4] = (byte)sa; pcm[i * 4 + 1] = (byte)(sa >> 8); pcm[i * 4 + 2] = (byte)sbv; pcm[i * 4 + 3] = (byte)(sbv >> 8);
        }
        return pcm;
    }

    static float[] Comb(float[] input, int[] delays)
    {
        int n = input.Length;
        float[] o = new float[n];
        foreach (int d in delays)
        {
            float[] buf = new float[d]; int bi = 0; float damp = 0;
            for (int i = 0; i < n; i++)
            {
                float x = buf[bi];
                damp += (x - damp) * 0.35f;
                buf[bi] = input[i] + damp * 0.82f;
                bi = (bi + 1) % d;
                o[i] += x / delays.Length;
            }
        }
        return o;
    }

#if TESTBUILD
    // test only: pretend player 1 is on a controller (xbox, then ps4 pictures) and have the game draw every
    // button prompt through flibitPort.DrawButtonAttrib - the function in the controller crash report
    void PadPromptTest(string when)
    {
        Type fp = R.T("flibitPort"), ia = fp.GetNestedType("InputAction");
        bool[] kb = (bool[])R.SG("flibitPort", "isKeyboard");
        bool[] oldKb = (bool[])kb.Clone();
        Array types = (Array)R.SG("flibitPort", "gamepadTypes");
        object oldType = types.GetValue(0);
        FieldInfo spr = R.FI(R.T("CharlieWin.SpriteTools"), "sprite"); object oldSpr = spr.GetValue(null);
        MethodInfo draw = fp.GetMethod("DrawButtonAttrib", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        try
        {
            for (int i = 0; i < kb.Length; i++) kb[i] = false;
            R.SS("flibitPort", "RenderingPlayer", 0);
            spr.SetValue(null, sb);
            foreach (int padType in new[] { 0, 1 })
            {
                types.SetValue(Enum.ToObject(types.GetType().GetElementType(), padType), 0);
                int ok = 0; List<string> bad = new List<string>();
                sb.Begin();
                foreach (object act in Enum.GetValues(ia))
                {
                    try { draw.Invoke(null, new object[] { act, new Vector2(10, 10), Color.White, 0f, Vector2.Zero, 0.1f, SpriteEffects.None, 0f }); ok++; }
                    catch (TargetInvocationException e) { bad.Add(act + " (" + e.InnerException.GetType().Name + ")"); }
                }
                sb.End();
                Launcher.Log("PADTEST " + when + ", " + (padType == 1 ? "ps4" : "xbox") + " pictures: " + ok + " prompts drew fine" + (bad.Count > 0 ? ", CRASHED on: " + string.Join(", ", bad.ToArray()) : ""));
            }
        }
        catch (Exception e) { Launcher.Log("PADTEST error: " + e); }
        finally { Array.Copy(oldKb, kb, kb.Length); types.SetValue(oldType, 0); spr.SetValue(null, oldSpr); }
    }

    // test only: save frames of the intro at set times so they can be looked at
    static float[] shotTimes;
    static float[] ShotTimes { get {
        if (shotTimes == null) { string e = Environment.GetEnvironmentVariable("CM_ST"); shotTimes = e == null ? new[] { 15.6f, 16.3f, 16.9f, 17.5f } : Array.ConvertAll(e.Split(','), v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)); }
        return shotTimes; } }
    static float TestPressAt() { string e = Environment.GetEnvironmentVariable("CM_PRESS"); return e == null ? 0 : float.Parse(e, System.Globalization.CultureInfo.InvariantCulture); }
    int shotIdx, menuF;
    void SaveShot(string file)
    {
        int w = GraphicsDevice.PresentationParameters.BackBufferWidth, h = GraphicsDevice.PresentationParameters.BackBufferHeight;
        Color[] data = new Color[w * h];
        GraphicsDevice.GetBackBufferData(data);
        for (int i = 0; i < data.Length; i++) data[i].A = 255;
        using (Texture2D tx = new Texture2D(GraphicsDevice, w, h))
        {
            tx.SetData(data);
            using (FileStream fs = File.Create(file)) tx.SaveAsPng(fs, w, h);
        }
    }
    System.Diagnostics.Stopwatch frameSw = new System.Diagnostics.Stopwatch();
    int fCount, fSlow, fAfter; double fMax, fSum; bool fLogged;
    void IntroTestShot()
    {
        if (introT >= 0)
        {
            if (frameSw.IsRunning) { double ms = frameSw.Elapsed.TotalMilliseconds; fCount++; fSum += ms; if (ms > fMax) fMax = ms; if (ms > 25) fSlow++; }
            frameSw.Restart();
        }
        else if (fLogged && ++fAfter == 180) { try { object ld = R.SG("CharlieWin.Game1", "loader"); Launcher.Log("3s after intro: loadFrame=" + R.G(ld, "loadFrame") + " music ready=" + R.SG("CharlieWin.sfx.Music", "isReady")); } catch (Exception e) { Launcher.Log("after: " + e.Message); } }
        else if (fCount > 0 && !fLogged) { fLogged = true; Launcher.Log("intro frames: " + fCount + " avg " + (fSum / fCount).ToString("0.0") + "ms max " + fMax.ToString("0.0") + "ms slow(>25ms) " + fSlow); }
        if (Environment.GetEnvironmentVariable("CM_NOSHOTS") != null) return;
        string dir = Environment.GetEnvironmentVariable("CM_SHOTS");
        if (dir != null && Environment.GetEnvironmentVariable("CM_MENU") != null && introStarted && introT < 0)
        {
            menuF++;
            if (menuF < 400) { lastMouseMove = time; }       // pretend the mouse moved (title screen cursor)
            string nm = null;
            if (menuF == 300) nm = "title_cursor_gs" + GameMenuShowing();
            if (Environment.GetEnvironmentVariable("CM_PADTEST") != null)
            {
                if (menuF == 410) PadPromptTest("before the menu opens");
                if (menuF == 420) Open();
                if (menuF == 430) PadPromptTest("menu open");
                if (menuF == 440) Close();
                if (menuF == 450) { PadPromptTest("menu closed again"); Launcher.Log("PADTEST done"); }
                return;
            }
            if (Environment.GetEnvironmentVariable("CM_FAIRTEST") != null) { if (menuF == 410) { try { FairTest(); } catch (Exception e) { Launcher.Log("FAIRTEST crashed " + e); } } return; }
            if (menuF == 420) { Open(); }
            if (menuF == 480) nm = "menu_cheats";
            string[] tp = (Environment.GetEnvironmentVariable("CM_PAGES") ?? "Settings,").Split(',');
            if (menuF == 490) { for (int i = 0; i < pages.Count; i++) if (pages[i].Title == tp[0]) SetPage(i); }
            if (menuF == 550 && tp.Length > 1 && tp[1].Length > 0) { for (int i = 0; i < pages.Count; i++) if (pages[i].Title == tp[1]) SetPage(i); }
            if (menuF == 540) nm = "menu_settings";
            if (menuF == 550) { Page sp = pages[page]; sp.ScrollTarget = rowH * 6; ClampScroll(sp); }
            if (menuF == 570 && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CM_NETROLE"))) { foreach (MenuItem it in pages[page].Items) if (it.OnlineLocked && !it.IsSlider && it.IsOn == null) { Activate(it); break; } }
            if (menuF == 600) nm = "menu_settings2";
            if (nm != null) SaveShot(Path.Combine(dir, nm + ".png"));
            return;
        }
        if (dir == null || introT < 0 || shotIdx >= ShotTimes.Length || introT < ShotTimes[shotIdx]) return;
        float at = introT;
        while (shotIdx < ShotTimes.Length && introT >= ShotTimes[shotIdx]) shotIdx++;
        int w = GraphicsDevice.PresentationParameters.BackBufferWidth, h = GraphicsDevice.PresentationParameters.BackBufferHeight;
        Color[] data = new Color[w * h];
        GraphicsDevice.GetBackBufferData(data);
        for (int i = 0; i < data.Length; i++) data[i].A = 255;
        using (Texture2D tx = new Texture2D(GraphicsDevice, w, h))
        {
            tx.SetData(data);
            using (FileStream fs = File.Create(Path.Combine(dir, "intro_" + at.ToString("0.00") + ".png"))) tx.SaveAsPng(fs, w, h);
        }
    }
#endif
}
