using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.OpenNisa.Engine;
using KuyumcuAI.Core.OpenNisa.Memory;
using KuyumcuAI.Core.OpenNisa.Prompt;
using KuyumcuAI.Core.OpenNisa.Tools;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumcuAI.Core.Infrastructure.AI;

public class LocalJewelryChatClient : IChatClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AiEngineOptions _options;
    private readonly HttpClient _http;

    public LocalJewelryChatClient(IServiceScopeFactory scopeFactory, AiEngineOptions options, HttpClient http)
    {
        _scopeFactory = scopeFactory;
        _options = options;
        _http = http;
    }

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var messageList = messages as IList<ChatMessage> ?? messages.ToList();
        var latestUserText = messageList.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;

        // 0. Instant natural Turkish greeting & identity fast-path (works even before local LLM finishes downloading)
        var instantGreeting = TryBuildInstantTurkishGreeting(latestUserText, _options.OwnerDisplayName);
        if (instantGreeting is not null)
        {
            _options.LastCallUsedOllama = false;
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, instantGreeting));
        }

        if (_options.PreferOllamaWhenAvailable)
        {
            var ollamaReply = await TryCallOllamaAsync(messageList, cancellationToken);
            if (!string.IsNullOrWhiteSpace(ollamaReply))
            {
                _options.LastCallUsedOllama = true;
                _options.LastCallUsedEmbeddedLlm = false;
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, ollamaReply));
            }
        }

        _options.LastCallUsedOllama = false;
        var builtInReply = await GenerateBuiltInJewelryReplyAsync(messageList, cancellationToken);
        return new ChatResponse(new ChatMessage(ChatRole.Assistant, builtInReply));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        var fullText = response.Text ?? string.Empty;

        // Stream in natural word chunks so DxAIChat renders smooth streaming output on any CPU
        var words = fullText.Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunk = i == words.Length - 1 ? words[i] : words[i] + " ";
            yield return new ChatResponseUpdate(ChatRole.Assistant, chunk);
            await Task.Delay(8, cancellationToken);
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return serviceType == typeof(IChatClient) ? this : null;
    }

    public void Dispose()
    {
        // Managed DI HttpClient and IServiceScopeFactory
    }

    public static bool IsSafeOllamaEndpoint(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
        var host = uri.DnsSafeHost;
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
            || host.Equals("::1", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<(bool Available, string Message)> CheckOllamaStatusAsync(CancellationToken ct = default)
    {
        if (!IsSafeOllamaEndpoint(_options.OllamaEndpoint))
            return (false, "Güvenlik gereği yalnızca yerel Ollama (localhost / 127.0.0.1) uç noktalarına izin verilir.");

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(2));
            var baseUri = _options.OllamaEndpoint.TrimEnd('/');
            var resp = await _http.GetAsync($"{baseUri}/api/tags", cts.Token);
            if (resp.IsSuccessStatusCode)
            {
                return (true, $"Ollama erişilebilir ({baseUri}) · Model: {_options.OllamaModel}");
            }
            return (false, $"Ollama HTTP {(int)resp.StatusCode} döndürdü. Dahili CPU motoru aktif.");
        }
        catch
        {
            return (false, "Ollama çalışmıyor — Dahili CPU Kuyumcu AI Motoru otomatik aktif (internet/GPU gerekmez).");
        }
    }

    private async Task<string?> TryCallOllamaAsync(IEnumerable<ChatMessage> messages, CancellationToken ct)
    {
        if (!IsSafeOllamaEndpoint(_options.OllamaEndpoint)) return null;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var knowledge = scope.ServiceProvider.GetRequiredService<LocalAiKnowledgeService>();
            var sysPrompt = await knowledge.BuildLiveStoreContextPromptAsync();

            var workingMemory = scope.ServiceProvider.GetService<NisaWorkingMemory>();
            var memSummary = workingMemory?.GetCompressedContextSummary();
            if (!string.IsNullOrWhiteSpace(memSummary))
                sysPrompt += "\n\n" + memSummary;

            var toolRegistry = scope.ServiceProvider.GetService<NisaToolRegistry>();
            var toolSchema = toolRegistry?.BuildToolSchemaPrompt();
            if (!string.IsNullOrWhiteSpace(toolSchema))
                sysPrompt += "\n\n" + toolSchema;

            var payloadMessages = new List<object>
            {
                new { role = "system", content = sysPrompt }
            };
            foreach (var m in messages.TakeLast(8))
            {
                var roleStr = m.Role == ChatRole.User ? "user" : m.Role == ChatRole.System ? "system" : "assistant";
                if (!string.IsNullOrWhiteSpace(m.Text))
                    payloadMessages.Add(new { role = roleStr, content = m.Text });
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            var baseUri = _options.OllamaEndpoint.TrimEnd('/');
            var resp = await _http.PostAsJsonAsync(
                $"{baseUri}/api/chat",
                new { model = _options.OllamaModel, messages = payloadMessages, stream = false },
                cts.Token);

            if (!resp.IsSuccessStatusCode) return null;
            var json = await resp.Content.ReadFromJsonAsync<OllamaChatResponse>(cancellationToken: cts.Token);
            return json?.Message?.Content;
        }
        catch
        {
            return null;
        }
    }

    private async Task<string> GenerateBuiltInJewelryReplyAsync(IEnumerable<ChatMessage> messages, CancellationToken ct)
    {
        var history = messages.TakeLast(6).ToList();
        var prompt = history.LastOrDefault(m => m.Role == ChatRole.User)?.Text ?? string.Empty;
        var priorUserMessages = history
            .Where(m => m.Role == ChatRole.User && !string.IsNullOrWhiteSpace(m.Text))
            .Select(m => m.Text!)
            .ToList();
        if (priorUserMessages.Count > 0 && priorUserMessages[^1] == prompt)
            priorUserMessages.RemoveAt(priorUserMessages.Count - 1);

        using var scope = _scopeFactory.CreateScope();
        var dbFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
        var knowledge = scope.ServiceProvider.GetRequiredService<LocalAiKnowledgeService>();
        var memory = scope.ServiceProvider.GetService<AutonomousMemoryService>() ?? new AutonomousMemoryService(dbFactory);
        var parser = scope.ServiceProvider.GetRequiredService<TurkishJewelryCommandParser>();
        var math = scope.ServiceProvider.GetRequiredService<GoldMathEngine>();
        var hedgeAnalyzer = scope.ServiceProvider.GetRequiredService<HedgeAnalyzer>();

        // 0. Autonomous correction & preference learning directly from natural conversation
        var corrected = await memory.TryLearnCorrectionFromUtteranceAsync(prompt, ct);
        if (corrected.Learned)
            return $"### Otonom Hafıza Düzeltildi\n{corrected.Confirmation}";

        var learned = await memory.TryLearnPreferenceFromUtteranceAsync(prompt, ct);
        if (learned.Learned)
            return $"### Otonom Hafıza Güncellendi\n{learned.Confirmation}";

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var rates = await db.GoldRates.AsNoTracking().ToListAsync(ct);
        var hasSell = rates.FirstOrDefault(r => r.Code == "HAS")?.SellPrice ?? 3485m;
        var hasBuy = rates.FirstOrDefault(r => r.Code == "HAS")?.BuyPrice ?? 3440m;
        var usdSell = rates.FirstOrDefault(r => r.Code == "USD")?.SellPrice ?? 38.75m;
        var since = DateTime.Today.AddDays(-30);
        var txs = await db.SaleTransactions
            .AsNoTracking()
            .Where(t => t.CreatedAt >= since)
            .ToListAsync(ct);
        var products = await db.Products.AsNoTracking().Where(p => p.IsActive).ToListAsync(ct);
        var accounts = await db.Accounts.AsNoTracking().ToListAsync(ct);
        var rules = await db.AiKnowledgeRules.AsNoTracking().Where(r => r.IsActive).ToListAsync(ct);
        var openOrders = await db.CustodialOrders.AsNoTracking().CountAsync(o => o.Status != CustodialStatus.TeslimEdildi, ct);

        var hasReceivable = accounts.Where(a => a.HasBalance > 0).Sum(a => a.HasBalance);
        var hasPayable = accounts.Where(a => a.HasBalance < 0).Sum(a => Math.Abs(a.HasBalance));
        var tlReceivable = accounts.Where(a => a.TlBalance > 0).Sum(a => a.TlBalance);
        var tlPayable = accounts.Where(a => a.TlBalance < 0).Sum(a => Math.Abs(a.TlBalance));
        var usdReceivable = accounts.Where(a => a.UsdBalance > 0).Sum(a => a.UsdBalance);
        var usdPayable = accounts.Where(a => a.UsdBalance < 0).Sum(a => Math.Abs(a.UsdBalance));

        var norm = TurkishJewelryCommandParser.NormalizeTurkish(prompt);
        var sb = new StringBuilder();

        // 1. Check user-taught rules via RAG matcher
        var matchedRules = await knowledge.SearchRelevantRulesAsync(prompt, 2);

        bool looksLikeQuoteRequest = norm.Contains("whatsapp") || norm.Contains("mesaj") || norm.Contains("teklif");
        bool looksLikeCalc = norm.Contains("hesap") || norm.Contains("takas") || norm.Contains("hurda") || norm.Contains("burma")
                          || norm.Contains("ceyrek") || norm.Contains("kulce") || norm.Contains("kac lira") || norm.Contains("fiyat");
        bool looksLikeHedge = norm.Contains("pozisyon")
                           || Regex.IsMatch(norm, @"\bacik\b")
                           || Regex.IsMatch(norm, @"\bhedge\b")
                           || norm.Contains("risk")
                           || norm.Contains("bugun")
                           || norm.Contains("gun sonu")
                           || norm.Contains("analiz");
        bool looksLikeStockAudit = norm.Contains("stok") || norm.Contains("kritik") || norm.Contains("cari")
                                || norm.Contains("toptanci") || norm.Contains("borc") || norm.Contains("emanet");

        // 2. WhatsApp quote generator (dynamic from prompt or recent conversation context)
        if (looksLikeQuoteRequest)
        {
            var parsed = parser.Parse(prompt, rules);
            if (parsed.SaleItems.Count == 0 && parsed.TradeInItems.Count == 0 && priorUserMessages.Count > 0)
            {
                for (int i = priorUserMessages.Count - 1; i >= 0; i--)
                {
                    var prevParsed = parser.Parse(priorUserMessages[i], rules);
                    if (prevParsed.SaleItems.Count > 0 || prevParsed.TradeInItems.Count > 0)
                    {
                        parsed = prevParsed;
                        break;
                    }
                }
            }

            sb.AppendLine("### Müşteriye Gönderilecek Hazır WhatsApp Teklifi");
            sb.AppendLine("> Merhaba, Gürsoy Kuyumculuk olarak güncel kurdan fiyat teklifimizi paylaşıyoruz:");
            if (parsed.SaleItems.Count > 0 || parsed.TradeInItems.Count > 0)
            {
                var swap = math.CalculateSwapSummary(parsed.SaleItems, parsed.TradeInItems, hasSell, hasBuy, usdSell);
                foreach (var s in swap.Sales)
                    sb.AppendLine($"> • **{s.Input.Quantity}× {s.Input.ProductName} ({s.TotalGram:N2} gr):** `{s.LineTotalTl:N0} ₺`");
                foreach (var t in swap.TradeIns)
                    sb.AppendLine($"> • **Hurda Alım ({t.Input.Gram:N2} gr {t.Input.Karat.ToTurkishLabel()}):** `-{t.LineTotalTl:N0} ₺`");
                sb.AppendLine($"> • **Net Tutar:** `{swap.NetPayableTl:N0} ₺`");
            }
            else
            {
                var burma20 = math.CalculateSaleLine(new SaleLineInput("20 gr 22 Ayar Adana Burma", Domain.Enums.GoldCategory.BurmaBilezik, Domain.Enums.PurityKarat.Ayar22, 20m, 0.916m, 1, 0.018m, 0m), hasSell);
                var ceyrek = rates.FirstOrDefault(r => r.Code == "CEYREK")?.SellPrice ?? 5790m;
                sb.AppendLine($"> • **20 gr 22 Ayar Adana Burma Bilezik:** `{burma20.LineTotalTl:N0} ₺` (Has + işçilik dahil)");
                sb.AppendLine($"> • **Darphane Yeni Çeyrek Altın:** `{ceyrek:N0} ₺`");
            }
            sb.AppendLine("> Eski altın / hurda takaslarınız anlık has alış kurundan birebir düşülür. Sertifikalı ve faturalı teslimat için mağazamıza bekleriz.");
        }
        // 3. Trade-in / Price calculation command (checked before "bugun" hedge fallback)
        else if (looksLikeCalc)
        {
            var parsed = parser.Parse(prompt, rules);
            if (parsed.SaleItems.Count == 0 && parsed.TradeInItems.Count == 0 && priorUserMessages.Count > 0 &&
                (norm.Contains("bunu") || norm.Contains("bunun") || norm.Contains("peki") || norm.Contains("aynisi")))
            {
                for (int i = priorUserMessages.Count - 1; i >= 0; i--)
                {
                    var prevParsed = parser.Parse(priorUserMessages[i], rules);
                    if (prevParsed.SaleItems.Count > 0 || prevParsed.TradeInItems.Count > 0)
                    {
                        parsed = prevParsed;
                        break;
                    }
                }
            }

            if (parsed.SaleItems.Count > 0 || parsed.TradeInItems.Count > 0)
            {
                var swap = math.CalculateSwapSummary(parsed.SaleItems, parsed.TradeInItems, hasSell, hasBuy, usdSell);
                sb.AppendLine("### Anlık Milyem ve Takas Hesabı");
                sb.AppendLine("Efendim, güncel kurdan hesabınız aşağıdadır:");
                foreach (var s in swap.Sales)
                    sb.AppendLine($"- **Satış:** {s.Input.Quantity}× {s.Input.ProductName} ({s.TotalGram:N2} gr × {s.Input.Milyem:0.###} milyem + {s.WorkmanshipHasGram:N3} gr işçilik) = **{s.LineTotalTl:N0} ₺**");
                foreach (var t in swap.TradeIns)
                    sb.AppendLine($"- **Hurda Alım:** {t.Input.Description} ({t.Input.Gram:N2} gr × {t.NetMilyem:0.###} milyem = {t.EffectiveHasGram:N3} gr has) = **-{t.LineTotalTl:N0} ₺**");
                sb.AppendLine();
                sb.AppendLine($"- **Net Has Farkı:** `{swap.NetHasDifference:+0.000;-0.000;0.000} gr`");
                sb.AppendLine($"- **Müşteri Ödemesi (TL / USD):** **{swap.NetPayableTl:N2} ₺** (`${swap.NetPayableUsd:N2}`)");
                sb.AppendLine($"- **Tahmini İşçilik + Makas Kârı:** `{swap.EstimatedProfitTl:N2} ₺`");
            }
            else if (parsed.SummaryText.Contains("Gramaj gerekli", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("### Eksik Bilgi");
                sb.AppendLine($"- {parsed.SummaryText}");
                sb.AppendLine("- Örnek: *\"1 adet 20 gr 22 ayar adana burma alacak\"*");
            }
            else
            {
                sb.AppendLine("### Canlı Kuyumcu Kur Özeti");
                foreach (var r in rates.Take(7))
                    sb.AppendLine($"- **{r.DisplayName}:** Alış `{r.BuyPrice:N2} ₺` · Satış `{r.SellPrice:N2} ₺`");
            }
        }
        // 4. Hedge / Open Has Position query
        else if (looksLikeHedge)
        {
            var hedge = hedgeAnalyzer.Analyze(txs, hasSell);
            var todayTx = txs.Where(t => t.CreatedAt.Date == DateTime.Today).ToList();
            var todayProfit = todayTx.Sum(t => t.EstimatedProfitTl);
            var todayTl = todayTx.Sum(t => t.TotalTl);

            sb.AppendLine("### Günlük Has ve Risk Analizi");
            sb.AppendLine($"Efendim, güncel pozisyon durumunuz **{hedge.RiskLevel}** seviyesinde.");
            sb.AppendLine($"- **Durum:** {hedge.Headline}");
            sb.AppendLine($"- **Bugün Satılan Has:** `{hedge.SoldHasToday:N2} gr` | **Geri Alınan Hurda Has:** `{hedge.BoughtHasToday:N2} gr`");
            sb.AppendLine($"- **Net Açık Pozisyon:** `{hedge.NetOpenHasPosition:+0.00;-0.00;0.00} gr`");
            sb.AppendLine($"- **+%2 Kur Artışı Riski:** `~{hedge.PotentialExposure2PercentTl:N0} ₺`");
            sb.AppendLine($"- **Bugünkü İşlem Cirosu / Tahmini Kâr:** `{todayTl:N0} ₺` / `{todayProfit:N0} ₺`");
            sb.AppendLine($"- **Cari Has Alacak / Borç:** `+{hasReceivable:N2} gr` / `-{hasPayable:N2} gr` | **Açık Emanet / Tamir:** `{openOrders} adet`");
            sb.AppendLine();
            sb.AppendLine($"**AI Önerisi:** {hedge.Recommendation}");
        }
        // 5. Stock & Accounts audit
        else if (looksLikeStockAudit)
        {
            var low = products.Where(p => p.StockQuantity <= p.CriticalStockLevel).ToList();
            sb.AppendLine("### Stok, Emanet ve Cari Denetim Özeti");
            if (low.Count > 0)
            {
                sb.AppendLine("**Kritik Seviyedeki Ürünler:**");
                foreach (var p in low)
                    sb.AppendLine($"- `{p.Barcode}` **{p.Name}**: {p.StockQuantity} adet kaldı (Eşik: {p.CriticalStockLevel})");
            }
            sb.AppendLine();
            sb.AppendLine($"**Açık Emanet / Tamir Siparişi:** `{openOrders} adet`");
            sb.AppendLine("**Toplam Cari Bakiye Özeti (+ Alacak / - Borç):**");
            sb.AppendLine($"- **Has Altın:** Alacak `+{hasReceivable:N2} gr` · Borç `-{hasPayable:N2} gr`");
            sb.AppendLine($"- **TL:** Alacak `+{tlReceivable:N2} ₺` · Borç `-{tlPayable:N2} ₺`");
            sb.AppendLine($"- **USD:** Alacak `+{usdReceivable:N2} $` · Borç `-{usdPayable:N2} $`");
            sb.AppendLine();
            sb.AppendLine("**Öne Çıkan Toptancı / Cari Has Bakiyeleri:**");
            foreach (var a in accounts.Where(a => a.HasBalance != 0 || a.TlBalance != 0).Take(4))
                sb.AppendLine($"- **{a.Name}** ({a.Type}): Has `{a.HasBalance:+0.00;-0.00;0} gr` | TL `{a.TlBalance:+#,##0;-#,##0;0} ₺`");
        }
        else if (matchedRules.Count == 0)
        {
            // Open-ended general conversation / advice: try embedded Qwen2.5-3B (LLamaSharp) first
            var localLlm = scope.ServiceProvider.GetService<NisaLocalLlmEngine>();
            if (localLlm is { IsModelDownloaded: true })
            {
                var storeCtx = await knowledge.BuildLiveStoreContextPromptAsync();
                var workingMem = scope.ServiceProvider.GetService<NisaWorkingMemory>();
                var sysPrompt = NisaPromptBuilder.BuildNisaSystemPrompt(
                    _options.OwnerDisplayName,
                    storeCtx,
                    workingMem?.GetCompressedContextSummary(),
                    DateTime.Now);
                var histPairs = history
                    .Take(Math.Max(0, history.Count - 1))
                    .Select(m => (m.Role == ChatRole.Assistant ? "assistant" : "user", m.Text ?? string.Empty))
                    .ToList();

                var llmReply = await localLlm.GenerateReplyAsync(sysPrompt, histPairs, prompt, ct);
                if (!string.IsNullOrWhiteSpace(llmReply))
                {
                    _options.LastCallUsedEmbeddedLlm = true;
                    return llmReply;
                }
            }
            _options.LastCallUsedEmbeddedLlm = false;

            var greeting = NisaPromptBuilder.GetTurkishTimeGreeting(DateTime.Now);
            var hedge = hedgeAnalyzer.Analyze(txs, hasSell);
            sb.AppendLine($"### {greeting} {_options.OwnerDisplayName} — Gürsoy Kuyumculuk NİSA");
            sb.AppendLine($"Anlık Has Satış: **`{hasSell:N2} ₺`** | Bugünkü Pozisyon: **{hedge.Headline}**");
            sb.AppendLine($"Açık Emanet/Tamir: **`{openOrders} adet`** | Cari Has Alacak/Borç: **`+{hasReceivable:N2} gr` / `-{hasPayable:N2} gr`**");
            if (priorUserMessages.Count > 0)
            {
                var lastTopic = priorUserMessages[^1];
                if (lastTopic.Length > 80) lastTopic = lastTopic[..80] + "…";
                sb.AppendLine($"*(Sohbet bağlamı: son {history.Count} mesaj takip ediliyor · Önceki konu: \"{lastTopic}\")*");
            }
            sb.AppendLine();
            sb.AppendLine("Bana şu konularda hemen yardımcı olabilirim:");
            sb.AppendLine("- *\"100 bin liraya kaç çeyrek alınır?\"*");
            sb.AppendLine("- *\"20 gr burmada en fazla ne kadar indirim yapabilirim?\"*");
            sb.AppendLine("- *\"18.4 gr 14 ayar hurda ile 2 adet 20 gr burma takasını hesapla\"*");
            sb.AppendLine("- *\"Bugünkü ciro, kâr ve kritik stok durumu nedir?\"*");
        }

        if (matchedRules.Count > 0)
        {
            if (sb.Length > 0) sb.AppendLine();
            sb.AppendLine("### Öğretilen Dükkan Kurallarınızdan Eşleşenler");
            foreach (var r in matchedRules)
                sb.AppendLine($"- **{r.Title}** *({r.Category})*: {r.Content}");
        }

        return sb.ToString().Trim();
    }

    private static string? TryBuildInstantTurkishGreeting(string rawText, string ownerName)
    {
        if (string.IsNullOrWhiteSpace(rawText)) return null;
        var norm = TurkishJewelryCommandParser.NormalizeTurkish(rawText).Trim(' ', '.', ',', '!', '?');
        var owner = string.IsNullOrWhiteSpace(ownerName) ? "Utku Bey" : ownerName.Trim();
        var greeting = NisaPromptBuilder.GetTurkishTimeGreeting(DateTime.Now);

        if (Regex.IsMatch(norm, @"^(merhaba|selam|selamun aleykum|hey nisa|nisa|merhaba nisa|selam nisa|iyi gunler nisa|gunaydin nisa|iyi aksamlar nisa)$"))
            return $"{greeting} {owner}, hoş geldiniz. Ben NİSA, bugün size nasıl yardımcı olabilirim?";

        if (Regex.IsMatch(norm, @"^(nasilsin|ne haber|naber|nasil gidiyor|keyifler nasil)(\s+nisa)?$"))
            return $"Çok iyiyim {owner}, teşekkür ederim. Kurlar ve kasa takibinde yanınızdayım, siz nasılsınız?";

        if (Regex.IsMatch(norm, @"\b(kimsin|adin ne|sen nesin|kendini tanit)\b"))
            return $"Ben NİSA; Gürsoy Kuyumculuk'ta {owner}'in kişisel yapay zeka asistanıyım. Sesli veya yazılı olarak satış, kur, stok, cari, emanet ve günlük sorularınızda yanınızdayım.";

        if (Regex.IsMatch(norm, @"^(saat kac|bugun gunlerden ne|bugunun tarihi ne|tarih ne)$"))
        {
            var now = DateTime.Now;
            var tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            return $"{owner}, şu an saat {now:HH:mm}, tarih {now.ToString("dd MMMM yyyy dddd", tr)}.";
        }

        return null;
    }

    private sealed class OllamaChatResponse
    {
        [JsonPropertyName("message")]
        public OllamaMessage? Message { get; set; }
    }

    private sealed class OllamaMessage
    {
        [JsonPropertyName("content")]
        public string? Content { get; set; }
    }
}

