using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Reporting;
using KuyumcuAI.Desktop.Security;
using KuyumcuAI.Desktop.Theme;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumcuAI.Desktop.Views;

public class CustodialOrdersView : XtraUserControl, IAtelierView
{
    private const string CancelStampPrefix = "[İPTAL: ";

    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;
    private readonly SessionContext _session;
    private readonly GridControl _grid;
    private readonly GridView _view;
    private readonly TextEdit _txtSearch;
    private readonly ComboBoxEdit _statusFilterCombo;
    private readonly ComboBoxEdit _sortCombo;
    private readonly LabelControl _countLbl;
    private readonly System.Windows.Forms.Timer _searchDebounceTimer;

    public CustodialOrdersView(IServiceProvider sp)
    {
        _dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
        _session = sp.GetRequiredService<SessionContext>();
        BackColor = AtelierTheme.Canvas;

        AtelierTheme.CreatePageHeader("Emanet, Kapora ve Atölye Tamir Takibi",
            "Müşteri ölçü, cila, özel sipariş ve düğün emanetleri aşama takibi", out var topBar);

        var btns = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 820,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = AtelierTheme.Canvas,
            Padding = new Padding(0, 8, 0, 0)
        };

        var addBtn = new SimpleButton { Text = "+ Yeni Emanet / Tamir", Width = 152, Height = 38 };
        AtelierTheme.StyleGoldButton(addBtn);
        addBtn.Click += async (_, _) => await OpenOrderDialogAsync();

        var editBtn = new SimpleButton { Text = "Düzenle", Width = 80, Height = 38 };
        AtelierTheme.StyleGhostButton(editBtn);
        editBtn.Click += async (_, _) => await EditSelectedOrderAsync();

        var advBtn = new SimpleButton { Text = "Sonraki Aşama", Width = 120, Height = 38 };
        AtelierTheme.StyleGhostButton(advBtn);
        advBtn.Click += async (_, _) => await AdvanceSelectedAsync();

        var stageBtn = new SimpleButton { Text = "Aşama Seç / Geri Al", Width = 148, Height = 38 };
        AtelierTheme.StyleGhostButton(stageBtn);
        stageBtn.Click += async (_, _) => await OpenStageSelectorDialogAsync();

        var ticketPdfBtn = new SimpleButton { Text = "Teslim Fişi PDF", Width = 126, Height = 38 };
        AtelierTheme.StyleGhostButton(ticketPdfBtn);
        ticketPdfBtn.Click += async (_, _) => await ExportSelectedTicketPdfAsync();

        var delBtn = new SimpleButton { Text = "İptal Et", Width = 84, Height = 38 };
        AtelierTheme.StyleDangerButton(delBtn);
        delBtn.Click += async (_, _) => await DeleteSelectedOrderAsync();

        btns.Controls.Add(addBtn);
        btns.Controls.Add(editBtn);
        btns.Controls.Add(advBtn);
        btns.Controls.Add(stageBtn);
        btns.Controls.Add(ticketPdfBtn);
        btns.Controls.Add(delBtn);
        topBar.Controls.Add(btns);

        // Filter bar inside dark surface
        var filterBar = new PanelControl { Dock = DockStyle.Top, Height = 48, Padding = new Padding(14, 8, 14, 8) };
        AtelierTheme.StyleCard(filterBar, AtelierTheme.SurfaceSoft, AtelierTheme.BorderSubtle);

        var filterTbl = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, BackColor = AtelierTheme.SurfaceSoft };
        filterTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42f));
        filterTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        filterTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        filterTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58f));

        _searchDebounceTimer = new System.Windows.Forms.Timer { Interval = 250 };
        _searchDebounceTimer.Tick += async (_, _) =>
        {
            _searchDebounceTimer.Stop();
            if (IsDisposed || Disposing) return;
            try
            {
                await RefreshDataAsync();
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !Disposing)
                    XtraMessageBox.Show($"Arama yenilenirken hata oluştu:\n{ex.Message}",
                        "Arama Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };

        _txtSearch = new TextEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 1, 10, 1) };
        AtelierTheme.StyleTextEdit(_txtSearch);
        _txtSearch.Properties.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        _txtSearch.Properties.NullValuePrompt = "Ara: müşteri, telefon, tür, kayıt no veya açıklama...";
        _txtSearch.Properties.NullValuePromptShowForEmptyValue = true;
        _txtSearch.EditValueChanged += (_, _) =>
        {
            _searchDebounceTimer.Stop();
            _searchDebounceTimer.Start();
        };

        _statusFilterCombo = new ComboBoxEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 1, 10, 1) };
        AtelierTheme.StyleComboBox(_statusFilterCombo);
        _statusFilterCombo.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        _statusFilterCombo.Properties.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        _statusFilterCombo.Properties.Items.AddRange(new object[]
        {
            "Tüm Kayıtlar",
            "Sadece Açık Kayıtlar",
            "Teslim Edilenler",
            "İptal Edilenler"
        });
        _statusFilterCombo.SelectedIndex = 0;
        _statusFilterCombo.SelectedIndexChanged += async (_, _) => await RefreshDataAsync();

        _sortCombo = new ComboBoxEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 1, 10, 1) };
        AtelierTheme.StyleComboBox(_sortCombo);
        _sortCombo.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        _sortCombo.Properties.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        _sortCombo.Properties.Items.AddRange(new object[]
        {
            "Teslim Tarihi (Yaklaşan)",
            "Teslim Tarihi (Uzak)",
            "Kayıt Tarihi (En Yeni)"
        });
        _sortCombo.SelectedIndex = 0;
        _sortCombo.SelectedIndexChanged += async (_, _) => await RefreshDataAsync();

        _countLbl = new LabelControl { Text = "Toplam: 0 kayıt", Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
        _countLbl.Appearance.ForeColor = AtelierTheme.GoldDark;
        _countLbl.Appearance.Font = AtelierTheme.FontGridBold;
        _countLbl.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Far;
        _countLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        _countLbl.Appearance.Options.UseFont = true;
        _countLbl.Appearance.Options.UseForeColor = true;

        filterTbl.Controls.Add(_txtSearch, 0, 0);
        filterTbl.Controls.Add(_statusFilterCombo, 1, 0);
        filterTbl.Controls.Add(_sortCombo, 2, 0);
        filterTbl.Controls.Add(_countLbl, 3, 0);
        filterBar.Controls.Add(filterTbl);

        var card = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(12) };
        AtelierTheme.StyleCard(card);
        _grid = new GridControl { Dock = DockStyle.Fill };
        _view = new GridView(_grid);
        _grid.MainView = _view;
        AtelierTheme.StyleGridView(_view);
        _view.Columns.AddVisible("OrderNo", "Kayıt No").Width = 125;
        _view.Columns.AddVisible("OrderKind", "Tür").Width = 115;
        _view.Columns.AddVisible("Karat", "Ayar").Width = 110;
        _view.Columns.AddVisible("CustomerName", "Müşteri").Width = 165;
        _view.Columns.AddVisible("Description", "Açıklama").Width = 270;
        var gramCol = _view.Columns.AddVisible("Gram", "Gram");
        gramCol.Width = 85;
        gramCol.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        gramCol.DisplayFormat.FormatString = "N2";
        var depTlCol = _view.Columns.AddVisible("DepositTl", "Kapora (₺)");
        depTlCol.Width = 105;
        depTlCol.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        depTlCol.DisplayFormat.FormatString = "N0";
        var depHasCol = _view.Columns.AddVisible("DepositHas", "Kapora Has (gr)");
        depHasCol.Width = 110;
        depHasCol.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        depHasCol.DisplayFormat.FormatString = "N3";
        var dueCol = _view.Columns.AddVisible("DueDate", "Teslim Tarihi");
        dueCol.Width = 105;
        dueCol.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
        dueCol.DisplayFormat.FormatString = "dd.MM.yyyy";
        _view.Columns.AddVisible("Status", "Durum").Width = 130;
        _view.CustomColumnDisplayText += OnOrderCustomColumnDisplayText;
        _view.RowCellStyle += OnOrderRowCellStyle;
        _view.DoubleClick += (_, _) => ShowSelectedOrderDetail();

        card.Controls.Add(_grid);

        Controls.Add(card);
        Controls.Add(CreateCanvasSpacer(10));
        Controls.Add(filterBar);
        Controls.Add(CreateCanvasSpacer(10));
        Controls.Add(topBar);

        Load += async (_, _) => await RefreshDataAsync();
    }

    private static bool IsCancelled(CustodialOrder order) =>
        !string.IsNullOrEmpty(order.Description) &&
        order.Description.Contains(CancelStampPrefix, StringComparison.Ordinal);

    private static string StatusToTurkish(CustodialStatus status) => status switch
    {
        CustodialStatus.TeslimAlindi => "Teslim Alındı",
        CustodialStatus.Atolyede => "Atölyede",
        CustodialStatus.Hazir => "Hazır",
        CustodialStatus.TeslimEdildi => "Teslim Edildi",
        _ => status.ToString()
    };

    private static string EffectiveStatusText(CustodialOrder order) =>
        IsCancelled(order) ? "İptal Edildi" : StatusToTurkish(order.Status);

    private void OnOrderCustomColumnDisplayText(object? sender, DevExpress.XtraGrid.Views.Base.CustomColumnDisplayTextEventArgs e)
    {
        if (e.Column.FieldName == "Karat" && e.Value is PurityKarat karat)
            e.DisplayText = karat.ToTurkishLabel();
        else if (e.Column.FieldName == "Status" && e.Value is CustodialStatus status)
        {
            var rowHandle = _view.GetRowHandle(e.ListSourceRowIndex);
            if (_view.GetRow(rowHandle) is CustodialOrder ord && IsCancelled(ord))
                e.DisplayText = "İptal Edildi";
            else
                e.DisplayText = StatusToTurkish(status);
        }
    }

    private void OnOrderRowCellStyle(object? sender, RowCellStyleEventArgs e)
    {
        if (_view.GetRow(e.RowHandle) is not CustodialOrder order) return;

        var cancelled = IsCancelled(order);
        if (e.Column.FieldName == "DueDate" &&
            !cancelled &&
            order.Status != CustodialStatus.TeslimEdildi &&
            order.DueDate.Date < DateTime.Today)
        {
            e.Appearance.Font = AtelierTheme.FontGridBold;
            e.Appearance.ForeColor = AtelierTheme.Danger;
            e.Appearance.BackColor = AtelierTheme.DangerBg;
            return;
        }

        if (e.Column.FieldName != "Status") return;

        e.Appearance.Font = AtelierTheme.FontGridBold;
        if (cancelled)
        {
            e.Appearance.ForeColor = AtelierTheme.Danger;
            e.Appearance.BackColor = AtelierTheme.DangerBg;
            return;
        }

        switch (order.Status)
        {
            case CustodialStatus.TeslimAlindi:
                e.Appearance.ForeColor = AtelierTheme.GoldHover;
                e.Appearance.BackColor = AtelierTheme.GoldSoftBg;
                break;
            case CustodialStatus.Atolyede:
                e.Appearance.ForeColor = AtelierTheme.Warning;
                e.Appearance.BackColor = AtelierTheme.WarningBg;
                break;
            case CustodialStatus.Hazir:
                e.Appearance.ForeColor = AtelierTheme.Success;
                e.Appearance.BackColor = AtelierTheme.SuccessBg;
                break;
            case CustodialStatus.TeslimEdildi:
                e.Appearance.ForeColor = AtelierTheme.InkSecondary;
                e.Appearance.BackColor = AtelierTheme.SurfaceSoft;
                break;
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
        await using var db = await _dbFactory.CreateDbContextAsync();
        var allItems = await db.CustodialOrders.AsNoTracking().ToListAsync();

        var openCount = allItems.Count(o => !IsCancelled(o) && o.Status != CustodialStatus.TeslimEdildi);
        var cancelledCount = allItems.Count(IsCancelled);

        IEnumerable<CustodialOrder> filtered = _statusFilterCombo.SelectedIndex switch
        {
            1 => allItems.Where(o => !IsCancelled(o) && o.Status != CustodialStatus.TeslimEdildi),
            2 => allItems.Where(o => !IsCancelled(o) && o.Status == CustodialStatus.TeslimEdildi),
            3 => allItems.Where(IsCancelled),
            _ => allItems
        };

        var search = _txtSearch.Text?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            var tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            var q = search.ToLower(tr);
            filtered = filtered.Where(o =>
                (o.OrderNo?.ToLower(tr).Contains(q) ?? false) ||
                (o.CustomerName?.ToLower(tr).Contains(q) ?? false) ||
                (o.Phone?.ToLower(tr).Contains(q) ?? false) ||
                (o.OrderKind?.ToLower(tr).Contains(q) ?? false) ||
                (o.Description?.ToLower(tr).Contains(q) ?? false));
        }

        var ordered = _sortCombo.SelectedIndex switch
        {
            1 => filtered.OrderBy(o => IsCancelled(o) || o.Status == CustodialStatus.TeslimEdildi)
                         .ThenByDescending(o => o.DueDate)
                         .ThenByDescending(o => o.CreatedAt)
                         .ToList(),
            2 => filtered.OrderByDescending(o => o.CreatedAt).ToList(),
            _ => filtered.OrderBy(o => IsCancelled(o) || o.Status == CustodialStatus.TeslimEdildi)
                         .ThenBy(o => o.DueDate)
                         .ThenByDescending(o => o.CreatedAt)
                         .ToList()
        };

        _grid.DataSource = ordered;
        _countLbl.Text = $"Listelenen: {ordered.Count} | Açık: {openCount} | İptal: {cancelledCount} | Toplam: {allItems.Count}";
    }

    private void ShowSelectedOrderDetail()
    {
        var pt = _grid.PointToClient(MousePosition);
        var hit = _view.CalcHitInfo(pt);
        if (!hit.InRow && !hit.InRowCell) return;
        if (_view.GetRow(hit.RowHandle) is not CustodialOrder order) return;

        var cancelled = IsCancelled(order);
        var details = new (string Label, string Value)[]
        {
            ("Kayıt No", order.OrderNo),
            ("Tür", order.OrderKind),
            ("Ayar", order.Karat.ToTurkishLabel()),
            ("Müşteri", order.CustomerName),
            ("Telefon", string.IsNullOrWhiteSpace(order.Phone) ? "—" : order.Phone),
            ("Gram", $"{order.Gram:N2} gr"),
            ("Kapora (₺)", $"{order.DepositTl:N0} ₺"),
            ("Kapora Has", $"{order.DepositHas:N3} gr"),
            ("Teslim Tarihi", order.DueDate.ToString("dd.MM.yyyy")),
            ("Durum", EffectiveStatusText(order)),
            ("Açıklama", string.IsNullOrWhiteSpace(order.Description) ? "—" : order.Description)
        };

        AtelierTheme.ShowDetailDialog(
            this,
            $"Emanet / Tamir Detayı · {order.OrderNo}",
            $"{order.CustomerName} · {order.OrderKind}",
            details,
            primaryActionText: cancelled || order.Status == CustodialStatus.TeslimEdildi ? null : "Kaydı Düzenle",
            onPrimaryAction: cancelled || order.Status == CustodialStatus.TeslimEdildi ? null : () => _ = EditSelectedOrderAsync());
    }

    private async Task ExportSelectedTicketPdfAsync()
    {
        if (_view.GetFocusedRow() is not CustodialOrder selected)
        {
            XtraMessageBox.Show("Teslim fişi oluşturmak için lütfen listeden bir kayıt seçin.",
                "Teslim Fişi PDF", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var item = await db.CustodialOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == selected.Id);
        if (item is null)
        {
            XtraMessageBox.Show("Seçili emanet / tamir kaydı veritabanında bulunamadı. Liste yenilenecektir.",
                "Teslim Fişi PDF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await RefreshDataAsync();
            return;
        }

        var safeOrderNo = string.Concat(item.OrderNo.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();
        if (string.IsNullOrWhiteSpace(safeOrderNo)) safeOrderNo = $"EMN_{item.Id}";

        using var sfd = new SaveFileDialog
        {
            Filter = "PDF Dosyası (*.pdf)|*.pdf",
            FileName = $"GursoyKuyumculuk_Emanet_{safeOrderNo}_{DateTime.Now:yyyyMMdd_HHmm}.pdf"
        };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            using var report = new CustodialTicketReport(item);
            report.CreateDocument();
            report.ExportToPdf(sfd.FileName);
            XtraMessageBox.Show($"Teslim fişi PDF dosyası kaydedildi:\n{sfd.FileName}",
                "Teslim Fişi PDF", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            XtraMessageBox.Show($"Teslim fişi PDF dışa aktarılırken hata oluştu:\n{ex.Message}",
                "Dışa Aktarım Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task AdvanceSelectedAsync()
    {
        if (_view.GetFocusedRow() is not CustodialOrder order) return;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var item = await db.CustodialOrders.FindAsync(order.Id);
        if (item is null)
        {
            XtraMessageBox.Show("Seçili emanet / tamir kaydı veritabanında bulunamadı.",
                "Aşama Güncelleme", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await RefreshDataAsync();
            return;
        }

        if (IsCancelled(item))
        {
            XtraMessageBox.Show($"\"{item.OrderNo}\" kaydı iptal edildiği için aşaması ilerletilemez.",
                "İşlem Engellendi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (item.Status >= CustodialStatus.TeslimEdildi)
        {
            XtraMessageBox.Show($"\"{item.OrderNo}\" kaydı zaten 'Teslim Edildi' durumunda.",
                "Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var nextStatus = (CustodialStatus)((int)item.Status + 1);
        if (!ConfirmAndAuthorizeStatusChange(item, nextStatus))
            return;

        await ApplyStatusTransitionAsync(db, item, nextStatus);
    }

    private async Task OpenStageSelectorDialogAsync()
    {
        if (_view.GetFocusedRow() is not CustodialOrder order) return;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var item = await db.CustodialOrders.FindAsync(order.Id);
        if (item is null)
        {
            XtraMessageBox.Show("Seçili emanet / tamir kaydı veritabanında bulunamadı.",
                "Aşama Değiştirme", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await RefreshDataAsync();
            return;
        }

        if (IsCancelled(item))
        {
            XtraMessageBox.Show($"\"{item.OrderNo}\" kaydı iptal edildiği için aşaması değiştirilemez.",
                "İşlem Engellendi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new XtraForm
        {
            Text = $"Aşama Seç: {item.OrderNo}",
            Size = new Size(400, 220),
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
            Text = $"{item.CustomerName} · Mevcut: {StatusToTurkish(item.Status)}",
            Dock = DockStyle.Top,
            Height = 32,
            AutoSizeMode = LabelAutoSizeMode.None,
            UseMnemonic = false
        };
        infoLbl.Appearance.ForeColor = AtelierTheme.GoldDark;
        infoLbl.Appearance.Font = AtelierTheme.FontGridBold;
        infoLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        infoLbl.Appearance.Options.UseFont = true;
        infoLbl.Appearance.Options.UseForeColor = true;

        var cbStage = new ComboBoxEdit { Dock = DockStyle.Top, Height = 34 };
        AtelierTheme.StyleComboBox(cbStage);
        cbStage.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        foreach (var st in Enum.GetValues<CustodialStatus>())
            cbStage.Properties.Items.Add(new StatusOption(st));
        cbStage.SelectedItem = cbStage.Properties.Items.Cast<StatusOption>().FirstOrDefault(x => x.Value == item.Status);

        var body = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(18, 14, 18, 8), BorderStyle = BorderStyles.NoBorder };
        body.LookAndFeel.UseDefaultLookAndFeel = false;
        body.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        body.BackColor = AtelierTheme.SurfaceWhite;
        body.Controls.Add(cbStage);
        body.Controls.Add(infoLbl);

        var btnBar = new PanelControl { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(18, 6, 18, 12), BorderStyle = BorderStyles.NoBorder };
        btnBar.LookAndFeel.UseDefaultLookAndFeel = false;
        btnBar.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        btnBar.BackColor = AtelierTheme.SurfaceWhite;
        var okBtn = new SimpleButton { Text = "Aşamayı Güncelle", Dock = DockStyle.Fill };
        AtelierTheme.StyleGoldButton(okBtn);
        okBtn.Click += (_, _) =>
        {
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };
        btnBar.Controls.Add(okBtn);

        dlg.Controls.Add(body);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (cbStage.SelectedItem is not StatusOption opt || opt.Value == item.Status) return;

        if (!ConfirmAndAuthorizeStatusChange(item, opt.Value))
            return;

        await ApplyStatusTransitionAsync(db, item, opt.Value);
    }

    private bool ConfirmAndAuthorizeStatusChange(CustodialOrder item, CustodialStatus targetStatus)
    {
        if (item.Status == CustodialStatus.TeslimEdildi && targetStatus < CustodialStatus.TeslimEdildi)
        {
            if (!_session.RequireManagerApproval(this, $"Teslim edilmiş kaydı geri alma: {item.OrderNo} -> {StatusToTurkish(targetStatus)}"))
                return false;
        }

        if (targetStatus == CustodialStatus.TeslimEdildi)
        {
            var depInfo = (item.DepositTl > 0m || item.DepositHas > 0m)
                ? $"\nKapora: {item.DepositTl:N0} ₺ / {item.DepositHas:N3} gr Has"
                : string.Empty;
            var confirm = XtraMessageBox.Show(
                $"\"{item.OrderNo}\" ({item.CustomerName}) kaydını 'Teslim Edildi' olarak işaretlemek istediğinize emin misiniz?{depInfo}\n\nTeslim edilen kayıtlar düzenlemeye karşı kilitlenir.",
                "Teslim Onayı",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            return confirm == DialogResult.Yes;
        }

        if (targetStatus < item.Status)
        {
            var confirm = XtraMessageBox.Show(
                $"\"{item.OrderNo}\" kaydını \"{StatusToTurkish(item.Status)}\" aşamasından \"{StatusToTurkish(targetStatus)}\" aşamasına geri almak istediğinize emin misiniz?",
                "Geri Adım Onayı",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            return confirm == DialogResult.Yes;
        }

        return true;
    }

    private async Task ApplyStatusTransitionAsync(KuyumcuDbContext db, CustodialOrder item, CustodialStatus newStatus)
    {
        var prevStatus = item.Status;
        try
        {
            item.Status = newStatus;
            await db.SaveChangesAsync();
            await _session.LogAuditAsync(_dbFactory, "CustodialStatusChanged",
                $"Aşama değişti: {item.OrderNo} · {item.CustomerName} | {StatusToTurkish(prevStatus)} -> {StatusToTurkish(newStatus)}");
            await RefreshDataAsync();
        }
        catch (DbUpdateException ex)
        {
            XtraMessageBox.Show($"Aşama güncellenirken veritabanı hatası oluştu:\n{ex.InnerException?.Message ?? ex.Message}",
                "Kayıt Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task DeleteSelectedOrderAsync()
    {
        if (_view.GetFocusedRow() is not CustodialOrder order) return;

        await using var db = await _dbFactory.CreateDbContextAsync();
        var item = await db.CustodialOrders.FindAsync(order.Id);
        if (item is null)
        {
            XtraMessageBox.Show("Seçili emanet / tamir kaydı veritabanında bulunamadı.", "Kayıt İptali",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await RefreshDataAsync();
            return;
        }

        if (IsCancelled(item))
        {
            XtraMessageBox.Show($"\"{item.OrderNo}\" kaydı zaten iptal edilmiş.",
                "Zaten İptal Edildi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (item.Status == CustodialStatus.TeslimEdildi)
        {
            XtraMessageBox.Show(
                $"\"{item.OrderNo}\" kaydı 'Teslim Edildi' durumunda olduğu için mali kayıt güvenliği gereği iptal edilemez.",
                "İptal Engellendi",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        var hasDeposit = item.DepositTl > 0m || item.DepositHas > 0m;
        var approvalReason = hasDeposit
            ? $"Kaporalı emanet/tamir kaydını iptal etme: {item.OrderNo} ({item.DepositTl:N0} ₺ / {item.DepositHas:N3} gr Has)"
            : $"Emanet/tamir kaydını iptal etme: {item.OrderNo} ({item.CustomerName})";
        if (!_session.RequireManagerApproval(this, approvalReason))
            return;

        var reason = PromptCancelReason(item, hasDeposit);
        if (reason is null) return;

        var depositWarning = hasDeposit
            ? $"\n\nDİKKAT: Bu kayıtta {item.DepositTl:N0} ₺ / {item.DepositHas:N3} gr Has kapora bulunuyor! Kapora iadesini manuel olarak kontrol edin."
            : string.Empty;

        var confirm = XtraMessageBox.Show(
            $"\"{item.OrderNo}\" ({item.CustomerName}) kaydı kalıcı olarak silinmeyecek, iptal damgası eklenerek kapatılacaktır.\nNeden: {reason}{depositWarning}\n\nOnaylıyor musunuz?",
            "Emanet / Tamir İptal Onayı",
            MessageBoxButtons.YesNo,
            hasDeposit ? MessageBoxIcon.Warning : MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        try
        {
            var stamp = $"[İPTAL: {DateTime.Now:yyyy-MM-dd HH:mm} | {_session.ActorName} | {reason}]";
            item.Description = string.IsNullOrWhiteSpace(item.Description)
                ? stamp
                : $"{item.Description.Trim()} {stamp}";
            await db.SaveChangesAsync();
            await _session.LogAuditAsync(_dbFactory, "CustodialOrderCancelled",
                $"İptal edilen emanet/tamir: {item.OrderNo} · {item.CustomerName} | Önceki Durum: {StatusToTurkish(item.Status)} | Kapora: {item.DepositTl:N0} ₺ / {item.DepositHas:N3} gr Has | Neden: {reason}");
            await RefreshDataAsync();
        }
        catch (DbUpdateException ex)
        {
            XtraMessageBox.Show($"Kayıt iptal edilirken veritabanı hatası oluştu:\n{ex.InnerException?.Message ?? ex.Message}",
                "İptal Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private string? PromptCancelReason(CustodialOrder item, bool hasDeposit)
    {
        using var dlg = new XtraForm
        {
            Text = $"İptal Nedeni: {item.OrderNo}",
            Size = new Size(440, 235),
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
            Text = hasDeposit
                ? $"{item.CustomerName} · Kapora: {item.DepositTl:N0} ₺ / {item.DepositHas:N3} gr Has\nİptal nedenini girin:"
                : $"{item.CustomerName} · {item.OrderKind}\nİptal nedenini girin:",
            Dock = DockStyle.Top,
            Height = 44,
            AutoSizeMode = LabelAutoSizeMode.None,
            UseMnemonic = false
        };
        infoLbl.Appearance.ForeColor = hasDeposit ? AtelierTheme.Warning : AtelierTheme.InkPrimary;
        infoLbl.Appearance.Font = AtelierTheme.FontGridBold;
        infoLbl.Appearance.Options.UseFont = true;
        infoLbl.Appearance.Options.UseForeColor = true;

        var tbReason = new TextEdit { Dock = DockStyle.Top, Height = 34 };
        AtelierTheme.StyleTextEdit(tbReason);
        tbReason.Properties.NullValuePrompt = "Örn: Müşteri vazgeçti, kapora iade edildi...";
        tbReason.Properties.NullValuePromptShowForEmptyValue = true;

        var body = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 6), BorderStyle = BorderStyles.NoBorder };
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
                XtraMessageBox.Show("İptal nedeni boş bırakılamaz.", "Eksik Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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

    private async Task EditSelectedOrderAsync()
    {
        if (_view.GetFocusedRow() is not CustodialOrder order) return;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.CustodialOrders.FindAsync(order.Id);
        if (existing is null) return;
        if (IsCancelled(existing))
        {
            XtraMessageBox.Show(
                $"\"{existing.OrderNo}\" kaydı iptal edildiği için düzenlemeye karşı kilitlidir.",
                "Düzenleme Kilitli",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }
        if (existing.Status == CustodialStatus.TeslimEdildi)
        {
            XtraMessageBox.Show(
                $"\"{existing.OrderNo}\" kaydı 'Teslim Edildi' durumunda olduğu için düzenlemeye karşı kilitlidir.",
                "Düzenleme Kilitli",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }
        await OpenOrderDialogAsync(existing);
    }

    private async Task OpenOrderDialogAsync(CustodialOrder? existing = null)
    {
        bool isEdit = existing is not null;
        if (isEdit && IsCancelled(existing!))
        {
            XtraMessageBox.Show(
                $"\"{existing!.OrderNo}\" kaydı iptal edildiği için düzenlemeye karşı kilitlidir.",
                "Düzenleme Kilitli",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }
        if (isEdit && existing!.Status == CustodialStatus.TeslimEdildi)
        {
            XtraMessageBox.Show(
                $"\"{existing.OrderNo}\" kaydı 'Teslim Edildi' durumunda olduğu için düzenlemeye karşı kilitlidir.",
                "Düzenleme Kilitli",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        using var dlg = new XtraForm
        {
            Text = isEdit ? $"Emanet / Tamir Düzenle: {existing!.OrderNo}" : "Yeni Emanet / Tamir Kaydı",
            Size = new Size(480, 625),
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
            RowCount = 9,
            Padding = new Padding(18),
            BackColor = AtelierTheme.SurfaceWhite
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35f));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65f));
        for (int i = 0; i < 8; i++) tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 102));

        var tbCust = new TextEdit { Text = existing?.CustomerName ?? string.Empty, Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(tbCust);
        var tbPhone = new TextEdit { Text = existing?.Phone ?? string.Empty, Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(tbPhone);

        var cbKind = new ComboBoxEdit { Dock = DockStyle.Fill };
        AtelierTheme.StyleComboBox(cbKind);
        cbKind.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        cbKind.Properties.Items.AddRange(new[] { "Tamir / Ölçü", "Emanet", "Sipariş" });
        if (existing is not null && cbKind.Properties.Items.Contains(existing.OrderKind))
            cbKind.SelectedItem = existing.OrderKind;
        else
            cbKind.SelectedIndex = 0;

        var cbKarat = new ComboBoxEdit { Dock = DockStyle.Fill };
        AtelierTheme.StyleComboBox(cbKarat);
        cbKarat.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        foreach (var k in Enum.GetValues<PurityKarat>())
            cbKarat.Properties.Items.Add(new KaratOption(k));
        var initKarat = existing?.Karat ?? PurityKarat.Ayar22;
        cbKarat.SelectedItem = cbKarat.Properties.Items.Cast<KaratOption>().FirstOrDefault(x => x.Value == initKarat);

        var spGram = StyleSpin(existing?.Gram ?? 1m, 0m, 10000m, 0.5m, "N2");
        var spDep = StyleSpin(existing?.DepositTl ?? 0m, 0m, 10000000m, 250m, "N0");
        var spDepHas = StyleSpin(existing?.DepositHas ?? 0m, 0m, 10000m, 0.1m, "N3");
        var dtDue = new DateEdit { Dock = DockStyle.Fill, DateTime = existing?.DueDate ?? DateTime.Today.AddDays(2) };
        AtelierTheme.StyleTextEdit(dtDue);
        dtDue.Properties.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
        dtDue.Properties.DisplayFormat.FormatString = "dd.MM.yyyy";
        dtDue.Properties.EditFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
        dtDue.Properties.EditFormat.FormatString = "dd.MM.yyyy";
        var tbDesc = new MemoEdit { Text = existing?.Description ?? string.Empty, Dock = DockStyle.Fill, Height = 92 };
        AtelierTheme.StyleTextEdit(tbDesc);
        tbDesc.Properties.WordWrap = true;
        tbDesc.Properties.ScrollBars = ScrollBars.Vertical;
        tbDesc.Properties.NullValuePrompt = "Ölçü, cila, taş detayı, özel notlar...";
        tbDesc.Properties.NullValuePromptShowForEmptyValue = true;

        AddDlgRow(tbl, 0, "Müşteri Adı", tbCust);
        AddDlgRow(tbl, 1, "Telefon", tbPhone);
        AddDlgRow(tbl, 2, "Tür", cbKind);
        AddDlgRow(tbl, 3, "Ayar", cbKarat);
        AddDlgRow(tbl, 4, "Gram (gr)", spGram);
        AddDlgRow(tbl, 5, "Kapora (₺)", spDep);
        AddDlgRow(tbl, 6, "Kapora Has (gr)", spDepHas);
        AddDlgRow(tbl, 7, "Teslim Tarihi", dtDue);
        AddDlgRow(tbl, 8, "Açıklama", tbDesc);

        var btnBar = new PanelControl { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(18, 6, 18, 12), BorderStyle = BorderStyles.NoBorder };
        btnBar.LookAndFeel.UseDefaultLookAndFeel = false;
        btnBar.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        btnBar.BackColor = AtelierTheme.SurfaceWhite;
        btnBar.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        btnBar.Appearance.Options.UseBackColor = true;

        var btn = new SimpleButton { Text = isEdit ? "Değişiklikleri Kaydet" : "Kaydet", Dock = DockStyle.Fill };
        AtelierTheme.StyleGoldButton(btn);
        btn.Click += (_, _) =>
        {
            spGram.DoValidate();
            if (string.IsNullOrWhiteSpace(tbCust.Text))
            {
                XtraMessageBox.Show("Müşteri adı boş bırakılamaz.", "Eksik Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                tbCust.Focus();
                return;
            }
            if (spGram.Value <= 0m)
            {
                XtraMessageBox.Show("Gram değeri 0'dan büyük olmalıdır.", "Geçersiz Gram", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                spGram.Focus();
                return;
            }
            if (dtDue.EditValue is not DateTime dueVal || dueVal == DateTime.MinValue || dueVal.Year < 2000)
            {
                XtraMessageBox.Show("Lütfen geçerli bir teslim tarihi giriniz.", "Geçersiz Tarih", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                dtDue.Focus();
                return;
            }
            if (!isEdit && dueVal.Date < DateTime.Today)
            {
                var pastConfirm = XtraMessageBox.Show(
                    $"Seçilen teslim tarihi ({dueVal:dd.MM.yyyy}) bugünden önce.\nYine de kaydetmek istiyor musunuz?",
                    "Geçmiş Teslim Tarihi",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (pastConfirm != DialogResult.Yes)
                {
                    dtDue.Focus();
                    return;
                }
            }
            if (string.IsNullOrWhiteSpace(tbPhone.Text))
            {
                var phoneConfirm = XtraMessageBox.Show(
                    "Telefon numarası boş bırakıldı. Müşteriye ulaşabilmek için telefon girilmesi önerilir.\nTelefonsuz devam etmek istiyor musunuz?",
                    "Telefon Boş Uyarısı",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (phoneConfirm != DialogResult.Yes)
                {
                    tbPhone.Focus();
                    return;
                }
            }
            var descText = tbDesc.Text ?? string.Empty;
            var trCompare = System.Globalization.CultureInfo.GetCultureInfo("tr-TR").CompareInfo;
            if (trCompare.IndexOf(descText, "[İPTAL:", System.Globalization.CompareOptions.IgnoreCase) >= 0 ||
                descText.Contains("[IPTAL:", StringComparison.OrdinalIgnoreCase))
            {
                XtraMessageBox.Show(
                    "Açıklama alanında '[İPTAL:' ifadesi kullanılamaz. Kayıt iptali yalnızca 'İptal Et' butonu ve yönetici onayı ile yapılabilir.",
                    "Geçersiz Açıklama",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                tbDesc.Focus();
                return;
            }
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        };
        btnBar.Controls.Add(btn);

        dlg.Controls.Add(tbl);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            var due = dtDue.DateTime == DateTime.MinValue ? DateTime.Today.AddDays(2) : dtDue.DateTime.Date;
            var karat = cbKarat.SelectedItem is KaratOption ko ? ko.Value : PurityKarat.Ayar22;
            string auditAction;
            string auditDetails;
            if (isEdit)
            {
                var target = await db.CustodialOrders.FindAsync(existing!.Id);
                if (target is null) return;
                if (IsCancelled(target))
                {
                    XtraMessageBox.Show(
                        $"\"{target.OrderNo}\" kaydı iptal edildiği için düzenleme iptal edildi.",
                        "Düzenleme Kilitli",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    await RefreshDataAsync();
                    return;
                }
                if (target.Status == CustodialStatus.TeslimEdildi)
                {
                    XtraMessageBox.Show(
                        $"\"{target.OrderNo}\" kaydı 'Teslim Edildi' durumuna geçtiği için düzenleme iptal edildi.",
                        "Düzenleme Kilitli",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    await RefreshDataAsync();
                    return;
                }
                target.CustomerName = tbCust.Text.Trim();
                target.Phone = tbPhone.Text.Trim();
                target.OrderKind = cbKind.SelectedItem?.ToString() ?? "Emanet";
                target.Karat = karat;
                target.Gram = spGram.Value;
                target.DepositTl = spDep.Value;
                target.DepositHas = spDepHas.Value;
                target.DueDate = due;
                target.Description = tbDesc.Text.Trim();
                auditAction = "CustodialOrderUpdated";
                auditDetails = $"Emanet/tamir düzenlendi: {target.OrderNo} · {target.CustomerName} | Ayar: {target.Karat.ToTurkishLabel()} | Gram: {target.Gram:N2} | Kapora: {target.DepositTl:N0} ₺ / {target.DepositHas:N3} gr Has";
            }
            else
            {
                var orderNo = await GenerateUniqueOrderNoAsync(db);
                var created = new CustodialOrder
                {
                    OrderNo = orderNo,
                    CustomerName = tbCust.Text.Trim(),
                    Phone = tbPhone.Text.Trim(),
                    OrderKind = cbKind.SelectedItem?.ToString() ?? "Emanet",
                    Karat = karat,
                    Gram = spGram.Value,
                    DepositTl = spDep.Value,
                    DepositHas = spDepHas.Value,
                    Description = tbDesc.Text.Trim(),
                    DueDate = due,
                    Status = CustodialStatus.TeslimAlindi
                };
                db.CustodialOrders.Add(created);
                auditAction = "CustodialOrderCreated";
                auditDetails = $"Yeni emanet/tamir: {created.OrderNo} · {created.CustomerName} | Ayar: {created.Karat.ToTurkishLabel()} | Gram: {created.Gram:N2} | Kapora: {created.DepositTl:N0} ₺ / {created.DepositHas:N3} gr Has";
            }
            try
            {
                await db.SaveChangesAsync();
                await _session.LogAuditAsync(_dbFactory, auditAction, auditDetails);
                await RefreshDataAsync();
            }
            catch (DbUpdateException ex)
            {
                XtraMessageBox.Show($"Emanet / tamir kaydı kaydedilirken veritabanı hatası oluştu:\n{ex.InnerException?.Message ?? ex.Message}",
                    "Kayıt Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private static async Task<string> GenerateUniqueOrderNoAsync(KuyumcuDbContext db)
    {
        var prefix = $"EMN-{DateTime.Now:yyyyMMdd}";
        for (int attempt = 0; attempt < 12; attempt++)
        {
            var candidate = $"{prefix}-{Random.Shared.Next(1000, 9999)}";
            if (!await db.CustodialOrders.AsNoTracking().AnyAsync(o => o.OrderNo == candidate))
                return candidate;
        }
        return $"{prefix}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    }

    private sealed record KaratOption(PurityKarat Value) { public override string ToString() => Value.ToTurkishLabel(); }
    private sealed record StatusOption(CustodialStatus Value) { public override string ToString() => StatusToTurkish(Value); }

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

    private static void AddDlgRow(TableLayoutPanel tbl, int row, string label, Control c)
    {
        var l = new LabelControl { Text = label, Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Margin = new Padding(0, 0, 8, 0), UseMnemonic = false };
        l.Appearance.ForeColor = AtelierTheme.InkSecondary;
        l.Appearance.Font = AtelierTheme.FontGridBold;
        l.Appearance.TextOptions.VAlignment = c is MemoEdit ? DevExpress.Utils.VertAlignment.Top : DevExpress.Utils.VertAlignment.Center;
        l.Appearance.Options.UseForeColor = true;
        l.Appearance.Options.UseFont = true;
        if (c is MemoEdit)
        {
            l.Padding = new Padding(0, 8, 0, 0);
            c.Dock = DockStyle.Fill;
        }
        else
        {
            c.Dock = DockStyle.None;
            c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        }
        tbl.Controls.Add(l, 0, row);
        tbl.Controls.Add(c, 1, row);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _searchDebounceTimer.Stop();
            _searchDebounceTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
