using DevExpress.LookAndFeel;
using DevExpress.Utils;
using DevExpress.XtraCharts;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Desktop.Theme;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumcuAI.Desktop.Views;

public class DashboardView : XtraUserControl, IAtelierView
{
    private static readonly Font FontChartTitle = new("Segoe UI", 10f, FontStyle.Bold);
    private static readonly Font FontChartLabel = new("Segoe UI", 8.5f, FontStyle.Bold);
    private static readonly Font FontBarSeriesLabel = new("Segoe UI", 8f, FontStyle.Bold);

    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;
    private readonly LiveRateService _rateService;
    private readonly HedgeAnalyzer _hedgeAnalyzer;
    private readonly Action<int>? _openReceiptCallback;

    private readonly LabelControl _soldHasVal;
    private readonly LabelControl _soldHasSub;
    private readonly LabelControl _boughtHasVal;
    private readonly LabelControl _boughtHasSub;
    private readonly LabelControl _openHasVal;
    private readonly LabelControl _openHasSub;
    private readonly LabelControl _profitVal;
    private readonly LabelControl _profitSub;
    private readonly LabelControl _turnoverVal;
    private readonly LabelControl _turnoverSub;
    private readonly LabelControl _txCountVal;
    private readonly LabelControl _txCountSub;
    private readonly PanelControl _hedgeCard;
    private readonly LabelControl _hedgeTitleLbl;
    private readonly LabelControl _hedgeBodyLbl;
    private readonly LabelControl _lowStockStatusLbl;

    private readonly ChartControl _barChart;
    private readonly ChartControl _pieChart;
    private readonly GridControl _txGrid;
    private readonly GridView _txView;
    private readonly GridControl _lowStockGrid;
    private readonly GridView _lowStockView;
    private bool _ratesDirty;

    public DashboardView(IServiceProvider sp, Action openAiStudioCallback, Action<int>? openReceiptCallback = null)
    {
        _dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
        _rateService = sp.GetRequiredService<LiveRateService>();
        _hedgeAnalyzer = sp.GetRequiredService<HedgeAnalyzer>();
        _openReceiptCallback = openReceiptCallback;

        BackColor = AtelierTheme.Canvas;

        AtelierTheme.CreatePageHeader("Günlük Özet ve Has Altın Riski",
            "Günlük satılan has, geri alınan hurda ve kur riski özeti", out var header);

        var aiBtn = new SimpleButton { Text = "Yapay Zekaya Sor", Dock = DockStyle.Right, Width = 155 };
        AtelierTheme.StyleGoldButton(aiBtn);
        aiBtn.Click += (_, _) => openAiStudioCallback();
        header.Controls.Add(aiBtn);

        var kpiRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = 104, ColumnCount = 6, BackColor = AtelierTheme.Canvas };
        kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16f));
        kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16f));
        kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 17f));
        kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 17f));
        kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20f));
        kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 14f));
        var c1 = AtelierTheme.CreateKpiCard("Has Çıkışı", out _soldHasVal, out _soldHasSub);
        var c2 = AtelierTheme.CreateKpiCard("Hurda Girişi", out _boughtHasVal, out _boughtHasSub, AtelierTheme.Success);
        var c3 = AtelierTheme.CreateKpiCard("Net Açık Has", out _openHasVal, out _openHasSub, AtelierTheme.Warning);
        var c4 = AtelierTheme.CreateKpiCard("Tahmini Kâr", out _profitVal, out _profitSub, AtelierTheme.GoldDark);
        var c5 = AtelierTheme.CreateKpiCard("Günlük Ciro (₺)", out _turnoverVal, out _turnoverSub, AtelierTheme.GoldHover);
        var c6 = AtelierTheme.CreateKpiCard("İşlem Adedi", out _txCountVal, out _txCountSub, AtelierTheme.InkPrimary);
        c1.Dock = c2.Dock = c3.Dock = c4.Dock = c5.Dock = c6.Dock = DockStyle.Fill;
        c1.Margin = c2.Margin = c3.Margin = c4.Margin = c5.Margin = new Padding(0, 0, 8, 4);
        c6.Margin = new Padding(0, 0, 0, 4);
        kpiRow.Controls.Add(c1, 0, 0);
        kpiRow.Controls.Add(c2, 1, 0);
        kpiRow.Controls.Add(c3, 2, 0);
        kpiRow.Controls.Add(c4, 3, 0);
        kpiRow.Controls.Add(c5, 4, 0);
        kpiRow.Controls.Add(c6, 5, 0);

        _hedgeCard = new PanelControl { Dock = DockStyle.Top, Height = 96, Padding = new Padding(14, 8, 14, 8) };
        AtelierTheme.StyleCard(_hedgeCard, AtelierTheme.GoldSoftBg, AtelierTheme.BorderGold);
        _hedgeTitleLbl = AtelierTheme.CreateSectionTitle("Açık Pozisyon ve Sermaye Koruma Önerisi");
        _hedgeBodyLbl = new LabelControl { Text = "Analiz ediliyor...", Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, BackColor = Color.Transparent };
        _hedgeBodyLbl.Appearance.ForeColor = AtelierTheme.InkPrimary;
        _hedgeBodyLbl.Appearance.Font = AtelierTheme.FontGridRegular;
        _hedgeBodyLbl.Appearance.TextOptions.WordWrap = WordWrap.Wrap;
        _hedgeBodyLbl.Appearance.TextOptions.VAlignment = VertAlignment.Top;
        _hedgeBodyLbl.Appearance.Options.UseForeColor = true;
        _hedgeBodyLbl.Appearance.Options.UseFont = true;
        _hedgeBodyLbl.Appearance.Options.UseTextOptions = true;
        _hedgeCard.Controls.Add(_hedgeBodyLbl);
        _hedgeCard.Controls.Add(_hedgeTitleLbl);
        _hedgeCard.Resize += (_, _) => UpdateHedgeCardHeight();

        var chartsRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = 196, ColumnCount = 2, Padding = new Padding(0, 6, 0, 6), BackColor = AtelierTheme.Canvas };
        chartsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));
        chartsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));

        var barWrap = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(6), Margin = new Padding(0, 0, 8, 0) };
        AtelierTheme.StyleCard(barWrap);
        _barChart = CreateDarkChart("Son 14 Gün: Satılan Has vs. Hurda Has (gr)");
        barWrap.Controls.Add(_barChart);

        var pieWrap = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(6), Margin = new Padding(8, 0, 0, 0) };
        AtelierTheme.StyleCard(pieWrap);
        _pieChart = CreateDarkChart("Kategori Bazlı Has Satış Dağılımı (Son 30 Gün)");
        pieWrap.Controls.Add(_pieChart);

        chartsRow.Controls.Add(barWrap, 0, 0);
        chartsRow.Controls.Add(pieWrap, 1, 0);

        // Bottom row: Recent Transactions (left) + Low-Stock Alerts (right)
        var bottomRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = AtelierTheme.Canvas };
        bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62f));
        bottomRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38f));

        var gridCard = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 8), Margin = new Padding(0, 0, 8, 0) };
        AtelierTheme.StyleCard(gridCard);
        var gridTitle = AtelierTheme.CreateSectionTitle("Son Kasa ve Takas İşlemleri");
        _txGrid = new GridControl { Dock = DockStyle.Fill };
        _txView = new GridView(_txGrid);
        _txGrid.MainView = _txView;
        AtelierTheme.StyleGridView(_txView);
        _txView.Columns.AddVisible("ReceiptNo", "Fiş No").Width = 140;
        _txView.Columns.AddVisible("CreatedAt", "Tarih").DisplayFormat.FormatString = "dd.MM.yyyy HH:mm";
        _txView.Columns.AddVisible("CustomerName", "Müşteri");
        _txView.Columns.AddVisible("TransactionType", "Tür").Width = 90;
        _txView.Columns.AddVisible("TotalSaleHas", "Satış Has (gr)").DisplayFormat.FormatString = "N3";
        _txView.Columns.AddVisible("TotalTradeInHas", "Hurda Has (gr)").DisplayFormat.FormatString = "N3";
        _txView.Columns.AddVisible("TotalTl", "Net Tutar (₺)").DisplayFormat.FormatString = "N2";
        _txView.CustomColumnDisplayText += OnTransactionCustomDisplayText;
        _txView.RowCellStyle += OnTransactionRowCellStyle;
        _txView.DoubleClick += async (_, _) => await ShowSelectedTransactionDetailAsync();
        gridCard.Controls.Add(_txGrid);
        gridCard.Controls.Add(gridTitle);

        var lowStockCard = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 8), Margin = new Padding(8, 0, 0, 0) };
        AtelierTheme.StyleCard(lowStockCard);

        var lowHead = new PanelControl { Dock = DockStyle.Top, Height = 30, BorderStyle = BorderStyles.NoBorder };
        lowHead.LookAndFeel.UseDefaultLookAndFeel = false;
        lowHead.LookAndFeel.Style = LookAndFeelStyle.Flat;
        lowHead.BackColor = AtelierTheme.SurfaceWhite;
        lowHead.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        lowHead.Appearance.Options.UseBackColor = true;
        var lowTitle = AtelierTheme.CreateSectionTitle("Kritik Stok Uyarıları");
        lowTitle.Dock = DockStyle.Left;
        lowTitle.Width = 175;
        _lowStockStatusLbl = new LabelControl { Text = "Kontrol ediliyor...", Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, BackColor = Color.Transparent };
        _lowStockStatusLbl.Appearance.ForeColor = AtelierTheme.Warning;
        _lowStockStatusLbl.Appearance.Font = AtelierTheme.FontGridBold;
        _lowStockStatusLbl.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
        _lowStockStatusLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _lowStockStatusLbl.Appearance.Options.UseForeColor = true;
        _lowStockStatusLbl.Appearance.Options.UseFont = true;
        lowHead.Controls.Add(_lowStockStatusLbl);
        lowHead.Controls.Add(lowTitle);

        _lowStockGrid = new GridControl { Dock = DockStyle.Fill };
        _lowStockView = new GridView(_lowStockGrid);
        _lowStockGrid.MainView = _lowStockView;
        AtelierTheme.StyleGridView(_lowStockView);
        _lowStockView.Columns.AddVisible("Name", "Ürün").Width = 165;
        _lowStockView.Columns.AddVisible("KaratLabel", "Ayar").Width = 95;
        _lowStockView.Columns.AddVisible("StockQuantity", "Stok").Width = 55;
        _lowStockView.Columns.AddVisible("CriticalStockLevel", "Kritik").Width = 55;
        _lowStockView.RowCellStyle += (_, e) =>
        {
            if (e.Column.FieldName == "StockQuantity" && _lowStockView.GetRow(e.RowHandle) is LowStockRow row)
            {
                e.Appearance.Font = AtelierTheme.FontGridBold;
                e.Appearance.ForeColor = row.StockQuantity == 0 ? AtelierTheme.Danger : AtelierTheme.Warning;
                e.Appearance.BackColor = row.StockQuantity == 0 ? AtelierTheme.DangerBg : AtelierTheme.WarningBg;
            }
        };
        _lowStockView.DoubleClick += (_, _) => ShowSelectedLowStockDetail();

        lowStockCard.Controls.Add(_lowStockGrid);
        lowStockCard.Controls.Add(lowHead);

        bottomRow.Controls.Add(gridCard, 0, 0);
        bottomRow.Controls.Add(lowStockCard, 1, 0);

        var spacer = new PanelControl { Dock = DockStyle.Top, Height = 4, BorderStyle = BorderStyles.NoBorder };
        spacer.LookAndFeel.UseDefaultLookAndFeel = false;
        spacer.LookAndFeel.Style = LookAndFeelStyle.Flat;
        spacer.BackColor = AtelierTheme.Canvas;
        spacer.Appearance.BackColor = AtelierTheme.Canvas;
        spacer.Appearance.Options.UseBackColor = true;

        Controls.Add(bottomRow);
        Controls.Add(chartsRow);
        Controls.Add(_hedgeCard);
        Controls.Add(spacer);
        Controls.Add(kpiRow);
        Controls.Add(header);

        _rateService.OnRatesUpdated += HandleRatesUpdated;
        Load += async (_, _) => await RefreshDataAsync();
    }

    private static ChartControl CreateDarkChart(string title)
    {
        var chart = new ChartControl { Dock = DockStyle.Fill, BackColor = AtelierTheme.SurfaceWhite };
        chart.BorderOptions.Visibility = DefaultBoolean.False;
        chart.Legend.BackColor = AtelierTheme.SurfaceWhite;
        chart.Legend.TextColor = AtelierTheme.InkPrimary;
        chart.Legend.Border.Visibility = DefaultBoolean.False;
        chart.Legend.Font = FontChartLabel;
        chart.Titles.Add(new ChartTitle
        {
            Text = title,
            TextColor = AtelierTheme.GoldHover,
            Font = FontChartTitle
        });
        return chart;
    }

    public async Task RefreshDataAsync()
    {
        _ratesDirty = false;
        try
        {
            var rates = await _rateService.GetRatesAsync();
            var hasSell = rates.FirstOrDefault(r => r.Code == "HAS")?.SellPrice ?? 0m;
            var hasRateAvailable = hasSell > 0m;
            var cutoff = DateTime.Today.AddDays(-30);

            await using var db = await _dbFactory.CreateDbContextAsync();
            var allTx = await db.SaleTransactions
                .AsNoTracking()
                .Where(t => t.CreatedAt >= cutoff)
                .Include(t => t.SaleLines)
                .OrderByDescending(t => t.CreatedAt)
                .ToListAsync();
            var lowStockProducts = await db.Products
                .AsNoTracking()
                .Where(p => p.IsActive && p.StockQuantity <= p.CriticalStockLevel)
                .OrderBy(p => p.StockQuantity)
                .ThenBy(p => p.Name)
                .ToListAsync();

            var hedge = _hedgeAnalyzer.Analyze(allTx, hasRateAvailable ? hasSell : 0m);
            var todaysTx = allTx.Where(t => t.CreatedAt.Date == DateTime.Today).ToList();
            var todayProfit = todaysTx.Sum(t => t.EstimatedProfitTl);
            var todayTurnoverTl = todaysTx.Sum(t => t.TotalTl);
            var voidedReceiptNos = allTx
                .Where(IsVoidReceipt)
                .Select(t => t.ReceiptNo[4..])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var todayVoidCount = todaysTx.Count(IsVoidReceipt);
            var todayActiveCount = todaysTx.Count(t => !IsVoidReceipt(t) && !voidedReceiptNos.Contains(t.ReceiptNo));

            _soldHasVal.Text = $"{hedge.SoldHasToday:N2} gr";
            _soldHasVal.Appearance.ForeColor = AtelierTheme.GoldHover;
            _soldHasSub.Text = "Bugünkü saf has çıkışı";
            _boughtHasVal.Text = $"{hedge.BoughtHasToday:N2} gr";
            _boughtHasVal.Appearance.ForeColor = AtelierTheme.Success;
            _boughtHasSub.Text = "Bugünkü hurda alımı";
            _openHasVal.Text = $"{hedge.NetOpenHasPosition:+0.00;-0.00;0.00} gr";
            _openHasVal.Appearance.ForeColor = hedge.RiskLevel == HedgeRiskLevel.Kritik ? AtelierTheme.Danger : hedge.RiskLevel == HedgeRiskLevel.Dikkat ? AtelierTheme.Warning : AtelierTheme.Success;
            _openHasSub.Text = hasRateAvailable
                ? hedge.Headline
                : $"{hedge.Headline} · Kur Yok";
            _profitVal.Text = $"{todayProfit:N0} ₺";
            _profitVal.Appearance.ForeColor = AtelierTheme.GoldDark;
            _profitSub.Text = hasRateAvailable ? "İşçilik + makas" : "Kur yokken 0 ₺";
            _turnoverVal.Text = $"{todayTurnoverTl:N0} ₺";
            _turnoverVal.Appearance.ForeColor = AtelierTheme.GoldHover;
            _turnoverSub.Text = todayVoidCount > 0 ? $"Net ({todayVoidCount} iptal düşüldü)" : "Bugünkü net ciro";
            _txCountVal.Text = $"{todayActiveCount}";
            _txCountVal.Appearance.ForeColor = AtelierTheme.InkPrimary;
            _txCountSub.Text = todayVoidCount > 0 ? $"{todayVoidCount} iptal kaydı var" : "Bugünkü fiş adedi";

            var windowNote = $"[Analiz Penceresi: Bugün + son 30 gün ({cutoff:dd.MM.yyyy}–{DateTime.Today:dd.MM.yyyy}); daha eski geçmiş dahil değildir]";
            if (hasRateAvailable)
            {
                AtelierTheme.StyleCard(_hedgeCard, AtelierTheme.GoldSoftBg, AtelierTheme.BorderGold);
                _hedgeTitleLbl.Text = $"Açık Pozisyon ve Sermaye Koruma Önerisi ({hedge.RiskLevel} · HAS: {hasSell:N2} ₺)";
                _hedgeBodyLbl.Text = $"{hedge.Recommendation}\n{windowNote}";
            }
            else
            {
                AtelierTheme.StyleCard(_hedgeCard, AtelierTheme.DangerBg, AtelierTheme.Danger);
                _hedgeTitleLbl.Text = $"Açık Pozisyon ve Sermaye Koruma Önerisi ({hedge.RiskLevel} · HAS KURU YOK)";
                _hedgeBodyLbl.Text = $"UYARI: Canlı HAS altın kuru alınamadı. TL bazlı kur riski (sermaye erimesi) 0 ₺ / Kur Yok olarak işaretlenmiştir.\n{hedge.Recommendation}\n{windowNote}";
            }
            UpdateHedgeCardHeight();

            _barChart.Series.Clear();
            var sSold = new Series("Satılan Has (gr)", ViewType.Bar)
            {
                View = { Color = AtelierTheme.Gold },
                LabelsVisibility = DefaultBoolean.True
            };
            StyleBarSeriesLabel(sSold, AtelierTheme.GoldHover);

            var sBought = new Series("Hurda Has (gr)", ViewType.Bar)
            {
                View = { Color = AtelierTheme.Success },
                LabelsVisibility = DefaultBoolean.True
            };
            StyleBarSeriesLabel(sBought, AtelierTheme.InkPrimary);

            foreach (var g in allTx.GroupBy(t => t.CreatedAt.Date).OrderBy(g => g.Key).TakeLast(14))
            {
                var label = g.Key.ToString("dd.MM");
                sSold.Points.Add(new SeriesPoint(label, (double)decimal.Round(g.Sum(x => x.TotalSaleHas - x.TotalWorkmanshipHas), 2)));
                sBought.Points.Add(new SeriesPoint(label, (double)decimal.Round(g.Sum(x => x.TotalTradeInHas), 2)));
            }
            _barChart.Series.AddRange(sSold, sBought);
            if (_barChart.Diagram is XYDiagram diag)
            {
                diag.DefaultPane.BackColor = AtelierTheme.SurfaceWhite;
                diag.DefaultPane.BorderColor = AtelierTheme.BorderSubtle;
                diag.AxisX.Color = AtelierTheme.BorderSubtle;
                diag.AxisY.Color = AtelierTheme.BorderSubtle;
                diag.AxisX.Label.TextColor = AtelierTheme.InkPrimary;
                diag.AxisY.Label.TextColor = AtelierTheme.InkPrimary;
                diag.AxisX.Title.Text = "Tarih";
                diag.AxisX.Title.Visibility = DefaultBoolean.True;
                diag.AxisX.Title.TextColor = AtelierTheme.GoldHover;
                diag.AxisX.Title.Font = FontChartLabel;
                diag.AxisY.Title.Text = "Has Altın (gr)";
                diag.AxisY.Title.Visibility = DefaultBoolean.True;
                diag.AxisY.Title.TextColor = AtelierTheme.GoldHover;
                diag.AxisY.Title.Font = FontChartLabel;
                diag.AxisY.GridLines.Color = AtelierTheme.BorderSubtle;
            }

            _pieChart.Series.Clear();
            var pieSeries = new Series("Kategori", ViewType.Doughnut)
            {
                LabelsVisibility = DefaultBoolean.True
            };
            foreach (var cg in allTx.SelectMany(t => t.SaleLines).GroupBy(l => l.Category))
            {
                var value = decimal.Round(cg.Sum(x => x.TotalHasWithWorkmanship), 2);
                if (value <= 0m) continue;
                pieSeries.Points.Add(new SeriesPoint(cg.Key.ToTurkishLabel(), (double)value));
            }
            pieSeries.Label.TextPattern = "{A}: {VP:P0}";
            pieSeries.Label.TextColor = AtelierTheme.InkPrimary;
            pieSeries.Label.BackColor = AtelierTheme.SurfaceSoft;
            pieSeries.Label.Border.Color = AtelierTheme.BorderSubtle;
            pieSeries.Label.Border.Visibility = DefaultBoolean.True;
            pieSeries.Label.Font = FontChartLabel;
            pieSeries.LegendTextPattern = "{A} ({V:N2} gr)";
            if (pieSeries.Label is PieSeriesLabel pieLbl)
            {
                pieLbl.Position = PieSeriesLabelPosition.TwoColumns;
                pieLbl.ResolveOverlappingMode = ResolveOverlappingMode.Default;
            }
            _pieChart.Series.Add(pieSeries);

            _txGrid.DataSource = allTx.Take(25).ToList();

            _lowStockGrid.DataSource = lowStockProducts.Select(p =>
                new LowStockRow(p.Id, p.Name, p.Karat.ToTurkishLabel(), p.StockQuantity, p.CriticalStockLevel)).ToList();
            _lowStockStatusLbl.Text = lowStockProducts.Count == 0
                ? "Tüm stoklar güvenli"
                : $"{lowStockProducts.Count} ürün kritik seviyede";
            _lowStockStatusLbl.Appearance.ForeColor = lowStockProducts.Count == 0 ? AtelierTheme.Success : AtelierTheme.Danger;
        }
        catch (Exception ex)
        {
            MarkKpiStale(_soldHasVal, _soldHasSub);
            MarkKpiStale(_boughtHasVal, _boughtHasSub);
            MarkKpiStale(_openHasVal, _openHasSub);
            MarkKpiStale(_profitVal, _profitSub);
            MarkKpiStale(_turnoverVal, _turnoverSub);
            MarkKpiStale(_txCountVal, _txCountSub);

            _barChart.Series.Clear();
            _pieChart.Series.Clear();
            _txGrid.DataSource = null;
            _lowStockGrid.DataSource = null;

            AtelierTheme.StyleCard(_hedgeCard, AtelierTheme.DangerBg, AtelierTheme.Danger);
            _hedgeTitleLbl.Text = "Veri Yenileme Hatası (Güncel Değil / Hata)";
            _hedgeBodyLbl.Text = $"Günlük özet verileri yüklenirken hata oluştu: {ex.Message}";
            _lowStockStatusLbl.Text = "Güncel Değil / Hata";
            _lowStockStatusLbl.Appearance.ForeColor = AtelierTheme.Danger;
            UpdateHedgeCardHeight();
        }
    }

    private static void MarkKpiStale(LabelControl valLbl, LabelControl subLbl)
    {
        valLbl.Text = "—";
        valLbl.Appearance.ForeColor = AtelierTheme.Danger;
        subLbl.Text = "Güncel Değil / Hata";
    }

    private static bool IsVoidReceipt(SaleTransaction tx) =>
        !string.IsNullOrEmpty(tx.ReceiptNo) &&
        tx.ReceiptNo.StartsWith("IPT-", StringComparison.OrdinalIgnoreCase);

    private void OnTransactionCustomDisplayText(object? sender, DevExpress.XtraGrid.Views.Base.CustomColumnDisplayTextEventArgs e)
    {
        if (e.Column.FieldName != "TransactionType") return;
        var rowHandle = _txView.GetRowHandle(e.ListSourceRowIndex);
        if (_txView.GetRow(rowHandle) is SaleTransaction tx && IsVoidReceipt(tx))
            e.DisplayText = "İptal";
    }

    private void OnTransactionRowCellStyle(object? sender, RowCellStyleEventArgs e)
    {
        if (_txView.GetRow(e.RowHandle) is not SaleTransaction tx || !IsVoidReceipt(tx)) return;
        e.Appearance.ForeColor = AtelierTheme.Danger;
        e.Appearance.BackColor = AtelierTheme.DangerBg;
        if (e.Column.FieldName is "ReceiptNo" or "TransactionType" or "TotalTl")
            e.Appearance.Font = AtelierTheme.FontGridBold;
    }

    private void UpdateHedgeCardHeight()
    {
        if (_hedgeCard.IsDisposed || _hedgeBodyLbl.IsDisposed) return;
        var availWidth = Math.Max(200, _hedgeCard.ClientSize.Width - _hedgeCard.Padding.Horizontal - 4);
        var measured = TextRenderer.MeasureText(
            _hedgeBodyLbl.Text ?? string.Empty,
            _hedgeBodyLbl.Appearance.Font,
            new Size(availWidth, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        var target = Math.Clamp(_hedgeTitleLbl.Height + measured.Height + _hedgeCard.Padding.Vertical + 12, 96, 168);
        if (_hedgeCard.Height != target)
            _hedgeCard.Height = target;
    }

    private static void StyleBarSeriesLabel(Series series, Color textColor)
    {
        series.Label.TextPattern = "{V:N1}";
        series.Label.TextColor = textColor;
        series.Label.BackColor = AtelierTheme.SurfaceWhite;
        series.Label.Border.Visibility = DefaultBoolean.False;
        series.Label.Font = FontBarSeriesLabel;
        series.Label.ResolveOverlappingMode = ResolveOverlappingMode.Default;
    }

    private async Task ShowSelectedTransactionDetailAsync()
    {
        try
        {
            var pt = _txGrid.PointToClient(MousePosition);
            var hit = _txView.CalcHitInfo(pt);
            if (!hit.InRow && !hit.InRowCell) return;
            if (_txView.GetRow(hit.RowHandle) is not SaleTransaction row) return;

            await using var db = await _dbFactory.CreateDbContextAsync();
            var tx = await db.SaleTransactions
                .AsNoTracking()
                .Include(t => t.SaleLines)
                .Include(t => t.TradeInLines)
                .FirstOrDefaultAsync(t => t.Id == row.Id);
            if (tx is null) return;

            var saleSummary = tx.SaleLines.Count > 0
                ? string.Join(", ", tx.SaleLines.Select(s => $"{s.Quantity}x {s.ProductName} ({s.Gram:N2}g)"))
                : "Satış kalemi yok";
            var tradeSummary = tx.TradeInLines.Count > 0
                ? string.Join(", ", tx.TradeInLines.Select(t => $"{t.Description} ({t.Gram:N2}g)"))
                : "Hurda / takas yok";

            var details = new (string Label, string Value)[]
            {
                ("Fiş No", tx.ReceiptNo),
                ("Tarih", tx.CreatedAt.ToString("dd.MM.yyyy HH:mm")),
                ("Müşteri", tx.CustomerName),
                ("İşlem Türü", IsVoidReceipt(tx) ? "İptal" : tx.TransactionType.ToString()),
                ("Ödeme Şekli", tx.PaymentMethod),
                ("Satılan Ürünler", saleSummary),
                ("Alınan Hurdalar", tradeSummary),
                ("Net Has Farkı", $"{tx.NetHasDiff:+0.000;-0.000;0.000} gr"),
                ("Net Tutar", $"{tx.TotalTl:N2} ₺"),
                ("Notlar", string.IsNullOrWhiteSpace(tx.Notes) ? "—" : tx.Notes)
            };

            AtelierTheme.ShowDetailDialog(
                this,
                $"İşlem Detayı · {tx.ReceiptNo}",
                $"{tx.CustomerName} · {tx.CreatedAt:dd.MM.yyyy HH:mm}",
                details,
                primaryActionText: _openReceiptCallback is not null ? "Fişi Görüntüle / PDF" : null,
                onPrimaryAction: _openReceiptCallback is not null ? () => _openReceiptCallback(tx.Id) : null);
        }
        catch (Exception ex)
        {
            XtraMessageBox.Show($"İşlem detayı yüklenirken hata oluştu:\n{ex.Message}",
                "Detay Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ShowSelectedLowStockDetail()
    {
        var pt = _lowStockGrid.PointToClient(MousePosition);
        var hit = _lowStockView.CalcHitInfo(pt);
        if (!hit.InRow && !hit.InRowCell) return;
        if (_lowStockView.GetRow(hit.RowHandle) is not LowStockRow row) return;

        var details = new (string Label, string Value)[]
        {
            ("Ürün", row.Name),
            ("Ayar", row.KaratLabel),
            ("Mevcut Stok", $"{row.StockQuantity} adet"),
            ("Kritik Seviye", $"{row.CriticalStockLevel} adet")
        };

        AtelierTheme.ShowDetailDialog(
            this,
            "Kritik Stok Detayı",
            row.Name,
            details);
    }

    private sealed record LowStockRow(int Id, string Name, string KaratLabel, int StockQuantity, int CriticalStockLevel);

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
}
