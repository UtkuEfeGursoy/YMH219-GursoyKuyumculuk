using System.Drawing.Drawing2D;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Desktop.Theme;

namespace KuyumcuAI.Desktop.Forms;

public class CustomerDisplayForm : XtraForm
{
    private sealed class RateCardRefs
    {
        public required PanelControl Card;
        public required PanelControl TopHead;
        public required TableLayoutPanel ValueGrid;
        public required LabelControl BuyLabel;
        public required LabelControl SellLabel;
        public required LabelControl ChangeLabel;
        public decimal LastBuy;
        public decimal LastSell;
        public DateTime HighlightUntilUtc;
        public int HighlightDirection; // 1 = rise, -1 = drop, 0 = neutral
    }

    private sealed class LivePulseDot : Control
    {
        private float _phase;
        private Color _dotColor = AtelierTheme.Success;

        public LivePulseDot()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Width = 18;
        }

        public void Step(Color color)
        {
            _dotColor = color;
            _phase = (_phase + 0.14f) % (MathF.PI * 2f);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float cx = Width * 0.5f;
            float cy = Height * 0.5f;
            float pulse = 0.5f + 0.5f * MathF.Sin(_phase);

            float ringR = 4.6f + pulse * 3.4f;
            int ringAlpha = (int)(125f * (1f - pulse * 0.72f));
            using (var ringBrush = new SolidBrush(Color.FromArgb(ringAlpha, _dotColor)))
                g.FillEllipse(ringBrush, cx - ringR, cy - ringR, ringR * 2f, ringR * 2f);

            const float coreR = 3.6f;
            using (var coreBrush = new SolidBrush(_dotColor))
                g.FillEllipse(coreBrush, cx - coreR, cy - coreR, coreR * 2f, coreR * 2f);
        }
    }

    private static readonly Font FontCardChange = new("Segoe UI", 10.2f, FontStyle.Bold);
    private static readonly Font FontCardName = new("Segoe UI", 11.8f, FontStyle.Bold);
    private static readonly Font FontCardCaption = new("Segoe UI", 9.5f, FontStyle.Bold);
    private static readonly Font FontHeaderStatus = new("Segoe UI", 10.2f, FontStyle.Bold);
    private static readonly Font FontHeaderClock = new("Segoe UI", 15f, FontStyle.Bold);
    private static readonly Font FontHeaderSub = new("Segoe UI", 8.8f, FontStyle.Bold);
    private static readonly Font FontBannerSummary = new("Segoe UI", 14f, FontStyle.Bold);
    private static readonly Color DropCardBg = Color.FromArgb(48, 20, 18);      // Dark red vitrine tint
    private static readonly Color RiseCardBg = Color.FromArgb(16, 44, 32);      // Dark emerald vitrine tint

    private Font _valueFont;
    private float _currentValueFontSize;
    private Font _cartTotalFont = new("Segoe UI", 22f, FontStyle.Bold);
    private float _currentCartTotalFontSize = 22f;
    private bool _isKioskMode;

    private readonly LiveRateService _rateService;
    private readonly Icon _brandIcon;
    private readonly Bitmap _brandLogoImage;
    private readonly PictureBox _brandLogo;
    private readonly TableLayoutPanel _gridPanel;
    private readonly LabelControl _clockLabel;
    private readonly LabelControl _liveStatusLabel;
    private readonly LivePulseDot _pulseDot;
    private readonly System.Windows.Forms.Timer _clockTimer;
    private readonly System.Windows.Forms.Timer _highlightTimer;
    private readonly SemaphoreSlim _updateLock = new(1, 1);
    private bool _isDisposed;
    private readonly Dictionary<string, RateCardRefs> _cards = new();
    private readonly PanelControl _cartBannerPanel;
    private readonly LabelControl _cartSummaryLbl;
    private readonly LabelControl _cartTotalLbl;

    public CustomerDisplayForm(LiveRateService rateService)
    {
        _rateService = rateService;
        Text = "Gürsoy Kuyumculuk — Canlı Kur Panosu";
        Size = new Size(1240, 780);
        MinimumSize = new Size(960, 620);
        BackColor = AtelierTheme.Canvas;
        _brandIcon = AtelierIcons.CreateBrandIcon();
        Icon = _brandIcon;

        var screens = Screen.AllScreens;
        KeyPreview = true;
        if (screens.Length > 1)
        {
            _isKioskMode = true;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = screens[1].Bounds;
            WindowState = FormWindowState.Normal;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            StartPosition = FormStartPosition.CenterScreen;
        }

        _currentValueFontSize = CalculateResponsiveValueFontSize(Width);
        _valueFont = new Font("Segoe UI", _currentValueFontSize, FontStyle.Bold);

        var header = new PanelControl { Dock = DockStyle.Top, Height = 104, Padding = new Padding(26, 14, 26, 14) };
        AtelierTheme.StyleCard(header, AtelierTheme.SurfaceWhite, AtelierTheme.BorderSubtle);

        var headerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = AtelierTheme.SurfaceWhite,
            Margin = new Padding(0)
        };
        headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64f));
        headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36f));
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
        headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));

        var brandWrap = new PanelControl
        {
            Dock = DockStyle.Fill,
            BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
        };
        brandWrap.LookAndFeel.UseDefaultLookAndFeel = false;
        brandWrap.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        brandWrap.BackColor = AtelierTheme.SurfaceWhite;
        brandWrap.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        brandWrap.Appearance.Options.UseBackColor = true;

        _brandLogoImage = AtelierIcons.LoadBrandLogo(56);
        _brandLogo = new PictureBox
        {
            Image = _brandLogoImage,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Left,
            Width = 66,
            BackColor = AtelierTheme.SurfaceWhite
        };

        var titleLbl = new LabelControl
        {
            Text = "GÜRSOY KUYUMCULUK",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            Padding = new Padding(8, 0, 0, 0),
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        titleLbl.Appearance.ForeColor = AtelierTheme.GoldHover;
        titleLbl.Appearance.Font = AtelierTheme.DisplaySerifLarge;
        titleLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        titleLbl.Appearance.Options.UseForeColor = true;
        titleLbl.Appearance.Options.UseFont = true;
        brandWrap.Controls.Add(titleLbl);
        brandWrap.Controls.Add(_brandLogo);

        var statusWrap = new PanelControl
        {
            Dock = DockStyle.Fill,
            BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
        };
        statusWrap.LookAndFeel.UseDefaultLookAndFeel = false;
        statusWrap.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        statusWrap.BackColor = AtelierTheme.SurfaceWhite;
        statusWrap.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        statusWrap.Appearance.Options.UseBackColor = true;

        _pulseDot = new LivePulseDot { Dock = DockStyle.Left, Width = 18 };
        _liveStatusLabel = new LabelControl
        {
            Text = "CANLI PİYASA AKIŞI · 5 sn aralıkla otomatik güncellenir",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            Padding = new Padding(4, 0, 0, 0),
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _liveStatusLabel.Appearance.ForeColor = AtelierTheme.Success;
        _liveStatusLabel.Appearance.Font = FontHeaderStatus;
        _liveStatusLabel.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _liveStatusLabel.Appearance.Options.UseForeColor = true;
        _liveStatusLabel.Appearance.Options.UseFont = true;

        statusWrap.Controls.Add(_liveStatusLabel);
        statusWrap.Controls.Add(_pulseDot);

        _clockLabel = new LabelControl
        {
            Text = DateTime.Now.ToString("dd MMMM yyyy · HH:mm:ss"),
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _clockLabel.Appearance.ForeColor = AtelierTheme.InkPrimary;
        _clockLabel.Appearance.Font = FontHeaderClock;
        _clockLabel.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
        _clockLabel.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _clockLabel.Appearance.Options.UseForeColor = true;
        _clockLabel.Appearance.Options.UseFont = true;

        var boardSubLbl = new LabelControl
        {
            Text = "ANLIK MÜŞTERİ KUR GÖSTERGE PANOSU",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        boardSubLbl.Appearance.ForeColor = AtelierTheme.InkSecondary;
        boardSubLbl.Appearance.Font = FontHeaderSub;
        boardSubLbl.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
        boardSubLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        boardSubLbl.Appearance.Options.UseForeColor = true;
        boardSubLbl.Appearance.Options.UseFont = true;

        headerLayout.Controls.Add(brandWrap, 0, 0);
        headerLayout.Controls.Add(_clockLabel, 1, 0);
        headerLayout.Controls.Add(statusWrap, 0, 1);
        headerLayout.Controls.Add(boardSubLbl, 1, 1);
        header.Controls.Add(headerLayout);

        _gridPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 3,
            Padding = new Padding(22),
            BackColor = AtelierTheme.Canvas
        };
        for (int i = 0; i < 3; i++)
        {
            _gridPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
            _gridPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));
        }

        _cartBannerPanel = new PanelControl { Dock = DockStyle.Bottom, Height = 82, Padding = new Padding(26, 12, 26, 12), Visible = false };
        AtelierTheme.StyleCard(_cartBannerPanel, AtelierTheme.GoldSoftBg, AtelierTheme.BorderGold);

        var cartBannerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = AtelierTheme.GoldSoftBg,
            Margin = new Padding(0)
        };
        cartBannerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));
        cartBannerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));
        cartBannerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _cartTotalLbl = new LabelControl
        {
            Text = string.Empty,
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _cartTotalLbl.Appearance.ForeColor = AtelierTheme.GoldHover;
        _cartTotalLbl.Appearance.Font = _cartTotalFont;
        _cartTotalLbl.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
        _cartTotalLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _cartTotalLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _cartTotalLbl.Appearance.Options.UseForeColor = true;
        _cartTotalLbl.Appearance.Options.UseFont = true;

        _cartSummaryLbl = new LabelControl
        {
            Text = string.Empty,
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _cartSummaryLbl.Appearance.ForeColor = AtelierTheme.InkPrimary;
        _cartSummaryLbl.Appearance.Font = FontBannerSummary;
        _cartSummaryLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _cartSummaryLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _cartSummaryLbl.Appearance.Options.UseForeColor = true;
        _cartSummaryLbl.Appearance.Options.UseFont = true;

        cartBannerLayout.Controls.Add(_cartSummaryLbl, 0, 0);
        cartBannerLayout.Controls.Add(_cartTotalLbl, 1, 0);
        _cartBannerPanel.Controls.Add(cartBannerLayout);

        Controls.Add(_gridPanel);
        Controls.Add(_cartBannerPanel);
        Controls.Add(header);

        _clockTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _clockTimer.Tick += (_, _) => _clockLabel.Text = DateTime.Now.ToString("dd MMMM yyyy · HH:mm:ss");
        _clockTimer.Start();

        _highlightTimer = new System.Windows.Forms.Timer { Interval = 75 };
        _highlightTimer.Tick += (_, _) => StepVisualEffects();
        _highlightTimer.Start();

        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized)
            {
                _highlightTimer.Stop();
            }
            else
            {
                if (!_highlightTimer.Enabled) _highlightTimer.Start();
                ApplyResponsiveValueFont();
                FitCartTotalFont();
            }
        };

        _rateService.OnRatesUpdated += HandleRatesUpdated;
        Load += async (_, _) =>
        {
            ApplyResponsiveValueFont();
            await UpdateRatesInPlaceAsync();
        };
    }

    private void StepVisualEffects()
    {
        if (WindowState == FormWindowState.Minimized)
        {
            _highlightTimer.Stop();
            return;
        }
        var pulseColor = _rateService.IsLiveApiConnected ? AtelierTheme.Success : AtelierTheme.Warning;
        _pulseDot.Step(pulseColor);

        if (_cards.Count == 0) return;
        var now = DateTime.UtcNow;
        foreach (var refs in _cards.Values)
        {
            if (refs.HighlightUntilUtc != DateTime.MinValue && now >= refs.HighlightUntilUtc)
            {
                refs.HighlightUntilUtc = DateTime.MinValue;
                refs.HighlightDirection = 0;
                ApplyCardHighlight(refs, direction: 0, highlighted: false);
            }
        }
    }

    private static void ApplyCardHighlight(RateCardRefs refs, int direction, bool highlighted)
    {
        Color bg;
        Color border;
        if (!highlighted)
        {
            bg = AtelierTheme.SurfaceWhite;
            border = AtelierTheme.BorderSubtle;
        }
        else if (direction < 0)
        {
            bg = DropCardBg;
            border = AtelierTheme.Danger;
        }
        else if (direction > 0)
        {
            bg = RiseCardBg;
            border = AtelierTheme.Success;
        }
        else
        {
            bg = AtelierTheme.GoldSoftBg;
            border = AtelierTheme.GoldHover;
        }

        if (refs.Card.Appearance.BorderColor != border)
        {
            refs.Card.Appearance.BorderColor = border;
        }
        if (refs.Card.Appearance.BackColor != bg)
        {
            refs.Card.BackColor = bg;
            refs.Card.Appearance.BackColor = bg;
            refs.TopHead.BackColor = bg;
            refs.TopHead.Appearance.BackColor = bg;
            refs.ValueGrid.BackColor = bg;
        }
    }

    public void UpdateCartPreview(string summaryText, decimal netPayableTl, bool isRefund)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            AtelierTheme.SafeInvokeAsync(this, () =>
            {
                UpdateCartPreview(summaryText, netPayableTl, isRefund);
                return Task.CompletedTask;
            });
            return;
        }

        if (string.IsNullOrWhiteSpace(summaryText))
        {
            _cartBannerPanel.Visible = false;
            return;
        }

        _cartSummaryLbl.Text = $"AKTİF KASA SEPETİ  ·  {summaryText}";
        _cartTotalLbl.Text = isRefund
            ? $"İADE / ÖDENECEK: {Math.Abs(netPayableTl):N2} ₺"
            : $"TOPLAM: {netPayableTl:N2} ₺";
        _cartTotalLbl.Appearance.ForeColor = isRefund ? AtelierTheme.Success : AtelierTheme.GoldHover;
        _cartBannerPanel.Visible = true;
        FitCartTotalFont();
    }

    private void HandleRatesUpdated()
    {
        AtelierTheme.SafeInvokeAsync(this, UpdateRatesInPlaceAsync);
    }

    private async Task UpdateRatesInPlaceAsync()
    {
        if (_isDisposed || IsDisposed) return;
        if (!await _updateLock.WaitAsync(0)) return;
        try
        {
            var rates = await _rateService.GetRatesAsync();
            if (_isDisposed || IsDisposed) return;

            if (_rateService.IsLiveApiConnected)
            {
                var apiTime = string.IsNullOrWhiteSpace(_rateService.ApiUpdateDate) ? DateTime.Now.ToString("HH:mm:ss") : _rateService.ApiUpdateDate;
                _liveStatusLabel.Text = $"{_rateService.LastSyncLabel}  |  Piyasa: {apiTime}  |  Otomatik Güncel";
                _liveStatusLabel.Appearance.ForeColor = AtelierTheme.Success;
            }
            else
            {
                _liveStatusLabel.Text = _rateService.LastApiSyncTime.HasValue
                    ? $"Bağlantı Yok · Son Güncelleme: {_rateService.LastApiSyncTime.Value:HH:mm:ss}"
                    : "Bağlantı Yok · Son Bilinen Kurlar";
                _liveStatusLabel.Appearance.ForeColor = AtelierTheme.Warning;
            }

            if (_cards.Count == 0)
            {
                _gridPanel.SuspendLayout();
                for (int i = 0; i < Math.Min(9, rates.Count); i++)
                {
                    var r = rates[i];
                    var card = new PanelControl { Dock = DockStyle.Fill, Margin = new Padding(10), Padding = new Padding(20, 14, 20, 14) };
                    AtelierTheme.StyleCard(card, AtelierTheme.SurfaceWhite, AtelierTheme.BorderSubtle);

                    var topHead = new PanelControl
                    {
                        Dock = DockStyle.Top,
                        Height = 32,
                        BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
                    };
                    topHead.LookAndFeel.UseDefaultLookAndFeel = false;
                    topHead.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
                    topHead.BackColor = AtelierTheme.SurfaceWhite;
                    topHead.Appearance.BackColor = AtelierTheme.SurfaceWhite;
                    topHead.Appearance.Options.UseBackColor = true;

                    var chgLbl = new LabelControl
                    {
                        Text = "%0,00",
                        Dock = DockStyle.Right,
                        Width = 104,
                        AutoSizeMode = LabelAutoSizeMode.None,
                        BackColor = Color.Transparent,
                        UseMnemonic = false
                    };
                    chgLbl.Appearance.ForeColor = AtelierTheme.InkSecondary;
                    chgLbl.Appearance.Font = FontCardChange;
                    chgLbl.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
                    chgLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
                    chgLbl.Appearance.Options.UseForeColor = true;
                    chgLbl.Appearance.Options.UseFont = true;

                    var nameLbl = new LabelControl
                    {
                        Text = r.DisplayName,
                        Dock = DockStyle.Fill,
                        AutoSizeMode = LabelAutoSizeMode.None,
                        BackColor = Color.Transparent,
                        UseMnemonic = false
                    };
                    nameLbl.Appearance.ForeColor = AtelierTheme.GoldHover;
                    nameLbl.Appearance.Font = FontCardName;
                    nameLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
                    nameLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
                    nameLbl.Appearance.Options.UseForeColor = true;
                    nameLbl.Appearance.Options.UseFont = true;

                    // Dock Right first, then Fill
                    topHead.Controls.Add(nameLbl);
                    topHead.Controls.Add(chgLbl);

                    var row = new TableLayoutPanel
                    {
                        Dock = DockStyle.Fill,
                        ColumnCount = 2,
                        RowCount = 2,
                        BackColor = AtelierTheme.SurfaceWhite,
                        Padding = new Padding(0, 6, 0, 0)
                    };
                    row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
                    row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
                    row.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
                    row.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

                    var buyCap = new LabelControl
                    {
                        Text = "ALIŞ",
                        Dock = DockStyle.Fill,
                        AutoSizeMode = LabelAutoSizeMode.None,
                        BackColor = Color.Transparent,
                        UseMnemonic = false
                    };
                    buyCap.Appearance.ForeColor = AtelierTheme.InkSecondary;
                    buyCap.Appearance.Font = FontCardCaption;
                    buyCap.Appearance.TextOptions.VAlignment = VertAlignment.Bottom;
                    buyCap.Appearance.Options.UseForeColor = true;
                    buyCap.Appearance.Options.UseFont = true;

                    var sellCap = new LabelControl
                    {
                        Text = "SATIŞ",
                        Dock = DockStyle.Fill,
                        AutoSizeMode = LabelAutoSizeMode.None,
                        BackColor = Color.Transparent,
                        UseMnemonic = false
                    };
                    sellCap.Appearance.ForeColor = AtelierTheme.InkSecondary;
                    sellCap.Appearance.Font = FontCardCaption;
                    sellCap.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
                    sellCap.Appearance.TextOptions.VAlignment = VertAlignment.Bottom;
                    sellCap.Appearance.Options.UseForeColor = true;
                    sellCap.Appearance.Options.UseFont = true;

                    var buyVal = new LabelControl
                    {
                        Text = $"{r.BuyPrice:N2} ₺",
                        Dock = DockStyle.Fill,
                        AutoSizeMode = LabelAutoSizeMode.None,
                        BackColor = Color.Transparent,
                        UseMnemonic = false
                    };
                    buyVal.Appearance.ForeColor = AtelierTheme.Success;
                    buyVal.Appearance.Font = _valueFont;
                    buyVal.Appearance.TextOptions.VAlignment = VertAlignment.Center;
                    buyVal.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
                    buyVal.Appearance.Options.UseForeColor = true;
                    buyVal.Appearance.Options.UseFont = true;

                    var sellVal = new LabelControl
                    {
                        Text = $"{r.SellPrice:N2} ₺",
                        Dock = DockStyle.Fill,
                        AutoSizeMode = LabelAutoSizeMode.None,
                        BackColor = Color.Transparent,
                        UseMnemonic = false
                    };
                    sellVal.Appearance.ForeColor = AtelierTheme.GoldHover;
                    sellVal.Appearance.Font = _valueFont;
                    sellVal.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
                    sellVal.Appearance.TextOptions.VAlignment = VertAlignment.Center;
                    sellVal.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
                    sellVal.Appearance.Options.UseForeColor = true;
                    sellVal.Appearance.Options.UseFont = true;

                    row.Controls.Add(buyCap, 0, 0);
                    row.Controls.Add(sellCap, 1, 0);
                    row.Controls.Add(buyVal, 0, 1);
                    row.Controls.Add(sellVal, 1, 1);

                    card.Controls.Add(row);
                    card.Controls.Add(topHead);
                    _gridPanel.Controls.Add(card, i % 3, i / 3);

                    _cards[r.Code] = new RateCardRefs
                    {
                        Card = card,
                        TopHead = topHead,
                        ValueGrid = row,
                        BuyLabel = buyVal,
                        SellLabel = sellVal,
                        ChangeLabel = chgLbl,
                        LastBuy = r.BuyPrice,
                        LastSell = r.SellPrice
                    };
                }
                _gridPanel.ResumeLayout();
            }

            // Flicker-free in-place text & change % update with directional rise/drop highlight
            var highlightUntil = DateTime.UtcNow.AddMilliseconds(1800);
            foreach (var r in rates)
            {
                if (!_cards.TryGetValue(r.Code, out var refs)) continue;
                int direction = 0;
                if (r.SellPrice > refs.LastSell || (r.SellPrice == refs.LastSell && r.BuyPrice > refs.LastBuy))
                    direction = 1;
                else if (r.SellPrice < refs.LastSell || (r.SellPrice == refs.LastSell && r.BuyPrice < refs.LastBuy))
                    direction = -1;

                bool changed = refs.LastBuy != r.BuyPrice || refs.LastSell != r.SellPrice;
                refs.BuyLabel.Text = $"{r.BuyPrice:N2} ₺";
                refs.SellLabel.Text = $"{r.SellPrice:N2} ₺";
                refs.LastBuy = r.BuyPrice;
                refs.LastSell = r.SellPrice;

                if (_rateService.ChangePercents.TryGetValue(r.Code, out var pct))
                {
                    if (pct > 0m)
                    {
                        refs.ChangeLabel.Text = $"▲ +%{pct:N2}";
                        refs.ChangeLabel.Appearance.ForeColor = AtelierTheme.Success;
                    }
                    else if (pct < 0m)
                    {
                        refs.ChangeLabel.Text = $"▼ -%{Math.Abs(pct):N2}";
                        refs.ChangeLabel.Appearance.ForeColor = AtelierTheme.Danger;
                    }
                    else
                    {
                        refs.ChangeLabel.Text = "%0,00";
                        refs.ChangeLabel.Appearance.ForeColor = AtelierTheme.InkSecondary;
                    }
                }
                else
                {
                    refs.ChangeLabel.Text = "%0,00";
                    refs.ChangeLabel.Appearance.ForeColor = AtelierTheme.InkSecondary;
                }

                if (changed)
                {
                    refs.HighlightDirection = direction;
                    refs.HighlightUntilUtc = highlightUntil;
                    ApplyCardHighlight(refs, direction, highlighted: true);
                }
            }
            ApplyResponsiveValueFont();
        }
        finally
        {
            try
            {
                _updateLock.Release();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private static float CalculateResponsiveValueFontSize(int width)
    {
        if (width <= 1240)
        {
            float t = Math.Clamp((width - 960f) / (1240f - 960f), 0f, 1f);
            return MathF.Round(14.5f + t * 6.0f, 1);
        }
        if (width <= 1920)
        {
            float tFhd = Math.Clamp((width - 1240f) / (1920f - 1240f), 0f, 1f);
            return MathF.Round(20.5f + tFhd * 7.0f, 1);
        }
        float t4k = Math.Clamp((width - 1920f) / (3840f - 1920f), 0f, 1f);
        return MathF.Round(27.5f + t4k * 6.5f, 1);
    }

    private void ApplyResponsiveValueFont()
    {
        float targetSize = CalculateResponsiveValueFontSize(Width);

        if (_cards.Count > 0)
        {
            int sampleCellW = 0;
            string longestText = string.Empty;
            foreach (var refs in _cards.Values)
            {
                if (sampleCellW == 0 && refs.BuyLabel.ClientSize.Width > 40)
                    sampleCellW = refs.BuyLabel.ClientSize.Width;
                if (refs.BuyLabel.Text.Length > longestText.Length)
                    longestText = refs.BuyLabel.Text;
                if (refs.SellLabel.Text.Length > longestText.Length)
                    longestText = refs.SellLabel.Text;
            }

            if (sampleCellW <= 40)
                sampleCellW = Math.Max(100, (Width - 44) / 6 - 30);

            if (!string.IsNullOrEmpty(longestText))
            {
                int availW = Math.Max(60, sampleCellW - 4);
                while (targetSize > 12.0f)
                {
                    using var probe = new Font("Segoe UI", targetSize, FontStyle.Bold);
                    var measured = TextRenderer.MeasureText(
                        longestText,
                        probe,
                        new Size(int.MaxValue, int.MaxValue),
                        TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                    if (measured.Width <= availW)
                        break;
                    targetSize = MathF.Round(targetSize - 0.5f, 1);
                }
            }
        }

        if (Math.Abs(targetSize - _currentValueFontSize) < 0.05f)
            return;

        var oldFont = _valueFont;
        _valueFont = new Font("Segoe UI", targetSize, FontStyle.Bold);
        _currentValueFontSize = targetSize;

        foreach (var refs in _cards.Values)
        {
            refs.BuyLabel.Appearance.Font = _valueFont;
            refs.SellLabel.Appearance.Font = _valueFont;
        }

        oldFont.Dispose();
    }

    private void FitCartTotalFont()
    {
        if (!_cartBannerPanel.Visible || string.IsNullOrEmpty(_cartTotalLbl.Text))
            return;

        int availW = _cartTotalLbl.ClientSize.Width;
        if (availW <= 40)
            availW = Math.Max(220, (int)((Width - 52) * 0.54f) - 8);
        else
            availW -= 6;

        float maxFont = Width >= 1240 ? 22f : 20f;
        float chosen = maxFont;
        while (chosen > 12.0f)
        {
            using var probe = new Font("Segoe UI", chosen, FontStyle.Bold);
            var measured = TextRenderer.MeasureText(
                _cartTotalLbl.Text,
                probe,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            if (measured.Width <= availW)
                break;
            chosen = MathF.Round(chosen - 0.5f, 1);
        }

        if (Math.Abs(chosen - _currentCartTotalFontSize) < 0.05f)
            return;

        var oldFont = _cartTotalFont;
        _cartTotalFont = new Font("Segoe UI", chosen, FontStyle.Bold);
        _currentCartTotalFontSize = chosen;
        _cartTotalLbl.Appearance.Font = _cartTotalFont;
        oldFont.Dispose();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            if (_isKioskMode && FormBorderStyle == FormBorderStyle.None)
            {
                FormBorderStyle = FormBorderStyle.Sizable;
                WindowState = FormWindowState.Normal;
            }
            else
            {
                WindowState = FormWindowState.Minimized;
            }
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _isDisposed = true;
            _rateService.OnRatesUpdated -= HandleRatesUpdated;
            _clockTimer.Stop();
            _clockTimer.Dispose();
            _highlightTimer.Stop();
            _highlightTimer.Dispose();
            _updateLock.Dispose();
            _brandLogo.Image = null;
            _brandLogoImage.Dispose();
            Icon = null;
            _brandIcon.Dispose();
        }
        base.Dispose(disposing);
        if (disposing)
        {
            _valueFont.Dispose();
            _cartTotalFont.Dispose();
        }
    }
}
