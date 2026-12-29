using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraPrinting.Preview;
using DevExpress.XtraReports.UI;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Core.Infrastructure.Reporting;
using KuyumcuAI.Desktop.Security;
using KuyumcuAI.Desktop.Theme;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumcuAI.Desktop.Views;

public class ReportsView : XtraUserControl, IAtelierView
{
    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;
    private readonly LiveRateService _rateService;
    private readonly HedgeAnalyzer _hedgeAnalyzer;
    private readonly SessionContext _session;

    private readonly DocumentViewer _viewer;
    private readonly ComboBoxEdit _receiptCombo;
    private readonly ComboBoxEdit _productCombo;
    private readonly TextEdit _receiptSearchEdit;
    private readonly DateEdit _dateFromEdit;
    private readonly DateEdit _dateToEdit;
    private readonly LabelControl _filterCountLbl;
    private readonly PanelControl _rateWarnBanner;
    private readonly LabelControl _rateWarnLbl;
    private readonly SimpleButton _receiptBtn;
    private readonly SimpleButton _certBtn;
    private readonly SimpleButton _eodBtn;
    private readonly SimpleButton _voidBtn;
    private readonly System.Windows.Forms.Timer _searchDebounceTimer;
    private XtraReport? _currentReport;
    private string _activeMode = "receipt";
    private bool _suppressComboEvents;
    private bool _isVoiding;

    public ReportsView(IServiceProvider sp)
    {
        _dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
        _rateService = sp.GetRequiredService<LiveRateService>();
        _hedgeAnalyzer = sp.GetRequiredService<HedgeAnalyzer>();
        _session = sp.GetRequiredService<SessionContext>();

        BackColor = AtelierTheme.Canvas;

        AtelierTheme.CreatePageHeader("Fiş, Garanti Sertifikası ve Gün Sonu Raporları",
            "DevExpress rapor motoru ile PDF dışa aktarım ve yazdırma", out var topBar);

        var btns = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 670,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = AtelierTheme.Canvas,
            Padding = new Padding(0, 8, 0, 0)
        };

        _voidBtn = new SimpleButton { Text = "Fişi İptal / İade", Width = 136, Height = 38 };
        AtelierTheme.StyleDangerButton(_voidBtn);
        _voidBtn.Click += async (_, _) => await VoidSelectedReceiptAsync();

        var pdfBtn = new SimpleButton { Text = "PDF Olarak Kaydet", Width = 136, Height = 38 };
        AtelierTheme.StyleGoldButton(pdfBtn);
        pdfBtn.Click += (_, _) => ExportPdf();

        _eodBtn = new SimpleButton { Text = "Gün Sonu Has", Width = 114, Height = 38 };
        AtelierTheme.StyleGhostButton(_eodBtn);
        _eodBtn.Click += async (_, _) => await LoadEndOfDayAsync(notifyIfMissingRate: true);

        _certBtn = new SimpleButton { Text = "QR Sertifika", Width = 108, Height = 38 };
        AtelierTheme.StyleGhostButton(_certBtn);
        _certBtn.Click += async (_, _) => await LoadCertificateAsync();

        _receiptBtn = new SimpleButton { Text = "Satış / Takas Fişi", Width = 136, Height = 38 };
        AtelierTheme.StyleGhostButton(_receiptBtn);
        _receiptBtn.Click += async (_, _) => await LoadSelectedReceiptAsync();

        btns.Controls.Add(_voidBtn);
        btns.Controls.Add(pdfBtn);
        btns.Controls.Add(_eodBtn);
        btns.Controls.Add(_certBtn);
        btns.Controls.Add(_receiptBtn);
        topBar.Controls.Add(btns);
        UpdateActiveModeButtons();

        // Selector strip: Fiş Seçici & Ürün Seçici (QR Sertifika) + hızlı arama/tarih filtresi
        var selectorBar = new PanelControl { Dock = DockStyle.Top, Height = 92, Padding = new Padding(14, 8, 14, 8) };
        AtelierTheme.StyleCard(selectorBar, AtelierTheme.SurfaceSoft, AtelierTheme.BorderSubtle);

        var selTbl = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2, BackColor = AtelierTheme.SurfaceSoft };
        selTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        selTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        selTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));
        selTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        selTbl.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
        selTbl.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

        var receiptLbl = CreateSelectorLabel("Fiş Seçici:");
        _receiptCombo = StyleCombo(new ComboBoxEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 16, 2) });
        _receiptCombo.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressComboEvents) return;
            if (_receiptCombo.SelectedItem is ReceiptOption opt)
                await LoadReceiptByIdAsync(opt.Id);
        };

        var prodLbl = CreateSelectorLabel("Ürün Seçici (QR):");
        _productCombo = StyleCombo(new ComboBoxEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) });
        _productCombo.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressComboEvents) return;
            if (_productCombo.SelectedItem is ProductOption opt)
                await LoadCertificateByProductIdAsync(opt.Id);
        };

        _searchDebounceTimer = new System.Windows.Forms.Timer { Interval = 250 };
        _searchDebounceTimer.Tick += async (_, _) =>
        {
            _searchDebounceTimer.Stop();
            if (IsDisposed || Disposing) return;
            try
            {
                await ReloadSelectorsAsync();
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !Disposing)
                    XtraMessageBox.Show($"Fiş arama yenilenirken hata oluştu:\n{ex.Message}",
                        "Arama Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };

        var searchLbl = CreateSelectorLabel("Fiş Ara:");
        _receiptSearchEdit = new TextEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 16, 2) };
        AtelierTheme.StyleTextEdit(_receiptSearchEdit);
        _receiptSearchEdit.Properties.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        _receiptSearchEdit.Properties.NullValuePrompt = "Fiş no veya müşteri adı...";
        _receiptSearchEdit.Properties.NullValuePromptShowForEmptyValue = true;
        _receiptSearchEdit.EditValueChanged += (_, _) =>
        {
            if (_suppressComboEvents) return;
            _searchDebounceTimer.Stop();
            _searchDebounceTimer.Start();
        };

        var dateLbl = CreateSelectorLabel("Tarih Aralığı:");
        var dateFilterPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, BackColor = AtelierTheme.SurfaceSoft, Margin = new Padding(0) };
        dateFilterPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36f));
        dateFilterPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36f));
        dateFilterPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        dateFilterPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28f));

        _dateFromEdit = new DateEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 6, 2) };
        AtelierTheme.StyleTextEdit(_dateFromEdit);
        _dateFromEdit.Properties.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        _dateFromEdit.Properties.NullText = "Başlangıç";
        _dateFromEdit.Properties.AllowNullInput = DevExpress.Utils.DefaultBoolean.True;
        _dateFromEdit.Properties.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
        _dateFromEdit.Properties.DisplayFormat.FormatString = "dd.MM.yyyy";
        _dateFromEdit.EditValue = null;
        _dateFromEdit.EditValueChanged += async (_, _) =>
        {
            if (_suppressComboEvents) return;
            await ReloadSelectorsAsync();
            if (_activeMode == "eod")
                await LoadEndOfDayAsync(notifyIfMissingRate: false);
        };

        _dateToEdit = new DateEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 6, 2) };
        AtelierTheme.StyleTextEdit(_dateToEdit);
        _dateToEdit.Properties.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        _dateToEdit.Properties.NullText = "Bitiş";
        _dateToEdit.Properties.AllowNullInput = DevExpress.Utils.DefaultBoolean.True;
        _dateToEdit.Properties.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
        _dateToEdit.Properties.DisplayFormat.FormatString = "dd.MM.yyyy";
        _dateToEdit.EditValue = null;
        _dateToEdit.EditValueChanged += async (_, _) =>
        {
            if (_suppressComboEvents) return;
            await ReloadSelectorsAsync();
            if (_activeMode == "eod")
                await LoadEndOfDayAsync(notifyIfMissingRate: false);
        };

        var clearFilterBtn = new SimpleButton { Text = "Temizle", Dock = DockStyle.Fill, Margin = new Padding(0, 2, 6, 2) };
        AtelierTheme.StyleGhostButton(clearFilterBtn);
        clearFilterBtn.Click += async (_, _) =>
        {
            _suppressComboEvents = true;
            try
            {
                _receiptSearchEdit.Text = string.Empty;
                _dateFromEdit.EditValue = null;
                _dateToEdit.EditValue = null;
            }
            finally
            {
                _suppressComboEvents = false;
            }
            await ReloadSelectorsAsync();
            if (_activeMode == "eod")
                await LoadEndOfDayAsync(notifyIfMissingRate: false);
        };

        _filterCountLbl = new LabelControl { Text = "0 fiş", Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, BackColor = Color.Transparent };
        _filterCountLbl.Appearance.ForeColor = AtelierTheme.InkSecondary;
        _filterCountLbl.Appearance.Font = AtelierTheme.FontGridBold;
        _filterCountLbl.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
        _filterCountLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        _filterCountLbl.Appearance.Options.UseForeColor = true;
        _filterCountLbl.Appearance.Options.UseFont = true;

        dateFilterPanel.Controls.Add(_dateFromEdit, 0, 0);
        dateFilterPanel.Controls.Add(_dateToEdit, 1, 0);
        dateFilterPanel.Controls.Add(clearFilterBtn, 2, 0);
        dateFilterPanel.Controls.Add(_filterCountLbl, 3, 0);

        selTbl.Controls.Add(receiptLbl, 0, 0);
        selTbl.Controls.Add(_receiptCombo, 1, 0);
        selTbl.Controls.Add(prodLbl, 2, 0);
        selTbl.Controls.Add(_productCombo, 3, 0);
        selTbl.Controls.Add(searchLbl, 0, 1);
        selTbl.Controls.Add(_receiptSearchEdit, 1, 1);
        selTbl.Controls.Add(dateLbl, 2, 1);
        selTbl.Controls.Add(dateFilterPanel, 3, 1);
        selectorBar.Controls.Add(selTbl);

        _rateWarnBanner = new PanelControl { Dock = DockStyle.Top, Height = 34, Padding = new Padding(14, 4, 14, 4), Visible = false };
        AtelierTheme.StyleCard(_rateWarnBanner, AtelierTheme.DangerBg, AtelierTheme.Danger);
        _rateWarnLbl = new LabelControl
        {
            Text = "UYARI: Canlı HAS altın kuru alınamadı. Kur değeri 0,00 ₺ (Kur Yok) ve TL kur riski 0 ₺ olarak hesaplanmıştır.",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent
        };
        _rateWarnLbl.Appearance.ForeColor = AtelierTheme.Danger;
        _rateWarnLbl.Appearance.Font = AtelierTheme.FontGridBold;
        _rateWarnLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        _rateWarnLbl.Appearance.Options.UseForeColor = true;
        _rateWarnLbl.Appearance.Options.UseFont = true;
        _rateWarnBanner.Controls.Add(_rateWarnLbl);

        var viewerCard = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(8) };
        AtelierTheme.StyleCard(viewerCard);
        _viewer = new DocumentViewer { Dock = DockStyle.Fill };
        viewerCard.Controls.Add(_viewer);

        Controls.Add(viewerCard);
        Controls.Add(_rateWarnBanner);
        Controls.Add(CreateCanvasSpacer(10));
        Controls.Add(selectorBar);
        Controls.Add(CreateCanvasSpacer(10));
        Controls.Add(topBar);

        Load += async (_, _) => await RefreshDataAsync();
    }

    private static LabelControl CreateSelectorLabel(string text)
    {
        var lbl = new LabelControl { Text = text, Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, BackColor = Color.Transparent };
        lbl.Appearance.ForeColor = AtelierTheme.GoldDark;
        lbl.Appearance.Font = AtelierTheme.FontGridBold;
        lbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        lbl.Appearance.Options.UseForeColor = true;
        lbl.Appearance.Options.UseFont = true;
        return lbl;
    }

    private static ComboBoxEdit StyleCombo(ComboBoxEdit combo)
    {
        AtelierTheme.StyleComboBox(combo);
        combo.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        combo.Properties.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        return combo;
    }

    private void UpdateActiveModeButtons()
    {
        ApplyModeButtonState(_receiptBtn, _activeMode == "receipt");
        ApplyModeButtonState(_certBtn, _activeMode == "cert");
        ApplyModeButtonState(_eodBtn, _activeMode == "eod");
    }

    private static void ApplyModeButtonState(SimpleButton btn, bool active)
    {
        AtelierTheme.StyleGhostButton(btn);
        if (active)
        {
            btn.Appearance.BackColor = AtelierTheme.SidebarActive;
            btn.Appearance.BorderColor = AtelierTheme.Gold;
            btn.Appearance.ForeColor = Color.FromArgb(254, 240, 138);
        }
    }

    private static PanelControl CreateCanvasSpacer(int height)
    {
        var spacer = new PanelControl { Dock = DockStyle.Top, Height = height, BorderStyle = BorderStyles.NoBorder };
        spacer.Appearance.BackColor = AtelierTheme.Canvas;
        spacer.Appearance.Options.UseBackColor = true;
        return spacer;
    }

    public async Task RefreshDataAsync()
    {
        try
        {
            if (!await ReloadSelectorsAsync()) return;

            if (_activeMode == "cert") await LoadCertificateAsync();
            else if (_activeMode == "eod") await LoadEndOfDayAsync(notifyIfMissingRate: false);
            else await LoadSelectedReceiptAsync();
        }
        catch (Exception ex)
        {
            XtraMessageBox.Show($"Rapor verileri yenilenirken hata oluştu:\n{ex.Message}",
                "Rapor Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task<bool> ReloadSelectorsAsync(int? preferredTxId = null, int? preferredProductId = null)
    {
        try
        {
            var currentTxId = preferredTxId ?? (_receiptCombo.SelectedItem as ReceiptOption)?.Id;
            var currentProdId = preferredProductId ?? (_productCombo.SelectedItem as ProductOption)?.Id;
            var searchText = _receiptSearchEdit.Text?.Trim();
            var fromDate = _dateFromEdit.EditValue is DateTime df && df != DateTime.MinValue ? df.Date : (DateTime?)null;
            var toDate = _dateToEdit.EditValue is DateTime dt && dt != DateTime.MinValue ? dt.Date : (DateTime?)null;

            await using var db = await _dbFactory.CreateDbContextAsync();
            IQueryable<SaleTransaction> txQuery = db.SaleTransactions.AsNoTracking();
            if (fromDate.HasValue)
                txQuery = txQuery.Where(t => t.CreatedAt >= fromDate.Value);
            if (toDate.HasValue)
                txQuery = txQuery.Where(t => t.CreatedAt < toDate.Value.AddDays(1));

            var receipts = await txQuery
                .OrderByDescending(t => t.CreatedAt)
                .ThenByDescending(t => t.Id)
                .Select(t => new { t.Id, t.ReceiptNo, t.CreatedAt, t.CustomerName, t.TotalTl })
                .ToListAsync();

            if (!string.IsNullOrEmpty(searchText))
            {
                var tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
                var q = searchText.ToLower(tr);
                receipts = receipts.Where(r =>
                    (r.ReceiptNo?.ToLower(tr).Contains(q) ?? false) ||
                    (r.CustomerName?.ToLower(tr).Contains(q) ?? false)).ToList();
            }

            var products = await db.Products
                .AsNoTracking()
                .Where(p => p.IsActive)
                .OrderBy(p => p.Category)
                .ThenBy(p => p.Name)
                .Select(p => new { p.Id, p.Barcode, p.Name, p.Gram })
                .ToListAsync();

            _suppressComboEvents = true;
            try
            {
                _receiptCombo.Properties.Items.Clear();
                foreach (var r in receipts)
                    _receiptCombo.Properties.Items.Add(new ReceiptOption(r.Id, $"{r.ReceiptNo} · {r.CreatedAt:dd.MM HH:mm} · {r.CustomerName} ({r.TotalTl:N0} ₺)"));

                if (_receiptCombo.Properties.Items.Count > 0)
                {
                    var match = _receiptCombo.Properties.Items.Cast<ReceiptOption>().FirstOrDefault(x => x.Id == currentTxId);
                    _receiptCombo.SelectedItem = match ?? _receiptCombo.Properties.Items[0];
                }
                else
                {
                    _receiptCombo.SelectedIndex = -1;
                }
                _filterCountLbl.Text = $"{receipts.Count} fiş";

                _productCombo.Properties.Items.Clear();
                foreach (var p in products)
                    _productCombo.Properties.Items.Add(new ProductOption(p.Id, $"{p.Barcode} · {p.Name} ({p.Gram:N2} gr)"));

                if (_productCombo.Properties.Items.Count > 0)
                {
                    var match = _productCombo.Properties.Items.Cast<ProductOption>().FirstOrDefault(x => x.Id == currentProdId);
                    _productCombo.SelectedItem = match ?? _productCombo.Properties.Items[0];
                }
            }
            finally
            {
                _suppressComboEvents = false;
            }
            return true;
        }
        catch (Exception ex)
        {
            XtraMessageBox.Show($"Fiş ve ürün listesi yüklenirken hata oluştu:\n{ex.Message}",
                "Yükleme Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private async Task LoadSelectedReceiptAsync()
    {
        var id = (_receiptCombo.SelectedItem as ReceiptOption)?.Id;
        await LoadReceiptByIdAsync(id);
    }

    public async Task LoadReceiptByIdAsync(int? txId)
    {
        _activeMode = "receipt";
        _rateWarnBanner.Visible = false;
        UpdateActiveModeButtons();
        try
        {
            if (_receiptCombo.Properties.Items.Count == 0 || (txId.HasValue && _receiptCombo.Properties.Items.Cast<ReceiptOption>().All(x => x.Id != txId.Value)))
            {
                if (!await ReloadSelectorsAsync(preferredTxId: txId))
                    return;
            }
            else if (txId.HasValue)
            {
                _suppressComboEvents = true;
                try
                {
                    var match = _receiptCombo.Properties.Items.Cast<ReceiptOption>().FirstOrDefault(x => x.Id == txId.Value);
                    if (match is not null) _receiptCombo.SelectedItem = match;
                }
                finally
                {
                    _suppressComboEvents = false;
                }
            }

            await using var db = await _dbFactory.CreateDbContextAsync();
            SaleTransaction? tx = null;
            if (txId.HasValue)
                tx = await db.SaleTransactions.AsNoTracking().Include(t => t.SaleLines).Include(t => t.TradeInLines).FirstOrDefaultAsync(t => t.Id == txId.Value);

            tx ??= await db.SaleTransactions.AsNoTracking().Include(t => t.SaleLines).Include(t => t.TradeInLines).OrderByDescending(t => t.CreatedAt).FirstOrDefaultAsync();
            if (tx is not null)
                ShowReport(new TradeInReceiptReport(tx));
        }
        catch (Exception ex)
        {
            XtraMessageBox.Show($"Fiş raporu yüklenirken hata oluştu:\n{ex.Message}",
                "Rapor Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task LoadCertificateAsync()
    {
        var prodId = (_productCombo.SelectedItem as ProductOption)?.Id;
        await LoadCertificateByProductIdAsync(prodId);
    }

    private async Task LoadCertificateByProductIdAsync(int? productId)
    {
        _activeMode = "cert";
        _rateWarnBanner.Visible = false;
        UpdateActiveModeButtons();
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            Product? prod = null;
            if (productId.HasValue)
                prod = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId.Value);

            prod ??= await db.Products.AsNoTracking().Where(p => p.IsActive).FirstOrDefaultAsync();
            if (prod is null)
            {
                _viewer.DocumentSource = null;
                _currentReport?.Dispose();
                _currentReport = null;
                XtraMessageBox.Show("Sertifika oluşturmak için aktif bir ürün bulunamadı.",
                    "Sertifika", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var selectedTxId = (_receiptCombo.SelectedItem as ReceiptOption)?.Id;
            var customerName = "Değerli Müşterimiz";
            if (selectedTxId.HasValue)
            {
                // Only pull customer name from the selected receipt if that receipt actually contains this product
                var txCustomer = await db.SaleTransactions.AsNoTracking()
                    .Where(t => t.Id == selectedTxId.Value && t.SaleLines.Any(l => l.ProductId == prod.Id))
                    .Select(t => t.CustomerName)
                    .FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(txCustomer) && !txCustomer.Contains("Perakende", StringComparison.OrdinalIgnoreCase))
                    customerName = txCustomer;
            }

            ShowReport(new GoldCertificateReport(prod, customerName));
        }
        catch (Exception ex)
        {
            XtraMessageBox.Show($"Sertifika raporu oluşturulurken hata oluştu:\n{ex.Message}",
                "Rapor Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task VoidSelectedReceiptAsync()
    {
        if (_isVoiding) return;
        if (_receiptCombo.SelectedItem is not ReceiptOption opt)
        {
            XtraMessageBox.Show("İptal edilecek bir fiş seçilmedi.", "Fiş İptali", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _isVoiding = true;
        _voidBtn.Enabled = false;
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var tx = await db.SaleTransactions
                .AsNoTracking()
                .Include(t => t.SaleLines)
                .Include(t => t.TradeInLines)
                .FirstOrDefaultAsync(t => t.Id == opt.Id);
            if (tx is null)
            {
                XtraMessageBox.Show("Seçili fiş veritabanında bulunamadı.", "Fiş İptali", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                await ReloadSelectorsAsync();
                return;
            }

            if (tx.ReceiptNo.StartsWith("IPT-", StringComparison.OrdinalIgnoreCase))
            {
                XtraMessageBox.Show("İptal ters fişi yeniden iptal edilemez.", "Fiş İptali", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var voidReceiptNo = $"IPT-{tx.ReceiptNo}";
            if (await db.SaleTransactions.AsNoTracking().AnyAsync(t => t.ReceiptNo == voidReceiptNo))
            {
                XtraMessageBox.Show($"'{tx.ReceiptNo}' numaralı fiş daha önce iptal edilmiş ({voidReceiptNo}).",
                    "Zaten İptal Edilmiş", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var reason = PromptVoidReason(tx);
            if (reason is null) return;

            if (!_session.RequireManagerApproval(this, $"Fiş iptal/iade: {tx.ReceiptNo} ({tx.TotalTl:N2} ₺) | Sebep: {reason}"))
                return;

            var confirm = XtraMessageBox.Show(
                $"Fiş No: {tx.ReceiptNo}\nMüşteri: {tx.CustomerName}\nNet Tutar: {tx.TotalTl:N2} ₺\nİptal Sebebi: {reason}\n\n" +
                "Bu fiş için ters iade kaydı açılacak, satılan stoklar geri eklenecek ve varsa cari bakiyesi düzeltilecektir. Onaylıyor musunuz?",
                "Fiş İptal / İade Onayı",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirm != DialogResult.Yes) return;

            SaleTransaction reversal;
            var missingProducts = new List<string>();
            await using var dbTx = await db.Database.BeginTransactionAsync();
            try
            {
                if (await db.SaleTransactions.AnyAsync(t => t.ReceiptNo == voidReceiptNo))
                {
                    await dbTx.RollbackAsync();
                    XtraMessageBox.Show($"'{tx.ReceiptNo}' numaralı fiş daha önce iptal edilmiş ({voidReceiptNo}).",
                        "Zaten İptal Edilmiş", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                reversal = new SaleTransaction
                {
                    ReceiptNo = voidReceiptNo,
                    CreatedAt = DateTime.Now,
                    AccountId = tx.AccountId,
                    CustomerName = tx.CustomerName,
                    TransactionType = tx.TransactionType,
                    PaymentMethod = tx.PaymentMethod,
                    HasSellRateUsed = tx.HasSellRateUsed,
                    HasBuyRateUsed = tx.HasBuyRateUsed,
                    TotalSaleHas = -tx.TotalSaleHas,
                    TotalTradeInHas = -tx.TotalTradeInHas,
                    NetHasDiff = -tx.NetHasDiff,
                    TotalWorkmanshipHas = -tx.TotalWorkmanshipHas,
                    TotalTl = -tx.TotalTl,
                    TotalUsd = -tx.TotalUsd,
                    EstimatedProfitHas = -tx.EstimatedProfitHas,
                    EstimatedProfitTl = -tx.EstimatedProfitTl,
                    Notes = $"İPTAL / İADE ({tx.ReceiptNo}) | Sebep: {reason} | İşleyen: {_session.ActorName}"
                };
                foreach (var line in tx.SaleLines)
                {
                    reversal.SaleLines.Add(new SaleLine
                    {
                        ProductId = line.ProductId,
                        ProductName = line.ProductName,
                        Category = line.Category,
                        Karat = line.Karat,
                        Milyem = line.Milyem,
                        Gram = -line.Gram,
                        Quantity = -line.Quantity,
                        WorkmanshipMilyem = line.WorkmanshipMilyem,
                        WorkmanshipTl = -line.WorkmanshipTl,
                        PureHasGram = -line.PureHasGram,
                        TotalHasWithWorkmanship = -line.TotalHasWithWorkmanship,
                        LineTotalTl = -line.LineTotalTl
                    });
                }

                foreach (var tline in tx.TradeInLines)
                {
                    reversal.TradeInLines.Add(new TradeInLine
                    {
                        Description = tline.Description,
                        Karat = tline.Karat,
                        Milyem = tline.Milyem,
                        Gram = -tline.Gram,
                        ScrapDeductionMilyem = tline.ScrapDeductionMilyem,
                        EffectiveHasGram = -tline.EffectiveHasGram,
                        LineTotalTl = -tline.LineTotalTl
                    });
                }

                db.SaleTransactions.Add(reversal);

                foreach (var line in tx.SaleLines.Where(l => l.ProductId.HasValue))
                {
                    var prod = await db.Products.FindAsync(line.ProductId!.Value);
                    if (prod is not null)
                        prod.StockQuantity += line.Quantity;
                    else
                        missingProducts.Add($"{line.ProductName} (ID: {line.ProductId.Value}, +{line.Quantity} ad)");
                }

                if (tx.AccountId.HasValue)
                {
                    var acc = await db.Accounts.FindAsync(tx.AccountId.Value);
                    if (acc is not null)
                    {
                        var receiptToken = $"Kasa Fiş {tx.ReceiptNo}";
                        var origMovs = await db.AccountMovements.AsNoTracking()
                            .Where(m => m.AccountId == acc.Id &&
                                        (m.Description == receiptToken || m.Description.StartsWith(receiptToken + " ")))
                            .ToListAsync();

                        var hasOrigMovs = origMovs.Count > 0;
                        if (hasOrigMovs || tx.PaymentMethod == "Cari Hesaba Yaz")
                        {
                            var revHas = hasOrigMovs ? -origMovs.Sum(m => m.HasDelta) : 0m;
                            var revTl = hasOrigMovs ? -origMovs.Sum(m => m.TlDelta) : -tx.TotalTl;
                            var revUsd = hasOrigMovs ? -origMovs.Sum(m => m.UsdDelta) : 0m;

                            if (hasOrigMovs)
                            {
                                acc.HasBalance += revHas;
                                acc.UsdBalance += revUsd;
                            }
                            acc.TlBalance += revTl;

                            db.AccountMovements.Add(new AccountMovement
                            {
                                AccountId = acc.Id,
                                Date = DateTime.Now,
                                HasDelta = revHas,
                                TlDelta = revTl,
                                UsdDelta = revUsd,
                                Description = $"Fiş İptali {voidReceiptNo}"
                            });
                        }
                    }
                }

                await db.SaveChangesAsync();
                await dbTx.CommitAsync();
            }
            catch (DbUpdateException ex)
            {
                try { await dbTx.RollbackAsync(); } catch { }
                XtraMessageBox.Show(
                    $"Fiş iptal işlemi veritabanı hatası nedeniyle tamamlanamadı. Tüm değişiklikler geri alındı.\n\nDetay: {ex.InnerException?.Message ?? ex.Message}",
                    "Fiş İptali Başarısız",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }
            catch (Exception ex)
            {
                try { await dbTx.RollbackAsync(); } catch { }
                XtraMessageBox.Show(
                    $"Fiş iptal işlemi sırasında beklenmeyen bir hata oluştu. Tüm değişiklikler geri alındı.\n\nDetay: {ex.Message}",
                    "Fiş İptali Başarısız",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            await _session.LogAuditAsync(_dbFactory, "SaleVoided",
                $"İptal edilen fiş: {tx.ReceiptNo} -> {voidReceiptNo} | Tutar: {tx.TotalTl:N2} ₺ | Sebep: {reason}" +
                (missingProducts.Count > 0 ? $" | Stok iadesi atlanan ürünler: {string.Join(", ", missingProducts)}" : string.Empty));

            if (missingProducts.Count > 0)
            {
                XtraMessageBox.Show(
                    "Fiş iptali tamamlandı ancak aşağıdaki ürün kartları veritabanında bulunamadığı için stok iadesi yapılamadı. Lütfen stokları manuel kontrol edin:\n\n- " +
                    string.Join("\n- ", missingProducts),
                    "Eksik Ürün Stok Uyarısı",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            await ReloadSelectorsAsync(preferredTxId: reversal.Id);
            await LoadReceiptByIdAsync(reversal.Id);
        }
        catch (Exception ex)
        {
            XtraMessageBox.Show($"Fiş iptal işlemi sırasında hata oluştu:\n{ex.Message}",
                "Fiş İptal Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _isVoiding = false;
            if (!_voidBtn.IsDisposed) _voidBtn.Enabled = true;
        }
    }

    private string? PromptVoidReason(SaleTransaction tx)
    {
        using var dlg = new XtraForm
        {
            Text = $"İptal Sebebi: {tx.ReceiptNo}",
            Size = new Size(460, 240),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        AtelierTheme.StyleDialog(dlg);
        dlg.BackColor = AtelierTheme.SurfaceWhite;
        dlg.Appearance.BackColor = AtelierTheme.SurfaceWhite;

        var infoLbl = new LabelControl
        {
            Text = $"Fiş No: {tx.ReceiptNo} · {tx.CustomerName} · {tx.TotalTl:N2} ₺\nİptal / iade sebebini giriniz (zorunlu):",
            Dock = DockStyle.Top,
            Height = 46,
            AutoSizeMode = LabelAutoSizeMode.None,
            UseMnemonic = false
        };
        infoLbl.Appearance.ForeColor = AtelierTheme.Warning;
        infoLbl.Appearance.Font = AtelierTheme.FontGridBold;
        infoLbl.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        infoLbl.Appearance.Options.UseForeColor = true;
        infoLbl.Appearance.Options.UseFont = true;

        var tbReason = new TextEdit { Dock = DockStyle.Top, Height = 34 };
        AtelierTheme.StyleTextEdit(tbReason);
        tbReason.Properties.NullValuePrompt = "Örn: Hatalı ürün okutuldu, müşteri iade etti...";
        tbReason.Properties.NullValuePromptShowForEmptyValue = true;

        var body = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 6), BorderStyle = BorderStyles.NoBorder };
        body.LookAndFeel.UseDefaultLookAndFeel = false;
        body.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        body.BackColor = AtelierTheme.SurfaceWhite;
        body.Controls.Add(tbReason);
        body.Controls.Add(infoLbl);

        var btnBar = new PanelControl { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(18, 6, 18, 12), BorderStyle = BorderStyles.NoBorder };
        btnBar.LookAndFeel.UseDefaultLookAndFeel = false;
        btnBar.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        btnBar.BackColor = AtelierTheme.SurfaceWhite;
        var okBtn = new SimpleButton { Text = "İptale Devam Et", Dock = DockStyle.Fill };
        AtelierTheme.StyleDangerButton(okBtn);
        okBtn.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(tbReason.Text))
            {
                XtraMessageBox.Show("İptal / iade sebebi boş bırakılamaz.", "Eksik Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                tbReason.Focus();
                return;
            }
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };
        btnBar.Controls.Add(okBtn);

        dlg.Controls.Add(body);
        dlg.Controls.Add(btnBar);
        if (dlg.ShowDialog(this) != DialogResult.OK) return null;
        return tbReason.Text.Trim().Replace("|", "/").Replace("]", ")");
    }

    private async Task LoadEndOfDayAsync(bool notifyIfMissingRate = true)
    {
        _activeMode = "eod";
        UpdateActiveModeButtons();
        try
        {
            var rates = await _rateService.GetRatesAsync();
            var hasSell = rates.FirstOrDefault(r => r.Code == "HAS")?.SellPrice ?? 0m;
            var hasRateAvailable = hasSell > 0m;
            _rateWarnBanner.Visible = !hasRateAvailable;
            if (!hasRateAvailable && notifyIfMissingRate)
            {
                XtraMessageBox.Show(
                    "Canlı HAS altın kuru alınamadı. Gün sonu raporunda kur değeri 0,00 ₺ (Kur Yok) ve TL bazlı kur riski 0 ₺ olarak işaretlenecektir.",
                    "Kur Yok Uyarısı",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            var fromDate = _dateFromEdit.EditValue is DateTime df && df != DateTime.MinValue ? df.Date : (DateTime?)null;
            var toDate = _dateToEdit.EditValue is DateTime dt && dt != DateTime.MinValue ? dt.Date : (DateTime?)null;

            await using var db = await _dbFactory.CreateDbContextAsync();
            IQueryable<SaleTransaction> query = db.SaleTransactions.AsNoTracking();
            if (fromDate.HasValue)
                query = query.Where(t => t.CreatedAt >= fromDate.Value);
            if (toDate.HasValue)
                query = query.Where(t => t.CreatedAt < toDate.Value.AddDays(1));

            var txs = await query.OrderByDescending(t => t.CreatedAt).ToListAsync();
            var refDate = toDate ?? DateTime.Today;
            var hedge = _hedgeAnalyzer.Analyze(txs, hasRateAvailable ? hasSell : 0m, refDate);
            ShowReport(new EndOfDayHasReport(txs, hedge, hasRateAvailable ? hasSell : 0m));
        }
        catch (Exception ex)
        {
            XtraMessageBox.Show($"Gün sonu raporu yüklenirken hata oluştu:\n{ex.Message}",
                "Rapor Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowReport(XtraReport report)
    {
        var previous = _currentReport;
        _currentReport = report;
        _currentReport.CreateDocument();
        _viewer.DocumentSource = _currentReport;
        previous?.Dispose();
    }

    private void ExportPdf()
    {
        if (_currentReport is null) return;
        using var sfd = new SaveFileDialog
        {
            Filter = "PDF Dosyası (*.pdf)|*.pdf",
            FileName = $"GursoyKuyumculuk_{_activeMode}_{DateTime.Now:yyyyMMdd_HHmm}.pdf"
        };
        if (sfd.ShowDialog(this) == DialogResult.OK)
        {
            try
            {
                _currentReport.ExportToPdf(sfd.FileName);
                XtraMessageBox.Show($"PDF başarıyla kaydedildi:\n{sfd.FileName}", "Rapor Dışa Aktarımı", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show($"PDF kaydedilemedi:\n{ex.Message}", "Dışa Aktarım Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _searchDebounceTimer.Stop();
            _searchDebounceTimer.Dispose();
            _currentReport?.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed record ReceiptOption(int Id, string Label) { public override string ToString() => Label; }
    private sealed record ProductOption(int Id, string Label) { public override string ToString() => Label; }
}
