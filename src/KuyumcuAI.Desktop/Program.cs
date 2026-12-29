using System.Diagnostics;
using System.Net.Http;
using DevExpress.AIIntegration;
using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using KuyumcuAI.Core.Domain.Interfaces;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.AI;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Rates;
using KuyumcuAI.Core.Infrastructure.Reporting;
using KuyumcuAI.Core.OpenNisa.Agents;
using KuyumcuAI.Core.OpenNisa.Engine;
using KuyumcuAI.Core.OpenNisa.Learning;
using KuyumcuAI.Core.OpenNisa.Memory;
using KuyumcuAI.Core.OpenNisa.Skills;
using KuyumcuAI.Core.OpenNisa.Tools;
using KuyumcuAI.Desktop.Forms;
using KuyumcuAI.Desktop.Security;
using KuyumcuAI.Desktop.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace KuyumcuAI.Desktop;

internal static class Program
{
    private static readonly object LogLock = new();
    private static readonly string AppDataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GursoyKuyumculuk");
    private static readonly string ErrorLogPath = Path.Combine(AppDataDir, "app_errors.log");

    private static void WriteErrorLog(string category, string message)
    {
        var line = $"[{DateTime.UtcNow:O}] [{category}] {message}";
        Debug.WriteLine(line);
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(AppDataDir);
                File.AppendAllText(ErrorLogPath, line + Environment.NewLine);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ErrorLogWriteFailed] {ex.Message}");
        }
    }

    private static string ResolveDatabasePath(bool isSmoke)
    {
        if (isSmoke)
            return Path.Combine(Path.GetTempPath(), $"kuyumcu_smoke_{Guid.NewGuid():N}.db");

        var portablePath = Path.Combine(AppContext.BaseDirectory, "kuyumcu_ai.db");
        try
        {
            var probePath = Path.Combine(AppContext.BaseDirectory, $".write_probe_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probePath, "ok");
            File.Delete(probePath);
            if (File.Exists(portablePath))
            {
                using var fs = new FileStream(portablePath, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            }
            return portablePath;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            WriteErrorLog("DbPathFallback", $"Kurulum dizini yazılabilir değil, LocalAppData kullanılıyor: {ex.Message}");
            Directory.CreateDirectory(AppDataDir);
            return Path.Combine(AppDataDir, "kuyumcu_ai.db");
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
#if DEBUG
        if (args.Contains("--test-tts", StringComparer.OrdinalIgnoreCase))
        {
            using var client = new NisaNeuralTtsClient();
            var wav = client.SynthesizeWavAsync("İyi günler Utku Bey, ben Nisa. Gürsoy Kuyumculuk asistanınız hazırdır.", "piper-ezgi").GetAwaiter().GetResult();
            var outPath = Path.Combine(AppContext.BaseDirectory, "tts_test_result.txt");
            if (wav is { Length: > 10_000 })
            {
                File.WriteAllText(outPath, $"OK:{wav.Length}");
                Environment.Exit(0);
            }
            File.WriteAllText(outPath, $"FAIL:{client.LastError}");
            Environment.Exit(1);
        }
        bool isSmoke = args.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase);
        var captureArg = args.FirstOrDefault(a => a.StartsWith("--capture-docs", StringComparison.OrdinalIgnoreCase));
        bool isCaptureDocs = captureArg != null;
        string captureOutDir = captureArg?.Contains('=') == true
            ? captureArg[(captureArg.IndexOf('=') + 1)..].Trim('"')
            : Path.Combine(AppContext.BaseDirectory, "docs");
        bool isHeadlessTemp = isSmoke || isCaptureDocs;
#else
        const bool isSmoke = false;
        const bool isCaptureDocs = false;
        const bool isHeadlessTemp = false;
#endif
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        if (!isHeadlessTemp)
        {
            Application.ThreadException += (_, exArgs) =>
            {
                WriteErrorLog("ThreadException", exArgs.Exception.ToString());
                XtraMessageBox.Show($"Beklenmeyen bir hata oluştu:\n{exArgs.Exception.Message}", "Gürsoy Kuyumculuk", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
        }
        TaskScheduler.UnobservedTaskException += (_, exArgs) =>
        {
            WriteErrorLog("UnobservedTaskException", exArgs.Exception.ToString());
            exArgs.SetObserved();
        };

        WindowsFormsSettings.ForceDirectXPaint();
        WindowsFormsSettings.DefaultFont = new Font("Segoe UI", 10f);
        UserLookAndFeel.Default.SetSkinStyle("WXI", "Darkness");

        var services = new ServiceCollection();
        var dbPath = ResolveDatabasePath(isHeadlessTemp);
        services.AddDbContextFactory<KuyumcuDbContext>(options =>
            options.UseSqlite($"Data Source={dbPath}"));

        services.AddSingleton<GoldMathEngine>();
        services.AddSingleton<IGoldPricingService>(sp => sp.GetRequiredService<GoldMathEngine>());
        services.AddSingleton<HedgeAnalyzer>();
        services.AddSingleton<TurkishJewelryCommandParser>();
        services.AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(6) });
        services.AddSingleton<LiveRateService>();
        services.AddSingleton<ILiveRateService>(sp => sp.GetRequiredService<LiveRateService>());
        services.AddSingleton<AiEngineOptions>();
        services.AddSingleton<SessionContext>();
        services.AddSingleton<AutonomousMemoryService>();
        services.AddSingleton<NisaLocalLlmEngine>();
        services.AddSingleton<NisaWorkingMemory>();
        services.AddSingleton<NisaSkillCatalog>();
        services.AddSingleton<NisaToolRegistry>();
        services.AddSingleton<NisaTraceOptimizer>();
        services.AddSingleton<NisaMonitorOperative>();
        services.AddSingleton<JarvisVoiceService>();
        services.AddSingleton<JarvisActionDispatcher>();
        services.AddScoped<LocalAiKnowledgeService>();
        services.AddSingleton<IChatClient, LocalJewelryChatClient>();

        int smokeExitCode = 0;
        using (var serviceProvider = services.BuildServiceProvider())
        {
            // Seed portable SQLite database & run initial autonomous learning before opening main window
            var dbFactory = serviceProvider.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
            SeedData.EnsureSeededAsync(dbFactory).GetAwaiter().GetResult();
            var autoMemory = serviceProvider.GetRequiredService<AutonomousMemoryService>();
            autoMemory.AnalyzeAndLearnFromStoreHistoryAsync().GetAwaiter().GetResult();

            // Start real-time Gold & FX API auto-refresh every 5 seconds (skip in smoke/capture mode)
            var rateService = serviceProvider.GetRequiredService<LiveRateService>();
            if (!isHeadlessTemp)
                rateService.StartAutoRefresh(TimeSpan.FromSeconds(5));

            // Register 100% local CPU + optional Ollama IChatClient for DevExpress AIChatControl
            var chatClient = serviceProvider.GetRequiredService<IChatClient>();
            AIExtensionsContainerDesktop.Default.RegisterChatClient(chatClient);

            var session = serviceProvider.GetRequiredService<SessionContext>();
            session.AuditErrorOccurred += err => WriteErrorLog("AuditError", err);
#if DEBUG
            if (isCaptureDocs)
            {
                int code = 0;
                try
                {
                    if (!session.TryLogin("1234"))
                        throw new InvalidOperationException("Capture login failed.");

                    var ssDir = Path.Combine(captureOutDir, "screenshots");
                    var pdfDir = Path.Combine(captureOutDir, "ornek_raporlar");
                    Directory.CreateDirectory(ssDir);
                    Directory.CreateDirectory(pdfDir);

                    using var form = new MainForm(serviceProvider, enableBackgroundAgents: false);
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(20, 20);
                    form.WindowState = FormWindowState.Normal;
                    form.Size = new Size(1440, 860);
                    form.Shown += async (_, _) =>
                    {
                        try
                        {
                            var pages = new (string Key, string File)[]
                            {
                                ("pos", "01_altin_satis_pos.png"),
                                ("dashboard", "02_yonetim_ozeti_dashboard.png"),
                                ("inventory", "03_stok_envanter.png"),
                                ("accounts", "04_cari_hesaplar.png"),
                                ("custodial", "05_emanet_tamir.png"),
                                ("reports", "06_raporlar_fisler.png"),
                                ("ai-studio", "07_nisa_yapay_zeka.png")
                            };
                            foreach (var (key, fileName) in pages)
                            {
                                await form.SmokeNavigateAsync(key);
                                await Task.Delay(700);
                                form.PerformLayout();
                                form.Invalidate(true);
                                form.Update();
                                Application.DoEvents();
                                using var bmp = new Bitmap(form.Width, form.Height);
                                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                                bmp.Save(Path.Combine(ssDir, fileName), System.Drawing.Imaging.ImageFormat.Png);
                            }

                            // Capture Customer Display Form
                            using (var display = new CustomerDisplayForm(rateService))
                            {
                                display.StartPosition = FormStartPosition.Manual;
                                display.Location = new Point(60, 60);
                                display.Size = new Size(1280, 760);
                                display.Show();
                                await Task.Delay(600);
                                display.Update();
                                Application.DoEvents();
                                using var dbmp = new Bitmap(display.Width, display.Height);
                                display.DrawToBitmap(dbmp, new Rectangle(0, 0, display.Width, display.Height));
                                dbmp.Save(Path.Combine(ssDir, "08_musteri_vitrin_ekrani.png"), System.Drawing.Imaging.ImageFormat.Png);
                                display.Close();
                            }

                            // Export all 5 sample PDF reports from seeded DB
                            await using var db = await dbFactory.CreateDbContextAsync();
                            var sampleTx = await db.SaleTransactions
                                .Include(t => t.SaleLines)
                                .Include(t => t.TradeInLines)
                                .OrderByDescending(t => t.TradeInLines.Count)
                                .ThenByDescending(t => t.Id)
                                .FirstOrDefaultAsync();
                            if (sampleTx != null)
                            {
                                using var r1 = new TradeInReceiptReport(sampleTx);
                                r1.ExportToPdf(Path.Combine(pdfDir, "01_alis_satis_fisi.pdf"));
                            }

                            var sampleProd = await db.Products.OrderBy(p => p.Id).FirstOrDefaultAsync();
                            if (sampleProd != null)
                            {
                                using var r2 = new GoldCertificateReport(sampleProd, "Ahmet Yılmaz");
                                r2.ExportToPdf(Path.Combine(pdfDir, "02_altin_sertifikasi.pdf"));
                            }

                            var sampleAcc = await db.Accounts
                                .Include(a => a.Movements)
                                .OrderByDescending(a => a.Movements.Count)
                                .FirstOrDefaultAsync();
                            if (sampleAcc != null)
                            {
                                using var r3 = new AccountStatementReport(sampleAcc, sampleAcc.Movements.ToList());
                                r3.ExportToPdf(Path.Combine(pdfDir, "03_cari_ekstre.pdf"));
                            }

                            var sampleOrder = await db.CustodialOrders.OrderBy(o => o.Id).FirstOrDefaultAsync();
                            if (sampleOrder != null)
                            {
                                using var r4 = new CustodialTicketReport(sampleOrder);
                                r4.ExportToPdf(Path.Combine(pdfDir, "04_emanet_tamir_fisi.pdf"));
                            }

                            var allTx = await db.SaleTransactions.Include(t => t.SaleLines).Include(t => t.TradeInLines).ToListAsync();
                            var hasRate = (await db.GoldRates.FirstOrDefaultAsync(r => r.Code == "HAS"))?.SellPrice ?? 0m;
                            var hedge = serviceProvider.GetRequiredService<HedgeAnalyzer>().Analyze(allTx, hasRate);
                            using var r5 = new EndOfDayHasReport(allTx, hedge, hasRate);
                            r5.ExportToPdf(Path.Combine(pdfDir, "05_gun_sonu_has_raporu.pdf"));
                        }
                        catch (Exception ex)
                        {
                            code = 1;
                            WriteErrorLog("CaptureDocs", ex.ToString());
                            Console.Error.WriteLine(ex);
                        }
                        finally
                        {
                            form.Close();
                        }
                    };
                    Application.Run(form);
                }
                catch (Exception ex)
                {
                    code = 1;
                    WriteErrorLog("CaptureDocsStartup", ex.ToString());
                }
                finally
                {
                    rateService.StopAutoRefresh();
                    try
                    {
                        SqliteConnection.ClearAllPools();
                        if (File.Exists(dbPath)) File.Delete(dbPath);
                    }
                    catch { }
                    File.WriteAllText(Path.Combine(captureOutDir, "capture_result.txt"), code == 0 ? "OK" : "FAIL");
                }
                smokeExitCode = code;
            }
            else if (isSmoke)
            {
                int code = 0;
                var log = new System.Text.StringBuilder();
                Application.ThreadException += (_, ea) =>
                {
                    code = 1;
                    log.AppendLine($"ThreadException: {ea.Exception}");
                    WriteErrorLog("SmokeThreadException", ea.Exception.ToString());
                    Console.Error.WriteLine(ea.Exception);
                };
                try
                {
                    if (!session.TryLogin("1234"))
                        throw new InvalidOperationException("Smoke login failed.");

                    using var form = new MainForm(serviceProvider, enableBackgroundAgents: false);
                    form.Shown += async (_, _) =>
                    {
                        try
                        {
                            foreach (var key in new[] { "pos", "dashboard", "inventory", "accounts", "custodial", "ai-studio", "reports", "pos" })
                            {
                                await form.SmokeNavigateAsync(key);
                                await Task.Delay(400);
                                Application.DoEvents();
                            }
                        }
                        catch (Exception ex)
                        {
                            code = 1;
                            log.AppendLine($"NavigationException: {ex}");
                            Console.Error.WriteLine(ex);
                        }
                        finally
                        {
                            form.Close();
                        }
                    };
                    Application.Run(form);
                }
                catch (Exception ex)
                {
                    code = 1;
                    log.AppendLine($"StartupException: {ex}");
                    Console.Error.WriteLine(ex);
                }
                finally
                {
                    rateService.StopAutoRefresh();
                    try
                    {
                        SqliteConnection.ClearAllPools();
                        if (isSmoke && File.Exists(dbPath))
                            File.Delete(dbPath);
                    }
                    catch (Exception cleanupEx)
                    {
                        WriteErrorLog("SmokeCleanup", cleanupEx.Message);
                    }
                    File.WriteAllText(
                        Path.Combine(AppContext.BaseDirectory, "smoke_result.txt"),
                        code == 0 ? "OK" : log.ToString());
                }
                smokeExitCode = code;
            }
            else
            {
                if (!session.ShowLoginDialog())
                {
                    rateService.StopAutoRefresh();
                    return;
                }

                Application.Run(new MainForm(serviceProvider));
                rateService.StopAutoRefresh();
            }
#else
            if (!session.ShowLoginDialog())
            {
                rateService.StopAutoRefresh();
                return;
            }

            Application.Run(new MainForm(serviceProvider));
            rateService.StopAutoRefresh();
#endif
        }
#if DEBUG
        if (isSmoke || isCaptureDocs)
            Environment.Exit(smokeExitCode);
#endif
    }
}
