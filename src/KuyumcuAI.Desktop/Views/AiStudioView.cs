using DevExpress.AIIntegration.Blazor.Chat;
using DevExpress.AIIntegration.WinForms.Chat;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Infrastructure.AI;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Core.OpenNisa.Prompt;
using KuyumcuAI.Desktop.Controls;
using KuyumcuAI.Desktop.Services;
using KuyumcuAI.Desktop.Theme;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumcuAI.Desktop.Views;

/// <summary>
/// Clean, customer-ready luxury concierge chat interface for NİSA (Gürsoy Kuyumculuk).
/// Hides all technical/training/voice-engine configuration controls.
/// </summary>
public class AiStudioView : XtraUserControl, IAtelierView
{
    private static readonly Font FontMetricTitle = new("Segoe UI", 8.2f, FontStyle.Bold);
    private static readonly Font FontMetricValue = new("Segoe UI", 12.0f, FontStyle.Bold);

    private readonly AiEngineOptions _options;
    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;
    private readonly LiveRateService _rateService;
    private readonly JarvisVoiceService _voiceService;
    private readonly JarvisActionDispatcher _dispatcher;

    private readonly AIChatControl _chatControl;
    private readonly LabelControl _statusBadge;
    private readonly SimpleButton _muteBtn;
    private readonly JarvisOrbControl _orb;
    private readonly LabelControl _orbHintLbl;
    private readonly SimpleButton _talkBtn;

    private readonly LabelControl _hasPriceVal;
    private readonly LabelControl _todayTurnoverVal;
    private readonly LabelControl _alertsVal;
    private bool _isBusy;

    public AiStudioView(IServiceProvider sp)
    {
        _options = sp.GetRequiredService<AiEngineOptions>();
        _dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
        _rateService = sp.GetRequiredService<LiveRateService>();
        _voiceService = sp.GetRequiredService<JarvisVoiceService>();
        _dispatcher = sp.GetRequiredService<JarvisActionDispatcher>();

        BackColor = AtelierTheme.Canvas;

        // Clean luxury header: only title + live state badge + minimal mute toggle
        AtelierTheme.CreatePageHeader(
            "NİSA — Gürsoy Kuyumculuk Asistanı",
            "Satış, canlı kur, hesaplama, stok, cari ve emanet işlemlerinde kişisel yardımcınız",
            out var header);

        var headerRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 240,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 8, 0, 0),
            BackColor = Color.Transparent
        };

        _muteBtn = new SimpleButton
        {
            Text = _voiceService.VoiceReplyEnabled ? "Ses: Açık" : "Ses: Kapalı",
            Width = 98,
            Height = 32,
            Margin = new Padding(8, 0, 0, 0)
        };
        AtelierTheme.StyleGhostButton(_muteBtn);
        _muteBtn.Appearance.Font = AtelierTheme.FontGridBold;
        _muteBtn.Click += (_, _) =>
        {
            _voiceService.VoiceReplyEnabled = !_voiceService.VoiceReplyEnabled;
            _muteBtn.Text = _voiceService.VoiceReplyEnabled ? "Ses: Açık" : "Ses: Kapalı";
            if (!_voiceService.VoiceReplyEnabled)
                _voiceService.StopSpeaking();
        };

        _statusBadge = new LabelControl
        {
            Text = "Hazır",
            Width = 116,
            Height = 32,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _statusBadge.Appearance.ForeColor = AtelierTheme.Success;
        _statusBadge.Appearance.Font = AtelierTheme.FontGridBold;
        _statusBadge.Appearance.TextOptions.HAlignment = HorzAlignment.Far;
        _statusBadge.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _statusBadge.Appearance.Options.UseForeColor = true;
        _statusBadge.Appearance.Options.UseFont = true;

        headerRight.Controls.Add(_muteBtn);
        headerRight.Controls.Add(_statusBadge);
        header.Controls.Add(headerRight);

        // Two-column spacious layout: Left 72% chat, Right 28% clean concierge rail
        var split = new SplitContainerControl
        {
            Dock = DockStyle.Fill,
            Horizontal = true,
            SplitterPosition = 790
        };
        AtelierTheme.StyleSplitContainer(split);
        split.Panel1.MinSize = 460;
        split.Panel2.MinSize = 310;
        split.Panel1.Padding = new Padding(0, 0, 10, 0);
        split.Panel2.Padding = new Padding(10, 0, 0, 0);

        // ================= LEFT: Spacious Luxury Chat Stage =================
        var chatCard = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(16) };
        AtelierTheme.StyleCard(chatCard, AtelierTheme.SurfaceWhite, AtelierTheme.BorderSubtle);

        var chipFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 52,
            AutoSize = false,
            WrapContents = true,
            AutoScroll = false,
            Padding = new Padding(0, 0, 0, 6),
            BackColor = AtelierTheme.SurfaceWhite
        };

        var quickChips = new (string Label, string Command)[]
        {
            ("Günün Özeti", "Günaydın NİSA, günün özeti"),
            ("Canlı Kurlar", "Tüm kurları oku"),
            ("Bugünkü Kâr", "Bugün ne kadar kâr ettik"),
            ("Sepet Durumu", "Sepette ne var"),
            ("Kritik Stok", "Kritik stokları söyle"),
            ("Müşteri Ekranını Aç", "Müşteri ekranını aç")
        };

        foreach (var (label, cmd) in quickChips)
        {
            var btn = new SimpleButton
            {
                Text = label,
                Height = 32,
                AutoSize = true,
                Margin = new Padding(0, 0, 8, 6),
                ToolTip = cmd
            };
            AtelierTheme.StyleGhostButton(btn);
            btn.Appearance.Font = AtelierTheme.FontGridBold;
            btn.Click += async (_, _) => await RunQuickCommandAsync(cmd);
            chipFlow.Controls.Add(btn);
        }

        void UpdateChipFlowHeight()
        {
            if (chipFlow.IsDisposed || chipFlow.Width <= 0 || chipFlow.Controls.Count == 0)
                return;
            int maxBottom = 0;
            foreach (Control c in chipFlow.Controls)
                maxBottom = Math.Max(maxBottom, c.Bottom + c.Margin.Bottom);
            var target = Math.Max(52, maxBottom + chipFlow.Padding.Bottom);
            if (chipFlow.Height != target)
                chipFlow.Height = target;
        }
        chipFlow.Layout += (_, _) => UpdateChipFlowHeight();
        chatCard.Resize += (_, _) => UpdateChipFlowHeight();
        Load += (_, _) => UpdateChipFlowHeight();

        var chatContainer = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(4) };
        AtelierTheme.StyleCard(chatContainer, AtelierTheme.SurfaceWhite, Color.FromArgb(46, 39, 28));

        _chatControl = new AIChatControl
        {
            Dock = DockStyle.Fill,
            UseStreaming = DefaultBoolean.True,
            BackColor = AtelierTheme.SurfaceWhite,
            ForeColor = AtelierTheme.InkPrimary
        };
        _chatControl.Initialized += (_, _) =>
        {
            var greeting = NisaPromptBuilder.GetTurkishTimeGreeting(DateTime.Now);
            _chatControl.LoadMessages(new[]
            {
                new BlazorChatMessage(
                    ChatRole.Assistant,
                    $"{greeting} {_options.OwnerDisplayName}, ben NİSA. Gürsoy Kuyumculuk için hazırım — nasıl yardımcı olabilirim?")
            });
        };
        chatContainer.Controls.Add(_chatControl);

        chatCard.Controls.Add(chatContainer);
        chatCard.Controls.Add(chipFlow);
        split.Panel1.Controls.Add(chatCard);

        // ================= RIGHT: Clean Concierge Rail =================
        var rail = new PanelControl { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder };
        rail.Appearance.BackColor = AtelierTheme.Canvas;
        rail.Appearance.Options.UseBackColor = true;

        // 1. Voice Concierge Orb Card
        var orbCard = new PanelControl { Dock = DockStyle.Top, Height = 236, Padding = new Padding(16) };
        AtelierTheme.StyleCard(orbCard, AtelierTheme.SurfaceWhite, AtelierTheme.BorderGold);

        var orbHost = new PanelControl { Dock = DockStyle.Top, Height = 128, BorderStyle = BorderStyles.NoBorder };
        orbHost.Appearance.BackColor = AtelierTheme.SurfaceWhite;
        orbHost.Appearance.Options.UseBackColor = true;

        _orb = new JarvisOrbControl { Size = new Size(124, 124) };
        _orb.OrbClicked += async () => await _voiceService.ToggleListeningAsync();
        orbHost.Controls.Add(_orb);
        orbHost.Resize += (_, _) =>
        {
            _orb.Left = Math.Max(0, (orbHost.Width - _orb.Width) / 2);
            _orb.Top = Math.Max(0, (orbHost.Height - _orb.Height) / 2);
        };

        _orbHintLbl = new LabelControl
        {
            Text = GetDefaultOrbHint(),
            Dock = DockStyle.Top,
            Height = 30,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _orbHintLbl.Appearance.ForeColor = AtelierTheme.InkSecondary;
        _orbHintLbl.Appearance.Font = AtelierTheme.FontNavRegular;
        _orbHintLbl.Appearance.TextOptions.HAlignment = HorzAlignment.Center;
        _orbHintLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        _orbHintLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _orbHintLbl.Appearance.Options.UseForeColor = true;
        _orbHintLbl.Appearance.Options.UseFont = true;

        _talkBtn = new SimpleButton { Text = "NİSA ile Konuş", Dock = DockStyle.Bottom, Height = 40 };
        AtelierTheme.StyleGoldButton(_talkBtn);
        _talkBtn.Appearance.Font = AtelierTheme.FontHeaderBold;
        _talkBtn.Click += async (_, _) => await _voiceService.ToggleListeningAsync();

        orbCard.Controls.Add(_talkBtn);
        orbCard.Controls.Add(_orbHintLbl);
        orbCard.Controls.Add(orbHost);

        // 2. Live Store Snapshot Card (clickable tiles)
        var snapshotCard = new PanelControl { Dock = DockStyle.Top, Height = 198, Padding = new Padding(16, 12, 16, 12) };
        AtelierTheme.StyleCard(snapshotCard, AtelierTheme.SurfaceWhite, AtelierTheme.BorderSubtle);

        var snapStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 3,
            ColumnCount = 1,
            BackColor = AtelierTheme.SurfaceWhite
        };
        snapStack.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));
        snapStack.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));
        snapStack.RowStyles.Add(new RowStyle(SizeType.Percent, 33.33f));

        var (hasTile, hasVal) = CreateSnapshotTile("HAS ALTIN SATIŞ", "—", () => RunQuickCommandAsync("Tüm kurları oku"));
        var (turnTile, turnVal) = CreateSnapshotTile("BUGÜNKÜ CİRO", "—", () => RunQuickCommandAsync("Bugün ne kadar kâr ettik"));
        var (alertTile, alertVal) = CreateSnapshotTile("DİKKAT GEREKENLER", "—", () => RunQuickCommandAsync("Günaydın NİSA, günün özeti"));
        _hasPriceVal = hasVal;
        _todayTurnoverVal = turnVal;
        _alertsVal = alertVal;

        snapStack.Controls.Add(hasTile, 0, 0);
        snapStack.Controls.Add(turnTile, 0, 1);
        snapStack.Controls.Add(alertTile, 0, 2);

        snapshotCard.Controls.Add(snapStack);
        snapshotCard.Controls.Add(AtelierTheme.CreateSectionTitle("Canlı Mağaza Özeti"));

        // 3. Example Prompts Card
        var examplesCard = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 14) };
        AtelierTheme.StyleCard(examplesCard, AtelierTheme.SurfaceWhite, AtelierTheme.BorderSubtle);

        var exStack = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 4,
            ColumnCount = 1,
            BackColor = AtelierTheme.SurfaceWhite
        };
        var examples = new[]
        {
            "100 bin liraya kaç çeyrek alınır?",
            "20 gr burma ekleyip kuru kilitle",
            "Mehmet Karahan'ın bakiyesi ne?",
            "20 gr burmada en fazla ne kadar indirim yapabilirim?"
        };
        for (int i = 0; i < examples.Length; i++)
        {
            exStack.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
            var cmd = examples[i];
            var exBtn = new SimpleButton
            {
                Text = cmd,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 3, 0, 3),
                ToolTip = "Örnek komutu panoya kopyalar; sohbet kutusuna Ctrl+V ile yapıştırıp düzenleyerek gönderebilirsiniz."
            };
            AtelierTheme.StyleGhostButton(exBtn);
            exBtn.Appearance.Font = AtelierTheme.FontNavRegular;
            exBtn.Appearance.TextOptions.HAlignment = HorzAlignment.Near;
            exBtn.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
            exBtn.Click += async (_, _) => await StageExamplePromptAsync(cmd);
            exStack.Controls.Add(exBtn, 0, i);
        }

        examplesCard.Controls.Add(exStack);
        examplesCard.Controls.Add(AtelierTheme.CreateSectionTitle("Örnek Sorular (Tıkla → Kopyala)"));

        rail.Controls.Add(examplesCard);
        rail.Controls.Add(CreateCanvasSpacer(DockStyle.Top, 10));
        rail.Controls.Add(snapshotCard);
        rail.Controls.Add(CreateCanvasSpacer(DockStyle.Top, 10));
        rail.Controls.Add(orbCard);

        split.Panel2.Controls.Add(rail);

        Controls.Add(split);
        Controls.Add(CreateCanvasSpacer(DockStyle.Top, 10));
        Controls.Add(header);

        _voiceService.StateChanged += HandleVoiceStateChanged;
        _voiceService.AudioLevelChanged += HandleAudioLevelChanged;
        _rateService.OnRatesUpdated += HandleRatesUpdated;
        Load += async (_, _) => await RefreshDataAsync();
    }

    private static (PanelControl Tile, LabelControl ValueLabel) CreateSnapshotTile(string caption, string initialValue, Func<Task> onClick)
    {
        var tile = new PanelControl { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 3, 0, 3), Cursor = Cursors.Hand };
        AtelierTheme.StyleCard(tile, AtelierTheme.SurfaceSoft, AtelierTheme.BorderSubtle);

        var capLbl = new LabelControl
        {
            Text = caption,
            Dock = DockStyle.Top,
            Height = 14,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            Cursor = Cursors.Hand
        };
        capLbl.Appearance.ForeColor = AtelierTheme.InkSecondary;
        capLbl.Appearance.Font = FontMetricTitle;
        capLbl.Appearance.Options.UseForeColor = true;
        capLbl.Appearance.Options.UseFont = true;

        var valLbl = new LabelControl
        {
            Text = initialValue,
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            Cursor = Cursors.Hand
        };
        valLbl.Appearance.ForeColor = AtelierTheme.GoldHover;
        valLbl.Appearance.Font = FontMetricValue;
        valLbl.Appearance.TextOptions.VAlignment = VertAlignment.Center;
        valLbl.Appearance.TextOptions.Trimming = Trimming.EllipsisCharacter;
        valLbl.Appearance.Options.UseForeColor = true;
        valLbl.Appearance.Options.UseFont = true;

        EventHandler handler = async (_, _) => await onClick();
        tile.Click += handler;
        capLbl.Click += handler;
        valLbl.Click += handler;

        tile.Controls.Add(valLbl);
        tile.Controls.Add(capLbl);
        return (tile, valLbl);
    }

    private static PanelControl CreateCanvasSpacer(DockStyle dock, int height)
    {
        var spacer = new PanelControl { Dock = dock, Height = height, BorderStyle = BorderStyles.NoBorder };
        spacer.Appearance.BackColor = AtelierTheme.Canvas;
        spacer.Appearance.Options.UseBackColor = true;
        return spacer;
    }

    private void HandleRatesUpdated()
    {
        AtelierTheme.SafeInvokeAsync(this, RefreshSnapshotAsync);
    }

    private string GetDefaultOrbHint() =>
        _voiceService.WakeWordEnabled
            ? "Konuşmak için dokunun veya \"Hey Nisa\" deyin"
            : "Konuşmak için mikrofona veya küreye dokunun";

    private void HandleVoiceStateChanged(JarvisVoiceState state, string statusText)
    {
        AtelierTheme.SafeInvokeAsync(this, () =>
        {
            _orb.SetState(state);
            bool isError = !string.IsNullOrWhiteSpace(statusText)
                && (statusText.Contains("bulunamadı", StringComparison.OrdinalIgnoreCase)
                    || statusText.Contains("hata", StringComparison.OrdinalIgnoreCase)
                    || statusText.Contains("yüklenemedi", StringComparison.OrdinalIgnoreCase)
                    || statusText.Contains("başlatılamadı", StringComparison.OrdinalIgnoreCase)
                    || statusText.Contains("algılanamadı", StringComparison.OrdinalIgnoreCase)
                    || statusText.Contains("algılanmadı", StringComparison.OrdinalIgnoreCase)
                    || statusText.Contains("anlaşılamadı", StringComparison.OrdinalIgnoreCase)
                    || statusText.Contains("başarısız", StringComparison.OrdinalIgnoreCase));

            if (isError)
            {
                var shortText = statusText.Length > 64 ? statusText[..61] + "..." : statusText;
                _statusBadge.Text = "Ses Uyarısı";
                _statusBadge.Appearance.ForeColor = AtelierTheme.Warning;
                _orbHintLbl.Text = shortText;
                _orbHintLbl.ToolTip = statusText;
                _orbHintLbl.Appearance.ForeColor = AtelierTheme.Warning;
            }
            else
            {
                _statusBadge.Text = state switch
                {
                    JarvisVoiceState.Listening => "Dinliyor...",
                    JarvisVoiceState.Thinking => "Yanıtlıyor...",
                    JarvisVoiceState.Speaking => "Konuşuyor...",
                    JarvisVoiceState.DownloadingModel => "Hazırlanıyor...",
                    _ => "Hazır"
                };
                _statusBadge.Appearance.ForeColor = state switch
                {
                    JarvisVoiceState.Listening => AtelierTheme.GoldHover,
                    JarvisVoiceState.Speaking => AtelierTheme.GoldHover,
                    JarvisVoiceState.Thinking => AtelierTheme.Warning,
                    _ => AtelierTheme.Success
                };
                _orbHintLbl.Text = state switch
                {
                    JarvisVoiceState.Listening => "Sizi dinliyorum...",
                    JarvisVoiceState.Speaking => "Sesli yanıt veriliyor",
                    JarvisVoiceState.Thinking => "İşleminiz hazırlanıyor",
                    _ => GetDefaultOrbHint()
                };
                _orbHintLbl.ToolTip = string.Empty;
                _orbHintLbl.Appearance.ForeColor = AtelierTheme.InkSecondary;
            }

            _talkBtn.Text = state switch
            {
                JarvisVoiceState.Listening => "Dinlemeyi Durdur",
                JarvisVoiceState.Speaking => "Sözü Kes ve Konuş",
                _ => "NİSA ile Konuş"
            };
            return Task.CompletedTask;
        });
    }

    private void HandleAudioLevelChanged(float level)
    {
        AtelierTheme.SafeInvokeAsync(this, () =>
        {
            _orb.SetAudioLevel(level);
            return Task.CompletedTask;
        });
    }

    private async Task StageExamplePromptAsync(string prompt)
    {
        if (IsDisposed || Disposing)
            return;

        bool copied = false;
        try
        {
            Clipboard.SetText(prompt);
            copied = true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AiStudioView.StageExamplePromptAsync] Clipboard copy failed: {ex.Message}");
        }

        if (!_orbHintLbl.IsDisposed && !_orbHintLbl.Disposing)
        {
            if (copied)
            {
                _orbHintLbl.Text = "Örnek komut kopyalandı — Ctrl+V ile yapıştırın";
                _orbHintLbl.Appearance.ForeColor = AtelierTheme.GoldHover;
            }
            else
            {
                _orbHintLbl.Text = "Panoya kopyalanamadı — metni elle kopyalayın";
                _orbHintLbl.Appearance.ForeColor = AtelierTheme.Warning;
            }
        }

        var message = copied
            ? $"### Komut Hazırlandı\n- Doğrudan işlem yapılmadı. Panoya kopyalanan komutu sohbet kutusuna **Ctrl+V** ile yapıştırıp gönderebilirsiniz:\n\n`{prompt}`"
            : $"### Komut Hazırlandı\n- Panoya kopyalanamadı — metni elle kopyalayın:\n\n`{prompt}`";

        await AppendJarvisInteractionAsync(
            $"Örnek komut seçildi: {prompt}",
            message);
    }

    private async Task RunQuickCommandAsync(string prompt)
    {
        if (_isBusy || IsDisposed || Disposing)
            return;
        _isBusy = true;
        try
        {
            var result = await _dispatcher.ExecuteAsync(prompt);
            if (IsDisposed || Disposing)
                return;
            await AppendJarvisInteractionAsync(prompt, result.DisplayMarkdown);
            if (!IsDisposed && !Disposing && _voiceService.VoiceReplyEnabled)
                _ = _voiceService.SpeakAsync(result.SpokenText, openFollowUpWindow: result.KeepListening);
        }
        catch (Exception ex)
        {
            if (IsDisposed || Disposing)
                return;
            if (!_statusBadge.IsDisposed && !_statusBadge.Disposing)
            {
                _statusBadge.Text = "İşlem Hatası";
                _statusBadge.Appearance.ForeColor = AtelierTheme.Danger;
            }
            await AppendJarvisInteractionAsync(
                prompt,
                $"### NİSA Bilgilendirme\n- İşlem tamamlanamadı: {ex.Message}");
        }
        finally
        {
            if (!IsDisposed && !Disposing)
                _isBusy = false;
        }
    }

    public async Task AppendJarvisInteractionAsync(string userTranscript, string jarvisReply)
    {
        if (IsDisposed || Disposing)
            return;
        try
        {
            if (!_chatControl.IsDisposed && !_chatControl.Disposing)
            {
                var current = _chatControl.SaveMessages()?.ToList() ?? new List<BlazorChatMessage>();
                current.Add(new BlazorChatMessage(ChatRole.User, userTranscript));
                current.Add(new BlazorChatMessage(ChatRole.Assistant, jarvisReply));
                _chatControl.LoadMessages(current);
            }
        }
        catch
        {
            // Ignore if chat view isn't initialized yet
        }
        if (IsDisposed || Disposing)
            return;
        await RefreshSnapshotAsync();
    }

    public async Task RefreshDataAsync()
    {
        if (IsDisposed || Disposing)
            return;
        _muteBtn.Text = _voiceService.VoiceReplyEnabled ? "Ses: Açık" : "Ses: Kapalı";
        _orb.SetState(_voiceService.State);
        if (_voiceService.State is JarvisVoiceState.Idle or JarvisVoiceState.StandbyWakeWord)
            _orbHintLbl.Text = GetDefaultOrbHint();
        await RefreshSnapshotAsync();
    }

    private async Task RefreshSnapshotAsync()
    {
        if (IsDisposed || Disposing)
            return;
        try
        {
            var has = await _rateService.GetRateAsync("HAS");
            if (IsDisposed || Disposing)
                return;
            _hasPriceVal.Text = has is not null ? $"{has.SellPrice:N2} ₺ / gr" : "—";

            await using var db = await _dbFactory.CreateDbContextAsync();
            var rawTodayTxs = await db.SaleTransactions.AsNoTracking()
                .Where(t => t.CreatedAt >= DateTime.Today)
                .ToListAsync();
            var voidedReceipts = (await db.SaleTransactions.AsNoTracking()
                .Where(t => t.ReceiptNo.StartsWith("IPT-"))
                .Select(t => t.ReceiptNo)
                .ToListAsync())
                .Where(no => no.Length > 4)
                .Select(no => no[4..])
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var todayTxs = rawTodayTxs
                .Where(t => string.IsNullOrEmpty(t.ReceiptNo) ||
                            (!t.ReceiptNo.StartsWith("IPT-", StringComparison.OrdinalIgnoreCase) &&
                             !voidedReceipts.Contains(t.ReceiptNo)))
                .ToList();
            if (IsDisposed || Disposing)
                return;

            var turnover = todayTxs.Sum(t => Math.Abs(t.TotalTl));
            _todayTurnoverVal.Text = $"{turnover:N0} ₺ · {todayTxs.Count} işlem";

            var lowCount = await db.Products.AsNoTracking()
                .CountAsync(p => p.IsActive && p.StockQuantity <= p.CriticalStockLevel);
            var dueCount = await db.CustodialOrders.AsNoTracking()
                .CountAsync(o => o.Status != CustodialStatus.TeslimEdildi && o.DueDate.Date <= DateTime.Today.AddDays(1));
            if (IsDisposed || Disposing)
                return;

            _alertsVal.Text = $"{lowCount} kritik stok · {dueCount} emanet";
            _alertsVal.Appearance.ForeColor = (lowCount > 0 || dueCount > 0) ? AtelierTheme.Warning : AtelierTheme.Success;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AiStudioView.RefreshSnapshotAsync] {ex.Message}");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _voiceService.StateChanged -= HandleVoiceStateChanged;
            _voiceService.AudioLevelChanged -= HandleAudioLevelChanged;
            _rateService.OnRatesUpdated -= HandleRatesUpdated;
        }
        base.Dispose(disposing);
    }
}
