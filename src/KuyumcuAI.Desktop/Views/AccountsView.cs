using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Views.Grid;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Core.Infrastructure.Reporting;
using KuyumcuAI.Desktop.Security;
using KuyumcuAI.Desktop.Theme;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumcuAI.Desktop.Views;

public class AccountsView : XtraUserControl, IAtelierView
{
    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;
    private readonly LiveRateService _rateService;
    private readonly SessionContext _session;
    private readonly GridControl _accGrid;
    private readonly GridView _accView;
    private readonly GridControl _movGrid;
    private readonly GridView _movView;
    private readonly DateEdit _movDateFrom;
    private readonly DateEdit _movDateTo;
    private readonly PanelControl _openingDiffBanner;
    private readonly LabelControl _openingDiffLbl;
    private readonly SimpleButton _reverseMovBtn;

    public AccountsView(IServiceProvider sp)
    {
        _dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
        _rateService = sp.GetRequiredService<LiveRateService>();
        _session = sp.GetRequiredService<SessionContext>();
        BackColor = AtelierTheme.Canvas;

        AtelierTheme.CreatePageHeader("Müşteri, Toptancı ve Atölye Carileri",
            "Has Altın (gr), TL ve USD bakiyelerini ayrı ayrı takip edin (+ Alacağımız / - Borcumuz)", out var topBar);

        var btns = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 626,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = AtelierTheme.Canvas,
            Padding = new Padding(0, 8, 0, 0)
        };

        var addAccBtn = new SimpleButton { Text = "+ Yeni Cari", Width = 114, Height = 38 };
        AtelierTheme.StyleGoldButton(addAccBtn);
        addAccBtn.Click += async (_, _) => await OpenAccountDialogAsync();

        var editAccBtn = new SimpleButton { Text = "Düzenle", Width = 86, Height = 38 };
        AtelierTheme.StyleGhostButton(editAccBtn);
        editAccBtn.Click += async (_, _) => await EditSelectedAccountAsync();

        var delAccBtn = new SimpleButton { Text = "Sil", Width = 66, Height = 38 };
        AtelierTheme.StyleDangerButton(delAccBtn);
        delAccBtn.Click += async (_, _) => await DeleteSelectedAccountAsync();

        var movBtn = new SimpleButton { Text = "Has / Ödeme İşle", Width = 148, Height = 38 };
        AtelierTheme.StyleGhostButton(movBtn);
        movBtn.Click += async (_, _) => await OpenMovementDialogAsync();

        var stmtPdfBtn = new SimpleButton { Text = "Cari Ekstre PDF", Width = 136, Height = 38 };
        AtelierTheme.StyleGhostButton(stmtPdfBtn);
        stmtPdfBtn.Click += async (_, _) => await ExportSelectedAccountStatementPdfAsync();

        btns.Controls.Add(addAccBtn);
        btns.Controls.Add(editAccBtn);
        btns.Controls.Add(delAccBtn);
        btns.Controls.Add(movBtn);
        btns.Controls.Add(stmtPdfBtn);
        topBar.Controls.Add(btns);

        var split = new SplitContainerControl
        {
            Dock = DockStyle.Fill,
            Horizontal = false,
            SplitterPosition = 360
        };
        AtelierTheme.StyleSplitContainer(split);
        split.Panel1.Padding = new Padding(0, 0, 0, 6);
        split.Panel2.Padding = new Padding(0, 6, 0, 0);

        var topCard = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(12) };
        AtelierTheme.StyleCard(topCard);
        _accGrid = new GridControl { Dock = DockStyle.Fill };
        _accView = new GridView(_accGrid);
        _accGrid.MainView = _accView;
        AtelierTheme.StyleGridView(_accView);
        _accView.Columns.AddVisible("Name", "Cari Adı").Width = 230;
        _accView.Columns.AddVisible("Type", "Tip").Width = 100;
        _accView.Columns.AddVisible("Phone", "Telefon").Width = 130;
        AddNumCol(_accView, "HasBalance", "Has Bakiye (gr)", "+#,##0.0000;-#,##0.0000;0.0000", 140);
        AddNumCol(_accView, "TlBalance", "TL Bakiye (₺)", "+#,##0.00;-#,##0.00;0.00", 140);
        AddNumCol(_accView, "UsdBalance", "USD Bakiye ($)", "+#,##0.00;-#,##0.00;0.00", 130);
        _accView.Columns.AddVisible("Notes", "Not");
        _accView.FocusedRowChanged += (_, _) => BindSelectedMovements();
        _accView.RowCellStyle += OnAccountRowCellStyle;
        _accView.DoubleClick += (_, _) => ShowSelectedAccountDetail();
        topCard.Controls.Add(_accGrid);

        var botCard = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(12) };
        AtelierTheme.StyleCard(botCard);

        var movToolbar = new PanelControl { Dock = DockStyle.Top, Height = 36, BorderStyle = BorderStyles.NoBorder };
        movToolbar.LookAndFeel.UseDefaultLookAndFeel = false;
        movToolbar.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        movToolbar.BackColor = AtelierTheme.SurfaceWhite;
        movToolbar.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        movToolbar.Appearance.Options.UseBackColor = true;

        var movTitle = AtelierTheme.CreateSectionTitle("Seçili Cari Hareket Geçmişi");
        movTitle.Dock = DockStyle.Fill;

        var movRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 530,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            BackColor = AtelierTheme.SurfaceWhite,
            Padding = new Padding(0, 2, 0, 2)
        };

        _reverseMovBtn = new SimpleButton { Text = "Ters Kayıt (İptal)", Width = 140, Height = 30, Enabled = false };
        AtelierTheme.StyleDangerButton(_reverseMovBtn);
        _reverseMovBtn.Click += async (_, _) => await ReverseSelectedMovementAsync();

        var clearMovFilterBtn = new SimpleButton { Text = "Temizle", Width = 72, Height = 30 };
        AtelierTheme.StyleGhostButton(clearMovFilterBtn);
        clearMovFilterBtn.Click += (_, _) =>
        {
            _movDateFrom.EditValue = null;
            _movDateTo.EditValue = null;
            BindSelectedMovements();
        };

        _movDateTo = new DateEdit { Width = 112, Height = 28, Margin = new Padding(4, 2, 4, 2) };
        AtelierTheme.StyleTextEdit(_movDateTo);
        _movDateTo.Properties.NullText = "Bitiş";
        _movDateTo.Properties.AllowNullInput = DevExpress.Utils.DefaultBoolean.True;
        _movDateTo.Properties.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
        _movDateTo.Properties.DisplayFormat.FormatString = "dd.MM.yyyy";
        _movDateTo.EditValue = null;
        _movDateTo.EditValueChanged += (_, _) => BindSelectedMovements();

        _movDateFrom = new DateEdit { Width = 112, Height = 28, Margin = new Padding(4, 2, 4, 2) };
        AtelierTheme.StyleTextEdit(_movDateFrom);
        _movDateFrom.Properties.NullText = "Başlangıç";
        _movDateFrom.Properties.AllowNullInput = DevExpress.Utils.DefaultBoolean.True;
        _movDateFrom.Properties.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
        _movDateFrom.Properties.DisplayFormat.FormatString = "dd.MM.yyyy";
        _movDateFrom.EditValue = null;
        _movDateFrom.EditValueChanged += (_, _) => BindSelectedMovements();

        movRight.Controls.Add(_reverseMovBtn);
        movRight.Controls.Add(clearMovFilterBtn);
        movRight.Controls.Add(_movDateTo);
        movRight.Controls.Add(_movDateFrom);

        movToolbar.Controls.Add(movTitle);
        movToolbar.Controls.Add(movRight);

        _openingDiffBanner = new PanelControl { Dock = DockStyle.Top, Height = 30, Padding = new Padding(10, 3, 10, 3), Visible = false };
        AtelierTheme.StyleCard(_openingDiffBanner, AtelierTheme.WarningBg, AtelierTheme.Warning);
        _openingDiffLbl = new LabelControl
        {
            Text = string.Empty,
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _openingDiffLbl.Appearance.ForeColor = AtelierTheme.Warning;
        _openingDiffLbl.Appearance.Font = AtelierTheme.FontGridBold;
        _openingDiffLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        _openingDiffLbl.Appearance.Options.UseForeColor = true;
        _openingDiffLbl.Appearance.Options.UseFont = true;
        _openingDiffBanner.Controls.Add(_openingDiffLbl);

        _movGrid = new GridControl { Dock = DockStyle.Fill };
        _movView = new GridView(_movGrid);
        _movGrid.MainView = _movView;
        AtelierTheme.StyleGridView(_movView);
        _movView.Columns.AddVisible("Date", "Tarih").DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
        _movView.Columns["Date"].DisplayFormat.FormatString = "dd.MM.yyyy HH:mm";
        _movView.Columns["Date"].Width = 130;
        _movView.Columns.AddVisible("Description", "Açıklama").Width = 280;
        AddNumCol(_movView, "HasDelta", "Has Değişim (gr)", "+#,##0.0000;-#,##0.0000;0.0000", 130);
        AddNumCol(_movView, "TlDelta", "TL Değişim (₺)", "+#,##0.00;-#,##0.00;0.00", 125);
        AddNumCol(_movView, "UsdDelta", "USD Değişim ($)", "+#,##0.00;-#,##0.00;0.00", 115);
        AddNumCol(_movView, "RunningHas", "Yürüyen Has (gr)", "+#,##0.0000;-#,##0.0000;0.0000", 135);
        AddNumCol(_movView, "RunningTl", "Yürüyen TL (₺)", "+#,##0.00;-#,##0.00;0.00", 130);
        AddNumCol(_movView, "RunningUsd", "Yürüyen USD ($)", "+#,##0.00;-#,##0.00;0.00", 120);
        _movView.FocusedRowChanged += (_, _) => UpdateReverseButtonState();
        _movView.RowCellStyle += OnMovementRowCellStyle;
        _movView.DoubleClick += (_, _) => ShowSelectedMovementDetail();
        botCard.Controls.Add(_movGrid);
        botCard.Controls.Add(_openingDiffBanner);
        botCard.Controls.Add(movToolbar);

        split.Panel1.Controls.Add(topCard);
        split.Panel2.Controls.Add(botCard);

        var spacer = new PanelControl { Dock = DockStyle.Top, Height = 10, BorderStyle = BorderStyles.NoBorder };
        spacer.Appearance.BackColor = AtelierTheme.Canvas;
        spacer.Appearance.Options.UseBackColor = true;

        Controls.Add(split);
        Controls.Add(spacer);
        Controls.Add(topBar);

        Load += async (_, _) => await RefreshDataAsync();
    }

    private void OnAccountRowCellStyle(object? sender, RowCellStyleEventArgs e)
    {
        if (_accView.GetRow(e.RowHandle) is not Account acc) return;
        decimal? val = e.Column.FieldName switch
        {
            "HasBalance" => acc.HasBalance,
            "TlBalance" => acc.TlBalance,
            "UsdBalance" => acc.UsdBalance,
            _ => null
        };
        if (!val.HasValue) return;
        ApplyBalanceCellColors(e, val.Value);
    }

    private void OnMovementRowCellStyle(object? sender, RowCellStyleEventArgs e)
    {
        if (_movView.GetRow(e.RowHandle) is not MovementRow mov) return;
        decimal? val = e.Column.FieldName switch
        {
            "HasDelta" => mov.HasDelta,
            "TlDelta" => mov.TlDelta,
            "UsdDelta" => mov.UsdDelta,
            "RunningHas" => mov.RunningHas,
            "RunningTl" => mov.RunningTl,
            "RunningUsd" => mov.RunningUsd,
            _ => null
        };
        if (!val.HasValue) return;
        ApplyBalanceCellColors(e, val.Value);
    }

    private static void ApplyBalanceCellColors(RowCellStyleEventArgs e, decimal value)
    {
        if (value < 0m)
        {
            e.Appearance.ForeColor = AtelierTheme.Danger;
            e.Appearance.BackColor = AtelierTheme.DangerBg;
            e.Appearance.Font = AtelierTheme.FontGridBold;
        }
        else if (value > 0m)
        {
            e.Appearance.ForeColor = AtelierTheme.Success;
            e.Appearance.BackColor = AtelierTheme.SuccessBg;
            e.Appearance.Font = AtelierTheme.FontGridBold;
        }
        else
        {
            e.Appearance.ForeColor = AtelierTheme.InkSecondary;
        }
    }

    private static void AddNumCol(GridView view, string field, string caption, string fmt, int width)
    {
        var c = view.Columns.AddVisible(field, caption);
        c.Width = width;
        c.DisplayFormat.FormatType = DevExpress.Utils.FormatType.Numeric;
        c.DisplayFormat.FormatString = fmt;
    }

    public async Task RefreshDataAsync()
    {
        var selectedAccId = (_accView.GetFocusedRow() as Account)?.Id;
        await using var db = await _dbFactory.CreateDbContextAsync();
        _accGrid.DataSource = await db.Accounts.AsNoTracking().Include(a => a.Movements).OrderBy(a => a.Type).ThenBy(a => a.Name).ToListAsync();
        if (selectedAccId.HasValue)
        {
            for (int h = 0; h < _accView.DataRowCount; h++)
            {
                if (_accView.GetRow(h) is Account a && a.Id == selectedAccId.Value)
                {
                    _accView.FocusedRowHandle = h;
                    break;
                }
            }
        }
        BindSelectedMovements();
    }

    private void UpdateReverseButtonState()
    {
        if (_reverseMovBtn is null || _reverseMovBtn.IsDisposed) return;
        _reverseMovBtn.Enabled = _accView.GetFocusedRow() is Account &&
                                 _movView.GetFocusedRow() is MovementRow mov &&
                                 !mov.Description.StartsWith("Ters Kayıt:", StringComparison.OrdinalIgnoreCase);
    }

    private void BindSelectedMovements()
    {
        if (_accView.GetFocusedRow() is Account acc)
        {
            var chrono = acc.Movements.OrderBy(m => m.Date).ThenBy(m => m.Id).ToList();
            var openingHas = acc.HasBalance - chrono.Sum(m => m.HasDelta);
            var openingTl = acc.TlBalance - chrono.Sum(m => m.TlDelta);
            var openingUsd = acc.UsdBalance - chrono.Sum(m => m.UsdDelta);

            var hasOpeningDiff = openingHas != 0m || openingTl != 0m || openingUsd != 0m;
            _openingDiffBanner.Visible = hasOpeningDiff;
            if (hasOpeningDiff)
            {
                _openingDiffLbl.Text =
                    $"Açılış / devir bakiye farkı tespit edildi — Has: {openingHas:+0.0000;-0.0000;0.0000} gr | TL: {openingTl:+0.00;-0.00;0.00} ₺ | USD: {openingUsd:+0.00;-0.00;0.00} $";
            }

            var runningHas = openingHas;
            var runningTl = openingTl;
            var runningUsd = openingUsd;

            var rows = new List<MovementRow>(chrono.Count);
            foreach (var m in chrono)
            {
                runningHas += m.HasDelta;
                runningTl += m.TlDelta;
                runningUsd += m.UsdDelta;
                rows.Add(new MovementRow(m.Id, m.Date, m.Description, m.HasDelta, m.TlDelta, m.UsdDelta, runningHas, runningTl, runningUsd));
            }

            var fromDate = _movDateFrom.EditValue is DateTime df && df != DateTime.MinValue ? df.Date : (DateTime?)null;
            var toDate = _movDateTo.EditValue is DateTime dt && dt != DateTime.MinValue ? dt.Date : (DateTime?)null;
            IEnumerable<MovementRow> filtered = rows;
            if (fromDate.HasValue)
                filtered = filtered.Where(r => r.Date >= fromDate.Value);
            if (toDate.HasValue)
                filtered = filtered.Where(r => r.Date < toDate.Value.AddDays(1));

            _movGrid.DataSource = filtered.OrderByDescending(r => r.Date).ThenByDescending(r => r.Id).ToList();
        }
        else
        {
            _openingDiffBanner.Visible = false;
            _movGrid.DataSource = Array.Empty<MovementRow>();
        }
        UpdateReverseButtonState();
    }

    private async Task ReverseSelectedMovementAsync()
    {
        if (_accView.GetFocusedRow() is not Account selectedAcc || _movView.GetFocusedRow() is not MovementRow mov)
            return;

        if (mov.Description.StartsWith("Ters Kayıt:", StringComparison.OrdinalIgnoreCase))
        {
            XtraMessageBox.Show("Bir ters kayıt hareketi yeniden ters kaydedilemez.", "Ters Kayıt",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var refToken = $"[REF:#{mov.Id}]";
        await using var checkDb = await _dbFactory.CreateDbContextAsync();
        var origCheck = await checkDb.AccountMovements.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == mov.Id && m.AccountId == selectedAcc.Id);
        if (origCheck is null)
        {
            XtraMessageBox.Show("Seçili cari hareket veritabanında bulunamadı.", "Ters Kayıt",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await RefreshDataAsync();
            return;
        }

        var alreadyReversed = await checkDb.AccountMovements.AsNoTracking()
            .AnyAsync(m => m.AccountId == selectedAcc.Id && m.Description.Contains(refToken));
        if (alreadyReversed)
        {
            XtraMessageBox.Show($"#{mov.Id} numaralı hareket için daha önce ters kayıt oluşturulmuş.",
                "Zaten İptal Edilmiş", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var reason = PromptMandatoryReason($"Ters Kayıt Gerekçesi (#{mov.Id})",
            $"{selectedAcc.Name}\n{mov.Description}\nHas: {mov.HasDelta:+0.0000;-0.0000;0.0000} gr | TL: {mov.TlDelta:+0.00;-0.00;0.00} ₺ | USD: {mov.UsdDelta:+0.00;-0.00;0.00} $");
        if (reason is null) return;

        if (!_session.RequireManagerApproval(this, $"Cari hareket ters kaydı (#{mov.Id}): {selectedAcc.Name} | {reason}"))
            return;

        var confirm = XtraMessageBox.Show(
            $"\"{selectedAcc.Name}\" carisindeki #{mov.Id} numaralı hareket için ters kayıt açılacaktır:\n" +
            $"Has: {-origCheck.HasDelta:+0.0000;-0.0000;0.0000} gr\n" +
            $"TL: {-origCheck.TlDelta:+0.00;-0.00;0.00} ₺\n" +
            $"USD: {-origCheck.UsdDelta:+0.00;-0.00;0.00} $\n" +
            $"Gerekçe: {reason}\n\nOnaylıyor musunuz?",
            "Ters Kayıt (İptal) Onayı",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (confirm != DialogResult.Yes) return;

        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            await using var tx = await db.Database.BeginTransactionAsync();
            var acc = await db.Accounts.FindAsync(selectedAcc.Id);
            var orig = await db.AccountMovements.FindAsync(mov.Id);
            if (acc is null || orig is null)
            {
                await tx.RollbackAsync();
                XtraMessageBox.Show("Cari veya hareket kaydı bulunamadı.", "Ters Kayıt",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                await RefreshDataAsync();
                return;
            }
            if (await db.AccountMovements.AnyAsync(m => m.AccountId == acc.Id && m.Description.Contains(refToken)))
            {
                await tx.RollbackAsync();
                XtraMessageBox.Show($"#{mov.Id} numaralı hareket zaten ters kaydedilmiş.",
                    "Zaten İptal Edilmiş", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            acc.HasBalance -= orig.HasDelta;
            acc.TlBalance -= orig.TlDelta;
            acc.UsdBalance -= orig.UsdDelta;
            db.AccountMovements.Add(new AccountMovement
            {
                AccountId = acc.Id,
                Date = DateTime.Now,
                HasDelta = -orig.HasDelta,
                TlDelta = -orig.TlDelta,
                UsdDelta = -orig.UsdDelta,
                Description = $"Ters Kayıt: {orig.Description} {refToken} | Gerekçe: {reason} | İşleyen: {_session.ActorName}"
            });

            await db.SaveChangesAsync();
            await tx.CommitAsync();

            await _session.LogAuditAsync(_dbFactory, "AccountMovementReversed",
                $"Cari: {acc.Name} | Kaynak #{orig.Id} | Ters Has: {-orig.HasDelta:+0.0000;-0.0000;0.0000} gr | Ters TL: {-orig.TlDelta:+0.00;-0.00;0.00} ₺ | Ters USD: {-orig.UsdDelta:+0.00;-0.00;0.00} $ | Gerekçe: {reason}");
            await RefreshDataAsync();
        }
        catch (DbUpdateException ex)
        {
            XtraMessageBox.Show($"Ters kayıt oluşturulurken veritabanı hatası oluştu:\n{ex.InnerException?.Message ?? ex.Message}",
                "Ters Kayıt Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private string? PromptMandatoryReason(string title, string infoText)
    {
        using var dlg = CreateDarkDialog(title, 460, 260);
        var infoLbl = new LabelControl
        {
            Text = infoText + "\n\nİptal / ters kayıt gerekçesini giriniz:",
            Dock = DockStyle.Top,
            Height = 82,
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
        tbReason.Properties.NullValuePrompt = "Örn: Hatalı tutar girişi, mükerrer tahsilat...";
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
        var okBtn = new SimpleButton { Text = "Devam Et", Dock = DockStyle.Fill };
        AtelierTheme.StyleDangerButton(okBtn);
        okBtn.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(tbReason.Text))
            {
                XtraMessageBox.Show("Ters kayıt gerekçesi boş bırakılamaz.", "Eksik Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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

    private void ShowSelectedAccountDetail()
    {
        var pt = _accGrid.PointToClient(MousePosition);
        var hit = _accView.CalcHitInfo(pt);
        if (!hit.InRow && !hit.InRowCell) return;
        if (_accView.GetRow(hit.RowHandle) is not Account acc) return;

        var details = new (string Label, string Value)[]
        {
            ("Cari Adı", acc.Name),
            ("Tip", acc.Type.ToString()),
            ("Telefon", string.IsNullOrWhiteSpace(acc.Phone) ? "—" : acc.Phone),
            ("Has Bakiye", $"{acc.HasBalance:+#,##0.0000;-#,##0.0000;0.0000} gr"),
            ("TL Bakiye", $"{acc.TlBalance:+#,##0.00;-#,##0.00;0.00} ₺"),
            ("USD Bakiye", $"{acc.UsdBalance:+#,##0.00;-#,##0.00;0.00} $"),
            ("Hareket Sayısı", $"{acc.Movements.Count} kayıt"),
            ("Not", string.IsNullOrWhiteSpace(acc.Notes) ? "—" : acc.Notes)
        };

        AtelierTheme.ShowDetailDialog(
            this,
            "Cari Kartı Detayı",
            $"{acc.Name} ({acc.Type})",
            details,
            primaryActionText: "Cariyi Düzenle",
            onPrimaryAction: () => _ = EditSelectedAccountAsync());
    }

    private void ShowSelectedMovementDetail()
    {
        var pt = _movGrid.PointToClient(MousePosition);
        var hit = _movView.CalcHitInfo(pt);
        if (!hit.InRow && !hit.InRowCell) return;
        if (_movView.GetRow(hit.RowHandle) is not MovementRow mov) return;

        var details = new (string Label, string Value)[]
        {
            ("Tarih", mov.Date.ToString("dd.MM.yyyy HH:mm")),
            ("Açıklama", mov.Description),
            ("Has Değişim", $"{mov.HasDelta:+#,##0.0000;-#,##0.0000;0.0000} gr"),
            ("TL Değişim", $"{mov.TlDelta:+#,##0.00;-#,##0.00;0.00} ₺"),
            ("USD Değişim", $"{mov.UsdDelta:+#,##0.00;-#,##0.00;0.00} $"),
            ("Yürüyen Has", $"{mov.RunningHas:+#,##0.0000;-#,##0.0000;0.0000} gr"),
            ("Yürüyen TL", $"{mov.RunningTl:+#,##0.00;-#,##0.00;0.00} ₺"),
            ("Yürüyen USD", $"{mov.RunningUsd:+#,##0.00;-#,##0.00;0.00} $")
        };

        AtelierTheme.ShowDetailDialog(
            this,
            "Cari Hareket Detayı",
            mov.Date.ToString("dd.MM.yyyy HH:mm"),
            details);
    }

    private async Task EditSelectedAccountAsync()
    {
        if (_accView.GetFocusedRow() is not Account selected) return;
        await using var db = await _dbFactory.CreateDbContextAsync();
        var existing = await db.Accounts.FindAsync(selected.Id);
        if (existing is null) return;
        await OpenAccountDialogAsync(existing);
    }

    private async Task DeleteSelectedAccountAsync()
    {
        if (_accView.GetFocusedRow() is not Account selected) return;

        await using var db = await _dbFactory.CreateDbContextAsync();
        var acc = await db.Accounts.FindAsync(selected.Id);
        if (acc is null)
        {
            XtraMessageBox.Show("Seçili cari kaydı veritabanında bulunamadı.", "Cari Silme",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await RefreshDataAsync();
            return;
        }

        var movCount = await db.AccountMovements.CountAsync(m => m.AccountId == acc.Id);
        var txCount = await db.SaleTransactions.CountAsync(t => t.AccountId == acc.Id);

        if (movCount > 0 || txCount > 0 || acc.HasBalance != 0m || acc.TlBalance != 0m || acc.UsdBalance != 0m)
        {
            XtraMessageBox.Show(
                $"\"{acc.Name}\" carisinde {movCount} hareket, {txCount} satış fişi veya sıfır olmayan bakiye (Has: {acc.HasBalance:N4} gr, TL: {acc.TlBalance:N2} ₺, USD: {acc.UsdBalance:N2} $) bulunduğu için mali kayıt güvenliği gereği silinemez.",
                "Cari Silme Engellendi",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        var confirm = XtraMessageBox.Show(
            $"\"{acc.Name}\" carisini kalıcı olarak silmek istediğinize emin misiniz?",
            "Cari Silme Onayı",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes) return;

        try
        {
            db.Accounts.Remove(acc);
            await db.SaveChangesAsync();
            await _session.LogAuditAsync(_dbFactory, "AccountDeleted", $"Silinen cari: {acc.Name} ({acc.Type})");
            await RefreshDataAsync();
        }
        catch (DbUpdateException ex)
        {
            XtraMessageBox.Show($"Cari silinirken veritabanı hatası oluştu:\n{ex.InnerException?.Message ?? ex.Message}",
                "Silme Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task ExportSelectedAccountStatementPdfAsync()
    {
        if (_accView.GetFocusedRow() is not Account selected)
        {
            XtraMessageBox.Show("Ekstre almak için lütfen listeden bir cari seçin.",
                "Cari Ekstre PDF", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        await using var db = await _dbFactory.CreateDbContextAsync();
        var acc = await db.Accounts.AsNoTracking()
            .Include(a => a.Movements)
            .FirstOrDefaultAsync(a => a.Id == selected.Id);
        if (acc is null)
        {
            XtraMessageBox.Show("Seçili cari kaydı bulunamadı.", "Cari Ekstre PDF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var safeName = string.Concat(acc.Name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();
        if (string.IsNullOrWhiteSpace(safeName)) safeName = $"Cari_{acc.Id}";

        var hasDateFilter =
            (_movDateFrom.EditValue is DateTime df && df != DateTime.MinValue) ||
            (_movDateTo.EditValue is DateTime dt && dt != DateTime.MinValue);
        if (hasDateFilter)
        {
            XtraMessageBox.Show(
                "Tarih filtresi aktif ancak PDF ekstre tüm hesap hareketlerini ve mutabakatı içerir.",
                "Cari Ekstre PDF",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        using var sfd = new SaveFileDialog
        {
            Filter = "PDF Dosyası (*.pdf)|*.pdf",
            FileName = $"GursoyKuyumculuk_Ekstre_{safeName}_{DateTime.Now:yyyyMMdd_HHmm}.pdf"
        };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            using var report = new AccountStatementReport(acc, acc.Movements.OrderByDescending(m => m.Date).ThenByDescending(m => m.Id).ToList());
            report.CreateDocument();
            report.ExportToPdf(sfd.FileName);
            XtraMessageBox.Show($"Cari ekstre PDF dosyası kaydedildi:\n{sfd.FileName}",
                "Cari Ekstre PDF", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            XtraMessageBox.Show($"Cari ekstre PDF dışa aktarılırken hata oluştu:\n{ex.Message}",
                "Dışa Aktarım Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task OpenMovementDialogAsync()
    {
        if (_accView.GetFocusedRow() is not Account selected) return;
        var hasQuote = await _rateService.GetRateAsync("HAS");
        var sellRate = hasQuote?.SellPrice ?? 0m;
        var buyRate = hasQuote?.BuyPrice ?? 0m;
        using var dlg = CreateDarkDialog($"Cari Hareket: {selected.Name}", 540, 610);

        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 10,
            Padding = new Padding(18),
            BackColor = AtelierTheme.SurfaceWhite
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38f));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62f));
        for (int i = 0; i < 10; i++) tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

        var cbDirection = StyleCombo(new ComboBoxEdit { Dock = DockStyle.Fill });
        cbDirection.Properties.Items.AddRange(new object[]
        {
            "+ Alacak (Alacağımız artar)",
            "- Borç (Tahsilat / Borcumuz artar)"
        });
        cbDirection.SelectedIndex = 0;

        var dtDate = new DateEdit { Dock = DockStyle.Fill, DateTime = DateTime.Today };
        AtelierTheme.StyleTextEdit(dtDate);
        dtDate.Properties.DisplayFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
        dtDate.Properties.DisplayFormat.FormatString = "dd.MM.yyyy";
        dtDate.Properties.EditFormat.FormatType = DevExpress.Utils.FormatType.DateTime;
        dtDate.Properties.EditFormat.FormatString = "dd.MM.yyyy";

        var spHas = StyleSpin(0m, 0m, 100000m, 0.5m, "N4");
        var spTl = StyleSpin(0m, 0m, 50000000m, 100m, "N2");
        var spUsd = StyleSpin(0m, 0m, 1000000m, 10m, "N2");

        var cbRateSource = StyleCombo(new ComboBoxEdit { Dock = DockStyle.Fill });
        cbRateSource.Properties.Items.AddRange(new object[]
        {
            "Has Satış Kuru",
            "Has Alış Kuru",
            "Manuel Kur"
        });
        cbRateSource.SelectedIndex = 0;

        var spConvertRate = StyleSpin(sellRate > 0m ? sellRate : 0m, 0m, 1000000m, 1m, "N2");
        spConvertRate.Properties.ReadOnly = true;

        void SyncRateInput()
        {
            switch (cbRateSource.SelectedIndex)
            {
                case 0:
                    spConvertRate.Properties.ReadOnly = true;
                    spConvertRate.Value = sellRate > 0m ? sellRate : 0m;
                    break;
                case 1:
                    spConvertRate.Properties.ReadOnly = true;
                    spConvertRate.Value = buyRate > 0m ? buyRate : 0m;
                    break;
                default:
                    spConvertRate.Properties.ReadOnly = false;
                    if (spConvertRate.Value <= 0m && sellRate > 0m) spConvertRate.Value = sellRate;
                    break;
            }
        }
        cbRateSource.SelectedIndexChanged += (_, _) => SyncRateInput();
        SyncRateInput();

        var rateStatusLbl = new LabelControl
        {
            Text = sellRate > 0m || buyRate > 0m
                ? $"Alış: {buyRate:N2} ₺ · Satış: {sellRate:N2} ₺"
                : "Canlı HAS kuru alınamadı (Manuel kur seçebilirsiniz)",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            Margin = new Padding(0, 0, 8, 0),
            UseMnemonic = false
        };
        rateStatusLbl.Appearance.ForeColor = sellRate > 0m ? AtelierTheme.GoldDark : AtelierTheme.Danger;
        rateStatusLbl.Appearance.Font = AtelierTheme.FontGridBold;
        rateStatusLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        rateStatusLbl.Appearance.Options.UseForeColor = true;
        rateStatusLbl.Appearance.Options.UseFont = true;

        var cbPayMethod = StyleCombo(new ComboBoxEdit { Dock = DockStyle.Fill });
        cbPayMethod.Properties.Items.AddRange(new object[]
        {
            "Belirtilmedi",
            "Nakit",
            "Havale / EFT",
            "POS / Kart",
            "Fiziki Altın",
            "Takas / Mahsup"
        });
        cbPayMethod.SelectedIndex = 0;

        var tbDocNo = new TextEdit { Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(tbDocNo);
        tbDocNo.Properties.NullValuePrompt = "Örn: DKN-2025-01, Fiş No...";
        tbDocNo.Properties.NullValuePromptShowForEmptyValue = true;

        var tbDesc = new TextEdit
        {
            Text = string.Empty,
            Dock = DockStyle.Fill
        };
        AtelierTheme.StyleTextEdit(tbDesc);
        tbDesc.Properties.NullValuePrompt = "Örn: Nakit tahsilat, toptancı has bağlantısı...";
        tbDesc.Properties.NullValuePromptShowForEmptyValue = true;

        var convPanel = new TableLayoutPanel
        {
            Dock = DockStyle.None,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Height = 34,
            ColumnCount = 2,
            BackColor = AtelierTheme.SurfaceWhite,
            Margin = new Padding(0)
        };
        convPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        convPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        var tlToHasBtn = new SimpleButton { Text = "TL -> Has", Dock = DockStyle.Fill, Margin = new Padding(0, 0, 4, 0) };
        AtelierTheme.StyleGhostButton(tlToHasBtn);
        var hasToTlBtn = new SimpleButton { Text = "Has -> TL", Dock = DockStyle.Fill, Margin = new Padding(4, 0, 0, 0) };
        AtelierTheme.StyleGhostButton(hasToTlBtn);

        async Task<decimal?> ResolveActiveRateAsync()
        {
            if (cbRateSource.SelectedIndex == 2)
            {
                if (spConvertRate.Value <= 0m)
                {
                    XtraMessageBox.Show("Lütfen manuel kur alanına sıfırdan büyük bir kur giriniz.",
                        "Geçersiz Manuel Kur", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    spConvertRate.Focus();
                    return null;
                }
                return spConvertRate.Value;
            }

            var live = await _rateService.GetRateAsync("HAS");
            sellRate = live?.SellPrice ?? 0m;
            buyRate = live?.BuyPrice ?? 0m;
            SyncRateInput();
            rateStatusLbl.Text = sellRate > 0m || buyRate > 0m
                ? $"Alış: {buyRate:N2} ₺ · Satış: {sellRate:N2} ₺"
                : "Canlı HAS kuru alınamadı (Manuel kur seçebilirsiniz)";
            rateStatusLbl.Appearance.ForeColor = sellRate > 0m ? AtelierTheme.GoldDark : AtelierTheme.Danger;

            var chosen = cbRateSource.SelectedIndex == 1 ? buyRate : sellRate;
            if (chosen <= 0m)
            {
                XtraMessageBox.Show(
                    "Canlı HAS kuru alınamadığı için otomatik dönüşüm yapılamadı. Kur bağlantısını kontrol edin veya 'Manuel Kur' seçin.",
                    "Kur Yok", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
            return chosen;
        }

        string ActiveRateLabel() => cbRateSource.SelectedIndex switch
        {
            1 => "Alış",
            2 => "Manuel",
            _ => "Satış"
        };

        tlToHasBtn.Click += async (_, _) =>
        {
            tlToHasBtn.Enabled = false;
            hasToTlBtn.Enabled = false;
            try
            {
                if (spTl.Value <= 0m)
                {
                    XtraMessageBox.Show("Has gramına çevirmek için önce TL Tutarı alanına sıfırdan büyük bir tutar giriniz.",
                        "TL -> Has", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                var activeRate = await ResolveActiveRateAsync();
                if (!activeRate.HasValue) return;

                var origTl = spTl.Value;
                var convertedHas = decimal.Round(origTl / activeRate.Value, 4, MidpointRounding.AwayFromZero);
                if (spHas.Value + convertedHas > spHas.Properties.MaxValue)
                {
                    XtraMessageBox.Show($"Hesaplanan has miktarı ({spHas.Value + convertedHas:N4} gr) izin verilen üst sınırı ({spHas.Properties.MaxValue:N4} gr) aşıyor.",
                        "TL -> Has", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                spHas.Value += convertedHas;
                spTl.Value = 0m;
                var convNote = $"TL->Has ({origTl:N2} ₺ / {activeRate.Value:N2} ₺ [{ActiveRateLabel()}] = {convertedHas:N4} gr)";
                tbDesc.Text = string.IsNullOrWhiteSpace(tbDesc.Text) ? convNote : $"{tbDesc.Text.Trim()} | {convNote}";
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show($"Kur dönüşümü yapılamadı:\n{ex.Message}", "TL -> Has", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!tlToHasBtn.IsDisposed) tlToHasBtn.Enabled = true;
                if (!hasToTlBtn.IsDisposed) hasToTlBtn.Enabled = true;
            }
        };

        hasToTlBtn.Click += async (_, _) =>
        {
            tlToHasBtn.Enabled = false;
            hasToTlBtn.Enabled = false;
            try
            {
                if (spHas.Value <= 0m)
                {
                    XtraMessageBox.Show("TL tutarına çevirmek için önce Has Tutarı alanına sıfırdan büyük bir miktar giriniz.",
                        "Has -> TL", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                var activeRate = await ResolveActiveRateAsync();
                if (!activeRate.HasValue) return;

                var origHas = spHas.Value;
                var convertedTl = decimal.Round(origHas * activeRate.Value, 2, MidpointRounding.AwayFromZero);
                if (spTl.Value + convertedTl > spTl.Properties.MaxValue)
                {
                    XtraMessageBox.Show($"Hesaplanan TL tutarı ({spTl.Value + convertedTl:N2} ₺) izin verilen üst sınırı ({spTl.Properties.MaxValue:N2} ₺) aşıyor.",
                        "Has -> TL", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                spTl.Value += convertedTl;
                spHas.Value = 0m;
                var convNote = $"Has->TL ({origHas:N4} gr x {activeRate.Value:N2} ₺ [{ActiveRateLabel()}] = {convertedTl:N2} ₺)";
                tbDesc.Text = string.IsNullOrWhiteSpace(tbDesc.Text) ? convNote : $"{tbDesc.Text.Trim()} | {convNote}";
            }
            catch (Exception ex)
            {
                XtraMessageBox.Show($"Kur dönüşümü yapılamadı:\n{ex.Message}", "Has -> TL", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!tlToHasBtn.IsDisposed) tlToHasBtn.Enabled = true;
                if (!hasToTlBtn.IsDisposed) hasToTlBtn.Enabled = true;
            }
        };

        convPanel.Controls.Add(tlToHasBtn, 0, 0);
        convPanel.Controls.Add(hasToTlBtn, 1, 0);

        AddDlgRow(tbl, 0, "İşlem Yönü", cbDirection);
        AddDlgRow(tbl, 1, "İşlem Tarihi", dtDate);
        AddDlgRow(tbl, 2, "Has Tutarı (gr)", spHas);
        AddDlgRow(tbl, 3, "TL Tutarı (₺)", spTl);
        AddDlgRow(tbl, 4, "USD Tutarı ($)", spUsd);
        AddDlgRow(tbl, 5, "Dönüşüm Kuru Tipi", cbRateSource);
        AddDlgRow(tbl, 6, "Dönüşüm Kuru (₺)", spConvertRate);
        tbl.Controls.Add(rateStatusLbl, 0, 7);
        tbl.Controls.Add(convPanel, 1, 7);
        AddDlgRow(tbl, 8, "Ödeme Şekli / Belge", BuildPayDocRow(cbPayMethod, tbDocNo));
        AddDlgRow(tbl, 9, "Açıklama *", tbDesc);

        var btnBar = CreateDialogFooter("Hareketi İşle", () =>
        {
            if (spHas.Value == 0m && spTl.Value == 0m && spUsd.Value == 0m)
            {
                XtraMessageBox.Show("Has, TL ve USD tutarlarının en az biri sıfırdan farklı olmalıdır.",
                    "Geçersiz Tutar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(tbDesc.Text))
            {
                XtraMessageBox.Show("Hareket açıklaması boş bırakılamaz.",
                    "Eksik Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                tbDesc.Focus();
                return;
            }
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        });
        dlg.Controls.Add(tbl);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            var sign = cbDirection.SelectedIndex == 1 ? -1m : 1m;
            var hasDelta = sign * spHas.Value;
            var tlDelta = sign * spTl.Value;
            var usdDelta = sign * spUsd.Value;
            var dirLabel = sign > 0m ? "+ Alacak" : "- Borç";

            var chosenDate = dtDate.DateTime == DateTime.MinValue ? DateTime.Today : dtDate.DateTime.Date;
            var movementDate = chosenDate == DateTime.Today ? DateTime.Now : chosenDate.Add(DateTime.Now.TimeOfDay);

            var descParts = new List<string>();
            var payMethod = cbPayMethod.SelectedItem?.ToString();
            var docNo = tbDocNo.Text.Trim();
            if (!string.IsNullOrWhiteSpace(payMethod) && payMethod != "Belirtilmedi")
                descParts.Add($"Ödeme: {payMethod}");
            if (!string.IsNullOrWhiteSpace(docNo))
                descParts.Add($"Belge: {docNo}");
            var baseDesc = tbDesc.Text.Trim();
            var desc = descParts.Count > 0 ? $"{baseDesc} [{string.Join(" | ", descParts)}]" : baseDesc;

            try
            {
                await using var db = await _dbFactory.CreateDbContextAsync();
                await using var tx = await db.Database.BeginTransactionAsync();
                var acc = await db.Accounts.FindAsync(selected.Id);
                if (acc is null)
                {
                    XtraMessageBox.Show("Seçili cari kaydı veritabanında bulunamadı.", "Cari Hareket",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                acc.HasBalance += hasDelta;
                acc.TlBalance += tlDelta;
                acc.UsdBalance += usdDelta;
                db.AccountMovements.Add(new AccountMovement
                {
                    AccountId = acc.Id,
                    Date = movementDate,
                    HasDelta = hasDelta,
                    TlDelta = tlDelta,
                    UsdDelta = usdDelta,
                    Description = desc
                });
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                await _session.LogAuditAsync(_dbFactory, "AccountMovement",
                    $"Cari: {acc.Name} ({dirLabel}) | Tarih: {movementDate:dd.MM.yyyy HH:mm} | Has: {hasDelta:+0.0000;-0.0000;0.0000} gr | TL: {tlDelta:+0.00;-0.00;0.00} ₺ | USD: {usdDelta:+0.00;-0.00;0.00} $ | {desc}");
                await RefreshDataAsync();
            }
            catch (DbUpdateException ex)
            {
                XtraMessageBox.Show($"Cari hareket kaydedilirken veritabanı hatası oluştu:\n{ex.InnerException?.Message ?? ex.Message}",
                    "Kayıt Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private static Control BuildPayDocRow(ComboBoxEdit cbPay, TextEdit tbDoc)
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.None,
            Anchor = AnchorStyles.Left | AnchorStyles.Right,
            Height = 32,
            ColumnCount = 2,
            BackColor = AtelierTheme.SurfaceWhite,
            Margin = new Padding(0)
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        cbPay.Dock = DockStyle.Fill;
        cbPay.Margin = new Padding(0, 0, 4, 0);
        tbDoc.Dock = DockStyle.Fill;
        tbDoc.Margin = new Padding(4, 0, 0, 0);
        panel.Controls.Add(cbPay, 0, 0);
        panel.Controls.Add(tbDoc, 1, 0);
        return panel;
    }

    private async Task OpenAccountDialogAsync(Account? existing = null)
    {
        var isEdit = existing is not null;
        bool lockAccountType = false;
        if (isEdit)
        {
            await using var checkDb = await _dbFactory.CreateDbContextAsync();
            var movCount = await checkDb.AccountMovements.AsNoTracking().CountAsync(m => m.AccountId == existing!.Id);
            var txCount = await checkDb.SaleTransactions.AsNoTracking().CountAsync(t => t.AccountId == existing!.Id);
            lockAccountType = movCount > 0 || txCount > 0 ||
                              existing!.HasBalance != 0m || existing.TlBalance != 0m || existing.UsdBalance != 0m;
        }

        using var dlg = CreateDarkDialog(isEdit ? $"Cari Düzenle: {existing!.Name}" : "Yeni Cari Kartı", 460, lockAccountType ? 345 : 310);

        var rowCount = lockAccountType ? 5 : 4;
        var tbl = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = rowCount,
            Padding = new Padding(18),
            BackColor = AtelierTheme.SurfaceWhite
        };
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35f));
        tbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65f));
        for (int i = 0; i < 4; i++) tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        if (lockAccountType) tbl.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        var tbName = new TextEdit { Text = existing?.Name ?? string.Empty, Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(tbName);
        var tbPhone = new TextEdit { Text = existing?.Phone ?? string.Empty, Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(tbPhone);
        var cbType = StyleCombo(new ComboBoxEdit { Dock = DockStyle.Fill });
        cbType.Properties.Items.AddRange(Enum.GetValues<AccountType>().Cast<object>().ToArray());
        cbType.SelectedItem = existing?.Type ?? AccountType.Musteri;
        if (lockAccountType) cbType.Enabled = false;
        var tbNotes = new TextEdit { Text = existing?.Notes ?? string.Empty, Dock = DockStyle.Fill };
        AtelierTheme.StyleTextEdit(tbNotes);

        AddDlgRow(tbl, 0, "Ad / Ünvan", tbName);
        AddDlgRow(tbl, 1, "Telefon", tbPhone);
        AddDlgRow(tbl, 2, "Tip", cbType);
        AddDlgRow(tbl, 3, "Not", tbNotes);
        if (lockAccountType)
        {
            var lockLbl = new LabelControl
            {
                Text = "Hareket veya bakiye bulunduğundan cari tipi değiştirilemez.",
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                UseMnemonic = false
            };
            lockLbl.Appearance.ForeColor = AtelierTheme.Warning;
            lockLbl.Appearance.Font = AtelierTheme.FontGridBold;
            lockLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
            lockLbl.Appearance.Options.UseForeColor = true;
            lockLbl.Appearance.Options.UseFont = true;
            tbl.Controls.Add(lockLbl, 0, 4);
            tbl.SetColumnSpan(lockLbl, 2);
        }

        var btnBar = CreateDialogFooter(isEdit ? "Değişiklikleri Kaydet" : "Kaydet", () =>
        {
            if (string.IsNullOrWhiteSpace(tbName.Text))
            {
                XtraMessageBox.Show("Ad / Ünvan alanı boş bırakılamaz.", "Eksik Bilgi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            dlg.DialogResult = DialogResult.OK;
            dlg.Close();
        });

        dlg.Controls.Add(tbl);
        dlg.Controls.Add(btnBar);

        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            var type = cbType.SelectedItem is AccountType t ? t : AccountType.Musteri;
            var name = tbName.Text.Trim();
            var phone = tbPhone.Text.Trim();
            var notes = tbNotes.Text.Trim();
            await using var db = await _dbFactory.CreateDbContextAsync();
            string auditAction;
            string auditDetails;
            if (isEdit)
            {
                var target = await db.Accounts.FindAsync(existing!.Id);
                if (target is null) return;
                var hasHistoryOrBalance =
                    await db.AccountMovements.AnyAsync(m => m.AccountId == target.Id) ||
                    await db.SaleTransactions.AnyAsync(t => t.AccountId == target.Id) ||
                    target.HasBalance != 0m || target.TlBalance != 0m || target.UsdBalance != 0m;

                var prevName = target.Name;
                var prevType = target.Type;
                var prevPhone = target.Phone;
                target.Name = name;
                target.Phone = phone;
                if (!hasHistoryOrBalance)
                    target.Type = type;
                target.Notes = notes;
                auditAction = "AccountUpdated";
                auditDetails = $"Cari düzenlendi: {prevName}->{target.Name} | Tip: {prevType}->{target.Type} | Tel: {prevPhone}->{target.Phone}";
            }
            else
            {
                db.Accounts.Add(new Account
                {
                    Name = name,
                    Phone = phone,
                    Type = type,
                    Notes = notes
                });
                auditAction = "AccountCreated";
                auditDetails = $"Yeni cari eklendi: {name} | Tip: {type} | Tel: {phone}";
            }
            try
            {
                await db.SaveChangesAsync();
                await _session.LogAuditAsync(_dbFactory, auditAction, auditDetails);
                await RefreshDataAsync();
            }
            catch (DbUpdateException ex)
            {
                XtraMessageBox.Show($"Cari kartı kaydedilirken veritabanı hatası oluştu:\n{ex.InnerException?.Message ?? ex.Message}",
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

    private static PanelControl CreateDialogFooter(string buttonText, Action onClick)
    {
        var btnBar = new PanelControl { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(18, 6, 18, 12), BorderStyle = BorderStyles.NoBorder };
        btnBar.LookAndFeel.UseDefaultLookAndFeel = false;
        btnBar.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        btnBar.BackColor = AtelierTheme.SurfaceWhite;
        btnBar.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        btnBar.Appearance.Options.UseBackColor = true;
        var btn = new SimpleButton { Text = buttonText, Dock = DockStyle.Fill };
        AtelierTheme.StyleGoldButton(btn);
        btn.Click += (_, _) => onClick();
        btnBar.Controls.Add(btn);
        return btnBar;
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

    private sealed record MovementRow(
        int Id,
        DateTime Date,
        string Description,
        decimal HasDelta,
        decimal TlDelta,
        decimal UsdDelta,
        decimal RunningHas,
        decimal RunningTl,
        decimal RunningUsd);

    private static void AddDlgRow(TableLayoutPanel tbl, int row, string label, Control c)
    {
        var l = new LabelControl { Text = label, Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Margin = new Padding(0, 0, 8, 0), UseMnemonic = false };
        l.Appearance.ForeColor = AtelierTheme.InkSecondary;
        l.Appearance.Font = AtelierTheme.FontGridBold;
        l.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        l.Appearance.Options.UseForeColor = true;
        l.Appearance.Options.UseFont = true;
        c.Dock = DockStyle.None;
        c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        tbl.Controls.Add(l, 0, row);
        tbl.Controls.Add(c, 1, row);
    }
}
