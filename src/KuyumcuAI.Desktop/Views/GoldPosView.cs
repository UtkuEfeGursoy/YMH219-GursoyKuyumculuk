using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.AI;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Desktop.Controls;
using KuyumcuAI.Desktop.Security;
using KuyumcuAI.Desktop.Theme;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumcuAI.Desktop.Views;

public class GoldPosView : XtraUserControl, IAtelierView
{
    private static readonly Font FontSmallRegular = new("Segoe UI", 9f, FontStyle.Regular);
    private static readonly Font FontSmallBold = new("Segoe UI", 9f, FontStyle.Bold);
    private static readonly Font FontDiscountBold = new("Segoe UI", 10f, FontStyle.Bold);
    private static readonly Font FontPrimaryBtnBold = new("Segoe UI", 10.5f, FontStyle.Bold);
    private static readonly Font FontDialogValueBold = new("Segoe UI", 11f, FontStyle.Bold);
    private static readonly Font FontBigInputBold = new("Segoe UI", 12.5f, FontStyle.Bold);
    private static readonly Font FontPreviewPriceBold = new("Segoe UI", 16.5f, FontStyle.Bold);
    private static readonly Font FontPayableBold = new("Segoe UI", 19f, FontStyle.Bold);
    private static readonly Font FontPayableMed = new("Segoe UI", 15f, FontStyle.Bold);
    private static readonly Font FontPayableSmall = new("Segoe UI", 12.5f, FontStyle.Bold);

    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;
    private readonly LiveRateService _rateService;
    private readonly GoldMathEngine _mathEngine;
    private readonly TurkishJewelryCommandParser _commandParser;
    private readonly SessionContext _session;
    private readonly IServiceProvider _sp;
    private readonly Action<int> _openReceiptCallback;

    public event Action<string, decimal, bool>? CartSummaryChanged;

    // Step 1: Pure C# 60 FPS Luxury Vitrine
    private readonly GoldShowcaseControl _showcase;

    // Step 2: Clean & Fast Gram / Quantity / Add Bar + Collapsible Advanced Drawer
    private readonly SpinEdit _gramSpin;
    private readonly SpinEdit _qtySpin;
    private readonly LabelControl _previewPriceLbl;
    private readonly LabelControl _previewDetailLbl;
    private readonly SimpleButton _addLineBtn;
    private readonly SimpleButton _lockRateBtn;
    private readonly SimpleButton _toggleAdvancedBtn;
    private readonly PanelControl _advancedPanel;
    private bool _advancedVisible;
    private bool _ratesLocked;

    // Advanced drawer fields (Scale, Karat/Milyem, Workmanship, Fire, Catalog, AI One-liner)
    private readonly ComboBoxEdit _karatCombo;
    private readonly SpinEdit _milyemSpin;
    private readonly SpinEdit _workMilyemSpin;
    private readonly SpinEdit _workTlSpin;
    private readonly SpinEdit _scrapFireSpin;
    private readonly ComboBoxEdit _productCombo;
    private readonly TextEdit _customDescEdit;
    private readonly TextEdit _aiCmdEdit;
    private readonly LabelControl _aiFeedbackLabel;

    // Step 3: Unified Right Checkout Card
    private readonly ComboBoxEdit _accountCombo;
    private readonly ComboBoxEdit _paymentCombo;
    private readonly TextEdit _barcodeEdit;
    private readonly GridControl _cartGrid;
    private readonly GridView _cartGridView;
    private readonly SimpleButton _holdCartBtn;
    private readonly SimpleButton _editRowBtn;
    private readonly SimpleButton _delRowBtn;
    private readonly SpinEdit _discountSpin;
    private readonly LabelControl _discountInfoLbl;
    private readonly LabelControl _summaryHasLbl;
    private readonly LabelControl _summaryPayableLbl;
    private readonly SimpleButton _completeBtn;
    private readonly SimpleButton _copyQuoteBtn;
    private readonly SimpleButton _openReceiptBtn;

    private List<Product> _products = new();
    private List<Account> _accounts = new();
    private readonly List<SaleLineInput> _saleCart = new();
    private readonly List<TradeInLineInput> _tradeInCart = new();
    private readonly List<bool> _cartAddOrder = new();
    private readonly ToolTip _toolTip = new() { AutoPopDelay = 8000, InitialDelay = 300, ReshowDelay = 120, ShowAlways = true };
    private List<HeldCart> _heldCarts = new();
    private readonly PanelControl _posStatusBanner;
    private readonly LabelControl _posStatusLbl;
    private readonly SimpleButton _barcodeAddBtn;
    private readonly SimpleButton _quickCustBtn;
    private readonly SimpleButton _clearBtn;
    private readonly SimpleButton _scaleBtn;
    private readonly SimpleButton _aiBtn;
    private readonly SimpleButton _exBtn;

    private static readonly string HeldCartsFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GursoyKuyumculuk",
        "held_carts.json");

    private decimal _hasSellRate;
    private decimal _hasBuyRate;
    private decimal _usdSellRate;
    private decimal _usdBuyRate;
    private decimal _ceyrekSellRate;
    private decimal _yarimSellRate;
    private decimal _tamSellRate;
    private decimal _ataSellRate;
    private bool _hasRateAvailable;
    private bool _isCheckingOut;
    private string _selectedCategoryId = "burma";
    private GoldCategory _currentCategory = GoldCategory.BurmaBilezik;
    private int _lastCompletedTxId;
    private bool _updatingDiscount;
    private bool _suppressCatalogSelection;

    public GoldPosView(IServiceProvider sp, Action<int> openReceiptCallback)
    {
        _sp = sp;
        _dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
        _rateService = sp.GetRequiredService<LiveRateService>();
        _mathEngine = sp.GetRequiredService<GoldMathEngine>();
        _commandParser = sp.GetRequiredService<TurkishJewelryCommandParser>();
        _session = sp.GetRequiredService<SessionContext>();
        _openReceiptCallback = openReceiptCallback;

        BackColor = AtelierTheme.Canvas;

        var mainSplit = new SplitContainerControl
        {
            Dock = DockStyle.Fill,
            Horizontal = true,
            SplitterPosition = 680
        };
        AtelierTheme.StyleSplitContainer(mainSplit);
        mainSplit.Panel1.MinSize = 460;
        mainSplit.Panel2.MinSize = 360;
        mainSplit.Panel1.Padding = new Padding(0, 0, 10, 0);
        mainSplit.Panel2.Padding = new Padding(10, 0, 0, 0);

        // ================= LEFT: 1. Select Category & Quick Add =================
        var leftContainer = CreateDarkPanel(AtelierTheme.Canvas);
        leftContainer.Dock = DockStyle.Fill;

        _showcase = new GoldShowcaseControl { Dock = DockStyle.Fill };

        // Step 2: Spacious, Uncluttered Action Strip (154px height -> zero clipping)
        var simpleBar = new PanelControl { Dock = DockStyle.Bottom, Height = 154, Padding = new Padding(16, 12, 16, 12) };
        AtelierTheme.StyleCard(simpleBar);

        var simpleTop = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        simpleTop.Dock = DockStyle.Top;
        simpleTop.Height = 32;

        _lockRateBtn = new SimpleButton { Text = "Kuru Kilitle (F10)", Dock = DockStyle.Right, Width = 140, Height = 28 };
        AtelierTheme.StyleGhostButton(_lockRateBtn);
        _lockRateBtn.Appearance.Font = FontSmallBold;
        _lockRateBtn.Click += async (_, _) => await RunShortcutAsync(ToggleRateLockAsync, "Kur kilidi");

        _toggleAdvancedBtn = new SimpleButton { Text = "Gelişmiş (Terazi / AI)", Dock = DockStyle.Right, Width = 178, Height = 28 };
        AtelierTheme.StyleGhostButton(_toggleAdvancedBtn);
        _toggleAdvancedBtn.Appearance.Font = FontSmallBold;
        _toggleAdvancedBtn.Click += (_, _) => ToggleAdvanced();

        var lockSpacer = new PanelControl { Dock = DockStyle.Right, Width = 6, BorderStyle = BorderStyles.NoBorder, BackColor = AtelierTheme.SurfaceWhite };

        var step2Title = new LabelControl
        {
            Text = "ÖZEL GRAM / ADET EKLE",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        step2Title.Appearance.ForeColor = AtelierTheme.GoldHover;
        step2Title.Appearance.Font = FontSmallBold;
        step2Title.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        step2Title.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        step2Title.Appearance.Options.UseForeColor = true;
        step2Title.Appearance.Options.UseFont = true;

        // Dock Fill after Dock Right so they never overlap
        simpleTop.Controls.Add(step2Title);
        simpleTop.Controls.Add(_lockRateBtn);
        simpleTop.Controls.Add(lockSpacer);
        simpleTop.Controls.Add(_toggleAdvancedBtn);

        var simpleGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, Padding = new Padding(0, 8, 0, 0), BackColor = AtelierTheme.SurfaceWhite };
        simpleGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
        simpleGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 14f));
        simpleGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38f));
        simpleGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28f));

        _gramSpin = CreateDecimalSpin(20.00m, 0.01m, 5000m, 0.50m, "N2");
        _gramSpin.Height = 34;
        _gramSpin.Properties.Appearance.Font = FontBigInputBold;
        _gramSpin.Properties.Appearance.Options.UseFont = true;
        _gramSpin.Properties.AppearanceFocused.Font = FontBigInputBold;
        _gramSpin.Properties.AppearanceFocused.Options.UseFont = true;

        _qtySpin = CreateDecimalSpin(1m, 1m, 500m, 1m, "N0");
        _qtySpin.Height = 34;
        _qtySpin.Properties.Appearance.Font = FontBigInputBold;
        _qtySpin.Properties.Appearance.Options.UseFont = true;
        _qtySpin.Properties.AppearanceFocused.Font = FontBigInputBold;
        _qtySpin.Properties.AppearanceFocused.Options.UseFont = true;

        var previewBox = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(12, 6, 12, 6), Margin = new Padding(2, 4, 2, 4) };
        AtelierTheme.StyleCard(previewBox, AtelierTheme.GoldSoftBg, AtelierTheme.BorderSubtle);

        _previewPriceLbl = new LabelControl
        {
            Text = "Kur Bekleniyor",
            Dock = DockStyle.Top,
            Height = 34,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _previewPriceLbl.Appearance.ForeColor = AtelierTheme.GoldHover;
        _previewPriceLbl.Appearance.Font = FontPreviewPriceBold;
        _previewPriceLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _previewPriceLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _previewPriceLbl.Appearance.Options.UseForeColor = true;
        _previewPriceLbl.Appearance.Options.UseFont = true;

        _previewDetailLbl = new LabelControl
        {
            Text = "20,00 gr · 22 Ayar (916)",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _previewDetailLbl.Appearance.ForeColor = AtelierTheme.GoldDark;
        _previewDetailLbl.Appearance.Font = FontSmallBold;
        _previewDetailLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _previewDetailLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _previewDetailLbl.Appearance.Options.UseForeColor = true;
        _previewDetailLbl.Appearance.Options.UseFont = true;

        previewBox.Controls.Add(_previewDetailLbl);
        previewBox.Controls.Add(_previewPriceLbl);

        _addLineBtn = new SimpleButton { Text = "+ Sepete Ekle", Dock = DockStyle.Fill };
        AtelierTheme.StyleGoldButton(_addLineBtn);
        _addLineBtn.Appearance.Font = FontPrimaryBtnBold;
        _addLineBtn.Click += (_, _) => AddCurrentDraftToCart();
        var addWrap = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        addWrap.Dock = DockStyle.Fill;
        addWrap.Padding = new Padding(10, 6, 0, 6);
        addWrap.Controls.Add(_addLineBtn);

        simpleGrid.Controls.Add(WrapField("Gram (gr)", _gramSpin, AtelierTheme.SurfaceWhite), 0, 0);
        simpleGrid.Controls.Add(WrapField("Adet", _qtySpin, AtelierTheme.SurfaceWhite), 1, 0);
        simpleGrid.Controls.Add(previewBox, 2, 0);
        simpleGrid.Controls.Add(addWrap, 3, 0);

        simpleBar.Controls.Add(simpleGrid);
        simpleBar.Controls.Add(simpleTop);

        // Collapsible Advanced Drawer (Scale, Karat/Milyem, Workmanship, Fire, Catalog, AI Quick Command)
        _advancedPanel = new PanelControl { Dock = DockStyle.Bottom, Height = 256, Padding = new Padding(14, 10, 14, 10), Visible = false };
        AtelierTheme.StyleCard(_advancedPanel, AtelierTheme.SurfaceSoft);

        var advTbl = new TableLayoutPanel { Dock = DockStyle.Top, Height = 162, ColumnCount = 4, RowCount = 3, BackColor = AtelierTheme.SurfaceSoft };
        for (int i = 0; i < 4; i++) advTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        advTbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        advTbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        advTbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));

        _milyemSpin = CreateDecimalSpin(0.916m, 0.100m, 1.000m, 0.001m, "N3");
        _workMilyemSpin = CreateDecimalSpin(0.018m, 0m, 0.500m, 0.001m, "N3");
        _workTlSpin = CreateDecimalSpin(0m, 0m, 500000m, 100m, "N0");
        _scrapFireSpin = CreateDecimalSpin(0m, 0m, 0.200m, 0.005m, "N3");
        _customDescEdit = new TextEdit { Text = "Adana Burma Bilezik" };
        AtelierTheme.StyleTextEdit(_customDescEdit);

        _karatCombo = CreateDarkCombo();
        _karatCombo.Properties.Items.AddRange(new object[] { PurityKarat.Ayar24, PurityKarat.Ayar22, PurityKarat.Ayar18, PurityKarat.Ayar14, PurityKarat.Ayar8 });
        _karatCombo.SelectedItem = PurityKarat.Ayar22;

        _productCombo = CreateDarkCombo();

        _karatCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_karatCombo.SelectedItem is PurityKarat k)
            {
                _milyemSpin.Value = k.StandardMilyem();
                UpdateLivePreview();
            }
        };
        _productCombo.SelectedIndexChanged += (_, _) =>
        {
            if (!_suppressCatalogSelection) OnCatalogProductSelected();
        };

        _scaleBtn = new SimpleButton { Text = "Terazi (Demo)", Dock = DockStyle.Fill };
        AtelierTheme.StyleGhostButton(_scaleBtn);
        _scaleBtn.Click += async (_, _) => await ReadFromScaleAsync(_scaleBtn);
        var scaleWrap = CreateDarkPanel(AtelierTheme.SurfaceSoft);
        scaleWrap.Dock = DockStyle.Fill;
        scaleWrap.Padding = new Padding(0, 18, 0, 4);
        scaleWrap.Controls.Add(_scaleBtn);

        advTbl.Controls.Add(WrapField("Ayar", _karatCombo, AtelierTheme.SurfaceSoft), 0, 0);
        advTbl.Controls.Add(WrapField("Milyem", _milyemSpin, AtelierTheme.SurfaceSoft), 1, 0);
        advTbl.Controls.Add(WrapField("İşçilik (Milyem)", _workMilyemSpin, AtelierTheme.SurfaceSoft), 2, 0);
        advTbl.Controls.Add(WrapField("Sabit İşçilik (₺)", _workTlSpin, AtelierTheme.SurfaceSoft), 3, 0);

        advTbl.Controls.Add(WrapField("Stoktan Seç", _productCombo, AtelierTheme.SurfaceSoft), 0, 1);
        var descWrap = WrapField("Ürün / Açıklama", _customDescEdit, AtelierTheme.SurfaceSoft);
        advTbl.Controls.Add(descWrap, 1, 1);
        advTbl.SetColumnSpan(descWrap, 2);
        advTbl.Controls.Add(scaleWrap, 3, 1);

        advTbl.Controls.Add(WrapField("Hurda Fire (Milyem)", _scrapFireSpin, AtelierTheme.SurfaceSoft), 0, 2);

        var aiRow = CreateDarkPanel(AtelierTheme.SurfaceSoft);
        aiRow.Dock = DockStyle.Bottom;
        aiRow.Height = 66;
        var aiTop = CreateDarkPanel(AtelierTheme.SurfaceSoft);
        aiTop.Dock = DockStyle.Top;
        aiTop.Height = 34;
        var aiCap = new LabelControl { Text = "AI Hızlı Komut:", Dock = DockStyle.Left, Width = 108, AutoSizeMode = LabelAutoSizeMode.None, BackColor = Color.Transparent, UseMnemonic = false };
        aiCap.Appearance.ForeColor = AtelierTheme.GoldDark;
        aiCap.Appearance.Font = FontSmallBold;
        aiCap.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        aiCap.Appearance.Options.UseForeColor = true;
        aiCap.Appearance.Options.UseFont = true;

        _aiCmdEdit = new TextEdit { Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(_aiCmdEdit);
        _aiCmdEdit.Properties.NullValuePrompt = "Örn: 18.4 gr 14 ayar hurda getirdi, 2 adet 20 gr burma alacak";
        _aiCmdEdit.Properties.NullValuePromptShowForEmptyValue = true;

        _aiBtn = new SimpleButton { Text = "Komutu Ekle", Dock = DockStyle.Right, Width = 122 };
        AtelierTheme.StyleGoldButton(_aiBtn);
        _aiBtn.Click += async (_, _) => await ApplyAiCommandAsync();
        _exBtn = new SimpleButton { Text = "Örnek", Dock = DockStyle.Right, Width = 68 };
        AtelierTheme.StyleGhostButton(_exBtn);
        _exBtn.Click += (_, _) => { _aiCmdEdit.Text = "18.4 gr 14 ayar hurda getirdi, 2 adet 20 gr 22 ayar adana burma + 1 çeyrek alacak"; _aiCmdEdit.Focus(); };
        aiTop.Controls.Add(_aiCmdEdit);
        aiTop.Controls.Add(_exBtn);
        aiTop.Controls.Add(_aiBtn);
        aiTop.Controls.Add(aiCap);

        _aiFeedbackLabel = new LabelControl
        {
            Text = "Doğal cümleyle yazıp Enter ile tek tıkla satış + hurda takası başlatabilirsiniz.",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _aiFeedbackLabel.Appearance.ForeColor = AtelierTheme.InkSecondary;
        _aiFeedbackLabel.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _aiFeedbackLabel.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _aiFeedbackLabel.Appearance.Options.UseForeColor = true;
        aiRow.Controls.Add(_aiFeedbackLabel);
        aiRow.Controls.Add(aiTop);

        _advancedPanel.Controls.Add(aiRow);
        _advancedPanel.Controls.Add(advTbl);

        var leftSpacer = CreateDarkPanel(AtelierTheme.Canvas);
        leftSpacer.Dock = DockStyle.Bottom;
        leftSpacer.Height = 10;

        leftContainer.Controls.Add(_showcase);
        leftContainer.Controls.Add(leftSpacer);
        leftContainer.Controls.Add(simpleBar);
        leftContainer.Controls.Add(_advancedPanel);
        mainSplit.Panel1.Controls.Add(leftContainer);

        // ================= RIGHT: 2. Single Unified Cart & Fast Checkout =================
        var cartCard = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(16) };
        AtelierTheme.StyleCard(cartCard);

        var cartHead = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        cartHead.Dock = DockStyle.Top;
        cartHead.Height = 34;

        _clearBtn = new SimpleButton { Text = "Temizle", Dock = DockStyle.Right, Width = 78 };
        AtelierTheme.StyleGhostButton(_clearBtn);
        _clearBtn.Appearance.Font = FontSmallBold;
        _clearBtn.Click += (_, _) => ClearCart();

        var holdSpacer = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        holdSpacer.Dock = DockStyle.Right;
        holdSpacer.Width = 6;

        _holdCartBtn = new SimpleButton { Text = "Beklet", Dock = DockStyle.Right, Width = 92 };
        AtelierTheme.StyleGhostButton(_holdCartBtn);
        _holdCartBtn.Appearance.Font = FontSmallBold;
        _holdCartBtn.Click += (_, _) => ToggleHoldCart();

        var cartTitle = AtelierTheme.CreateSectionTitle("Kasa Sepeti");
        cartTitle.Dock = DockStyle.Fill;

        cartHead.Controls.Add(cartTitle);
        cartHead.Controls.Add(_clearBtn);
        cartHead.Controls.Add(holdSpacer);
        cartHead.Controls.Add(_holdCartBtn);

        var acctPanel = new TableLayoutPanel { Dock = DockStyle.Top, Height = 64, ColumnCount = 2, BackColor = AtelierTheme.SurfaceWhite, Padding = new Padding(0, 4, 0, 2) };
        acctPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));
        acctPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));
        _accountCombo = CreateDarkCombo();
        _paymentCombo = CreateDarkCombo();
        _paymentCombo.Properties.Items.AddRange(new[]
        {
            "Nakit TL",
            "Kredi Kartı POS",
            "Havale / EFT",
            "USD Nakit",
            "Parçalı Ödeme (Nakit / POS / Havale / Cari)",
            "Cari Hesaba Yaz"
        });
        _paymentCombo.SelectedIndex = 0;
        _paymentCombo.SelectedIndexChanged += (_, _) => UpdateCheckoutSummary();

        _quickCustBtn = new SimpleButton { Text = "+ Yeni", Dock = DockStyle.Right, Width = 68 };
        AtelierTheme.StyleGoldButton(_quickCustBtn);
        _quickCustBtn.Appearance.Font = FontSmallBold;
        _quickCustBtn.Click += async (_, _) => await OpenQuickAddCustomerDialogAsync();

        var acctInputRow = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        acctInputRow.Height = 32;
        _accountCombo.Dock = DockStyle.Fill;
        acctInputRow.Controls.Add(_accountCombo);
        acctInputRow.Controls.Add(new PanelControl { Dock = DockStyle.Right, Width = 6, BorderStyle = BorderStyles.NoBorder, BackColor = AtelierTheme.SurfaceWhite });
        acctInputRow.Controls.Add(_quickCustBtn);

        acctPanel.Controls.Add(WrapField("Müşteri / Cari", acctInputRow, AtelierTheme.SurfaceWhite), 0, 0);
        acctPanel.Controls.Add(WrapField("Ödeme Şekli", _paymentCombo, AtelierTheme.SurfaceWhite), 1, 0);

        // Single Unified Cart Container (Zero vertical cramming!)
        var cartToolbar = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        cartToolbar.Dock = DockStyle.Top;
        cartToolbar.Height = 32;
        cartToolbar.Padding = new Padding(0, 4, 0, 2);

        _delRowBtn = new SimpleButton { Text = "Satırı Sil", Dock = DockStyle.Right, Width = 90, Enabled = false };
        AtelierTheme.StyleDangerButton(_delRowBtn);
        _delRowBtn.Appearance.Font = FontSmallBold;
        _delRowBtn.Click += (_, _) => DeleteSelectedCartRow();

        var editRowSpacer = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        editRowSpacer.Dock = DockStyle.Right;
        editRowSpacer.Width = 6;

        _editRowBtn = new SimpleButton { Text = "Düzenle", Dock = DockStyle.Right, Width = 82, Enabled = false };
        AtelierTheme.StyleGhostButton(_editRowBtn);
        _editRowBtn.Appearance.Font = FontSmallBold;
        _editRowBtn.Click += (_, _) => EditSelectedCartRow();

        var itemsTitle = AtelierTheme.CreateSectionTitle("Sepetteki Kalemler");
        itemsTitle.Dock = DockStyle.Fill;

        cartToolbar.Controls.Add(itemsTitle);
        cartToolbar.Controls.Add(_editRowBtn);
        cartToolbar.Controls.Add(editRowSpacer);
        cartToolbar.Controls.Add(_delRowBtn);

        _cartGrid = new GridControl { Dock = DockStyle.Fill, BackColor = AtelierTheme.SurfaceWhite, Margin = new Padding(0, 4, 0, 8) };
        _cartGridView = new GridView(_cartGrid);
        _cartGrid.MainView = _cartGridView;
        StyleCartGrid(_cartGridView);

        var cTip = _cartGridView.Columns.AddVisible("Tip", "Tür");
        if (cTip is not null) cTip.Width = 64;
        _cartGridView.Columns.AddVisible("Aciklama", "Ürün / Açıklama");
        var cMiktar = _cartGridView.Columns.AddVisible("Miktar", "Miktar");
        if (cMiktar is not null) cMiktar.Width = 92;
        AddNumCol(_cartGridView, "TutarTl", "Tutar (₺)", "+#,##0;-#,##0;0", 104);

        _cartGridView.RowCellStyle += OnCartRowCellStyle;

        var barcodeRow = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        barcodeRow.Dock = DockStyle.Top;
        barcodeRow.Height = 34;
        barcodeRow.Padding = new Padding(0, 2, 0, 4);

        _barcodeEdit = new TextEdit { Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(_barcodeEdit);
        _barcodeEdit.Properties.NullValuePrompt = "Barkod okut / yaz + Enter (F9) (örn: KYM-22B-020)";
        _barcodeEdit.Properties.NullValuePromptShowForEmptyValue = true;
        _barcodeEdit.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                await AddProductByBarcodeAsync();
            }
        };

        _barcodeAddBtn = new SimpleButton { Text = "Barkod Ekle (F9)", Dock = DockStyle.Right, Width = 118 };
        AtelierTheme.StyleGhostButton(_barcodeAddBtn);
        _barcodeAddBtn.Appearance.Font = AtelierTheme.FontGridBold;
        _barcodeAddBtn.Click += async (_, _) => await AddProductByBarcodeAsync();

        var barcodeSpacer = new PanelControl { Dock = DockStyle.Right, Width = 6, BorderStyle = BorderStyles.NoBorder, BackColor = AtelierTheme.SurfaceWhite };
        barcodeRow.Controls.Add(_barcodeEdit);
        barcodeRow.Controls.Add(barcodeSpacer);
        barcodeRow.Controls.Add(_barcodeAddBtn);

        _posStatusBanner = new PanelControl { Dock = DockStyle.Top, Height = 28, Padding = new Padding(8, 2, 8, 2), Visible = false };
        AtelierTheme.StyleCard(_posStatusBanner, AtelierTheme.WarningBg, AtelierTheme.Warning);
        _posStatusLbl = new LabelControl
        {
            Text = string.Empty,
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _posStatusLbl.Appearance.ForeColor = AtelierTheme.Warning;
        _posStatusLbl.Appearance.Font = FontSmallBold;
        _posStatusLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _posStatusLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _posStatusLbl.Appearance.Options.UseForeColor = true;
        _posStatusLbl.Appearance.Options.UseFont = true;
        _posStatusBanner.Controls.Add(_posStatusLbl);

        var cartGridHost = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        cartGridHost.Dock = DockStyle.Fill;
        cartGridHost.Padding = new Padding(0, 2, 0, 10);
        cartGridHost.Controls.Add(_cartGrid);
        cartGridHost.Controls.Add(_posStatusBanner);
        cartGridHost.Controls.Add(barcodeRow);
        cartGridHost.Controls.Add(cartToolbar);

        // Spacious Summary & Fast Checkout Card (212px -> zero clipping at narrow Panel2)
        var summaryCard = new PanelControl { Dock = DockStyle.Bottom, Height = 212, Padding = new Padding(14, 10, 14, 10) };
        AtelierTheme.StyleCard(summaryCard, AtelierTheme.GoldSoftBg, AtelierTheme.BorderGold);

        _summaryHasLbl = new LabelControl
        {
            Text = "Satış: 0,000 gr · Hurda: 0,000 gr · Net Has: 0,000 gr",
            Dock = DockStyle.Top,
            Height = 22,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _summaryHasLbl.Appearance.ForeColor = AtelierTheme.InkSecondary;
        _summaryHasLbl.Appearance.Font = FontSmallBold;
        _summaryHasLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _summaryHasLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _summaryHasLbl.Appearance.Options.UseForeColor = true;
        _summaryHasLbl.Appearance.Options.UseFont = true;

        var discountRow = CreateDarkPanel(AtelierTheme.GoldSoftBg);
        discountRow.Dock = DockStyle.Top;
        discountRow.Height = 34;
        discountRow.Padding = new Padding(0, 4, 0, 2);

        var discountLbl = new LabelControl
        {
            Text = "İskonto (₺):",
            Dock = DockStyle.Left,
            Width = 92,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        discountLbl.Appearance.ForeColor = AtelierTheme.GoldDark;
        discountLbl.Appearance.Font = FontSmallBold;
        discountLbl.Appearance.Options.UseForeColor = true;
        discountLbl.Appearance.Options.UseFont = true;
        discountLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;

        _discountSpin = CreateDecimalSpin(0m, 0m, 10_000_000m, 50m, "N2", wirePreview: false);
        _discountSpin.Dock = DockStyle.Left;
        _discountSpin.Width = 118;
        _discountSpin.Properties.Appearance.Font = FontDiscountBold;
        _discountSpin.Properties.Appearance.Options.UseFont = true;
        _discountSpin.Properties.AppearanceFocused.Font = FontDiscountBold;
        _discountSpin.Properties.AppearanceFocused.Options.UseFont = true;
        _discountSpin.ValueChanged += (_, _) => { if (!_updatingDiscount) UpdateCheckoutSummary(); };
        _discountSpin.EditValueChanged += (_, _) => { if (!_updatingDiscount) UpdateCheckoutSummaryFromEditValue(); };
        _discountSpin.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                _discountSpin.DoValidate();
                UpdateCheckoutSummary();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };

        _discountInfoLbl = new LabelControl
        {
            Text = "",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _discountInfoLbl.Appearance.ForeColor = AtelierTheme.InkSecondary;
        _discountInfoLbl.Appearance.Font = FontSmallRegular;
        _discountInfoLbl.Appearance.Options.UseForeColor = true;
        _discountInfoLbl.Appearance.Options.UseFont = true;
        _discountInfoLbl.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
        _discountInfoLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _discountInfoLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;

        discountRow.Controls.Add(_discountInfoLbl);
        discountRow.Controls.Add(_discountSpin);
        discountRow.Controls.Add(discountLbl);

        _summaryPayableLbl = new LabelControl
        {
            Text = "ÖDENECEK: 0,00 ₺",
            Dock = DockStyle.Top,
            Height = 62,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _summaryPayableLbl.Appearance.ForeColor = AtelierTheme.GoldHover;
        _summaryPayableLbl.Appearance.Font = FontPayableBold;
        _summaryPayableLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _summaryPayableLbl.Appearance.TextOptions.WordWrap = WordWrap.Wrap;
        _summaryPayableLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _summaryPayableLbl.Appearance.Options.UseForeColor = true;
        _summaryPayableLbl.Appearance.Options.UseFont = true;
        _summaryPayableLbl.Resize += (_, _) => FitPayableSummaryFont();

        var checkoutBtns = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 48, ColumnCount = 3, BackColor = AtelierTheme.GoldSoftBg };
        checkoutBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f));
        checkoutBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22f));
        checkoutBtns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22f));

        _completeBtn = new SimpleButton { Text = "Satışı Tamamla (F12)", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0) };
        AtelierTheme.StyleGoldButton(_completeBtn);
        _completeBtn.Appearance.Font = FontPrimaryBtnBold;
        _completeBtn.Click += async (_, _) => await CompleteTransactionAsync();

        _copyQuoteBtn = new SimpleButton { Text = "Teklif", Dock = DockStyle.Fill, Margin = new Padding(2, 0, 2, 0), Enabled = false };
        AtelierTheme.StyleGhostButton(_copyQuoteBtn);
        _copyQuoteBtn.Click += (_, _) => CopyQuoteToClipboard();

        _openReceiptBtn = new SimpleButton { Text = "Fiş", Dock = DockStyle.Fill, Margin = new Padding(6, 0, 0, 0), Enabled = false };
        AtelierTheme.StyleGhostButton(_openReceiptBtn);
        _openReceiptBtn.Click += (_, _) =>
        {
            if (_lastCompletedTxId > 0) _openReceiptCallback(_lastCompletedTxId);
        };

        checkoutBtns.Controls.Add(_completeBtn, 0, 0);
        checkoutBtns.Controls.Add(_copyQuoteBtn, 1, 0);
        checkoutBtns.Controls.Add(_openReceiptBtn, 2, 0);

        summaryCard.Controls.Add(checkoutBtns);
        summaryCard.Controls.Add(_summaryPayableLbl);
        summaryCard.Controls.Add(discountRow);
        summaryCard.Controls.Add(_summaryHasLbl);

        cartCard.Controls.Add(cartGridHost);
        cartCard.Controls.Add(summaryCard);
        cartCard.Controls.Add(acctPanel);
        cartCard.Controls.Add(cartHead);

        mainSplit.Panel2.Controls.Add(cartCard);
        Controls.Add(mainSplit);

        // Wire showcase events and Enter/Delete keyboard shortcuts
        _showcase.CategoryChanged += ApplyCategorySelection;
        _showcase.PresetSelected += ApplyPresetSelection;

        WireEnterToAdd(_gramSpin);
        WireEnterToAdd(_qtySpin);
        WireEnterToAdd(_milyemSpin);
        WireEnterToAdd(_workMilyemSpin);
        WireEnterToAdd(_workTlSpin);
        WireEnterToAdd(_scrapFireSpin);
        WireEnterToAdd(_customDescEdit);

        _aiCmdEdit.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                await ApplyAiCommandAsync();
            }
        };

        _cartGridView.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                DeleteSelectedCartRow();
                e.Handled = true;
                return;
            }
            if (e.Modifiers != Keys.None) return;
            if (e.KeyCode is Keys.Add or Keys.Oemplus)
            {
                AdjustSelectedSaleQuantity(1);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode is Keys.Subtract or Keys.OemMinus)
            {
                AdjustSelectedSaleQuantity(-1);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        };

        _cartGridView.DoubleClick += (_, _) => ShowSelectedCartRowDetail();

        ConfigureToolTips();
        LoadHeldCartsFromDisk();
        UpdateHoldCartButton();

        _rateService.OnRatesUpdated += HandleRatesUpdated;
        Load += async (_, _) =>
        {
            try
            {
                await RefreshDataAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoldPosView.Load] {ex}");
                if (!IsDisposed && !Disposing)
                    XtraMessageBox.Show($"Kasa ekranı verileri yüklenirken hata oluştu:\n{ex.Message}",
                        "Yükleme Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
    }

    private void OnCartRowCellStyle(object? sender, RowCellStyleEventArgs e)
    {
        if (_cartGridView.GetRow(e.RowHandle) is not CartDisplayRow row) return;
        if (e.Column.FieldName is not ("Tip" or "TutarTl")) return;

        e.Appearance.Font = AtelierTheme.FontGridBold;
        if (row.IsTradeIn)
        {
            e.Appearance.ForeColor = AtelierTheme.Success;
            e.Appearance.BackColor = AtelierTheme.SuccessBg;
        }
        else
        {
            e.Appearance.ForeColor = AtelierTheme.GoldHover;
        }
    }

    private static PanelControl CreateDarkPanel(Color backColor)
    {
        var p = new PanelControl { BorderStyle = BorderStyles.NoBorder, BackColor = backColor };
        p.LookAndFeel.UseDefaultLookAndFeel = false;
        p.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        p.Appearance.BackColor = backColor;
        p.Appearance.Options.UseBackColor = true;
        return p;
    }

    private static ComboBoxEdit CreateDarkCombo()
    {
        var cb = new ComboBoxEdit();
        cb.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        AtelierTheme.StyleComboBox(cb);
        return cb;
    }

    private static void StyleCartGrid(GridView view)
    {
        AtelierTheme.StyleGridView(view);
        view.OptionsView.ShowIndicator = false;
        view.OptionsCustomization.AllowFilter = false;
        view.OptionsMenu.EnableColumnMenu = false;
        view.BorderStyle = BorderStyles.NoBorder;
        view.RowHeight = 36;
        view.ColumnPanelRowHeight = 34;
    }

    private void WireEnterToAdd(BaseEdit editor)
    {
        editor.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            editor.DoValidate();
            UpdateLivePreview();
            AddCurrentDraftToCart();
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (editor is SpinEdit sp) sp.SelectAll();
        };
    }

    private void ToggleAdvanced()
    {
        _advancedVisible = !_advancedVisible;
        _advancedPanel.Visible = _advancedVisible;
        _toggleAdvancedBtn.Text = _advancedVisible ? "Gelişmişi Gizle" : "Gelişmiş (Terazi / AI)";
    }

    private static void AddNumCol(GridView view, string field, string caption, string fmt, int width)
    {
        var c = view.Columns.AddVisible(field, caption);
        if (c is null) return;
        c.Width = width;
        c.DisplayFormat.FormatType = FormatType.Numeric;
        c.DisplayFormat.FormatString = fmt;
    }

    private SpinEdit CreateDecimalSpin(decimal val, decimal min, decimal max, decimal inc, string format, bool wirePreview = true)
    {
        var sp = new SpinEdit();
        AtelierTheme.StyleSpinEdit(sp);
        sp.Properties.AllowMouseWheel = false;
        sp.Properties.MinValue = min;
        sp.Properties.MaxValue = max;
        sp.Properties.Increment = inc;
        sp.Properties.DisplayFormat.FormatType = FormatType.Numeric;
        sp.Properties.DisplayFormat.FormatString = format;
        sp.Properties.EditFormat.FormatType = FormatType.Numeric;
        sp.Properties.EditFormat.FormatString = format;
        sp.Value = val;
        if (wirePreview)
            sp.ValueChanged += (_, _) => UpdateLivePreview();
        return sp;
    }

    private static PanelControl WrapField(string label, Control editor, Color surfaceColor)
    {
        var p = CreateDarkPanel(surfaceColor);
        p.Dock = DockStyle.Fill;
        p.Padding = new Padding(0, 0, 8, 2);
        var l = new LabelControl
        {
            Text = label,
            Dock = DockStyle.Top,
            Height = 20,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        l.Appearance.ForeColor = AtelierTheme.InkSecondary;
        l.Appearance.Font = FontSmallBold;
        l.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        l.Appearance.Options.UseForeColor = true;
        l.Appearance.Options.UseFont = true;
        editor.Dock = DockStyle.Top;
        p.Controls.Add(editor);
        p.Controls.Add(l);
        return p;
    }

    private void ConfigureToolTips()
    {
        _toolTip.SetToolTip(_lockRateBtn, "Canlı altın kurunu kilitle veya kilidi aç (F10)");
        _toolTip.SetToolTip(_toggleAdvancedBtn, "Terazi, ayar/milyem, işçilik, hurda fire ve AI hızlı komut çekmecesini aç/kapat");
        _toolTip.SetToolTip(_addLineBtn, "Seçili gram ve adet bilgisini aktif sepete ekle (Enter)");
        _toolTip.SetToolTip(_scaleBtn, "Demo teraziden örnek gramaj değeri oku");
        _toolTip.SetToolTip(_aiBtn, "Yazılan doğal Türkçe komutu ayrıştırıp sepete ekle");
        _toolTip.SetToolTip(_exBtn, "AI hızlı komut kutusuna örnek bir işlem cümlesi yerleştir");
        _toolTip.SetToolTip(_clearBtn, "Aktif sepetteki tüm satış ve hurda kalemlerini temizle");
        _toolTip.SetToolTip(_holdCartBtn, "Aktif sepeti isimlendirerek beklemeye al veya bekleyen sepetleri çağır");
        _toolTip.SetToolTip(_quickCustBtn, "Yeni müşteri / cari kartı oluştur ve hemen seç");
        _toolTip.SetToolTip(_editRowBtn, "Seçili sepet satırının adet veya gram değerini düzenle");
        _toolTip.SetToolTip(_delRowBtn, "Seçili satırı sepetten sil (Delete)");
        _toolTip.SetToolTip(_barcodeAddBtn, "Barkodu okutulan veya yazılan stoklu ürünü sepete ekle (F9)");
        _toolTip.SetToolTip(_barcodeEdit, "Barkod alanına odaklanmak için F9 tuşunu kullanabilirsiniz");
        _toolTip.SetToolTip(_completeBtn, "Aktif satışı dondurulmuş kur ile onayla ve kaydet (F12)");
        _toolTip.SetToolTip(_copyQuoteBtn, "Müşteriye göndermek için WhatsApp fiyat teklifini panoya kopyala");
        _toolTip.SetToolTip(_openReceiptBtn, "Son tamamlanan işlemin satış/takas fişini aç");
    }

    private void ShowPosStatus(string message, Color foreColor, Color backColor)
    {
        if (IsDisposed || Disposing) return;
        _posStatusLbl.Text = message;
        _posStatusLbl.Appearance.ForeColor = foreColor;
        AtelierTheme.StyleCard(_posStatusBanner, backColor, foreColor);
        _posStatusBanner.Visible = true;
    }

    private void ClearPosStatus()
    {
        if (IsDisposed || Disposing) return;
        _posStatusBanner.Visible = false;
        _posStatusLbl.Text = string.Empty;
    }

    private void FocusBarcodeForNextScan()
    {
        if (IsDisposed || Disposing) return;
        BeginInvoke(() =>
        {
            if (IsDisposed || Disposing) return;
            _barcodeEdit.Focus();
            _barcodeEdit.SelectAll();
        });
    }

    public async Task UpdateRatesOnlyAsync()
    {
        if (_ratesLocked || _isCheckingOut) return;

        var rates = await _rateService.GetRatesAsync();
        if (_ratesLocked || _isCheckingOut || IsDisposed || Disposing) return;

        _hasSellRate = rates.FirstOrDefault(r => r.Code == "HAS")?.SellPrice ?? 0m;
        _hasBuyRate = rates.FirstOrDefault(r => r.Code == "HAS")?.BuyPrice ?? 0m;
        var usd = rates.FirstOrDefault(r => r.Code == "USD");
        _usdSellRate = usd?.SellPrice ?? 0m;
        _usdBuyRate = usd?.BuyPrice ?? 0m;
        _ceyrekSellRate = rates.FirstOrDefault(r => r.Code == "CEYREK")?.SellPrice ?? 0m;
        _yarimSellRate = rates.FirstOrDefault(r => r.Code == "YARIM")?.SellPrice ?? 0m;
        _tamSellRate = rates.FirstOrDefault(r => r.Code == "TAM")?.SellPrice ?? 0m;
        _ataSellRate = rates.FirstOrDefault(r => r.Code == "ATA")?.SellPrice ?? 0m;

        _hasRateAvailable = _hasSellRate > 0m && _hasBuyRate > 0m;

        var ayar22Sell = rates.FirstOrDefault(r => r.Code == "AYAR22")?.SellPrice ?? 0m;
        var ayar14Sell = rates.FirstOrDefault(r => r.Code == "AYAR14")?.SellPrice ?? 0m;

        if (_hasRateAvailable)
        {
            for (int i = 0; i < _saleCart.Count; i++)
            {
                var item = _saleCart[i];
                if (item.Category == GoldCategory.Sarrafiye)
                {
                    var updatedOverride = GetSarrafiyeUnitOverridePrice(item.ProductName, item.Category);
                    if (updatedOverride.HasValue && updatedOverride != item.UnitOverridePriceTl)
                        _saleCart[i] = item with { UnitOverridePriceTl = updatedOverride };
                }
            }
            if (_posStatusBanner.Visible && _posStatusLbl.Text.StartsWith("KUR YOK:", StringComparison.Ordinal))
                ClearPosStatus();
        }
        else
        {
            ShowPosStatus("KUR YOK: Canlı HAS kuru alınamadı. Kur gelene kadar satış kilitlidir.", AtelierTheme.Danger, AtelierTheme.DangerBg);
        }

        _showcase.UpdateLivePrices(_hasSellRate, _hasBuyRate, ayar22Sell, ayar14Sell, _ceyrekSellRate);
        UpdateLivePreview();
        BindCartGrids();
    }

    private async Task ToggleRateLockAsync()
    {
        _ratesLocked = !_ratesLocked;
        if (_ratesLocked)
        {
            _lockRateBtn.Text = _hasRateAvailable ? $"Kilitli: {_hasSellRate:N0} ₺ (F10)" : "Kilitli: Kur Yok (F10)";
            _lockRateBtn.Width = 170;
            AtelierTheme.StyleGoldButton(_lockRateBtn);
            _lockRateBtn.Appearance.Font = FontSmallBold;
            ShowPosStatus(_hasRateAvailable ? $"Kur kilitlendi: {_hasSellRate:N2} ₺/gr" : "Kur kilitlendi ancak geçerli kur bulunmuyor.", AtelierTheme.GoldHover, AtelierTheme.GoldSoftBg);
        }
        else
        {
            _lockRateBtn.Text = "Kuru Kilitle (F10)";
            _lockRateBtn.Width = 140;
            AtelierTheme.StyleGhostButton(_lockRateBtn);
            _lockRateBtn.Appearance.Font = FontSmallBold;
            await UpdateRatesOnlyAsync();
            if (_hasRateAvailable)
                ShowPosStatus($"Kur kilidi açıldı. Güncel HAS: {_hasSellRate:N2} ₺/gr", AtelierTheme.Success, AtelierTheme.SuccessBg);
        }
    }

    private async Task AddProductByBarcodeAsync()
    {
        var code = _barcodeEdit.Text?.Trim();
        if (string.IsNullOrWhiteSpace(code)) return;

        Product? prod;
        try
        {
            prod = _products.FirstOrDefault(p => string.Equals(p.Barcode, code, StringComparison.OrdinalIgnoreCase));
            if (prod is null)
            {
                await using var db = await _dbFactory.CreateDbContextAsync();
                prod = await db.Products.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.IsActive && p.Barcode.ToLower() == code.ToLower());
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GoldPosView.AddProductByBarcodeAsync] {ex}");
            if (!IsDisposed && !Disposing)
            {
                ShowPosStatus($"Barkod sorgu hatası: {ex.Message}", AtelierTheme.Danger, AtelierTheme.DangerBg);
                FocusBarcodeForNextScan();
            }
            return;
        }

        if (prod is null)
        {
            ShowPosStatus($"'{code}' barkoduna ait aktif ürün bulunamadı.", AtelierTheme.Warning, AtelierTheme.WarningBg);
            FocusBarcodeForNextScan();
            return;
        }

        if (prod.StockQuantity <= 0)
        {
            ShowPosStatus($"'{prod.Name}' stokta tükenmiş görünüyor (Mevcut: {prod.StockQuantity}).", AtelierTheme.Danger, AtelierTheme.DangerBg);
            FocusBarcodeForNextScan();
            return;
        }

        var overridePrice = GetSarrafiyeUnitOverridePrice(prod.Name, prod.Category);
        var existingIdx = _saleCart.FindIndex(x => x.ProductId == prod.Id);
        if (existingIdx >= 0)
        {
            var current = _saleCart[existingIdx];
            if (current.Quantity + 1 > prod.StockQuantity)
            {
                ShowPosStatus($"'{prod.Name}' için stok sınırına ({prod.StockQuantity} adet) ulaşıldı.", AtelierTheme.Warning, AtelierTheme.WarningBg);
                FocusBarcodeForNextScan();
                return;
            }
            _saleCart[existingIdx] = current with
            {
                Quantity = current.Quantity + 1,
                UnitOverridePriceTl = overridePrice ?? current.UnitOverridePriceTl
            };
        }
        else
        {
            _saleCart.Add(new SaleLineInput(
                prod.Name,
                prod.Category,
                prod.Karat,
                prod.Gram,
                prod.Milyem,
                1,
                prod.WorkmanshipMilyem,
                prod.WorkmanshipTl,
                prod.Id,
                overridePrice));
            _cartAddOrder.Add(false);
        }

        ShowPosStatus($"Barkod eklendi: {prod.Name} ({prod.Barcode})", AtelierTheme.Success, AtelierTheme.SuccessBg);
        _barcodeEdit.Text = string.Empty;
        FocusBarcodeForNextScan();
        BindCartGrids();
    }

    private decimal? GetSarrafiyeUnitOverridePrice(string? description, GoldCategory category)
    {
        if (category != GoldCategory.Sarrafiye || string.IsNullOrWhiteSpace(description))
            return null;

        var low = description.ToLower(CultureInfo.GetCultureInfo("tr-TR"));
        if (low.Contains("çeyrek") || low.Contains("ceyrek")) return _ceyrekSellRate > 0m ? _ceyrekSellRate : null;
        if (low.Contains("yarım") || low.Contains("yarim")) return _yarimSellRate > 0m ? _yarimSellRate : null;
        if (low.Contains("ata") || low.Contains("cumhuriyet")) return _ataSellRate > 0m ? _ataSellRate : null;
        if (low.Contains("tam") || low.Contains("ziynet")) return _tamSellRate > 0m ? _tamSellRate : null;
        return null;
    }

    public async Task RefreshDataAsync()
    {
        try
        {
            await UpdateRatesOnlyAsync();
            if (IsDisposed || Disposing) return;

            await using var db = await _dbFactory.CreateDbContextAsync();
            _products = await db.Products.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Category).ThenBy(p => p.Gram).ToListAsync();
            _accounts = await db.Accounts.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
            if (IsDisposed || Disposing) return;

            var selectedAccountId = (_accountCombo.SelectedItem as AccountOption)?.Id;
            _accountCombo.Properties.Items.Clear();
            int restoreIdx = -1;
            int retailIdx = -1;
            for (int i = 0; i < _accounts.Count; i++)
            {
                var acc = _accounts[i];
                _accountCombo.Properties.Items.Add(new AccountOption(acc.Id, acc.Name, acc.Phone));
                if (selectedAccountId.HasValue && acc.Id == selectedAccountId.Value)
                    restoreIdx = i;
                if (retailIdx < 0 && acc.Name.Contains("Perakende", StringComparison.OrdinalIgnoreCase))
                    retailIdx = i;
            }
            if (_accountCombo.Properties.Items.Count > 0)
                _accountCombo.SelectedIndex = restoreIdx >= 0 ? restoreIdx : (retailIdx >= 0 ? retailIdx : 0);

            ReloadCatalogCombo();
            UpdateLivePreview();
            BindCartGrids();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GoldPosView.RefreshDataAsync] {ex}");
            if (!IsDisposed && !Disposing)
                XtraMessageBox.Show($"Kasa verileri yenilenirken veritabanı hatası oluştu:\n{ex.Message}",
                    "Veri Yenileme Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ApplyCategorySelection(string categoryId)
    {
        _selectedCategoryId = categoryId;
        _currentCategory = JewelryEnumExtensions.FromShowcaseId(categoryId);
        ResetCatalogSelection();

        switch (categoryId)
        {
            case "burma":
                _karatCombo.SelectedItem = PurityKarat.Ayar22;
                _milyemSpin.Value = 0.916m;
                _gramSpin.Value = 20m;
                _workMilyemSpin.Value = 0.018m;
                _workTlSpin.Value = 0m;
                _customDescEdit.Text = "Adana Burma Bilezik";
                break;
            case "kulce":
                _karatCombo.SelectedItem = PurityKarat.Ayar24;
                _milyemSpin.Value = 0.995m;
                _gramSpin.Value = 5m;
                _workMilyemSpin.Value = 0.005m;
                _workTlSpin.Value = 0m;
                _customDescEdit.Text = "24 Ayar Külçe Altın";
                break;
            case "sarrafiye":
                _karatCombo.SelectedItem = PurityKarat.Ayar22;
                _milyemSpin.Value = 0.916m;
                _gramSpin.Value = 1.75m;
                _workMilyemSpin.Value = 0.025m;
                _workTlSpin.Value = 0m;
                _customDescEdit.Text = "Darphane Çeyrek Altın";
                break;
            case "taki14":
                _karatCombo.SelectedItem = PurityKarat.Ayar14;
                _milyemSpin.Value = 0.585m;
                _gramSpin.Value = 3.5m;
                _workMilyemSpin.Value = 0.080m;
                _workTlSpin.Value = 1200m;
                _customDescEdit.Text = "14 Ayar Tektaş Yüzük";
                break;
            case "hurda":
                _karatCombo.SelectedItem = PurityKarat.Ayar14;
                _milyemSpin.Value = 0.585m;
                _gramSpin.Value = 10m;
                _workMilyemSpin.Value = 0m;
                _workTlSpin.Value = 0m;
                _customDescEdit.Text = "14 Ayar Hurda Altın";
                break;
        }

        _addLineBtn.Text = categoryId == "hurda" ? "+ Hurdaya Ekle" : "+ Sepete Ekle";
        ReloadCatalogCombo(resetSelection: true);
        UpdateLivePreview();
    }

    private void ApplyPresetSelection(string itemId, string presetId, string label, decimal gram)
    {
        ResetCatalogSelection();
        _qtySpin.Value = 1m;
        _gramSpin.Value = gram;
        _scrapFireSpin.Value = 0m;
        _workMilyemSpin.Value = 0m;
        if (itemId != "taki14")
            _workTlSpin.Value = 0m;

        if (itemId == "hurda")
        {
            var k = presetId switch
            {
                "hurda-22" => PurityKarat.Ayar22,
                "hurda-18" => PurityKarat.Ayar18,
                "hurda-8" => PurityKarat.Ayar8,
                _ => PurityKarat.Ayar14
            };
            _karatCombo.SelectedItem = k;
            _milyemSpin.Value = k.StandardMilyem();
            _customDescEdit.Text = $"{k.ToTurkishLabel()} Hurda";
        }
        else if (itemId == "sarrafiye")
        {
            _workMilyemSpin.Value = 0m;
            _customDescEdit.Text = $"Darphane {label}";
        }
        else
        {
            _customDescEdit.Text = $"{_currentCategory.ToTurkishLabel()} ({label})";
        }
        UpdateLivePreview();
        AddCurrentDraftToCart();
    }

    private void ResetCatalogSelection()
    {
        if (_productCombo.Properties.Items.Count == 0) return;
        _suppressCatalogSelection = true;
        try
        {
            _productCombo.SelectedIndex = 0;
        }
        finally
        {
            _suppressCatalogSelection = false;
        }
    }

    private void ReloadCatalogCombo(bool resetSelection = false)
    {
        var prevProductId = resetSelection ? null : (_productCombo.SelectedItem as ProductOption)?.Id;
        _suppressCatalogSelection = true;
        try
        {
            _productCombo.Properties.Items.Clear();
            _productCombo.Properties.Items.Add(new ProductOption(0, "-- Serbest Gram Girişi --"));
            int restoreIdx = 0;
            int idx = 1;
            foreach (var p in _products.Where(p => p.Category == _currentCategory))
            {
                _productCombo.Properties.Items.Add(new ProductOption(p.Id, $"{p.Name} ({p.Gram:0.##}g)"));
                if (prevProductId.HasValue && p.Id == prevProductId.Value)
                    restoreIdx = idx;
                idx++;
            }
            _productCombo.SelectedIndex = restoreIdx;
        }
        finally
        {
            _suppressCatalogSelection = false;
        }
    }

    private void OnCatalogProductSelected()
    {
        if (_productCombo.SelectedItem is not ProductOption opt || opt.Id == 0) return;
        var p = _products.FirstOrDefault(x => x.Id == opt.Id);
        if (p is null) return;
        _customDescEdit.Text = p.Name;
        _karatCombo.SelectedItem = p.Karat;
        _milyemSpin.Value = p.Milyem;
        _gramSpin.Value = p.Gram;
        _workMilyemSpin.Value = p.WorkmanshipMilyem;
        _workTlSpin.Value = p.WorkmanshipTl;
        UpdateLivePreview();
    }

    private async Task ReadFromScaleAsync(SimpleButton btn)
    {
        btn.Enabled = false;
        btn.Text = "Tartılıyor...";
        await Task.Delay(220);
        var baseVal = _gramSpin.Value > 0m ? _gramSpin.Value : 18.40m;
        var jitter = (decimal)Random.Shared.Next(-12, 13) / 100m;
        _gramSpin.Value = Math.Max(0.25m, decimal.Round(baseVal + jitter, 2));
        btn.Text = "Terazi (Demo)";
        btn.Enabled = true;
    }

    private void UpdateLivePreview()
    {
        if (_karatCombo is null || _gramSpin is null || _milyemSpin is null || _qtySpin is null ||
            _workMilyemSpin is null || _workTlSpin is null || _scrapFireSpin is null ||
            _customDescEdit is null || _productCombo is null || _previewPriceLbl is null || _previewDetailLbl is null)
            return;

        if (!_hasRateAvailable)
        {
            _previewPriceLbl.Text = "Kur Bekleniyor";
            _previewDetailLbl.Text = "Canlı HAS kuru alınamadı";
            return;
        }

        var karat = _karatCombo.SelectedItem is PurityKarat k ? k : PurityKarat.Ayar22;
        if (_selectedCategoryId == "hurda")
        {
            var res = _mathEngine.CalculateTradeInLine(
                new TradeInLineInput(_customDescEdit.Text, karat, _gramSpin.Value, _milyemSpin.Value, _scrapFireSpin.Value),
                _hasBuyRate);
            _previewPriceLbl.Text = $"{res.LineTotalTl:N0} ₺";
            _previewDetailLbl.Text = $"Hurda Alım · {res.EffectiveHasGram:N3} gr has";
        }
        else
        {
            var prodId = _productCombo.SelectedItem is ProductOption po && po.Id > 0 ? (int?)po.Id : null;
            var overridePrice = GetSarrafiyeUnitOverridePrice(_customDescEdit.Text, _currentCategory);
            var res = _mathEngine.CalculateSaleLine(
                new SaleLineInput(_customDescEdit.Text, _currentCategory, karat, _gramSpin.Value, _milyemSpin.Value, (int)_qtySpin.Value, _workMilyemSpin.Value, _workTlSpin.Value, prodId, overridePrice),
                _hasSellRate);
            _previewPriceLbl.Text = $"{res.LineTotalTl:N0} ₺";
            _previewDetailLbl.Text = overridePrice.HasValue
                ? $"Darphane · {(int)Math.Max(1m, _qtySpin.Value)} adet ({overridePrice.Value:N0} ₺/ad)"
                : $"{res.TotalGram:N2} gr · {karat.ToTurkishLabel()}";
        }
    }

    private void AddCurrentDraftToCart()
    {
        var karat = _karatCombo.SelectedItem is PurityKarat k ? k : PurityKarat.Ayar22;
        if (_selectedCategoryId == "hurda")
        {
            _tradeInCart.Add(new TradeInLineInput(
                string.IsNullOrWhiteSpace(_customDescEdit.Text) ? $"{karat.ToTurkishLabel()} Hurda" : _customDescEdit.Text,
                karat, _gramSpin.Value, _milyemSpin.Value, _scrapFireSpin.Value));
            _cartAddOrder.Add(true);
        }
        else
        {
            var prodId = _productCombo.SelectedItem is ProductOption po && po.Id > 0 ? (int?)po.Id : null;
            var qty = Math.Max(1, (int)_qtySpin.Value);
            if (prodId.HasValue)
            {
                var prod = _products.FirstOrDefault(p => p.Id == prodId.Value);
                var inCart = _saleCart.Where(x => x.ProductId == prodId.Value).Sum(x => x.Quantity);
                if (prod is not null && inCart + qty > prod.StockQuantity)
                {
                    XtraMessageBox.Show($"'{prod.Name}' için stok yetersiz (Mevcut: {prod.StockQuantity}, Sepette: {inCart}).",
                        "Stok Yetersiz", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }
            var desc = string.IsNullOrWhiteSpace(_customDescEdit.Text) ? _currentCategory.ToTurkishLabel() : _customDescEdit.Text;
            var overridePrice = GetSarrafiyeUnitOverridePrice(desc, _currentCategory);
            _saleCart.Add(new SaleLineInput(
                desc,
                _currentCategory, karat, _gramSpin.Value, _milyemSpin.Value, qty, _workMilyemSpin.Value, _workTlSpin.Value, prodId, overridePrice));
            _cartAddOrder.Add(false);
        }
        BindCartGrids();
    }

    private void DeleteSelectedCartRow()
    {
        if (_cartGridView.GetFocusedRow() is not CartDisplayRow row) return;
        var confirm = XtraMessageBox.Show(
            $"'{row.Aciklama}' ({row.Miktar}) satırı sepetten silinecek. Onaylıyor musunuz?",
            "Satır Sil",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        int focusedHandle = _cartGridView.FocusedRowHandle;

        if (row.IsTradeIn)
        {
            if (row.SourceIndex < 0 || row.SourceIndex >= _tradeInCart.Count) return;
            _tradeInCart.RemoveAt(row.SourceIndex);
            RemoveCartOrderEntry(isTradeIn: true, row.SourceIndex);
        }
        else
        {
            if (row.SourceIndex < 0 || row.SourceIndex >= _saleCart.Count) return;
            _saleCart.RemoveAt(row.SourceIndex);
            RemoveCartOrderEntry(isTradeIn: false, row.SourceIndex);
        }

        BindCartGrids();
        int totalRows = _saleCart.Count + _tradeInCart.Count;
        if (totalRows > 0)
            _cartGridView.FocusedRowHandle = Math.Min(focusedHandle, totalRows - 1);
    }

    private void AdjustSelectedSaleQuantity(int delta)
    {
        if (_cartGridView.GetFocusedRow() is not CartDisplayRow row || row.IsTradeIn) return;
        if (row.SourceIndex < 0 || row.SourceIndex >= _saleCart.Count) return;

        var item = _saleCart[row.SourceIndex];
        var nextQty = item.Quantity + delta;
        if (nextQty < 1) return;

        if (delta > 0 && item.ProductId.HasValue)
        {
            var prod = _products.FirstOrDefault(p => p.Id == item.ProductId.Value);
            var otherInCart = _saleCart.Where((x, i) => i != row.SourceIndex && x.ProductId == item.ProductId.Value).Sum(x => x.Quantity);
            if (prod is not null && otherInCart + nextQty > prod.StockQuantity)
            {
                XtraMessageBox.Show(
                    $"'{prod.Name}' için stok sınırına ({prod.StockQuantity} adet) ulaşıldı.",
                    "Stok Yetersiz", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }

        int focusedHandle = _cartGridView.FocusedRowHandle;
        _saleCart[row.SourceIndex] = item with { Quantity = nextQty };
        BindCartGrids();
        if (focusedHandle >= 0 && focusedHandle < _cartGridView.RowCount)
            _cartGridView.FocusedRowHandle = focusedHandle;
    }

    private void EditSelectedCartRow()
    {
        if (_cartGridView.GetFocusedRow() is not CartDisplayRow row) return;
        EditCartRow(row);
    }

    private void EditCartRow(CartDisplayRow row)
    {
        int focusedHandle = _cartGridView.FocusedRowHandle;

        if (row.IsTradeIn)
        {
            if (row.SourceIndex < 0 || row.SourceIndex >= _tradeInCart.Count) return;
            var item = _tradeInCart[row.SourceIndex];

            using var dlg = new XtraForm
            {
                Text = "Hurda Kalemi Düzenle",
                Size = new Size(430, 250),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false
            };
            AtelierTheme.StyleDialog(dlg);
            dlg.BackColor = AtelierTheme.SurfaceWhite;
            dlg.Appearance.BackColor = AtelierTheme.SurfaceWhite;

            var tbl = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 3,
                Padding = new Padding(18),
                BackColor = AtelierTheme.SurfaceWhite
            };
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145f));
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            for (int i = 0; i < 3; i++) tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));

            var lblName = CreateDialogValueLabel(item.Description, AtelierTheme.GoldHover);
            var lblKarat = CreateDialogValueLabel($"{item.Karat.ToTurkishLabel()} (Milyem: {item.Milyem:N3})", AtelierTheme.InkPrimary);
            var spGram = CreateDecimalSpin(Math.Max(0.01m, item.Gram), 0.01m, 5000m, 0.50m, "N2", wirePreview: false);
            spGram.Dock = DockStyle.None;
            spGram.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            spGram.Margin = new Padding(0, 7, 0, 7);

            AddDialogRow(tbl, 0, "Açıklama", lblName);
            AddDialogRow(tbl, 1, "Ayar / Milyem", lblKarat);
            AddDialogRow(tbl, 2, "Gram (gr)", spGram);

            var saveBtn = new SimpleButton { Text = "Kaydet", Dock = DockStyle.Right, Width = 112 };
            AtelierTheme.StyleGoldButton(saveBtn);
            saveBtn.Click += (_, _) =>
            {
                spGram.DoValidate();
                if (spGram.Value <= 0m)
                {
                    XtraMessageBox.Show("Gram değeri 0'dan büyük olmalıdır.", "Geçersiz Değer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            };

            var cancelBtn = new SimpleButton { Text = "İptal", Dock = DockStyle.Right, Width = 92 };
            AtelierTheme.StyleGhostButton(cancelBtn);
            cancelBtn.Click += (_, _) => dlg.Close();

            var footer = BuildEditDialogFooter(saveBtn, cancelBtn);
            dlg.AcceptButton = saveBtn;
            dlg.CancelButton = cancelBtn;
            dlg.Controls.Add(tbl);
            dlg.Controls.Add(footer);

            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            _tradeInCart[row.SourceIndex] = item with { Gram = spGram.Value };
        }
        else
        {
            if (row.SourceIndex < 0 || row.SourceIndex >= _saleCart.Count) return;
            var item = _saleCart[row.SourceIndex];
            var prod = item.ProductId.HasValue ? _products.FirstOrDefault(p => p.Id == item.ProductId.Value) : null;
            var otherInCart = item.ProductId.HasValue
                ? _saleCart.Where((x, i) => i != row.SourceIndex && x.ProductId == item.ProductId.Value).Sum(x => x.Quantity)
                : 0;
            var availableStock = prod is not null ? Math.Max(0, prod.StockQuantity - otherInCart) : (int?)null;
            var allowGramEdit = !item.ProductId.HasValue && item.Category != GoldCategory.Sarrafiye;

            using var dlg = new XtraForm
            {
                Text = "Satış Kalemi Düzenle",
                Size = new Size(440, allowGramEdit ? 290 : 258),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false
            };
            AtelierTheme.StyleDialog(dlg);
            dlg.BackColor = AtelierTheme.SurfaceWhite;
            dlg.Appearance.BackColor = AtelierTheme.SurfaceWhite;

            var rowCount = allowGramEdit ? 4 : 3;
            var tbl = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = rowCount,
                Padding = new Padding(18),
                BackColor = AtelierTheme.SurfaceWhite
            };
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145f));
            tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            for (int i = 0; i < rowCount; i++) tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 40f));

            var lblName = CreateDialogValueLabel(item.ProductName, AtelierTheme.GoldHover);
            var maxQty = availableStock.HasValue ? Math.Max(item.Quantity, Math.Max(1, availableStock.Value)) : 500;
            var spQty = CreateDecimalSpin(Math.Max(1, item.Quantity), 1m, maxQty, 1m, "N0", wirePreview: false);
            spQty.Dock = DockStyle.None;
            spQty.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            spQty.Margin = new Padding(0, 7, 0, 7);

            SpinEdit? spGram = null;
            AddDialogRow(tbl, 0, "Ürün", lblName);
            AddDialogRow(tbl, 1, availableStock.HasValue ? $"Adet (Stok: {availableStock.Value})" : "Adet", spQty);

            if (allowGramEdit)
            {
                var lblKarat = CreateDialogValueLabel($"{item.Karat.ToTurkishLabel()} (Milyem: {item.Milyem:N3})", AtelierTheme.InkPrimary);
                spGram = CreateDecimalSpin(Math.Max(0.01m, item.Gram), 0.01m, 5000m, 0.50m, "N2", wirePreview: false);
                spGram.Dock = DockStyle.None;
                spGram.Anchor = AnchorStyles.Left | AnchorStyles.Right;
                spGram.Margin = new Padding(0, 7, 0, 7);
                AddDialogRow(tbl, 2, "Ayar / Milyem", lblKarat);
                AddDialogRow(tbl, 3, "Gram (gr)", spGram);
            }
            else
            {
                var infoText = prod is not null
                    ? $"{item.Gram:N2} gr · Stoklu ürün (Mevcut: {prod.StockQuantity} ad)"
                    : $"{item.Gram:N2} gr · {item.Karat.ToTurkishLabel()}";
                AddDialogRow(tbl, 2, "Gram / Bilgi", CreateDialogValueLabel(infoText, AtelierTheme.InkSecondary));
            }

            var saveBtn = new SimpleButton { Text = "Kaydet", Dock = DockStyle.Right, Width = 112 };
            AtelierTheme.StyleGoldButton(saveBtn);
            saveBtn.Click += (_, _) =>
            {
                spQty.DoValidate();
                spGram?.DoValidate();
                var requestedQty = (int)Math.Max(1m, spQty.Value);
                if (availableStock.HasValue && requestedQty > availableStock.Value)
                {
                    XtraMessageBox.Show(
                        $"'{item.ProductName}' için stok yetersiz (En fazla: {availableStock.Value} adet).",
                        "Stok Yetersiz", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (spGram is not null && spGram.Value <= 0m)
                {
                    XtraMessageBox.Show("Gram değeri 0'dan büyük olmalıdır.", "Geçersiz Değer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            };

            var cancelBtn = new SimpleButton { Text = "İptal", Dock = DockStyle.Right, Width = 92 };
            AtelierTheme.StyleGhostButton(cancelBtn);
            cancelBtn.Click += (_, _) => dlg.Close();

            var footer = BuildEditDialogFooter(saveBtn, cancelBtn);
            dlg.AcceptButton = saveBtn;
            dlg.CancelButton = cancelBtn;
            dlg.Controls.Add(tbl);
            dlg.Controls.Add(footer);

            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            _saleCart[row.SourceIndex] = item with
            {
                Quantity = (int)Math.Max(1m, spQty.Value),
                Gram = spGram is not null ? spGram.Value : item.Gram
            };
        }

        BindCartGrids();
        if (focusedHandle >= 0 && focusedHandle < _cartGridView.RowCount)
            _cartGridView.FocusedRowHandle = focusedHandle;
    }

    private static LabelControl CreateDialogValueLabel(string text, Color color)
    {
        var lbl = new LabelControl
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        lbl.Appearance.ForeColor = color;
        lbl.Appearance.Font = AtelierTheme.FontGridBold;
        lbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        lbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        lbl.Appearance.Options.UseForeColor = true;
        lbl.Appearance.Options.UseFont = true;
        return lbl;
    }

    private static void AddDialogRow(TableLayoutPanel tbl, int rowIndex, string caption, Control editor)
    {
        var l = new LabelControl
        {
            Text = caption,
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 8, 0),
            UseMnemonic = false
        };
        l.Appearance.ForeColor = AtelierTheme.InkSecondary;
        l.Appearance.Font = AtelierTheme.FontGridBold;
        l.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        l.Appearance.Options.UseForeColor = true;
        l.Appearance.Options.UseFont = true;
        tbl.Controls.Add(l, 0, rowIndex);
        tbl.Controls.Add(editor, 1, rowIndex);
    }

    private static PanelControl BuildEditDialogFooter(SimpleButton saveBtn, SimpleButton cancelBtn)
    {
        var footer = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        footer.Dock = DockStyle.Bottom;
        footer.Height = 54;
        footer.Padding = new Padding(18, 6, 18, 12);

        var spacer = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        spacer.Dock = DockStyle.Right;
        spacer.Width = 8;

        footer.Controls.Add(cancelBtn);
        footer.Controls.Add(spacer);
        footer.Controls.Add(saveBtn);
        return footer;
    }

    private void RemoveCartOrderEntry(bool isTradeIn, int sourceIndex)
    {
        int seen = 0;
        for (int i = 0; i < _cartAddOrder.Count; i++)
        {
            if (_cartAddOrder[i] != isTradeIn) continue;
            if (seen == sourceIndex)
            {
                _cartAddOrder.RemoveAt(i);
                return;
            }
            seen++;
        }
    }

    private void LoadHeldCartsFromDisk()
    {
        try
        {
            if (!File.Exists(HeldCartsFilePath))
            {
                _heldCarts = new List<HeldCart>();
                return;
            }
            var json = File.ReadAllText(HeldCartsFilePath);
            var loaded = JsonSerializer.Deserialize<List<HeldCart>>(json);
            _heldCarts = loaded ?? new List<HeldCart>();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GoldPosView.LoadHeldCartsFromDisk] {ex}");
            _heldCarts = new List<HeldCart>();
            ShowPosStatus(
                "Bekletilen sepet dosyası (held_carts.json) okunamadı / bozuk; liste boş başlatıldı.",
                AtelierTheme.Warning,
                AtelierTheme.WarningBg);
        }
    }

    private void SaveHeldCartsToDisk()
    {
        try
        {
            var dir = Path.GetDirectoryName(HeldCartsFilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var tmp = HeldCartsFilePath + ".tmp";
            var json = JsonSerializer.Serialize(_heldCarts, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(tmp, json, Encoding.UTF8);
            File.Move(tmp, HeldCartsFilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GoldPosView.SaveHeldCartsToDisk] {ex}");
            ShowPosStatus($"Bekletilen sepet diske kaydedilemedi: {ex.Message}", AtelierTheme.Danger, AtelierTheme.DangerBg);
        }
    }

    private HeldCart CaptureHeldCart(string label) => new(
        Guid.NewGuid().ToString("N")[..8],
        label,
        DateTime.Now,
        new List<SaleLineInput>(_saleCart),
        new List<TradeInLineInput>(_tradeInCart),
        _discountSpin.Value,
        (_accountCombo.SelectedItem as AccountOption)?.Id,
        _paymentCombo.SelectedItem?.ToString(),
        new List<bool>(_cartAddOrder));

    private string? PromptHoldCartLabel()
    {
        var acctName = (_accountCombo.SelectedItem as AccountOption)?.Name;
        var defaultLabel = !string.IsNullOrWhiteSpace(acctName) && !acctName.Contains("Perakende", StringComparison.OrdinalIgnoreCase)
            ? acctName
            : $"Sepet {DateTime.Now:HH:mm}";

        using var dlg = new XtraForm
        {
            Text = "Sepeti Beklet (İsim Ver)",
            Size = new Size(420, 195),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        AtelierTheme.StyleDialog(dlg);
        dlg.BackColor = AtelierTheme.SurfaceWhite;
        dlg.Appearance.BackColor = AtelierTheme.SurfaceWhite;

        var body = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        body.Dock = DockStyle.Fill;
        body.Padding = new Padding(18, 16, 18, 8);
        var tbLabel = new TextEdit { Text = defaultLabel, Dock = DockStyle.Top, Height = 32 };
        AtelierTheme.StyleTextEdit(tbLabel);
        var lbl = new LabelControl { Text = "Bekletilen sepet adı:", Dock = DockStyle.Top, Height = 22, AutoSizeMode = LabelAutoSizeMode.None, BackColor = Color.Transparent, UseMnemonic = false };
        lbl.Appearance.ForeColor = AtelierTheme.InkSecondary;
        lbl.Appearance.Font = AtelierTheme.FontGridBold;
        lbl.Appearance.Options.UseForeColor = true;
        lbl.Appearance.Options.UseFont = true;
        body.Controls.Add(tbLabel);
        body.Controls.Add(lbl);

        var okBtn = new SimpleButton { Text = "Beklet", Dock = DockStyle.Right, Width = 104 };
        AtelierTheme.StyleGoldButton(okBtn);
        okBtn.Click += (_, _) =>
        {
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };
        var cancelBtn = new SimpleButton { Text = "İptal", Dock = DockStyle.Right, Width = 88 };
        AtelierTheme.StyleGhostButton(cancelBtn);
        cancelBtn.Click += (_, _) => dlg.Close();

        dlg.AcceptButton = okBtn;
        dlg.CancelButton = cancelBtn;
        dlg.Controls.Add(body);
        dlg.Controls.Add(BuildEditDialogFooter(okBtn, cancelBtn));

        if (dlg.ShowDialog(this) != DialogResult.OK) return null;
        return string.IsNullOrWhiteSpace(tbLabel.Text) ? defaultLabel : tbLabel.Text.Trim();
    }

    private void HoldActiveCartWithLabel(string label)
    {
        var held = CaptureHeldCart(label);
        _heldCarts.Insert(0, held);
        SaveHeldCartsToDisk();
        var itemCount = held.Sales.Count + held.TradeIns.Count;
        _saleCart.Clear();
        _tradeInCart.Clear();
        _cartAddOrder.Clear();
        SetDiscountValueSilently(0m);
        UpdateHoldCartButton();
        BindCartGrids();
        ShowPosStatus($"Sepet beklemeye alındı: \"{label}\" ({itemCount} kalem).", AtelierTheme.GoldHover, AtelierTheme.GoldSoftBg);
    }

    private void ToggleHoldCart()
    {
        var hasActive = _saleCart.Count > 0 || _tradeInCart.Count > 0;

        if (_heldCarts.Count == 0)
        {
            if (!hasActive)
            {
                ShowPosStatus("Bekletilecek ürün bulunmuyor. Sepet şu an boş.", AtelierTheme.Warning, AtelierTheme.WarningBg);
                return;
            }
            var label = PromptHoldCartLabel();
            if (label is null) return;
            HoldActiveCartWithLabel(label);
            return;
        }

        OpenHeldCartsManagerDialog(hasActive);
    }

    private void OpenHeldCartsManagerDialog(bool hasActive)
    {
        using var dlg = new XtraForm
        {
            Text = $"Bekletilen Sepetler ({_heldCarts.Count})",
            Size = new Size(540, 360),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        AtelierTheme.StyleDialog(dlg);
        dlg.BackColor = AtelierTheme.SurfaceWhite;
        dlg.Appearance.BackColor = AtelierTheme.SurfaceWhite;

        var listBox = new ListBoxControl
        {
            Dock = DockStyle.Fill,
            BackColor = AtelierTheme.SurfaceSoft,
            ForeColor = AtelierTheme.InkPrimary,
            Font = AtelierTheme.FontGridRegular,
            BorderStyle = BorderStyles.Simple
        };

        void Refill()
        {
            listBox.Items.Clear();
            foreach (var h in _heldCarts)
            {
                var count = h.Sales.Count + h.TradeIns.Count;
                listBox.Items.Add(new HeldCartOption(h, $"{h.Label}  ·  {count} kalem  ·  {h.CreatedAt:dd.MM HH:mm}"));
            }
            if (listBox.Items.Count > 0) listBox.SelectedIndex = 0;
        }
        Refill();

        var body = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        body.Dock = DockStyle.Fill;
        body.Padding = new Padding(14, 12, 14, 8);
        body.Controls.Add(listBox);

        var footer = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        footer.Dock = DockStyle.Bottom;
        footer.Height = 56;
        footer.Padding = new Padding(14, 8, 14, 12);

        var recallBtn = new SimpleButton { Text = hasActive ? "Çağır / Değiştir" : "Sepeti Çağır", Dock = DockStyle.Right, Width = 132 };
        AtelierTheme.StyleGoldButton(recallBtn);
        recallBtn.Click += (_, _) =>
        {
            if (listBox.SelectedItem is not HeldCartOption opt) return;
            var target = opt.Cart;
            if (hasActive)
            {
                var swapLabel = PromptHoldCartLabel();
                if (swapLabel is null) return;
                var swapOut = CaptureHeldCart(swapLabel);
                _heldCarts.RemoveAll(x => x.Id == target.Id);
                _heldCarts.Insert(0, swapOut);
            }
            else
            {
                _heldCarts.RemoveAll(x => x.Id == target.Id);
            }
            SaveHeldCartsToDisk();
            RestoreHeldCartIntoActive(target);
            UpdateHoldCartButton();
            BindCartGrids();
            ShowPosStatus($"Bekletilen sepet çağrıldı: \"{target.Label}\".", AtelierTheme.Success, AtelierTheme.SuccessBg);
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };

        var addHoldBtn = new SimpleButton { Text = "+ Aktifi Beklet", Dock = DockStyle.Left, Width = 122, Visible = hasActive };
        AtelierTheme.StyleGhostButton(addHoldBtn);
        addHoldBtn.Click += (_, _) =>
        {
            var label = PromptHoldCartLabel();
            if (label is null) return;
            HoldActiveCartWithLabel(label);
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };

        var delBtn = new SimpleButton { Text = "Sil", Dock = DockStyle.Right, Width = 72 };
        AtelierTheme.StyleDangerButton(delBtn);
        delBtn.Click += (_, _) =>
        {
            if (listBox.SelectedItem is not HeldCartOption opt) return;
            _heldCarts.RemoveAll(x => x.Id == opt.Cart.Id);
            SaveHeldCartsToDisk();
            UpdateHoldCartButton();
            Refill();
            ShowPosStatus($"Bekletilen sepet silindi: \"{opt.Cart.Label}\".", AtelierTheme.Warning, AtelierTheme.WarningBg);
            if (_heldCarts.Count == 0) dlg.Close();
        };

        var sp1 = CreateDarkPanel(AtelierTheme.SurfaceWhite);
        sp1.Dock = DockStyle.Right;
        sp1.Width = 8;

        footer.Controls.Add(addHoldBtn);
        footer.Controls.Add(delBtn);
        footer.Controls.Add(sp1);
        footer.Controls.Add(recallBtn);

        dlg.Controls.Add(body);
        dlg.Controls.Add(footer);
        dlg.ShowDialog(this);
    }

    private void RestoreHeldCartIntoActive(HeldCart held)
    {
        _saleCart.Clear();
        _tradeInCart.Clear();
        _cartAddOrder.Clear();

        foreach (var item in held.Sales)
        {
            if (item.Category == GoldCategory.Sarrafiye)
            {
                var updatedOverride = GetSarrafiyeUnitOverridePrice(item.ProductName, item.Category);
                _saleCart.Add(updatedOverride.HasValue ? item with { UnitOverridePriceTl = updatedOverride } : item);
            }
            else
            {
                _saleCart.Add(item);
            }
        }
        _tradeInCart.AddRange(held.TradeIns);
        if (held.AddOrder is { Count: > 0 })
        {
            _cartAddOrder.AddRange(held.AddOrder);
        }
        else
        {
            _cartAddOrder.AddRange(Enumerable.Repeat(false, _saleCart.Count));
            _cartAddOrder.AddRange(Enumerable.Repeat(true, _tradeInCart.Count));
        }

        if (held.AccountId.HasValue)
        {
            for (int i = 0; i < _accountCombo.Properties.Items.Count; i++)
            {
                if (_accountCombo.Properties.Items[i] is AccountOption opt && opt.Id == held.AccountId.Value)
                {
                    _accountCombo.SelectedIndex = i;
                    break;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(held.PaymentMethod))
        {
            for (int i = 0; i < _paymentCombo.Properties.Items.Count; i++)
            {
                if (string.Equals(_paymentCombo.Properties.Items[i]?.ToString(), held.PaymentMethod, StringComparison.OrdinalIgnoreCase))
                {
                    _paymentCombo.SelectedIndex = i;
                    break;
                }
            }
        }

        SetDiscountValueSilently(held.DiscountTl);
    }

    private void UpdateHoldCartButton()
    {
        if (_heldCarts.Count == 0)
        {
            _holdCartBtn.Text = "Beklet";
            _holdCartBtn.Width = 92;
            AtelierTheme.StyleGhostButton(_holdCartBtn);
        }
        else
        {
            _holdCartBtn.Text = $"Bekleyen ({_heldCarts.Count})";
            _holdCartBtn.Width = 122;
            AtelierTheme.StyleGoldButton(_holdCartBtn);
        }
        _holdCartBtn.Appearance.Font = FontSmallBold;
    }

    private void ClearCart()
    {
        if (_saleCart.Count == 0 && _tradeInCart.Count == 0) return;

        var res = XtraMessageBox.Show(
            "Sepetteki tüm satış ve hurda kalemleri temizlenecek. Emin misiniz?",
            "Sepeti Temizle",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (res != DialogResult.Yes) return;

        _saleCart.Clear();
        _tradeInCart.Clear();
        _cartAddOrder.Clear();
        SetDiscountValueSilently(0m);
        BindCartGrids();
    }

    private async Task ApplyAiCommandAsync()
    {
        if (string.IsNullOrWhiteSpace(_aiCmdEdit.Text))
        {
            _aiFeedbackLabel.Text = "Lütfen bir komut yazın (örn: 2 adet 20 gr burma veya 10 gr 14 ayar hurda).";
            _aiFeedbackLabel.Appearance.ForeColor = AtelierTheme.Warning;
            return;
        }

        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var rules = await db.AiKnowledgeRules.AsNoTracking().Where(r => r.IsActive).ToListAsync();
            var parsed = _commandParser.Parse(_aiCmdEdit.Text, rules);
            if (IsDisposed || Disposing) return;
            if (parsed.SaleItems.Count > 0 || parsed.TradeInItems.Count > 0)
            {
                var resolvedSales = parsed.SaleItems.Select(s =>
                {
                    var ovr = GetSarrafiyeUnitOverridePrice(s.ProductName, s.Category);
                    return ovr.HasValue ? s with { UnitOverridePriceTl = ovr } : s;
                }).ToList();

                _saleCart.AddRange(resolvedSales);
                _cartAddOrder.AddRange(Enumerable.Repeat(false, resolvedSales.Count));
                _tradeInCart.AddRange(parsed.TradeInItems);
                _cartAddOrder.AddRange(Enumerable.Repeat(true, parsed.TradeInItems.Count));
                _aiCmdEdit.Text = string.Empty;
                _aiFeedbackLabel.Text = $"Sepete eklendi: {parsed.SummaryText}";
                _aiFeedbackLabel.Appearance.ForeColor = AtelierTheme.Success;
                BindCartGrids();
            }
            else
            {
                _aiFeedbackLabel.Text = parsed.SummaryText;
                _aiFeedbackLabel.Appearance.ForeColor = AtelierTheme.Warning;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GoldPosView.ApplyAiCommandAsync] {ex}");
            if (!IsDisposed && !Disposing)
            {
                _aiFeedbackLabel.Text = $"Komut işlenirken hata oluştu: {ex.Message}";
                _aiFeedbackLabel.Appearance.ForeColor = AtelierTheme.Danger;
                XtraMessageBox.Show($"AI komutu işlenirken veritabanı hatası oluştu:\n{ex.Message}",
                    "AI Komut Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void BindCartGrids()
    {
        if (_cartGridView is null || _cartGrid is null) return;

        var summary = _mathEngine.CalculateSwapSummary(_saleCart, _tradeInCart, _hasSellRate, _hasBuyRate, _usdSellRate);

        var rows = new List<CartDisplayRow>(summary.Sales.Count + summary.TradeIns.Count);
        for (int i = 0; i < summary.Sales.Count; i++)
        {
            var s = summary.Sales[i];
            rows.Add(new CartDisplayRow(
                IsTradeIn: false,
                SourceIndex: i,
                Tip: "SATIŞ",
                Aciklama: s.Input.ProductName,
                Miktar: $"{s.Input.Quantity} ad · {s.Input.Gram:0.##}g",
                Has: s.TotalHasWithWorkmanship,
                TutarTl: s.LineTotalTl));
        }

        for (int i = 0; i < summary.TradeIns.Count; i++)
        {
            var t = summary.TradeIns[i];
            rows.Add(new CartDisplayRow(
                IsTradeIn: true,
                SourceIndex: i,
                Tip: "HURDA",
                Aciklama: t.Input.Description,
                Miktar: $"{t.Input.Gram:N2} gr",
                Has: -t.EffectiveHasGram,
                TutarTl: -t.LineTotalTl));
        }

        _cartGrid.DataSource = rows;
        _editRowBtn.Enabled = rows.Count > 0;
        _delRowBtn.Enabled = rows.Count > 0;

        UpdateCheckoutSummary(summary);
    }

    private void SetDiscountValueSilently(decimal val)
    {
        _updatingDiscount = true;
        try
        {
            _discountSpin.Value = Math.Max(0m, val);
        }
        finally
        {
            _updatingDiscount = false;
        }
    }

    private void UpdateCheckoutSummaryFromEditValue()
    {
        if (_discountSpin is null || _summaryHasLbl is null || _summaryPayableLbl is null ||
            _completeBtn is null || _copyQuoteBtn is null)
            return;

        var rawText = _discountSpin.Text?.Trim();
        var summary = _mathEngine.CalculateSwapSummary(_saleCart, _tradeInCart, _hasSellRate, _hasBuyRate, _usdSellRate);
        if (string.IsNullOrWhiteSpace(rawText))
        {
            UpdateCheckoutSummary(summary, 0m);
            return;
        }

        var cleaned = rawText.Replace("₺", string.Empty).Replace("TL", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        var trCulture = CultureInfo.GetCultureInfo("tr-TR");
        if ((decimal.TryParse(cleaned, NumberStyles.Number, trCulture, out var parsed) ||
             decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out parsed)) &&
            parsed >= 0m)
        {
            UpdateCheckoutSummary(summary, parsed);
        }
    }

    private void FitPayableSummaryFont()
    {
        if (_summaryPayableLbl is null || string.IsNullOrEmpty(_summaryPayableLbl.Text)) return;
        int availW = _summaryPayableLbl.ClientSize.Width > 40 ? _summaryPayableLbl.ClientSize.Width - 6 : 290;
        var lines = _summaryPayableLbl.Text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        var longest = lines.OrderByDescending(l => l.Length).FirstOrDefault() ?? string.Empty;

        Font chosen = FontPayableBold;
        foreach (var candidate in new[] { FontPayableBold, FontPayableMed, FontPayableSmall })
        {
            var measured = TextRenderer.MeasureText(
                longest,
                candidate,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            chosen = candidate;
            if (measured.Width <= availW)
                break;
        }

        if (!ReferenceEquals(_summaryPayableLbl.Appearance.Font, chosen))
            _summaryPayableLbl.Appearance.Font = chosen;
    }

    private void UpdateCheckoutSummary(SwapSummaryResult? precomputed = null, decimal? overrideInput = null)
    {
        if (_discountSpin is null || _summaryHasLbl is null || _summaryPayableLbl is null ||
            _completeBtn is null || _copyQuoteBtn is null || _discountInfoLbl is null || _paymentCombo is null)
            return;

        var summary = precomputed ?? _mathEngine.CalculateSwapSummary(_saleCart, _tradeInCart, _hasSellRate, _hasBuyRate, _usdSellRate);
        var rawInput = overrideInput ?? _discountSpin.Value;
        var (discountTl, finalPayableTl, finalPayableUsd) = ApplyDiscountToSummary(summary, rawInput);

        if (summary.NetPayableTl <= 0m)
        {
            _discountSpin.Enabled = false;
            if (_discountSpin.Value != 0m) SetDiscountValueSilently(0m);
        }
        else
        {
            _discountSpin.Enabled = true;
            if (rawInput > summary.NetPayableTl)
                SetDiscountValueSilently(discountTl);
        }

        _summaryHasLbl.Text = $"Satış: {summary.TotalSaleHasWithWorkmanship:N3} gr · Hurda: {summary.TotalTradeInHas:N3} gr · Net Has: {summary.NetHasDifference:+0.000;-0.000;0} gr";
        _discountInfoLbl.Text = discountTl > 0m ? $"İskontosuz: {summary.NetPayableTl:N0} ₺" : "";

        var payMethod = _paymentCombo.SelectedItem?.ToString();
        var usdSuffix = payMethod == "USD Nakit" && finalPayableUsd != 0m
            ? $" (${Math.Abs(finalPayableUsd):N2})"
            : "";

        if (finalPayableTl >= 0m)
        {
            _summaryPayableLbl.Text = string.IsNullOrEmpty(usdSuffix)
                ? $"ÖDENECEK: {finalPayableTl:N2} ₺"
                : $"ÖDENECEK: {finalPayableTl:N2} ₺\r\nUSD Karşılığı: {usdSuffix.Trim(' ', '(', ')')}";
            _summaryPayableLbl.Appearance.ForeColor = AtelierTheme.GoldHover;
        }
        else
        {
            _summaryPayableLbl.Text = string.IsNullOrEmpty(usdSuffix)
                ? $"MÜŞTERİYE ÖDENECEK:\r\n{Math.Abs(finalPayableTl):N2} ₺"
                : $"MÜŞTERİYE ÖDENECEK:\r\n{Math.Abs(finalPayableTl):N2} ₺  {usdSuffix.Trim()}";
            _summaryPayableLbl.Appearance.ForeColor = AtelierTheme.Success;
        }
        FitPayableSummaryFont();

        var hasCartItems = _saleCart.Count > 0 || _tradeInCart.Count > 0;
        _completeBtn.Enabled = hasCartItems && _hasRateAvailable;
        _copyQuoteBtn.Enabled = hasCartItems && _hasRateAvailable;
        if (!_hasRateAvailable && hasCartItems)
        {
            _summaryPayableLbl.Text = "KUR YOK — SATIŞ KİLİTLİ\r\nCanlı kur bekleniyor";
            _summaryPayableLbl.Appearance.ForeColor = AtelierTheme.Danger;
            FitPayableSummaryFont();
        }
        CartSummaryChanged?.Invoke(
            hasCartItems ? $"{_saleCart.Count} Satış · {_tradeInCart.Count} Hurda ({summary.NetHasDifference:+0.000;-0.000;0} gr Has)" : string.Empty,
            finalPayableTl,
            finalPayableTl < 0m);
    }

    public void PushCartSummaryToDisplay()
    {
        UpdateCheckoutSummary();
    }

    private (decimal DiscountTl, decimal FinalPayableTl, decimal FinalPayableUsd) ApplyDiscountToSummary(SwapSummaryResult summary, decimal requestedDiscount)
    {
        decimal discountTl = 0m;
        if (summary.NetPayableTl > 0m && requestedDiscount > 0m)
        {
            discountTl = _mathEngine.RoundMoney(Math.Min(requestedDiscount, summary.NetPayableTl));
        }

        var finalPayableTl = _mathEngine.RoundMoney(summary.NetPayableTl - discountTl);
        var payMethod = _paymentCombo.SelectedItem?.ToString();
        var usdRate = (payMethod == "USD Nakit" && finalPayableTl >= 0m && _usdBuyRate > 0m) ? _usdBuyRate : _usdSellRate;
        var finalPayableUsd = usdRate > 0m ? _mathEngine.RoundMoney(finalPayableTl / usdRate) : 0m;
        return (discountTl, finalPayableTl, finalPayableUsd);
    }

    private void CopyQuoteToClipboard()
    {
        if (_saleCart.Count == 0 && _tradeInCart.Count == 0)
        {
            XtraMessageBox.Show("Teklif oluşturmak için önce sepete ürün veya hurda ekleyin.",
                "Teklif Kopyala", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _discountSpin.DoValidate();
        var summary = _mathEngine.CalculateSwapSummary(_saleCart, _tradeInCart, _hasSellRate, _hasBuyRate, _usdSellRate);
        var (discountTl, finalPayableTl, _) = ApplyDiscountToSummary(summary, _discountSpin.Value);

        var customerName = (_accountCombo.SelectedItem as AccountOption)?.Name;
        var greeting = !string.IsNullOrWhiteSpace(customerName) && !customerName.Contains("Perakende", StringComparison.OrdinalIgnoreCase)
            ? $"Sayın {customerName},"
            : "Merhaba,";

        var sb = new StringBuilder();
        sb.AppendLine(greeting);
        sb.AppendLine("Gürsoy Kuyumculuk fiyat teklifimiz aşağıdadır:");
        sb.AppendLine();

        if (summary.Sales.Count > 0)
        {
            sb.AppendLine("*Satış Ürünleri:*");
            foreach (var s in summary.Sales)
            {
                sb.AppendLine($"- {s.Input.Quantity} adet {s.Input.ProductName} ({s.Input.Gram:N2} gr · {s.Input.Karat.ToTurkishLabel()}) : {s.LineTotalTl:N2} ₺");
            }
            sb.AppendLine();
        }

        if (summary.TradeIns.Count > 0)
        {
            sb.AppendLine("*Alınan Hurda / Takas:*");
            foreach (var t in summary.TradeIns)
            {
                sb.AppendLine($"- {t.Input.Description} ({t.Input.Gram:N2} gr · {t.Input.Karat.ToTurkishLabel()}) : -{t.LineTotalTl:N2} ₺");
            }
            sb.AppendLine();
        }

        if (discountTl > 0m)
        {
            sb.AppendLine($"Ara Toplam: {summary.NetPayableTl:N2} ₺");
            sb.AppendLine($"Pazarlık İskontosu: -{discountTl:N2} ₺");
        }

        if (finalPayableTl >= 0m)
            sb.AppendLine($"*Net Ödenecek Tutar: {finalPayableTl:N2} ₺*");
        else
            sb.AppendLine($"*Müşteriye Ödenecek (Hurda Fazlası): {Math.Abs(finalPayableTl):N2} ₺*");

        sb.AppendLine($"(Has Altın Satış Kuru: {_hasSellRate:N2} ₺/gr · Fiyatlarımız anlık piyasa kuruna göre güncellenmektedir.)");
        sb.Append("Bilginize sunar, iyi günler dileriz. - Gürsoy Kuyumculuk");

        try
        {
            Clipboard.SetText(sb.ToString());
            var acct = _accountCombo.SelectedItem as AccountOption;
            var digits = new string((acct?.Phone ?? string.Empty).Where(char.IsDigit).ToArray());
            if (digits.Length >= 10)
            {
                var trDigits = digits.StartsWith("90") ? digits : digits.StartsWith("0") ? "9" + digits : "90" + digits;
                var openWa = XtraMessageBox.Show(
                    $"WhatsApp müşteri teklifi panoya kopyalandı.\n{acct!.Name} ({acct.Phone}) numarasına WhatsApp ile doğrudan göndermek ister misiniz?",
                    "Teklif Kopyalandı", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (openWa == DialogResult.Yes)
                {
                    var waUrl = $"https://wa.me/{trDigits}?text={Uri.EscapeDataString(sb.ToString())}";
                    Process.Start(new ProcessStartInfo(waUrl) { UseShellExecute = true });
                }
            }
            else
            {
                XtraMessageBox.Show("WhatsApp müşteri teklifi panoya kopyalandı. Doğrudan yapıştırabilirsiniz.",
                    "Teklif Kopyalandı", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
        catch (Exception ex)
        {
            XtraMessageBox.Show($"Pano / WhatsApp erişilemedi: {ex.Message}",
                "Pano Hatası", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task CompleteTransactionAsync()
    {
        if ((_saleCart.Count == 0 && _tradeInCart.Count == 0) || !_completeBtn.Enabled) return;

        if (!_hasRateAvailable || _hasSellRate <= 0m || _hasBuyRate <= 0m)
        {
            ShowPosStatus("KUR YOK: Canlı HAS altın kuru alınamadı. Satış tamamlanamaz.", AtelierTheme.Danger, AtelierTheme.DangerBg);
            XtraMessageBox.Show(
                "Canlı HAS altın kuru alınamadığı için satış işlemi gerçekleştirilemiyor.\nLütfen kur bağlantısını kontrol edip tekrar deneyin.",
                "Kur Yok — Satış Engellendi",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        // Freeze live rates while checkout dialogs and DB save are running
        _isCheckingOut = true;
        _completeBtn.Enabled = false;
        var frozenHasSell = _hasSellRate;
        var frozenHasBuy = _hasBuyRate;
        var frozenUsdSell = _usdSellRate;
        var frozenUsdBuy = _usdBuyRate;
        try
        {
            _discountSpin.DoValidate();
            var summary = _mathEngine.CalculateSwapSummary(_saleCart, _tradeInCart, frozenHasSell, frozenHasBuy, frozenUsdSell);
            var (discountTl, finalPayableTl, finalPayableUsd) = ApplyDiscountToSummary(summary, _discountSpin.Value);
            if (_paymentCombo.SelectedItem?.ToString() == "USD Nakit" && finalPayableTl >= 0m && frozenUsdBuy > 0m)
                finalPayableUsd = _mathEngine.RoundMoney(finalPayableTl / frozenUsdBuy);

            var acctOpt = _accountCombo.SelectedItem as AccountOption;
            var isPerakende = acctOpt is null || acctOpt.Name.Contains("Perakende", StringComparison.OrdinalIgnoreCase);
            var payMethod = _paymentCombo.SelectedItem?.ToString() ?? "Nakit TL";

            if (payMethod == "Cari Hesaba Yaz" && isPerakende)
            {
                XtraMessageBox.Show(
                    "Perakende müşteri için 'Cari Hesaba Yaz' kullanılamaz.\nLütfen kayıtlı bir cari müşteri seçin veya '+ Yeni' butonuyla müşteri ekleyin.",
                    "Cari Hesap Gerekli", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var adjustedProfitTl = _mathEngine.RoundMoney(summary.EstimatedProfitTl - discountTl);
            var adjustedProfitHas = frozenHasSell > 0m
                ? _mathEngine.RoundHas(adjustedProfitTl / frozenHasSell)
                : 0m;

            decimal discountPct = summary.NetPayableTl > 0m ? (discountTl / summary.NetPayableTl) * 100m : 0m;
            if (!_session.IsManager && (discountPct > _session.MaxCashierDiscountPercent || adjustedProfitTl < 0m))
            {
                var reason = adjustedProfitTl < 0m
                    ? $"Zararına satış tespit edildi ({adjustedProfitTl:N2} ₺)."
                    : $"Kasiyer yetkisi en fazla %{_session.MaxCashierDiscountPercent:N0} iskontoya izin verir (İstenen: %{discountPct:N1}).";
                if (!_session.RequireManagerApproval(this, reason))
                    return;
            }

            decimal cariDebitTl = payMethod == "Cari Hesaba Yaz" ? finalPayableTl : 0m;
            if (payMethod.StartsWith("Parçalı Ödeme", StringComparison.OrdinalIgnoreCase))
            {
                if (finalPayableTl <= 0m)
                {
                    XtraMessageBox.Show(
                        "Parçalı ödeme yalnızca ödenecek tutar 0 ₺'den büyük olduğunda kullanılabilir.",
                        "Parçalı Ödeme", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (!PromptSplitPayment(finalPayableTl, !isPerakende, out var nakitTl, out var posTl, out var havaleTl, out var cariTl))
                    return;

                var parts = new List<string>();
                if (nakitTl > 0m) parts.Add($"Nakit: {nakitTl:N2} ₺");
                if (posTl > 0m) parts.Add($"POS: {posTl:N2} ₺");
                if (havaleTl > 0m) parts.Add($"Havale/EFT: {havaleTl:N2} ₺");
                if (cariTl > 0m) parts.Add($"Cari: {cariTl:N2} ₺");
                payMethod = $"Parçalı ({string.Join(" | ", parts)})";
                cariDebitTl = cariTl;
            }

            var confirmText = adjustedProfitTl < 0m
                ? $"DİKKAT: Bu işlem tahmini zararına görünüyor ({adjustedProfitTl:N2} ₺).\nDondurulmuş HAS: {frozenHasSell:N2} ₺\nNet Tutar: {finalPayableTl:N2} ₺ · Ödeme: {payMethod}\n\nYine de işlemi onaylıyor musunuz?"
                : $"Müşteri: {acctOpt?.Name ?? "Perakende Müşteri"}\nDondurulmuş HAS: {frozenHasSell:N2} ₺\nNet Tutar: {finalPayableTl:N2} ₺ · Ödeme: {payMethod}\n\nİşlemi tamamlamak istiyor musunuz?";

            var confirm = XtraMessageBox.Show(
                confirmText,
                adjustedProfitTl < 0m ? "Zararına Satış Uyarısı" : "İşlem Onayı",
                MessageBoxButtons.YesNo,
                adjustedProfitTl < 0m ? MessageBoxIcon.Warning : MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;

            await using var db = await _dbFactory.CreateDbContextAsync();
            await using var dbTx = await db.Database.BeginTransactionAsync();
            bool committed = false;
            SaleTransaction tx;
            string receiptNo;

            try
            {
                var account = acctOpt is not null ? await db.Accounts.FindAsync(acctOpt.Id) : null;
                if (cariDebitTl != 0m && account is null)
                {
                    await dbTx.RollbackAsync();
                    XtraMessageBox.Show("Seçilen cari hesap veritabanında bulunamadı.", "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                foreach (var line in summary.Sales.Where(s => s.Input.ProductId.HasValue))
                {
                    var prod = await db.Products.FindAsync(line.Input.ProductId!.Value);
                    if (prod is null)
                    {
                        await dbTx.RollbackAsync();
                        XtraMessageBox.Show($"'{line.Input.ProductName}' stok kartı bulunamadı.", "Stok Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    if (prod.StockQuantity < line.Input.Quantity)
                    {
                        await dbTx.RollbackAsync();
                        XtraMessageBox.Show(
                            $"'{prod.Name}' için stok yetersiz (Mevcut: {prod.StockQuantity}, İstenen: {line.Input.Quantity}).",
                            "Stok Yetersiz", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    prod.StockQuantity -= line.Input.Quantity;
                }

                receiptNo = $"FIS-{DateTime.Now:yyyyMMdd-HHmmss}-{Random.Shared.Next(100, 999)}";
                var notes = discountTl > 0m
                    ? $"Kasa Vitrini İşlemi | Pazarlık İskontosu: {discountTl:N2} ₺ (İskontosuz: {summary.NetPayableTl:N2} ₺)"
                    : "Kasa Vitrini İşlemi";

                tx = new SaleTransaction
                {
                    ReceiptNo = receiptNo,
                    CreatedAt = DateTime.Now,
                    AccountId = account?.Id,
                    CustomerName = account?.Name ?? "Perakende Müşteri",
                    TransactionType = summary.TransactionType,
                    PaymentMethod = payMethod,
                    HasSellRateUsed = frozenHasSell,
                    HasBuyRateUsed = frozenHasBuy,
                    TotalSaleHas = summary.TotalSaleHasWithWorkmanship,
                    TotalTradeInHas = summary.TotalTradeInHas,
                    NetHasDiff = summary.NetHasDifference,
                    TotalWorkmanshipHas = summary.TotalWorkmanshipHas,
                    TotalTl = finalPayableTl,
                    TotalUsd = finalPayableUsd,
                    EstimatedProfitHas = adjustedProfitHas,
                    EstimatedProfitTl = adjustedProfitTl,
                    Notes = notes,
                    SaleLines = summary.Sales.Select(s => new SaleLine
                    {
                        ProductId = s.Input.ProductId,
                        ProductName = s.Input.ProductName,
                        Category = s.Input.Category,
                        Karat = s.Input.Karat,
                        Milyem = s.Input.Milyem,
                        Gram = s.Input.Gram,
                        Quantity = s.Input.Quantity,
                        WorkmanshipMilyem = s.Input.WorkmanshipMilyem,
                        WorkmanshipTl = s.Input.WorkmanshipTl,
                        PureHasGram = s.PureHasGram,
                        TotalHasWithWorkmanship = s.TotalHasWithWorkmanship,
                        LineTotalTl = s.LineTotalTl
                    }).ToList(),
                    TradeInLines = summary.TradeIns.Select(t => new TradeInLine
                    {
                        Description = t.Input.Description,
                        Karat = t.Input.Karat,
                        Milyem = t.Input.Milyem,
                        Gram = t.Input.Gram,
                        ScrapDeductionMilyem = t.Input.ScrapDeductionMilyem,
                        EffectiveHasGram = t.EffectiveHasGram,
                        LineTotalTl = t.LineTotalTl
                    }).ToList()
                };

                db.SaleTransactions.Add(tx);

                if (account is not null && cariDebitTl != 0m)
                {
                    // AccountsView convention: + positive = customer owes us (alacağımız), - negative = we owe customer (borcumuz)
                    account.TlBalance += cariDebitTl;
                    var movDesc = payMethod.StartsWith("Parçalı", StringComparison.OrdinalIgnoreCase)
                        ? $"Kasa Fiş {receiptNo} (Parçalı Cari Payı)"
                        : (discountTl > 0m
                            ? $"Kasa Fiş {receiptNo} (İskonto: {discountTl:N2} ₺)"
                            : $"Kasa Fiş {receiptNo}");
                    db.AccountMovements.Add(new AccountMovement
                    {
                        AccountId = account.Id,
                        Date = DateTime.Now,
                        HasDelta = 0m,
                        TlDelta = cariDebitTl,
                        Description = movDesc
                    });
                }

                await db.SaveChangesAsync();
                await dbTx.CommitAsync();
                committed = true;
            }
            catch (Exception ex)
            {
                if (!committed)
                {
                    try { await dbTx.RollbackAsync(); }
                    catch (Exception rbEx) { Debug.WriteLine($"[GoldPosView.Rollback] {rbEx.Message}"); }
                }
                var msg = ex is DbUpdateException dbEx ? (dbEx.InnerException?.Message ?? dbEx.Message) : ex.Message;
                Debug.WriteLine($"[GoldPosView.CompleteTransactionAsync.Tx] {ex}");
                XtraMessageBox.Show($"İşlem kaydedilirken hata oluştu:\n{msg}",
                    "Kayıt Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            await _session.LogAuditAsync(
                _dbFactory,
                discountPct > _session.MaxCashierDiscountPercent ? "HighDiscountSale" : "SaleCompleted",
                $"{receiptNo} | Müşteri: {tx.CustomerName} | Tutar: {finalPayableTl:N2} ₺ | İskonto: {discountTl:N2} ₺ | Ödeme: {payMethod} | HAS: {frozenHasSell:N2}");

            // Trigger autonomous self-learning from updated store transactions in background
            _ = Task.Run(async () =>
            {
                try
                {
                    using var learnScope = _sp.CreateScope();
                    var memory = learnScope.ServiceProvider.GetService<AutonomousMemoryService>();
                    if (memory is not null)
                        await memory.AnalyzeAndLearnFromStoreHistoryAsync();
                }
                catch
                {
                    // Background learning must never affect completed sale flow
                }
            });

            _lastCompletedTxId = tx.Id;
            _openReceiptBtn.Enabled = true;
            _saleCart.Clear();
            _tradeInCart.Clear();
            _cartAddOrder.Clear();
            SetDiscountValueSilently(0m);
            _isCheckingOut = false;
            await RefreshDataAsync();

            var discountMsg = discountTl > 0m ? $"\nPazarlık İskontosu: -{discountTl:N2} ₺" : "";
            var openRes = XtraMessageBox.Show(
                $"İşlem tamamlandı!\nFiş No: {receiptNo}{discountMsg}\nNet Tutar: {finalPayableTl:N2} ₺\n\nFişi şimdi görüntülemek / PDF almak ister misiniz?",
                "Gürsoy Kuyumculuk",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (openRes == DialogResult.Yes)
                _openReceiptCallback(tx.Id);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GoldPosView.CompleteTransactionAsync] {ex}");
            if (!IsDisposed && !Disposing)
                XtraMessageBox.Show($"Satış işlemi sırasında beklenmeyen bir hata oluştu:\n{ex.Message}",
                    "İşlem Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _isCheckingOut = false;
            if (!IsDisposed && !Disposing)
                _completeBtn.Enabled = (_saleCart.Count > 0 || _tradeInCart.Count > 0) && _hasRateAvailable;
        }
    }

    private void ShowSelectedCartRowDetail()
    {
        var pt = _cartGrid.PointToClient(MousePosition);
        var hit = _cartGridView.CalcHitInfo(pt);
        if (!hit.InRow && !hit.InRowCell) return;
        if (_cartGridView.GetRow(hit.RowHandle) is not CartDisplayRow row) return;
        _cartGridView.FocusedRowHandle = hit.RowHandle;
        var capturedRow = row;

        var details = new (string Label, string Value)[]
        {
            ("İşlem Türü", row.Tip),
            ("Ürün / Açıklama", row.Aciklama),
            ("Miktar", row.Miktar),
            ("Has Karşılığı", $"{row.Has:+0.000;-0.000;0.000} gr"),
            ("Tutar", $"{row.TutarTl:+#,##0.00;-#,##0.00;0.00} ₺")
        };

        AtelierTheme.ShowDetailDialog(
            this,
            "Sepet Kalemi Detayı",
            row.IsTradeIn ? "Müşteriden alınan hurda / takas kalemi" : "Satış sepetindeki ürün kalemi",
            details,
            primaryActionText: "Düzenle",
            onPrimaryAction: () => EditCartRow(capturedRow));
    }

    private async Task OpenQuickAddCustomerDialogAsync()
    {
        using var dlg = new XtraForm
        {
            Text = "Hızlı Müşteri Ekle",
            Size = new Size(460, 240),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        AtelierTheme.StyleDialog(dlg);
        dlg.BackColor = AtelierTheme.SurfaceWhite;
        dlg.Appearance.BackColor = AtelierTheme.SurfaceWhite;

        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(18),
            BackColor = AtelierTheme.SurfaceWhite
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 168f));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

        var tbName = new TextEdit { Dock = DockStyle.None, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 6, 0, 6) };
        AtelierTheme.StyleTextEdit(tbName);
        var tbPhone = new TextEdit { Dock = DockStyle.None, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 6, 0, 6) };
        AtelierTheme.StyleTextEdit(tbPhone);

        void AddRow(int r, string text, Control ed)
        {
            var l = new LabelControl { Text = text, Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, BackColor = Color.Transparent, Margin = new Padding(0, 0, 8, 0), UseMnemonic = false };
            l.Appearance.ForeColor = AtelierTheme.InkSecondary;
            l.Appearance.Font = AtelierTheme.FontGridBold;
            l.Appearance.TextOptions.VAlignment = VertAlignment.Center;
            l.Appearance.Options.UseForeColor = true;
            l.Appearance.Options.UseFont = true;
            tbl.Controls.Add(l, 0, r);
            tbl.Controls.Add(ed, 1, r);
        }

        AddRow(0, "Müşteri Adı Soyadı", tbName);
        AddRow(1, "Telefon (Opsiyonel)", tbPhone);

        var saveBtn = new SimpleButton { Text = "Kaydet ve Seç", Dock = DockStyle.Right, Width = 152 };
        AtelierTheme.StyleGoldButton(saveBtn);
        saveBtn.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(tbName.Text))
            {
                XtraMessageBox.Show("Müşteri adı soyadı boş bırakılamaz.", "Eksik Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };

        var cancelBtn = new SimpleButton { Text = "İptal", Dock = DockStyle.Right, Width = 92 };
        AtelierTheme.StyleGhostButton(cancelBtn);
        cancelBtn.Click += (_, _) =>
        {
            dlg.DialogResult = DialogResult.Cancel;
            dlg.Close();
        };

        var footer = BuildEditDialogFooter(saveBtn, cancelBtn);
        dlg.AcceptButton = saveBtn;
        dlg.CancelButton = cancelBtn;

        dlg.Controls.Add(tbl);
        dlg.Controls.Add(footer);

        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            var acc = new Account
            {
                Name = tbName.Text.Trim(),
                Phone = tbPhone.Text.Trim(),
                Type = AccountType.Musteri,
                Notes = "Kasa üzerinden hızlı eklendi"
            };
            try
            {
                await using var db = await _dbFactory.CreateDbContextAsync();
                db.Accounts.Add(acc);
                await db.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[GoldPosView.OpenQuickAddCustomerDialogAsync] {ex}");
                var msg = ex is DbUpdateException dbEx ? (dbEx.InnerException?.Message ?? dbEx.Message) : ex.Message;
                XtraMessageBox.Show(
                    $"Müşteri kaydedilirken hata oluştu:\n{msg}",
                    "Kayıt Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            await RefreshDataAsync();
            var match = _accountCombo.Properties.Items.Cast<AccountOption>().FirstOrDefault(x => x.Id == acc.Id);
            if (match is not null) _accountCombo.SelectedItem = match;
        }
    }

    private bool PromptSplitPayment(decimal totalTl, bool allowCari, out decimal nakitTl, out decimal posTl, out decimal havaleTl, out decimal cariTl)
    {
        totalTl = decimal.Round(totalTl, 2, MidpointRounding.AwayFromZero);
        if (totalTl <= 0m)
        {
            nakitTl = posTl = havaleTl = cariTl = 0m;
            return false;
        }

        nakitTl = decimal.Round(totalTl / 2m, 2, MidpointRounding.AwayFromZero);
        posTl = decimal.Round(totalTl - nakitTl, 2, MidpointRounding.AwayFromZero);
        havaleTl = 0m;
        cariTl = 0m;

        using var dlg = new XtraForm
        {
            Text = "Parçalı Ödeme (Nakit / POS / Havale / Cari)",
            Size = new Size(460, 356),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        AtelierTheme.StyleDialog(dlg);
        dlg.BackColor = AtelierTheme.SurfaceWhite;
        dlg.Appearance.BackColor = AtelierTheme.SurfaceWhite;

        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 6,
            Padding = new Padding(18),
            BackColor = AtelierTheme.SurfaceWhite
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));
        for (int i = 0; i < 6; i++) tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

        var lblTot = new LabelControl { Text = $"{totalTl:N2} ₺", Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, UseMnemonic = false };
        lblTot.Appearance.ForeColor = AtelierTheme.GoldHover;
        lblTot.Appearance.Font = FontDialogValueBold;
        lblTot.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        lblTot.Appearance.Options.UseForeColor = true;
        lblTot.Appearance.Options.UseFont = true;

        var spNakit = CreateDecimalSpin(nakitTl, 0m, totalTl, 100m, "N2", wirePreview: false);
        var spPos = CreateDecimalSpin(posTl, 0m, totalTl, 100m, "N2", wirePreview: false);
        var spHavale = CreateDecimalSpin(0m, 0m, totalTl, 100m, "N2", wirePreview: false);
        var spCari = CreateDecimalSpin(0m, 0m, totalTl, 100m, "N2", wirePreview: false);
        spCari.Enabled = allowCari;

        var lblDiff = new LabelControl { Text = "Kalan: 0,00 ₺", Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, UseMnemonic = false };
        lblDiff.Appearance.ForeColor = AtelierTheme.Success;
        lblDiff.Appearance.Font = AtelierTheme.FontGridBold;
        lblDiff.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        lblDiff.Appearance.Options.UseForeColor = true;
        lblDiff.Appearance.Options.UseFont = true;

        void UpdateDiff()
        {
            var rNakit = decimal.Round(spNakit.Value, 2, MidpointRounding.AwayFromZero);
            var rPos = decimal.Round(spPos.Value, 2, MidpointRounding.AwayFromZero);
            var rHavale = decimal.Round(spHavale.Value, 2, MidpointRounding.AwayFromZero);
            var rCari = decimal.Round(spCari.Value, 2, MidpointRounding.AwayFromZero);
            var sum = rNakit + rPos + rHavale + rCari;
            var diff = decimal.Round(totalTl - sum, 2, MidpointRounding.AwayFromZero);
            lblDiff.Text = diff == 0m
                ? "Kalan: 0,00 ₺ (Tamam)"
                : diff > 0m
                    ? $"Eksik: {diff:N2} ₺"
                    : $"Fazla: {Math.Abs(diff):N2} ₺";
            lblDiff.Appearance.ForeColor = diff == 0m ? AtelierTheme.Success : AtelierTheme.Danger;
        }

        spNakit.ValueChanged += (_, _) => UpdateDiff();
        spPos.ValueChanged += (_, _) => UpdateDiff();
        spHavale.ValueChanged += (_, _) => UpdateDiff();
        spCari.ValueChanged += (_, _) => UpdateDiff();

        void AddRow(int r, string caption, Control c)
        {
            var l = new LabelControl { Text = caption, Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, UseMnemonic = false };
            l.Appearance.ForeColor = AtelierTheme.InkSecondary;
            l.Appearance.Font = AtelierTheme.FontGridBold;
            l.Appearance.TextOptions.VAlignment = VertAlignment.Center;
            l.Appearance.Options.UseForeColor = true;
            l.Appearance.Options.UseFont = true;
            tbl.Controls.Add(l, 0, r);
            tbl.Controls.Add(c, 1, r);
        }

        AddRow(0, "Toplam Tahsilat:", lblTot);
        AddRow(1, "Nakit TL:", spNakit);
        AddRow(2, "Kredi Kartı POS:", spPos);
        AddRow(3, "Havale / EFT:", spHavale);
        AddRow(4, allowCari ? "Cari Hesaba Yaz:" : "Cari (Perakende Kapalı):", spCari);
        AddRow(5, "Mutabakat:", lblDiff);

        var okBtn = new SimpleButton { Text = "Tahsilatı Onayla", Dock = DockStyle.Right, Width = 152 };
        AtelierTheme.StyleGoldButton(okBtn);
        okBtn.Click += (_, _) =>
        {
            spNakit.DoValidate();
            spPos.DoValidate();
            spHavale.DoValidate();
            spCari.DoValidate();
            var rNakit = decimal.Round(spNakit.Value, 2, MidpointRounding.AwayFromZero);
            var rPos = decimal.Round(spPos.Value, 2, MidpointRounding.AwayFromZero);
            var rHavale = decimal.Round(spHavale.Value, 2, MidpointRounding.AwayFromZero);
            var rCari = decimal.Round(spCari.Value, 2, MidpointRounding.AwayFromZero);
            var sum = rNakit + rPos + rHavale + rCari;
            if (sum != totalTl)
            {
                XtraMessageBox.Show($"Ödeme kalemlerinin toplamı ({sum:N2} ₺) net tutara ({totalTl:N2} ₺) eşit olmalıdır.",
                    "Tutar Uyuşmuyor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };

        var cancelBtn = new SimpleButton { Text = "İptal", Dock = DockStyle.Right, Width = 92 };
        AtelierTheme.StyleGhostButton(cancelBtn);
        cancelBtn.Click += (_, _) =>
        {
            dlg.DialogResult = DialogResult.Cancel;
            dlg.Close();
        };

        var footer = BuildEditDialogFooter(okBtn, cancelBtn);
        dlg.AcceptButton = okBtn;
        dlg.CancelButton = cancelBtn;
        dlg.Controls.Add(tbl);
        dlg.Controls.Add(footer);

        if (dlg.ShowDialog(this) != DialogResult.OK)
            return false;

        nakitTl = decimal.Round(spNakit.Value, 2, MidpointRounding.AwayFromZero);
        posTl = decimal.Round(spPos.Value, 2, MidpointRounding.AwayFromZero);
        havaleTl = decimal.Round(spHavale.Value, 2, MidpointRounding.AwayFromZero);
        cariTl = decimal.Round(spCari.Value, 2, MidpointRounding.AwayFromZero);
        return true;
    }

    private async Task RunShortcutAsync(Func<Task> action, string actionName)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[GoldPosView.{actionName}] {ex}");
            if (!IsDisposed && !Disposing)
                XtraMessageBox.Show($"{actionName} sırasında hata oluştu:\n{ex.Message}",
                    "İşlem Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.F9)
        {
            _barcodeEdit.Focus();
            _barcodeEdit.SelectAll();
            return true;
        }
        if (keyData == Keys.F10)
        {
            _ = RunShortcutAsync(ToggleRateLockAsync, "Kur kilidi");
            return true;
        }
        if (keyData == Keys.F12 && _completeBtn.Enabled)
        {
            _ = RunShortcutAsync(CompleteTransactionAsync, "Satışı tamamlama");
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public async Task ApplyJarvisParsedCommandAsync(ParsedPosCommand parsed)
    {
        var resolvedSales = parsed.SaleItems.Select(s =>
        {
            var ovr = GetSarrafiyeUnitOverridePrice(s.ProductName, s.Category);
            return ovr.HasValue ? s with { UnitOverridePriceTl = ovr } : s;
        }).ToList();

        _saleCart.AddRange(resolvedSales);
        _cartAddOrder.AddRange(Enumerable.Repeat(false, resolvedSales.Count));
        _tradeInCart.AddRange(parsed.TradeInItems);
        _cartAddOrder.AddRange(Enumerable.Repeat(true, parsed.TradeInItems.Count));
        BindCartGrids();
        await Task.CompletedTask;
    }

    public async Task<decimal> SetRateLockFromJarvisAsync(bool locked)
    {
        if (_ratesLocked != locked)
            await ToggleRateLockAsync();
        return _hasSellRate;
    }

    public string HoldOrRestoreCartFromJarvis(bool? hold = null)
    {
        if (hold == true)
        {
            if (_saleCart.Count == 0 && _tradeInCart.Count == 0)
                return "Aktif sepet boş olduğu için bekletilecek ürün yok efendim.";

            var acctName = (_accountCombo.SelectedItem as AccountOption)?.Name;
            var label = !string.IsNullOrWhiteSpace(acctName) && !acctName.Contains("Perakende", StringComparison.OrdinalIgnoreCase)
                ? acctName
                : $"Sesli Sepet {DateTime.Now:HH:mm}";
            HoldActiveCartWithLabel(label);
            return $"Aktif sepeti \"{label}\" adıyla beklemeye aldım efendim.";
        }

        if (_heldCarts.Count == 0)
            return "Bekleyen bir sepet bulunmuyor efendim.";

        var latest = _heldCarts[0];
        if (_saleCart.Count > 0 || _tradeInCart.Count > 0)
        {
            var swapOut = CaptureHeldCart($"Sepet {DateTime.Now:HH:mm}");
            _heldCarts.RemoveAt(0);
            _heldCarts.Insert(0, swapOut);
            SaveHeldCartsToDisk();
            RestoreHeldCartIntoActive(latest);
            UpdateHoldCartButton();
            BindCartGrids();
            ShowPosStatus($"Bekleyen sepet \"{latest.Label}\" aktif sepetle değiştirildi.", AtelierTheme.Success, AtelierTheme.SuccessBg);
            return $"\"{latest.Label}\" sepetini aktif sepetle yer değiştirdim efendim.";
        }

        _heldCarts.RemoveAt(0);
        SaveHeldCartsToDisk();
        RestoreHeldCartIntoActive(latest);
        UpdateHoldCartButton();
        BindCartGrids();
        ShowPosStatus($"Bekletilen sepet geri çağrıldı: \"{latest.Label}\".", AtelierTheme.Success, AtelierTheme.SuccessBg);
        return $"\"{latest.Label}\" sepetini geri çağırdım efendim.";
    }

    public void ClearCartFromJarvis()
    {
        var hadItems = _saleCart.Count > 0 || _tradeInCart.Count > 0;
        _saleCart.Clear();
        _tradeInCart.Clear();
        _cartAddOrder.Clear();
        SetDiscountValueSilently(0m);
        BindCartGrids();
        if (hadItems)
            ShowPosStatus("Sepet sesli asistan (NİSA) komutuyla temizlendi.", AtelierTheme.Warning, AtelierTheme.WarningBg);
        else
            ShowPosStatus("Sepet zaten boş.", AtelierTheme.InkSecondary, AtelierTheme.SurfaceSoft);
    }

    public void SetDiscountFromJarvis(decimal discountTl)
    {
        _discountSpin.Value = Math.Max(0m, discountTl);
        UpdateCheckoutSummary();
    }

    public string SetPaymentMethodFromJarvis(string keywordNorm)
    {
        string target = keywordNorm switch
        {
            var s when s.Contains("parcali") => "Parçalı Ödeme (Nakit / POS / Havale / Cari)",
            var s when s.Contains("kart") || s.Contains("pos") => "Kredi Kartı POS",
            var s when s.Contains("havale") || s.Contains("eft") => "Havale / EFT",
            var s when s.Contains("dolar") || s.Contains("usd") => "USD Nakit",
            var s when s.Contains("cari") => "Cari Hesaba Yaz",
            _ => "Nakit TL"
        };

        for (int i = 0; i < _paymentCombo.Properties.Items.Count; i++)
        {
            if (string.Equals(_paymentCombo.Properties.Items[i]?.ToString(), target, StringComparison.OrdinalIgnoreCase))
            {
                _paymentCombo.SelectedIndex = i;
                break;
            }
        }
        UpdateCheckoutSummary();
        return target;
    }

    public string SelectCustomerFromJarvis(string queryNorm)
    {
        if (_accountCombo.Properties.Items.Count == 0)
            return "Kayıtlı müşteri bulunmuyor.";

        for (int i = 0; i < _accountCombo.Properties.Items.Count; i++)
        {
            if (_accountCombo.Properties.Items[i] is not AccountOption opt) continue;
            var nameNorm = TurkishJewelryCommandParser.NormalizeTurkish(opt.Name);
            var tokens = nameNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length >= 3);
            if (tokens.Any(tok => queryNorm.Contains(tok, StringComparison.Ordinal)))
            {
                _accountCombo.SelectedIndex = i;
                return $"Müşteri {opt.Name} olarak seçildi.";
            }
        }
        return "Bu isimde kayıtlı bir müşteri bulunamadı.";
    }

    public string RemoveLastCartItemFromJarvis()
    {
        while (_cartAddOrder.Count > 0)
        {
            bool lastIsTradeIn = _cartAddOrder[^1];
            _cartAddOrder.RemoveAt(_cartAddOrder.Count - 1);
            if (lastIsTradeIn && _tradeInCart.Count > 0)
            {
                var removed = _tradeInCart[^1];
                _tradeInCart.RemoveAt(_tradeInCart.Count - 1);
                BindCartGrids();
                return $"Son hurda satırı ({removed.Description}) sepetten çıkarıldı.";
            }
            if (!lastIsTradeIn && _saleCart.Count > 0)
            {
                var removed = _saleCart[^1];
                _saleCart.RemoveAt(_saleCart.Count - 1);
                BindCartGrids();
                return $"Son satış satırı ({removed.ProductName}) sepetten çıkarıldı.";
            }
        }

        if (_tradeInCart.Count > 0)
        {
            var removed = _tradeInCart[^1];
            _tradeInCart.RemoveAt(_tradeInCart.Count - 1);
            BindCartGrids();
            return $"Son hurda satırı ({removed.Description}) sepetten çıkarıldı.";
        }
        if (_saleCart.Count > 0)
        {
            var removed = _saleCart[^1];
            _saleCart.RemoveAt(_saleCart.Count - 1);
            BindCartGrids();
            return $"Son satış satırı ({removed.ProductName}) sepetten çıkarıldı.";
        }
        return "Sepette silinecek ürün bulunmuyor.";
    }

    public string CopyQuoteFromJarvis()
    {
        if (_saleCart.Count == 0 && _tradeInCart.Count == 0)
            return "Teklif oluşturmak için önce sepete ürün ekleyin.";
        CopyQuoteToClipboard();
        return "Fiyat teklifi panoya kopyalandı.";
    }

    public bool OpenLastReceiptFromJarvis()
    {
        if (_lastCompletedTxId <= 0) return false;
        _openReceiptCallback(_lastCompletedTxId);
        return true;
    }

    public string GetCartSummaryFromJarvis()
    {
        if (_saleCart.Count == 0 && _tradeInCart.Count == 0)
            return "Aktif sepet şu an boş.";

        var summary = _mathEngine.CalculateSwapSummary(_saleCart, _tradeInCart, _hasSellRate, _hasBuyRate, _usdSellRate);
        var (discountTl, finalPayableTl, finalPayableUsd) = ApplyDiscountToSummary(summary, _discountSpin.Value);
        var sb = new StringBuilder();

        if (summary.Sales.Count > 0)
        {
            sb.AppendLine("**Satış Kalemleri:**");
            foreach (var s in summary.Sales)
                sb.AppendLine($"- {s.Input.Quantity}× {s.Input.ProductName} ({s.TotalGram:N2} gr): **{s.LineTotalTl:N0} ₺**");
        }
        if (summary.TradeIns.Count > 0)
        {
            sb.AppendLine("**Hurda / Takas:**");
            foreach (var t in summary.TradeIns)
                sb.AppendLine($"- {t.Input.Description} ({t.Input.Gram:N2} gr): **-{t.LineTotalTl:N0} ₺**");
        }
        if (discountTl > 0m)
            sb.AppendLine($"- İskonto: **-{discountTl:N0} ₺**");

        sb.AppendLine($"- Net Has Farkı: **{summary.NetHasDifference:+0.000;-0.000;0.000} gr**");
        sb.Append(finalPayableTl >= 0m
            ? $"- **Ödenecek Tutar:** {finalPayableTl:N2} ₺ (${Math.Abs(finalPayableUsd):N2})"
            : $"- **Müşteriye Ödenecek:** {Math.Abs(finalPayableTl):N2} ₺ (${Math.Abs(finalPayableUsd):N2})");

        return sb.ToString();
    }

    private void HandleRatesUpdated()
    {
        if (_ratesLocked || _isCheckingOut) return;
        AtelierTheme.SafeInvokeAsync(this, UpdateRatesOnlyAsync);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _rateService.OnRatesUpdated -= HandleRatesUpdated;
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed record HeldCart(
        string Id,
        string Label,
        DateTime CreatedAt,
        List<SaleLineInput> Sales,
        List<TradeInLineInput> TradeIns,
        decimal DiscountTl,
        int? AccountId,
        string? PaymentMethod,
        List<bool>? AddOrder = null);
    private sealed record HeldCartOption(HeldCart Cart, string Text) { public override string ToString() => Text; }
    private sealed record CartDisplayRow(bool IsTradeIn, int SourceIndex, string Tip, string Aciklama, string Miktar, decimal Has, decimal TutarTl);
    private sealed record AccountOption(int Id, string Name, string Phone) { public override string ToString() => Name; }
    private sealed record ProductOption(int Id, string Label) { public override string ToString() => Label; }
}
