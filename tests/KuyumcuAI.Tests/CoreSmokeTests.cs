using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.AI;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Reporting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KuyumcuAI.Tests;

public class CoreSmokeTests
{
    [Fact]
    public async Task SeedData_And_LocalJewelryChatClient_And_Reports_WorkEndToEnd()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"kuyumcu_test_{Guid.NewGuid():N}.db");
        try
        {
            var services = new ServiceCollection();
            services.AddDbContextFactory<KuyumcuDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
            services.AddSingleton<GoldMathEngine>();
            services.AddSingleton<HedgeAnalyzer>();
            services.AddSingleton<TurkishJewelryCommandParser>();
            services.AddSingleton<AiEngineOptions>();
            services.AddScoped<LocalAiKnowledgeService>();
            services.AddSingleton<HttpClient>();
            services.AddScoped<LocalJewelryChatClient>();

            await using var sp = services.BuildServiceProvider();
            var dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
            await SeedData.EnsureSeededAsync(dbFactory);

            await using var db = await dbFactory.CreateDbContextAsync();
            Assert.True(await db.Products.CountAsync() >= 16);
            Assert.True(await db.SaleTransactions.CountAsync() >= 14);

            // Verify LocalJewelryChatClient returns substantive response in pure CPU mode
            var chat = sp.GetRequiredService<LocalJewelryChatClient>();
            var reply = await chat.GetResponseAsync(new[]
            {
                new ChatMessage(ChatRole.User, "Bugünkü açık has pozisyonumu analiz et")
            });
            Assert.False(string.IsNullOrWhiteSpace(reply.Text));
            Assert.Contains("Has", reply.Text);

            // Verify XtraReport documents generate cleanly without exceptions
            var lastTx = await db.SaleTransactions
                .Include(t => t.SaleLines)
                .Include(t => t.TradeInLines)
                .FirstAsync();
            using var receipt = new TradeInReceiptReport(lastTx);
            receipt.CreateDocument();
            Assert.True(receipt.Pages.Count >= 1);

            var prod = await db.Products.FirstAsync();
            using var cert = new GoldCertificateReport(prod);
            cert.CreateDocument();
            Assert.True(cert.Pages.Count >= 1);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                try { File.Delete(dbPath); } catch { }
            }
        }
    }
}
