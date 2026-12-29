using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.AI;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Core.OpenNisa.Agents;
using KuyumcuAI.Core.OpenNisa.Learning;
using KuyumcuAI.Core.OpenNisa.Memory;
using KuyumcuAI.Core.OpenNisa.Skills;
using KuyumcuAI.Desktop.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumcuAI.Desktop.Services;

public record JarvisActionResult(string DisplayMarkdown, string SpokenText, bool ExecutedAction, bool KeepListening = true);

/// <summary>
/// OpenNİSA ReAct action orchestrator (OpenJarvis Agents + Tools + Working Memory + Skills + Trace Optimizer).
/// Produces structured OpenJarvis-style responses with proactive next-step suggestions and trace metadata.
/// </summary>
public sealed class JarvisActionDispatcher
{
    private readonly IServiceProvider _sp;
    private readonly IDbContextFactory<KuyumcuDbContext> _dbFactory;
    private readonly TurkishJewelryCommandParser _parser;
    private readonly LiveRateService _rateService;
    private readonly HedgeAnalyzer _hedgeAnalyzer;
    private readonly NisaWorkingMemory _workingMemory;
    private readonly NisaSkillCatalog _skills;
    private readonly NisaTraceOptimizer _optimizer;
    private readonly NisaMonitorOperative _monitor;
    private readonly IChatClient _chatClient;
    private static readonly TimeSpan PendingDiscountTtl = TimeSpan.FromSeconds(45);
    private readonly object _pendingLock = new();
    private decimal? _pendingDiscountTl;
    private long _pendingDiscountSetAt;
    private MainForm? _mainForm;

    public JarvisActionDispatcher(IServiceProvider sp)
    {
        _sp = sp;
        _dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
        _parser = sp.GetRequiredService<TurkishJewelryCommandParser>();
        _rateService = sp.GetRequiredService<LiveRateService>();
        _hedgeAnalyzer = sp.GetRequiredService<HedgeAnalyzer>();
        _workingMemory = sp.GetRequiredService<NisaWorkingMemory>();
        _skills = sp.GetRequiredService<NisaSkillCatalog>();
        _optimizer = sp.GetRequiredService<NisaTraceOptimizer>();
        _monitor = sp.GetRequiredService<NisaMonitorOperative>();
        _chatClient = sp.GetRequiredService<IChatClient>();
    }

    public void AttachMainForm(MainForm mainForm)
    {
        _mainForm = mainForm;
    }

    public static IReadOnlyList<string> SplitCompoundCommand(string rawCommand) =>
        NisaCommandHelper.SplitCompoundCommand(rawCommand);

    public async Task<JarvisActionResult> ExecuteAsync(string rawCommand, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var command = rawCommand.Trim();
        if (string.IsNullOrWhiteSpace(command))
            return new JarvisActionResult("Komut boş.", "Efendim, bir komut duymadım.", false, KeepListening: false);

        // Strip optional wake phrase if user said "Hey Nisa ..." directly
        var (triggered, stripped) = JarvisVoiceService.ExtractWakeWordCommand(command);
        if (triggered && !string.IsNullOrWhiteSpace(stripped))
            command = stripped;

        // OpenNİSA Memory: resolve Turkish pronouns ("onun bakiyesi", "onu sepete ekle")
        var resolvedCommand = _workingMemory.ResolveCoreferences(command);

        JarvisActionResult finalResult;
        string engineUsed = "OpenNISA-FastPath";
        string actionLabel = "SingleCommand";
        string? nextSuggestion = null;
        string? customerCtx = null;
        string? productCtx = null;
        bool succeeded = true;

        try
        {
            var steps = SplitCompoundCommand(resolvedCommand);
            if (steps.Count <= 1)
            {
                var stepOut = await ExecuteSingleStepAsync(resolvedCommand, ct);
                finalResult = stepOut.Result;
                engineUsed = stepOut.Engine;
                actionLabel = stepOut.ActionName;
                nextSuggestion = stepOut.Suggestion;
                customerCtx = stepOut.CustomerName;
                productCtx = stepOut.ProductQuery;
            }
            else
            {
                var mdSb = new StringBuilder();
                mdSb.AppendLine($"### OpenNİSA Çok Adımlı İşlem ({steps.Count} adım)");
                var spokenParts = new List<string>();
                bool anyAction = false;
                bool keepListening = true;
                var actionNames = new List<string>();

                foreach (var step in steps)
                {
                    try
                    {
                        var stepOut = await ExecuteSingleStepAsync(step, ct);
                        anyAction |= stepOut.Result.ExecutedAction;
                        keepListening &= stepOut.Result.KeepListening;
                        actionNames.Add(stepOut.ActionName);
                        mdSb.AppendLine($"- **{step}:** {stepOut.Result.SpokenText}");
                        spokenParts.Add(stepOut.Result.SpokenText);
                        if (stepOut.Engine == "OpenNISA-HybridLLM")
                            engineUsed = "OpenNISA-HybridLLM";
                        if (!string.IsNullOrWhiteSpace(stepOut.CustomerName)) customerCtx = stepOut.CustomerName;
                        if (!string.IsNullOrWhiteSpace(stepOut.ProductQuery)) productCtx = stepOut.ProductQuery;
                        if (!string.IsNullOrWhiteSpace(stepOut.Suggestion)) nextSuggestion = stepOut.Suggestion;
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception stepEx)
                    {
                        succeeded = false;
                        actionNames.Add("StepError");
                        mdSb.AppendLine($"- **{step}:** Bu adım tamamlanamadı efendim ({stepEx.Message}).");
                        spokenParts.Add("Bu adım tamamlanamadı efendim.");
                    }
                }

                actionLabel = $"MultiStep({string.Join("+", actionNames.Take(4))})";
                finalResult = new JarvisActionResult(
                    mdSb.ToString().TrimEnd(),
                    string.Join(" ", spokenParts.Take(3)),
                    anyAction,
                    keepListening);
            }
        }
        catch (Exception ex)
        {
            succeeded = false;
            actionLabel = "Error";
            finalResult = new JarvisActionResult(
                $"### NİSA Bilgilendirme\n- İşlem sırasında bir sorun oluştu: {ex.Message}",
                "Efendim, işlem sırasında bir sorun oluştu. Lütfen tekrar deneyin.",
                false,
                KeepListening: false);
        }

        sw.Stop();

        // Clean user-friendly response with optional proactive next-step suggestion (no technical trace clutter)
        var formattedMd = new StringBuilder();
        formattedMd.AppendLine(finalResult.DisplayMarkdown);
        if (!string.IsNullOrWhiteSpace(nextSuggestion) && finalResult.KeepListening)
            formattedMd.AppendLine($"\n> **Öneri:** {nextSuggestion}");

        finalResult = finalResult with { DisplayMarkdown = formattedMd.ToString().TrimEnd() };

        // Update rolling Working Memory
        _workingMemory.RecordTurn(
            command,
            finalResult.SpokenText,
            actionLabel,
            customerName: customerCtx,
            productQuery: productCtx);

        // Persist trace for Trace Optimizer (avoid duplicating CorrectionLearned already saved by AutonomousMemoryService)
        if (!string.Equals(actionLabel, "CorrectionLearned", StringComparison.Ordinal))
        {
            try
            {
                using var scope = _sp.CreateScope();
                var memory = scope.ServiceProvider.GetRequiredService<AutonomousMemoryService>();
                await memory.RecordInteractionTraceAsync(command, actionLabel, engineUsed, sw.ElapsedMilliseconds, succeeded, ct: ct);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[JarvisActionDispatcher] Trace persistence failed: {ex.Message}");
            }
        }

        return finalResult;
    }

    private sealed record StepOutcome(
        JarvisActionResult Result,
        string Engine,
        string ActionName,
        string? Suggestion = null,
        string? CustomerName = null,
        string? ProductQuery = null);

    private StepOutcome SkillDisabled(string skillLabel)
    {
        const string msg = "Bu işlem şu an kullanılamıyor.";
        return new StepOutcome(
            new JarvisActionResult($"### Bilgilendirme\n- {msg}", msg, false),
            "OpenNISA-Gate",
            "SkillDisabled");
    }

    private async Task<StepOutcome> ExecuteSingleStepAsync(string command, CancellationToken ct)
    {
        var norm = TurkishJewelryCommandParser.NormalizeTurkish(command);

        // 0a. Pending voice/text discount confirmation (45s TTL)
        if (TryTakePendingDiscount(out var pendingDiscountTl))
        {
            if (IsStandaloneConfirm(norm))
            {
                if (_mainForm is null)
                    return new StepOutcome(
                        new JarvisActionResult("### Bilgilendirme\n- Kasa ekranı hazır değil.", "Kasa ekranı hazır değil efendim.", false),
                        "OpenNISA-Gate",
                        "SetDiscountUnavailable");
                if (!_skills.IsToolEnabled("set_discount")) return SkillDisabled("Kasa & Takas Operasyonları");
                var pos = await _mainForm.EnsurePosViewAsync();
                pos.SetDiscountFromJarvis(pendingDiscountTl);
                return new StepOutcome(Ok($"Sepete {pendingDiscountTl:N0} lira iskonto uyguladım efendim."), "OpenNISA-Tool", "SetDiscountConfirmed");
            }
            if (IsStandaloneCancel(norm))
            {
                const string cancelMsg = "Bekleyen iskonto isteği iptal edildi efendim.";
                return new StepOutcome(
                    new JarvisActionResult($"### İskonto İptal Edildi\n- {cancelMsg}", cancelMsg, false),
                    "OpenNISA-Gate",
                    "SetDiscountCancelled");
            }
        }

        // 0. Polite stop / close conversation triggers
        if (IsDismissCommand(norm))
            return new StepOutcome(
                new JarvisActionResult("### Gürsoy NİSA\n- Rica ederim, ihtiyacınız olduğunda \"Hey Nisa\" demeniz yeterli.", "Rica ederim, ihtiyacınız olduğunda Hey Nisa demeniz yeterli.", false, KeepListening: false),
                "OpenNISA-FastPath",
                "Dismiss");

        // 1. Self-learning correction & preference from natural speech/text
        using (var scope = _sp.CreateScope())
        {
            var memory = scope.ServiceProvider.GetRequiredService<AutonomousMemoryService>();
            var corrected = await memory.TryLearnCorrectionFromUtteranceAsync(command, ct);
            if (corrected.Learned)
                return new StepOutcome(
                    new JarvisActionResult($"### Otonom Hafıza Düzeltildi\n{corrected.Confirmation}", corrected.Confirmation, true),
                    "OpenNISA-Memory",
                    "CorrectionLearned",
                    "İsterseniz aynı ürünü güncel işçilikle sepete ekleyebilirim.");

            var learned = await memory.TryLearnPreferenceFromUtteranceAsync(command, ct);
            if (learned.Learned)
                return new StepOutcome(
                    new JarvisActionResult($"### Otonom Hafıza Güncellendi\n{learned.Confirmation}", learned.Confirmation, true),
                    "OpenNISA-Memory",
                    "PreferenceLearned",
                    "Bu tercihin kalıcı olarak uygulanıp uygulanmadığını bir satış komutuyla deneyebilirsiniz.");
        }

        // 2. OpenJarvis Learning: Trace Optimization on command
        if (norm.Contains("kendini optimize") || norm.Contains("izleri optimize") || norm.Contains("hafizayi optimize") || norm.Contains("trace optimize"))
        {
            var report = await _optimizer.OptimizeFromTracesAsync(_dbFactory, ct);
            return new StepOutcome(
                new JarvisActionResult($"### OpenNİSA Trace Optimizasyonu\n- {report.Summary}", report.Summary, true),
                "OpenNISA-Optimizer",
                "OptimizeTraces",
                "İsterseniz günün brifingini de alabilirim.");
        }

        // 3. OpenJarvis Monitor Operative: Instant Risk Scan
        if (norm.Contains("riskleri tara") || norm.Contains("gozcu raporu") || norm.Contains("gozcu tara") || norm.Contains("magazayi tara"))
        {
            if (!_skills.IsToolEnabled("monitor_scan")) return SkillDisabled("Canlı Kur & Has Riski");
            var alerts = await _monitor.EvaluateStoreRisksAsync(bypassCooldown: true, ct: ct);
            if (alerts.Count == 0)
                return new StepOutcome(
                    new JarvisActionResult("### 7/24 Gözcü Raporu\n- Şu an kritik bir risk uyarısı bulunmuyor.", "Mağazada şu an kritik bir risk uyarısı görünmüyor efendim.", false),
                    "OpenNISA-Operative",
                    "MonitorScan");

            var sb = new StringBuilder();
            sb.AppendLine($"### 7/24 Gözcü Raporu ({alerts.Count} uyarı)");
            foreach (var a in alerts)
                sb.AppendLine($"- **[{a.Severity}] {a.Category}:** {a.Message}");
            var spoken = $"Gözcü taramasında {alerts.Count} uyarı bulundu: {alerts[0].Message}";
            return new StepOutcome(
                new JarvisActionResult(sb.ToString().TrimEnd(), spoken, false),
                "OpenNISA-Operative",
                "MonitorScan",
                "Kritik stokları veya emanetleri açmamı ister misiniz?");
        }

        // 4. OpenJarvis Tool: Morning / Daily Briefing
        if (norm.Contains("gunaydin") || norm.Contains("gunun ozeti") || norm.Contains("sabah brifing") || norm.Contains("durum raporu") || norm.Contains("brifing"))
        {
            if (!_skills.IsToolEnabled("morning_briefing")) return SkillDisabled("Canlı Kur & Has Riski");
            return new StepOutcome(
                await BuildMorningBriefingAsync(ct),
                "OpenNISA-Tool",
                "MorningBriefing",
                "Kritik stokları listelememi veya müşteri ekranını açmamı ister misiniz?");
        }

        // 5. Customer Display & Screen Navigation
        if (_mainForm is not null && (norm.Contains("musteri ekran") || norm.Contains("ikinci ekran") || norm.Contains("kur pano")))
        {
            if (!_skills.IsToolEnabled("open_customer_display")) return SkillDisabled("Ekran & Müşteri Panosu");
            _mainForm.OpenCustomerDisplayFromJarvis();
            const string msg = "Müşteri canlı kur ekranı açıldı efendim.";
            return new StepOutcome(
                new JarvisActionResult($"### Ekran İşlemi\n{msg}", msg, true),
                "OpenNISA-Tool",
                "OpenCustomerDisplay",
                "İsterseniz satış kasasına dönüp sepete ürün ekleyebilirim.");
        }

        if (_mainForm is not null && ContainsOpenVerb(norm))
        {
            if (!_skills.IsToolEnabled("open_screen")) return SkillDisabled("Ekran & Müşteri Panosu");
            if (norm.Contains("stok") || norm.Contains("urun"))
            {
                await _mainForm.NavigateToAsync("inventory");
                return new StepOutcome(Ok("Ürün ve stok kataloğunu açtım efendim."), "OpenNISA-Tool", "NavInventory");
            }
            if (norm.Contains("cari") || norm.Contains("toptanci") || norm.Contains("musteri"))
            {
                await _mainForm.NavigateToAsync("accounts");
                return new StepOutcome(Ok("Müşteri ve toptancı carilerini açtım efendim."), "OpenNISA-Tool", "NavAccounts");
            }
            if (norm.Contains("emanet") || norm.Contains("tamir") || norm.Contains("atolye"))
            {
                await _mainForm.NavigateToAsync("custodial");
                return new StepOutcome(Ok("Emanet ve tamir takibi ekranını açtım efendim."), "OpenNISA-Tool", "NavCustodial");
            }
            if (norm.Contains("ozet") || norm.Contains("dashboard") || norm.Contains("risk"))
            {
                await _mainForm.NavigateToAsync("dashboard");
                return new StepOutcome(Ok("Günlük özet ve has riski panelini açtım efendim."), "OpenNISA-Tool", "NavDashboard");
            }
            if (norm.Contains("rapor") || norm.Contains("gun sonu") || norm.Contains("sertifika") || norm.Contains("fis"))
            {
                await _mainForm.NavigateToAsync("reports");
                return new StepOutcome(Ok("Fiş, sertifika ve gün sonu raporlarını açtım efendim."), "OpenNISA-Tool", "NavReports");
            }
            if (norm.Contains("kasa") || norm.Contains("satis ekran") || norm.Contains("vitrin"))
            {
                await _mainForm.NavigateToAsync("pos");
                return new StepOutcome(Ok("Altın satış ve takas kasasını açtım efendim."), "OpenNISA-Tool", "NavPos");
            }
        }

        // 6. OpenJarvis Tools: Direct POS Controls
        if (_mainForm is not null)
        {
            if (norm.Contains("kur kilidini ac") || norm.Contains("kilidi kaldir") || norm.Contains("kuru ac"))
            {
                if (!_skills.IsToolEnabled("lock_rate")) return SkillDisabled("Kasa & Takas Operasyonları");
                var pos = await _mainForm.EnsurePosViewAsync();
                await pos.SetRateLockFromJarvisAsync(false);
                return new StepOutcome(Ok("Kur kilidini kaldırdım efendim; canlı piyasa kurları tekrar aktif."), "OpenNISA-Tool", "UnlockRate");
            }
            if (norm.Contains("kuru kilitle") || norm.Contains("kur kilitle") || norm.Contains("fiyatlari kilitle"))
            {
                if (!_skills.IsToolEnabled("lock_rate")) return SkillDisabled("Kasa & Takas Operasyonları");
                var pos = await _mainForm.EnsurePosViewAsync();
                var lockedRate = await pos.SetRateLockFromJarvisAsync(true);
                return new StepOutcome(
                    Ok($"Kuru {lockedRate:N0} lira seviyesinden kilitledim efendim."),
                    "OpenNISA-Tool",
                    "LockRate",
                    "İsterseniz sepete yeni ürün ekleyebilir veya müşteri ekranını açabilirim.");
            }
            if (norm.Contains("bekleyen sepet") || norm.Contains("bekleyeni cagir") || norm.Contains("sepeti geri getir"))
            {
                if (!_skills.IsToolEnabled("hold_cart")) return SkillDisabled("Kasa & Takas Operasyonları");
                var pos = await _mainForm.EnsurePosViewAsync();
                var msg = pos.HoldOrRestoreCartFromJarvis(hold: false);
                return new StepOutcome(Ok(msg), "OpenNISA-Tool", "RestoreCart");
            }
            if (norm.Contains("sepeti beklet") || norm.Contains("sepeti park et") || norm.Contains("beklemeye al"))
            {
                if (!_skills.IsToolEnabled("hold_cart")) return SkillDisabled("Kasa & Takas Operasyonları");
                var pos = await _mainForm.EnsurePosViewAsync();
                var msg = pos.HoldOrRestoreCartFromJarvis(hold: true);
                return new StepOutcome(Ok(msg), "OpenNISA-Tool", "HoldCart");
            }
            if (norm.Contains("sepeti temizle") || norm.Contains("sepeti bosalt") || norm.Contains("sepeti sifirla"))
            {
                if (!_skills.IsToolEnabled("clear_cart")) return SkillDisabled("Kasa & Takas Operasyonları");
                if (!HasDestructiveConfirmation(norm))
                {
                    const string confirmMsg = "Sepeti temizlemek için 'sepeti temizle onayla' diyebilirsiniz.";
                    return new StepOutcome(
                        new JarvisActionResult($"### Onay Gerekli\n- {confirmMsg}", confirmMsg, false),
                        "OpenNISA-Gate",
                        "ClearCartNeedsConfirm");
                }
                var pos = await _mainForm.EnsurePosViewAsync();
                pos.ClearCartFromJarvis();
                return new StepOutcome(Ok("Aktif sepeti temizledim efendim."), "OpenNISA-Tool", "ClearCart");
            }
            if (norm.Contains("sepette ne var") || norm.Contains("sepet toplami") || norm.Contains("sepet durumu") || norm.Contains("sepet ozeti") || norm.Contains("aktif sepet"))
            {
                var pos = await _mainForm.EnsurePosViewAsync();
                var summaryText = pos.GetCartSummaryFromJarvis();
                var spoken = summaryText.Contains("boş", StringComparison.OrdinalIgnoreCase)
                    ? "Aktif sepet şu an boş."
                    : "Aktif sepet özetini ekrana getirdim.";
                return new StepOutcome(
                    new JarvisActionResult($"### Aktif Sepet Özeti\n{summaryText}", spoken, false),
                    "OpenNISA-Tool",
                    "CartSummary",
                    "İsterseniz sepeti bekletebilir veya teklifi kopyalayabilirsiniz.");
            }
            if ((norm.Contains("yeni musteri") || norm.Contains("musteri kayit") || norm.Contains("musteri olustur")) &&
                (norm.Contains("ekle") || norm.Contains("kaydet") || norm.Contains("ac") || norm.Contains("olustur")))
            {
                return new StepOutcome(
                    await QuickCreateCustomerAsync(command, ct),
                    "OpenNISA-Tool",
                    "QuickCreateCustomer",
                    "Bu müşteri için hemen sepete ürün ekleyebilirsiniz.");
            }
            if ((norm.Contains("en fazla") || norm.Contains("ne kadar") || norm.Contains("maksimum") || norm.Contains("tavan")) &&
                (norm.Contains("indirim") || norm.Contains("iskonto")))
            {
                return new StepOutcome(
                    await CalculateSafeDiscountCeilingAsync(command, ct),
                    "OpenNISA-Tool",
                    "DiscountAdvisor",
                    "Has değerinden zarar etmeden işçilik marjından indirim verebilirsiniz.");
            }
            if (norm.Contains("iskonto") || norm.Contains("indirim"))
            {
                if (!_skills.IsToolEnabled("set_discount")) return SkillDisabled("Kasa & Takas Operasyonları");
                if (TryExtractDiscountAmountTl(norm, out var amt, out var isPercentOnly))
                {
                    if (!HasDestructiveConfirmation(norm))
                    {
                        SetPendingDiscount(amt);
                        var confirmMsg = $"Sepete {amt:N0} lira iskonto uygulamak için 'evet', 'onayla' veya '{amt:N0} TL indirim onayla' diyebilirsiniz. İptal için 'hayır' veya 'iptal' deyin.";
                        return new StepOutcome(
                            new JarvisActionResult($"### Onay Gerekli\n- {confirmMsg}", confirmMsg, false),
                            "OpenNISA-Gate",
                            "SetDiscountNeedsConfirm");
                    }
                    var pos = await _mainForm.EnsurePosViewAsync();
                    pos.SetDiscountFromJarvis(amt);
                    return new StepOutcome(Ok($"Sepete {amt:N0} lira iskonto uyguladım efendim."), "OpenNISA-Tool", "SetDiscount");
                }
                if (isPercentOnly)
                {
                    const string pctMsg = "Yüzde oranı yerine lütfen TL tutarı belirtin efendim (örneğin \"500 TL indirim\").";
                    return new StepOutcome(
                        new JarvisActionResult($"### İskonto Bilgisi\n- {pctMsg}", pctMsg, false),
                        "OpenNISA-Tool",
                        "DiscountNeedsTl");
                }
            }
            if (norm.Contains("odeme") &&
                (norm.Contains("kart") || norm.Contains("pos") || norm.Contains("nakit") || norm.Contains("havale") || norm.Contains("eft") || norm.Contains("dolar") || norm.Contains("usd") || norm.Contains("parcali") || norm.Contains("cari")))
            {
                if (!_skills.IsToolEnabled("set_payment")) return SkillDisabled("Kasa & Takas Operasyonları");
                var pos = await _mainForm.EnsurePosViewAsync();
                var chosen = pos.SetPaymentMethodFromJarvis(norm);
                return new StepOutcome(Ok($"Ödeme şeklini {chosen} olarak güncelledim efendim."), "OpenNISA-Tool", "SetPaymentMethod");
            }
            if ((norm.Contains("musteri") || norm.Contains("cari")) && (norm.Contains("yap") || norm.Contains("sec") || norm.Contains("degistir")))
            {
                if (!_skills.IsToolEnabled("customer_balance")) return SkillDisabled("Cari, Emanet & Stok");
                var pos = await _mainForm.EnsurePosViewAsync();
                var msg = pos.SelectCustomerFromJarvis(norm);
                return new StepOutcome(Ok(msg), "OpenNISA-Tool", "SelectCustomer");
            }
            if (norm.Contains("son satir") || norm.Contains("son urun") || norm.Contains("son ekleneni"))
            {
                if (!HasDeleteVerb(norm))
                {
                    var posView = await _mainForm.EnsurePosViewAsync();
                    var summaryText = posView.GetCartSummaryFromJarvis();
                    var spoken = summaryText.Contains("boş", StringComparison.OrdinalIgnoreCase)
                        ? "Aktif sepet şu an boş."
                        : "Aktif sepet özetini ekrana getirdim; son satırı silmek için 'son satırı sil onayla' diyebilirsiniz.";
                    return new StepOutcome(
                        new JarvisActionResult($"### Aktif Sepet Özeti\n{summaryText}", spoken, false),
                        "OpenNISA-Tool",
                        "CartSummary");
                }
                if (!_skills.IsToolEnabled("clear_cart")) return SkillDisabled("Kasa & Takas Operasyonları");
                if (!HasDestructiveConfirmation(norm))
                {
                    const string confirmMsg = "Son satırı silmek için 'son satırı sil onayla' diyebilirsiniz.";
                    return new StepOutcome(
                        new JarvisActionResult($"### Onay Gerekli\n- {confirmMsg}", confirmMsg, false),
                        "OpenNISA-Gate",
                        "RemoveLastNeedsConfirm");
                }
                var pos = await _mainForm.EnsurePosViewAsync();
                var msg = pos.RemoveLastCartItemFromJarvis();
                return new StepOutcome(Ok(msg), "OpenNISA-Tool", "RemoveLastCartItem");
            }
            if (norm.Contains("teklifi kopyala") || norm.Contains("whatsapp teklifi") || norm.Contains("teklif kopyala"))
            {
                if (!_skills.IsToolEnabled("add_to_cart")) return SkillDisabled("Kasa & Takas Operasyonları");
                var pos = await _mainForm.EnsurePosViewAsync();
                var msg = pos.CopyQuoteFromJarvis();
                return new StepOutcome(Ok(msg), "OpenNISA-Tool", "CopyQuote");
            }
            if (norm.Contains("son fis") || norm.Contains("son fatura"))
            {
                if (!_skills.IsToolEnabled("open_screen")) return SkillDisabled("Ekran & Müşteri Panosu");
                var pos = await _mainForm.EnsurePosViewAsync();
                if (!pos.OpenLastReceiptFromJarvis())
                    await _mainForm.NavigateToAsync("reports");
                return new StepOutcome(Ok("Fiş ekranını açtım efendim."), "OpenNISA-Tool", "OpenLastReceipt");
            }
        }

        // 7. Store Analytics, Budget Calculator, Karat Conversion, Rates, Stock & Custodial Lookup
        if (norm.Contains("ne alabilirim") || (norm.Contains("kac") && (norm.Contains("ceyrek") || norm.Contains("yarim") || norm.Contains("tam") || norm.Contains("ata") || norm.Contains("gram") || norm.Contains("has") || norm.Contains("burma")) && NisaCommandHelper.ParseTurkishBudgetTl(command).HasValue))
            return new StepOutcome(await CalculateBudgetPurchaseAsync(command, ct), "OpenNISA-Tool", "BudgetCalculator", "İsterseniz doğrudan sepete ekleyebilirim.");

        if ((norm.Contains("kac gram has") || norm.Contains("has eder") || norm.Contains("bozdursam") || norm.Contains("bozdurma")) &&
            Regex.IsMatch(norm, @"\b(24|22|18|14|8)\s*ayar\b") &&
            Regex.IsMatch(norm, @"\d+(?:[.,]\d+)?\s*(?:gr|gram)\b"))
        {
            return new StepOutcome(await CalculateKaratConversionAsync(command, norm.Contains("bozdur"), ct), "OpenNISA-Tool", "KaratConversion");
        }

        if ((norm.Contains("tamir") || norm.Contains("emanet")) && (norm.Contains("hazir mi") || norm.Contains("ne durumda") || norm.Contains("bitti mi") || norm.Contains("termin")))
            return new StepOutcome(await QueryCustodialByCustomerAsync(norm, ct), "OpenNISA-Tool", "QueryCustodialByCustomer");

        if ((Regex.IsMatch(norm, @"\b(?:kar|kâr)\b") && (norm.Contains("bugun") || norm.Contains("gunluk"))) ||
            norm.Contains("gunluk ciro") || norm.Contains("bugunku satis"))
            return new StepOutcome(await QueryTodayProfitAndTurnoverAsync(ct), "OpenNISA-Tool", "TodayProfit");

        if (norm.Contains("tum kur") || norm.Contains("kurlar ne") || norm.Contains("dolar euro") || norm.Contains("canli kur"))
            return new StepOutcome(await QueryAllLiveRatesAsync(), "OpenNISA-Tool", "AllLiveRates");

        if (norm.Contains("alacak borc") || norm.Contains("toplam cari") || norm.Contains("cari ozet"))
            return new StepOutcome(await QueryTotalAccountsSummaryAsync(ct), "OpenNISA-Tool", "TotalAccountsSummary");

        if (norm.Contains("kritik stok") || norm.Contains("azalan urun") || norm.Contains("biten urun"))
        {
            if (!_skills.IsToolEnabled("critical_stock")) return SkillDisabled("Cari, Emanet & Stok");
            return new StepOutcome(
                await QueryCriticalStockAsync(ct),
                "OpenNISA-Tool",
                "QueryCriticalStock",
                "Stok ekranını açıp tedarik siparişi girebilirsiniz.");
        }

        if (norm.Contains("stokta") || norm.Contains("kac tane") || norm.Contains("var mi") && norm.Contains("stok"))
            return new StepOutcome(await QueryProductStockAsync(norm, ct), "OpenNISA-Tool", "ProductStock");

        // 8. OpenJarvis Tools: Account Balance & Custodial Queries
        if (norm.Contains("bakiye") || norm.Contains("borcu") || norm.Contains("alacagi") || norm.Contains("hesabi"))
        {
            if (!_skills.IsToolEnabled("customer_balance")) return SkillDisabled("Cari, Emanet & Stok");
            var (res, matchedName) = await QueryAccountBalanceAsync(norm, ct);
            return new StepOutcome(
                res,
                "OpenNISA-Tool",
                "QueryAccountBalance",
                matchedName is not null ? $"\"Onun carisini aç\" veya \"ona 1 çeyrek ekle\" diyebilirsiniz." : null,
                CustomerName: matchedName);
        }

        if (norm.Contains("emanet") || norm.Contains("tamir") || norm.Contains("vadesi gelen"))
        {
            if (!_skills.IsToolEnabled("custodial_summary")) return SkillDisabled("Cari, Emanet & Stok");
            return new StepOutcome(
                await QueryCustodialSummaryAsync(ct),
                "OpenNISA-Tool",
                "QueryCustodial",
                "\"Emanet ekranını aç\" derseniz detayları getiririm.");
        }

        // 8. POS Cart Additions (explicit action verb, not pure price inquiry)
        bool isPriceQuery = norm.Contains("kac lira") || norm.Contains("ne kadar") || norm.Contains("fiyat") || norm.Contains("hesapla");
        bool isCartAction = Regex.IsMatch(norm, @"\b(ekle|sat|dus|koy|at|yaz|gecir)\b");
        if (_mainForm is not null && isCartAction && !isPriceQuery)
        {
            if (!_skills.IsToolEnabled("add_to_cart")) return SkillDisabled("Kasa & Takas Operasyonları");
            await using var db = await _dbFactory.CreateDbContextAsync(ct);
            var rules = await db.AiKnowledgeRules.AsNoTracking().Where(r => r.IsActive).ToListAsync(ct);
            var parsed = _parser.Parse(command, rules);
            if (parsed.SaleItems.Count > 0 || parsed.TradeInItems.Count > 0)
            {
                var pos = await _mainForm.EnsurePosViewAsync();
                await pos.ApplyJarvisParsedCommandAsync(parsed);
                var prodCtx = parsed.SaleItems.FirstOrDefault() is { } firstSale
                    ? $"{firstSale.Gram:0.##} gr {firstSale.ProductName}"
                    : null;
                var spoken = $"Anlaşıldı efendim. {parsed.SummaryText.Replace("|", ", ")} sepete eklendi.";
                return new StepOutcome(
                    new JarvisActionResult($"### Sepete Eklendi\n- {parsed.SummaryText}", spoken, true),
                    "OpenNISA-Tool",
                    "AddToCart",
                    "İsterseniz kuru kilitleyebilir veya iskonto uygulayabilirim.",
                    ProductQuery: prodCtx);
            }
            if (parsed.SummaryText.Contains("Gramaj gerekli", StringComparison.OrdinalIgnoreCase))
            {
                return new StepOutcome(
                    new JarvisActionResult($"### Eksik Bilgi\n- {parsed.SummaryText}", "Efendim, bu ürün için gramaj belirtmeniz gerekiyor.", false),
                    "OpenNISA-FastPath",
                    "MissingGram");
            }
        }

        // 9. Quick Live Rate responses
        if (norm.Contains("has altin") && (norm.Contains("kac") || norm.Contains("ne kadar") || norm.Contains("fiyat")))
        {
            if (!_skills.IsToolEnabled("live_rates")) return SkillDisabled("Canlı Kur & Has Riski");
            var has = await _rateService.GetRateAsync("HAS");
            var msg = has is not null
                ? $"Has altın alış {has.BuyPrice:N0} lira, satış {has.SellPrice:N0} lira efendim."
                : "Has altın kuru şu an okunamadı efendim.";
            return new StepOutcome(
                new JarvisActionResult($"### Canlı Has Altın\n- {msg}", msg, false),
                "OpenNISA-Tool",
                "RateHas",
                "Kuru sabitlemek isterseniz \"kuru kilitle\" diyebilirsiniz.");
        }
        if (norm.Contains("ceyrek") && (norm.Contains("kac") || norm.Contains("ne kadar") || norm.Contains("fiyat")))
        {
            if (!_skills.IsToolEnabled("live_rates")) return SkillDisabled("Canlı Kur & Has Riski");
            var c = await _rateService.GetRateAsync("CEYREK");
            var msg = c is not null
                ? $"Darphane çeyrek altın alış {c.BuyPrice:N0} lira, satış {c.SellPrice:N0} lira efendim."
                : "Çeyrek altın kuru şu an okunamadı efendim.";
            return new StepOutcome(
                new JarvisActionResult($"### Canlı Çeyrek Altın\n- {msg}", msg, false),
                "OpenNISA-Tool",
                "RateCeyrek",
                "\"1 çeyrek ekle\" diyerek hemen sepete atabilirsiniz.");
        }

        // 10. Full Hybrid AI Engine (CPU + optional Ollama with OpenNİSA tools & working memory)
        var reply = await _chatClient.GetResponseAsync(new[] { new ChatMessage(ChatRole.User, command) }, cancellationToken: ct);
        var md = string.IsNullOrWhiteSpace(reply.Text) ? "Efendim, şu an yanıt oluşturulamadı." : reply.Text;
        return new StepOutcome(
            new JarvisActionResult(md, BuildConciseSpokenSummary(md), false),
            "OpenNISA-HybridLLM",
            "ChatQuery");
    }

    private static async Task<List<SaleTransaction>> LoadActiveTodayTransactionsAsync(
        KuyumcuDbContext db,
        CancellationToken ct)
    {
        var todayTxs = await db.SaleTransactions.AsNoTracking()
            .Where(t => t.CreatedAt >= DateTime.Today)
            .ToListAsync(ct);

        var voidedReceipts = (await db.SaleTransactions.AsNoTracking()
            .Where(t => t.ReceiptNo.StartsWith("IPT-"))
            .Select(t => t.ReceiptNo)
            .ToListAsync(ct))
            .Where(no => no.Length > 4)
            .Select(no => no[4..])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return todayTxs
            .Where(t => string.IsNullOrEmpty(t.ReceiptNo) ||
                        (!t.ReceiptNo.StartsWith("IPT-", StringComparison.OrdinalIgnoreCase) &&
                         !voidedReceipts.Contains(t.ReceiptNo)))
            .ToList();
    }

    private async Task<JarvisActionResult> BuildMorningBriefingAsync(CancellationToken ct)
    {
        var has = await _rateService.GetRateAsync("HAS");
        var ceyrek = await _rateService.GetRateAsync("CEYREK");
        bool hasLiveRate = has is not null && has.SellPrice > 0m;

        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var todayTxs = await LoadActiveTodayTransactionsAsync(db, ct);
        var hedgeText = hasLiveRate
            ? _hedgeAnalyzer.Analyze(todayTxs, has!.SellPrice).Headline
            : "Canlı kur henüz alınamadı";
        var lowStockCount = await db.Products.AsNoTracking()
            .CountAsync(p => p.IsActive && p.StockQuantity <= p.CriticalStockLevel, ct);
        var openCustodial = await db.CustodialOrders.AsNoTracking()
            .Where(o => o.Status != CustodialStatus.TeslimEdildi)
            .ToListAsync(ct);
        var dueSoon = openCustodial.Count(o => o.DueDate.Date <= DateTime.Today.AddDays(1));

        var sb = new StringBuilder();
        sb.AppendLine("### Gürsoy Kuyumculuk — Günlük Özet");
        sb.AppendLine($"- **Has Altın:** {(hasLiveRate ? $"Alış {has!.BuyPrice:N0} ₺ / Satış {has.SellPrice:N0} ₺" : "Canlı kur henüz alınamadı")}");
        sb.AppendLine($"- **Çeyrek Altın:** {(ceyrek is not null && ceyrek.SellPrice > 0m ? $"Alış {ceyrek.BuyPrice:N0} ₺ / Satış {ceyrek.SellPrice:N0} ₺" : "Canlı kur henüz alınamadı")}");
        sb.AppendLine($"- **Bugünkü Satış:** {todayTxs.Count} işlem · Net Has Pozisyonu: {hedgeText}");
        sb.AppendLine($"- **Kritik Stok:** {lowStockCount} ürün");
        sb.AppendLine($"- **Açık Emanet / Tamir:** {openCustodial.Count} adet (Vadesi yaklaşan: {dueSoon})");

        var spoken =
            (hasLiveRate
                ? $"Günaydın efendim. Has altın satış {has!.SellPrice:N0} lira. "
                : "Günaydın efendim. Canlı kur henüz alınamadı. ") +
            $"Bugün {todayTxs.Count} işlem yapıldı. " +
            $"{lowStockCount} ürün kritik stokta, {dueSoon} emanetin vadesi yaklaşıyor.";

        return new JarvisActionResult(sb.ToString().TrimEnd(), spoken, false);
    }

    private async Task<(JarvisActionResult Result, string? MatchedName)> QueryAccountBalanceAsync(string norm, CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var accounts = await db.Accounts.AsNoTracking().ToListAsync(ct);

        var (matched, ambiguous) = MatchByNameScore(accounts, a => a.Name, norm);

        if (ambiguous.Count > 1)
        {
            var sb = new StringBuilder();
            sb.AppendLine("### Birden Fazla Cari Eşleşti");
            sb.AppendLine("Lütfen tam ad soyad belirtin:");
            foreach (var a in ambiguous.Take(5))
                sb.AppendLine($"- **{a.Name}**");
            var names = string.Join(", ", ambiguous.Take(3).Select(a => a.Name));
            return (new JarvisActionResult(sb.ToString().TrimEnd(), $"Birden fazla cari eşleşti efendim: {names}. Lütfen tam ad belirtin.", false), null);
        }

        if (matched is null)
        {
            var top = accounts.OrderByDescending(a => Math.Abs(a.HasBalance) + Math.Abs(a.TlBalance) / 3500m).Take(3).ToList();
            var sb = new StringBuilder();
            sb.AppendLine("### Cari Bakiye Özeti");
            foreach (var a in top)
                sb.AppendLine($"- **{a.Name}:** Has `{a.HasBalance:+0.00;-0.00;0.00} gr` · TL `{a.TlBalance:+#,##0;-#,##0;0} ₺` · USD `{a.UsdBalance:+#,##0;-#,##0;0} $`");
            return (new JarvisActionResult(sb.ToString().TrimEnd(), "Aradığınız cariyi doğrudan bulamadım efendim; en hareketli üç cariyi ekrana getirdim.", false), null);
        }

        var msg = $"{matched.Name} bakiyesi: Has {matched.HasBalance:+0.00;-0.00;0.00} gram, TL {matched.TlBalance:+#,##0;-#,##0;0} lira, dolar {matched.UsdBalance:+#,##0;-#,##0;0}.";
        return (new JarvisActionResult($"### Cari Bakiye — {matched.Name}\n- {msg}", msg, false), matched.Name);
    }

    private async Task<JarvisActionResult> QueryCriticalStockAsync(CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var critical = await db.Products.AsNoTracking()
            .Where(p => p.IsActive && p.StockQuantity <= p.CriticalStockLevel)
            .OrderBy(p => p.StockQuantity)
            .Take(5)
            .ToListAsync(ct);

        if (critical.Count == 0)
            return new JarvisActionResult("### Kritik Stok\n- Kritik seviyenin altında ürün bulunmuyor.", "Harika efendim, kritik stokta ürün görünmüyor.", false);

        var sb = new StringBuilder();
        sb.AppendLine($"### Kritik Stokta Olan Ürünler ({critical.Count})");
        foreach (var p in critical)
            sb.AppendLine($"- **{p.Name}** (`{p.Barcode}`): {p.StockQuantity} adet (Eşik: {p.CriticalStockLevel})");

        var firstNames = string.Join(", ", critical.Take(3).Select(p => $"{p.Name} {p.StockQuantity} adet"));
        return new JarvisActionResult(sb.ToString().TrimEnd(), $"Kritik stokta {critical.Count} ürün var efendim: {firstNames}.", false);
    }

    private async Task<JarvisActionResult> QueryCustodialSummaryAsync(CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var open = await db.CustodialOrders.AsNoTracking()
            .Where(o => o.Status != CustodialStatus.TeslimEdildi)
            .OrderBy(o => o.DueDate)
            .Take(5)
            .ToListAsync(ct);

        if (open.Count == 0)
            return new JarvisActionResult("### Emanet / Tamir Özeti\n- Bekleyen emanet veya tamir kaydı bulunmuyor.", "Efendim, bekleyen emanet veya tamir kaydı yok.", false);

        var dueSoon = open.Count(o => o.DueDate.Date <= DateTime.Today.AddDays(1));
        var sb = new StringBuilder();
        sb.AppendLine($"### Açık Emanet & Tamir Kayıtları ({open.Count})");
        foreach (var o in open)
            sb.AppendLine($"- **{o.OrderNo} · {o.CustomerName}:** {o.Description} (Termin: {o.DueDate:dd.MM.yyyy})");

        return new JarvisActionResult(sb.ToString().TrimEnd(), $"Toplam {open.Count} açık emanet veya tamir var efendim; {dueSoon} tanesinin termini bugün veya yarın.", false);
    }

    private static bool IsDismissCommand(string norm)
    {
        var trimmed = Regex.Replace(norm, @"[^\p{L}\p{N}\s]", " ");
        trimmed = Regex.Replace(trimmed, @"\s+", " ").Trim();
        if (string.IsNullOrEmpty(trimmed))
            return false;

        return Regex.IsMatch(
            trimmed,
            @"^(?:tamam|tamamdir|tesekkurler|tesekkur ederim|sag ol|sagol|sag olun|yeter|yeterli|sus|kapat|gorusuruz|gorusmek uzere|iyi gunler|eyvallah|hoscakal|hosca kal)(?:\s+(?:nisa|efendim|canim|tesekkurler|sag ol|sagol|iyi gunler|eyvallah|yeter)){0,2}$");
    }

    private static bool TryExtractDiscountAmountTl(string norm, out decimal amount, out bool isPercentOnly)
    {
        amount = 0m;
        isPercentOnly = false;

        const string numPattern = @"\d{1,3}(?:\.\d{3})+(?:,\d+)?|\d+(?:[.,]\d+)?";

        // Priority 1: Explicit TL/lira amount (never preceded by % or yuzde)
        var tlMatch = Regex.Match(norm, $@"(?<!%|yuzde\s*)(?<![\d.,])({numPattern})\s*(?:tl|lira|try)\b");
        if (tlMatch.Success && TryParseTurkishAmount(tlMatch.Groups[1].Value, out amount) && amount >= 0m)
            return true;

        // Priority 2: Percentage discount without explicit TL amount must not be treated as TL
        if (Regex.IsMatch(norm, @"(?:%\s*\d|\d\s*%|\byuzde\s*\d)"))
        {
            isPercentOnly = true;
            return false;
        }

        // Priority 3: Number immediately before or after indirim/iskonto
        var beforeMatch = Regex.Match(norm, $@"(?<![\d.,%])({numPattern})\s+(?:(?:tl|lira|try)\s+)?(?:indirim|iskonto)\b");
        if (beforeMatch.Success && TryParseTurkishAmount(beforeMatch.Groups[1].Value, out amount) && amount >= 0m)
            return true;

        var afterMatch = Regex.Match(norm, $@"\b(?:indirim|iskonto)(?:u|i|a|e|yu|yi)?\s+(?:olarak\s+|tutarini\s+|yap\s+|uygula\s+|ver\s+|dus\s+)?({numPattern})(?!\s*(?:%|gr|gram|ayar|adet|milyem|bilezik|burma|ajda|hasir|ceyrek|yarim|tam|ata|resat|gremse|besli|besibiryerde|yuzuk|kolye|kupe|zincir|kelepce|set|gerdanlik|taki|hurda|kulce|urun|satir|tane|kalem))\b");
        if (afterMatch.Success && TryParseTurkishAmount(afterMatch.Groups[1].Value, out amount) && amount >= 0m)
            return true;

        // Priority 4: Last standalone number not tagged with %, units, or product counts (e.g. "3 bilezik indirim")
        var stripped = Regex.Replace(norm, @"(?:%\s*\d+(?:[.,]\d+)?|\d+(?:[.,]\d+)?\s*%|\byuzde\s*\d+(?:[.,]\d+)?)", " ");
        stripped = Regex.Replace(
            stripped,
            $@"({numPattern})\s*(?:(?:gr|gram|ayar|adet|milyem|k|tane)\s+)*(?:gr|gram|ayar|adet|milyem|k|tane|bilezik|burma|ajda|hasir|ceyrek|yarim|tam|ata|resat|gremse|besli|besibiryerde|yuzuk|kolye|kupe|zincir|kelepce|set|gerdanlik|taki|hurda|kulce|urun|satir|kalem|kisi|gun)\b",
            " ");
        var allNums = Regex.Matches(stripped, $@"({numPattern})");
        if (allNums.Count > 0 && TryParseTurkishAmount(allNums[^1].Groups[1].Value, out amount) && amount >= 0m)
            return true;

        return false;
    }

    private static bool TryParseTurkishAmount(string raw, out decimal value)
    {
        var s = raw.Trim();
        if (Regex.IsMatch(s, @"^\d{1,3}(?:\.\d{3})+(?:,\d+)?$"))
            s = s.Replace(".", string.Empty).Replace(',', '.');
        else
            s = s.Replace(',', '.');

        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private async Task<JarvisActionResult> CalculateBudgetPurchaseAsync(string rawCommand, CancellationToken ct)
    {
        var budget = NisaCommandHelper.ParseTurkishBudgetTl(rawCommand);
        if (!budget.HasValue || budget.Value <= 0m)
            return new JarvisActionResult("### Bütçe Hesabı\n- Lütfen bir bütçe tutarı belirtin (örn: *100 bin liraya kaç çeyrek alınır?*).", "Lütfen bir bütçe tutarı belirtin.", false);

        var rates = await _rateService.GetRatesAsync();
        var hasRate = rates.FirstOrDefault(r => r.Code == "HAS");
        var ceyrekRate = rates.FirstOrDefault(r => r.Code == "CEYREK");
        var yarimRate = rates.FirstOrDefault(r => r.Code == "YARIM");
        var tamRate = rates.FirstOrDefault(r => r.Code == "TAM");
        var ataRate = rates.FirstOrDefault(r => r.Code == "ATA");
        if (hasRate is null || hasRate.SellPrice <= 0m ||
            ceyrekRate is null || ceyrekRate.SellPrice <= 0m ||
            yarimRate is null || yarimRate.SellPrice <= 0m ||
            tamRate is null || tamRate.SellPrice <= 0m ||
            ataRate is null || ataRate.SellPrice <= 0m)
        {
            const string warn = "Canlı kur henüz alınamadı. Lütfen kur bağlantısını kontrol edip tekrar deneyin.";
            return new JarvisActionResult($"### Bütçe Hesabı\n- {warn}", warn, false);
        }

        var hasSell = hasRate.SellPrice;
        var ayar22Rate = rates.FirstOrDefault(r => r.Code == "AYAR22");
        var ayar22Sell = ayar22Rate is not null && ayar22Rate.SellPrice > 0m ? ayar22Rate.SellPrice : hasSell * 0.916m;
        var ceyrekSell = ceyrekRate.SellPrice;
        var yarimSell = yarimRate.SellPrice;
        var tamSell = tamRate.SellPrice;
        var ataSell = ataRate.SellPrice;

        int ceyrekQty = (int)(budget.Value / ceyrekSell);
        decimal ceyrekRem = budget.Value - ceyrekQty * ceyrekSell;
        int yarimQty = (int)(budget.Value / yarimSell);
        int tamQty = (int)(budget.Value / tamSell);
        int ataQty = (int)(budget.Value / ataSell);
        decimal hasGr = decimal.Round(budget.Value / hasSell, 2);
        decimal a22Gr = decimal.Round(budget.Value / ayar22Sell, 2);

        var norm = TurkishJewelryCommandParser.NormalizeTurkish(rawCommand);
        var md =
            $"### {budget.Value:N0} ₺ ile Alınabilecekler\n" +
            $"- **Çeyrek Altın ({ceyrekSell:N0} ₺):** {ceyrekQty} adet *(artan: {ceyrekRem:N0} ₺)*\n" +
            $"- **Yarım Altın ({yarimSell:N0} ₺):** {yarimQty} adet\n" +
            $"- **Tam Altın ({tamSell:N0} ₺):** {tamQty} adet\n" +
            $"- **Ata Lira ({ataSell:N0} ₺):** {ataQty} adet\n" +
            $"- **24 Ayar Has ({hasSell:N0} ₺/gr):** {hasGr:N2} gr\n" +
            $"- **22 Ayar Bilezik ({ayar22Sell:N0} ₺/gr):** {a22Gr:N2} gr";

        string spoken = norm.Contains("ceyrek")
            ? $"{budget.Value:N0} lirayla güncel kurdan {ceyrekQty} adet çeyrek altın alabilirsiniz, {ceyrekRem:N0} lira artar."
            : norm.Contains("22") || norm.Contains("burma")
                ? $"{budget.Value:N0} lirayla yaklaşık {a22Gr:N2} gram 22 ayar altın alabilirsiniz."
                : $"{budget.Value:N0} lirayla {ceyrekQty} çeyrek, {tamQty} tam veya {hasGr:N2} gram has altın alabilirsiniz.";

        return new JarvisActionResult(md, spoken, false);
    }

    private async Task<JarvisActionResult> CalculateKaratConversionAsync(string rawCommand, bool isBuyback, CancellationToken ct)
    {
        var norm = TurkishJewelryCommandParser.NormalizeTurkish(rawCommand);
        var gMatch = Regex.Match(norm, @"(\d+(?:[.,]\d+)?)\s*(?:gr|gram)\b");
        var kMatch = Regex.Match(norm, @"\b(24|22|18|14|8)\s*ayar\b");
        if (!gMatch.Success || !kMatch.Success ||
            !decimal.TryParse(gMatch.Groups[1].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var gram))
        {
            return new JarvisActionResult("### Has Dönüşüm Hesabı\n- Gramaj ve ayar bilgisini birlikte belirtin.", "Gramaj ve ayar bilgisini birlikte belirtin.", false);
        }

        var karat = kMatch.Groups[1].Value switch
        {
            "24" => PurityKarat.Ayar24,
            "22" => PurityKarat.Ayar22,
            "18" => PurityKarat.Ayar18,
            "14" => PurityKarat.Ayar14,
            _ => PurityKarat.Ayar8
        };

        var has = await _rateService.GetRateAsync("HAS");
        if (has is null || has.SellPrice <= 0m || has.BuyPrice <= 0m)
        {
            const string warn = "Canlı kur henüz alınamadı. Lütfen kur bağlantısını kontrol edip tekrar deneyin.";
            return new JarvisActionResult($"### Has Dönüşüm Hesabı\n- {warn}", warn, false);
        }
        var hasSell = has.SellPrice;
        var hasBuy = has.BuyPrice;
        var milyem = karat.StandardMilyem();
        var pureHas = decimal.Round(gram * milyem, 3);
        var tlValue = decimal.Round(pureHas * (isBuyback ? hasBuy : hasSell), 2);
        var label = isBuyback ? "Bozdurma (Hurda Alış)" : "Satış Bazlı Karşılık";

        var md =
            $"### {gram:N2} gr {karat.ToTurkishLabel()} — Has Dönüşümü\n" +
            $"- **Milyem:** {milyem:0.000}\n" +
            $"- **Saf Has Karşılığı:** **{pureHas:N3} gr**\n" +
            $"- **{label}:** **{tlValue:N2} ₺** *(Has kuru: {(isBuyback ? hasBuy : hasSell):N2} ₺/gr)*";
        var spoken = $"{gram:N2} gram {karat.ToTurkishLabel()} yaklaşık {pureHas:N2} gram has eder, {label.ToLower()} tutarı {tlValue:N0} lira.";
        return new JarvisActionResult(md, spoken, false);
    }

    private async Task<JarvisActionResult> CalculateSafeDiscountCeilingAsync(string rawCommand, CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var rules = await db.AiKnowledgeRules.AsNoTracking().Where(r => r.IsActive).ToListAsync(ct);
        var parsed = _parser.Parse(rawCommand, rules);
        var has = await _rateService.GetRateAsync("HAS");
        if (has is null || has.SellPrice <= 0m)
        {
            const string warn = "Canlı kur henüz alınamadı. İndirim analizi için önce güncel kur verisi gereklidir.";
            return new JarvisActionResult($"### Güvenli İndirim Analizi\n- {warn}", warn, false);
        }
        var hasSell = has.SellPrice;
        var math = new GoldMathEngine();

        if (parsed.SaleItems.Count > 0)
        {
            var s = parsed.SaleItems[0];
            var calc = math.CalculateSaleLine(s, hasSell);
            var workMarginTl = decimal.Round(calc.WorkmanshipHasGram * hasSell + s.WorkmanshipTl * s.Quantity, 2);
            var cashier5Pct = decimal.Round(calc.LineTotalTl * 0.05m, 2);
            var safeMax = Math.Min(workMarginTl, cashier5Pct);

            var md =
                $"### Güvenli İndirim Analizi — {s.Quantity}× {s.ProductName}\n" +
                $"- **Toplam Fiyat:** {calc.LineTotalTl:N0} ₺\n" +
                $"- **Has Maliyet Tabanı (dokunulmaz):** {(calc.LineTotalTl - workMarginTl):N0} ₺\n" +
                $"- **İşçilik Marjı:** {workMarginTl:N0} ₺\n" +
                $"- **Kasiyer %5 İndirim Sınırı:** {cashier5Pct:N0} ₺\n" +
                $"- **Has Korumalı Önerilen Maks. İndirim:** **{safeMax:N0} ₺** *(üstü için Yönetici PIN)*";
            var spoken = $"{s.ProductName} için has değerine dokunmadan en fazla {workMarginTl:N0} lira işçilik marjınız var; kasiyer yetkisiyle önerilen tavan {safeMax:N0} lira.";
            return new JarvisActionResult(md, spoken, false);
        }

        const string general = "Has altın değerinden indirim yapılmaz; yalnızca işçilik marjından düşülür. Kasiyer yetkisi %5 ile sınırlıdır, üstü Yönetici PIN gerektirir.";
        return new JarvisActionResult($"### İndirim Politikası\n- {general}", general, false);
    }

    private async Task<JarvisActionResult> QuickCreateCustomerAsync(string rawCommand, CancellationToken ct)
    {
        var body = Regex.Replace(
            rawCommand,
            @"(?i)^(?:yeni\s+m[üu]şteri\s*(?:ekle|kaydet|oluştur|aç)?|m[üu]şteri\s*(?:kay[ıi]t|oluştur))\s*[:\-]?\s*",
            string.Empty).Trim();

        var phoneMatch = Regex.Match(body, @"(?:\+?90\s*)?0?5\d{2}[\s\-]?\d{3}[\s\-]?\d{2}[\s\-]?\d{2}");
        var phone = phoneMatch.Success ? phoneMatch.Value.Trim() : "-";
        var namePart = phoneMatch.Success ? body.Replace(phoneMatch.Value, string.Empty) : body;
        namePart = namePart.Trim(' ', ',', ';', '-', ':');

        if (namePart.Length < 2)
            return new JarvisActionResult("### Müşteri Kaydı\n- Lütfen ad soyad belirtin (örn: *Yeni müşteri ekle: Ali Yılmaz, 0532 111 22 33*).", "Yeni müşteri için ad soyad belirtir misiniz?", false);

        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var normName = TurkishJewelryCommandParser.NormalizeTurkish(namePart);
        var existing = (await db.Accounts.AsNoTracking().ToListAsync(ct))
            .FirstOrDefault(a => TurkishJewelryCommandParser.NormalizeTurkish(a.Name) == normName);

        if (existing is not null)
        {
            var existsMsg = $"{existing.Name} zaten kayıtlı.";
            return new JarvisActionResult($"### Müşteri Mevcut\n- {existsMsg}", existsMsg, false);
        }

        var acct = new Account
        {
            Name = namePart,
            Phone = phone,
            Type = AccountType.Musteri,
            Notes = "NİSA ile hızlı kayıt"
        };
        db.Accounts.Add(acct);
        await db.SaveChangesAsync(ct);

        if (_mainForm is not null)
        {
            var pos = await _mainForm.EnsurePosViewAsync();
            await pos.RefreshDataAsync();
            pos.SelectCustomerFromJarvis(normName);
        }

        var okMsg = $"{acct.Name} müşteri olarak kaydedildi ve kasada seçildi.";
        return new JarvisActionResult($"### Yeni Müşteri Eklendi\n- **Ad Soyad:** {acct.Name}\n- **Telefon:** {acct.Phone}", okMsg, true);
    }

    private async Task<JarvisActionResult> QueryCustodialByCustomerAsync(string norm, CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var orders = await db.CustodialOrders.AsNoTracking()
            .Where(o => o.Status != CustodialStatus.TeslimEdildi)
            .ToListAsync(ct);

        var (bestOrder, ambiguousOrders) = MatchByNameScore(orders, o => o.CustomerName, norm);
        if (ambiguousOrders.Count > 1)
        {
            var distinctNames = ambiguousOrders.Select(o => o.CustomerName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (distinctNames.Count > 1)
            {
                var sbAmb = new StringBuilder();
                sbAmb.AppendLine("### Birden Fazla Emanet Müşterisi Eşleşti");
                sbAmb.AppendLine("Lütfen tam ad soyad belirtin:");
                foreach (var n in distinctNames.Take(5))
                    sbAmb.AppendLine($"- **{n}**");
                return new JarvisActionResult(
                    sbAmb.ToString().TrimEnd(),
                    $"Birden fazla müşteri eşleşti efendim: {string.Join(", ", distinctNames.Take(3))}. Lütfen tam ad belirtin.",
                    false);
            }
            bestOrder = ambiguousOrders[0];
        }

        if (bestOrder is null)
            return await QueryCustodialSummaryAsync(ct);

        var matches = orders
            .Where(o => string.Equals(o.CustomerName, bestOrder.CustomerName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var sb = new StringBuilder();
        sb.AppendLine("### Emanet / Tamir Durumu");
        foreach (var o in matches)
            sb.AppendLine($"- **{o.OrderNo} · {o.CustomerName}:** {o.Description} — Durum: **{o.Status}** · Termin: {o.DueDate:dd.MM.yyyy}");

        var first = matches[0];
        var spoken = $"{first.CustomerName} kaydının durumu {first.Status}, teslim tarihi {first.DueDate:dd MMMM}.";
        return new JarvisActionResult(sb.ToString().TrimEnd(), spoken, false);
    }

    private static (T? Best, List<T> AmbiguousMatches) MatchByNameScore<T>(
        IEnumerable<T> items,
        Func<T, string> nameSelector,
        string queryNorm)
    {
        var cleanQuery = Regex.Replace(queryNorm, @"[^\p{L}\p{N}\s]", " ");
        var queryTokens = cleanQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 3)
            .ToList();

        var scored = new List<(T Item, int Score)>();
        foreach (var item in items)
        {
            var rawName = nameSelector(item);
            if (string.IsNullOrWhiteSpace(rawName)) continue;
            var nameNorm = Regex.Replace(TurkishJewelryCommandParser.NormalizeTurkish(rawName), @"[^\p{L}\p{N}\s]", " ").Trim();
            if (nameNorm.Length == 0) continue;

            int score = 0;
            if (string.Equals(cleanQuery.Trim(), nameNorm, StringComparison.Ordinal))
            {
                score = 2000 + nameNorm.Length;
            }
            else if (Regex.IsMatch(cleanQuery, $@"(?<!\p{{L}}){Regex.Escape(nameNorm)}(?!\p{{L}})"))
            {
                score = 1000 + nameNorm.Length;
            }
            else
            {
                var nameTokens = nameNorm.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Where(t => t.Length >= 3)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                int hitCount = 0;
                int hitChars = 0;
                foreach (var nt in nameTokens)
                {
                    if (queryTokens.Any(qt => string.Equals(qt, nt, StringComparison.Ordinal) || qt.StartsWith(nt, StringComparison.Ordinal)))
                    {
                        hitCount++;
                        hitChars += nt.Length;
                    }
                }
                if (hitCount > 0)
                {
                    score = hitCount * 100 + hitChars;
                    if (hitCount == nameTokens.Count)
                        score += 200;
                }
            }

            if (score > 0)
                scored.Add((item, score));
        }

        if (scored.Count == 0)
            return (default, new List<T>());

        int maxScore = scored.Max(x => x.Score);
        var topMatches = scored.Where(x => x.Score == maxScore).Select(x => x.Item).ToList();
        if (topMatches.Count > 1)
            return (default, topMatches);

        return (topMatches[0], new List<T>());
    }

    private async Task<JarvisActionResult> QueryTodayProfitAndTurnoverAsync(CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var txs = await LoadActiveTodayTransactionsAsync(db, ct);

        var count = txs.Count;
        var turnoverTl = txs.Sum(t => Math.Abs(t.TotalTl));
        var profitTl = txs.Sum(t => t.EstimatedProfitTl);
        var profitHas = txs.Sum(t => t.EstimatedProfitHas);

        var msg = $"Bugün {count} işlemde toplam {turnoverTl:N0} lira ciro ve tahmini {profitTl:N0} lira ({profitHas:N2} gram has) kâr elde edildi.";
        var md = $"### Bugünkü Ciro & Kâr\n- **İşlem Sayısı:** {count}\n- **Toplam Ciro:** {turnoverTl:N0} ₺\n- **Tahmini Kâr:** {profitTl:N0} ₺ ({profitHas:N2} gr has)";
        return new JarvisActionResult(md, msg, false);
    }

    private async Task<JarvisActionResult> QueryAllLiveRatesAsync()
    {
        var rates = await _rateService.GetRatesAsync();
        if (rates.Count == 0)
            return new JarvisActionResult("### Canlı Kurlar\n- Kurlar şu an okunamadı.", "Kurlar şu an okunamadı.", false);

        var sb = new StringBuilder();
        sb.AppendLine("### Gürsoy Kuyumculuk Canlı Kurlar");
        foreach (var r in rates.Take(9))
            sb.AppendLine($"- **{r.DisplayName}:** Alış {r.BuyPrice:N2} ₺ · Satış {r.SellPrice:N2} ₺");

        var has = rates.FirstOrDefault(r => r.Code == "HAS");
        var ceyrek = rates.FirstOrDefault(r => r.Code == "CEYREK");
        var usd = rates.FirstOrDefault(r => r.Code == "USD");
        var spoken =
            $"Has altın satış {has?.SellPrice ?? 0:N0} lira, " +
            $"çeyrek altın {ceyrek?.SellPrice ?? 0:N0} lira, " +
            $"dolar {usd?.SellPrice ?? 0:N2} lira.";
        return new JarvisActionResult(sb.ToString().TrimEnd(), spoken, false);
    }

    private async Task<JarvisActionResult> QueryTotalAccountsSummaryAsync(CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var accounts = await db.Accounts.AsNoTracking().ToListAsync(ct);
        var hasR = accounts.Where(a => a.HasBalance > 0).Sum(a => a.HasBalance);
        var hasP = accounts.Where(a => a.HasBalance < 0).Sum(a => Math.Abs(a.HasBalance));
        var tlR = accounts.Where(a => a.TlBalance > 0).Sum(a => a.TlBalance);
        var tlP = accounts.Where(a => a.TlBalance < 0).Sum(a => Math.Abs(a.TlBalance));
        var usdR = accounts.Where(a => a.UsdBalance > 0).Sum(a => a.UsdBalance);
        var usdP = accounts.Where(a => a.UsdBalance < 0).Sum(a => Math.Abs(a.UsdBalance));

        var md =
            $"### Toplam Cari Alacak / Borç\n" +
            $"- **Has Altın:** Alacak +{hasR:N2} gr · Borç -{hasP:N2} gr\n" +
            $"- **TL:** Alacak +{tlR:N0} ₺ · Borç -{tlP:N0} ₺\n" +
            $"- **USD:** Alacak +{usdR:N0} $ · Borç -{usdP:N0} $";
        var spoken = $"Toplam has alacağımız {hasR:N1} gram, borcumuz {hasP:N1} gram. TL alacağımız {tlR:N0} lira, borcumuz {tlP:N0} lira.";
        return new JarvisActionResult(md, spoken, false);
    }

    private async Task<JarvisActionResult> QueryProductStockAsync(string norm, CancellationToken ct)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(ct);
        var products = await db.Products.AsNoTracking().Where(p => p.IsActive).ToListAsync(ct);
        var tokens = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 3 && t is not ("stok" or "stokta" or "kac" or "tane" or "adet" or "var" or "fiyat" or "urun"))
            .ToList();

        var matches = products
            .Select(p =>
            {
                var pNorm = TurkishJewelryCommandParser.NormalizeTurkish(p.Name + " " + p.Barcode);
                int score = tokens.Count(tok => pNorm.Contains(tok, StringComparison.Ordinal));
                return (Product: p, Score: score);
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(4)
            .Select(x => x.Product)
            .ToList();

        if (matches.Count == 0)
            return await QueryCriticalStockAsync(ct);

        var has = await _rateService.GetRateAsync("HAS");
        bool hasLiveRate = has is not null && has.SellPrice > 0m;
        var math = new GoldMathEngine();
        var sb = new StringBuilder();
        sb.AppendLine("### Ürün Stok & Canlı Fiyat");
        foreach (var p in matches)
        {
            if (hasLiveRate)
            {
                var calc = math.CalculateSaleLine(new SaleLineInput(p.Name, p.Category, p.Karat, p.Gram, p.Milyem, 1, p.WorkmanshipMilyem, p.WorkmanshipTl, p.Id), has!.SellPrice);
                sb.AppendLine($"- **{p.Name}:** {p.StockQuantity} adet · Canlı fiyat {calc.LineTotalTl:N0} ₺");
            }
            else
            {
                sb.AppendLine($"- **{p.Name}:** {p.StockQuantity} adet · Canlı kur henüz alınamadı");
            }
        }
        var first = matches[0];
        return new JarvisActionResult(sb.ToString().TrimEnd(), $"{first.Name} ürününden stokta {first.StockQuantity} adet bulunuyor.", false);
    }

    private static JarvisActionResult Ok(string msg) =>
        new($"### Gürsoy NİSA\n- {msg}", msg, true);

    private void SetPendingDiscount(decimal amountTl)
    {
        lock (_pendingLock)
        {
            _pendingDiscountTl = amountTl;
            _pendingDiscountSetAt = Stopwatch.GetTimestamp();
        }
    }

    private bool TryTakePendingDiscount(out decimal amountTl)
    {
        lock (_pendingLock)
        {
            if (!_pendingDiscountTl.HasValue)
            {
                amountTl = 0m;
                return false;
            }

            var elapsed = Stopwatch.GetElapsedTime(_pendingDiscountSetAt);
            amountTl = _pendingDiscountTl.Value;
            _pendingDiscountTl = null;
            _pendingDiscountSetAt = 0;
            return elapsed <= PendingDiscountTtl;
        }
    }

    private static bool IsStandaloneConfirm(string norm) =>
        CleanConfirmationToken(norm) is "evet" or "onayla" or "onay" or "onayliyorum";

    private static bool IsStandaloneCancel(string norm) =>
        CleanConfirmationToken(norm) is "hayir" or "iptal" or "vazgec";

    private static string CleanConfirmationToken(string norm) =>
        norm.Trim().Trim('.', '!', '?', ',', ';', ':').Trim();

    private static bool HasDestructiveConfirmation(string norm)
    {
        if (Regex.IsMatch(norm, @"\b(onaylama|onaysiz|vazgec|hayir)\b"))
            return false;

        if (!Regex.IsMatch(norm, @"\b(onay|onayla|onayliyorum|evet)\b"))
            return false;

        var iptalMatches = Regex.Matches(norm, @"\biptal\b");
        if (iptalMatches.Count > 0)
        {
            if (Regex.IsMatch(norm, @"\b(sil|kaldir|cikar|dus|temizle|bosalt|sifirla)\b.*\biptal\b"))
                return false;

            foreach (Match m in iptalMatches)
            {
                var tail = norm[m.Index..];
                if (!Regex.IsMatch(tail, @"^iptal\s+(?:et|edin|ediyorum|etmeyi|edelim)\b"))
                    return false;
            }
        }

        return true;
    }

    private static bool HasDeleteVerb(string norm) =>
        Regex.IsMatch(norm, @"\b(sil|kaldir|cikar|dus|iptal)\b");

    private static bool ContainsOpenVerb(string norm) =>
        Regex.IsMatch(norm, @"\b(ac|goster|git)\b");

    private static string BuildConciseSpokenSummary(string markdown)
    {
        var lines = markdown
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => !l.StartsWith("###") && !l.StartsWith("`Motor:"))
            .Select(l => Regex.Replace(l, @"^[-•>*\s]+", "").Replace("**", "").Replace("`", ""))
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Take(2);
        var joined = string.Join(" ", lines).Trim();
        return string.IsNullOrWhiteSpace(joined) ? "Yanıtı ekranda paylaştım efendim." : joined;
    }
}
