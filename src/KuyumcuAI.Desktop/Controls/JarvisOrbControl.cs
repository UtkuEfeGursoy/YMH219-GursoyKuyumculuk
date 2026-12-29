using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using KuyumcuAI.Desktop.Services;
using KuyumcuAI.Desktop.Theme;

namespace KuyumcuAI.Desktop.Controls;

/// <summary>
/// Pure C# GDI+ double-buffered Obsidian &amp; Gold Arc-Reactor visualizer
/// reflecting Gürsoy Kuyumculuk NİSA voice engine state and live audio energy.
/// </summary>
public sealed class JarvisOrbControl : Control
{
    private static readonly Font FontCore = new("Segoe UI", 8.5f, FontStyle.Bold);
    private static readonly Font FontCoreMid = new("Segoe UI", 7.2f, FontStyle.Bold);
    private static readonly Font FontCoreCompact = new("Segoe UI", 6.2f, FontStyle.Bold);
    private static readonly Font FontCoreTiny = new("Segoe UI", 5.5f, FontStyle.Bold);
    private static readonly Font FontSub = new("Segoe UI", 7.6f, FontStyle.Regular);
    private static readonly Font FontSubCompact = new("Segoe UI", 6.4f, FontStyle.Regular);

    private System.Windows.Forms.Timer? _timer;
    private readonly Stopwatch _clock = new();
    private readonly Pen _outerPen = new(Color.FromArgb(165, AtelierTheme.Gold), 2.4f)
    {
        StartCap = LineCap.Round,
        EndCap = LineCap.Round
    };
    private readonly Pen _midPen = new(Color.FromArgb(115, AtelierTheme.Gold), 1.8f)
    {
        DashPattern = new[] { 4f, 3f }
    };
    private readonly SolidBrush _coreBrush = new(Color.FromArgb(20, 17, 13));
    private readonly Pen _coreBorderPen = new(AtelierTheme.Gold, 2.0f);
    private readonly StringFormat _centerFmt = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center,
        FormatFlags = StringFormatFlags.NoWrap
    };
    private readonly SolidBrush _mainBrush = new(AtelierTheme.Gold);
    private readonly SolidBrush _subBrush = new(AtelierTheme.InkSecondary);
    private long _lastElapsedTicks;
    private JarvisVoiceState _state = JarvisVoiceState.Idle;
    private float _targetLevel;
    private float _smoothedLevel;
    private float _angleA;
    private float _angleB;
    private bool _hovered;

    private float DpiScale => Math.Max(1f, DeviceDpi / 96f);

    public event Action? OrbClicked;

    public JarvisOrbControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        _timer = new System.Windows.Forms.Timer { Interval = 24 };
        _timer.Tick += (_, _) => StepFrame();
        _clock.Start();
        _lastElapsedTicks = _clock.ElapsedTicks;

        BackColor = AtelierTheme.SurfaceWhite;
        Cursor = Cursors.Hand;
        float scale = DpiScale;
        Size = new Size((int)MathF.Round(124f * scale), (int)MathF.Round(124f * scale));
        MinimumSize = new Size((int)MathF.Round(104f * scale), (int)MathF.Round(104f * scale));
    }

    public void SetState(JarvisVoiceState state)
    {
        if (IsDisposed || Disposing || _timer is null) return;
        _state = state;
        if (state == JarvisVoiceState.Idle)
        {
            _targetLevel = 0f;
            if (!_hovered)
                _timer.Stop();
        }
        else if (Visible && !_timer.Enabled)
        {
            _lastElapsedTicks = _clock.ElapsedTicks;
            _timer.Start();
        }
        Invalidate();
    }

    public void SetAudioLevel(float level)
    {
        if (IsDisposed || Disposing || _timer is null) return;
        _targetLevel = Math.Clamp(level, 0f, 1f);
        if (_targetLevel > 0.01f && Visible && !_timer.Enabled)
        {
            _lastElapsedTicks = _clock.ElapsedTicks;
            _timer.Start();
        }
    }

    private void StepFrame()
    {
        if (IsDisposed || Disposing || _timer is null) return;
        if (!Visible || !IsHandleCreated)
        {
            _timer.Stop();
            return;
        }

        long nowTicks = _clock.ElapsedTicks;
        float dt = (float)(nowTicks - _lastElapsedTicks) / Stopwatch.Frequency;
        _lastElapsedTicks = nowTicks;
        dt = Math.Clamp(dt, 0f, 0.1f);
        if (dt <= 0f) return;

        float smoothAlpha = 1f - MathF.Exp(-14f * dt);
        _smoothedLevel += (_targetLevel - _smoothedLevel) * smoothAlpha;

        float degPerSec = _state switch
        {
            JarvisVoiceState.Listening => 175f,
            JarvisVoiceState.Speaking => 130f,
            JarvisVoiceState.Thinking => 235f,
            JarvisVoiceState.DownloadingModel => 105f,
            JarvisVoiceState.StandbyWakeWord => 48f,
            _ => 30f
        };

        _angleA = (_angleA + degPerSec * dt) % 360f;
        _angleB = (_angleB - degPerSec * 0.65f * dt + 360f) % 360f;

        if (_state == JarvisVoiceState.Idle && !_hovered && _smoothedLevel < 0.01f)
            _timer.Stop();

        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (IsDisposed || Disposing || _timer is null) return;
        _hovered = true;
        if (Visible && !_timer.Enabled)
        {
            _lastElapsedTicks = _clock.ElapsedTicks;
            _timer.Start();
        }
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left)
            OrbClicked?.Invoke();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (IsDisposed || Disposing || _timer is null) return;
        if (Visible && (_state != JarvisVoiceState.Idle || _hovered))
        {
            if (!_timer.Enabled)
            {
                _lastElapsedTicks = _clock.ElapsedTicks;
                _timer.Start();
            }
        }
        else if (!Visible && _timer.Enabled)
        {
            _timer.Stop();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (IsDisposed || Width <= 0 || Height <= 0)
            return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(BackColor);

        float cx = Width * 0.5f;
        float cy = Height * 0.5f;
        float maxR = Math.Min(Width, Height) * 0.45f;

        Color accent = _state switch
        {
            JarvisVoiceState.Listening => AtelierTheme.Success,
            JarvisVoiceState.Speaking => AtelierTheme.GoldHover,
            JarvisVoiceState.Thinking => Color.FromArgb(245, 190, 68),
            JarvisVoiceState.DownloadingModel => AtelierTheme.Warning,
            JarvisVoiceState.StandbyWakeWord => Color.FromArgb(182, 162, 112),
            _ => _hovered ? AtelierTheme.GoldHover : AtelierTheme.Gold
        };

        // Ambient glow halo responsive to audio energy
        float glowR = maxR * (0.78f + _smoothedLevel * 0.24f);
        using (var haloPath = new GraphicsPath())
        {
            haloPath.AddEllipse(cx - glowR, cy - glowR, glowR * 2f, glowR * 2f);
            using var pgb = new PathGradientBrush(haloPath)
            {
                CenterColor = Color.FromArgb(_state == JarvisVoiceState.Idle ? 42 : 95, accent),
                SurroundColors = new[] { Color.FromArgb(0, accent) }
            };
            g.FillPath(pgb, haloPath);
        }

        // Outer rotating arc segments
        float outerR = maxR * 0.90f;
        var outerRect = new RectangleF(cx - outerR, cy - outerR, outerR * 2f, outerR * 2f);
        _outerPen.Color = Color.FromArgb(165, accent);
        g.DrawArc(_outerPen, outerRect, _angleA, 78f);
        g.DrawArc(_outerPen, outerRect, _angleA + 120f, 78f);
        g.DrawArc(_outerPen, outerRect, _angleA + 240f, 78f);

        // Inner counter-rotating precision ring
        float midR = maxR * (0.74f + _smoothedLevel * 0.06f);
        var midRect = new RectangleF(cx - midR, cy - midR, midR * 2f, midR * 2f);
        _midPen.Color = Color.FromArgb(115, accent);
        g.DrawArc(_midPen, midRect, _angleB, 360f);

        // Core obsidian disc with gold border (sized so "KONUŞUYOR" fits cleanly at 104px)
        float coreR = maxR * (0.58f + _smoothedLevel * 0.08f);
        var coreRect = new RectangleF(cx - coreR, cy - coreR, coreR * 2f, coreR * 2f);
        g.FillEllipse(_coreBrush, coreRect);
        _coreBorderPen.Color = accent;
        _coreBorderPen.Width = _state == JarvisVoiceState.Idle ? 2.0f : 2.8f;
        g.DrawEllipse(_coreBorderPen, coreRect);

        // Center label
        string mainText = _state switch
        {
            JarvisVoiceState.Listening => "DİNLİYOR",
            JarvisVoiceState.Speaking => "KONUŞUYOR",
            JarvisVoiceState.Thinking => "İŞLİYOR",
            JarvisVoiceState.DownloadingModel => "MODEL",
            JarvisVoiceState.StandbyWakeWord => "NİSA",
            _ => "NİSA"
        };
        string subText = _state switch
        {
            JarvisVoiceState.Listening => "Durdur",
            JarvisVoiceState.StandbyWakeWord => "Hey Nisa",
            _ => "Konuş"
        };

        float maxTextW = Math.Max(20f, coreR * 1.84f);
        Font mainFont = SelectFittingFont(mainText, maxTextW, FontCore, FontCoreMid, FontCoreCompact, FontCoreTiny);
        Font subFont = coreR < 29f ? FontSubCompact : FontSub;

        float scale = DpiScale;
        _mainBrush.Color = accent;
        g.DrawString(mainText, mainFont, _mainBrush, new RectangleF(cx - coreR, cy - 11f * scale, coreR * 2f, 16f * scale), _centerFmt);
        g.DrawString(subText, subFont, _subBrush, new RectangleF(cx - coreR, cy + 4f * scale, coreR * 2f, 14f * scale), _centerFmt);
    }

    private static Font SelectFittingFont(string text, float maxWidth, params Font[] candidates)
    {
        foreach (var font in candidates)
        {
            var measured = TextRenderer.MeasureText(
                text,
                font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            if (measured.Width <= maxWidth)
                return font;
        }
        return candidates[^1];
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _clock.Stop();
            _timer?.Stop();
            _timer?.Dispose();
            _timer = null;
            _outerPen.Dispose();
            _midPen.Dispose();
            _coreBrush.Dispose();
            _coreBorderPen.Dispose();
            _centerFmt.Dispose();
            _mainBrush.Dispose();
            _subBrush.Dispose();
        }
        base.Dispose(disposing);
    }
}
