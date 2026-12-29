using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Desktop.Theme;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuAI.Desktop.Security;

public class SessionContext
{
    private const string ManagerPinSalt = "GursoyKuyumculuk:v2:Yonetici";
    private const string CashierPinSalt = "GursoyKuyumculuk:v2:Kasiyer";
    private const int Pbkdf2Iterations = 100_000;
    private const int PinHashLength = 32;
    private static readonly byte[] ManagerPinSaltBytes = Encoding.UTF8.GetBytes(ManagerPinSalt);
    private static readonly byte[] CashierPinSaltBytes = Encoding.UTF8.GetBytes(CashierPinSalt);
    private const string ManagerPinHash = "0293813C176416694C51FCA7A6F15BFBBF9B2A0EF4834FD09BE5D65E149B3012";
    private const string CashierPinHash = "76FB1FA9AE11416791EF9C8AE758BEAB8176065828A23B73DCE13987B031FDAD";
    private static readonly byte[] ManagerPinHashBytes = Convert.FromHexString(ManagerPinHash);
    private static readonly byte[] CashierPinHashBytes = Convert.FromHexString(CashierPinHash);
#if DEBUG
    private const string DebugDemoManagerPin = "1234";
    private const string DebugDemoCashierPin = "0000";
#endif
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromSeconds(30);
    private static readonly string AuthLockFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GursoyKuyumculuk",
        "auth_lock.json");

    private sealed record PersistedAuthLockState(int FailedAttempts, DateTimeOffset? LockoutUntilUtc);

    private readonly IDbContextFactory<KuyumcuDbContext>? _dbFactory;
    private readonly object _authLock = new();
    private int _failedAttempts;
    private DateTimeOffset? _lockoutUntilUtc;
    private volatile string _lastAuditError = string.Empty;

    public SessionContext(IDbContextFactory<KuyumcuDbContext>? dbFactory = null)
    {
        _dbFactory = dbFactory;
        lock (_authLock)
        {
            LoadPersistedLockState_NoLock();
        }
    }

    public string ActorName { get; private set; } = "Kasa Tezgahtarı";
    public string Role { get; private set; } = "Kasiyer";
    public bool IsManager => string.Equals(Role, "Yönetici", StringComparison.Ordinal);
    public decimal MaxCashierDiscountPercent => 5m;
    public string LastAuditError
    {
        get => _lastAuditError;
        private set => _lastAuditError = value;
    }
    public event Action<string>? AuditErrorOccurred;

    public bool IsLockedOut
    {
        get
        {
            lock (_authLock)
            {
                return _lockoutUntilUtc.HasValue && DateTimeOffset.UtcNow < _lockoutUntilUtc.Value;
            }
        }
    }

    public int LockoutSecondsRemaining
    {
        get
        {
            lock (_authLock)
            {
                if (!_lockoutUntilUtc.HasValue) return 0;
                var remaining = _lockoutUntilUtc.Value - DateTimeOffset.UtcNow;
                return remaining > TimeSpan.Zero ? (int)Math.Ceiling(remaining.TotalSeconds) : 0;
            }
        }
    }

    private static byte[] DerivePinHash(string input, byte[] saltBytes) =>
        Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(input),
            saltBytes,
            Pbkdf2Iterations,
            HashAlgorithmName.SHA256,
            PinHashLength);

    private static bool MatchesManagerPin(string input) =>
        CryptographicOperations.FixedTimeEquals(DerivePinHash(input, ManagerPinSaltBytes), ManagerPinHashBytes);

    private static bool MatchesCashierPin(string input) =>
        CryptographicOperations.FixedTimeEquals(DerivePinHash(input, CashierPinSaltBytes), CashierPinHashBytes);

    private void LoadPersistedLockState_NoLock()
    {
        try
        {
            if (!File.Exists(AuthLockFilePath)) return;
            var json = File.ReadAllText(AuthLockFilePath);
            var state = JsonSerializer.Deserialize<PersistedAuthLockState>(json);
            if (state is null) return;

            if (state.LockoutUntilUtc.HasValue && state.LockoutUntilUtc.Value > DateTimeOffset.UtcNow)
            {
                if (!_lockoutUntilUtc.HasValue || state.LockoutUntilUtc.Value > _lockoutUntilUtc.Value)
                    _lockoutUntilUtc = state.LockoutUntilUtc.Value;
                _failedAttempts = 0;
            }
            else if (!_lockoutUntilUtc.HasValue && state.FailedAttempts > _failedAttempts)
            {
                _failedAttempts = Math.Clamp(state.FailedAttempts, 0, MaxFailedAttempts - 1);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AuthLock] Load failed ({AuthLockFilePath}): {ex.Message}");
        }
    }

    private void PersistLockState_NoLock()
    {
        var tmpPath = $"{AuthLockFilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            var dir = Path.GetDirectoryName(AuthLockFilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var payload = JsonSerializer.Serialize(new PersistedAuthLockState(_failedAttempts, _lockoutUntilUtc));
            File.WriteAllText(tmpPath, payload, Encoding.UTF8);
            File.Move(tmpPath, AuthLockFilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[AuthLock] Persist failed ({AuthLockFilePath}): {ex.Message}");
            try
            {
                if (File.Exists(tmpPath))
                    File.Delete(tmpPath);
            }
            catch (Exception cleanupEx)
            {
                Debug.WriteLine($"[AuthLock] Temp file cleanup failed ({tmpPath}): {cleanupEx.Message}");
            }
        }
    }

    public bool TryLogin(string? pin)
    {
        string auditAction;
        string auditDetails;
        string? approvedBy = null;
        bool succeeded = false;

        lock (_authLock)
        {
            LoadPersistedLockState_NoLock();
            var now = DateTimeOffset.UtcNow;
            if (_lockoutUntilUtc.HasValue && now < _lockoutUntilUtc.Value)
            {
                auditAction = "LoginLockedOut";
                auditDetails = "Hesap kilitli olduğu için giriş reddedildi.";
                goto Done;
            }

            if (_lockoutUntilUtc.HasValue && now >= _lockoutUntilUtc.Value)
            {
                _lockoutUntilUtc = null;
                _failedAttempts = 0;
                PersistLockState_NoLock();
            }

            var clean = pin?.Trim() ?? string.Empty;
            bool isManager = MatchesManagerPin(clean);
            bool isCashier = MatchesCashierPin(clean);

            if (isManager)
            {
                _failedAttempts = 0;
                _lockoutUntilUtc = null;
                PersistLockState_NoLock();
                ActorName = "Mağaza Müdürü";
                Role = "Yönetici";
                succeeded = true;
                auditAction = "LoginSuccess";
                auditDetails = "Yönetici oturumu açıldı.";
                approvedBy = $"{Role} ({ActorName})";
                goto Done;
            }
            if (isCashier)
            {
                _failedAttempts = 0;
                _lockoutUntilUtc = null;
                PersistLockState_NoLock();
                ActorName = "Kasa Tezgahtarı";
                Role = "Kasiyer";
                succeeded = true;
                auditAction = "LoginSuccess";
                auditDetails = "Kasiyer oturumu açıldı.";
                approvedBy = $"{Role} ({ActorName})";
                goto Done;
            }

            _failedAttempts++;
            if (_failedAttempts >= MaxFailedAttempts)
            {
                _lockoutUntilUtc = now.Add(LockoutDuration);
                _failedAttempts = 0;
                auditAction = "LoginLockedOut";
                auditDetails = $"Çok fazla hatalı PIN denemesi; {(int)LockoutDuration.TotalSeconds} sn kilitlendi.";
            }
            else
            {
                auditAction = "LoginFailed";
                auditDetails = $"Hatalı PIN denemesi ({_failedAttempts}/{MaxFailedAttempts}).";
            }
            PersistLockState_NoLock();
        }

    Done:
        QueueAuthAudit(auditAction, auditDetails, approvedBy);
        return succeeded;
    }

    private void QueueAuthAudit(string action, string details, string? approvedBy = null)
    {
        if (_dbFactory is null) return;
        _ = LogAuditAsync(_dbFactory, action, details, approvedBy).ContinueWith(t =>
        {
            if (t.Exception is not null)
                ReportAuditError(action, t.Exception.GetBaseException());
        }, TaskContinuationOptions.OnlyOnFaulted);
    }

    private void ReportAuditError(string action, Exception ex)
    {
        LastAuditError = ex.Message;
        Debug.WriteLine($"[AuditError] {action}: {ex}");
        try
        {
            AuditErrorOccurred?.Invoke(ex.Message);
        }
        catch (Exception hookEx)
        {
            Debug.WriteLine($"[AuditError] Event handler failed: {hookEx}");
        }
    }

    public bool ShowLoginDialog(IWin32Window? owner = null)
    {
        using var dlg = new XtraForm
        {
            Text = "Gürsoy Kuyumculuk — Giriş",
#if DEBUG
            Size = new Size(420, 360),
#else
            Size = new Size(420, 320),
#endif
            StartPosition = owner is null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            Icon = AtelierIcons.CreateBrandIcon()
        };
        AtelierTheme.StyleDialog(dlg);
        dlg.BackColor = AtelierTheme.SurfaceWhite;
        dlg.Appearance.BackColor = AtelierTheme.SurfaceWhite;

        var logoBox = new PictureBox
        {
            Image = AtelierIcons.LoadBrandLogo(54),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Dock = DockStyle.Top,
            Height = 62,
            BackColor = AtelierTheme.SurfaceWhite
        };

        var title = new LabelControl
        {
            Text = "GÜRSOY KUYUMCULUK",
            Dock = DockStyle.Top,
            Height = 30,
            AutoSizeMode = LabelAutoSizeMode.None,
            UseMnemonic = false
        };
        title.Appearance.ForeColor = AtelierTheme.GoldHover;
        title.Appearance.Font = new Font("Segoe UI", 13.5f, FontStyle.Bold);
        title.Appearance.TextOptions.HAlignment = HorzAlignment.Center;
        title.Appearance.Options.UseForeColor = true;
        title.Appearance.Options.UseFont = true;

        var hint = new LabelControl
        {
            Text = "Personel PIN kodunuzu girin",
            Dock = DockStyle.Top,
            Height = 26,
            AutoSizeMode = LabelAutoSizeMode.None,
            UseMnemonic = false
        };
        hint.Appearance.ForeColor = AtelierTheme.InkSecondary;
        hint.Appearance.Font = new Font("Segoe UI", 9f);
        hint.Appearance.TextOptions.HAlignment = HorzAlignment.Center;
        hint.Appearance.Options.UseForeColor = true;
        hint.Appearance.Options.UseFont = true;

        var tbPin = new TextEdit { Dock = DockStyle.Top, Height = 36 };
        AtelierTheme.StyleTextEdit(tbPin);
        tbPin.Properties.UseSystemPasswordChar = true;
        tbPin.Properties.MaxLength = 8;
#if DEBUG
        tbPin.Properties.NullValuePrompt = "PIN giriniz (0000 veya 1234)";
#else
        tbPin.Properties.NullValuePrompt = "Personel PIN kodunuzu giriniz";
#endif
        tbPin.Properties.NullValuePromptShowForEmptyValue = true;
        tbPin.Properties.Appearance.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
        tbPin.Properties.Appearance.TextOptions.HAlignment = HorzAlignment.Center;
        tbPin.Properties.Appearance.Options.UseFont = true;

        var errLbl = new LabelControl
        {
            Text = string.Empty,
            Dock = DockStyle.Top,
            Height = 22,
            AutoSizeMode = LabelAutoSizeMode.None,
            UseMnemonic = false
        };
        errLbl.Appearance.ForeColor = AtelierTheme.Danger;
        errLbl.Appearance.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
        errLbl.Appearance.TextOptions.HAlignment = HorzAlignment.Center;
        errLbl.Appearance.Options.UseForeColor = true;
        errLbl.Appearance.Options.UseFont = true;

#if DEBUG
        var quickRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            ColumnCount = 2,
            BackColor = AtelierTheme.SurfaceWhite,
            Padding = new Padding(0, 4, 0, 0)
        };
        quickRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        quickRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

        var btnCashier = new SimpleButton { Text = "Kasiyer (0000)", Dock = DockStyle.Fill };
        AtelierTheme.StyleGhostButton(btnCashier);
        btnCashier.Click += (_, _) => { tbPin.Text = DebugDemoCashierPin; errLbl.Text = string.Empty; };

        var btnMgr = new SimpleButton { Text = "Yönetici (1234)", Dock = DockStyle.Fill };
        AtelierTheme.StyleGhostButton(btnMgr);
        btnMgr.Click += (_, _) => { tbPin.Text = DebugDemoManagerPin; errLbl.Text = string.Empty; };

        quickRow.Controls.Add(btnCashier, 0, 0);
        quickRow.Controls.Add(btnMgr, 1, 0);
#endif

        var body = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(22, 14, 22, 8), BorderStyle = BorderStyles.NoBorder };
        body.LookAndFeel.UseDefaultLookAndFeel = false;
        body.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        body.BackColor = AtelierTheme.SurfaceWhite;
#if DEBUG
        body.Controls.Add(quickRow);
#endif
        body.Controls.Add(errLbl);
        body.Controls.Add(tbPin);
        body.Controls.Add(hint);
        body.Controls.Add(title);
        body.Controls.Add(logoBox);

        var okBtn = new SimpleButton { Text = "Giriş Yap", Dock = DockStyle.Fill };
        AtelierTheme.StyleGoldButton(okBtn);
        okBtn.Click += (_, _) =>
        {
            if (TryLogin(tbPin.Text))
            {
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            else
            {
                errLbl.Text = IsLockedOut
                    ? $"Çok fazla hatalı deneme! {LockoutSecondsRemaining} sn bekleyin."
#if DEBUG
                    : "Geçersiz PIN! Kasiyer: 0000 · Yönetici: 1234";
#else
                    : "Geçersiz PIN kodu.";
#endif
                tbPin.SelectAll();
                tbPin.Focus();
            }
        };

        var cancelBtn = new SimpleButton { Text = "Çıkış", Dock = DockStyle.Left, Width = 96 };
        AtelierTheme.StyleGhostButton(cancelBtn);
        cancelBtn.Click += (_, _) =>
        {
            dlg.DialogResult = DialogResult.Cancel;
            dlg.Close();
        };

        var footer = new PanelControl { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(22, 6, 22, 12), BorderStyle = BorderStyles.NoBorder };
        footer.LookAndFeel.UseDefaultLookAndFeel = false;
        footer.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        footer.BackColor = AtelierTheme.SurfaceWhite;
        footer.Controls.Add(okBtn);
        footer.Controls.Add(new PanelControl { Dock = DockStyle.Left, Width = 8, BorderStyle = BorderStyles.NoBorder, BackColor = AtelierTheme.SurfaceWhite });
        footer.Controls.Add(cancelBtn);

        dlg.AcceptButton = okBtn;
        dlg.CancelButton = cancelBtn;
        dlg.Controls.Add(body);
        dlg.Controls.Add(footer);

        return (owner is null ? dlg.ShowDialog() : dlg.ShowDialog(owner)) == DialogResult.OK;
    }

    public bool RequireManagerApproval(IWin32Window? owner, string reason)
    {
        if (IsManager)
        {
            QueueAuthAudit("ManagerApprovalGranted", $"{reason} (Aktif yönetici oturumu)", $"{Role} ({ActorName})");
            return true;
        }

        using var dlg = new XtraForm
        {
            Text = "Yönetici Onayı Gerekli",
            Size = new Size(400, 230),
            StartPosition = owner is null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        AtelierTheme.StyleDialog(dlg);
        dlg.BackColor = AtelierTheme.SurfaceWhite;
        dlg.Appearance.BackColor = AtelierTheme.SurfaceWhite;

        var lbl = new LabelControl
        {
#if DEBUG
            Text = $"{reason}\nBu işlem için Yönetici PIN kodu gereklidir (Demo: 1234).",
#else
            Text = $"{reason}\nBu işlem için Yönetici PIN kodu gereklidir.",
#endif
            Dock = DockStyle.Top,
            Height = 46,
            AutoSizeMode = LabelAutoSizeMode.None,
            UseMnemonic = false
        };
        lbl.Appearance.ForeColor = AtelierTheme.InkPrimary;
        lbl.Appearance.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        lbl.Appearance.Options.UseForeColor = true;
        lbl.Appearance.Options.UseFont = true;

        var tbPin = new TextEdit { Dock = DockStyle.Top, Height = 34 };
        AtelierTheme.StyleTextEdit(tbPin);
        tbPin.Properties.UseSystemPasswordChar = true;
        tbPin.Properties.MaxLength = 8;

        var errLbl = new LabelControl
        {
            Text = string.Empty,
            Dock = DockStyle.Top,
            Height = 22,
            AutoSizeMode = LabelAutoSizeMode.None,
            UseMnemonic = false
        };
        errLbl.Appearance.ForeColor = AtelierTheme.Danger;
        errLbl.Appearance.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
        errLbl.Appearance.Options.UseForeColor = true;
        errLbl.Appearance.Options.UseFont = true;

        var body = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 6), BorderStyle = BorderStyles.NoBorder };
        body.LookAndFeel.UseDefaultLookAndFeel = false;
        body.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        body.BackColor = AtelierTheme.SurfaceWhite;
        body.Controls.Add(errLbl);
        body.Controls.Add(tbPin);
        body.Controls.Add(lbl);

        var okBtn = new SimpleButton { Text = "Onayla", Dock = DockStyle.Fill };
        AtelierTheme.StyleGoldButton(okBtn);
        okBtn.Click += (_, _) =>
        {
            string? auditAction = null;
            string? auditDetails = null;
            string? approvedBy = null;
            bool closeOk = false;

            lock (_authLock)
            {
                LoadPersistedLockState_NoLock();
                var now = DateTimeOffset.UtcNow;
                if (_lockoutUntilUtc.HasValue && now < _lockoutUntilUtc.Value)
                {
                    var secs = (int)Math.Ceiling((_lockoutUntilUtc.Value - now).TotalSeconds);
                    errLbl.Text = $"Çok fazla hatalı deneme! {secs} sn bekleyin.";
                    auditAction = "ManagerApprovalLockedOut";
                    auditDetails = $"{reason} (Kilitli durumda deneme)";
                }
                else
                {
                    if (_lockoutUntilUtc.HasValue && now >= _lockoutUntilUtc.Value)
                    {
                        _lockoutUntilUtc = null;
                        _failedAttempts = 0;
                        PersistLockState_NoLock();
                    }

                    if (MatchesManagerPin(tbPin.Text?.Trim() ?? string.Empty))
                    {
                        _failedAttempts = 0;
                        _lockoutUntilUtc = null;
                        PersistLockState_NoLock();
                        closeOk = true;
                        auditAction = "ManagerApprovalGranted";
                        auditDetails = $"{reason} (PIN doğrulandı)";
                        approvedBy = "Yönetici (PIN doğrulandı)";
                    }
                    else
                    {
                        _failedAttempts++;
                        if (_failedAttempts >= MaxFailedAttempts)
                        {
                            _lockoutUntilUtc = now.Add(LockoutDuration);
                            _failedAttempts = 0;
                            errLbl.Text = $"Çok fazla hatalı deneme! {(int)LockoutDuration.TotalSeconds} sn bekleyin.";
                            auditAction = "ManagerApprovalLockedOut";
                            auditDetails = $"{reason} (Çok fazla hatalı PIN, kilitlendi)";
                        }
                        else
                        {
                            errLbl.Text = "Hatalı Yönetici PIN kodu.";
                            auditAction = "ManagerApprovalDenied";
                            auditDetails = $"{reason} (Hatalı PIN {_failedAttempts}/{MaxFailedAttempts})";
                        }
                        PersistLockState_NoLock();
                    }
                }
            }

            if (auditAction is not null && auditDetails is not null)
                QueueAuthAudit(auditAction, auditDetails, approvedBy);

            if (closeOk)
            {
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            }
            else
            {
                tbPin.SelectAll();
                tbPin.Focus();
            }
        };

        var cancelBtn = new SimpleButton { Text = "İptal", Dock = DockStyle.Left, Width = 90 };
        AtelierTheme.StyleGhostButton(cancelBtn);
        cancelBtn.Click += (_, _) =>
        {
            dlg.DialogResult = DialogResult.Cancel;
            dlg.Close();
        };

        var footer = new PanelControl { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(18, 6, 18, 10), BorderStyle = BorderStyles.NoBorder };
        footer.LookAndFeel.UseDefaultLookAndFeel = false;
        footer.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        footer.BackColor = AtelierTheme.SurfaceWhite;
        footer.Controls.Add(okBtn);
        footer.Controls.Add(new PanelControl { Dock = DockStyle.Left, Width = 8, BorderStyle = BorderStyles.NoBorder, BackColor = AtelierTheme.SurfaceWhite });
        footer.Controls.Add(cancelBtn);

        dlg.AcceptButton = okBtn;
        dlg.CancelButton = cancelBtn;
        dlg.Controls.Add(body);
        dlg.Controls.Add(footer);

        var approved = (owner is null ? dlg.ShowDialog() : dlg.ShowDialog(owner)) == DialogResult.OK;
        if (!approved)
            QueueAuthAudit("ManagerApprovalCancelled", $"{reason} (Yönetici onayı iptal edildi)");
        return approved;
    }

    public async Task LogAuditAsync(IDbContextFactory<KuyumcuDbContext> dbFactory, string action, string details, string? approvedBy = null)
    {
        try
        {
            var finalDetails = string.IsNullOrWhiteSpace(approvedBy)
                ? details
                : $"{details} [ApprovedBy: {approvedBy}]";

            await using var db = await dbFactory.CreateDbContextAsync();
            db.AuditLogs.Add(new AuditLog
            {
                CreatedAt = DateTime.UtcNow,
                ActorName = ActorName,
                ActorRole = Role,
                Action = action,
                Details = finalDetails
            });
            await db.SaveChangesAsync();
            LastAuditError = string.Empty;
        }
        catch (Exception ex)
        {
            ReportAuditError(action, ex);
        }
    }
}
