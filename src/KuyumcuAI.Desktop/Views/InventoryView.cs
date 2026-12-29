using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Desktop.Security;
using KuyumcuAI.Desktop.Theme;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumcuAI.Desktop.Views;

public class InventoryView : XtraUserControl, IAtelierView
{
    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;
    private readonly LiveRateService _rateService;
    private readonly GoldMathEngine _mathEngine;
    private readonly SessionContext _session;

    private readonly LabelControl _subtitleLbl;
    private readonly LabelControl _totalHasLbl;
    private readonly LabelControl _totalValueLbl;
    private readonly LabelControl _stockCountLbl;
    private readonly GridControl _grid;
    private readonly GridView _view;
    private readonly SimpleButton _plusStockBtn;
    private readonly SimpleButton _minusStockBtn;
    private readonly SimpleButton _adjustStockBtn;
    private readonly CheckEdit _showInactiveChk;
    private bool _stockOpBusy;
    private bool _ratesDirty;

    public InventoryView(IServiceProvider sp)
    {
        _dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
        _rateService = sp.GetRequiredService<LiveRateService>();
        _mathEngine = sp.GetRequiredService<GoldMathEngine>();
        _session = sp.GetRequiredService<SessionContext>();

        BackColor = AtelierTheme.Canvas;

        _subtitleLbl = AtelierTheme.CreatePageHeader("Ürün ve Stok Kataloğu",
            "Canlı has kuruna göre otomatik hesaplanan ürün satış fiyatları", out var topBar);

        var btns = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 710,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = AtelierTheme.Canvas,
            Padding = new Padding(0, 8, 0, 0)
        };

        var addBtn = new SimpleButton { Text = "+ Yeni Ürün", Width = 110, Height = 38 };
        AtelierTheme.StyleGoldButton(addBtn);
        addBtn.Click += async (_, _) => await OpenProductDialogAsync();

        var editBtn = new SimpleButton { Text = "Düzenle", Width = 80, Height = 38 };
        AtelierTheme.StyleGhostButton(editBtn);
        editBtn.Click += async (_, _) => await EditSelectedProductAsync();

        var delBtn = new SimpleButton { Text = "Sil", Width = 60, Height = 38 };
        AtelierTheme.StyleDangerButton(delBtn);
        delBtn.Click += async (_, _) => await DeleteSelectedProductAsync();

        _plusStockBtn = new SimpleButton { Text = "+1 Stok", Width = 78, Height = 38 };
        AtelierTheme.StyleGhostButton(_plusStockBtn);
        _plusStockBtn.Click += async (_, _) => await ChangeSelectedStockByDeltaAsync(+1);

        _minusStockBtn = new SimpleButton { Text = "-1 Stok", Width = 78, Height = 38 };
        AtelierTheme.StyleGhostButton(_minusStockBtn);
        _minusStockBtn.Click += async (_, _) => await ChangeSelectedStockByDeltaAsync(-1);

        _adjustStockBtn = new SimpleButton { Text = "Stok Düzelt", Width = 104, Height = 38 };
        AtelierTheme.StyleGhostButton(_adjustStockBtn);
        _adjustStockBtn.Click += async (_, _) => await AdjustSelectedStockAsync();

        var refreshBtn = new SimpleButton { Text = "Yenile", Width = 72, Height = 38 };
        AtelierTheme.StyleGhostButton(refreshBtn);
        refreshBtn.Click += async (_, _) => await RefreshDataAsync();

        btns.Controls.Add(addBtn);
        btns.Controls.Add(editBtn);
        btns.Controls.Add(delBtn);
        btns.Controls.Add(_plusStockBtn);
        btns.Controls.Add(_minusStockBtn);
        btns.Controls.Add(_adjustStockBtn);
        btns.Controls.Add(refreshBtn);
        topBar.Controls.Add(btns);

        // Top summary strip: Total Vault Has (gr) + Total Live Stock Value (₺)
        var summaryStrip = new PanelControl { Dock = DockStyle.Top, Height = 46, Padding = new Padding(16, 8, 16, 8) };
        AtelierTheme.StyleCard(summaryStrip, AtelierTheme.GoldSoftBg, AtelierTheme.BorderGold);

        var summaryTbl = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, BackColor = AtelierTheme.GoldSoftBg };
        summaryTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28f));
        summaryTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28f));
        summaryTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24f));
        summaryTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));

        _totalHasLbl = CreateSummaryLabel("Toplam Kasa Has: 0,000 gr", AtelierTheme.GoldHover, HorzAlignment.Near);
        _totalValueLbl = CreateSummaryLabel("Canlı Stok Değeri: 0,00 ₺", AtelierTheme.InkPrimary, HorzAlignment.Center);
        _stockCountLbl = CreateSummaryLabel("Aktif Çeşit: 0 · Toplam Adet: 0", AtelierTheme.InkSecondary, HorzAlignment.Center);

        _showInactiveChk = new CheckEdit { Text = "Pasif Ürünleri Göster", Dock = DockStyle.Fill };
        AtelierTheme.StyleCheckEdit(_showInactiveChk);
        _showInactiveChk.Properties.Appearance.Font = AtelierTheme.FontGridBold;
        _showInactiveChk.Properties.Appearance.ForeColor = AtelierTheme.GoldDark;
        _showInactiveChk.Properties.Appearance.Options.UseFont = true;
        _showInactiveChk.Properties.Appearance.Options.UseForeColor = true;
        _showInactiveChk.Properties.GlyphAlignment = HorzAlignment.Near;
        _showInactiveChk.CheckedChanged += async (_, _) => await RefreshDataAsync();

        summaryTbl.Controls.Add(_totalHasLbl, 0, 0);
        summaryTbl.Controls.Add(_totalValueLbl, 1, 0);
        summaryTbl.Controls.Add(_stockCountLbl, 2, 0);
        summaryTbl.Controls.Add(_showInactiveChk, 3, 0);
        summaryStrip.Controls.Add(summaryTbl);

        var card = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(12) };
        AtelierTheme.StyleCard(card);
        _grid = new GridControl { Dock = DockStyle.Fill };
        _view = new GridView(_grid);
        _grid.MainView = _view;
        AtelierTheme.StyleGridView(_view);
        _view.OptionsView.ShowAutoFilterRow = true;

        _view.Columns.AddVisible("Barcode", "Barkod").Width = 120;
        _view.Columns.AddVisible("Name", "Ürün Adı").Width = 240;
        _view.Columns.AddVisible("CategoryLabel", "Kategori").Width = 125;
        _view.Columns.AddVisible("KaratLabel", "Ayar").Width = 120;
        AddNumCol("Gram", "Gram", "N3", 80);
        AddNumCol("WorkmanshipMilyem", "İşçilik (Mil.)", "N4", 95);
        AddNumCol("WorkmanshipTl", "İşçilik (₺)", "N0", 90);
        AddNumCol("CostHasGram", "Maliyet Has", "N4", 100);
        AddNumCol("HasEquivalent", "Has (gr)", "N3", 90);
        AddNumCol("LiveSellPriceTl", "Canlı Satış (₺)", "N2", 125);
        AddNumCol("StockQuantity", "Stok", "N0", 65);
        AddNumCol("CriticalStockLevel", "Kritik", "N0", 65);
        _view.Columns.AddVisible("StatusLabel", "Durum").Width = 72;
        _view.Columns.AddVisible("Notes", "Not").Width = 160;

        _view.RowCellStyle += (_, e) =>
        {
            if (_view.GetRow(e.RowHandle) is not ProductRow row) return;
            if (!row.IsActive)
            {
                e.Appearance.ForeColor = e.Column.FieldName == "StatusLabel" ? AtelierTheme.Danger : AtelierTheme.InkSecondary;
                if (e.Column.FieldName == "StatusLabel")
                {
                    e.Appearance.BackColor = AtelierTheme.DangerBg;
                    e.Appearance.Font = AtelierTheme.FontGridBold;
                }
                return;
            }
            if (e.Column.FieldName == "StockQuantity" && row.IsCritical)
            {
                e.Appearance.ForeColor = AtelierTheme.Danger;
                e.Appearance.BackColor = AtelierTheme.DangerBg;
                e.Appearance.Font = AtelierTheme.FontGridBold;
            }
            else if (e.Column.FieldName == "StatusLabel")
            {
                e.Appearance.ForeColor = AtelierTheme.Success;
                e.Appearance.Font = AtelierTheme.FontGridBold;
            }
        };
        _view.DoubleClick += (_, _) => ShowSelectedProductDetail();

        card.Controls.Add(_grid);

        Controls.Add(card);
        Controls.Add(CreateCanvasSpacer(10));
        Controls.Add(summaryStrip);
        Controls.Add(CreateCanvasSpacer(10));
        Controls.Add(topBar);

        _rateService.OnRatesUpdated += HandleRatesUpdated;
        Load += async (_, _) => await RefreshDataAsync();
    }

    private static PanelControl CreateCanvasSpacer(int height)
    {
        var spacer = new PanelControl { Dock = DockStyle.Top, Height = height, BorderStyle = BorderStyles.NoBorder };
        spacer.Appearance.BackColor = AtelierTheme.Canvas;
        spacer.Appearance.Options.UseBackColor = true;
        return spacer;
    }

    private static LabelControl CreateSummaryLabel(string text, Color foreColor, HorzAlignment align)
    {
        var lbl = new LabelControl { Text = text, Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
        lbl.Appearance.ForeColor = foreColor;
        lbl.Appearance.Font = AtelierTheme.FontHeaderBold;
        lbl.Appearance.TextOptions.HAlignment = align;
        lbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        lbl.Appearance.Options.UseFont = true;
        lbl.Appearance.Options.UseForeColor = true;
        return lbl;
    }

    private void AddNumCol(string field, string caption, string fmt, int width)
    {
        var c = _view.Columns.AddVisible(field, caption);
        c.Width = width;
        c.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        c.DisplayFormat.FormatString = fmt;
    }

    public async Task RefreshDataAsync()
    {
        _ratesDirty = false;
        var selectedProductId = (_view.GetFocusedRow() as ProductRow)?.Id;
        var rates = await _rateService.GetRatesAsync();
        var hasSell = rates.FirstOrDefault(r => r.Code == "HAS")?.SellPrice ?? 0m;
        var ceyrekSell = rates.FirstOrDefault(r => r.Code == "CEYREK")?.SellPrice ?? 0m;
        var yarimSell = rates.FirstOrDefault(r => r.Code == "YARIM")?.SellPrice ?? 0m;
        var tamSell = rates.FirstOrDefault(r => r.Code == "TAM")?.SellPrice ?? 0m;
        var ataSell = rates.FirstOrDefault(r => r.Code == "ATA")?.SellPrice ?? 0m;
        _subtitleLbl.Text = hasSell > 0m
            ? $"Tüm ürünlerin satış fiyatı anlık Has Altın kuruna ({hasSell:N2} ₺) göre otomatik güncellenir."
            : "UYARI: Canlı Has Altın kuru alınamadı (0,00 ₺). Fiyatlar kur gelince güncellenecektir.";

        var includeInactive = _showInactiveChk.Checked;
        await using var db = await _dbFactory.CreateDbContextAsync();
        IQueryable<Product> query = db.Products.AsNoTracking();
        if (!includeInactive)
            query = query.Where(p => p.IsActive);
        var list = await query.OrderByDescending(p => p.IsActive).ThenBy(p => p.Category).ThenBy(p => p.Gram).ToListAsync();

        decimal totalVaultHas = 0m;
        decimal totalLiveValue = 0m;
        int activeCount = 0;
        int inactiveCount = 0;
        int totalUnits = 0;
        int criticalCount = 0;

        decimal? ResolveSarrafiyeOverride(Product p)
        {
            if (p.Category != GoldCategory.Sarrafiye) return null;
            var low = p.Name.ToLower(new System.Globalization.CultureInfo("tr-TR"));
            if (low.Contains("çeyrek") || low.Contains("ceyrek")) return ceyrekSell > 0m ? ceyrekSell : null;
            if (low.Contains("yarım") || low.Contains("yarim")) return yarimSell > 0m ? yarimSell : null;
            if (low.Contains("ata") || low.Contains("cumhuriyet")) return ataSell > 0m ? ataSell : null;
            if (low.Contains("tam") || low.Contains("ziynet")) return tamSell > 0m ? tamSell : null;
            return null;
        }

        var rows = list.Select(p =>
        {
            var calc = _mathEngine.CalculateSaleLine(
                new SaleLineInput(p.Name, p.Category, p.Karat, p.Gram, p.Milyem, 1, p.WorkmanshipMilyem, p.WorkmanshipTl, p.Id, ResolveSarrafiyeOverride(p)),
                hasSell);
            var isCritical = p.IsActive && p.StockQuantity <= p.CriticalStockLevel;
            if (p.IsActive)
            {
                var pureUnitHas = _mathEngine.CalculateHas(p.Gram, p.Milyem);
                totalVaultHas += pureUnitHas * p.StockQuantity;
                totalLiveValue += calc.LineTotalTl * p.StockQuantity;
                totalUnits += p.StockQuantity;
                activeCount++;
                if (isCritical) criticalCount++;
            }
            else
            {
                inactiveCount++;
            }

            return new ProductRow(p.Id, p.Barcode, p.Name, p.Category.ToTurkishLabel(), p.Karat.ToTurkishLabel(),
                p.Gram, p.WorkmanshipMilyem, p.WorkmanshipTl, p.CostHasGram,
                calc.TotalHasWithWorkmanship, calc.LineTotalTl, p.StockQuantity, p.CriticalStockLevel,
                isCritical, p.IsActive, p.IsActive ? "Aktif" : "Pasif", p.Notes ?? string.Empty);
        }).ToList();

        _grid.DataSource = rows;
        if (selectedProductId.HasValue)
        {
            for (int handle = 0; handle < _view.DataRowCount; handle++)
            {
                if (_view.GetRow(handle) is ProductRow r && r.Id == selectedProductId.Value)
                {
                    _view.FocusedRowHandle = handle;
                    _view.MakeRowVisible(handle);
                    break;
                }
            }
        }

        _totalHasLbl.Text = $"Toplam Kasa Has: {totalVaultHas:N3} gr";
        _totalValueLbl.Text = hasSell > 0m ? $"Canlı Stok Değeri: {totalLiveValue:N2} ₺" : "Canlı Stok Değeri: Kur Yok";
        var baseCountText = includeInactive
            ? $"Aktif: {activeCount} · Pasif: {inactiveCount} ({totalUnits} ad)"
            : $"Aktif: {activeCount} çeşit ({totalUnits} adet)";
        _stockCountLbl.Text = criticalCount > 0 ? $"{baseCountText} · Kritik: {criticalCount}" : baseCountText;
        _stockCountLbl.Appearance.ForeColor = criticalCount > 0 ? AtelierTheme.Warning : AtelierTheme.InkSecondary;
    }

    private void SetStockButtonsEnabled(bool enabled)
    {
        if (!_plusStockBtn.IsDisposed) _plusStockBtn.Enabled = enabled;
        if (!_minusStockBtn.IsDisposed) _minusStockBtn.Enabled = enabled;
        if (!_adjustStockBtn.IsDisposed) _adjustStockBtn.Enabled = enabled;
    }

    private async Task ChangeSelectedStockByDeltaAsync(int delta)
    {
        if (_stockOpBusy) return;
        if (_view.GetFocusedRow() is not ProductRow row) return;
        if (!row.IsActive)
        {
            XtraMessageBox.Show("Pasif üründe stok işlemi yapılamaz; önce düzenleyip aktifleştirin.",
                "Pasif Ürün", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // Check next < 0 before prompting manager PIN
        if (delta < 0)
        {
            await using var preDb = await _dbFactory.CreateDbContextAsync();
            var preProd = await preDb.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == row.Id);
            if (preProd is null)
            {
                XtraMessageBox.Show("Seçili ürün veritabanında bulunamadı.", "Stok Güncelleme",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                await RefreshDataAsync();
                return;
            }
            if (!preProd.IsActive)
            {
                XtraMessageBox.Show("Pasif üründe stok işlemi yapılamaz; önce düzenleyip aktifleştirin.",
                    "Pasif Ürün", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                await RefreshDataAsync();
                return;
            }
            if (preProd.StockQuantity + delta < 0)
            {
                XtraMessageBox.Show($"\"{preProd.Name}\" ürününde stok 0'ın altına düşürülemez (Mevcut: {preProd.StockQuantity} adet).",
                    "Stok Düşme Engellendi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!_session.RequireManagerApproval(this, $"Stok düşme (-1): {row.Barcode} · {row.Name}"))
                return;
        }

        _stockOpBusy = true;
        SetStockButtonsEnabled(false);
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var p = await db.Products.FindAsync(row.Id);
            if (p is null)
            {
                XtraMessageBox.Show("Seçili ürün veritabanında bulunamadı.", "Stok Güncelleme",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                await RefreshDataAsync();
                return;
            }
            if (!p.IsActive)
            {
                XtraMessageBox.Show("Pasif üründe stok işlemi yapılamaz; önce düzenleyip aktifleştirin.",
                    "Pasif Ürün", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                await RefreshDataAsync();
                return;
            }

            var prev = p.StockQuantity;
            var next = prev + delta;
            if (next < 0)
            {
                XtraMessageBox.Show($"\"{p.Name}\" ürününde stok 0'ın altına düşürülemez (Mevcut: {prev} adet).",
                    "Stok Düşme Engellendi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            p.StockQuantity = next;
            await db.SaveChangesAsync();
            var action = delta >= 0 ? "StockIncremented" : "StockDecremented";
            await _session.LogAuditAsync(_dbFactory, action,
                $"Stok {(delta >= 0 ? $"+{delta}" : delta.ToString())}: {p.Barcode} · {p.Name} ({prev} -> {p.StockQuantity})");
            await RefreshDataAsync();
        }
        catch (DbUpdateException ex)
        {
            XtraMessageBox.Show($"Stok güncellenirken veritabanı hatası oluştu:\n{ex.InnerException?.Message ?? ex.Message}",
                "Kayıt Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _stockOpBusy = false;
            SetStockButtonsEnabled(true);
        }
    }

    private async Task AdjustSelectedStockAsync()
    {
        if (_stockOpBusy) return;
        if (_view.GetFocusedRow() is not ProductRow row) return;
        if (!row.IsActive)
        {
            XtraMessageBox.Show("Pasif üründe stok işlemi yapılamaz; önce düzenleyip aktifleştirin.",
                "Pasif Ürün", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = CreateDarkDialog($"Stok Düzeltme: {row.Barcode}", 440, 270);
        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 3,
            Padding = new Padding(18),
            BackColor = AtelierTheme.SurfaceWhite
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
        for (int i = 0; i < 3; i++) tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

        var infoLbl = new LabelControl
        {
            Text = $"{row.Name} (Mevcut: {row.StockQuantity} adet)",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            UseMnemonic = false
        };
        infoLbl.Appearance.ForeColor = AtelierTheme.GoldDark;
        infoLbl.Appearance.Font = AtelierTheme.FontGridBold;
        infoLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        infoLbl.Appearance.Options.UseFont = true;
        infoLbl.Appearance.Options.UseForeColor = true;
        tbl.Controls.Add(infoLbl, 0, 0);
        tbl.SetColumnSpan(infoLbl, 2);

        var spNewStock = StyleSpin(row.StockQuantity, 0m, 100000m, 1m, "N0");
        spNewStock.Properties.IsFloatValue = false;
        var tbReason = new TextEdit { Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(tbReason);
        tbReason.Properties.NullValuePrompt = "Örn: Sayım farkı, fire, toptancı girişi...";
        tbReason.Properties.NullValuePromptShowForEmptyValue = true;

        AddDlgRow(tbl, 1, "Yeni Stok Adedi", spNewStock);
        AddDlgRow(tbl, 2, "Düzeltme Gerekçesi *", tbReason);

        var btnBar = new PanelControl { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(18, 6, 18, 12), BorderStyle = BorderStyles.NoBorder };
        btnBar.LookAndFeel.UseDefaultLookAndFeel = false;
        btnBar.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        btnBar.BackColor = AtelierTheme.SurfaceWhite;
        btnBar.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        btnBar.Appearance.Options.UseBackColor = true;
        var okBtn = new SimpleButton { Text = "Stoğu Güncelle", Dock = DockStyle.Fill };
        AtelierTheme.StyleGoldButton(okBtn);
        okBtn.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(tbReason.Text))
            {
                XtraMessageBox.Show("Stok düzeltme gerekçesi boş bırakılamaz.", "Eksik Bilgi",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                tbReason.Focus();
                return;
            }
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };
        btnBar.Controls.Add(okBtn);
        dlg.Controls.Add(tbl);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        var newStock = (int)spNewStock.Value;
        var reason = tbReason.Text.Trim();
        if (newStock == row.StockQuantity) return;

        if (!_session.RequireManagerApproval(this, $"Stok düzeltme ({row.Barcode}): {row.StockQuantity} -> {newStock} | {reason}"))
            return;

        _stockOpBusy = true;
        SetStockButtonsEnabled(false);
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var p = await db.Products.FindAsync(row.Id);
            if (p is null)
            {
                XtraMessageBox.Show("Seçili ürün veritabanında bulunamadı.", "Stok Düzeltme",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                await RefreshDataAsync();
                return;
            }
            if (!p.IsActive)
            {
                XtraMessageBox.Show("Pasif üründe stok işlemi yapılamaz; önce düzenleyip aktifleştirin.",
                    "Pasif Ürün", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                await RefreshDataAsync();
                return;
            }

            var prev = p.StockQuantity;
            p.StockQuantity = newStock;
            await db.SaveChangesAsync();
            await _session.LogAuditAsync(_dbFactory, "StockAdjusted",
                $"Stok düzeltme: {p.Barcode} · {p.Name} ({prev} -> {newStock}) | Gerekçe: {reason}");
            await RefreshDataAsync();
        }
        catch (DbUpdateException ex)
        {
            XtraMessageBox.Show($"Stok güncellenirken veritabanı hatası oluştu:\n{ex.InnerException?.Message ?? ex.Message}",
                "Kayıt Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _stockOpBusy = false;
            SetStockButtonsEnabled(true);
        }
    }

    private async Task EditSelectedProductAsync()
    {
        if (_view.GetFocusedRow() is not ProductRow row) return;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.Products.FindAsync(row.Id);
        if (existing is null) return;
        await OpenProductDialogAsync(existing);
    }

    private async Task DeleteSelectedProductAsync()
    {
        if (_view.GetFocusedRow() is not ProductRow row) return;
        if (!row.IsActive)
        {
            XtraMessageBox.Show("Pasif üründe stok işlemi yapılamaz; önce düzenleyip aktifleştirin.",
                "Pasif Ürün", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!_session.RequireManagerApproval(this, $"\"{row.Name}\" ürününü stoktan kaldırma"))
            return;

        await using var db = await _dbFactory.CreateDbContextAsync();
        var p = await db.Products.FindAsync(row.Id);
        if (p is null) return;
        if (!p.IsActive)
        {
            XtraMessageBox.Show("Pasif üründe stok işlemi yapılamaz; önce düzenleyip aktifleştirin.",
                "Pasif Ürün", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await RefreshDataAsync();
            return;
        }

        var stockWarning = p.StockQuantity > 0
            ? $"\n\nDİKKAT: Bu üründe halen {p.StockQuantity} adet stok ({_mathEngine.CalculateHas(p.Gram, p.Milyem) * p.StockQuantity:N3} gr has) bulunuyor!"
            : string.Empty;

        var confirm = XtraMessageBox.Show(
            $"\"{p.Name}\" ({p.Barcode}) ürününü stok kataloğundan kaldırmak (pasife almak) istediğinize emin misiniz?{stockWarning}",
            "Ürün Silme Onayı",
            MessageBoxButtons.YesNo,
            p.StockQuantity > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        try
        {
            p.IsActive = false;
            await db.SaveChangesAsync();
            await _session.LogAuditAsync(_dbFactory, "ProductDeleted",
                $"Silinen ürün: {p.Barcode} · {p.Name} (Stok: {p.StockQuantity} adet)");
            await RefreshDataAsync();
        }
        catch (DbUpdateException ex)
        {
            XtraMessageBox.Show($"Ürün pasife alınırken veritabanı hatası oluştu:\n{ex.InnerException?.Message ?? ex.Message}",
                "Silme Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OpenProductDialogAsync(Product? existing = null)
    {
        var isEdit = existing is not null;
        int? reactivateId = null;
        using var dlg = CreateDarkDialog(isEdit ? $"Ürün Düzenle: {existing!.Name}" : "Yeni Ürün Ekle", 500, 645);

        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 12,
            Padding = new Padding(18),
            BackColor = AtelierTheme.SurfaceWhite
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));
        for (int i = 0; i < 12; i++) tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

        var tbBarcode = new TextEdit { Text = existing?.Barcode ?? $"KYM-{DateTime.Now:ddHHmmss}-{Random.Shared.Next(10, 99)}", Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(tbBarcode);
        var tbName = new TextEdit { Text = existing?.Name ?? string.Empty, Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(tbName);

        var cbCat = StyleCombo(new ComboBoxEdit { Dock = DockStyle.Fill });
        foreach (var catOpt in Enum.GetValues<GoldCategory>().Where(c => c != GoldCategory.HurdaBozdurma))
            cbCat.Properties.Items.Add(new CategoryOption(catOpt));
        var initialCat = existing?.Category ?? GoldCategory.BurmaBilezik;
        cbCat.SelectedItem = cbCat.Properties.Items.Cast<CategoryOption>().FirstOrDefault(x => x.Value == initialCat);

        var cbKarat = StyleCombo(new ComboBoxEdit { Dock = DockStyle.Fill });
        foreach (var karatOpt in Enum.GetValues<PurityKarat>())
            cbKarat.Properties.Items.Add(new KaratOption(karatOpt));
        var initialKarat = existing?.Karat ?? PurityKarat.Ayar22;
        bool suppressKaratChange = true;
        cbKarat.SelectedItem = cbKarat.Properties.Items.Cast<KaratOption>().FirstOrDefault(x => x.Value == initialKarat);

        var spMilyem = StyleSpin(existing?.Milyem ?? initialKarat.StandardMilyem(), 0.001m, 1.000m, 0.001m, "N4");
        cbKarat.SelectedIndexChanged += (_, _) =>
        {
            if (suppressKaratChange) return;
            if (cbKarat.SelectedItem is KaratOption ko)
                spMilyem.Value = ko.Value.StandardMilyem();
        };
        suppressKaratChange = false;

        var spGram = StyleSpin(existing?.Gram ?? 20m, 0.001m, 50000m, 0.10m, "N3");
        var spWork = StyleSpin(existing?.WorkmanshipMilyem ?? 0.018m, 0m, 1m, 0.001m, "N4");
        var spWorkTl = StyleSpin(existing?.WorkmanshipTl ?? 0m, 0m, 500000m, 100m, "N0");
        var spCostHas = StyleSpin(existing?.CostHasGram ?? 0m, 0m, 100000m, 0.01m, "N4");
        var spStock = StyleSpin(existing?.StockQuantity ?? 5m, 0m, 100000m, 1m, "N0");
        spStock.Properties.IsFloatValue = false;
        var spCritical = StyleSpin(existing?.CriticalStockLevel ?? 3m, 0m, 10000m, 1m, "N0");
        spCritical.Properties.IsFloatValue = false;
        var tbNotes = new TextEdit { Text = existing?.Notes ?? string.Empty, Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(tbNotes);

        AddDlgRow(tbl, 0, "Barkod", tbBarcode);
        AddDlgRow(tbl, 1, "Ürün Adı", tbName);
        AddDlgRow(tbl, 2, "Kategori", cbCat);
        AddDlgRow(tbl, 3, "Ayar", cbKarat);
        AddDlgRow(tbl, 4, "Milyem (Saflık)", spMilyem);
        AddDlgRow(tbl, 5, "Gram (gr)", spGram);
        AddDlgRow(tbl, 6, "İşçilik (Milyem)", spWork);
        AddDlgRow(tbl, 7, "Sabit İşçilik (₺)", spWorkTl);
        AddDlgRow(tbl, 8, "Maliyet Has (gr, 0=Oto)", spCostHas);
        AddDlgRow(tbl, 9, "Stok Adedi", spStock);
        AddDlgRow(tbl, 10, "Kritik Stok Seviyesi", spCritical);
        AddDlgRow(tbl, 11, "Notlar", tbNotes);

        var btnBar = new PanelControl { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(18, 6, 18, 12), BorderStyle = BorderStyles.NoBorder };
        btnBar.LookAndFeel.UseDefaultLookAndFeel = false;
        btnBar.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        btnBar.BackColor = AtelierTheme.SurfaceWhite;
        btnBar.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        btnBar.Appearance.Options.UseBackColor = true;

        var saveBtn = new SimpleButton { Text = isEdit ? "Değişiklikleri Kaydet" : "Ürünü Kaydet", Dock = DockStyle.Fill };
        AtelierTheme.StyleGoldButton(saveBtn);
        saveBtn.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(tbName.Text) || string.IsNullOrWhiteSpace(tbBarcode.Text))
            {
                XtraMessageBox.Show("Barkod ve Ürün Adı boş bırakılamaz.", "Eksik Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (spMilyem.Value <= 0m || spMilyem.Value > 1.000m)
            {
                XtraMessageBox.Show("Milyem değeri 0 ile 1,000 arasında olmalıdır.", "Geçersiz Milyem", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            saveBtn.Enabled = false;
            try
            {
                var barcode = tbBarcode.Text.Trim().ToUpperInvariant();
                await using var checkDb = await _dbFactory.CreateDbContextAsync();

                var activeDuplicate = await checkDb.Products.AsNoTracking()
                    .AnyAsync(p => p.IsActive && p.Barcode.ToUpper() == barcode && (!isEdit || p.Id != existing!.Id));
                if (activeDuplicate)
                {
                    XtraMessageBox.Show($"'{barcode}' barkodu başka bir aktif üründe zaten kayıtlı.", "Tekrarlanan Barkod",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    tbBarcode.SelectAll();
                    tbBarcode.Focus();
                    return;
                }

                var inactiveMatch = await checkDb.Products.AsNoTracking()
                    .FirstOrDefaultAsync(p => !p.IsActive && p.Barcode.ToUpper() == barcode && (!isEdit || p.Id != existing!.Id));
                reactivateId = null;
                if (inactiveMatch is not null)
                {
                    if (!isEdit)
                    {
                        var restore = XtraMessageBox.Show(
                            $"'{barcode}' barkodu daha önce pasife alınmış \"{inactiveMatch.Name}\" kaydına ait.\nBu kaydı yeni bilgilerle tekrar aktifleştirmek ister misiniz?",
                            "Pasif Barkod Bulundu",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question);
                        if (restore != DialogResult.Yes)
                        {
                            tbBarcode.SelectAll();
                            tbBarcode.Focus();
                            return;
                        }
                        reactivateId = inactiveMatch.Id;
                    }
                    else
                    {
                        XtraMessageBox.Show(
                            $"'{barcode}' barkodu pasife alınmış \"{inactiveMatch.Name}\" kaydında bulunduğu için veritabanı benzersizlik kuralı gereği kullanılamaz. Lütfen farklı bir barkod girin.",
                            "Barkod Kullanımda (Pasif)",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        tbBarcode.SelectAll();
                        tbBarcode.Focus();
                        return;
                    }
                }

                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show($"Barkod kontrolü yapılırken hata oluştu:\n{ex.Message}",
                    "Doğrulama Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!saveBtn.IsDisposed) saveBtn.Enabled = true;
            }
        };
        btnBar.Controls.Add(saveBtn);

        dlg.Controls.Add(tbl);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            var k = cbKarat.SelectedItem is KaratOption ko ? ko.Value : PurityKarat.Ayar22;
            var cat = cbCat.SelectedItem is CategoryOption co ? co.Value : GoldCategory.BurmaBilezik;
            var milyem = spMilyem.Value;
            var costHas = spCostHas.Value > 0m
                ? spCostHas.Value
                : _mathEngine.CalculateHas(spGram.Value, milyem + spWork.Value);
            var barcode = tbBarcode.Text.Trim().ToUpperInvariant();
            var name = tbName.Text.Trim();
            var notes = tbNotes.Text.Trim();
            var newStock = (int)spStock.Value;
            var newCritical = (int)spCritical.Value;

            await using var db = await _dbFactory.CreateDbContextAsync();
            string auditAction;
            string auditDetails;

            if (isEdit || reactivateId.HasValue)
            {
                var targetId = isEdit ? existing!.Id : reactivateId!.Value;
                var target = await db.Products.FindAsync(targetId);
                if (target is null) return;

                if (isEdit)
                {
                    var criticalChanges = new List<string>();
                    if (target.Milyem != milyem) criticalChanges.Add($"Milyem ({target.Milyem:N4}->{milyem:N4})");
                    if (target.Gram != spGram.Value) criticalChanges.Add($"Gram ({target.Gram:N3}->{spGram.Value:N3})");
                    if (target.WorkmanshipMilyem != spWork.Value) criticalChanges.Add($"İşçilik Milyem ({target.WorkmanshipMilyem:N4}->{spWork.Value:N4})");
                    if (target.WorkmanshipTl != spWorkTl.Value) criticalChanges.Add($"Sabit İşçilik ({target.WorkmanshipTl:N0}->{spWorkTl.Value:N0})");
                    if (target.CostHasGram != costHas) criticalChanges.Add($"Maliyet Has ({target.CostHasGram:N4}->{costHas:N4})");
                    if (target.StockQuantity != newStock) criticalChanges.Add($"Stok ({target.StockQuantity}->{newStock})");
                    if (criticalChanges.Count > 0 &&
                        !_session.RequireManagerApproval(this, $"Kritik alan değişikliği ({target.Barcode}): {string.Join(", ", criticalChanges)}"))
                        return;
                }
                else if (reactivateId.HasValue)
                {
                    if (!_session.RequireManagerApproval(this, $"Pasif ürünü yeniden aktifleştirme ({target.Barcode} · {target.Name})"))
                        return;
                }

                var changes = new List<string>();
                if (!string.Equals(target.Barcode, barcode, StringComparison.Ordinal)) changes.Add($"Barkod: {target.Barcode}->{barcode}");
                if (!string.Equals(target.Name, name, StringComparison.Ordinal)) changes.Add($"Ad: {target.Name}->{name}");
                if (target.Category != cat) changes.Add($"Kategori: {target.Category.ToTurkishLabel()}->{cat.ToTurkishLabel()}");
                if (target.Karat != k) changes.Add($"Ayar: {target.Karat.ToTurkishLabel()}->{k.ToTurkishLabel()}");
                if (target.Milyem != milyem) changes.Add($"Milyem: {target.Milyem:N4}->{milyem:N4}");
                if (target.Gram != spGram.Value) changes.Add($"Gram: {target.Gram:N3}->{spGram.Value:N3}");
                if (target.WorkmanshipMilyem != spWork.Value) changes.Add($"İşçilik Milyem: {target.WorkmanshipMilyem:N4}->{spWork.Value:N4}");
                if (target.WorkmanshipTl != spWorkTl.Value) changes.Add($"Sabit İşçilik: {target.WorkmanshipTl:N0}->{spWorkTl.Value:N0}");
                if (target.CostHasGram != costHas) changes.Add($"Maliyet Has: {target.CostHasGram:N4}->{costHas:N4}");
                if (target.StockQuantity != newStock) changes.Add($"Stok: {target.StockQuantity}->{newStock}");
                if (target.CriticalStockLevel != newCritical) changes.Add($"Kritik: {target.CriticalStockLevel}->{newCritical}");
                if (!string.Equals(target.Notes ?? string.Empty, notes, StringComparison.Ordinal)) changes.Add("Not güncellendi");

                target.Barcode = barcode;
                target.Name = name;
                target.Category = cat;
                target.Karat = k;
                target.Milyem = milyem;
                target.Gram = spGram.Value;
                target.WorkmanshipMilyem = spWork.Value;
                target.WorkmanshipTl = spWorkTl.Value;
                target.StockQuantity = newStock;
                target.CriticalStockLevel = newCritical;
                target.CostHasGram = costHas;
                target.Notes = notes;
                target.IsActive = true;

                auditAction = isEdit ? "ProductUpdated" : "ProductReactivated";
                var changeText = changes.Count > 0 ? string.Join(" | ", changes) : "Değişiklik yok";
                auditDetails = $"{(isEdit ? "Ürün düzenlendi" : "Pasif ürün yeniden aktifleştirildi")}: {target.Barcode} · {target.Name} | {changeText}";
            }
            else
            {
                var newProduct = new Product
                {
                    Barcode = barcode,
                    Name = name,
                    Category = cat,
                    Karat = k,
                    Milyem = milyem,
                    Gram = spGram.Value,
                    WorkmanshipMilyem = spWork.Value,
                    WorkmanshipTl = spWorkTl.Value,
                    StockQuantity = newStock,
                    CriticalStockLevel = newCritical,
                    CostHasGram = costHas,
                    Notes = notes,
                    IsActive = true
                };
                db.Products.Add(newProduct);

                auditAction = "ProductCreated";
                auditDetails = $"Yeni ürün eklendi: {newProduct.Barcode} · {newProduct.Name} | {newProduct.Karat.ToTurkishLabel()} | " +
                               $"Gram: {newProduct.Gram:N3} | Milyem: {newProduct.Milyem:N4} | İşçilik Milyem: {newProduct.WorkmanshipMilyem:N4} | Sabit İşçilik: {newProduct.WorkmanshipTl:N0} ₺ | Maliyet Has: {newProduct.CostHasGram:N4} | Stok: {newProduct.StockQuantity}";
            }

            try
            {
                await db.SaveChangesAsync();
                await _session.LogAuditAsync(_dbFactory, auditAction, auditDetails);
                await RefreshDataAsync();
            }
            catch (DbUpdateException ex)
            {
                XtraMessageBox.Show($"Ürün kaydedilirken veritabanı hatası oluştu:\n{ex.InnerException?.Message ?? ex.Message}",
                    "Kayıt Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private static XtraForm CreateDarkDialog(string title, int width, int height)
    {
        var dlg = new XtraForm
        {
            Text = title,
            Size = new Size(width, height),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        AtelierTheme.StyleDialog(dlg);
        dlg.BackColor = AtelierTheme.SurfaceWhite;
        dlg.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        return dlg;
    }

    private static ComboBoxEdit StyleCombo(ComboBoxEdit combo)
    {
        AtelierTheme.StyleComboBox(combo);
        combo.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        return combo;
    }

    private static SpinEdit StyleSpin(decimal value, decimal min, decimal max, decimal increment, string format)
    {
        var sp = new SpinEdit { Dock = DockStyle.Fill };
        AtelierTheme.StyleSpinEdit(sp);
        sp.Properties.MinValue = min;
        sp.Properties.MaxValue = max;
        sp.Properties.Increment = increment;
        sp.Properties.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        sp.Properties.DisplayFormat.FormatString = format;
        sp.Properties.EditFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        sp.Properties.EditFormat.FormatString = format;
        sp.Value = value;
        return sp;
    }

    private void ShowSelectedProductDetail()
    {
        var pt = _grid.PointToClient(MousePosition);
        var hit = _view.CalcHitInfo(pt);
        if (!hit.InRow && !hit.InRowCell) return;
        if (_view.GetRow(hit.RowHandle) is not ProductRow row) return;

        var details = new (string Label, string Value)[]
        {
            ("Barkod", row.Barcode),
            ("Ürün Adı", row.Name),
            ("Kategori", row.CategoryLabel),
            ("Ayar", row.KaratLabel),
            ("Gram", $"{row.Gram:N3} gr"),
            ("İşçilik (Milyem)", $"{row.WorkmanshipMilyem:N4}"),
            ("Sabit İşçilik", $"{row.WorkmanshipTl:N0} ₺"),
            ("Maliyet Has", $"{row.CostHasGram:N4} gr"),
            ("Has Karşılığı", $"{row.HasEquivalent:N3} gr"),
            ("Canlı Satış", $"{row.LiveSellPriceTl:N2} ₺"),
            ("Stok Adedi", $"{row.StockQuantity} adet"),
            ("Kritik Seviye", $"{row.CriticalStockLevel} adet"),
            ("Durum", row.StatusLabel),
            ("Not", string.IsNullOrWhiteSpace(row.Notes) ? "—" : row.Notes)
        };

        AtelierTheme.ShowDetailDialog(
            this,
            $"Ürün Detayı · {row.Barcode}",
            row.Name,
            details,
            primaryActionText: "Ürünü Düzenle",
            onPrimaryAction: () => _ = EditSelectedProductAsync());
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && _ratesDirty)
        {
            _ratesDirty = false;
            _ = RefreshDataAsync();
        }
    }

    private void HandleRatesUpdated()
    {
        if (!Visible)
        {
            _ratesDirty = true;
            return;
        }
        AtelierTheme.SafeInvokeAsync(this, RefreshDataAsync);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _rateService.OnRatesUpdated -= HandleRatesUpdated;
        base.Dispose(disposing);
    }

    private static void AddDlgRow(TableLayoutPanel tbl, int row, string label, Control c)
    {
        var l = new LabelControl { Text = label, Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Margin = new Padding(0, 0, 8, 0), UseMnemonic = false };
        l.Appearance.ForeColor = AtelierTheme.InkSecondary;
        l.Appearance.Font = AtelierTheme.FontGridBold;
        l.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        l.Appearance.Options.UseForeColor = true;
        l.Appearance.Options.UseFont = true;
        c.Dock = DockStyle.None;
        c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        tbl.Controls.Add(l, 0, row);
        tbl.Controls.Add(c, 1, row);
    }

    private sealed record CategoryOption(GoldCategory Value) { public override string ToString() => Value.ToTurkishLabel(); }
    private sealed record KaratOption(PurityKarat Value) { public override string ToString() => Value.ToTurkishLabel(); }

    public record ProductRow(
        int Id,
        string Barcode,
        string Name,
        string CategoryLabel,
        string KaratLabel,
        decimal Gram,
        decimal WorkmanshipMilyem,
        decimal WorkmanshipTl,
        decimal CostHasGram,
        decimal HasEquivalent,
        decimal LiveSellPriceTl,
        int StockQuantity,
        int CriticalStockLevel,
        bool IsCritical,
        bool IsActive,
        string StatusLabel,
        string Notes);
}
