using System.Net;
using System.Text;
using KuyumcuAI.Core.Infrastructure.Persistence;
using KuyumcuAI.Core.Infrastructure.Rates;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace KuyumcuAI.Tests;

public class LiveRateParserTests
{
    [Fact]
    public void ParseTruncgilJson_V4NumericFormat_ParsesAllRatesAndChange()
    {
        const string v4Json = """
        {
          "Update_Date": "2026-12-13 21:24:01",
          "USD": { "Buying": 51.1934, "Selling": 51.2101, "Change": 0.2 },
          "EUR": { "Buying": 55.2403, "Selling": 55.2684, "Change": 0.3 },
          "HAS": { "Buying": 6093.33, "Selling": 6094.38, "Change": 0.95 },
          "YIA": { "Buying": 5685.69, "Selling": 5893.37, "Change": 2.67 },
          "14AYARALTIN": { "Buying": 3410.12, "Selling": 4589.03, "Change": 2.36 },
          "CEYREKALTIN": { "Buying": 10157, "Selling": 10290, "Change": 2.54 },
          "YARIMALTIN": { "Buying": 20126, "Selling": 20550, "Change": 2.51 },
          "TAMALTIN": { "Buying": 40408, "Selling": 41005, "Change": 2.59 },
          "ATAALTIN": { "Buying": 41720, "Selling": 42137, "Change": 2.67 }
        }
        """;

        var rates = LiveRateService.ParseTruncgilJson(v4Json, out var updateDate);

        Assert.Equal("2026-12-13 21:24:01", updateDate);
        Assert.Equal(9, rates.Count);
        var has = rates.Single(r => r.Code == "HAS");
        Assert.Equal(6093.33m, has.BuyPrice);
        Assert.Equal(6094.38m, has.SellPrice);
        Assert.Equal(0.95m, has.ChangePercent);
    }

    [Fact]
    public void ParseTruncgilJson_V3TurkishStringFormat_ParsesThousandsAndDecimals()
    {
        const string sampleJson = """
        {
          "Update_Date": "2026-12-13 21:00:03",
          "USD": { "Alış": "51,1934", "Satış": "51,2101" },
          "EUR": { "Alış": "55,2403", "Satış": "55,2684" },
          "gram-has-altin": { "Alış": "6.093,33", "Satış": "6.094,38" },
          "22-ayar-bilezik": { "Alış": "5.685,69", "Satış": "5.893,37" },
          "14-ayar-altin": { "Alış": "3.410,12", "Satış": "4.589,03" },
          "ceyrek-altin": { "Alış": "10.157,00", "Satış": "10.290,00" },
          "yarim-altin": { "Alış": "20.126,00", "Satış": "20.550,00" },
          "tam-altin": { "Alış": "40.408,00", "Satış": "41.005,00" },
          "ata-altin": { "Alış": "41.720,00", "Satış": "42.137,00" }
        }
        """;

        var rates = LiveRateService.ParseTruncgilJson(sampleJson);

        Assert.Equal(9, rates.Count);
        var ceyrek = rates.Single(r => r.Code == "CEYREK");
        Assert.Equal(10157.00m, ceyrek.BuyPrice);
        Assert.Equal(10290.00m, ceyrek.SellPrice);
    }

    [Fact]
    public void ParseTruncgilJson_DotDecimalStringValues_ParsesAccuratelyWithoutScalingBug()
    {
        const string json = """
        {
          "Update_Date": "2026-12-14 12:00:00",
          "USD": { "Buying": "38.45", "Selling": "38.75", "Change": "0.15" },
          "HAS": { "Buying": "6093.33", "Selling": "6094.38", "Change": "0.95" }
        }
        """;

        var rates = LiveRateService.ParseTruncgilJson(json);
        var has = rates.Single(r => r.Code == "HAS");
        var usd = rates.Single(r => r.Code == "USD");

        Assert.Equal(6093.33m, has.BuyPrice);
        Assert.Equal(6094.38m, has.SellPrice);
        Assert.Equal(38.45m, usd.BuyPrice);
        Assert.Equal(38.75m, usd.SellPrice);
    }

    [Fact]
    public void ParseTruncgilJson_InvertedOrZeroQuotes_AreFilteredOut()
    {
        const string badJson = """
        {
          "USD": { "Buying": 40.00, "Selling": 38.00 },
          "EUR": { "Buying": 0, "Selling": 42.00 },
          "HAS": { "Buying": 3440.00, "Selling": 3485.00 }
        }
        """;

        var rates = LiveRateService.ParseTruncgilJson(badJson);

        Assert.Single(rates);
        Assert.Equal("HAS", rates[0].Code);
    }

    [Fact]
    public void ParseTruncgilJson_DotDecimalChangePercentString_ParsesWithoutScaling()
    {
        const string v4PctJson = """
        {
          "HAS": { "Buying": "6093.33", "Selling": "6094.38", "Change": "%0.95" }
        }
        """;

        var rates = LiveRateService.ParseTruncgilJson(v4PctJson);

        Assert.Single(rates);
        Assert.Equal(0.95m, rates[0].ChangePercent);
    }

    [Fact]
    public async Task FetchLiveRatesFromApiAsync_InitialSyncFromStaleSeedSucceeds_ThenCircuitBreakerBlocksSpike()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"kuyumcu_rates_{Guid.NewGuid():N}.db");
        try
        {
            var services = new ServiceCollection();
            services.AddDbContextFactory<KuyumcuDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
            await using var sp = services.BuildServiceProvider();
            var dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
            await SeedData.EnsureSeededAsync(dbFactory);

            var payload1 = """
            {
              "Update_Date": "2026-12-15 00:10:00",
              "HAS": { "Buying": 6093.33, "Selling": 6094.38, "Change": 0.95 }
            }
            """;
            var payload2 = """
            {
              "Update_Date": "2026-12-15 00:10:05",
              "HAS": { "Buying": 9800.00, "Selling": 9999.00, "Change": 64.0 }
            }
            """;

            var handler = new QueueHttpHandler(payload1, payload2);
            using var http = new HttpClient(handler);
            using var rateService = new LiveRateService(dbFactory, http);

            var firstOk = await rateService.FetchLiveRatesFromApiAsync();
            Assert.True(firstOk);
            Assert.True(rateService.IsLiveApiConnected);
            var afterFirst = await rateService.GetRateAsync("HAS");
            Assert.Equal(6094.38m, afterFirst?.SellPrice);

            var secondOk = await rateService.FetchLiveRatesFromApiAsync();
            Assert.False(secondOk);
            Assert.False(rateService.IsLiveApiConnected);
            var afterSpike = await rateService.GetRateAsync("HAS");
            Assert.Equal(6094.38m, afterSpike?.SellPrice);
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

    [Fact]
    public async Task FetchLiveRatesFromApiAsync_OfflineErrorChange_FiresOnRatesUpdatedOncePerDistinctError()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"kuyumcu_offline_{Guid.NewGuid():N}.db");
        try
        {
            var services = new ServiceCollection();
            services.AddDbContextFactory<KuyumcuDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
            await using var sp = services.BuildServiceProvider();
            var dbFactory = sp.GetRequiredService<IDbContextFactory<KuyumcuDbContext>>();
            await SeedData.EnsureSeededAsync(dbFactory);

            var handler = new StatusQueueHttpHandler(
                (HttpStatusCode.ServiceUnavailable, "down1"),
                (HttpStatusCode.ServiceUnavailable, "down2"),
                (HttpStatusCode.BadGateway, "badgw"));
            using var http = new HttpClient(handler);
            using var rateService = new LiveRateService(dbFactory, http);

            int notifications = 0;
            rateService.OnRatesUpdated += () => notifications++;

            Assert.False(await rateService.FetchLiveRatesFromApiAsync());
            var err1 = rateService.LastError;
            Assert.Contains("503", err1);
            Assert.Equal(1, notifications);

            // Identical offline error must not spam subscribers
            Assert.False(await rateService.FetchLiveRatesFromApiAsync());
            Assert.Equal(err1, rateService.LastError);
            Assert.Equal(1, notifications);

            // Distinct offline error must trigger OnRatesUpdated again
            Assert.False(await rateService.FetchLiveRatesFromApiAsync());
            Assert.Contains("502", rateService.LastError);
            Assert.Equal(2, notifications);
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

    private sealed class StatusQueueHttpHandler(params (HttpStatusCode Code, string Body)[] responses) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Code, string Body)> _queue = new(responses);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var (code, body) = _queue.Count > 0 ? _queue.Dequeue() : (HttpStatusCode.ServiceUnavailable, "");
            return Task.FromResult(new HttpResponseMessage(code)
            {
                Content = new StringContent(body, Encoding.UTF8, "text/plain")
            });
        }
    }

    private sealed class QueueHttpHandler(params string[] payloads) : HttpMessageHandler
    {
        private readonly Queue<string> _queue = new(payloads);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = _queue.Count > 0 ? _queue.Dequeue() : "{}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }
}
