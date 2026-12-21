// KnobEQ - Equalizer APO 用のつまみ式イコライザ (Sub / Bass / Low-Mid / Mid / High-Mid / Treble)
// つまみを回すと Equalizer APO の config フォルダ内の knobeq.txt を書き換え、即座に反映される。
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

// exe のプロパティに出る情報。配布用 ZIP の名前（package.ps1）も AssemblyInformationalVersion から決まる
[assembly: AssemblyTitle("KnobEQ")]
[assembly: AssemblyProduct("KnobEQ")]
[assembly: AssemblyDescription("Knob-style equalizer for Equalizer APO")]
[assembly: AssemblyCopyright("© 2026 Walt-Owen")]
[assembly: AssemblyVersion("1.2.1.0")]
[assembly: AssemblyFileVersion("1.2.1.0")]
[assembly: AssemblyInformationalVersion("1.2.1")]

// 画面の言語。Windows の表示言語が日本語なら日本語、それ以外は英語
static class L
{
    public static bool Ja;

    public static void Init()
    {
        Ja = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja";
#if UI_TEST
        // 見た目確認用のビルドだけ、環境変数で言語を強制できる
        string force = Environment.GetEnvironmentVariable("KNOBEQ_LANG");
        if (force == "ja") Ja = true; else if (force == "en") Ja = false;
#endif
    }

    // 日本語と英語の文言を並べて書き、今の言語の方を返す
    public static string T(string ja, string en) { return Ja ? ja : en; }
}

// 表示スケール（125%・150% など）に合わせて、大きさ・位置・線の太さを拡大する
//   レイアウトの数値はすべて 100%（96 DPI）のときの大きさで書き、S() を通して使う
//   文字はポイントで指定しているので、Windows が表示スケールに合わせて大きくする（S() は不要）
static class Dpi
{
    public static float F = 1f; // 拡大率（150% なら 1.5）

    public static void Init()
    {
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) F = g.DpiX / 96f;
    }

    public static int S(int v) { return (int)Math.Round(v * F); }
    public static float S(float v) { return v * F; }
    public static Point S(int x, int y) { return new Point(S(x), S(y)); }
    public static Size Sz(int w, int h) { return new Size(S(w), S(h)); }
    public static Padding Pad(int l, int t, int r, int b) { return new Padding(S(l), S(t), S(r), S(b)); }
}

// メニュー（♥ボタンの応援先の選択）を、今のテーマの色で描く
class ThemeMenuColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground { get { return Theme.Panel; } }
    public override Color MenuBorder { get { return Theme.Ring; } }
    public override Color MenuItemBorder { get { return Theme.Accent; } }
    public override Color MenuItemSelected { get { return Theme.Grid; } }
    public override Color MenuItemSelectedGradientBegin { get { return Theme.Grid; } }
    public override Color MenuItemSelectedGradientEnd { get { return Theme.Grid; } }
    public override Color ImageMarginGradientBegin { get { return Theme.Panel; } }
    public override Color ImageMarginGradientMiddle { get { return Theme.Panel; } }
    public override Color ImageMarginGradientEnd { get { return Theme.Panel; } }
    public override Color SeparatorDark { get { return Theme.Grid; } }
}

// Windows のライト／ダークモードとアクセントカラーに合わせた配色
static class Theme
{
    public static bool Dark;
    public static Color Bg, Panel, Grid, Label, Value, Ring, Accent, OnAccent, WarnBg, WarnText;

    public static void Load()
    {
        Dark = ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) == 0;
#if UI_TEST
        // 見た目確認用のビルドだけ、環境変数でライト／ダークを強制できる
        string force = Environment.GetEnvironmentVariable("KNOBEQ_THEME");
        if (force == "dark") Dark = true; else if (force == "light") Dark = false;
#endif
        if (Dark)
        {
            Bg = Rgb(0x20, 0x20, 0x20); Panel = Rgb(0x2B, 0x2B, 0x2B); Grid = Rgb(0x3D, 0x3D, 0x3D);
            Label = Rgb(0xC5, 0xC5, 0xC5); Value = Rgb(0xFF, 0xFF, 0xFF); Ring = Rgb(0x9C, 0x9C, 0x9C);
            OnAccent = Rgb(0, 0, 0);
            WarnBg = Rgb(0x43, 0x35, 0x19); WarnText = Rgb(0xFF, 0xFF, 0xFF); // Windows 11 の注意バーの色
        }
        else
        {
            Bg = Rgb(0xF3, 0xF3, 0xF3); Panel = Rgb(0xFF, 0xFF, 0xFF); Grid = Rgb(0xE5, 0xE5, 0xE5);
            Label = Rgb(0x5D, 0x5D, 0x5D); Value = Rgb(0x1A, 0x1A, 0x1A); Ring = Rgb(0x86, 0x86, 0x86);
            OnAccent = Rgb(0xFF, 0xFF, 0xFF);
            WarnBg = Rgb(0xFF, 0xF4, 0xCE); WarnText = Rgb(0x1A, 0x1A, 0x1A);
        }
        // アクセントカラーは、ダークでは明るめ、ライトでは暗めの色を使う（Windows 11 と同じ使い分け）
        Color defaultAccent = Dark ? Rgb(0x4C, 0xC2, 0xFF) : Rgb(0x00, 0x5F, 0xB8);
        Accent = ReadAccent(Dark ? 1 : 4, defaultAccent);
#if UI_TEST
        // 見た目確認用のビルドだけ、Windows の既定の青に固定できる（紹介用の画面写真を撮るとき用）
        if (Environment.GetEnvironmentVariable("KNOBEQ_ACCENT") == "default") Accent = defaultAccent;
#endif
    }

    static Color Rgb(int r, int g, int b) { return Color.FromArgb(r, g, b); }

    static int ReadDword(string path, string name, int fallback)
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(path))
            {
                object v = k == null ? null : k.GetValue(name);
                if (v is int) return (int)v;
            }
        }
        catch { }
        return fallback;
    }

    // AccentPalette は RGBA が 8 色並んだ値（0: 最も明るい … 3: 基本色 … 6: 最も暗い）
    static Color ReadAccent(int index, Color fallback)
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
            {
                byte[] p = k == null ? null : k.GetValue("AccentPalette") as byte[];
                if (p != null && p.Length >= 32) return Rgb(p[index * 4], p[index * 4 + 1], p[index * 4 + 2]);
            }
        }
        catch { }
        return fallback;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    // タイトルバーもダーク／ライトに合わせる（Windows 10 20H1 以降）
    public static void ApplyTitleBar(IntPtr hwnd)
    {
        int on = Dark ? 1 : 0;
        try { DwmSetWindowAttribute(hwnd, 20, ref on, 4); } catch { }
    }
}

// 今の出力先で Equalizer APO が働ける状態かを調べる
static class AudioCheck
{
    public enum Status { Ok, NoApo, EnhancementsOff, Unknown }

    const string ApoClsid = "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}";
    // PKEY_AudioEndpoint_Disable_SysFx（1 なら「オーディオの機能強化」がオフ）
    const string DisableSysFx = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5";
    const string RenderKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\";

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(); // 使わない（並び順を合わせるためだけに宣言）
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
        int OpenPropertyStore(); // 使わない
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    // 既定の出力デバイスの ID（例: {0.0.0.00000000}.{guid}）。無ければ null
    static string DefaultRenderId()
    {
        object e = null; IMMDevice dev = null;
        try
        {
            e = new MMDeviceEnumerator();
            if (((IMMDeviceEnumerator)e).GetDefaultAudioEndpoint(0 /* eRender */, 0 /* eConsole */, out dev) != 0 || dev == null) return null;
            string id;
            return dev.GetId(out id) == 0 ? id : null;
        }
        catch { return null; }
        finally
        {
            if (dev != null) Marshal.ReleaseComObject(dev);
            if (e != null) Marshal.ReleaseComObject(e);
        }
    }

    // ---- Windows の音量（既定の出力デバイスのマスター音量）。変えるのは、音量のガイドのボタンを押したときだけ ----
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify();   // 使わない（並び順を合わせるためだけに宣言）
        int UnregisterControlChangeNotify(); // 使わない
        int GetChannelCount();               // 使わない
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        int SetMasterVolumeLevelScalar();    // 使わない
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level); // 音量の画面に出る 0〜100 を 0〜1 で
        int SetChannelVolumeLevel();         // 使わない
        int SetChannelVolumeLevelScalar();   // 使わない
        int GetChannelVolumeLevel();         // 使わない
        int GetChannelVolumeLevelScalar();   // 使わない
        int SetMute();                       // 使わない
        int GetMute();                       // 使わない
        int GetVolumeStepInfo();             // 使わない
        int VolumeStepUp();                  // 使わない
        int VolumeStepDown();                // 使わない
        int QueryHardwareSupport();          // 使わない
        [PreserveSig] int GetVolumeRange(out float minDb, out float maxDb, out float stepDb);
    }

#if UI_TEST
    // 見た目確認用のビルドだけ、KNOBEQ_VOL（0〜100）で音量を決めておける（ボタンで変えた値も覚えておく）
    static float testBelow = float.NaN;
    static bool TestVolume()
    {
        if (!float.IsNaN(testBelow)) return true;
        string force = Environment.GetEnvironmentVariable("KNOBEQ_VOL");
        if (string.IsNullOrEmpty(force)) return false;
        float p = float.Parse(force, CultureInfo.InvariantCulture);
        testBelow = p >= 100 ? 0f : (float)(-33 * Math.Log10(p / 100.0));
        return true;
    }
#endif

    // 既定の出力デバイスの音量に対して action を行う。できなければ false
    static bool WithVolume(Func<IAudioEndpointVolume, bool> action)
    {
        object e = null, o = null; IMMDevice dev = null;
        try
        {
            e = new MMDeviceEnumerator();
            if (((IMMDeviceEnumerator)e).GetDefaultAudioEndpoint(0, 0, out dev) != 0 || dev == null) return false;
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            if (dev.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out o) != 0 || o == null) return false;
            return action((IAudioEndpointVolume)o);
        }
        catch { return false; }
        finally
        {
            if (o != null) Marshal.ReleaseComObject(o);
            if (dev != null) Marshal.ReleaseComObject(dev);
            if (e != null) Marshal.ReleaseComObject(e);
        }
    }

    // 今の Windows の音量。percent は音量の画面に出る 0〜100、belowMaxDb は最大から何 dB 下げているか（0 以上）
    public static bool GetVolume(out float percent, out float belowMaxDb)
    {
#if UI_TEST
        if (TestVolume())
        {
            belowMaxDb = testBelow; percent = (float)(100 * Math.Pow(10, -testBelow / 33)); return true;
        }
#endif
        float p = 0, b = 0;
        bool ok = WithVolume(v =>
        {
            float db, scalar, mn, mx, step;
            if (v.GetMasterVolumeLevel(out db) != 0 || v.GetMasterVolumeLevelScalar(out scalar) != 0 ||
                v.GetVolumeRange(out mn, out mx, out step) != 0) return false;
            p = scalar * 100f; b = Math.Max(0f, mx - db);
            return true;
        });
        percent = p; belowMaxDb = b;
        return ok;
    }

    // 音量を「最大から belowMaxDb 下げた」大きさにする（最大より上や、最小より下にはしない）
    public static bool SetVolume(float belowMaxDb)
    {
#if UI_TEST
        if (TestVolume()) { testBelow = Math.Max(0f, belowMaxDb); return true; }
#endif
        return WithVolume(v =>
        {
            float mn, mx, step;
            if (v.GetVolumeRange(out mn, out mx, out step) != 0) return false;
            Guid ctx = Guid.Empty;
            return v.SetMasterVolumeLevel(Math.Max(mn, Math.Min(mx, mx - belowMaxDb)), ref ctx) == 0;
        });
    }

    // 音量を gainDb 上げる（マイナスなら下げる）には、音量の画面の数字をいくつにすればよいかの目安。
    // 数字と dB の対応はデバイスごとに違うので、今の数字と dB、最大（100 = 0 dB 下げ）を通る曲線で見積もる
    public static float PercentFor(float percent, float belowMaxDb, float gainDb)
    {
        double s = Math.Max(1, percent) / 100.0;
        double k = s < 0.995 && belowMaxDb > 0.1 ? -belowMaxDb / Math.Log10(s) : 33; // 数字が 10 倍になると何 dB 上がるか
        k = Math.Max(15, Math.Min(60, k));
        return (float)(100 * s * Math.Pow(10, gainDb / k));
    }

    public static Status Check(out string deviceName)
    {
        deviceName = null;
#if UI_TEST
        // 見た目確認用のビルドだけ、環境変数で注意バーの状態を強制できる
        string force = Environment.GetEnvironmentVariable("KNOBEQ_WARN");
        if (force == "off") { deviceName = "Headphones"; return Status.EnhancementsOff; }
        if (force == "noapo") { deviceName = "Speakers"; return Status.NoApo; }
        if (force == "none") return Status.Ok;
#endif
        string id = DefaultRenderId();
        if (id == null) return Status.Unknown;
        string guid = id.Substring(id.LastIndexOf('.') + 1);
        try
        {
            using (RegistryKey props = Registry.LocalMachine.OpenSubKey(RenderKey + guid + @"\Properties"))
                if (props != null)
                    deviceName = (props.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6") as string)
                              ?? (props.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2") as string);

            using (RegistryKey fx = Registry.LocalMachine.OpenSubKey(RenderKey + guid + @"\FxProperties"))
            {
                if (fx == null) return Status.NoApo;
                bool hasApo = false;
                foreach (string name in fx.GetValueNames())
                {
                    object v = fx.GetValue(name);
                    string s = v is string[] ? string.Join(",", (string[])v) : Convert.ToString(v);
                    if (s != null && s.IndexOf(ApoClsid, StringComparison.OrdinalIgnoreCase) >= 0) { hasApo = true; break; }
                }
                if (!hasApo) return Status.NoApo;
                object off = fx.GetValue(DisableSysFx);
                if (off is int && (int)off != 0) return Status.EnhancementsOff;
                return Status.Ok;
            }
        }
        catch { return Status.Unknown; }
    }
}

class Knob : Control
{
    public const float Min = -12f, Max = 12f;
    float value;
    int dragY; float dragStart; bool dragging;
    public event EventHandler ValueChanged;

    public Knob()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.SizeNS;
    }

    public float Value
    {
        get { return value; }
        set
        {
            float v = Math.Max(Min, Math.Min(Max, value));
            v = (float)Math.Round(v * 10f) / 10f;
            if (v == this.value) return;
            this.value = v;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { dragging = true; dragY = e.Y; dragStart = value; Capture = true; }
        Focus();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!dragging) return;
        float step = (ModifierKeys & Keys.Shift) != 0 ? 0.02f : 0.1f; // Shift で微調整
        Value = dragStart + (dragY - e.Y) * step;
    }
    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; Capture = false; }
    protected override void OnMouseWheel(MouseEventArgs e) { Focus(); Value = value + (e.Delta > 0 ? 0.5f : -0.5f); }
    protected override void OnDoubleClick(EventArgs e) { Value = 0f; } // ダブルクリックで 0 に戻す

    // 上下キーで 0.1 dB ずつ動かす（クリックかホイールで選んだつまみが対象）
    protected override bool IsInputKey(Keys keyData)
    {
        if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Left || keyData == Keys.Right) return true;
        return base.IsInputKey(keyData);
    }
    // 左右キー: 画面上で左右（縦レイアウトでは上下）のつまみに移る。並び順は本体が決める（-1 で前、+1 で次）
    public event Action<Knob, int> MoveRequested;
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Up) { Value = value + 0.1f; e.Handled = true; }
        else if (e.KeyCode == Keys.Down) { Value = value - 0.1f; e.Handled = true; }
        else if ((e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) && MoveRequested != null) { MoveRequested(this, e.KeyCode == Keys.Left ? -1 : 1); e.Handled = true; }
        base.OnKeyDown(e);
    }
    // 選んでいるつまみは輪を少し明るくして、キーで動くのがどれか分かるようにする
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    // チューニングガイドが示す目安の範囲 (dB)
    public bool HasHint;
    public float HintLo, HintHi;
    public void SetHint(bool on, float lo, float hi)
    {
        HasHint = on; HintLo = lo; HintHi = hi;
        Invalidate();
    }

    // 値に対応するつまみの角度（真上が 0 度、時計回り。-135〜+135 度）
    static float AngleOf(float v) { return -135f + 270f * (v - Min) / (Max - Min); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float size = Math.Min(Width, Height) - Dpi.S(6f);
        float cx = Width / 2f, cy = Height / 2f, r = size / 2f;
        using (Pen p = new Pen(Focused ? Theme.Value : Theme.Ring, Dpi.S(3f)))
            g.DrawEllipse(p, cx - r, cy - r, size, size);

        // チューニングガイドの目安: 輪の上に、目安の範囲をアクセントカラーの太い弧で描く
        if (HasHint)
        {
            float a0 = AngleOf(HintLo) - 90, a1 = AngleOf(HintHi) - 90; // DrawArc は 3 時の方向が 0 度
            float sweep = Math.Max(a1 - a0, 10f);
            if (a1 - a0 < 10f) a0 -= (10f - (a1 - a0)) / 2; // 範囲が 1 点のときも見えるよう 10 度は取る
            using (Pen hp = new Pen(Theme.Accent, Dpi.S(7f)))
            {
                hp.StartCap = hp.EndCap = LineCap.Round;
                g.DrawArc(hp, cx - r, cy - r, size, size, a0, sweep);
            }
        }

        double t = (value - Min) / (Max - Min);
        double rad = (-135 + 270 * t) * Math.PI / 180.0;
        float rr = r * 0.70f, dot = Math.Max(Dpi.S(8f), size * 0.13f);
        float x = cx + (float)Math.Sin(rad) * rr, y = cy - (float)Math.Cos(rad) * rr;
        using (Brush b = new SolidBrush(Theme.Accent))
            g.FillEllipse(b, x - dot / 2, y - dot / 2, dot, dot);
    }
}

// サウンドエンハンサーの強さ (0〜100) を決める横長のスライダー。クリック・ドラッグ・ホイールで動かす
class LevelSlider : Control
{
    int value = 50;
    bool dragging;
    public event EventHandler ValueChanged;
    static int Pad { get { return Dpi.S(9); } } // 両端のつまみが欠けないための余白

    public LevelSlider()
    {
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint |
                 ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
    }

    public int Value
    {
        get { return value; }
        set
        {
            int v = Math.Max(0, Math.Min(100, value));
            if (v == this.value) return;
            this.value = v;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    int FromX(int x) { return (int)Math.Round((x - Pad) * 100.0 / Math.Max(1, Width - 2 * Pad)); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { dragging = true; Capture = true; Value = FromX(e.X); }
        Focus();
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) Value = FromX(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; Capture = false; }
    protected override void OnMouseWheel(MouseEventArgs e) { Value = value + (e.Delta > 0 ? 5 : -5); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    // 灰色で描く（効いていないことを示す）。操作はできるので、オフのまま強さを決めておける
    bool dimmed;
    public bool Dimmed { get { return dimmed; } set { if (dimmed != value) { dimmed = value; Invalidate(); } } }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float cy = Height / 2f, x0 = Pad, x1 = Width - Pad, xv = x0 + (x1 - x0) * value / 100f;
        Color on = Enabled && !dimmed ? Theme.Accent : Theme.Ring;
        float line = Dpi.S(4f), outer = Dpi.S(8f), inner = Dpi.S(5f);
        using (Pen p = new Pen(Theme.Grid, line) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, x0, cy, x1, cy);
        if (value > 0)
            using (Pen p = new Pen(on, line) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, x0, cy, xv, cy);
        // つまみ（Windows 11 のスライダーと同じ、縁取りした丸）
        using (Brush b = new SolidBrush(Theme.Panel)) g.FillEllipse(b, xv - outer, cy - outer, outer * 2, outer * 2);
        using (Pen p = new Pen(Theme.Grid, Dpi.S(1f))) g.DrawEllipse(p, xv - outer, cy - outer, outer * 2, outer * 2);
        using (Brush b = new SolidBrush(on)) g.FillEllipse(b, xv - inner, cy - inner, inner * 2, inner * 2);
    }
}

// サウンドエンハンサー: 強さ 1 つで、低音と高音を少し持ち上げ、こもりやすい帯域を少し下げ、左右の広がりを足す。
// Apple Music の「サウンドエンハンサー」と同じ考え方の効果を、Equalizer APO のフィルターで作る（仕組みは独自）
static class Enhancer
{
    // 強さ 100 のときの量。強さに比例して効かせる
    public static readonly Band[] Bands = {
        new Band("EnhLow",  "LS", 90,   0.7f, false), // 低音の厚み
        new Band("EnhMud",  "PK", 350,  0.8f, false), // こもりを少し取る
        new Band("EnhHigh", "HS", 9000, 0.7f, false), // 高音の明るさ・空気感
    };
    // 趣の違う 4 種類。どれも EQ と左右の広がりだけで作る（つまみで作れない効果は足さない）
    //   バランス: 全体を少しずつ豊かに  あたたか: 厚みのある、やわらかい音（暖色系）
    //   クリア: すっきり、くっきり（寒色系）  ライブ: 広がりと臨場感を強めに
    public static string[] StyleNames { get { return new[] { L.T("バランス", "Balanced"), L.T("あたたか", "Warm"), L.T("クリア", "Clear"), L.T("ライブ", "Live") }; } }
    public static readonly string[] StyleIds = { "Balanced", "Warm", "Clear", "Live" }; // グラフの表示用（言語によらない）
    static readonly float[][] MaxGain = {
        new[] { 4.5f, -1.0f, 3.5f },
        new[] { 5.5f,  0.0f, 1.5f },
        new[] { 2.5f, -2.0f, 4.5f },
        new[] { 4.0f, -1.0f, 3.0f },
    };
    static readonly float[] MaxWidth = { 0.3f, 0.2f, 0.3f, 0.45f }; // 左右の差を足す割合（強さ 100 のとき）
    public static int Style; // 今の種類（StyleNames の番号）

    public static float Gain(Band b, int level)
    {
        for (int i = 0; i < Bands.Length; i++) if (Bands[i] == b) return (float)Math.Round(MaxGain[Style][i] * level / 100f * 10f) / 10f;
        return 0f;
    }

    public static float Width(int level) { return MaxWidth[Style] * level / 100f; }

    // 左右の差を強める（L = (1+w)L - wR）。真ん中の音（ボーカルなど）は変わらない
    public static string CopyLine(int level)
    {
        string a = (1 + Width(level)).ToString("0.###", CultureInfo.InvariantCulture);
        string w = Width(level).ToString("0.###", CultureInfo.InvariantCulture);
        return "Copy: L=" + a + "*L+-" + w + "*R R=" + a + "*R+-" + w + "*L";
    }
}

// チューニングガイドの 1 項目（「曇りを取りたい」など）
class Recipe
{
    public string Title, Why, Tip6, Tip3;
    public Adj[] Six, Three; // 6 ノブ / 3 ノブモードでの目安
    public Adj[] For(bool three) { return three ? Three : Six; }
    public string TipFor(bool three) { return three ? Tip3 : Tip6; }
}

// 1 つのつまみの目安（dB の範囲。当てはめるときは真ん中の値を使う）
class Adj
{
    public string Band; public float Lo, Hi;
    public Adj(string band, float lo, float hi) { Band = band; Lo = lo; Hi = hi; }
    public float Mid { get { return (Lo + Hi) / 2; } }
}

static class Recipes
{
    static Adj A(string band, float lo, float hi) { return new Adj(band, lo, hi); }
    static Adj A(string band, float v) { return new Adj(band, v, v); }

    static string T(string ja, string en) { return L.T(ja, en); }

    // 言語（L.Ja）が決まってから作るよう、最初に使われたときに作る
    static Recipe[] all;
    public static Recipe[] All { get { return all ?? (all = Build()); } }

    static Recipe[] Build()
    {
        return new Recipe[] {
        new Recipe {
            Title = T("曇りを取りたい", "Remove muddiness"),
            Why = T("こもって聞こえる原因の多くは 200〜500 Hz の出すぎです。ここを少し削ると、ベールが 1 枚はがれたように聞こえます。",
                    "Muddiness usually comes from too much energy around 200–500 Hz. Trimming it a little feels like lifting a veil off the sound."),
            Six = new[] { A("Low-Mid", -4, -2), A("High-Mid", 1) },
            Three = new[] { A("Bass", -1), A("Treble", 2) },
            Tip6 = T("まず Low-Mid だけを −2 から。削りすぎると今度は痩せた音になるので、こもりが消えたところで止めます。",
                     "Start by lowering only Low-Mid to −2. Cutting too much makes the sound thin, so stop as soon as the muddiness clears."),
            Tip3 = T("Treble を少しずつ上げ、こもりが消えたところで止めます。Bass を下げすぎると痩せた音になります。",
                     "Raise Treble a little at a time and stop when the muddiness clears. Lowering Bass too far makes the sound thin.") },
        new Recipe {
            Title = T("華やかにしたい", "Add sparkle"),
            Why = T("キラキラ感は 5 kHz より上にあります。ここを持ち上げると、シンバルや弦の響きが明るくなります。",
                    "Sparkle lives above 5 kHz. Lifting it brightens cymbals and the shimmer of strings."),
            Six = new[] { A("Treble", 2, 4), A("High-Mid", 1) },
            Three = new[] { A("Treble", 3), A("Mid", 1) },
            Tip6 = T("上げすぎると「サ行」が耳に刺さります。歌ものを聴きながら、刺さる手前で止めます。",
                     "Too much makes \"s\" sounds sting. Listen to vocals and stop just before they get harsh."),
            Tip3 = T("上げすぎると「サ行」が耳に刺さります。歌ものを聴きながら、刺さる手前で止めます。",
                     "Too much makes \"s\" sounds sting. Listen to vocals and stop just before they get harsh.") },
        new Recipe {
            Title = T("空気感を感じたい", "Feel more air and space"),
            Why = T("音の消え際やホールの響きは、10 kHz 以上のとても小さな成分です。高域をなだらかに持ち上げ、そのすぐ下を少し控えると、刺さらずに広がりが出ます。",
                    "The fade of each note and the sound of the room are tiny details above 10 kHz. Gently lifting the top end while easing off just below it adds space without harshness."),
            Six = new[] { A("Treble", 2, 3), A("High-Mid", -1) },
            Three = new[] { A("Treble", 3), A("Mid", -1) },
            Tip6 = T("静かな曲やライブ録音で試すと分かりやすいです。耳が疲れたら Treble を 1 戻します。",
                     "Quiet tracks and live recordings make it easiest to hear. If your ears get tired, bring Treble down by 1."),
            Tip3 = T("静かな曲やライブ録音で試すと分かりやすいです。耳が疲れたら Treble を 1 戻します。",
                     "Quiet tracks and live recordings make it easiest to hear. If your ears get tired, bring Treble down by 1.") },
        new Recipe {
            Title = T("重低音の振動を感じたい", "Feel the deep bass rumble"),
            Why = T("体に響く「ズン」は 30〜60 Hz です。Sub を上げ、こもりの原因になる少し上の帯域は控えめにします。",
                    "The rumble you feel in your body is around 30–60 Hz. Raise Sub and keep the range just above it modest, since that's where muddiness starts."),
            Six = new[] { A("Sub", 4, 6), A("Bass", 1, 2), A("Low-Mid", -1) },
            Three = new[] { A("Bass", 4, 6) },
            Tip6 = T("ヘッドホンによっては 40 Hz がほとんど出ません。上げても変わらなければ、それ以上は上げないでください（音割れ防止のため全体の音量が下がるだけです）。",
                     "Some headphones barely reproduce 40 Hz. If raising it changes nothing, don't push further (it only lowers the overall volume to prevent clipping)."),
            Tip3 = T("3 ノブの Bass はなだらかに効くので、最も低い帯域は 6 ノブの Sub ほど持ち上がりません。もっと欲しいときは 6 ノブモードを試してください。",
                     "In 3-knob mode Bass works gently, so the very lowest range won't rise as much as with Sub in 6-knob mode. Try 6-knob mode if you want more.") },
        new Recipe {
            Title = T("ボーカルを前に出したい", "Bring vocals forward"),
            Why = T("声の聞き取りやすさは 1〜4 kHz で決まります。ここを少し上げ、声を覆う低い中域を控えます。",
                    "Vocal clarity is decided around 1–4 kHz. Lift it a little and ease off the lower mids that cover the voice."),
            Six = new[] { A("High-Mid", 2), A("Mid", 1), A("Low-Mid", -1) },
            Three = new[] { A("Mid", 2) },
            Tip6 = T("上げるのは +2 まで。それ以上は耳障りになりやすいです。", "Stay within +2. Beyond that it easily becomes harsh."),
            Tip3 = T("上げるのは +2 まで。それ以上は耳障りになりやすいです。", "Stay within +2. Beyond that it easily becomes harsh.") },
        new Recipe {
            Title = T("刺さる音をやわらげたい", "Tame harsh sounds"),
            Why = T("耳に刺さる・シャリシャリするのは、3〜8 kHz の出すぎです。ここを少し削ります。",
                    "Sounds that sting or sizzle come from too much energy around 3–8 kHz. Trim it a little."),
            Six = new[] { A("High-Mid", -3, -2), A("Treble", -2, -1) },
            Three = new[] { A("Treble", -2), A("Mid", -1) },
            Tip6 = T("削りすぎるとこもった音になります。長時間聴いて疲れないところが目安です。",
                     "Cutting too much makes the sound dull. Aim for a setting you can listen to for hours without fatigue."),
            Tip3 = T("削りすぎるとこもった音になります。長時間聴いて疲れないところが目安です。",
                     "Cutting too much makes the sound dull. Aim for a setting you can listen to for hours without fatigue.") },
        new Recipe {
            Title = T("音に厚みがほしい", "Add body and warmth"),
            Why = T("音の太さや温かみは 100〜400 Hz にあります。ここを少し足すと、痩せた音に厚みが出ます。",
                    "Body and warmth live around 100–400 Hz. Adding a little gives thin-sounding music more weight."),
            Six = new[] { A("Low-Mid", 2), A("Bass", 1) },
            Three = new[] { A("Bass", 2), A("Mid", 1) },
            Tip6 = T("足しすぎると「曇り」になります。曇りを感じたら Low-Mid を戻します。",
                     "Too much turns into muddiness. If it gets muddy, bring Low-Mid back down."),
            Tip3 = T("足しすぎると「曇り」になります。曇りを感じたら Bass を戻します。",
                     "Too much turns into muddiness. If it gets muddy, bring Bass back down.") },
        // 暖色系・寒色系: ポータブルオーディオでよく使う言い方。低い側と高い側のバランスを、シーソーのように傾ける
        new Recipe {
            Title = T("暖色系の音にしたい", "Warmer tone"),
            Why = T("暖色系は、中低域がふくよかで高域が穏やかな、やわらかく温かい音です。低い側を少し足し、高い側を少し控えて、バランスを低い方へ傾けます。",
                    "A warm tone has full lower mids and relaxed highs: soft and cozy. Add a little on the low side and ease off the top, tilting the balance downward."),
            Six = new[] { A("Low-Mid", 1, 2), A("Bass", 1), A("High-Mid", -1), A("Treble", -2, -1) },
            Three = new[] { A("Bass", 2), A("Treble", -2) },
            Tip6 = T("高域を下げすぎると、こもった音になります。シンバルの響きが残るところで止めます。",
                     "Lowering the highs too much makes it dull. Stop while cymbals still ring clearly."),
            Tip3 = T("高域を下げすぎると、こもった音になります。シンバルの響きが残るところで止めます。",
                     "Lowering the highs too much makes it dull. Stop while cymbals still ring clearly.") },
        new Recipe {
            Title = T("寒色系の音にしたい", "Cooler tone"),
            Why = T("寒色系は、中低域がすっきりして高域がくっきりした、透明感のあるクールな音です。低い中域を少し控え、高い側を少し足して、バランスを高い方へ傾けます。",
                    "A cool tone has lean lower mids and crisp highs: clear and transparent. Ease off the lower mids and add a little on top, tilting the balance upward."),
            Six = new[] { A("Low-Mid", -2, -1), A("High-Mid", 1), A("Treble", 1, 2) },
            Three = new[] { A("Bass", -1), A("Treble", 2) },
            Tip6 = T("高域を上げすぎると「サ行」が刺さり、低い中域を削りすぎると痩せた音になります。少しずつ試します。",
                     "Too much treble makes \"s\" sounds sting, and cutting the lower mids too far makes it thin. Go a little at a time."),
            Tip3 = T("高域を上げすぎると「サ行」が刺さり、Bass を下げすぎると痩せた音になります。少しずつ試します。",
                     "Too much treble makes \"s\" sounds sting, and lowering Bass too far makes it thin. Go a little at a time.") },
        new Recipe {
            Title = T("小さい音量でも迫力がほしい", "Full sound at low volume"),
            Why = T("人の耳は、音量が小さいと低音と高音を感じにくくなります。両端を少し足すと、小音量でもバランスよく聞こえます。",
                    "At low volume our ears are less sensitive to bass and treble. Adding a little at both ends keeps the balance when you listen quietly."),
            // 6 ノブの Bass は 100 Hz の山なので、いちばん低い帯域は Sub で足す
            Six = new[] { A("Sub", 2), A("Bass", 2), A("Treble", 2) },
            Three = new[] { A("Bass", 3), A("Treble", 2) },
            Tip6 = T("大きな音量に戻したら、つまみも戻すのがおすすめです。", "When you turn the volume back up, it's best to bring the knobs back too."),
            Tip3 = T("大きな音量に戻したら、つまみも戻すのがおすすめです。", "When you turn the volume back up, it's best to bring the knobs back too.") },
        };
    }
}

// 1 つのつまみが担当するフィルター
class Band
{
    public string Name, Filter; // Filter は Equalizer APO の書式 ("LS", "PK", "HS")。6 ノブモードの形
    public int Freq; public float Q;
    public bool InThree;  // 3 ノブモードでも表示するか
    public float ThreeQ;  // 3 ノブモードで使う Q（0 なら Q と同じ）
    public string ThreeFilter; // 3 ノブモードで使うフィルターの形（null なら Filter と同じ）
    public float ActiveQ; // 今のモードで使う Q。シェルフで 0 なら Equalizer APO の標準の傾き
    public string ActiveFilter; // 今のモードで使うフィルターの形
    public float Value6, Value3; // モードごとに覚えておく値 (dB)。つまみには今のモードの値を表示する
    public Knob Knob; public Label NameLabel, ValueLabel, EffectLabel;
    // 画面に出す名前（例: "Low-Mid  300"、"Treble  8k"）
    public string DisplayName { get { return Name + "  " + (Freq >= 1000 ? (Freq / 1000) + "k" : Freq.ToString()); } }
    public Band(string name, string filter, int freq, float q, bool inThree, float threeQ = 0f, string threeFilter = null)
    {
        Name = name; Filter = filter; Freq = freq; Q = q; InThree = inThree; ThreeQ = threeQ; ThreeFilter = threeFilter;
        ActiveQ = q; ActiveFilter = filter;
    }
}

// 全バンドを合わせた周波数特性（どれだけ持ち上げ／下げているか）を描くグラフ
class ResponseGraph : Control
{
    const double Fs = 48000;            // 計算に使うサンプリング周波数
    const double FMin = 20, FMax = 20000;
    public Band[] Bands;
    public Func<Band, bool> IsActive;
    public bool On = true;
    public Func<float> Preamp; // 自動で下げている全体の音量 (dB)。右上に表示する
    // チューニングガイドの目安。つまみごとの目安の値を返す（目安が無いつまみは今の値のまま）。null なら描かない
    public Func<Band, float> HintValue;
    // つまみ以外に重ねるフィルター（サウンドエンハンサー）と、その量。Extra が null なら重ねない
    public Band[] Extra;
    public Func<Band, float> ExtraGain;
    public string Badge; // 左上に出す短い表示（「Enhancer 50」など）。null なら出さない

    public ResponseGraph()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    // RBJ Audio EQ Cookbook の式で 1 つのフィルターのゲイン (dB) を求める
    static double BandDb(Band b, double gainDb, double f)
    {
        if (gainDb == 0) return 0;
        double A = Math.Pow(10, gainDb / 40), w0 = 2 * Math.PI * b.Freq / Fs;
        double c = Math.Cos(w0), s = Math.Sin(w0);
        double b0, b1, b2, a0, a1, a2;
        if (b.ActiveFilter == "PK")
        {
            double al = s / (2 * b.ActiveQ);
            b0 = 1 + al * A; b1 = -2 * c; b2 = 1 - al * A;
            a0 = 1 + al / A; a1 = -2 * c; a2 = 1 - al / A;
        }
        else
        {
            // Q の指定が無い LS / HS は Q 0.707 相当の傾きとして描く
            double q = b.ActiveQ > 0 ? b.ActiveQ : Math.Sqrt(0.5);
            double al = s / (2 * q), sq = 2 * Math.Sqrt(A) * al;
            if (b.ActiveFilter == "LS")
            {
                b0 = A * ((A + 1) - (A - 1) * c + sq); b1 = 2 * A * ((A - 1) - (A + 1) * c); b2 = A * ((A + 1) - (A - 1) * c - sq);
                a0 = (A + 1) + (A - 1) * c + sq;       a1 = -2 * ((A - 1) + (A + 1) * c);    a2 = (A + 1) + (A - 1) * c - sq;
            }
            else
            {
                b0 = A * ((A + 1) + (A - 1) * c + sq); b1 = -2 * A * ((A - 1) + (A + 1) * c); b2 = A * ((A + 1) + (A - 1) * c - sq);
                a0 = (A + 1) - (A - 1) * c + sq;       a1 = 2 * ((A - 1) - (A + 1) * c);      a2 = (A + 1) - (A - 1) * c - sq;
            }
        }
        // H(e^jw) の大きさ
        double w = 2 * Math.PI * f / Fs, c1 = Math.Cos(w), s1 = Math.Sin(w), c2 = Math.Cos(2 * w), s2 = Math.Sin(2 * w);
        double nr = b0 + b1 * c1 + b2 * c2, ni = -(b1 * s1 + b2 * s2);
        double dr = a0 + a1 * c1 + a2 * c2, di = -(a1 * s1 + a2 * s2);
        return 10 * Math.Log10((nr * nr + ni * ni) / (dr * dr + di * di));
    }

    // 効いているつまみをすべて合わせたゲイン (dB)
    double SumDb(double f) { return SumDb(f, null); }

    // value が null なら今のつまみの値、あれば value が返す値で合計する
    double SumDb(double f, Func<Band, float> value)
    {
        if (Bands == null) return 0;
        double sum = 0;
        foreach (Band b in Bands)
            if (b.Knob != null && (IsActive == null || IsActive(b)))
                sum += BandDb(b, value != null ? value(b) : b.Knob.Value, f);
        if (Extra != null && ExtraGain != null)
            foreach (Band b in Extra) sum += BandDb(b, ExtraGain(b), f);
        return sum;
    }

    double TotalDb(double f) { return On ? SumDb(f) : 0; }

    // 20 Hz〜20 kHz で、つまみを合わせて最も持ち上がっている量 (dB)。持ち上げていなければ 0
    // つまみ同士の効きが重なった部分も含めて調べる（各つまみの中心周波数は必ず調べる）
    public double PeakBoostDb()
    {
        double peak = 0;
        const int N = 400;
        for (int i = 0; i <= N; i++) peak = Math.Max(peak, SumDb(FMin * Math.Pow(FMax / FMin, i / (double)N)));
        if (Bands != null) foreach (Band b in Bands) peak = Math.Max(peak, SumDb(b.Freq));
        if (Extra != null) foreach (Band b in Extra) peak = Math.Max(peak, SumDb(b.Freq));
        return peak;
    }

    // 補正カーブのエネルギーの平均 (dB)。20 Hz〜20 kHz を対数で均等に取る（どのオクターブも同じ重み）
    public double MeanDb()
    {
        const int N = 200;
        double sum = 0;
        for (int i = 0; i <= N; i++) sum += Math.Pow(10, SumDb(FMin * Math.Pow(FMax / FMin, i / (double)N)) / 10);
        return 10 * Math.Log10(sum / (N + 1));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Theme.Panel);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int padL = Dpi.S(24), padR = Dpi.S(6), padT = Dpi.S(6), padB = Dpi.S(16);
        RectangleF area = new RectangleF(padL, padT, Width - padL - padR, Height - padT - padB);

        // 周波数ごとのゲインを計算し、縦軸の範囲を決める（±12 dB を基本に、超えたら 6 dB 刻みで広げる）
        int n = (int)area.Width + 1;
        double[] db = new double[n];
        double[] hint = HintValue != null ? new double[n] : null; // ガイドの目安どおりに回したときのカーブ
        double peak = 0;
        for (int i = 0; i < n; i++)
        {
            double f = FMin * Math.Pow(FMax / FMin, i / (double)(n - 1));
            db[i] = TotalDb(f);
            peak = Math.Max(peak, Math.Abs(db[i]));
            if (hint != null) { hint[i] = SumDb(f, HintValue); peak = Math.Max(peak, Math.Abs(hint[i])); }
        }
        double range = Math.Max(12, Math.Ceiling(peak / 6) * 6);

        Func<double, float> X = f => area.Left + (float)(Math.Log(f / FMin) / Math.Log(FMax / FMin)) * area.Width;
        Func<double, float> Y = d => area.Top + (float)((range - d) / (2 * range)) * area.Height;

        using (Font font = new Font("Segoe UI", 7f))
        using (Brush tb = new SolidBrush(Theme.Label))
        using (Pen gp = new Pen(Theme.Grid, 1f))
        {
            StringFormat center = new StringFormat { Alignment = StringAlignment.Center };
            StringFormat right = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
            foreach (double f in new double[] { 100, 1000, 10000 })
            {
                float x = X(f);
                g.DrawLine(gp, x, area.Top, x, area.Bottom);
                g.DrawString(f >= 1000 ? (f / 1000) + "k" : f.ToString(), font, tb, x, area.Bottom + 1, center);
            }
            for (double d = -range; d <= range; d += range / 2)
            {
                float y = Y(d);
                using (Pen p = new Pen(d == 0 ? Theme.Ring : Theme.Grid, 1f)) g.DrawLine(p, area.Left, y, area.Right, y);
                string label = d > 0 ? "+" + d : d.ToString();
                g.DrawString(label, font, tb, padL - Dpi.S(2), y, right);
            }
        }

        // 補正カーブ（0 dB との間を薄く塗る）
        PointF[] pts = new PointF[n];
        for (int i = 0; i < n; i++) pts[i] = new PointF(area.Left + i, Y(db[i]));
        using (GraphicsPath fill = new GraphicsPath())
        {
            fill.AddLine(area.Left, Y(0), area.Left, pts[0].Y);
            fill.AddLines(pts);
            fill.AddLine(area.Right, pts[n - 1].Y, area.Right, Y(0));
            fill.CloseFigure();
            using (Brush fb = new SolidBrush(Color.FromArgb(On ? 50 : 20, Theme.Accent))) g.FillPath(fb, fill);
        }
        using (Pen cp = new Pen(On ? Theme.Accent : Theme.Ring, Dpi.S(2f))) g.DrawLines(cp, pts);

        // ガイドの目安どおりに回したときのカーブを点線で重ねる
        if (hint != null)
        {
            PointF[] hp = new PointF[n];
            for (int i = 0; i < n; i++) hp[i] = new PointF(area.Left + i, Y(hint[i]));
            using (Pen p = new Pen(Theme.Value, Dpi.S(1.5f)))
            {
                p.DashPattern = new float[] { 4, 3 };
                g.DrawLines(p, hp);
            }
        }

        // 自動で下げている全体の音量（プリアンプ）を右上に表示する。カーブと重なっても読めるよう下地を敷く
        if (On && Preamp != null)
            using (Font f = new Font("Segoe UI", 7.5f))
            using (Brush tb = new SolidBrush(Theme.Value))
            using (Brush bg = new SolidBrush(Color.FromArgb(200, Theme.Panel)))
            {
                string text = "Preamp " + Preamp().ToString("0.0", CultureInfo.InvariantCulture) + " dB";
                SizeF sz = g.MeasureString(text, f);
                RectangleF box = new RectangleF(area.Right - sz.Width - Dpi.S(2), area.Top + Dpi.S(1), sz.Width + 2, sz.Height);
                g.FillRectangle(bg, box);
                g.DrawString(text, f, tb, box.Left + 1, box.Top);
            }

        // サウンドエンハンサーが効いていることを左上に出す（左右の広がりはカーブに表れないので）
        if (On && Badge != null)
            using (Font f = new Font("Segoe UI", 7.5f, FontStyle.Bold))
            using (Brush tb = new SolidBrush(Theme.Accent))
            using (Brush bg = new SolidBrush(Color.FromArgb(200, Theme.Panel)))
            {
                SizeF sz = g.MeasureString(Badge, f);
                RectangleF box = new RectangleF(area.Left + Dpi.S(3), area.Top + Dpi.S(1), sz.Width + 2, sz.Height);
                g.FillRectangle(bg, box);
                g.DrawString(Badge, f, tb, box.Left + 1, box.Top);
            }

        if (!On)
            using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (Brush b = new SolidBrush(Theme.Label))
                g.DrawString("EQ OFF", f, b, area.Left + area.Width / 2, area.Top + Dpi.S(4), new StringFormat { Alignment = StringAlignment.Center });
    }
}

// チューニングガイド: 目的を選ぶと、動かすつまみと目安を本体の画面に示す（本体の横に開く）
class GuideForm : Form
{
    // 大きさは表示スケールに合わせて拡大する（数値は 100% のとき）
    static int S(int v) { return Dpi.S(v); }
    static int ListW { get { return S(190); } }
    static int RightX { get { return S(12) + ListW + S(12); } }
    static int RightW { get { return S(320); } }
    static int ItemH { get { return S(30); } }
    readonly MainForm main;
    ListBox list;
    Label title, why, section, adjust, caption, tip;
    ResponseGraph mini;
    Button apply, undo, ab;

    public GuideForm(MainForm main)
    {
        this.main = main;
        Text = L.T("チューニングガイド", "Tuning Guide");
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        ShowIcon = false;
        StartPosition = FormStartPosition.Manual;
        Font = new Font("Segoe UI", 9f);

        Label head = NewLabel(S(12), S(12), ListW, 10f, FontStyle.Bold);
        head.Text = L.T("どうしたい？", "What do you want?");
        head.Name = "head";

        list = new ListBox();
        list.Bounds = new Rectangle(S(12), S(40), ListW, Recipes.All.Length * ItemH + S(4)); // 全部の目的がスクロールなしで見える高さ
        list.BorderStyle = BorderStyle.None;
        list.DrawMode = DrawMode.OwnerDrawFixed;
        list.ItemHeight = ItemH;
        list.IntegralHeight = false;
        foreach (Recipe r in Recipes.All) list.Items.Add(r);
        list.DrawItem += DrawListItem;
        list.SelectedIndexChanged += delegate { ShowRecipe(); };
        Controls.Add(list);

        title = NewLabel(RightX, S(12), RightW, 12f, FontStyle.Bold);
        why = NewLabel(RightX, 0, RightW, 9f, FontStyle.Regular);
        section = NewLabel(RightX, 0, RightW, 8.5f, FontStyle.Regular);
        adjust = NewLabel(RightX, 0, RightW, 10f, FontStyle.Bold);

        mini = new ResponseGraph();
        mini.Bands = main.Bands;
        mini.IsActive = main.IsActive;
        mini.HintValue = main.HintValue;
        mini.Size = new Size(RightW, S(110));
        Controls.Add(mini);
        caption = NewLabel(RightX, 0, RightW, 8f, FontStyle.Regular);
        caption.Text = L.T("実線: 今のカーブ　点線: 目安どおりに回したときのカーブ", "Solid: current curve   Dashed: with the suggested settings");
        tip = NewLabel(RightX, 0, RightW, 9f, FontStyle.Regular);

        apply = NewButton(L.T("目安を当てはめる", "Apply suggestion"), 128);
        undo = NewButton(L.T("元に戻す", "Undo"), 84);
        ab = NewButton(L.T("聴き比べ", "A/B compare"), 96);
        ToolTip tips = new ToolTip();
        tips.SetToolTip(apply, L.T("目安の真ん中の値に、つまみをまとめて動かします", "Moves the knobs to the middle of the suggested range"));
        tips.SetToolTip(undo, L.T("「目安を当てはめる」を押す前の値に戻します", "Restores the values from before you applied the suggestion"));
        tips.SetToolTip(ab, L.T("EQ の ON / OFF を切り替えて、補正のありなしを聴き比べます", "Turns the EQ on or off so you can compare with and without it"));
        apply.Click += delegate { Recipe r = Selected; if (r != null) main.ApplyRecipe(r); UpdateButtons(); };
        undo.Click += delegate { main.UndoRecipe(); UpdateButtons(); };
        ab.Click += delegate { main.ToggleEq(); };

        list.SelectedIndex = 0;
        ApplyTheme();
    }

    Recipe Selected { get { return list.SelectedItem as Recipe; } }

    Label NewLabel(int x, int y, int w, float size, FontStyle style)
    {
        Label l = new Label();
        l.Location = new Point(x, y);
        l.Width = w;
        l.Font = new Font("Segoe UI", size, style);
        l.BackColor = Color.Transparent;
        Controls.Add(l);
        return l;
    }

    Button NewButton(string text, int w)
    {
        Button b = new Button();
        b.Text = text;
        b.FlatStyle = FlatStyle.Flat;
        b.Size = new Size(S(w), S(30));
        Controls.Add(b);
        return b;
    }

    // ラベルの高さを文章に合わせて決め、次に置く位置を返す
    int Place(Label l, int y, int gapAfter)
    {
        l.Top = y;
        l.Height = TextRenderer.MeasureText(l.Text, l.Font, new Size(l.Width, 0), TextFormatFlags.WordBreak).Height + S(2);
        return l.Bottom + gapAfter;
    }

    static string Db(float v)
    {
        string s = v.ToString("0.#", CultureInfo.InvariantCulture);
        return v > 0 ? "+" + s : v < 0 ? "−" + s.Substring(1) : s;
    }

    // 選んだ目的の説明を、今のモード（3 / 6 ノブ）に合わせて表示し、本体のつまみとグラフに目安を示す
    public void ShowRecipe()
    {
        Recipe r = Selected;
        if (r == null) return;
        bool three = main.ThreeMode;
        title.Text = r.Title;
        why.Text = r.Why;
        section.Text = L.T("動かすつまみ（" + (three ? "3" : "6") + " ノブ）", "Knobs to turn (" + (three ? "3" : "6") + "-knob mode)");
        StringBuilder sb = new StringBuilder();
        foreach (Adj a in r.For(three))
        {
            Band b = main.FindBand(a.Band);
            // 「−2 〜 −4」のように、小さく動かす側から書く
            string to = L.T(" 〜 ", " to ");
            string range = a.Lo == a.Hi ? Db(a.Lo) : a.Hi <= 0 ? Db(a.Hi) + to + Db(a.Lo) : Db(a.Lo) + to + Db(a.Hi);
            sb.AppendLine(b.DisplayName + "　" + range + " dB");
        }
        adjust.Text = sb.ToString().TrimEnd();
        tip.Text = L.T("コツ: ", "Tip: ") + r.TipFor(three);

        SuspendLayout();
        int y = Place(title, S(12), S(6));
        y = Place(why, y, S(10));
        y = Place(section, y, S(2));
        y = Place(adjust, y, S(10));
        mini.Location = new Point(RightX, y);
        y = Place(caption, mini.Bottom + S(3), S(10));
        y = Place(tip, y, S(14));
        apply.Location = new Point(RightX, y);
        undo.Location = new Point(apply.Right + S(6), y);
        ab.Location = new Point(undo.Right + S(6), y);
        ClientSize = new Size(RightX + RightW + S(12), Math.Max(ab.Bottom, list.Bottom) + S(14));
        ResumeLayout();

        main.ShowHint(r);
        mini.Invalidate();
        UpdateButtons();
        FollowMain();
    }

    public void UpdateButtons() { undo.Enabled = main.CanUndoRecipe; mini.Invalidate(); }

    // 本体の右隣に置く。右に入りきらなければ左隣に置く
    public void FollowMain()
    {
        Rectangle area = Screen.FromControl(main).WorkingArea;
        int x = main.Right + S(6);
        if (x + Width > area.Right) x = Math.Max(area.Left, main.Left - S(6) - Width);
        int y = Math.Max(area.Top, Math.Min(main.Top, area.Bottom - Height));
        Location = new Point(x, y);
    }

    void DrawListItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        bool sel = (e.State & DrawItemState.Selected) != 0;
        using (Brush bg = new SolidBrush(sel ? Theme.Panel : Theme.Bg)) e.Graphics.FillRectangle(bg, e.Bounds);
        if (sel) using (Brush bar = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(bar, e.Bounds.Left, e.Bounds.Top + S(4), S(3), e.Bounds.Height - S(8));
        TextRenderer.DrawText(e.Graphics, ((Recipe)list.Items[e.Index]).Title, list.Font,
            new Rectangle(e.Bounds.Left + S(10), e.Bounds.Top, e.Bounds.Width - S(10), e.Bounds.Height),
            sel ? Theme.Value : Theme.Label, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }

    public void ApplyTheme()
    {
        BackColor = Theme.Bg;
        list.BackColor = Theme.Bg;
        foreach (Control c in Controls)
        {
            Label l = c as Label;
            if (l != null) l.ForeColor = Theme.Label;
        }
        title.ForeColor = Theme.Value;
        Controls["head"].ForeColor = Theme.Value;
        adjust.ForeColor = Theme.Accent;
        foreach (Button b in new[] { apply, undo, ab })
        {
            bool primary = b == apply;
            b.BackColor = primary ? Theme.Accent : Theme.Bg;
            b.ForeColor = primary ? Theme.OnAccent : Theme.Label;
            b.FlatAppearance.BorderColor = primary ? Theme.Accent : Theme.Ring;
            b.FlatAppearance.MouseOverBackColor = primary ? Theme.Accent : Theme.Panel;
        }
        if (IsHandleCreated) Theme.ApplyTitleBar(Handle);
        list.Invalidate();
        mini.Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyTitleBar(Handle);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        main.ShowHint(null);
        base.OnFormClosed(e);
    }
}

class MainForm : Form
{
    // 画面の上から順に並ぶ（高音 → 低音）
    // 3 ノブモードでは 3 つで全帯域を受け持つので、シェルフの傾きをゆるめ、Mid を広めにする
    Band[] bands = new Band[] {
        new Band("Treble",   "HS", 8000, 0f,   true, 0.5f),
        new Band("High-Mid", "PK", 3000, 1.0f, false),
        new Band("Mid",      "PK", 1000, 1.0f, true, 0.7f),
        new Band("Low-Mid",  "PK", 300,  1.0f, false),
        // Bass は 6 ノブでは 100 Hz の山（いちばん低い帯域は Sub が担当）、3 ノブでは低音全体を受け持つ棚の形
        new Band("Bass",     "PK", 100,  1.0f, true, 0.5f, "LS"),
        new Band("Sub",      "PK", 40,   1.0f, false),
    };

    // 大きさは表示スケールに合わせて拡大する（数値は 100% のとき）
    static int ContentTop { get { return Dpi.S(45); } }
    static int GraphHeight { get { return Dpi.S(130); } }
    static int Step { get { return Dpi.S(105); } }
    static int KnobSize { get { return Dpi.S(80); } }
    static int Edge { get { return Dpi.S(12); } }
    static int CellWidth { get { return Dpi.S(216); } } // 1 つのつまみ（つまみ + 名前と値）の幅
    const int Columns = 3; // 横レイアウトは 3 列
    static int S(int v) { return Dpi.S(v); }

    bool horizontal; // true: 横レイアウト（グラフの下につまみを 3 つずつ並べる）、false: 縦に 1 列
    Button layoutBtn, supportBtn;

    const string OfuseUrl = "https://ofuse.me/c0fdccc4";
    const string KofiUrl = "https://ko-fi.com/waltowen404923";

    // ♥ボタン: 日本語の画面では OFUSE と Ko-fi を選ぶメニューを出す。英語の画面は Ko-fi を直接開く
    //（OFUSE は日本語のサービスなので）
    void OpenSupportPage()
    {
        if (!L.Ja) { OpenUrl(KofiUrl); return; }

        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Renderer = new ToolStripProfessionalRenderer(new ThemeMenuColors());
        menu.BackColor = Theme.Panel;
        menu.ShowImageMargin = false;
        menu.Font = new Font("Segoe UI", 9.5f);
        AddSupportItem(menu, "OFUSE で応援する", "メッセージを添えて、円で応援", OfuseUrl);
        AddSupportItem(menu, "Ko-fi で応援する", "メッセージなしで、ワンクリックで応援（ドル）", KofiUrl);
        menu.Closed += delegate { BeginInvoke((MethodInvoker)menu.Dispose); };
        // ボタンは右上にあるので、ボタンの右端を基準に左下へ開く（ウィンドウの外にはみ出さないように）
        menu.Show(supportBtn, new Point(supportBtn.Width, supportBtn.Height), ToolStripDropDownDirection.BelowLeft);
    }

    // サウンドエンハンサーの種類を選ぶメニュー（説明はあえて短く、聴いて選んでもらう）
    void ShowEnhancerStyles()
    {
        string[] notes = {
            L.T("全体を少しずつ豊かに", "A little richer all around"),
            L.T("厚みのある、やわらかい音", "Fuller and softer"),
            L.T("すっきり、くっきり", "Crisp and clear"),
            L.T("広がりと臨場感を強めに", "Wider, more like being there"),
        };
        ContextMenuStrip menu = new ContextMenuStrip();
        menu.Renderer = new ToolStripProfessionalRenderer(new ThemeMenuColors());
        menu.BackColor = Theme.Panel;
        menu.ShowImageMargin = false;
        menu.Font = new Font("Segoe UI", 9.5f);
        for (int i = 0; i < notes.Length; i++)
        {
            int index = i;
            // 今の種類は色と太字で示す
            ToolStripMenuItem item = new ToolStripMenuItem(Enhancer.StyleNames[i] + "\n" + notes[i]);
            item.ForeColor = i == Enhancer.Style ? Theme.Accent : Theme.Value;
            if (i == Enhancer.Style) item.Font = new Font(menu.Font, FontStyle.Bold);
            item.Padding = Dpi.Pad(4, 4, 4, 4);
            item.Click += delegate { SetEnhancerStyle(index); };
            menu.Items.Add(item);
        }
        menu.Closed += delegate { BeginInvoke((MethodInvoker)menu.Dispose); };
        menu.Show(enhStyleBtn, new Point(0, enhStyleBtn.Height));
    }

    void SetEnhancerStyle(int index)
    {
        if (index == Enhancer.Style) return;
        Enhancer.Style = index;
        UpdateEnhancerStyleText();
        UpdateEnhancer();
        ScheduleSave();
    }

    void UpdateEnhancerStyleText()
    {
        enhStyleBtn.Text = Enhancer.StyleNames[Enhancer.Style] + " ▾";
        if (IsHandleCreated) DoLayout(); // 名前の長さでボタンの幅が変わる
    }

    static void AddSupportItem(ContextMenuStrip menu, string title, string note, string url)
    {
        ToolStripMenuItem item = new ToolStripMenuItem(title + "\n" + note);
        item.ForeColor = Theme.Value;
        item.Padding = Dpi.Pad(4, 6, 4, 6);
        item.Click += delegate { OpenUrl(url); };
        menu.Items.Add(item);
    }

    static void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(url); }
        catch (Exception ex) { MessageBox.Show(L.T("ページを開けませんでした:\n", "Couldn't open the page:\n") + ex.Message, "Knob EQ"); }
    }
    ToolTip tip;

    Label titleLabel;
    Label warnLabel;   // EQ が効かない状態のときに出す注意（グラフの上）
    AudioCheck.Status warnStatus = AudioCheck.Status.Ok;
    bool warnShown;
    string warnDevice;
    Timer checkTimer = new Timer();
    CheckBox onBox;
    CheckBox enhBox;       // サウンドエンハンサーのオン／オフ
    Button enhStyleBtn;    // サウンドエンハンサーの種類（バランス／あたたか／クリア／ライブ）
    LevelSlider enhSlider; // サウンドエンハンサーの強さ
    Label enhValue;
    // 音量のガイド: 音割れ防止で下げた分を、Windows の音量（上げられないときはアンプ側）で戻すよう案内する
    Label volLabel;
    Label detailLabel; // つまみの下の行: 選んでいるつまみの詳しい説明（どの楽器・どんな音が変わるか）
    Button volAdjustBtn, volRestoreBtn; // 「音量を上げる／下げる」と「元に戻す」
    float volBasePreamp;           // 起動したときの Preamp (dB)。音割れ防止で下げた量が増えたかを見る
    float volBase = float.NaN;    // 起動したときの聞こえる大きさの目安 (HeardLevel, dB)。ここから変わった分を案内する
    float volByButton;             // ボタンで Windows の音量を動かした量 (dB、上げたらプラス)。手で動かした分は含めない。「元に戻す」はこの分だけ戻す
    float volNeed;                 // 元の大きさにするのに、今から上げる量 (dB)。マイナスなら下げる
    bool volAdjustShown, volRestoreShown;
    bool volAdjustDone; // 「上げました／下げました」（押しても何もしない）を出している // ウィンドウ表示前は Visible が常に false を返すので、自前で覚えておく
    int volRowTop, volRowHeight, volRowWidth;
    Button reset, mode3Btn, mode6Btn;
    ResponseGraph graph;
    bool threeMode; // true: 3 ノブ (Treble / Mid / Bass)、false: 6 ノブ
    Timer saveTimer = new Timer();
    string configDir, eqFile;
    bool loading;

    public MainForm()
    {
        Theme.Load();
        Text = "Knob EQ";
        // タイトルバーのアイコン（build.ps1 で埋め込んだ KnobEQ.ico。無ければ Windows 標準のまま）
        using (Stream s = typeof(MainForm).Assembly.GetManifestResourceStream("KnobEQ.ico"))
            if (s != null) Icon = new Icon(s);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9f);

        titleLabel = AddLabel("EQUALIZER", 18, 10, 90, 11f, FontStyle.Bold, ContentAlignment.MiddleLeft);

        // 右上のボタン: 縦／横レイアウトの切り替えと、3 / 6 ノブの切り替え（位置は DoLayout で決める）
        tip = new ToolTip();
        // 開発を応援するページを開く（日本語の画面は OFUSE、英語の画面は Ko-fi）
        supportBtn = AddButton("♥", 0, 0, 24, 24);
        tip.SetToolTip(supportBtn, L.T("開発を応援する（OFUSE / Ko-fi）", "Support KnobEQ (Ko-fi)"));
        supportBtn.Click += delegate { OpenSupportPage(); };
        layoutBtn = AddButton("", 0, 0, 24, 24);
        layoutBtn.Click += delegate { SetHorizontal(!horizontal); };
        mode3Btn = AddButton("3", 0, 0, 24, 24);
        mode6Btn = AddButton("6", 0, 0, 24, 24);
        tip.SetToolTip(mode3Btn, L.T("3 ノブ（Treble / Mid / Bass）", "3 knobs (Treble / Mid / Bass)"));
        tip.SetToolTip(mode6Btn, L.T("6 ノブ（全バンド）", "6 knobs (all bands)"));
        mode3Btn.Click += delegate { SetMode(true); };
        mode6Btn.Click += delegate { SetMode(false); };

        // 注意バー（ふだんは隠しておく。クリックで直すための設定画面を開く）
        warnLabel = new Label();
        warnLabel.Visible = false;
        warnLabel.Font = new Font("Segoe UI", 8.5f);
        warnLabel.Padding = Dpi.Pad(6, 4, 6, 4);
        warnLabel.Cursor = Cursors.Hand;
        warnLabel.Click += delegate { OpenFixSettings(); };
        Controls.Add(warnLabel);

        // 補正カーブのグラフ（見出しの下。大きさは DoLayout で決める）
        graph = new ResponseGraph();
        graph.Bands = bands;
        graph.IsActive = IsActive;
        graph.Preamp = Preamp;
        Controls.Add(graph);

        foreach (Band b in bands)
        {
            b.Knob = new Knob();
            b.Knob.Size = new Size(KnobSize, KnobSize);
            Controls.Add(b.Knob);

            b.NameLabel = AddLabel(b.DisplayName, 0, 0, 105, 10f, FontStyle.Regular, ContentAlignment.MiddleCenter);
            b.ValueLabel = AddLabel("0.0", 0, 0, 105, 20f, FontStyle.Regular, ContentAlignment.MiddleCenter);
            b.EffectLabel = AddLabel("", 0, 0, 105, 9f, FontStyle.Regular, ContentAlignment.MiddleCenter);

            tip.SetToolTip(b.Knob, L.T("上下ドラッグ / ホイールで調整（Shift で微調整）\nダブルクリックで 0 dB",
                                       "Drag up/down or scroll to adjust (hold Shift for fine control)\nDouble-click to reset to 0 dB"));
            b.Knob.ValueChanged += delegate
            {
                // 表示中のつまみの値を、今のモードの値として覚える
                if (IsActive(b)) { if (threeMode) b.Value3 = b.Knob.Value; else b.Value6 = b.Knob.Value; }
                UpdateLabels();
                ScheduleSave();
            };
            // 効果の一言は、選んでいる（フォーカスのある）つまみにだけ出す
            b.Knob.GotFocus += delegate { UpdateEffect(b); };
            b.Knob.LostFocus += delegate { UpdateEffect(b); };
            b.Knob.MoveRequested += MoveFocus;
        }
        // つまみ以外の何もない所をクリックしたら、つまみの選択を外す（一言も消える）
        MouseDown += delegate { ActiveControl = null; };
        onBox = new CheckBox();
        onBox.Text = "EQ ON";
        onBox.Checked = true;
        onBox.AutoSize = true;
        onBox.CheckedChanged += delegate { graph.On = onBox.Checked; graph.Invalidate(); UpdateVolumeGuide(); ScheduleSave(); };
        Controls.Add(onBox);

        // サウンドエンハンサー（つまみとは別に、強さ 1 つで音の厚み・明るさ・広がりを足す）
        enhBox = new CheckBox();
        enhBox.Text = L.T("サウンドエンハンサー", "Sound Enhancer");
        enhBox.AutoSize = true;
        enhBox.CheckedChanged += delegate { UpdateEnhancer(); ScheduleSave(); };
        Controls.Add(enhBox);
        enhSlider = new LevelSlider();
        enhSlider.Size = new Size(100, 22);
        enhSlider.ValueChanged += delegate { UpdateEnhancer(); ScheduleSave(); };
        Controls.Add(enhSlider);
        enhValue = AddLabel("50", 0, 0, 34, 10f, FontStyle.Regular, ContentAlignment.MiddleRight);
        // 中身（低音・高音・広がり）はあえて書かず、聴いて確かめてもらう
        string enhTip = L.T("いつもの音を、少しだけ豊かに\nスライダーで強さを調整（ホイールでも動きます）",
                            "Makes your music a little richer\nUse the slider (or mouse wheel) to set the strength");
        tip.SetToolTip(enhBox, enhTip);
        tip.SetToolTip(enhSlider, enhTip);
        enhStyleBtn = AddButton("", 0, 0, 80, 24);
        enhStyleBtn.Font = new Font("Segoe UI", 8.5f);
        enhStyleBtn.Click += delegate { ShowEnhancerStyles(); };
        tip.SetToolTip(enhStyleBtn, L.T("サウンドエンハンサーの種類を選ぶ", "Choose the enhancer style"));
        UpdateEnhancerStyleText();
        volLabel = AddLabel("", 0, 0, 100, 8.5f, FontStyle.Regular, ContentAlignment.MiddleLeft);
        detailLabel = AddLabel("", 0, 0, 100, 8.5f, FontStyle.Regular, ContentAlignment.TopLeft);
        volAdjustBtn = AddButton("", 0, 0, 96, 26);
        volAdjustBtn.Click += delegate { AdjustVolume(); };
        volRestoreBtn = AddButton(L.T("元に戻す", "Restore"), 0, 0, 80, 26);
        volRestoreBtn.Click += delegate { RestoreVolume(); };
        tip.SetToolTip(volAdjustBtn, L.T("Windows の音量を目安の分だけ動かします（音割れはしません）", "Changes the Windows volume by the suggested amount (no clipping)"));
        tip.SetToolTip(volRestoreBtn, L.T("ボタンで動かした分だけ、Windows の音量を戻します", "Undoes the Windows volume change made by the button"));
        tip.SetToolTip(volLabel, L.T("EQ で持ち上げた分、音割れしないよう全体の音量を下げています（Preamp）。\n下げた分だけ音量を上げると、元の大きさで聴けます。\nWindows の音量を上げても音割れはしません。",
                                     "KnobEQ lowers the overall level by the amount the EQ boosts, so nothing clips (Preamp).\nRaise the volume by the same amount to hear it at the original loudness.\nRaising the Windows volume never causes clipping."));
        graph.Extra = Enhancer.Bands;
        graph.ExtraGain = b => enhBox.Checked ? Enhancer.Gain(b, enhSlider.Value) : 0f;

        // チューニングガイドを開く／閉じる
        hintBtn = AddButton(L.T("ヒント", "Guide"), 0, 0, 56, 28);
        tip.SetToolTip(hintBtn, L.T("目的に合わせたチューニングのヒント", "Tuning tips for the sound you want"));
        hintBtn.Click += delegate { ToggleGuide(); };
        LocationChanged += delegate { if (guide != null) guide.FollowMain(); };
        SizeChanged += delegate { if (guide != null) guide.FollowMain(); };

        reset = AddButton("Reset", 0, 0, 75, 28);
        // 今のモードのつまみをすべて 0 に戻す（もう一方のモードの値は変えない）
        reset.Click += delegate { foreach (Band b in bands) if (IsActive(b)) b.Knob.Value = 0; };

        saveTimer.Interval = 120;
        saveTimer.Tick += delegate { saveTimer.Stop(); Save(); };

        configDir = FindConfigDir();
        eqFile = Path.Combine(configDir, "knobeq.txt");
        Load_();
        CheckAudio();
        DoLayout();
        ApplyTheme();
        UpdateVolumeGuide(); // 起動したときの大きさを、音量のガイドの基準として覚える
        EnsureInclude();
        Save();

        // 出力先の切り替えや設定の変更に気づけるよう、数秒ごとに調べ直す
        checkTimer.Interval = 3000;
        checkTimer.Tick += delegate { CheckAudio(); UpdateVolumeGuide(); }; // 音量を手で変えたときも案内を出し直す
        checkTimer.Start();

        // Windows の設定でライト／ダークやアクセントカラーが変わったら、すぐに配色を切り替える
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color &&
            e.Category != UserPreferenceCategory.VisualStyle) return;
        if (IsHandleCreated) BeginInvoke((MethodInvoker)delegate { Theme.Load(); ApplyTheme(); });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyTitleBar(Handle);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        base.OnFormClosed(e);
    }

    // 今のテーマの色を各部品に塗り直す
    void ApplyTheme()
    {
        BackColor = Theme.Bg;
        titleLabel.ForeColor = Theme.Label;
        foreach (Band b in bands)
        {
            b.NameLabel.ForeColor = Theme.Label;
            b.ValueLabel.ForeColor = Theme.Value;
            b.EffectLabel.ForeColor = Theme.Label;
            b.Knob.Invalidate();
        }
        UpdateDetail();
        onBox.ForeColor = Theme.Label;
        enhBox.ForeColor = Theme.Label;
        enhValue.ForeColor = enhBox.Checked ? Theme.Value : Theme.Label;
        enhSlider.Invalidate();
        volLabel.ForeColor = Theme.Label;
        warnLabel.BackColor = Theme.WarnBg;
        warnLabel.ForeColor = Theme.WarnText;
        StyleModeButton(volAdjustBtn, false);
        StyleModeButton(volRestoreBtn, false);
        StyleModeButton(enhStyleBtn, false);
        foreach (Button btn in new Button[] { supportBtn, layoutBtn, mode3Btn, mode6Btn, hintBtn, reset, volAdjustBtn, volRestoreBtn, enhStyleBtn })
        {
            btn.FlatAppearance.BorderColor = Theme.Ring;
            btn.FlatAppearance.MouseOverBackColor = Theme.Panel;
        }
        StyleModeButton(reset, false);
        StyleModeButton(layoutBtn, false);
        StyleModeButton(supportBtn, false);
        StyleModeButton(hintBtn, guide != null);
        if (guide != null) guide.ApplyTheme();
        if (hintRecipe != null) ShowHint(hintRecipe); // ガイドで光らせているつまみの名前を塗り直す
        StyleModeButton(mode3Btn, threeMode);
        StyleModeButton(mode6Btn, !threeMode);
        graph.Invalidate();
        if (IsHandleCreated) Theme.ApplyTitleBar(Handle);
        Invalidate(true);
    }

    // 今の出力先で EQ が効く状態かを調べ、変わっていれば注意バーを出し直す
    void CheckAudio()
    {
        string device;
        AudioCheck.Status s = AudioCheck.Check(out device);
        if (s == warnStatus && device == warnDevice) return;
        warnStatus = s; warnDevice = device;

        string name = string.IsNullOrEmpty(device) ? L.T("今の出力先", "the current output device") : L.T("「" + device + "」", "\"" + device + "\"");
        if (s == AudioCheck.Status.EnhancementsOff)
            warnLabel.Text = L.T("⚠ " + name + "の「オーディオの機能強化」がオフのため、EQ が効いていません。\nクリックでサウンド設定を開く",
                                 "⚠ Audio enhancements are turned off for " + name + ", so the EQ has no effect.\nClick to open Sound settings");
        else if (s == AudioCheck.Status.NoApo)
            warnLabel.Text = L.T("⚠ " + name + "には Equalizer APO が入っていないため、EQ が効きません。\nクリックで Equalizer APO の設定を開く",
                                 "⚠ Equalizer APO isn't installed for " + name + ", so the EQ has no effect.\nClick to open the Equalizer APO Configurator");
        // ウィンドウ表示前は Visible が常に false を返すので、表示するかどうかは自前で覚えておく
        warnShown = s == AudioCheck.Status.EnhancementsOff || s == AudioCheck.Status.NoApo;
        warnLabel.Visible = warnShown;
        if (IsHandleCreated) DoLayout(); // 起動時はこのあとコンストラクターで並べる
    }

    void OpenFixSettings()
    {
        try
        {
            if (warnStatus == AudioCheck.Status.NoApo)
                System.Diagnostics.Process.Start(Path.Combine(Path.GetDirectoryName(configDir), "DeviceSelector.exe"));
            else
                System.Diagnostics.Process.Start("ms-settings:sound");
        }
        catch (Exception ex) { MessageBox.Show(L.T("設定画面を開けませんでした:\n", "Couldn't open the settings:\n") + ex.Message, Text); }
    }

    public bool IsActive(Band b) { return !threeMode || b.InThree; }

    // ---- チューニングガイドとのやりとり ----
    GuideForm guide;
    Button hintBtn;
    Recipe hintRecipe;      // ガイドで選んでいる目的（ガイドを閉じると null）
    float[] undoValues;     // 「目安を当てはめる」前のつまみの値（「元に戻す」用）
    bool undoThree;         // 上の値を覚えたときのモード

    public Band[] Bands { get { return bands; } }
    public bool ThreeMode { get { return threeMode; } }
    public Band FindBand(string name) { return Find(name); }
    public bool CanUndoRecipe { get { return undoValues != null && undoThree == threeMode; } }

    void ToggleGuide()
    {
        if (guide != null) { guide.Close(); return; }
        guide = new GuideForm(this);
        guide.FormClosed += delegate { guide = null; StyleModeButton(hintBtn, false); };
        guide.Show(this); // 本体に従うウィンドウとして開く（本体を閉じると一緒に閉じる）
        guide.FollowMain();
        StyleModeButton(hintBtn, true);
    }

    // 今のモードでのその目的の目安。目安が無いつまみは null
    Adj HintFor(Band b)
    {
        if (hintRecipe == null || !IsActive(b)) return null;
        foreach (Adj a in hintRecipe.For(threeMode)) if (a.Band == b.Name) return a;
        return null;
    }

    // グラフの点線用: 目安どおりに回したときの値（目安が無いつまみは今の値）
    public float HintValue(Band b)
    {
        Adj a = HintFor(b);
        return a != null ? a.Mid : b.Knob.Value;
    }

    // 目安のあるつまみを光らせ、グラフに目安のカーブを重ねる。null で消す
    public void ShowHint(Recipe r)
    {
        hintRecipe = r;
        foreach (Band b in bands)
        {
            Adj a = HintFor(b);
            b.Knob.SetHint(a != null, a != null ? a.Lo : 0, a != null ? a.Hi : 0);
            // アクセントカラーがグレーに近い設定でも分かるよう、色に加えて太字にする
            b.NameLabel.ForeColor = a != null ? Theme.Accent : Theme.Label;
            b.NameLabel.Font = new Font(b.NameLabel.Font, a != null ? FontStyle.Bold : FontStyle.Regular);
        }
        graph.HintValue = r != null ? (Func<Band, float>)HintValue : null;
        graph.Invalidate();
    }

    // 目安の真ん中の値につまみを動かす。最初の 1 回だけ、動かす前の値を覚えておく
    public void ApplyRecipe(Recipe r)
    {
        if (!CanUndoRecipe)
        {
            undoValues = new float[bands.Length];
            for (int i = 0; i < bands.Length; i++) undoValues[i] = bands[i].Knob.Value;
            undoThree = threeMode;
        }
        foreach (Band b in bands)
        {
            if (!IsActive(b)) continue;
            foreach (Adj a in r.For(threeMode)) if (a.Band == b.Name) b.Knob.Value = a.Mid;
        }
    }

    public void UndoRecipe()
    {
        if (!CanUndoRecipe) return;
        for (int i = 0; i < bands.Length; i++) if (IsActive(bands[i])) bands[i].Knob.Value = undoValues[i];
        undoValues = null;
    }

    public void ToggleEq() { onBox.Checked = !onBox.Checked; }

    // 音量のガイド: 音割れ防止で全体を下げた量（Preamp）が起動したときから変わったら、
    // 聞こえる大きさを元に戻すには音量をどれだけ動かせばよいかを案内する
    //   Windows の音量に余裕があれば、音量の画面の数字の目安（例: 42 → 約 50）と「音量を上げる」ボタン
    //   Windows の音量が最大なら（外付けの DAC・アンプでよくある使い方）、アンプ側で上げる dB と段数の目安
    // ボタンで Windows の音量を動かした分は、合わせた分として差し引く。手で動かした分は、好みの音量に変えただけとみて数えない。
    // 「元に戻す」で、ボタンで動かした分だけを戻す（手で動かした分はそのまま）
    void UpdateVolumeGuide()
    {
        if (volLabel == null || graph == null || loading) return;
        float pre = HeardLevel();
        float preamp = onBox.Checked ? Preamp() : 0f;
        if (float.IsNaN(volBase))
        {
            volBase = pre; // 起動したときの大きさを基準にする
            volBasePreamp = preamp;
#if UI_TEST
            // 見た目確認用のビルドだけ、基準を KNOBEQ_VOLBASE (dB) で決めておける（案内が出た状態を撮るため）
            string force = Environment.GetEnvironmentVariable("KNOBEQ_VOLBASE");
            if (!string.IsNullOrEmpty(force)) volBase = Parse(force);
#endif
        }
        // 聞こえる大きさが下がった量 (dB)。マイナスなら上がった。
        // 見積もりどおりに合わせても、低音の多い曲や小さめの音量では少し大きく聞こえるので、9 割に控える
        // （大きい音ほど良く聞こえやすいので、比べるときは控えめのほうが公平）
        // 7〜10 割を聴き比べた結果: 7 割は物足りず、10 割は大きい。8〜9 割の差は 0.2 dB ほどで聞き分けにくく、
        // 曲による違いのほうが大きい。厳密に公平な大きさより、ほんの少し大きいくらいのほうが楽しく聴けるので 9 割にした（上げるのは Windows の音量なので音割れはしない）
        const float VolumeMatchShare = 0.9f;
        float lowered = (float)Math.Round((volBase - pre) * VolumeMatchShare * 10) / 10;

        float percent, below;
        bool canRead = AudioCheck.GetVolume(out percent, out below);
        float raised = (float)Math.Round(volByButton * 10) / 10; // ボタンで Windows の音量を上げた量
        volNeed = (float)Math.Round((lowered - raised) * 10) / 10;

        // 合わせる必要も、戻すものも無ければ、案内を消す
        if (Math.Abs(volNeed) < 0.5f && Math.Abs(raised) < 0.5f)
        {
            volByButton = 0f;
            volLabel.Text = "";
            volAdjustShown = volRestoreShown = false;
            LayoutVolumeRow();
            return;
        }

        // 「音割れを防ぐため」と書くのは、起動したときより Preamp で下げている量が増えたときだけ。
        // それ以外は理由を決めつけず、比べている相手（起動したとき）を書く。
        // 例: エンハンサーを入れたまま起動して外すと大きくなるが、EQ が大きくしたわけではない
        bool clipping = volBasePreamp - preamp >= 0.5f;
        string text;
        volAdjustShown = volAdjustDone = false;
        if (Math.Abs(volNeed) < 0.5f)
        {
            // 合わせ終えた
            string done = Fmt(Math.Abs(lowered)) + " dB";
            text = L.T("音量を合わせてあります", "Volume is matched") + "\n" + (lowered < 0
                ? L.T("（起動したときより約 " + done + " 大きくなった分を、Windows の音量で下げました）",
                      "(Windows volume offsets the about " + done + " increase since the app started)")
                : clipping
                ? L.T("（音割れ防止で約 " + done + " 下がった分を、Windows の音量で戻しました）",
                      "(Windows volume makes up the about " + done + " lowered to prevent clipping)")
                : L.T("（起動したときより約 " + done + " 小さくなった分を、Windows の音量で戻しました）",
                      "(Windows volume makes up the about " + done + " drop since the app started)"));
        }
        else
        {
            string db = Fmt(Math.Abs(volNeed)) + " dB";
            // 「音量」と書くと Preamp の数字と同じものに見えるので、「聞こえる大きさ」と書く
            text = volNeed < 0 ? L.T("起動したときより、聞こえる大きさが約 " + db + " 上がっています", "It sounds about " + db + " louder than when the app started")
                 : clipping    ? L.T("音割れを防ぐため、聞こえる大きさが約 " + db + " 下がっています", "It sounds about " + db + " quieter to prevent clipping")
                               : L.T("起動したときより、聞こえる大きさが約 " + db + " 下がっています", "It sounds about " + db + " quieter than when the app started");
            int from = (int)Math.Round(percent);
            // Windows の音量が最大なら、下げる向きでも Windows は動かさずアンプで合わせてもらう
            // （外付けの DAC・アンプを使う人は Windows を 100 のままにしておくことが多いため）
            if (canRead && below > 0.05f)
            {
                float target = AudioCheck.PercentFor(percent, below, volNeed);
                if (target > 100.4f)
                    // 100 にしても足りない分はアンプ側で
                    text += "\n" + L.T("→ Windows の音量を " + from + " → 100 に。残り約 " + Fmt(volNeed - below) + " dB はアンプで",
                                       "→ Set Windows volume " + from + " → 100, then about " + Fmt(volNeed - below) + " dB more on your amp");
                else
                    text += "\n" + L.T("→ Windows の音量を " + from + " → 約 " + Math.Max(0, (int)Math.Round(target)) + " に",
                                       "→ Set Windows volume " + from + " → about " + Math.Max(0, (int)Math.Round(target)));
                volAdjustBtn.Text = volNeed > 0 ? L.T("音量を上げる", "Raise") : L.T("音量を下げる", "Lower");
                volAdjustShown = true;
            }
            else
            {
                // Windows の音量が最大（または読めない）。アンプのつまみ・ボタンで合わせてもらう（よくある 0.5 dB 刻みと 1 dB 刻みの段数）
                float a = Math.Abs(volNeed);
                int half = Math.Max(1, (int)Math.Round(a / 0.5f, MidpointRounding.AwayFromZero));
                int one = Math.Max(1, (int)Math.Round(a, MidpointRounding.AwayFromZero));
                text += "\n" + (volNeed > 0
                    ? L.T("→ アンプの音量を +" + db + "（0.5 dB 刻みなら " + half + " 段、1 dB 刻みなら " + one + " 段）",
                          "→ Turn your amp up " + db + " (" + half + " steps of 0.5 dB, or " + one + " of 1 dB)")
                    : L.T("→ アンプの音量を -" + db + "（0.5 dB 刻みなら " + half + " 段、1 dB 刻みなら " + one + " 段）",
                          "→ Turn your amp down " + db + " (" + half + " steps of 0.5 dB, or " + one + " of 1 dB)"));
            }
        }
        volRestoreShown = Math.Abs(raised) >= 0.5f;
        if (!volAdjustShown && volRestoreShown)
        {
            // 動かし終えたあとも、ボタンを消さずに「上げました」と押せない形で残す（消えると何が起きたか分かりにくいため）
            volAdjustBtn.Text = raised > 0 ? L.T("上げました", "Raised") : L.T("下げました", "Lowered");
            volAdjustDone = true;
            volAdjustShown = true;
        }
        // 「上げました」は押しても何もしない。無効にすると暗い配色で文字が読めなくなるので、色だけ変える
        StyleModeButton(volAdjustBtn, false);
        if (volAdjustDone)
        {
            volAdjustBtn.ForeColor = Theme.Accent;
            volAdjustBtn.FlatAppearance.MouseOverBackColor = Theme.Bg;
            volAdjustBtn.FlatAppearance.MouseDownBackColor = Theme.Bg;
        }
        volLabel.Text = text;
        LayoutVolumeRow();
    }

    // 「音量を上げる／下げる」: 目安の分だけ Windows の音量を動かす（最大より上にはしない）
    void AdjustVolume()
    {
        if (volAdjustDone) return; // 「上げました」は押しても何もしない
        float percent, below;
        if (!AudioCheck.GetVolume(out percent, out below)) return;
        AudioCheck.SetVolume(below - volNeed);
        volByButton += MovedSince(below); // 最大・最小で止まった場合も、実際に動いた分だけ覚える
        UpdateVolumeGuide();
    }

    // 「元に戻す」: ボタンで動かした分だけ戻す（そのあと手で動かした分は残す）
    void RestoreVolume()
    {
        float percent, below;
        if (AudioCheck.GetVolume(out percent, out below))
        {
            AudioCheck.SetVolume(below + volByButton);
            // 最大・最小で止まって戻しきれなかった分も、もう戻せないので忘れる
            volByButton = 0f;
        }
        UpdateVolumeGuide();
    }

    // Windows の音量が、before（最大から何 dB 下か）からどれだけ上がったか (dB)
    static float MovedSince(float before)
    {
        float percent, below;
        return AudioCheck.GetVolume(out percent, out below) ? before - below : 0f;
    }

    // ボタンは右端に縦に積む（横レイアウト）か、横に並べる（縦レイアウトは幅が狭いので、文章の下に並べる）
    void LayoutVolumeRow()
    {
        if (volRowHeight == 0) return; // まだ並べていない
        int right = volRowWidth - Edge;
        volAdjustBtn.Visible = volAdjustShown;
        volRestoreBtn.Visible = volRestoreShown;
        foreach (Button b in new Button[] { volAdjustBtn, volRestoreBtn })
            b.Size = new Size(Math.Max(S(64), TextRenderer.MeasureText(b.Text, b.Font).Width + S(18)), S(26));
        int labelH = volRowHeight;
        if (horizontal)
        {
            int x = right, y = volRowTop + (volRowHeight - S(26)) / 2;
            foreach (Button b in new Button[] { volAdjustBtn, volRestoreBtn }) // 右端は常に「音量を上げる」（押したあとも同じ場所に残る）
                if (b == volAdjustBtn ? volAdjustShown : volRestoreShown) { x -= b.Width; b.Location = new Point(x, y); x -= S(6); }
            right = x;
        }
        else
        {
            labelH = volRowHeight - S(30);
            int x = S(18), y = volRowTop + labelH + S(2);
            foreach (Button b in new Button[] { volAdjustBtn, volRestoreBtn })
                if (b == volAdjustBtn ? volAdjustShown : volRestoreShown) { b.Location = new Point(x, y); x += b.Width + S(6); }
        }
        volLabel.Bounds = new Rectangle(S(18), volRowTop, right - S(18), labelH);
    }

    // サウンドエンハンサーの表示（強さの数字、スライダーの色、グラフ）を今の状態に合わせる
    void UpdateEnhancer()
    {
        enhSlider.Dimmed = !enhBox.Checked; // オフでも強さは変えられる（灰色で表示）
        enhValue.Text = enhSlider.Value.ToString();
        enhValue.ForeColor = enhBox.Checked ? Theme.Value : Theme.Label;
        graph.Badge = enhBox.Checked && enhSlider.Value > 0 ? "Enhancer " + (Enhancer.Style > 0 ? Enhancer.StyleIds[Enhancer.Style] + " " : "") + enhSlider.Value : null;
        graph.Invalidate();
        UpdateVolumeGuide();
    }

    void SetMode(bool three)
    {
        if (three == threeMode) return;
        threeMode = three;
        ShowModeValues();
        DoLayout();
        if (guide != null) guide.ShowRecipe(); // ガイドの目安も今のモード用に出し直す
        ScheduleSave();
    }

    // つまみに今のモードの値を表示する
    void ShowModeValues()
    {
        bool wasLoading = loading;
        loading = true; // 途中で保存が走らないようにする
        foreach (Band b in bands) b.Knob.Value = threeMode && b.InThree ? b.Value3 : b.Value6;
        loading = wasLoading;
        UpdateLabels();
    }

    void SetHorizontal(bool h)
    {
        if (h == horizontal) return;
        horizontal = h;
        DoLayout();
        ScheduleSave();
    }

    // 部品を並べ、ウィンドウの大きさを合わせる
    //   縦: グラフの下につまみを 1 列に並べる（上から高音 → 低音）
    //   横: グラフの下につまみを 3 つずつ並べる（左上から低音 → 高音。グラフの横軸と同じ向き）
    void DoLayout()
    {
        SuspendLayout();
        int cols = horizontal ? Columns : 1;
        int contentW = cols * CellWidth;
        int width = contentW + Edge * 2;

        // 見出しの右側のボタン（右端にそろえる）
        // 右から 6・3（2 つで 1 組）、レイアウト、応援の順。縦レイアウトでも見出しと重ならない幅にしている
        mode6Btn.Location = new Point(width - Edge - S(24), S(12));
        mode3Btn.Location = new Point(mode6Btn.Left - S(26), S(12));
        layoutBtn.Location = new Point(mode3Btn.Left - S(30), S(12));
        supportBtn.Location = new Point(layoutBtn.Left - S(28), S(12));
        layoutBtn.Text = horizontal ? "↕" : "↔";
        tip.SetToolTip(layoutBtn, horizontal ? L.T("縦レイアウトにする", "Switch to vertical layout") : L.T("横レイアウトにする", "Switch to horizontal layout"));

        int top = ContentTop;
        if (warnShown)
        {
            Size need = TextRenderer.MeasureText(warnLabel.Text, warnLabel.Font, new Size(contentW - S(12), 0), TextFormatFlags.WordBreak);
            warnLabel.Bounds = new Rectangle(Edge, top, contentW, need.Height + S(8 + 4));
            top = warnLabel.Bottom + S(8);
        }
        graph.Bounds = new Rectangle(Edge, top, contentW, GraphHeight);
        int knobTop = graph.Bottom + S(15);

        int index = 0;
        for (int i = 0; i < bands.Length; i++)
        {
            Band b = bands[horizontal ? bands.Length - 1 - i : i];
            b.ActiveQ = threeMode && b.ThreeQ > 0 ? b.ThreeQ : b.Q;
            b.ActiveFilter = threeMode && b.ThreeFilter != null ? b.ThreeFilter : b.Filter;
            bool show = IsActive(b);
            b.Knob.Visible = b.NameLabel.Visible = b.ValueLabel.Visible = b.EffectLabel.Visible = show;
            if (!show) continue;
            int x = Edge + (index % cols) * CellWidth, y = knobTop + (index / cols) * Step;
            b.Knob.Location = new Point(x + S(13), y);            // つまみは左
            b.NameLabel.Location = new Point(x + S(108), y + S(2));  // 名前と値は右
            b.ValueLabel.Location = new Point(x + S(108), y + S(28));
            b.EffectLabel.Location = new Point(x + S(108), y + S(64)); // 効果の一言は値の下
            index++;
        }
        int rows = (index + cols - 1) / cols;
        int bottom = knobTop + rows * Step;

        // 詳しい説明の行。どのつまみの説明が入っても収まる高さを先に取っておく（選ぶたびにウィンドウの大きさが変わらないように）
        int detailW = width - S(40);
        int detailH = 0;
        foreach (Band b in bands)
            if (IsActive(b))
                detailH = Math.Max(detailH, TextRenderer.MeasureText(DetailText(b), detailLabel.Font, new Size(detailW, 0), TextFormatFlags.WordBreak).Height);
        detailLabel.Bounds = new Rectangle(S(20), bottom - S(8), detailW, detailH + S(2));
        bottom = detailLabel.Bottom + S(10);
        UpdateDetail();

        // サウンドエンハンサーの行。横レイアウトは 1 行、縦レイアウトは名前の下にスライダーを置く
        // 種類の切り替えは名前のすぐ右に置く
        int enhW = enhBox.PreferredSize.Width;
        enhBox.Location = new Point(S(20), bottom + S(4));
        enhStyleBtn.Width = Math.Max(S(76), TextRenderer.MeasureText(enhStyleBtn.Text, enhStyleBtn.Font).Width + S(16));
        enhStyleBtn.Location = new Point(S(20) + enhW + S(6), enhBox.Top + (enhBox.PreferredSize.Height - enhStyleBtn.Height) / 2);
        if (horizontal)
        {
            int sx = enhStyleBtn.Right + S(12);
            enhSlider.Bounds = new Rectangle(sx, bottom + S(4), width - Edge - S(46) - sx, S(22));
            bottom += S(30);
        }
        else
        {
            enhSlider.Bounds = new Rectangle(S(16), bottom + S(28), width - Edge - S(46 + 16), S(22));
            bottom += S(54);
        }
        enhValue.Location = new Point(width - Edge - S(40), enhSlider.Top + (enhSlider.Height - enhValue.Height) / 2);

        // 音量のガイドの行（中身は UpdateVolumeGuide で決める。行の高さは常に取っておき、ウィンドウの大きさが変わらないようにする）
        volRowTop = bottom + S(2);
        volRowWidth = width;
        volRowHeight = S(horizontal ? 38 : 100);
        bottom += volRowHeight + S(2);
        LayoutVolumeRow();

        onBox.Location = new Point(S(20), bottom + S(12));
        reset.Location = new Point(width - S(95), bottom + S(7));
        hintBtn.Location = new Point(reset.Left - hintBtn.Width - S(6), bottom + S(7));
        ClientSize = new Size(width, bottom + S(50));
        KeepOnScreen();

        // 選択中のモードのボタンを塗りつぶして示す
        StyleModeButton(mode3Btn, threeMode);
        StyleModeButton(mode6Btn, !threeMode);
        graph.Invalidate();
        ResumeLayout();
    }

    // 大きさを変えた結果、画面からはみ出したら内側に戻す
    void KeepOnScreen()
    {
        if (!IsHandleCreated) return;
        Rectangle area = Screen.FromControl(this).WorkingArea;
        int x = Math.Max(area.Left, Math.Min(Left, area.Right - Width));
        int y = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
        if (x != Left || y != Top) Location = new Point(x, y);
    }

    void StyleModeButton(Button btn, bool selected)
    {
        btn.BackColor = selected ? Theme.Accent : Theme.Bg;
        btn.ForeColor = selected ? Theme.OnAccent : Theme.Label;
        btn.FlatAppearance.BorderColor = selected ? Theme.Accent : Theme.Ring;
        btn.FlatAppearance.MouseOverBackColor = selected ? Theme.Accent : Theme.Panel;
    }

    Button AddButton(string text, int x, int y, int w, int h)
    {
        Button btn = new Button();
        btn.Text = text;
        btn.FlatStyle = FlatStyle.Flat;
        btn.Location = Dpi.S(x, y);
        btn.Size = Dpi.Sz(w, h);
        Controls.Add(btn);
        return btn;
    }

    // 位置と幅は 100% のときの大きさで渡す（ここで表示スケールに合わせる）
    Label AddLabel(string text, int x, int y, int w, float size, FontStyle style, ContentAlignment align)
    {
        Label l = new Label();
        l.Text = text;
        l.Location = Dpi.S(x, y);
        l.Size = new Size(S(w), (int)Dpi.S(size * 1.9f));
        l.Font = new Font(size >= 20 ? "Segoe UI Light" : "Segoe UI", size, style);
        l.BackColor = Color.Transparent;
        l.TextAlign = align;
        Controls.Add(l);
        return l;
    }

    static string Fmt(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
    static float Parse(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

    Band Find(string name) { foreach (Band b in bands) if (b.Name == name) return b; return null; }

    void UpdateLabels()
    {
        foreach (Band b in bands)
        {
            b.ValueLabel.Text = Fmt(b.Knob.Value);
            b.EffectLabel.Text = b.Knob.Focused ? EffectText(b, b.Knob.Value) : "";
        }
        if (graph != null) graph.Invalidate();
        UpdateVolumeGuide();
        if (guide != null) guide.UpdateButtons();
    }

    // 左右キーで、画面に見えている並び（上の行から、左から右）の前後のつまみに移る。端では止まる
    void MoveFocus(Knob from, int dir)
    {
        var order = new System.Collections.Generic.List<Knob>();
        foreach (Band b in bands) if (IsActive(b)) order.Add(b.Knob);
        order.Sort((a, c) => a.Top != c.Top ? a.Top.CompareTo(c.Top) : a.Left.CompareTo(c.Left));
        int i = order.IndexOf(from) + dir;
        if (i >= 0 && i < order.Count) order[i].Focus();
    }

    void UpdateEffect(Band b)
    {
        b.EffectLabel.Text = b.Knob.Focused ? EffectText(b, b.Knob.Value) : "";
        UpdateDetail();
    }

    // つまみの下の行に、選んでいるつまみの詳しい説明を出す。選んでいなければ案内を薄く出す
    void UpdateDetail()
    {
        if (detailLabel == null) return;
        Band sel = null;
        foreach (Band b in bands) if (b.Knob.Focused && IsActive(b)) sel = b;
        detailLabel.Text = sel != null ? DetailText(sel) : L.T("つまみを選ぶと、その帯域で何が変わるかをここに表示します",
                                                             "Select a knob to see what it changes");
        detailLabel.ForeColor = sel != null ? Theme.Label : Theme.Ring;
    }

    // 詳しい説明（どの楽器・どんな音が変わるか）。3 ノブのつまみは受け持つ範囲が広いので別の文にする
    string DetailText(Band b)
    {
        if (threeMode)
            switch (b.Name)
            {
                case "Bass":   return L.T("Bass：キックの重さやベースの太さ、映画の迫力まで、低音全体をまとめて動かします。上げると厚く、下げるとすっきり軽くなります。",
                                          "Bass: Moves the whole low end, from kick drum weight and bass lines to movie rumble. Up for fuller sound, down for a lighter, cleaner one.");
                case "Mid":    return L.T("Mid：ボーカル・ギター・ピアノなど、多くの楽器の芯。上げると声が近く、下げると奥に下がって広々とします。",
                                          "Mid: The core of vocals, guitar, piano and most instruments. Up brings voices closer; down pushes them back for a roomier sound.");
                case "Treble": return L.T("Treble：シンバルや弦の艶、声のサ行など、音の明るさ全体。上げると華やかに、下げると耳あたりがやわらかくなります。",
                                          "Treble: The overall brightness: cymbals, the sheen of strings, \"s\" sounds in voices. Up for sparkle, down for a softer, easier sound.");
            }
        switch (b.Name)
        {
            case "Sub":      return L.T("Sub：バスドラムの沈み込み、映画の爆発音、EDM のうねり。耳より体で感じる帯域です。ヘッドホンによってはほとんど変わりません。",
                                        "Sub: The drop of a kick drum, movie explosions, the throb of EDM. Felt more than heard; some headphones barely reproduce it.");
            case "Bass":     return L.T("Bass：キックの重さやベースの太さ。上げると迫力が出ますが、上げすぎるとほかの音が埋もれます。",
                                        "Bass: Kick drum weight and the thickness of bass lines. Up adds punch, but too much buries everything else.");
            case "Low-Mid":  return L.T("Low-Mid：ベース・チェロ・男性ボーカルの胸の響き。少しなら温かく、出すぎるとこもって聞こえます。",
                                        "Low-Mid: The body of bass, cello and male voices. A little adds warmth; too much sounds muddy.");
            case "Mid":      return L.T("Mid：ボーカル・ギター・ピアノの芯。上げると声が近く、下げると奥に下がって広々とします。",
                                        "Mid: The core of vocals, guitar and piano. Up brings voices closer; down pushes them back for a roomier sound.");
            case "High-Mid": return L.T("High-Mid：声の聞き取りやすさ、ギターのピッキング、スネアの輪郭。上げるとくっきりしますが、出すぎると耳に刺さります。",
                                        "High-Mid: Vocal clarity, guitar picking, the snap of a snare. Up sharpens detail, but too much sounds harsh.");
            case "Treble":   return L.T("Treble：シンバルやハイハットのシャリッとした響き、弦の艶、サ行の音。上げると華やかに、下げると耳あたりがやわらかくなります。",
                                        "Treble: The shimmer of cymbals and hi-hats, the sheen of strings, \"s\" sounds. Up for sparkle, down for a softer sound.");
        }
        return "";
    }

    // 選んでいるつまみの下に出す、今の値で何が起きるかの一言（例: 「少し厚みが出る」）
    //   0.5 dB 未満のときは、そのつまみの役割を出す。2 dB 未満は「少し」、6 dB 以上は「かなり」を付ける
    //   付けると幅に収まらないときは、程度の言葉を省く
    static string EffectText(Band b, float v)
    {
        if (Math.Abs(v) < 0.5f)
            switch (b.Name)
            {
                case "Sub":      return L.T("体に響く重低音", "Deep rumble");
                case "Bass":     return L.T("低音の厚み・迫力", "Low-end weight");
                case "Low-Mid":  return L.T("温かみ・こもり", "Warmth / mud");
                case "Mid":      return L.T("声・楽器の中心", "Vocal body");
                case "High-Mid": return L.T("輪郭・刺さり", "Detail / bite");
                case "Treble":   return L.T("明るさ・キラキラ感", "Brightness / air");
                default: return "";
            }
        bool up = v > 0;
        string s;
        switch (b.Name)
        {
            case "Sub":      s = up ? L.T("重低音が響く", "Deeper rumble")   : L.T("重低音を抑える", "Less rumble"); break;
            case "Bass":     s = up ? L.T("厚みが出る", "Fuller lows")       : L.T("軽くなる", "Lighter lows"); break;
            case "Low-Mid":  s = up ? L.T("温かみが増す", "Warmer")          : L.T("こもりが取れる", "Less muddy"); break;
            case "Mid":      s = up ? L.T("声が前に出る", "Closer vocals")  : L.T("声が引っ込む", "Softer vocals"); break;
            case "High-Mid": s = up ? L.T("輪郭がくっきり", "Sharper detail") : L.T("刺さりが和らぐ", "Less harsh"); break;
            case "Treble":   s = up ? L.T("明るくなる", "Brighter")          : L.T("落ち着く", "Smoother"); break;
            default: return "";
        }
        float a = Math.Abs(v);
        string adv = a < 2f ? L.T("少し", "Slightly ") : a >= 6f ? L.T("かなり", "Much ") : "";
        if (adv.Length == 0) return s;
        string full = adv + (L.Ja ? s : char.ToLowerInvariant(s[0]) + s.Substring(1));
        using (Font f = new Font("Segoe UI", 9f))
            if (TextRenderer.MeasureText(full, f).Width > Dpi.S(103)) return s;
        return full;
    }

    void ScheduleSave() { if (loading) return; saveTimer.Stop(); saveTimer.Start(); }

    static string FindConfigDir()
    {
        try
        {
            using (RegistryKey k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\EqualizerAPO"))
            {
                if (k != null)
                {
                    string p = k.GetValue("ConfigPath") as string;
                    if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) return p;
                }
            }
        }
        catch { }
        return @"C:\Program Files\EqualizerAPO\config";
    }

    // 前回の値を knobeq.txt の先頭コメントから復元
    //   書式: "# state: Treble=0.0 ... Sub=0.0 3:Treble=0.0 3:Mid=0.0 3:Bass=0.0 mode=6 layout=v on"
    //   "3:" が付いたものが 3 ノブモードの値、付いていないものが 6 ノブモードの値
    void Load_()
    {
        loading = true;
        try
        {
            if (File.Exists(eqFile))
            {
                foreach (string line in File.ReadAllLines(eqFile))
                {
                    if (!line.StartsWith("# state:")) continue;
                    threeMode = false; // mode= が無い古い形式は 6 ノブ扱い
                    bool hasThree = false;
                    string[] p = line.Substring(8).Trim().Split(' ');
                    if (p.Length == 0) continue;
                    foreach (string kv in p)
                    {
                        int eq = kv.IndexOf('=');
                        if (eq < 0) continue;
                        if (kv.StartsWith("mode=")) { threeMode = kv == "mode=3"; continue; }
                        if (kv.StartsWith("layout=")) { horizontal = kv == "layout=h"; continue; }
                        if (kv.StartsWith("enh=")) { enhSlider.Value = (int)Parse(kv.Substring(4)); continue; }
                        if (kv.StartsWith("enhon=")) { enhBox.Checked = kv == "enhon=1"; continue; }
                        if (kv.StartsWith("enhtype="))
                        {
                            int t = Array.IndexOf(Enhancer.StyleIds, kv.Substring(8));
                            if (t >= 0) { Enhancer.Style = t; UpdateEnhancerStyleText(); }
                            continue;
                        }
                        bool three = kv.StartsWith("3:");
                        string name = kv.Substring(three ? 2 : 0, eq - (three ? 2 : 0));
                        Band b = Find(name);
                        if (b == null) continue;
                        float v = Math.Max(Knob.Min, Math.Min(Knob.Max, Parse(kv.Substring(eq + 1))));
                        if (three) { b.Value3 = v; hasThree = true; } else b.Value6 = v;
                    }
                    // 値が 1 組しか無い古い形式では、3 ノブにも同じ値を使う
                    if (!hasThree) foreach (Band b in bands) b.Value3 = b.Value6;
                    onBox.Checked = p[p.Length - 1] != "off";
                }
            }
        }
        catch { }
        ShowModeValues();
        UpdateEnhancer();
        loading = false;
    }

    // config.txt に "Include: knobeq.txt" が無ければ追加（初回のみバックアップを作成）
    void EnsureInclude()
    {
        string cfg = Path.Combine(configDir, "config.txt");
        try
        {
            string[] lines = File.Exists(cfg) ? File.ReadAllLines(cfg) : new string[0];
            foreach (string l in lines)
                if (l.Trim().Equals("Include: knobeq.txt", StringComparison.OrdinalIgnoreCase)) return;

            string backup = cfg + ".knobeq-backup";
            if (File.Exists(cfg) && !File.Exists(backup)) File.Copy(cfg, backup);

            // peace.txt の直後に挿入（HeSuVi などより前に置く）。無ければ末尾に追加。
            StringBuilder sb = new StringBuilder();
            bool inserted = false;
            foreach (string l in lines)
            {
                sb.AppendLine(l);
                if (!inserted && l.Trim().Equals("Include: peace.txt", StringComparison.OrdinalIgnoreCase))
                {
                    sb.AppendLine("Include: knobeq.txt");
                    inserted = true;
                }
            }
            if (!inserted) { sb.AppendLine(); sb.AppendLine("Include: knobeq.txt"); }
            File.WriteAllText(cfg, sb.ToString(), new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            MessageBox.Show(L.T("config.txt を更新できませんでした:\n", "Couldn't update config.txt:\n") + ex.Message, Text);
        }
    }

    // ブーストした分だけ全体を下げて音割れ（クリップ）を防ぐ。
    // つまみ同士の重なりも含めた補正カーブの最大値を、0.1 dB 単位で切り上げて下げる
    float Preamp()
    {
        double peak = graph.PeakBoostDb();
        // サウンドエンハンサーの左右の広がりの分は下げない（オン／オフで音量が変わりすぎないように）。
        // 片側だけに大きく鳴る音はまれなので、音割れはほぼ起きない
        return -(float)(Math.Ceiling(peak * 10 - 1e-6) / 10) + 0f; // + 0f で "-0.0" 表示を避ける
    }

    // 聞こえる大きさの目安 (dB)。Preamp で下げた量だけでなく、持ち上げた帯域で大きく聞こえる分も足す。
    // Preamp の分をそのまま戻すと、持ち上げた低音・高音の分だけ元より大きく聞こえてしまうため
    //   補正カーブ: 音楽はおおよそどのオクターブにも同じくらいのエネルギーがある（ピンクノイズに近い）とみて、
    //              20 Hz〜20 kHz を対数で均等に取ったエネルギーの平均
    //   左右の広がり: 左右の差の成分が真ん中の成分の 1/10 (-10 dB) くらいの曲とみて、その分のエネルギーの増え方
    float HeardLevel()
    {
        if (!onBox.Checked) return 0f;
        double level = Preamp() + graph.MeanDb();
        if (EnhancerActive)
        {
            double w = Enhancer.Width(enhSlider.Value), side = 0.1;
            level += 10 * Math.Log10((1 + side * (1 + 2 * w) * (1 + 2 * w)) / (1 + side));
        }
        return (float)level;
    }

    bool EnhancerActive { get { return enhBox.Checked && enhSlider.Value > 0; } }

    // Equalizer APO の 1 行（例: "Filter: ON PK Fc 300 Hz Gain 2.0 dB Q 1.0"）
    static string FilterLine(Band b, float gain)
    {
        // Q を指定するシェルフは LSC / HSC と書く
        string type = b.ActiveFilter != "PK" && b.ActiveQ > 0 ? b.ActiveFilter + "C" : b.ActiveFilter;
        string line = "Filter: ON " + type + " Fc " + b.Freq + " Hz Gain " + Fmt(gain) + " dB";
        if (b.ActiveQ > 0) line += " Q " + b.ActiveQ.ToString("0.0##", CultureInfo.InvariantCulture);
        return line;
    }

    void Save()
    {
        bool on = onBox.Checked;
        StringBuilder state = new StringBuilder("# state:");
        foreach (Band b in bands) state.Append(" " + b.Name + "=" + Fmt(b.Value6));
        foreach (Band b in bands)
            if (b.InThree) state.Append(" 3:" + b.Name + "=" + Fmt(b.Value3));
        state.Append(threeMode ? " mode=3" : " mode=6");
        state.Append(horizontal ? " layout=h" : " layout=v");
        state.Append(" enh=" + enhSlider.Value + " enhon=" + (enhBox.Checked ? "1" : "0") + " enhtype=" + Enhancer.StyleIds[Enhancer.Style]);
        state.Append(on ? " on" : " off");

        StringBuilder sb = new StringBuilder();
        sb.AppendLine(L.T("# KnobEQ が自動生成するファイルです（手で編集しても上書きされます）", "# Generated by KnobEQ (manual edits will be overwritten)"));
        sb.AppendLine(state.ToString());
        if (on)
        {
            sb.AppendLine("Device: all");
            sb.AppendLine("Channel: all");
            sb.AppendLine("Preamp: " + Fmt(Preamp()) + " dB");
            // 低音から順に書く
            for (int i = bands.Length - 1; i >= 0; i--)
            {
                Band b = bands[i];
                if (!IsActive(b)) continue; // 3 ノブモードでは隠れているつまみを効かせない
                sb.AppendLine(FilterLine(b, b.Knob.Value));
            }
            if (EnhancerActive)
            {
                sb.AppendLine("# Sound Enhancer " + Enhancer.StyleIds[Enhancer.Style] + " " + enhSlider.Value);
                foreach (Band b in Enhancer.Bands) sb.AppendLine(FilterLine(b, Enhancer.Gain(b, enhSlider.Value)));
                sb.AppendLine(Enhancer.CopyLine(enhSlider.Value));
            }
        }
        try { File.WriteAllText(eqFile, sb.ToString(), new UTF8Encoding(false)); }
        catch (Exception ex) { Text = L.T("Knob EQ (保存エラー)", "Knob EQ (save error)"); Console.Error.WriteLine(ex.Message); }
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        L.Init();
        Dpi.Init();
        Application.Run(new MainForm());
    }
}
