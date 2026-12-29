using System.Drawing.Drawing2D;
using DevExpress.XtraEditors;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Core.OpenNisa.Agents;
using KuyumcuAI.Desktop.Security;
using KuyumcuAI.Desktop.Services;
using KuyumcuAI.Desktop.Theme;
using KuyumcuAI.Desktop.Views;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumcuAI.Desktop.Forms;

public class MainForm : XtraForm
{
    private sealed record NavButtonEntry(SimpleButton Button, string Key, Bitmap ActiveIcon, Bitmap InactiveIcon);

    private sealed class LivePulseDot : Control
    {
        private float _phase;
        private Color _dotColor = AtelierTheme.Warning;

        public LivePulseDot()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Width = 16;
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

            float ringR = 4.2f + pulse * 3.0f;
            int ringAlpha = (int)(120f * (1f - pulse * 0.72f));
            using (var ringBrush = new SolidBrush(Color.FromArgb(ringAlpha, _dotColor)))
                g.FillEllipse(ringBrush, cx - ringR, cy - ringR, ringR * 2f, ringR * 2f);

            const float coreR = 3.4f;
            using (var coreBrush = new SolidBrush(_dotColor))
                g.FillEllipse(coreBrush, cx - coreR, cy - coreR, coreR * 2f, coreR * 2f);
        }
    }

    private readonly IServiceProvider _sp;
    private readonly LiveRateService _rateService;
    private readonly SessionContext _session;
    private readonly JarvisVoiceService _voiceService;
    private readonly JarvisActionDispatcher _jarvisDispatcher;
    private readonly NisaMonitorOperative _monitorOperative;
    private readonly bool _enableBackgroundAgents;

    private readonly PanelControl _navListPanel;
    private readonly FlowLayoutPanel _navFlow;
    private readonly List<NavButtonEntry> _navButtons = new();
    private readonly PanelControl _hostPanel;
    private readonly TableLayoutPanel _tickerGrid;
    private readonly Dictionary<string, LabelControl> _tickerPriceLabels = new();
    private readonly PanelControl _liveStatusPanel;
    private readonly LivePulseDot _pulseDot;
    private readonly LabelControl _apiStatusLbl;
    private readonly LabelControl _sessionBadgeLbl;
    private readonly SimpleButton _jarvisVoiceBtn;
    private readonly System.Windows.Forms.Timer _pulseTimer;
    private readonly System.Windows.Forms.Timer _wakeNoticeTimer;
    private readonly System.Windows.Forms.ToolTip _statusToolTip = new();
    private readonly PanelControl _wakeNoticeBanner;
    private readonly LabelControl _wakeNoticeLbl;
    private readonly Icon _brandIcon;
    private readonly Bitmap _brandLogoImage;
    private readonly PictureBox _brandLogo;
    private readonly SimpleButton _customerScreenBtn;
    private readonly Bitmap _customerScreenIcon;
    private readonly Bitmap _nisaBtnIcon;
    private readonly Dictionary<string, Control> _views = new();
    private CustomerDisplayForm? _customerForm;
    private string _activeKey = "pos";
    private bool _isNavigating;
    private (string Key, int? ReportTxId)? _pendingNav;
    private bool _viewsDisposed;
    private bool _wakeNoticeShown;

    public MainForm(IServiceProvider sp, bool enableBackgroundAgents = true)
    {
        _sp = sp;
        _enableBackgroundAgents = enableBackgroundAgents;
        _rateService = sp.GetRequiredService<LiveRateService>();
        _session = sp.GetRequiredService<SessionContext>();
        _voiceService = sp.GetRequiredService<JarvisVoiceService>();
        _jarvisDispatcher = sp.GetRequiredService<JarvisActionDispatcher>();
        _monitorOperative = sp.GetRequiredService<NisaMonitorOperative>();
        _jarvisDispatcher.AttachMainForm(this);

        Text = "Gürsoy Kuyumculuk";
        Size = new Size(1460, 880);
        MinimumSize = new Size(1180, 720);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        BackColor = AtelierTheme.Canvas;
        _brandIcon = AtelierIcons.CreateBrandIcon();
        Icon = _brandIcon;

        // Left Obsidian Sidebar (#0D0B09)
        var sidebar = new PanelControl
        {
            Dock = DockStyle.Left,
            Width = 240,
            Padding = new Padding(12, 14, 12, 12),
            BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
        };
        sidebar.LookAndFeel.UseDefaultLookAndFeel = false;
        sidebar.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        sidebar.BackColor = AtelierTheme.SidebarBg;
        sidebar.Appearance.BackColor = AtelierTheme.SidebarBg;
        sidebar.Appearance.Options.UseBackColor = true;
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(AtelierTheme.BorderSubtle, 1f);
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };

        var brandCard = new PanelControl
        {
            Dock = DockStyle.Top,
            Height = 72,
            Padding = new Padding(10, 10, 10, 10)
        };
        AtelierTheme.StyleCard(brandCard, AtelierTheme.SurfaceWhite, Color.FromArgb(95, 76, 32));

        _brandLogoImage = AtelierIcons.LoadBrandLogo(42);
        _brandLogo = new PictureBox
        {
            Image = _brandLogoImage,
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Left,
            Width = 48,
            BackColor = AtelierTheme.SurfaceWhite
        };

        var brandTextWrap = new PanelControl
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(6, 2, 0, 2),
            BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
            BackColor = AtelierTheme.SurfaceWhite
        };
        brandTextWrap.LookAndFeel.UseDefaultLookAndFeel = false;
        brandTextWrap.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        brandTextWrap.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        brandTextWrap.Appearance.Options.UseBackColor = true;

        var brandTitle = new LabelControl
        {
            Text = "GÜRSOY",
            Dock = DockStyle.Top,
            Height = 26,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent
        };
        brandTitle.Appearance.ForeColor = AtelierTheme.GoldHover;
        brandTitle.Appearance.Font = AtelierTheme.DisplaySerif;
        brandTitle.Appearance.Options.UseForeColor = true;
        brandTitle.Appearance.Options.UseFont = true;

        var brandSub = new LabelControl
        {
            Text = "KUYUMCULUK",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent
        };
        brandSub.Appearance.ForeColor = AtelierTheme.InkSecondary;
        brandSub.Appearance.Font = AtelierTheme.FontBrandSub;
        brandSub.Appearance.Options.UseForeColor = true;
        brandSub.Appearance.Options.UseFont = true;
        brandTextWrap.Controls.Add(brandSub);
        brandTextWrap.Controls.Add(brandTitle);
        brandCard.Controls.Add(brandTextWrap);
        brandCard.Controls.Add(_brandLogo);

        _navListPanel = new PanelControl
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 14, 0, 10),
            BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
            BackColor = AtelierTheme.SidebarBg
        };
        _navListPanel.LookAndFeel.UseDefaultLookAndFeel = false;
        _navListPanel.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        _navListPanel.Appearance.BackColor = AtelierTheme.SidebarBg;
        _navListPanel.Appearance.Options.UseBackColor = true;

        _navFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            BackColor = AtelierTheme.SidebarBg
        };
        _navFlow.SizeChanged += (_, _) => UpdateNavButtonWidths();
        _navFlow.Layout += (_, _) => UpdateNavButtonWidths();
        _navListPanel.Controls.Add(_navFlow);

        AddNavButton(_navFlow, "pos", "Altın Satış ve Takas", AtelierIconKind.Pos, "F1");
        AddNavButton(_navFlow, "dashboard", "Günlük Özet ve Risk", AtelierIconKind.Dashboard, "F2");
        AddNavButton(_navFlow, "inventory", "Ürün ve Stok", AtelierIconKind.Inventory, "F3");
        AddNavButton(_navFlow, "accounts", "Müşteri ve Toptancı", AtelierIconKind.Accounts, "F4");
        AddNavButton(_navFlow, "custodial", "Emanet ve Tamir", AtelierIconKind.Custodial, "F5");
        AddNavButton(_navFlow, "ai-studio", "NİSA Asistan", AtelierIconKind.Ai, "F6");
        AddNavButton(_navFlow, "reports", "Fiş ve Sertifika", AtelierIconKind.Reports, "F7");

        var sessionCard = new PanelControl
        {
            Dock = DockStyle.Bottom,
            Height = 64,
            Padding = new Padding(8, 6, 8, 6)
        };
        AtelierTheme.StyleCard(sessionCard, AtelierTheme.SurfaceWhite, AtelierTheme.BorderSubtle);

        _sessionBadgeLbl = new LabelControl
        {
            Text = $"{_session.ActorName} ({_session.Role})",
            Dock = DockStyle.Top,
            Height = 20,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _sessionBadgeLbl.Appearance.ForeColor = _session.IsManager ? AtelierTheme.GoldHover : AtelierTheme.InkPrimary;
        _sessionBadgeLbl.Appearance.Font = AtelierTheme.FontGridBold;
        _sessionBadgeLbl.Appearance.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;
        _sessionBadgeLbl.Appearance.Options.UseForeColor = true;
        _sessionBadgeLbl.Appearance.Options.UseFont = true;

        var switchUserBtn = new SimpleButton { Text = "Kullanıcı Değiştir", Dock = DockStyle.Bottom, Height = 26 };
        AtelierTheme.StyleGhostButton(switchUserBtn);
        switchUserBtn.Appearance.Font = AtelierTheme.FontSmallBold;
        switchUserBtn.Click += (_, _) => SwitchUser();

        sessionCard.Controls.Add(switchUserBtn);
        sessionCard.Controls.Add(_sessionBadgeLbl);

        var sessionSpacer = new PanelControl { Dock = DockStyle.Bottom, Height = 6, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder, BackColor = AtelierTheme.SidebarBg };
        sessionSpacer.LookAndFeel.UseDefaultLookAndFeel = false;
        sessionSpacer.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        sessionSpacer.Appearance.BackColor = AtelierTheme.SidebarBg;
        sessionSpacer.Appearance.Options.UseBackColor = true;

        _nisaBtnIcon = AtelierIcons.CreateNisaIcon(Color.FromArgb(12, 10, 6), 18);
        _jarvisVoiceBtn = new SimpleButton
        {
            Text = "  NİSA Dinle",
            ToolTip = "Sesli komut (Ctrl+Space)",
            Dock = DockStyle.Bottom,
            Height = 40,
            ImageOptions =
            {
                Image = _nisaBtnIcon,
                ImageToTextAlignment = ImageAlignToText.LeftCenter
            }
        };
        AtelierTheme.StyleGoldButton(_jarvisVoiceBtn);
        _jarvisVoiceBtn.Appearance.Font = AtelierTheme.FontButtonCompact;
        _jarvisVoiceBtn.Click += async (_, _) => await _voiceService.ToggleListeningAsync();

        var jarvisSpacer = new PanelControl { Dock = DockStyle.Bottom, Height = 6, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder, BackColor = AtelierTheme.SidebarBg };
        jarvisSpacer.LookAndFeel.UseDefaultLookAndFeel = false;
        jarvisSpacer.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        jarvisSpacer.Appearance.BackColor = AtelierTheme.SidebarBg;
        jarvisSpacer.Appearance.Options.UseBackColor = true;

        _customerScreenIcon = AtelierIcons.Create(AtelierIconKind.Screen, AtelierTheme.GoldHover, 18);
        _customerScreenBtn = new SimpleButton
        {
            Text = "Müşteri Kur Ekranı",
            ToolTip = "Müşteri Kur Ekranı (F8)",
            Dock = DockStyle.Bottom,
            Height = 42,
            ImageOptions = { Image = _customerScreenIcon, ImageToTextAlignment = ImageAlignToText.LeftCenter }
        };
        AtelierTheme.StyleGhostButton(_customerScreenBtn);
        _customerScreenBtn.Appearance.ForeColor = AtelierTheme.InkLight;
        _customerScreenBtn.Click += (_, _) => OpenCustomerDisplay();

        sidebar.Controls.Add(_navListPanel);
        sidebar.Controls.Add(brandCard);
        sidebar.Controls.Add(_jarvisVoiceBtn);
        sidebar.Controls.Add(jarvisSpacer);
        sidebar.Controls.Add(sessionCard);
        sidebar.Controls.Add(sessionSpacer);
        sidebar.Controls.Add(_customerScreenBtn);

        // Top Live Rate Ticker Bar (Responsive 5-chip grid + right actions — zero clipping at 1180px+)
        var tickerBar = new PanelControl { Dock = DockStyle.Top, Height = 74, Padding = new Padding(10, 8, 10, 8) };
        AtelierTheme.StyleCard(tickerBar, AtelierTheme.SurfaceWhite, AtelierTheme.BorderSubtle);

        _tickerGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = AtelierTheme.SurfaceWhite,
            Margin = new Padding(0)
        };
        for (int i = 0; i < 5; i++)
            _tickerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
        _tickerGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var tickerMap = new (string Code, string Label)[]
        {
            ("HAS", "HAS ALTIN"),
            ("AYAR22", "22 AYAR"),
            ("CEYREK", "ÇEYREK"),
            ("TAM", "TAM ALTIN"),
            ("USD", "USD / TRY")
        };

        for (int i = 0; i < tickerMap.Length; i++)
        {
            var (code, label) = tickerMap[i];
            var chip = new PanelControl
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, i < tickerMap.Length - 1 ? 6 : 0, 0),
                Padding = new Padding(4, 3, 4, 3)
            };
            AtelierTheme.StyleCard(chip, AtelierTheme.SurfaceSoft, AtelierTheme.BorderSubtle);

            var capLbl = new LabelControl
            {
                Text = label,
                Dock = DockStyle.Top,
                Height = 17,
                AutoSizeMode = LabelAutoSizeMode.None,
                BackColor = Color.Transparent,
                UseMnemonic = false
            };
            capLbl.Appearance.ForeColor = AtelierTheme.InkSecondary;
            capLbl.Appearance.Font = AtelierTheme.FontSmallBold;
            capLbl.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            capLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
            capLbl.Appearance.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;
            capLbl.Appearance.Options.UseForeColor = true;
            capLbl.Appearance.Options.UseFont = true;

            var priceLbl = new LabelControl
            {
                Text = "—",
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                BackColor = Color.Transparent
            };
            priceLbl.Appearance.ForeColor = AtelierTheme.GoldHover;
            priceLbl.Appearance.Font = AtelierTheme.FontTickerPrice;
            priceLbl.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
            priceLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
            priceLbl.Appearance.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;
            priceLbl.Appearance.Options.UseForeColor = true;
            priceLbl.Appearance.Options.UseFont = true;

            chip.Controls.Add(priceLbl);
            chip.Controls.Add(capLbl);
            _tickerGrid.Controls.Add(chip, i, 0);
            _tickerPriceLabels[code] = priceLbl;
        }

        _liveStatusPanel = new PanelControl
        {
            Dock = DockStyle.Right,
            Width = 172,
            Margin = new Padding(8, 2, 0, 2),
            Padding = new Padding(8, 0, 8, 0)
        };
        AtelierTheme.StyleCard(_liveStatusPanel, AtelierTheme.SurfaceSoft, AtelierTheme.BorderSubtle);

        _pulseDot = new LivePulseDot { Dock = DockStyle.Left, Width = 16 };

        _apiStatusLbl = new LabelControl
        {
            Text = "Bağlanıyor...",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent
        };
        _apiStatusLbl.Appearance.ForeColor = AtelierTheme.Success;
        _apiStatusLbl.Appearance.Font = AtelierTheme.FontSmallBold;
        _apiStatusLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        _apiStatusLbl.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Near;
        _apiStatusLbl.Appearance.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;
        _apiStatusLbl.Appearance.Options.UseForeColor = true;
        _apiStatusLbl.Appearance.Options.UseFont = true;

        _liveStatusPanel.Controls.Add(_apiStatusLbl);
        _liveStatusPanel.Controls.Add(_pulseDot);

        var statusSpacer = new PanelControl
        {
            Dock = DockStyle.Right,
            Width = 8,
            BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
            BackColor = AtelierTheme.SurfaceWhite
        };
        statusSpacer.LookAndFeel.UseDefaultLookAndFeel = false;
        statusSpacer.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        statusSpacer.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        statusSpacer.Appearance.Options.UseBackColor = true;

        tickerBar.Controls.Add(_tickerGrid);
        tickerBar.Controls.Add(statusSpacer);
        tickerBar.Controls.Add(_liveStatusPanel);

        // Main Host Area (Pure Obsidian Canvas)
        _hostPanel = new PanelControl
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
            BackColor = AtelierTheme.Canvas
        };
        _hostPanel.LookAndFeel.UseDefaultLookAndFeel = false;
        _hostPanel.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        _hostPanel.Appearance.BackColor = AtelierTheme.Canvas;
        _hostPanel.Appearance.Options.UseBackColor = true;

        _wakeNoticeBanner = new PanelControl
        {
            Dock = DockStyle.Bottom,
            Height = 32,
            Padding = new Padding(14, 0, 14, 0),
            Visible = false
        };
        AtelierTheme.StyleCard(_wakeNoticeBanner, AtelierTheme.GoldSoftBg, AtelierTheme.BorderGold);

        _wakeNoticeLbl = new LabelControl
        {
            Text = string.Empty,
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _wakeNoticeLbl.Appearance.ForeColor = AtelierTheme.GoldHover;
        _wakeNoticeLbl.Appearance.Font = AtelierTheme.FontSmallBold;
        _wakeNoticeLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        _wakeNoticeLbl.Appearance.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;
        _wakeNoticeLbl.Appearance.Options.UseForeColor = true;
        _wakeNoticeLbl.Appearance.Options.UseFont = true;
        _wakeNoticeBanner.Controls.Add(_wakeNoticeLbl);

        _wakeNoticeTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        _wakeNoticeTimer.Tick += (_, _) =>
        {
            _wakeNoticeTimer.Stop();
            if (!IsDisposed && !Disposing)
                _wakeNoticeBanner.Visible = false;
        };

        Controls.Add(_hostPanel);
        Controls.Add(_wakeNoticeBanner);
        Controls.Add(tickerBar);
        Controls.Add(sidebar);

        _pulseTimer = new System.Windows.Forms.Timer { Interval = 75 };
        _pulseTimer.Tick += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized)
            {
                _pulseTimer.Stop();
                return;
            }
            var c = _rateService.IsLiveApiConnected ? AtelierTheme.Success : AtelierTheme.Warning;
            _pulseDot.Step(c);
        };
        _pulseTimer.Start();

        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized) _pulseTimer.Stop();
            else if (!_pulseTimer.Enabled) _pulseTimer.Start();
        };

        _voiceService.StateChanged += HandleVoiceStateChanged;
        _voiceService.TranscriptReady += HandleVoiceTranscriptReady;
        _voiceService.WakeWordTriggered += HandleWakeWordTriggered;
        _rateService.OnRatesUpdated += HandleRatesUpdated;
        Load += async (_, _) =>
        {
            await RefreshTickerAsync();
            await NavigateToAsync("pos");
        };
        Shown += (_, _) =>
        {
            if (!_enableBackgroundAgents) return;
            _monitorOperative.StartMonitoring(TimeSpan.FromSeconds(60));
            _ = _voiceService.StartAutoWakeWordIfAvailableAsync();
        };
    }

    private void AddNavButton(FlowLayoutPanel parent, string key, string text, AtelierIconKind iconKind, string shortcutHint)
    {
        var activeIcon = AtelierIcons.Create(iconKind, AtelierTheme.GoldHover, 18);
        var inactiveIcon = AtelierIcons.Create(iconKind, AtelierTheme.InkSecondary, 18);

        var btn = new SimpleButton
        {
            Text = "  " + text,
            ToolTip = $"{text} ({shortcutHint})",
            Tag = key,
            Width = Math.Max(150, 216 - SystemInformation.VerticalScrollBarWidth - 6),
            Height = 44,
            Margin = new Padding(0, 0, 0, 6),
            ImageOptions =
            {
                Image = inactiveIcon,
                ImageToTextAlignment = ImageAlignToText.LeftCenter
            }
        };
        btn.LookAndFeel.UseDefaultLookAndFeel = false;
        btn.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        btn.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Near;
        btn.Appearance.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;
        btn.Appearance.Font = AtelierTheme.FontNavRegular;
        btn.Appearance.Options.UseBackColor = true;
        btn.Appearance.Options.UseForeColor = true;
        btn.Appearance.Options.UseBorderColor = true;
        btn.Appearance.Options.UseFont = true;

        btn.AppearanceHovered.BackColor = AtelierTheme.SidebarHover;
        btn.AppearanceHovered.ForeColor = AtelierTheme.GoldHover;
        btn.AppearanceHovered.BorderColor = AtelierTheme.BorderSubtle;
        btn.AppearanceHovered.Options.UseBackColor = true;
        btn.AppearanceHovered.Options.UseForeColor = true;
        btn.AppearanceHovered.Options.UseBorderColor = true;

        btn.AppearancePressed.BackColor = AtelierTheme.SidebarActive;
        btn.AppearancePressed.ForeColor = Color.FromArgb(254, 240, 138);
        btn.AppearancePressed.BorderColor = AtelierTheme.Gold;
        btn.AppearancePressed.Options.UseBackColor = true;
        btn.AppearancePressed.Options.UseForeColor = true;
        btn.AppearancePressed.Options.UseBorderColor = true;

        btn.Paint += (sender, e) =>
        {
            if (sender is SimpleButton b && Equals(b.Tag, _activeKey))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var barBrush = new SolidBrush(AtelierTheme.GoldHover);
                e.Graphics.FillRectangle(barBrush, 3, 9, 3, b.Height - 18);
            }
        };

        btn.Cursor = Cursors.Hand;
        btn.Click += async (_, _) => await NavigateToAsync(key);

        _navButtons.Add(new NavButtonEntry(btn, key, activeIcon, inactiveIcon));
        parent.Controls.Add(btn);
    }

    private void UpdateNavButtonWidths()
    {
        if (_navFlow is null || _navFlow.IsDisposed || _navButtons.Count == 0) return;
        int innerW = _navFlow.ClientSize.Width > 0 ? _navFlow.ClientSize.Width : 216;
        int targetW = _navFlow.VerticalScroll.Visible
            ? Math.Max(140, innerW - 4)
            : Math.Max(140, innerW - SystemInformation.VerticalScrollBarWidth - 4);

        foreach (var entry in _navButtons)
        {
            if (entry.Button.Width != targetW)
                entry.Button.Width = targetW;
        }
    }

    private void UpdateNavStyles()
    {
        foreach (var entry in _navButtons)
        {
            var btn = entry.Button;
            bool active = entry.Key == _activeKey;
            btn.Appearance.BackColor = active ? AtelierTheme.SidebarActive : AtelierTheme.SidebarBg;
            btn.Appearance.ForeColor = active ? Color.FromArgb(254, 240, 138) : AtelierTheme.InkLight;
            btn.Appearance.BorderColor = active ? AtelierTheme.Gold : AtelierTheme.SidebarBg;
            btn.Appearance.Font = active ? AtelierTheme.FontNavBold : AtelierTheme.FontNavRegular;
            btn.ImageOptions.Image = active ? entry.ActiveIcon : entry.InactiveIcon;
            btn.Invalidate();
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.Space: _ = _voiceService.ToggleListeningAsync(); return true;
            case Keys.F1: _ = NavigateToAsync("pos"); return true;
            case Keys.F2: _ = NavigateToAsync("dashboard"); return true;
            case Keys.F3: _ = NavigateToAsync("inventory"); return true;
            case Keys.F4: _ = NavigateToAsync("accounts"); return true;
            case Keys.F5: _ = NavigateToAsync("custodial"); return true;
            case Keys.F6: _ = NavigateToAsync("ai-studio"); return true;
            case Keys.F7: _ = NavigateToAsync("reports"); return true;
            case Keys.F8: OpenCustomerDisplay(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public async Task NavigateToAsync(string key, int? reportTxId = null)
    {
        if (IsDisposed || Disposing || _viewsDisposed) return;
        if (_isNavigating)
        {
            _pendingNav = (key, reportTxId);
            return;
        }

        _isNavigating = true;
        try
        {
            var current = (Key: key, ReportTxId: reportTxId);
            while (true)
            {
                if (IsDisposed || Disposing || _viewsDisposed) return;

                _activeKey = current.Key;
                UpdateNavStyles();

                if (!_views.TryGetValue(current.Key, out var control) || control.IsDisposed)
                {
                    if (current.Key == "pos")
                    {
                        var posView = new GoldPosView(_sp, txId => _ = NavigateToAsync("reports", txId));
                        posView.CartSummaryChanged += (summaryText, netPayableTl, isRefund) =>
                            _customerForm?.UpdateCartPreview(summaryText, netPayableTl, isRefund);
                        control = posView;
                    }
                    else
                    {
                        control = current.Key switch
                        {
                            "dashboard" => new DashboardView(_sp, () => _ = NavigateToAsync("ai-studio"), txId => _ = NavigateToAsync("reports", txId)),
                            "inventory" => new InventoryView(_sp),
                            "accounts" => new AccountsView(_sp),
                            "custodial" => new CustodialOrdersView(_sp),
                            "ai-studio" => new AiStudioView(_sp),
                            "reports" => new ReportsView(_sp),
                            _ => new GoldPosView(_sp, txId => _ = NavigateToAsync("reports", txId))
                        };
                    }
                    control.Dock = DockStyle.Fill;
                    _views[current.Key] = control;
                }

                _hostPanel.SuspendLayout();
                _hostPanel.Controls.Clear();
                _hostPanel.Controls.Add(control);
                _hostPanel.ResumeLayout();

                if (control is ReportsView reportsView && current.ReportTxId.HasValue)
                {
                    await reportsView.LoadReceiptByIdAsync(current.ReportTxId.Value > 0 ? current.ReportTxId.Value : null);
                }
                else if (control is IAtelierView view)
                {
                    await view.RefreshDataAsync();
                }

                if (_pendingNav is not { } next)
                    break;
                _pendingNav = null;
                current = next;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MainForm.NavigateToAsync] {ex}");
            if (!IsDisposed && !Disposing)
            {
                XtraMessageBox.Show(
                    this,
                    $"Sayfa açılırken bir hata oluştu:\n{ex.Message}",
                    "Sayfa Yükleme Hatası",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        finally
        {
            _isNavigating = false;
        }
    }

    private void SwitchUser()
    {
        if (_session.ShowLoginDialog(this))
        {
            _sessionBadgeLbl.Text = $"{_session.ActorName} ({_session.Role})";
            _sessionBadgeLbl.Appearance.ForeColor = _session.IsManager ? AtelierTheme.GoldHover : AtelierTheme.InkPrimary;
        }
    }

    internal Task SmokeNavigateAsync(string key) => NavigateToAsync(key);

    public async Task<GoldPosView> EnsurePosViewAsync()
    {
        if (!_views.ContainsKey("pos") || _activeKey != "pos")
            await NavigateToAsync("pos");
        return (GoldPosView)_views["pos"];
    }

    public void OpenCustomerDisplayFromJarvis() => OpenCustomerDisplay();

    private void HandleVoiceStateChanged(JarvisVoiceState state, string statusText)
    {
        AtelierTheme.SafeInvokeAsync(this, () =>
        {
            _jarvisVoiceBtn.Text = state switch
            {
                JarvisVoiceState.Listening => "  NİSA: DİNLİYOR...",
                JarvisVoiceState.StandbyWakeWord => "  NİSA: HAZIR (Hey Nisa)",
                JarvisVoiceState.DownloadingModel => "  NİSA: HAZIRLANIYOR...",
                JarvisVoiceState.Thinking => "  NİSA: DÜŞÜNÜYOR...",
                JarvisVoiceState.Speaking => "  NİSA: KONUŞUYOR...",
                _ => "  NİSA Dinle"
            };

            if (state == JarvisVoiceState.StandbyWakeWord && !_wakeNoticeShown)
            {
                _wakeNoticeShown = true;
                _wakeNoticeLbl.Text = "NİSA sesli dinleme etkin — \"Hey Nisa\" diyerek komut verebilirsiniz (Ctrl+Space).";
                _wakeNoticeBanner.Visible = true;
                _wakeNoticeTimer.Stop();
                _wakeNoticeTimer.Start();
            }
            return Task.CompletedTask;
        });
    }

    private void HandleWakeWordTriggered(string wakeCommand)
    {
        AtelierTheme.SafeInvokeAsync(this, () =>
        {
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            Show();
            BringToFront();
            Activate();
            return Task.CompletedTask;
        });
    }

    private void HandleVoiceTranscriptReady(string transcript)
    {
        AtelierTheme.SafeInvokeAsync(this, async () =>
        {
            _voiceService.SetThinking($"İşleniyor: {transcript}");
            var result = await _jarvisDispatcher.ExecuteAsync(transcript);
            if (_views.TryGetValue("ai-studio", out var v) && v is AiStudioView aiView)
                await aiView.AppendJarvisInteractionAsync(transcript, result.DisplayMarkdown);
            await _voiceService.SpeakAsync(result.SpokenText, openFollowUpWindow: result.KeepListening);
        });
    }

    private void OpenCustomerDisplay()
    {
        if (_customerForm is null || _customerForm.IsDisposed)
        {
            _customerForm = new CustomerDisplayForm(_rateService);
            _customerForm.Show(this);
        }
        else
        {
            if (_customerForm.WindowState == FormWindowState.Minimized)
                _customerForm.WindowState = FormWindowState.Normal;
            _customerForm.BringToFront();
        }

        if (_views.TryGetValue("pos", out var pv) && pv is GoldPosView posView)
            posView.PushCartSummaryToDisplay();
    }

    private void HandleRatesUpdated()
    {
        AtelierTheme.SafeInvokeAsync(this, RefreshTickerAsync);
    }

    private async Task RefreshTickerAsync()
    {
        if (IsDisposed || Disposing) return;
        try
        {
            var rates = await _rateService.GetRatesAsync();
            if (IsDisposed || Disposing) return;

            foreach (var (code, lbl) in _tickerPriceLabels)
            {
                var r = rates.FirstOrDefault(x => x.Code == code);
                lbl.Text = r is not null ? $"{r.SellPrice:N2} ₺" : "—";
            }

            var lastError = _rateService.LastError;
            if (_rateService.IsLiveApiConnected)
            {
                _apiStatusLbl.Text = _rateService.LastSyncLabel;
                _apiStatusLbl.Appearance.ForeColor = AtelierTheme.Success;
                _liveStatusPanel.Appearance.BorderColor = Color.FromArgb(32, 92, 68);
                var tip = string.IsNullOrWhiteSpace(lastError) ? "Canlı piyasa akışı güncel" : $"Uyarı: {lastError}";
                _statusToolTip.SetToolTip(_liveStatusPanel, tip);
                _statusToolTip.SetToolTip(_pulseDot, tip);
                _apiStatusLbl.ToolTip = tip;
            }
            else
            {
                var hasError = !string.IsNullOrWhiteSpace(lastError);
                _apiStatusLbl.Text = _rateService.LastApiSyncTime.HasValue
                    ? (hasError ? $"Eski · {_rateService.LastApiSyncTime.Value:HH:mm:ss}" : $"Son · {_rateService.LastApiSyncTime.Value:HH:mm:ss}")
                    : (hasError ? "Bağlantı Hatası" : "Çevrimdışı");
                _apiStatusLbl.Appearance.ForeColor = hasError && !_rateService.LastApiSyncTime.HasValue
                    ? AtelierTheme.Danger
                    : AtelierTheme.Warning;
                _liveStatusPanel.Appearance.BorderColor = hasError && !_rateService.LastApiSyncTime.HasValue
                    ? AtelierTheme.Danger
                    : AtelierTheme.Warning;
                var tip = hasError ? $"Kur güncelleme hatası: {lastError}" : "Canlı kur servisine bağlanılamıyor";
                _statusToolTip.SetToolTip(_liveStatusPanel, tip);
                _statusToolTip.SetToolTip(_pulseDot, tip);
                _apiStatusLbl.ToolTip = tip;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MainForm.RefreshTickerAsync] {ex}");
            if (!IsDisposed && !Disposing)
            {
                _apiStatusLbl.Text = "Bağlantı Hatası";
                _apiStatusLbl.Appearance.ForeColor = AtelierTheme.Danger;
                _liveStatusPanel.Appearance.BorderColor = AtelierTheme.Danger;
                _statusToolTip.SetToolTip(_liveStatusPanel, ex.Message);
                _statusToolTip.SetToolTip(_pulseDot, ex.Message);
                _apiStatusLbl.ToolTip = ex.Message;
            }
        }
    }

    private void DisposeAllViews()
    {
        if (_viewsDisposed) return;
        _viewsDisposed = true;
        try
        {
            _hostPanel.SuspendLayout();
            _hostPanel.Controls.Clear();
            _hostPanel.ResumeLayout();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MainForm.DisposeAllViews.Clear] {ex.Message}");
        }
        foreach (var v in _views.Values)
        {
            try
            {
                if (!v.IsDisposed) v.Dispose();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainForm.DisposeAllViews] {ex.Message}");
            }
        }
        _views.Clear();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel)
        {
            DisposeAllViews();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _voiceService.StateChanged -= HandleVoiceStateChanged;
            _voiceService.TranscriptReady -= HandleVoiceTranscriptReady;
            _voiceService.WakeWordTriggered -= HandleWakeWordTriggered;
            _monitorOperative.StopMonitoring();
            _rateService.OnRatesUpdated -= HandleRatesUpdated;
            _pulseTimer.Stop();
            _pulseTimer.Dispose();
            _wakeNoticeTimer.Stop();
            _wakeNoticeTimer.Dispose();
            _statusToolTip.Dispose();
            DisposeAllViews();
            foreach (var entry in _navButtons)
            {
                entry.Button.ImageOptions.Image = null;
                entry.ActiveIcon.Dispose();
                entry.InactiveIcon.Dispose();
            }
            _jarvisVoiceBtn.ImageOptions.Image = null;
            _nisaBtnIcon.Dispose();
            _customerScreenBtn.ImageOptions.Image = null;
            _customerScreenIcon.Dispose();
            _brandLogo.Image = null;
            _brandLogoImage.Dispose();
            Icon = null;
            _brandIcon.Dispose();
            _customerForm?.Dispose();
        }
        base.Dispose(disposing);
    }
}
