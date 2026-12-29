using System.Diagnostics;
using System.Drawing.Drawing2D;
using KuyumcuAI.Desktop.Theme;

namespace KuyumcuAI.Desktop.Controls;

public record ShowcasePreset(string Id, string Label, decimal Gram, string Detail);

public sealed class GoldShowcaseControl : UserControl
{
    private sealed class ShowcaseCategory
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public required string Subtitle { get; set; }
        public required string Badge { get; init; }
        public required Color MetalColor { get; init; }
        public required List<ShowcasePreset> Presets { get; init; }
    }

    private sealed class StagePiece
    {
        public required string CategoryId;
        public required Color MetalColor;
        public float X;
        public float Y;
        public float Vx;
        public float Scale = 1f;
        public float ScaleV;
        public float Opacity = 1f;
        public string Mode = "enter"; // enter, rest, exit
        public float Gleam;           // 0..1 diagonal specular sweep
        public float SparklePhase;
        public float PulseScale;
        public float PulseV;
    }

    private sealed class ShimmerMote
    {
        public float X, Y, Vx, Vy, Radius, Life, MaxLife;
        public Color Col;
    }

    private sealed class AmbientMote
    {
        public float NormX, NormY, DriftX, DriftY, Radius, Phase, AlphaMax;
    }

    private sealed class HaloRipple
    {
        public float X, Y, Age, MaxAge;
    }

    private static readonly Font FontHdr = new("Segoe UI", 8.5f, FontStyle.Bold);
    private static readonly Font FontCatTitleCompact = new("Segoe UI", 9.5f, FontStyle.Bold);
    private static readonly Font FontCatTitle = new("Segoe UI", 10.5f, FontStyle.Bold);
    private static readonly Font FontCatSubCompact = new("Segoe UI", 7.8f, FontStyle.Regular);
    private static readonly Font FontCatSub = new("Segoe UI", 8.5f, FontStyle.Regular);
    private static readonly Font FontBadgeCompact = new("Segoe UI", 7.0f, FontStyle.Bold);
    private static readonly Font FontBadge = new("Segoe UI", 7.5f, FontStyle.Bold);
    private static readonly Font FontPresetLblCompact = new("Segoe UI", 8.4f, FontStyle.Bold);
    private static readonly Font FontPresetLbl = new("Segoe UI", 9.3f, FontStyle.Bold);
    private static readonly Font FontPresetDetCompact = new("Segoe UI", 6.8f, FontStyle.Regular);
    private static readonly Font FontPresetDet = new("Segoe UI", 7.4f, FontStyle.Regular);
    private static readonly Font FontInfo = new("Segoe UI", 8.8f, FontStyle.Bold);
    private static readonly Font FontStampFine = new("Segoe UI", 7.2f, FontStyle.Bold);
    private static readonly Font FontStamp999 = new("Segoe UI", 12.5f, FontStyle.Bold);
    private static readonly Font FontStampKarat = new("Segoe UI", 7.8f, FontStyle.Bold);
    private static readonly Font FontCoinMid = new("Segoe UI", 11.5f, FontStyle.Bold);
    private static readonly Font FontCoinBot = new("Segoe UI", 6.5f, FontStyle.Bold);

    private readonly List<ShowcaseCategory> _categories;
    private readonly List<Rectangle> _catRects = new();
    private readonly List<Rectangle> _presetRects = new();
    private readonly List<StagePiece> _pieces = new();
    private readonly List<ShimmerMote> _motes = new();
    private readonly List<HaloRipple> _halos = new();
    private readonly List<AmbientMote> _ambientMotes = new();

    private readonly float[] _catHoverAlpha;
    private readonly float[] _presetHoverAlpha = new float[4];

    private readonly System.Windows.Forms.Timer _animTimer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private long _lastTick;

    // Cached layout metrics (mutated outside OnPaint in RecalculateLayout)
    private Rectangle _leftRect;
    private Rectangle _stageRect;
    private bool _compactLayout;
    private bool _ultraCompactCat;
    private bool _compactCat;
    private int _hdrH;
    private int _catTopStart;
    private int _catH;
    private int _catGap;
    private int _presetsHeaderH;
    private int _presetsTop;
    private int _chipH;
    private int _actualChipH;
    private int _chipW;

    // Cached hot-path GDI+ objects (disposed in Dispose)
    private readonly SolidBrush _bgBrush = new(AtelierTheme.SurfaceWhite);
    private readonly Pen _borderPen = new(AtelierTheme.BorderSubtle, 1.2f);
    private readonly Pen _focusPen = new(AtelierTheme.GoldHover, 1.8f);
    private readonly SolidBrush _hdrBrush = new(AtelierTheme.GoldHover);
    private readonly SolidBrush _barBrush = new(AtelierTheme.GoldHover);
    private readonly Pen _pillPen = new(AtelierTheme.Gold, 1.5f);
    private readonly SolidBrush _badgeActiveBrush = new(AtelierTheme.Gold);
    private readonly SolidBrush _badgeActiveTextBrush = new(Color.FromArgb(12, 10, 6));
    private readonly Pen _stageBorderPen = new(AtelierTheme.BorderSubtle, 1.2f);
    private readonly SolidBrush _stageBadgeBgBrush = new(Color.FromArgb(225, 32, 25, 12));
    private readonly Pen _stageBadgePen = new(AtelierTheme.Gold, 1f);
    private readonly SolidBrush _stageBadgeTextBrush = new(AtelierTheme.GoldHover);
    private readonly SolidBrush _stageInfoBgBrush = new(Color.FromArgb(220, 18, 15, 10));
    private readonly Pen _stageInfoPen = new(Color.FromArgb(145, AtelierTheme.Gold), 1.1f);
    private readonly SolidBrush _stageInfoTextBrush = new(AtelierTheme.InkPrimary);
    private readonly Pen _haloBasePen = new(Color.FromArgb(170, 229, 193, 88), 1.6f);
    private readonly StringFormat _ellipsisFmt = new()
    {
        Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.NoWrap,
        LineAlignment = StringAlignment.Center
    };
    private readonly StringFormat _centerEllipsisFmt = new()
    {
        Alignment = StringAlignment.Center,
        LineAlignment = StringAlignment.Center,
        Trimming = StringTrimming.EllipsisCharacter,
        FormatFlags = StringFormatFlags.NoWrap
    };

    private string _selectedId = "burma";
    private string _activePresetId = "burma-20";
    private int _hoveredCatIdx = -1;
    private int _hoveredPresetIdx = -1;
    private float _ambientPhase;

    // Spring-animated active category pill Y
    private float _pillY;
    private float _pillV;
    private float _pillTargetY;
    private bool _pillInitialized;

    private float DpiScale => Math.Max(1f, DeviceDpi / 96f);
    private int S(int px) => (int)MathF.Round(px * DpiScale);
    private float Sf(float px) => px * DpiScale;

    public event Action<string>? CategoryChanged;
    public event Action<string, string, string, decimal>? PresetSelected;

    public GoldShowcaseControl()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.Selectable,
            true);
        TabStop = true;
        _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _animTimer.Tick += (_, _) => StepSimulation();
        Cursor = Cursors.Hand;
        BackColor = AtelierTheme.SurfaceWhite;

        _categories = new List<ShowcaseCategory>
        {
            new()
            {
                Id = "burma",
                Name = "Burma Bilezik",
                Subtitle = "22 Ayar · Canlı kur bekleniyor",
                Badge = "22K · 916",
                MetalColor = Color.FromArgb(228, 178, 44),
                Presets = new()
                {
                    new("burma-15", "15 gr", 15m, "İkili Burma"),
                    new("burma-20", "20 gr", 20m, "Klasik Adana"),
                    new("burma-25", "25 gr", 25m, "Üçlü Burma"),
                    new("burma-30", "30 gr", 30m, "Trabzon Hasır")
                }
            },
            new()
            {
                Id = "kulce",
                Name = "Külçe & Gram",
                Subtitle = "24 Ayar · Canlı kur bekleniyor",
                Badge = "24K · HAS",
                MetalColor = Color.FromArgb(250, 204, 52),
                Presets = new()
                {
                    new("kulce-1", "1 gr", 1m, "Gram Altın"),
                    new("kulce-5", "5 gr", 5m, "Külçe 995"),
                    new("kulce-10", "10 gr", 10m, "Külçe 995"),
                    new("kulce-50", "50 gr", 50m, "Yatırım 999.9")
                }
            },
            new()
            {
                Id = "sarrafiye",
                Name = "Sarrafiye",
                Subtitle = "Çeyrek · Canlı kur bekleniyor",
                Badge = "DARPHANE",
                MetalColor = Color.FromArgb(234, 184, 48),
                Presets = new()
                {
                    new("ceyrek", "Çeyrek", 1.75m, "1.75 gr"),
                    new("yarim", "Yarım", 3.50m, "3.50 gr"),
                    new("tam", "Tam", 7.00m, "7.00 gr"),
                    new("ata", "Ata Lira", 7.21m, "7.21 gr")
                }
            },
            new()
            {
                Id = "taki14",
                Name = "14 Ayar Takı",
                Subtitle = "585 Milyem · Canlı kur bekleniyor",
                Badge = "14K · 585",
                MetalColor = Color.FromArgb(224, 178, 108),
                Presets = new()
                {
                    new("taki-3", "3.5 gr", 3.5m, "Tektaş Yüzük"),
                    new("taki-6", "6.0 gr", 6.0m, "Dorika Kolye"),
                    new("taki-12", "12.0 gr", 12.0m, "Kelepçe"),
                    new("taki-18", "18.0 gr", 18.0m, "Gerdanlık")
                }
            },
            new()
            {
                Id = "hurda",
                Name = "Hurda / Bozdurma",
                Subtitle = "Has Alış · Canlı kur bekleniyor",
                Badge = "TAKAS / ALIM",
                MetalColor = Color.FromArgb(240, 146, 44),
                Presets = new()
                {
                    new("hurda-14", "14K Hurda", 10m, "585 Milyem"),
                    new("hurda-18", "18K Hurda", 10m, "750 Milyem"),
                    new("hurda-22", "22K Hurda", 20m, "916 Milyem"),
                    new("hurda-8", "8K Hurda", 10m, "333 Milyem")
                }
            }
        };

        _catHoverAlpha = new float[_categories.Count];

        // 8 subtle bokeh background motes
        for (int i = 0; i < 8; i++)
        {
            _ambientMotes.Add(new AmbientMote
            {
                NormX = 0.14f + (i * 0.11f) % 0.72f,
                NormY = 0.18f + ((i * 0.23f) % 0.56f),
                DriftX = (i % 2 == 0 ? 1f : -1f) * (0.008f + (i % 3) * 0.004f),
                DriftY = -(0.010f + (i % 4) * 0.004f),
                Radius = 1.6f + (i % 3) * 0.9f,
                Phase = i * 0.85f,
                AlphaMax = 28f + (i % 3) * 14f
            });
        }

        MinimumSize = new Size(440, 240);
        RecalculateLayout();
        SpawnPiece("burma", immediate: true);
        _lastTick = _clock.ElapsedTicks;
        _animTimer.Start();
    }

    public void UpdateLivePrices(decimal hasSell, decimal hasBuy, decimal ayar22Sell, decimal ayar14Sell, decimal ceyrekSell)
    {
        _categories[0].Subtitle = ayar22Sell > 0m ? $"22 Ayar · {ayar22Sell:N2} ₺/gr" : "22 Ayar · Canlı kur bekleniyor";
        _categories[1].Subtitle = hasSell > 0m ? $"24 Ayar · {hasSell:N2} ₺/gr" : "24 Ayar · Canlı kur bekleniyor";
        _categories[2].Subtitle = ceyrekSell > 0m ? $"Çeyrek · {ceyrekSell:N2} ₺" : "Çeyrek · Canlı kur bekleniyor";
        _categories[3].Subtitle = ayar14Sell > 0m ? $"585 Milyem · {ayar14Sell:N2} ₺/gr" : "585 Milyem · Canlı kur bekleniyor";
        _categories[4].Subtitle = hasBuy > 0m ? $"Has Alış · {hasBuy:N2} ₺/gr" : "Has Alış · Canlı kur bekleniyor";
        EnsureAnimating();
        Invalidate(GetLeftPanelRect());
    }

    public void SelectCategory(string categoryId, bool raiseEvent = false)
    {
        if (_selectedId == categoryId) return;
        var cat = _categories.FirstOrDefault(c => c.Id == categoryId);
        if (cat is null) return;

        _selectedId = categoryId;
        _activePresetId = cat.Presets[0].Id;
        if (cat.Id == "burma" && cat.Presets.Count > 1) _activePresetId = cat.Presets[1].Id;

        RecalculateLayout();
        SpawnPiece(categoryId, immediate: false);
        EnsureAnimating();
        Invalidate();

        if (raiseEvent)
            CategoryChanged?.Invoke(categoryId);
    }

    private void SpawnPiece(string categoryId, bool immediate)
    {
        var cat = _categories.First(c => c.Id == categoryId);

        foreach (var existing in _pieces)
        {
            if (existing.Mode != "exit")
            {
                existing.Mode = "exit";
            }
        }

        var stage = GetStageRect();
        float cx = stage.Width * 0.5f;
        float floorY = stage.Height * 0.72f;

        _pieces.Add(new StagePiece
        {
            CategoryId = categoryId,
            MetalColor = cat.MetalColor,
            X = immediate ? cx : stage.Width * 1.12f,
            Y = floorY,
            Vx = 0f,
            Scale = immediate ? 1f : 0.86f,
            ScaleV = 0f,
            Opacity = immediate ? 1f : 0f,
            Mode = immediate ? "rest" : "enter",
            Gleam = immediate ? 1f : 0f,
            SparklePhase = 0f,
            PulseScale = 0f,
            PulseV = 0f
        });

        if (_pieces.Count > 3)
            _pieces.RemoveRange(0, _pieces.Count - 3);

        if (!immediate)
            EnsureAnimating();
    }

    private void EnsureAnimating()
    {
        if (_animTimer is null || IsDisposed || Disposing || !Visible || FindForm()?.WindowState == FormWindowState.Minimized) return;
        _lastTick = _clock.ElapsedTicks;
        if (!_animTimer.Enabled)
            _animTimer.Start();
    }

    private void StepSimulation()
    {
        if (_animTimer is null || IsDisposed || Disposing) return;
        if (!Visible || !IsHandleCreated || FindForm()?.WindowState == FormWindowState.Minimized)
        {
            _lastTick = _clock.ElapsedTicks;
            _animTimer.Stop();
            return;
        }

        long nowTicks = _clock.ElapsedTicks;
        float dt = Math.Min(1f / 30f, (float)(nowTicks - _lastTick) / Stopwatch.Frequency);
        _lastTick = nowTicks;
        if (dt <= 0f) return;

        var stage = GetStageRect();
        float cx = stage.Width * 0.5f;
        float floorY = stage.Height * 0.72f;
        _ambientPhase = (_ambientPhase + dt * 1.6f) % (MathF.PI * 2f);

        // Smooth category & preset hover lerp
        bool leftDirty = false;
        for (int i = 0; i < _catHoverAlpha.Length; i++)
        {
            float target = (i == _hoveredCatIdx && _categories[i].Id != _selectedId) ? 1f : 0f;
            float next = _catHoverAlpha[i] + (target - _catHoverAlpha[i]) * Math.Min(1f, dt * 12f);
            if (Math.Abs(next - _catHoverAlpha[i]) > 0.0005f) leftDirty = true;
            _catHoverAlpha[i] = next;
        }
        for (int i = 0; i < _presetHoverAlpha.Length; i++)
        {
            float target = (i == _hoveredPresetIdx) ? 1f : 0f;
            float next = _presetHoverAlpha[i] + (target - _presetHoverAlpha[i]) * Math.Min(1f, dt * 12f);
            if (Math.Abs(next - _presetHoverAlpha[i]) > 0.0005f) leftDirty = true;
            _presetHoverAlpha[i] = next;
        }

        // Critically damped spring pill Y (stiffness 340, damping 28)
        if (_pillInitialized)
        {
            float prevY = _pillY;
            float ay = -340f * (_pillY - _pillTargetY) - 28f * _pillV;
            _pillV += ay * dt;
            _pillY += _pillV * dt;
            if (Math.Abs(_pillY - prevY) > 0.02f || Math.Abs(_pillV) >= 2f) leftDirty = true;
        }

        // Update subtle ambient bokeh motes
        bool stageDirty = _motes.Count > 0 || _halos.Count > 0;
        foreach (var am in _ambientMotes)
        {
            am.NormX += am.DriftX * dt;
            am.NormY += am.DriftY * dt;
            am.Phase += dt * 1.4f;
            if (am.NormY < 0.08f)
            {
                am.NormY = 0.85f;
                am.NormX = 0.14f + (am.NormX + 0.37f) % 0.72f;
            }
            if (am.NormX < 0.08f || am.NormX > 0.92f)
                am.DriftX = -am.DriftX;
        }

        // Step pieces (luxury choreography)
        for (int i = _pieces.Count - 1; i >= 0; i--)
        {
            var p = _pieces[i];
            p.Y = floorY;
            p.SparklePhase = (p.SparklePhase + dt * 2.4f) % (MathF.PI * 2f);

            // Preset pulse spring
            float ap = -240f * p.PulseScale - 20f * p.PulseV;
            p.PulseV += ap * dt;
            p.PulseScale += p.PulseV * dt;

            if (p.Mode != "rest" || p.Gleam < 1f || Math.Abs(p.PulseScale) >= 0.002f || Math.Abs(p.PulseV) >= 0.02f)
                stageDirty = true;

            if (p.Mode == "exit")
            {
                float exitTargetX = -stage.Width * 0.20f;
                p.X += (exitTargetX - p.X) * Math.Min(1f, dt * 9.5f);
                p.Scale += (0.84f - p.Scale) * Math.Min(1f, dt * 10f);
                p.Opacity = Math.Max(0f, p.Opacity - dt / 0.26f);
                if (p.Opacity <= 0.02f)
                {
                    _pieces.RemoveAt(i);
                    continue;
                }
            }
            else if (p.Mode == "enter")
            {
                float ax = -190f * (p.X - cx) - 22f * p.Vx;
                p.Vx += ax * dt;
                p.X += p.Vx * dt;

                float aScale = -220f * (p.Scale - 1.0f) - 22f * p.ScaleV;
                p.ScaleV += aScale * dt;
                p.Scale += p.ScaleV * dt;

                p.Opacity = Math.Min(1f, p.Opacity + dt / 0.24f);

                if (Math.Abs(p.X - cx) < 18f && p.Gleam < 1f)
                    p.Gleam = Math.Min(1f, p.Gleam + dt / 0.75f);

                if (Math.Abs(p.X - cx) < 0.5f && Math.Abs(p.Vx) < 4f && Math.Abs(p.Scale - 1f) < 0.005f && p.Opacity >= 0.99f)
                {
                    p.X = cx;
                    p.Vx = 0f;
                    p.Scale = 1f;
                    p.ScaleV = 0f;
                    p.Opacity = 1f;
                    p.Mode = "rest";
                }
            }
            else // rest
            {
                p.X = cx;
                p.Opacity = 1f;
                if (p.Gleam < 1f)
                    p.Gleam = Math.Min(1f, p.Gleam + dt / 0.75f);
            }
        }

        // Step delicate shimmer motes (from preset click or crucible embers)
        for (int i = _motes.Count - 1; i >= 0; i--)
        {
            var m = _motes[i];
            m.X += m.Vx * dt;
            m.Y += m.Vy * dt;
            m.Vx *= MathF.Exp(-2.2f * dt);
            m.Life -= dt;
            if (m.Life <= 0f)
                _motes.RemoveAt(i);
        }

        // Step expanding golden halo rings
        for (int i = _halos.Count - 1; i >= 0; i--)
        {
            _halos[i].Age += dt;
            if (_halos[i].Age >= _halos[i].MaxAge)
                _halos.RemoveAt(i);
        }

        bool allSettled = _motes.Count == 0 && _halos.Count == 0;
        if (allSettled)
        {
            if (_pillInitialized && (Math.Abs(_pillY - _pillTargetY) >= 0.3f || Math.Abs(_pillV) >= 2f))
                allSettled = false;

            for (int i = 0; i < _catHoverAlpha.Length && allSettled; i++)
            {
                float target = (i == _hoveredCatIdx && _categories[i].Id != _selectedId) ? 1f : 0f;
                if (Math.Abs(_catHoverAlpha[i] - target) >= 0.01f) allSettled = false;
            }
            for (int i = 0; i < _presetHoverAlpha.Length && allSettled; i++)
            {
                float target = (i == _hoveredPresetIdx) ? 1f : 0f;
                if (Math.Abs(_presetHoverAlpha[i] - target) >= 0.01f) allSettled = false;
            }
            foreach (var p in _pieces)
            {
                if (p.Mode != "rest" || p.Gleam < 1f || Math.Abs(p.PulseScale) >= 0.002f || Math.Abs(p.PulseV) >= 0.02f)
                {
                    allSettled = false;
                    break;
                }
            }
        }

        if (leftDirty && stageDirty)
        {
            Invalidate(GetLeftPanelRect());
            Invalidate(GetStageRect());
        }
        else if (leftDirty)
        {
            Invalidate(GetLeftPanelRect());
        }
        else
        {
            Invalidate(GetStageRect());
        }

        if (allSettled)
        {
            if (_pillInitialized)
            {
                _pillY = _pillTargetY;
                _pillV = 0f;
            }
            for (int i = 0; i < _catHoverAlpha.Length; i++)
                _catHoverAlpha[i] = (i == _hoveredCatIdx && _categories[i].Id != _selectedId) ? 1f : 0f;
            for (int i = 0; i < _presetHoverAlpha.Length; i++)
                _presetHoverAlpha[i] = (i == _hoveredPresetIdx) ? 1f : 0f;
            foreach (var p in _pieces)
            {
                p.PulseScale = 0f;
                p.PulseV = 0f;
            }
            _animTimer.Stop();
        }
    }

    private Rectangle GetLeftPanelRect() => _leftRect;

    private Rectangle GetStageRect() => _stageRect;

    private void RecalculateLayout()
    {
        int pad = S(12);
        int leftW = Math.Clamp((int)(Width * 0.46f), S(260), S(430));
        _leftRect = new Rectangle(pad, pad, Math.Max(S(180), leftW - S(18)), Math.Max(S(140), Height - pad * 2));
        _stageRect = new Rectangle(leftW + S(4), pad, Math.Max(S(140), Width - leftW - S(16)), Math.Max(S(140), Height - pad * 2));

        var left = _leftRect;
        _compactLayout = left.Height < S(290);
        _hdrH = _compactLayout ? S(16) : S(22);
        _chipH = _compactLayout
            ? Math.Clamp((int)(left.Height * 0.145f), S(28), S(38))
            : Math.Clamp((int)(left.Height * 0.135f), S(38), S(46));
        _presetsHeaderH = _compactLayout ? S(14) : S(18);
        int presetsGap = _compactLayout ? S(4) : S(8);
        int bottomReserve = _compactLayout ? S(2) : S(4);
        _catTopStart = left.Y + _hdrH;
        int availForCats = Math.Max(
            _compactLayout ? S(115) : S(160),
            left.Height - _hdrH - _presetsHeaderH - _chipH - presetsGap - bottomReserve);
        _catGap = _compactLayout ? S(3) : S(5);
        int minCatH = _compactLayout ? S(24) : S(36);
        _catH = Math.Clamp((availForCats - _catGap * (_categories.Count - 1)) / _categories.Count, minCatH, S(56));
        _ultraCompactCat = _catH < S(34);
        _compactCat = _catH < S(44);

        _catRects.Clear();
        for (int i = 0; i < _categories.Count; i++)
        {
            _catRects.Add(new Rectangle(left.X, _catTopStart + i * (_catH + _catGap), left.Width, _catH));
        }

        int selectedIdx = _categories.FindIndex(c => c.Id == _selectedId);
        if (selectedIdx < 0) selectedIdx = 0;
        _pillTargetY = _catTopStart + selectedIdx * (_catH + _catGap);
        if (!_pillInitialized)
        {
            _pillY = _pillTargetY;
            _pillInitialized = true;
        }

        _presetsTop = _catTopStart + _categories.Count * (_catH + _catGap) + presetsGap;
        int chipY = _presetsTop + _presetsHeaderH;
        int chipGap = S(6);
        _chipW = Math.Max(S(46), (left.Width - chipGap * 3) / 4);
        _actualChipH = Math.Max(S(22), Math.Min(_chipH, left.Bottom - chipY));
        int totalChipsW = _chipW * 4 + chipGap * 3;
        int chipStartX = left.X + Math.Max(0, (left.Width - totalChipsW) / 2);

        _presetRects.Clear();
        var activeCat = _categories[selectedIdx];
        for (int i = 0; i < activeCat.Presets.Count; i++)
        {
            _presetRects.Add(new Rectangle(chipStartX + i * (_chipW + chipGap), chipY, _chipW, _actualChipH));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_categories is null || _categories.Count == 0 || _catHoverAlpha is null)
        {
            base.OnPaint(e);
            return;
        }

        try
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            g.FillRectangle(_bgBrush, ClientRectangle);
            g.DrawRectangle(Focused ? _focusPen : _borderPen, 0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));

            if (Width < 40 || Height < 40) return;

            if (_catRects.Count != _categories.Count || _presetRects.Count == 0)
                RecalculateLayout();

            DrawCategoryMenu(g);
            DrawStage(g);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    private void DrawCategoryMenu(Graphics g)
    {
        var left = GetLeftPanelRect();
        int selectedIdx = _categories.FindIndex(c => c.Id == _selectedId);
        if (selectedIdx < 0) selectedIdx = 0;

        bool compactLayout = _compactLayout;
        int hdrH = _hdrH;
        int catH = _catH;
        bool ultraCompactCat = _ultraCompactCat;
        bool compactCat = _compactCat;

        var hdrFont = compactLayout ? FontBadgeCompact : FontHdr;
        g.DrawString("1. ADIM · ALTIN KATEGORİSİ SEÇİN", hdrFont, _hdrBrush,
            new RectangleF(left.X + Sf(4), left.Y, left.Width - Sf(8), hdrH - Sf(2)), _ellipsisFmt);

        // Animated spring selection pill with subtle gold outer glow
        var pillRect = SafeRect(left.X, _pillY, left.Width, catH);
        var glowRect = SafeRect(left.X - Sf(1.5f), _pillY - Sf(1.5f), left.Width + Sf(3f), catH + Sf(3f));
        using (var glowPath = RoundedRect(glowRect, Sf(12)))
        using (var glowPen = new Pen(WithAlpha(48, AtelierTheme.GoldHover), Sf(3.0f)))
            g.DrawPath(glowPen, glowPath);

        using (var pillPath = RoundedRect(pillRect, Sf(11)))
        using (var pillBrush = new LinearGradientBrush(pillRect, Color.FromArgb(58, 44, 17), Color.FromArgb(26, 20, 10), LinearGradientMode.Horizontal))
        {
            g.FillPath(pillBrush, pillPath);
            g.DrawPath(_pillPen, pillPath);
        }

        using (var barPath = RoundedRect(new RectangleF(left.X + Sf(4), _pillY + (ultraCompactCat ? Sf(5) : Sf(7)), Sf(4), Math.Max(Sf(10), catH - (ultraCompactCat ? Sf(10) : Sf(14)))), Sf(2)))
            g.FillPath(_barBrush, barPath);

        var titleFont = compactCat ? FontCatTitleCompact : FontCatTitle;
        var subFont = compactCat ? FontCatSubCompact : FontCatSub;
        var badgeFont = (left.Width < S(285) || ultraCompactCat) ? FontBadgeCompact : FontBadge;

        for (int i = 0; i < _categories.Count; i++)
        {
            var cat = _categories[i];
            var r = _catRects[i];
            bool active = cat.Id == _selectedId;
            float hovAlpha = active ? 0f : _catHoverAlpha[i];

            if (hovAlpha > 0.02f)
            {
                var rSafe = SafeRect(r.X, r.Y, r.Width, r.Height);
                using var hovPath = RoundedRect(rSafe, Sf(11));
                int bgA = Math.Clamp((int)(hovAlpha * 230), 0, 255);
                int penA = Math.Clamp((int)(hovAlpha * 145), 0, 255);
                using var hovBrush = new LinearGradientBrush(rSafe, WithAlpha(bgA, 42, 34, 20), WithAlpha(bgA, 26, 22, 16), LinearGradientMode.Horizontal);
                using var hovPen = new Pen(WithAlpha(penA, AtelierTheme.Gold), 1.1f);
                g.FillPath(hovBrush, hovPath);
                g.DrawPath(hovPen, hovPath);
            }

            // Custom vector medallion icon on the left
            float iconSize = ultraCompactCat ? Sf(16f) : compactCat ? Sf(18f) : Sf(20f);
            float iconX = r.X + Sf(14f);
            float iconY = r.Y + (r.Height - iconSize) * 0.5f;
            DrawCategoryMiniIcon(g, cat.Id, new RectangleF(iconX, iconY, iconSize, iconSize), active, hovAlpha);

            float badgeH = ultraCompactCat ? Sf(16f) : Sf(20f);
            var badgeSize = g.MeasureString(cat.Badge, badgeFont);
            float badgeW = Math.Min(r.Width * 0.34f, badgeSize.Width + Sf(12f));
            var bRect = new RectangleF(r.Right - badgeW - Sf(10f), r.Y + (r.Height - badgeH) / 2f, badgeW, badgeH);
            using (var bPath = RoundedRect(bRect, ultraCompactCat ? Sf(5) : Sf(6)))
            {
                if (active)
                {
                    g.FillPath(_badgeActiveBrush, bPath);
                    g.DrawString(cat.Badge, badgeFont, _badgeActiveTextBrush, bRect, _centerEllipsisFmt);
                }
                else
                {
                    using var bBrush = new SolidBrush(BlendColor(Color.FromArgb(34, 29, 22), Color.FromArgb(56, 44, 22), hovAlpha));
                    using var bTextBrush = new SolidBrush(BlendColor(AtelierTheme.InkSecondary, AtelierTheme.GoldHover, hovAlpha));
                    g.FillPath(bBrush, bPath);
                    g.DrawString(cat.Badge, badgeFont, bTextBrush, bRect, _centerEllipsisFmt);
                }
            }

            float textX = iconX + iconSize + Sf(9f);
            float textW = Math.Max(Sf(54f), bRect.X - textX - Sf(8f));
            using var tBrush = new SolidBrush(active
                ? Color.FromArgb(255, 248, 224)
                : BlendColor(AtelierTheme.InkSecondary, AtelierTheme.InkPrimary, hovAlpha));
            using var sBrush = new SolidBrush(active
                ? AtelierTheme.GoldHover
                : BlendColor(Color.FromArgb(148, 138, 122), AtelierTheme.GoldDark, hovAlpha));

            if (ultraCompactCat)
            {
                g.DrawString(cat.Name, titleFont, tBrush, new RectangleF(textX, r.Y + Sf(1f), textW, r.Height - Sf(2f)), _ellipsisFmt);
            }
            else if (compactCat)
            {
                g.DrawString(cat.Name, titleFont, tBrush, new RectangleF(textX, r.Y + Sf(3f), textW, Sf(18f)), _ellipsisFmt);
                g.DrawString(cat.Subtitle, subFont, sBrush, new RectangleF(textX, r.Y + Sf(20f), textW, Sf(16f)), _ellipsisFmt);
            }
            else
            {
                g.DrawString(cat.Name, titleFont, tBrush, new RectangleF(textX, r.Y + Sf(6f), textW, Sf(20f)), _ellipsisFmt);
                g.DrawString(cat.Subtitle, subFont, sBrush, new RectangleF(textX, r.Y + Sf(26f), textW, Sf(18f)), _ellipsisFmt);
            }
        }

        // Quick Preset Chips at bottom of Left panel
        var activeCat = _categories[selectedIdx];
        g.DrawString("HIZLI SEPETE EKLE (Tek Tıkla Ekler)", hdrFont, _hdrBrush,
            new RectangleF(left.X + Sf(4), _presetsTop, left.Width - Sf(8), _presetsHeaderH), _ellipsisFmt);

        int actualChipH = _actualChipH;
        var pLblFont = (_chipW < S(76) || actualChipH < S(32)) ? FontPresetLblCompact : FontPresetLbl;
        var pDetFont = (_chipW < S(76) || actualChipH < S(32)) ? FontPresetDetCompact : FontPresetDet;

        for (int i = 0; i < activeCat.Presets.Count && i < _presetRects.Count; i++)
        {
            var pr = activeCat.Presets[i];
            var rect = _presetRects[i];

            bool isSelected = pr.Id == _activePresetId;
            float pHov = i < _presetHoverAlpha.Length ? _presetHoverAlpha[i] : 0f;

            using var path = RoundedRect(rect, Sf(9));
            if (isSelected)
            {
                using var bg = new LinearGradientBrush(rect, AtelierTheme.GoldHover, AtelierTheme.Gold, LinearGradientMode.Vertical);
                using var pen = new Pen(Focused ? Color.FromArgb(255, 250, 210) : Color.FromArgb(245, 224, 148), Focused ? 2.0f : 1.5f);
                g.FillPath(bg, path);
                g.DrawPath(pen, path);
            }
            else
            {
                var bgCol = BlendColor(AtelierTheme.SurfaceSoft, AtelierTheme.SidebarActive, pHov);
                var borderCol = BlendColor(AtelierTheme.BorderSubtle, AtelierTheme.Gold, pHov);
                using var bg = new SolidBrush(bgCol);
                using var pen = new Pen(borderCol, 1f + 0.3f * pHov);
                g.FillPath(bg, path);
                g.DrawPath(pen, path);
            }

            using var fBrush = new SolidBrush(isSelected
                ? Color.FromArgb(12, 10, 6)
                : BlendColor(AtelierTheme.InkPrimary, AtelierTheme.GoldHover, pHov));
            using var dBrush = new SolidBrush(isSelected
                ? Color.FromArgb(46, 32, 6)
                : BlendColor(AtelierTheme.InkSecondary, AtelierTheme.InkPrimary, pHov));
            if (actualChipH < S(28))
            {
                g.DrawString(pr.Label, pLblFont, fBrush,
                    new RectangleF(rect.X + Sf(2f), rect.Y + Sf(1f), rect.Width - Sf(4f), rect.Height - Sf(2f)), _centerEllipsisFmt);
            }
            else
            {
                float topPad = actualChipH < S(34) ? Sf(2f) : Sf(3f);
                float labelH = Math.Max(Sf(13f), actualChipH * 0.45f);
                g.DrawString(pr.Label, pLblFont, fBrush,
                    new RectangleF(rect.X + Sf(3f), rect.Y + topPad, rect.Width - Sf(6f), labelH), _centerEllipsisFmt);
                g.DrawString(pr.Detail, pDetFont, dBrush,
                    new RectangleF(rect.X + Sf(3f), rect.Y + topPad + labelH - Sf(1f), rect.Width - Sf(6f), Math.Max(Sf(10f), actualChipH - labelH - topPad - Sf(1f))), _centerEllipsisFmt);
            }
        }
    }

    private static void DrawCategoryMiniIcon(Graphics g, string categoryId, RectangleF box, bool active, float hoverAlpha)
    {
        Color ringCol = active
            ? AtelierTheme.GoldHover
            : BlendColor(Color.FromArgb(160, 134, 78), AtelierTheme.Gold, hoverAlpha);
        Color accentCol = active
            ? Color.FromArgb(255, 248, 210)
            : BlendColor(AtelierTheme.InkSecondary, AtelierTheme.GoldHover, hoverAlpha);

        using var medBrush = new SolidBrush(active
            ? Color.FromArgb(70, 52, 16)
            : BlendColor(Color.FromArgb(28, 24, 18), Color.FromArgb(46, 36, 16), hoverAlpha));
        using var medPen = new Pen(Color.FromArgb(active ? 190 : 90, ringCol), 1f);
        g.FillEllipse(medBrush, box);
        g.DrawEllipse(medPen, box);

        float cx = box.X + box.Width * 0.5f;
        float cy = box.Y + box.Height * 0.5f;
        float r = box.Width * 0.30f;

        using var pen = new Pen(ringCol, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var hiPen = new Pen(accentCol, 1.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round };

        switch (categoryId)
        {
            case "burma":
                g.DrawEllipse(pen, cx - r * 1.15f, cy - r * 0.65f, r * 1.5f, r * 1.3f);
                g.DrawEllipse(hiPen, cx - r * 0.35f, cy - r * 0.65f, r * 1.5f, r * 1.3f);
                break;
            case "kulce":
                var barPts = new[]
                {
                    new PointF(cx - r * 1.0f, cy + r * 0.65f),
                    new PointF(cx - r * 0.65f, cy - r * 0.65f),
                    new PointF(cx + r * 0.95f, cy - r * 0.65f),
                    new PointF(cx + r * 0.65f, cy + r * 0.65f)
                };
                using (var bFill = new SolidBrush(Color.FromArgb(active ? 220 : 150, ringCol)))
                    g.FillPolygon(bFill, barPts);
                g.DrawPolygon(hiPen, barPts);
                break;
            case "sarrafiye":
                g.DrawEllipse(pen, cx - r * 0.95f, cy - r * 0.95f, r * 1.9f, r * 1.9f);
                g.DrawEllipse(hiPen, cx - r * 0.45f, cy - r * 0.45f, r * 0.9f, r * 0.9f);
                break;
            case "taki14":
                var dia = new[]
                {
                    new PointF(cx - r * 0.6f, cy - r * 0.85f),
                    new PointF(cx + r * 0.6f, cy - r * 0.85f),
                    new PointF(cx + r * 1.0f, cy - r * 0.2f),
                    new PointF(cx, cy + r * 0.95f),
                    new PointF(cx - r * 1.0f, cy - r * 0.2f)
                };
                g.DrawPolygon(hiPen, dia);
                g.DrawLine(pen, cx - r * 1.0f, cy - r * 0.2f, cx + r * 1.0f, cy - r * 0.2f);
                break;
            default: // hurda
                using (var flame = new GraphicsPath())
                {
                    flame.AddBezier(
                        new PointF(cx, cy - r * 1.05f),
                        new PointF(cx + r * 0.9f, cy - r * 0.2f),
                        new PointF(cx + r * 0.85f, cy + r * 0.95f),
                        new PointF(cx, cy + r * 0.95f));
                    flame.AddBezier(
                        new PointF(cx, cy + r * 0.95f),
                        new PointF(cx - r * 0.85f, cy + r * 0.95f),
                        new PointF(cx - r * 0.9f, cy - r * 0.2f),
                        new PointF(cx, cy - r * 1.05f));
                    using var fBrush = new SolidBrush(WithAlpha(active ? 210 : 140, ringCol));
                    g.FillPath(fBrush, flame);
                    g.DrawPath(hiPen, flame);
                }
                break;
        }
    }

    private void DrawStage(Graphics g)
    {
        var stage = GetStageRect();
        var state = g.Save();
        using var stagePath = RoundedRect(stage, 16);
        g.SetClip(stagePath);

        // Deep Obsidian + Breathing Warm Gold Spotlight Vitrine
        var stageSafe = SafeRect(stage.X, stage.Y, stage.Width, stage.Height);
        using (var bgGrad = new LinearGradientBrush(stageSafe, Color.FromArgb(24, 20, 14), Color.FromArgb(8, 7, 5), LinearGradientMode.Vertical))
            g.FillRectangle(bgGrad, stageSafe);

        float breath = 0.5f + 0.5f * MathF.Sin(_ambientPhase);
        int centerAlpha = Math.Clamp((int)(66f + breath * 22f), 0, 255);
        var glowCenter = new PointF(stage.X + stage.Width * 0.5f, stage.Y + stage.Height * 0.44f);
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(glowCenter.X - stage.Width * 0.48f, glowCenter.Y - stage.Height * 0.42f, Math.Max(4f, stage.Width * 0.96f), Math.Max(4f, stage.Height * 0.84f));
            using var pgb = new PathGradientBrush(gp)
            {
                CenterColor = WithAlpha(centerAlpha, 234, 179, 8),
                SurroundColors = new[] { WithAlpha(0, 234, 179, 8) }
            };
            g.FillPath(pgb, gp);
        }

        // Subtle drifting golden bokeh motes in background
        foreach (var am in _ambientMotes)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(am.Phase);
            int alpha = Math.Clamp((int)(am.AlphaMax * pulse), 0, 255);
            float mx = stage.X + am.NormX * stage.Width;
            float my = stage.Y + am.NormY * stage.Height;
            using var mb = new SolidBrush(WithAlpha(alpha, 250, 204, 21));
            g.FillEllipse(mb, mx - am.Radius, my - am.Radius, am.Radius * 2f, am.Radius * 2f);
        }

        // Dark Velvet Table Floor + Podium Horizon Rim
        float floorLineY = stage.Y + stage.Height * 0.72f;
        var tableRect = SafeRect(stage.X, floorLineY - 24, stage.Width, stage.Bottom - floorLineY + 24);
        using (var tableBrush = new LinearGradientBrush(tableRect,
            WithAlpha(0, 0, 0, 0), WithAlpha(195, 4, 3, 2), LinearGradientMode.Vertical))
        {
            g.FillRectangle(tableBrush, tableRect);
        }

        // Faint golden reflection ellipse on podium floor
        using (var floorSpecPath = new GraphicsPath())
        {
            var specRect = SafeRect(stage.X + stage.Width * 0.22f, floorLineY - 12f, stage.Width * 0.56f, 26f);
            floorSpecPath.AddEllipse(specRect);
            using var pgb = new PathGradientBrush(floorSpecPath)
            {
                CenterColor = WithAlpha(34, 234, 179, 8),
                SurroundColors = new[] { WithAlpha(0, 234, 179, 8) }
            };
            g.FillPath(pgb, floorSpecPath);
        }

        g.TranslateTransform(stage.X, stage.Y);

        // Expanding golden halo ripples on podium
        foreach (var h in _halos)
        {
            float t = Math.Clamp(h.Age / h.MaxAge, 0f, 1f);
            float alpha = (1f - t) * (1f - t);
            float rx = Sf(28f + t * 88f);
            _haloBasePen.Color = WithAlpha((int)(alpha * 170), 229, 193, 88);
            g.DrawEllipse(_haloBasePen, h.X - rx, h.Y - rx * 0.26f, rx * 2f, rx * 0.52f);
        }

        // Render pieces without LINQ allocation (exit behind enter/rest)
        for (int i = 0; i < _pieces.Count; i++)
        {
            if (_pieces[i].Mode == "exit")
                DrawPiece(g, _pieces[i], stage.Width, stage.Height, DpiScale);
        }
        for (int i = 0; i < _pieces.Count; i++)
        {
            if (_pieces[i].Mode != "exit")
                DrawPiece(g, _pieces[i], stage.Width, stage.Height, DpiScale);
        }

        // Delicate rising golden shimmer motes
        foreach (var m in _motes)
        {
            float t = Math.Clamp(m.Life / m.MaxLife, 0f, 1f);
            int a = Math.Clamp((int)(t * 235), 0, 255);
            using var b = new SolidBrush(WithAlpha(a, m.Col));
            g.FillEllipse(b, m.X - m.Radius, m.Y - m.Radius, m.Radius * 2f, m.Radius * 2f);
        }

        g.Restore(state);

        // Stage top-left gold category badge
        var activeCat = _categories.First(c => c.Id == _selectedId);
        var activePreset = activeCat.Presets.FirstOrDefault(p => p.Id == _activePresetId) ?? activeCat.Presets[0];

        var pillFont = FontHdr;
        var txtSize = g.MeasureString(activeCat.Name, pillFont);
        var badgeRect = new RectangleF(stage.X + Sf(14), stage.Y + Sf(12), txtSize.Width + Sf(20), Sf(24));
        using (var bp = RoundedRect(badgeRect, Sf(12)))
        {
            g.FillPath(_stageBadgeBgBrush, bp);
            g.DrawPath(_stageBadgePen, bp);
            g.DrawString(activeCat.Name, pillFont, _stageBadgeTextBrush, badgeRect.X + Sf(10), badgeRect.Y + Sf(4));
        }

        // Stage bottom sleek obsidian-and-gold pill showing active preset details
        string infoText = $"{activeCat.Badge}  ·  {activePreset.Label} — {activePreset.Detail}";
        var infoFont = FontInfo;
        var infoSize = g.MeasureString(infoText, infoFont);
        float infoW = Math.Min(stage.Width - Sf(28f), infoSize.Width + Sf(28f));
        var infoRect = new RectangleF(stage.X + (stage.Width - infoW) * 0.5f, stage.Bottom - Sf(40f), infoW, Sf(28f));
        using (var ip = RoundedRect(infoRect, Sf(14)))
        {
            g.FillPath(_stageInfoBgBrush, ip);
            g.DrawPath(_stageInfoPen, ip);
            g.DrawString(infoText, infoFont, _stageInfoTextBrush, infoRect, _centerEllipsisFmt);
        }

        g.DrawPath(_stageBorderPen, stagePath);
    }

    private void DrawPiece(Graphics g, StagePiece p, float stageW, float stageH, float dpi)
    {
        float op = Math.Clamp(p.Opacity, 0f, 1f);
        if (op <= 0.01f) return;

        // Compute responsive fit scale so DrawBurmaStand (-168) and DrawCrucible (-178) never clip at MinimumSize (440, 240)
        float topMargin = Math.Clamp(stageH * 0.165f, 34f * dpi, 46f * dpi);
        float availH = Math.Max(50f, p.Y - topMargin);
        float availW = Math.Max(70f, stageW - 20f * dpi);
        float fitScale = Math.Clamp(Math.Min(availH / 186f, availW / 176f), 0.35f, 1.15f * dpi);
        float effectiveScale = Math.Max(0.25f, p.Scale * (1f + p.PulseScale) * fitScale);

        // Soft radial contact shadow on podium floor
        using (var shPath = new GraphicsPath())
        {
            float rx = 74f * effectiveScale;
            float ry = 15f * effectiveScale;
            shPath.AddEllipse(p.X - rx, p.Y - ry * 0.5f, rx * 2f, ry * 1.4f);
            using var pgb = new PathGradientBrush(shPath)
            {
                CenterColor = Color.FromArgb((int)(145 * op), 0, 0, 0),
                SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) }
            };
            g.FillPath(pgb, shPath);
        }

        var st = g.Save();
        // Scale around the podium floor contact point so every piece sits flush and never clips upward
        g.TranslateTransform(p.X, p.Y);
        g.ScaleTransform(effectiveScale, effectiveScale);

        switch (p.CategoryId)
        {
            case "burma":
                DrawBurmaStand(g, p, op);
                break;
            case "kulce":
                DrawIngotMold(g, p, op);
                break;
            case "sarrafiye":
                DrawCoinPedestal(g, p, op);
                break;
            case "taki14":
                DrawRingVelvet(g, p, op);
                break;
            default:
                DrawCrucible(g, p, op);
                break;
        }

        g.Restore(st);
    }

    private static ColorBlend CreateGoldBlend(float op, bool roseChampagne = false)
    {
        Color c0 = roseChampagne ? A(op, 128, 86, 44) : A(op, 107, 72, 10);
        Color c1 = roseChampagne ? A(op, 214, 166, 98) : A(op, 212, 175, 55);
        Color c2 = roseChampagne ? A(op, 255, 240, 206) : A(op, 255, 244, 184);
        Color c3 = roseChampagne ? A(op, 224, 178, 108) : A(op, 234, 179, 8);
        Color c4 = roseChampagne ? A(op, 114, 76, 36) : A(op, 94, 62, 8);
        return new ColorBlend(5)
        {
            Colors = new[] { c0, c1, c2, c3, c4 },
            Positions = new[] { 0f, 0.25f, 0.48f, 0.76f, 1f }
        };
    }

    private static void DrawBurmaStand(Graphics g, StagePiece p, float op)
    {
        // Sculpted tapered obsidian-velvet display cone
        var conePts = new[] { new PointF(-36, -158), new PointF(36, -158), new PointF(48, -14), new PointF(-48, -14) };
        using (var coneBrush = new LinearGradientBrush(new RectangleF(-48, -158, 96, 144), A(op, 46, 41, 37), A(op, 16, 14, 12), LinearGradientMode.Horizontal))
            g.FillPolygon(coneBrush, conePts);
        using (var rimBrush = new LinearGradientBrush(new RectangleF(-36, -168, 72, 20), A(op, 58, 50, 42), A(op, 24, 21, 18), LinearGradientMode.Vertical))
            g.FillEllipse(rimBrush, -36, -168, 72, 20);
        using (var rimPen = new Pen(A(op * 0.45f, 212, 175, 55), 1.0f))
            g.DrawEllipse(rimPen, -36, -168, 72, 20);

        DrawBrassPlinth(g, 58, -14, op);

        // 3 Overlapping 3D-Curved 22K Braided Burma Bangles
        using var widenPen = new Pen(Color.Black, 14f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var shPen = new Pen(A(op * 0.45f, 0, 0, 0), 15f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var groovePen = new Pen(A(op * 0.55f, 88, 56, 6), 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var ridgePen = new Pen(A(op * 0.80f, 255, 246, 198), 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var rimHi = new Pen(A(op * 0.55f, 255, 244, 184), 1.1f);
        for (int i = 0; i < 3; i++)
        {
            float cy = -44f - i * 31f;
            float rx = 50f - i * 2.5f;
            float ry = 14f;
            var bandRect = new RectangleF(-rx, cy - ry, rx * 2f, ry * 2f);

            using var outerPath = new GraphicsPath();
            outerPath.AddArc(bandRect, -8f, 196f);
            using var widened = (GraphicsPath)outerPath.Clone();
            widened.Widen(widenPen);

            // Soft drop shadow beneath each bangle
            g.DrawArc(shPen, -rx, cy - ry + 3.5f, rx * 2f, ry * 2f, -4f, 188f);

            // 5-stop metallic gold gradient fill
            using (var goldBrush = new LinearGradientBrush(new RectangleF(-rx - 8, cy - ry - 8, rx * 2f + 16, ry * 2f + 16),
                A(op, 212, 175, 55), A(op, 94, 62, 8), LinearGradientMode.Horizontal))
            {
                goldBrush.InterpolationColors = CreateGoldBlend(op);
                g.FillPath(goldBrush, widened);
            }

            // Helical twisted-rope grooves along the arc
            int steps = 11;
            for (int s = 0; s < steps; s++)
            {
                float t0 = (s + 0.15f) / steps;
                float t1 = (s + 0.72f) / steps;
                float ang0 = MathF.PI * (0.06f + t0 * 0.88f);
                float ang1 = MathF.PI * (0.06f + t1 * 0.88f);
                var p0 = new PointF(-MathF.Cos(ang0) * (rx - 4f), cy + MathF.Sin(ang0) * (ry - 3.5f));
                var p1 = new PointF(-MathF.Cos(ang1) * (rx + 4f), cy + MathF.Sin(ang1) * (ry + 3.5f));

                g.DrawLine(groovePen, p0.X, p0.Y + 1.2f, p1.X, p1.Y + 1.2f);
                g.DrawLine(ridgePen, p0, p1);
            }

            // Clipped diagonal specular light sweep
            DrawClippedSweep(g, widened, new RectangleF(-rx - 8, cy - ry - 8, rx * 2f + 16, ry * 2f + 16), p.Gleam, op);

            g.DrawArc(rimHi, -rx + 4f, cy - ry + 3f, (rx - 4f) * 2f, (ry - 3f) * 2f, 12f, 156f);
        }

        // Subtle star glint on top bangle when settled
        if (p.Gleam > 0.45f)
            DrawFourPointGlint(g, -22f, -96f, 7f + 2f * MathF.Sin(p.SparklePhase), op * Math.Clamp((p.Gleam - 0.45f) * 2f, 0f, 1f));
    }

    private static void DrawIngotMold(Graphics g, StagePiece p, float op)
    {
        // Obsidian velvet presentation cushion
        var cushionRect = new RectangleF(-80, -48, 160, 38);
        using (var cPath = RoundedRect(cushionRect, 14))
        using (var cBrush = new LinearGradientBrush(cushionRect, A(op, 40, 35, 30), A(op, 16, 14, 12), LinearGradientMode.Vertical))
        using (var cPen = new Pen(A(op * 0.65f, 175, 134, 38), 1.2f))
        {
            g.FillPath(cBrush, cPath);
            g.DrawPath(cPen, cPath);
        }
        DrawBrassPlinth(g, 74, -14, op);

        // Chamfered 3D-perspective Swiss 24K Bullion Bar resting on cushion
        var outerPts = new[]
        {
            new PointF(-46, -146),
            new PointF(46, -146),
            new PointF(64, -30),
            new PointF(-64, -30)
        };
        var innerPts = new[]
        {
            new PointF(-36, -134),
            new PointF(36, -134),
            new PointF(50, -42),
            new PointF(-50, -42)
        };

        using var outerPath = new GraphicsPath();
        outerPath.AddPolygon(outerPts);
        var bounds = outerPath.GetBounds();

        // Bottom thickness bevel
        var bottomEdge = new[] { outerPts[3], outerPts[2], new PointF(61, -22), new PointF(-61, -22) };
        using (var edgeBrush = new SolidBrush(A(op, 110, 74, 10)))
            g.FillPolygon(edgeBrush, bottomEdge);

        // Outer beveled gold face
        using (var outerBrush = new LinearGradientBrush(bounds, A(op, 212, 175, 55), A(op, 94, 62, 8), LinearGradientMode.ForwardDiagonal))
        {
            outerBrush.InterpolationColors = CreateGoldBlend(op);
            g.FillPolygon(outerBrush, outerPts);
        }

        // Brushed inner minted face
        using (var innerBrush = new LinearGradientBrush(new RectangleF(-50, -134, 100, 92),
            A(op, 255, 240, 165), A(op, 198, 144, 18), LinearGradientMode.Vertical))
        using (var innerPen = new Pen(A(op * 0.75f, 122, 82, 14), 1.3f))
        {
            g.FillPolygon(innerBrush, innerPts);
            g.DrawPolygon(innerPen, innerPts);
        }

        using (var bevelHi = new Pen(A(op * 0.85f, 255, 248, 204), 1.6f))
            g.DrawPolygon(bevelHi, outerPts);

        // Centered stamped Swiss assay typography
        using var centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        var fFine = FontStampFine;
        var f999 = FontStamp999;
        var fKarat = FontStampKarat;
        using var inkDark = new SolidBrush(A(op * 0.88f, 76, 48, 6));
        using var inkHi = new SolidBrush(A(op * 0.50f, 255, 250, 210));

        g.DrawString("24K · HAS", fKarat, inkDark, new RectangleF(-38, -124, 76, 16), centerFmt);
        g.DrawString("999.9", f999, inkHi, new RectangleF(-42, -101, 84, 24), centerFmt);
        g.DrawString("999.9", f999, inkDark, new RectangleF(-42, -102, 84, 24), centerFmt);
        g.DrawString("FINE GOLD", fFine, inkDark, new RectangleF(-42, -72, 84, 16), centerFmt);

        // Diagonal specular sweep across ingot
        DrawClippedSweep(g, outerPath, bounds, p.Gleam, op);

        if (p.Gleam > 0.35f)
            DrawFourPointGlint(g, 38f, -136f, 8.5f + 2f * MathF.Sin(p.SparklePhase), op * Math.Clamp((p.Gleam - 0.35f) * 1.8f, 0f, 1f));
    }

    private static void DrawCoinPedestal(Graphics g, StagePiece p, float op)
    {
        // Angled obsidian display easel
        var easelPts = new[] { new PointF(-46, -138), new PointF(46, -138), new PointF(56, -14), new PointF(-56, -14) };
        using (var easelBrush = new LinearGradientBrush(new RectangleF(-56, -138, 112, 124), A(op, 44, 34, 28), A(op, 18, 14, 12), LinearGradientMode.Vertical))
        using (var easelBorder = new Pen(A(op * 0.55f, 180, 138, 42), 1.2f))
        {
            g.FillPolygon(easelBrush, easelPts);
            g.DrawPolygon(easelBorder, easelPts);
        }
        DrawBrassPlinth(g, 62, -14, op);

        // Small brass coin cradle lip
        var cradleRect = new RectangleF(-26, -34, 52, 8);
        using (var crPath = RoundedRect(cradleRect, 3))
        using (var crBrush = new SolidBrush(A(op, 194, 146, 36)))
            g.FillPath(crBrush, crPath);

        // Milled-edge Darphane Gold Coin
        float r = 46f;
        float coinCy = -84f;
        var coinRect = new RectangleF(-r, coinCy - r, r * 2f, r * 2f);

        using (var coinSh = new SolidBrush(A(op * 0.5f, 0, 0, 0)))
            g.FillEllipse(coinSh, -r + 3f, coinCy - r + 5f, r * 2f, r * 2f);

        using var coinPath = new GraphicsPath();
        coinPath.AddEllipse(coinRect);

        // Metallic radial/diagonal face
        using (var coinBrush = new LinearGradientBrush(coinRect, A(op, 212, 175, 55), A(op, 118, 78, 12), LinearGradientMode.ForwardDiagonal))
        {
            coinBrush.InterpolationColors = CreateGoldBlend(op);
            g.FillEllipse(coinBrush, coinRect);
        }

        // Milled/serrated outer rim ticks
        using var tickPen = new Pen(A(op * 0.85f, 255, 246, 198), 1.3f);
        for (int a = 0; a < 36; a++)
        {
            float rad = a * (MathF.PI * 2f / 36f);
            float x0 = MathF.Cos(rad) * (r - 4.2f);
            float y0 = coinCy + MathF.Sin(rad) * (r - 4.2f);
            float x1 = MathF.Cos(rad) * (r - 0.8f);
            float y1 = coinCy + MathF.Sin(rad) * (r - 0.8f);
            g.DrawLine(tickPen, x0, y0, x1, y1);
        }

        using (var rimPen = new Pen(A(op, 255, 246, 198), 1.8f))
            g.DrawEllipse(rimPen, coinRect);

        // Concentric embossed inner ring
        float rIn = r * 0.76f;
        using (var innerRingDark = new Pen(A(op * 0.72f, 112, 72, 10), 1.4f))
        using (var innerRingLight = new Pen(A(op * 0.65f, 255, 244, 184), 1.0f))
        {
            g.DrawEllipse(innerRingDark, -rIn, coinCy - rIn, rIn * 2f, rIn * 2f);
            g.DrawEllipse(innerRingLight, -rIn + 1.5f, coinCy - rIn + 1.5f, (rIn - 1.5f) * 2f, (rIn - 1.5f) * 2f);
        }

        using var centerFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        var fTop = FontStampFine;
        var fMid = FontCoinMid;
        var fBot = FontCoinBot;
        using var ink = new SolidBrush(A(op * 0.90f, 82, 52, 8));

        g.DrawString("T.C.", fTop, ink, new RectangleF(-32, coinCy - 24, 64, 14), centerFmt);
        g.DrawString("22K", fMid, ink, new RectangleF(-32, coinCy - 10, 64, 22), centerFmt);
        g.DrawString("DARPHANE", fBot, ink, new RectangleF(-36, coinCy + 12, 72, 14), centerFmt);

        DrawClippedSweep(g, coinPath, coinRect, p.Gleam, op);

        if (p.Gleam > 0.35f)
            DrawFourPointGlint(g, r * 0.68f, coinCy - r * 0.68f, 8f + 2f * MathF.Sin(p.SparklePhase), op * Math.Clamp((p.Gleam - 0.35f) * 1.8f, 0f, 1f));
    }

    private static void DrawRingVelvet(Graphics g, StagePiece p, float op)
    {
        // Sculpted deep emerald-obsidian velvet pedestal cone
        var cone = new[] { new PointF(-20, -124), new PointF(20, -124), new PointF(50, -14), new PointF(-50, -14) };
        using (var vBrush = new LinearGradientBrush(new RectangleF(-50, -124, 100, 110), A(op, 18, 56, 48), A(op, 8, 22, 19), LinearGradientMode.Horizontal))
            g.FillPolygon(vBrush, cone);
        using (var topVel = new SolidBrush(A(op, 24, 72, 60)))
            g.FillEllipse(topVel, -20, -130, 40, 12);
        DrawBrassPlinth(g, 56, -14, op);

        // 14K Champagne Gold Ring Band wrapping the velvet cone
        var bandRect = new RectangleF(-26, -104, 52, 30);
        using var bandPath = new GraphicsPath();
        bandPath.AddEllipse(bandRect);
        using var bandWiden = (GraphicsPath)bandPath.Clone();
        using (var wp = new Pen(Color.Black, 6.8f))
            bandWiden.Widen(wp);

        using (var bandBrush = new LinearGradientBrush(new RectangleF(-32, -110, 64, 42),
            A(op, 214, 166, 98), A(op, 114, 76, 36), LinearGradientMode.Horizontal))
        {
            bandBrush.InterpolationColors = CreateGoldBlend(op, roseChampagne: true);
            g.FillPath(bandBrush, bandWiden);
        }

        // 4 Gold Prongs holding the solitaire
        using (var prongPen = new Pen(A(op, 245, 208, 128), 2.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(prongPen, -9f, -104f, -14f, -121f);
            g.DrawLine(prongPen, 9f, -104f, 14f, -121f);
            g.DrawLine(prongPen, -4f, -103f, -6f, -125f);
            g.DrawLine(prongPen, 4f, -103f, 6f, -125f);
        }

        // Multi-Facet Brilliant-Cut Diamond Crown + Pavilion
        var topTable = new[] { new PointF(-9, -139), new PointF(9, -139), new PointF(6, -129), new PointF(-6, -129) };
        var crownL = new[] { new PointF(-9, -139), new PointF(-6, -129), new PointF(-19, -125) };
        var crownR = new[] { new PointF(9, -139), new PointF(19, -125), new PointF(6, -129) };
        var pavL = new[] { new PointF(-19, -125), new PointF(-6, -129), new PointF(0, -106) };
        var pavM = new[] { new PointF(-6, -129), new PointF(6, -129), new PointF(0, -106) };
        var pavR = new[] { new PointF(6, -129), new PointF(19, -125), new PointF(0, -106) };

        using (var bTable = new SolidBrush(A(op, 255, 255, 255)))
        using (var bCrownL = new SolidBrush(A(op, 224, 244, 255)))
        using (var bCrownR = new SolidBrush(A(op, 186, 228, 253)))
        using (var bPavL = new SolidBrush(A(op, 164, 212, 246)))
        using (var bPavM = new SolidBrush(A(op, 232, 248, 255)))
        using (var bPavR = new SolidBrush(A(op, 128, 186, 228)))
        using (var outlinePen = new Pen(A(op * 0.92f, 255, 255, 255), 1.1f))
        {
            g.FillPolygon(bPavL, pavL);
            g.FillPolygon(bPavR, pavR);
            g.FillPolygon(bPavM, pavM);
            g.FillPolygon(bCrownL, crownL);
            g.FillPolygon(bCrownR, crownR);
            g.FillPolygon(bTable, topTable);

            var diamondOuter = new[] { new PointF(-9, -139), new PointF(9, -139), new PointF(19, -125), new PointF(0, -106), new PointF(-19, -125) };
            g.DrawPolygon(outlinePen, diamondOuter);
            g.DrawLine(outlinePen, -19, -125, 19, -125);
        }

        // Animated 4-point star sparkle on diamond crown
        float glintScale = 9.5f + 3.0f * MathF.Sin(p.SparklePhase * 1.3f);
        DrawFourPointGlint(g, -6f, -134f, glintScale, op);
    }

    private static void DrawCrucible(Graphics g, StagePiece p, float op)
    {
        // Matte-graphite refinery crucible pot
        var pot = new[] { new PointF(-58, -132), new PointF(58, -132), new PointF(40, -14), new PointF(-40, -14) };
        using (var potBrush = new LinearGradientBrush(new RectangleF(-58, -132, 116, 118), A(op, 60, 54, 48), A(op, 20, 18, 16), LinearGradientMode.Horizontal))
        using (var potPen = new Pen(A(op * 0.55f, 120, 102, 74), 1.2f))
        {
            g.FillPolygon(potBrush, pot);
            g.DrawPolygon(potPen, pot);
        }

        DrawBrassPlinth(g, 48, -14, op);

        // Beveled crucible rim
        using (var rimBrush = new LinearGradientBrush(new RectangleF(-58, -146, 116, 28), A(op, 86, 74, 62), A(op, 38, 32, 28), LinearGradientMode.Vertical))
        using (var rimHi = new Pen(A(op * 0.7f, 234, 179, 8), 1.3f))
        {
            g.FillEllipse(rimBrush, -58, -146, 116, 28);
            g.DrawEllipse(rimHi, -58, -146, 116, 28);
        }

        // Glowing molten 24K gold pool with gentle shimmer wave
        float shimmer = MathF.Sin(p.SparklePhase) * 1.4f;
        var poolRect = new RectangleF(-44, -141 + shimmer * 0.4f, 88, 19);
        using (var poolPath = new GraphicsPath())
        {
            poolPath.AddEllipse(poolRect);
            using var pgb = new PathGradientBrush(poolPath)
            {
                CenterColor = A(op, 255, 248, 185),
                SurroundColors = new[] { A(op, 234, 128, 16) }
            };
            g.FillPath(pgb, poolPath);
        }

        // Molten surface highlight wave
        using (var wavePen = new Pen(A(op * 0.85f, 255, 252, 224), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(wavePen, -28f, -136f + shimmer * 0.5f, 56f, 8f, 15f, 150f);

        // Warm amber glow halo above crucible
        using (var haloPath = new GraphicsPath())
        {
            haloPath.AddEllipse(-54, -174, 108, 48);
            using var pgb = new PathGradientBrush(haloPath)
            {
                CenterColor = A(op * 0.35f, 250, 190, 42),
                SurroundColors = new[] { Color.FromArgb(0, 250, 190, 42) }
            };
            g.FillPath(pgb, haloPath);
        }

        // 4 delicate rising golden embers
        for (int eIdx = 0; eIdx < 4; eIdx++)
        {
            float cycle = ((p.SparklePhase / (MathF.PI * 2f)) + eIdx * 0.25f) % 1f;
            float ex = -22f + eIdx * 15f + MathF.Sin(cycle * MathF.PI * 2f + eIdx) * 4f;
            float ey = -142f - cycle * 36f;
            float er = (1f - cycle) * 2.2f + 0.8f;
            int ea = Math.Clamp((int)((1f - cycle) * 210f * op), 0, 255);
            using var eb = new SolidBrush(WithAlpha(ea, 255, 224, 110));
            g.FillEllipse(eb, ex - er, ey - er, er * 2f, er * 2f);
        }
    }

    private static void DrawBrassPlinth(Graphics g, float r, float y, float op)
    {
        var rect = SafeRect(-r, y - 4, r * 2f, 14f);
        using var p = RoundedRect(rect, 6);
        using var b = new LinearGradientBrush(rect, A(op, 128, 90, 16), A(op, 234, 188, 66), LinearGradientMode.Horizontal);
        using var rim = new Pen(A(op * 0.6f, 255, 240, 175), 0.9f);
        g.FillPath(b, p);
        g.DrawLine(rim, -r + 6, y - 3.5f, r - 6, y - 3.5f);
    }

    private static void DrawClippedSweep(Graphics g, GraphicsPath clipPath, RectangleF bounds, float gleam, float op)
    {
        if (gleam <= 0.02f || gleam >= 0.99f || bounds.Width <= 1f || bounds.Height <= 1f) return;
        var st = g.Save();
        g.SetClip(clipPath, CombineMode.Intersect);
        float gx = bounds.X - 30f + gleam * (bounds.Width + 60f);
        float alpha = MathF.Sin(gleam * MathF.PI) * 155f * op;
        using var sweepPen = new Pen(WithAlpha((int)alpha, 255, 252, 225), 11f);
        g.DrawLine(sweepPen, gx - 16f, bounds.Bottom + 10f, gx + 18f, bounds.Top - 10f);
        g.Restore(st);
    }

    private static void DrawFourPointGlint(Graphics g, float cx, float cy, float size, float op)
    {
        op = Math.Clamp(op, 0f, 1f);
        if (op <= 0.04f || size <= 1f) return;
        float rOuter = size;
        float rInner = size * 0.22f;
        var pts = new[]
        {
            new PointF(cx, cy - rOuter),
            new PointF(cx + rInner, cy - rInner),
            new PointF(cx + rOuter, cy),
            new PointF(cx + rInner, cy + rInner),
            new PointF(cx, cy + rOuter),
            new PointF(cx - rInner, cy + rInner),
            new PointF(cx - rOuter, cy),
            new PointF(cx - rInner, cy - rInner)
        };
        using var halo = new SolidBrush(WithAlpha((int)(85f * op), 255, 244, 180));
        g.FillEllipse(halo, cx - rOuter * 0.55f, cy - rOuter * 0.55f, rOuter * 1.1f, rOuter * 1.1f);
        using var star = new SolidBrush(WithAlpha((int)(240f * op), 255, 255, 245));
        g.FillPolygon(star, pts);
    }

    private static RectangleF SafeRect(float x, float y, float w, float h)
        => new(x, y, Math.Max(1f, w), Math.Max(1f, h));

    private static Color WithAlpha(int alpha, int r, int g, int b)
        => Color.FromArgb(Math.Clamp(alpha, 0, 255), Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));

    private static Color WithAlpha(int alpha, Color c)
        => Color.FromArgb(Math.Clamp(alpha, 0, 255), c.R, c.G, c.B);

    private static Color A(float op, int r, int g, int b)
        => WithAlpha((int)(Math.Clamp(op, 0f, 1f) * 255f), r, g, b);

    private static Color BlendColor(Color from, Color to, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            Math.Clamp((int)(from.A + (to.A - from.A) * t), 0, 255),
            Math.Clamp((int)(from.R + (to.R - from.R) * t), 0, 255),
            Math.Clamp((int)(from.G + (to.G - from.G) * t), 0, 255),
            Math.Clamp((int)(from.B + (to.B - from.B) * t), 0, 255));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hc = -1;
        for (int i = 0; i < _catRects.Count; i++)
        {
            if (_catRects[i].Contains(e.Location)) { hc = i; break; }
        }
        int hp = -1;
        for (int i = 0; i < _presetRects.Count; i++)
        {
            if (_presetRects[i].Contains(e.Location)) { hp = i; break; }
        }
        Cursor = (hc >= 0 || hp >= 0) ? Cursors.Hand : Cursors.Default;
        if (hc != _hoveredCatIdx || hp != _hoveredPresetIdx)
        {
            _hoveredCatIdx = hc;
            _hoveredPresetIdx = hp;
            EnsureAnimating();
            Invalidate(GetLeftPanelRect());
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Cursor = Cursors.Default;
        if (_hoveredCatIdx != -1 || _hoveredPresetIdx != -1)
        {
            _hoveredCatIdx = -1;
            _hoveredPresetIdx = -1;
            EnsureAnimating();
            Invalidate(GetLeftPanelRect());
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        for (int i = 0; i < _catRects.Count; i++)
        {
            if (_catRects[i].Contains(e.Location))
            {
                SelectCategory(_categories[i].Id, raiseEvent: true);
                return;
            }
        }

        var activeCat = _categories.First(c => c.Id == _selectedId);
        for (int i = 0; i < _presetRects.Count && i < activeCat.Presets.Count; i++)
        {
            if (_presetRects[i].Contains(e.Location))
            {
                ActivatePreset(activeCat, activeCat.Presets[i]);
                return;
            }
        }
    }

    private void ActivatePreset(ShowcaseCategory activeCat, ShowcasePreset pr)
    {
        _activePresetId = pr.Id;

        var stage = GetStageRect();
        var activePiece = _pieces.LastOrDefault(x => x.Mode != "exit");
        if (activePiece is not null)
        {
            activePiece.PulseV = 1.45f;
            activePiece.Gleam = 0.05f;
            _halos.Add(new HaloRipple { X = activePiece.X, Y = stage.Height * 0.72f, Age = 0f, MaxAge = 0.55f });

            for (int k = 0; k < 5 && _motes.Count < 30; k++)
            {
                _motes.Add(new ShimmerMote
                {
                    X = activePiece.X + (Random.Shared.NextSingle() - 0.5f) * 64f,
                    Y = stage.Height * 0.62f + (Random.Shared.NextSingle() - 0.5f) * 18f,
                    Vx = (Random.Shared.NextSingle() - 0.5f) * 28f,
                    Vy = -(38f + Random.Shared.NextSingle() * 44f),
                    Radius = 1.5f + Random.Shared.NextSingle() * 1.4f,
                    Life = 0.65f,
                    MaxLife = 0.65f,
                    Col = AtelierTheme.GoldHover
                });
            }
        }
        EnsureAnimating();
        Invalidate();
        PresetSelected?.Invoke(activeCat.Id, pr.Id, pr.Label, pr.Gram);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        return key is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.Enter or Keys.Space
               || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_categories.Count == 0)
        {
            base.OnKeyDown(e);
            return;
        }

        int catIdx = _categories.FindIndex(c => c.Id == _selectedId);
        if (catIdx < 0) catIdx = 0;
        var activeCat = _categories[catIdx];
        int presetIdx = activeCat.Presets.FindIndex(p => p.Id == _activePresetId);
        if (presetIdx < 0) presetIdx = 0;

        switch (e.KeyCode)
        {
            case Keys.Up:
                catIdx = (catIdx - 1 + _categories.Count) % _categories.Count;
                SelectCategory(_categories[catIdx].Id, raiseEvent: true);
                e.Handled = true;
                return;
            case Keys.Down:
                catIdx = (catIdx + 1) % _categories.Count;
                SelectCategory(_categories[catIdx].Id, raiseEvent: true);
                e.Handled = true;
                return;
            case Keys.Left:
                if (activeCat.Presets.Count > 0)
                {
                    presetIdx = (presetIdx - 1 + activeCat.Presets.Count) % activeCat.Presets.Count;
                    _activePresetId = activeCat.Presets[presetIdx].Id;
                    EnsureAnimating();
                    Invalidate();
                }
                e.Handled = true;
                return;
            case Keys.Right:
                if (activeCat.Presets.Count > 0)
                {
                    presetIdx = (presetIdx + 1) % activeCat.Presets.Count;
                    _activePresetId = activeCat.Presets[presetIdx].Id;
                    EnsureAnimating();
                    Invalidate();
                }
                e.Handled = true;
                return;
            case Keys.Enter:
            case Keys.Space:
                if (activeCat.Presets.Count > 0)
                    ActivatePreset(activeCat, activeCat.Presets[presetIdx]);
                e.Handled = true;
                return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        RecalculateLayout();
        EnsureAnimating();
        Invalidate();
    }

    private static GraphicsPath RoundedRect(RectangleF bounds, float radius)
    {
        float d = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        if (d <= 0.5f)
        {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RecalculateLayout();
        EnsureAnimating();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible)
        {
            EnsureAnimating();
        }
        else if (_animTimer?.Enabled == true)
        {
            _animTimer.Stop();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _clock.Stop();
            _animTimer?.Stop();
            _animTimer?.Dispose();
            _bgBrush.Dispose();
            _borderPen.Dispose();
            _focusPen.Dispose();
            _hdrBrush.Dispose();
            _barBrush.Dispose();
            _pillPen.Dispose();
            _badgeActiveBrush.Dispose();
            _badgeActiveTextBrush.Dispose();
            _stageBorderPen.Dispose();
            _stageBadgeBgBrush.Dispose();
            _stageBadgePen.Dispose();
            _stageBadgeTextBrush.Dispose();
            _stageInfoBgBrush.Dispose();
            _stageInfoPen.Dispose();
            _stageInfoTextBrush.Dispose();
            _haloBasePen.Dispose();
            _ellipsisFmt.Dispose();
            _centerEllipsisFmt.Dispose();
        }
        base.Dispose(disposing);
    }
}
