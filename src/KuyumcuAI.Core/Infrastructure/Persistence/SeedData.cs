using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;
using KuyumcuAI.Core.Domain.Services;
using KuyumcuAI.Core.Infrastructure.AI;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuAI.Core.Infrastructure.Persistence;

public static class SeedData
{
    public static async Task EnsureSeededAsync(IDbContextFactory<KuyumcuDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.Database.EnsureCreatedAsync();

        // Ensure AuditLogs table exists on existing pre-Phase2 SQLite databases without dropping user data
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS AuditLogs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                CreatedAt TEXT NOT NULL,
                ActorName TEXT NOT NULL,
                ActorRole TEXT NOT NULL,
                Action TEXT NOT NULL,
                Details TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_AuditLogs_CreatedAt ON AuditLogs (CreatedAt);
            CREATE TABLE IF NOT EXISTS AiInteractionTraces (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                CreatedAt TEXT NOT NULL,
                UserUtterance TEXT NOT NULL,
                ResolvedAction TEXT NOT NULL,
                EngineUsed TEXT NOT NULL,
                LatencyMs INTEGER NOT NULL,
                Succeeded INTEGER NOT NULL,
                CorrectionNote TEXT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_AiInteractionTraces_CreatedAt ON AiInteractionTraces (CreatedAt);
            CREATE INDEX IF NOT EXISTS IX_SaleLines_ProductId ON SaleLines (ProductId);
            CREATE INDEX IF NOT EXISTS IX_CustodialOrders_DueDate ON CustodialOrders (DueDate);
            CREATE INDEX IF NOT EXISTS IX_AiKnowledgeRules_Category ON AiKnowledgeRules (Category);
            CREATE INDEX IF NOT EXISTS IX_AiKnowledgeRules_Title ON AiKnowledgeRules (Title);
            CREATE INDEX IF NOT EXISTS IX_Accounts_Name ON Accounts (Name);
            """);

        await using var seedTx = await db.Database.BeginTransactionAsync();

        if (!await db.GoldRates.AnyAsync())
        {
            db.GoldRates.AddRange(
                new GoldRate { Code = "HAS", DisplayName = "Has Altın (995/999.9)", BuyPrice = 3440m, SellPrice = 3485m, SpreadPercent = 1.30m },
                new GoldRate { Code = "AYAR22", DisplayName = "22 Ayar Bilezik (916)", BuyPrice = 3135m, SellPrice = 3245m, SpreadPercent = 3.50m },
                new GoldRate { Code = "AYAR14", DisplayName = "14 Ayar Altın (585)", BuyPrice = 1995m, SellPrice = 2480m, SpreadPercent = 4.20m },
                new GoldRate { Code = "CEYREK", DisplayName = "Çeyrek Altın (Yeni)", BuyPrice = 5610m, SellPrice = 5790m, SpreadPercent = 3.20m },
                new GoldRate { Code = "YARIM", DisplayName = "Yarım Altın (Yeni)", BuyPrice = 11220m, SellPrice = 11580m, SpreadPercent = 3.20m },
                new GoldRate { Code = "TAM", DisplayName = "Tam Altın (Yeni)", BuyPrice = 22440m, SellPrice = 23140m, SpreadPercent = 3.10m },
                new GoldRate { Code = "ATA", DisplayName = "Ata Lira (Cumhuriyet)", BuyPrice = 23100m, SellPrice = 23820m, SpreadPercent = 3.10m },
                new GoldRate { Code = "USD", DisplayName = "Amerikan Doları (USD/TRY)", BuyPrice = 38.40m, SellPrice = 38.75m, SpreadPercent = 0.90m },
                new GoldRate { Code = "EUR", DisplayName = "Euro (EUR/TRY)", BuyPrice = 41.60m, SellPrice = 42.10m, SpreadPercent = 1.20m }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Products.AnyAsync())
        {
            db.Products.AddRange(
                new Product { Barcode = "KYM-22B-015", Name = "Adana Burma Bilezik 15 gr", Category = GoldCategory.BurmaBilezik, Karat = PurityKarat.Ayar22, Milyem = 0.916m, Gram = 15.00m, WorkmanshipMilyem = 0.018m, StockQuantity = 8, CriticalStockLevel = 3, CostHasGram = 13.89m, Notes = "Klasik 2'li burma" },
                new Product { Barcode = "KYM-22B-020", Name = "Adana Burma Bilezik 20 gr", Category = GoldCategory.BurmaBilezik, Karat = PurityKarat.Ayar22, Milyem = 0.916m, Gram = 20.00m, WorkmanshipMilyem = 0.018m, StockQuantity = 12, CriticalStockLevel = 4, CostHasGram = 18.52m, Notes = "En çok satan düğün burması" },
                new Product { Barcode = "KYM-22B-025", Name = "Üçlü Burma Bilezik 25 gr", Category = GoldCategory.BurmaBilezik, Karat = PurityKarat.Ayar22, Milyem = 0.916m, Gram = 25.00m, WorkmanshipMilyem = 0.020m, StockQuantity = 5, CriticalStockLevel = 2, CostHasGram = 23.18m, Notes = "3'lü burma" },
                new Product { Barcode = "KYM-22T-030", Name = "Trabzon Hasır Bilezik 30 gr", Category = GoldCategory.BurmaBilezik, Karat = PurityKarat.Ayar22, Milyem = 0.916m, Gram = 30.00m, WorkmanshipMilyem = 0.035m, StockQuantity = 2, CriticalStockLevel = 3, CostHasGram = 28.05m, Notes = "El örmesi Trabzon hasırı" },
                new Product { Barcode = "KYM-24K-001", Name = "Gram Altın 1 gr (24 Ayar)", Category = GoldCategory.KulceGram, Karat = PurityKarat.Ayar24, Milyem = 0.995m, Gram = 1.00m, WorkmanshipMilyem = 0.006m, StockQuantity = 35, CriticalStockLevel = 10, CostHasGram = 0.998m, Notes = "Nadir / IAR sertifikalı" },
                new Product { Barcode = "KYM-24K-005", Name = "Külçe Altın 5 gr (24 Ayar)", Category = GoldCategory.KulceGram, Karat = PurityKarat.Ayar24, Milyem = 0.995m, Gram = 5.00m, WorkmanshipMilyem = 0.005m, StockQuantity = 14, CriticalStockLevel = 4, CostHasGram = 4.985m, Notes = "Vakumlu paket" },
                new Product { Barcode = "KYM-24K-010", Name = "Külçe Altın 10 gr (24 Ayar)", Category = GoldCategory.KulceGram, Karat = PurityKarat.Ayar24, Milyem = 0.995m, Gram = 10.00m, WorkmanshipMilyem = 0.004m, StockQuantity = 9, CriticalStockLevel = 3, CostHasGram = 9.96m, Notes = "Seri numaralı" },
                new Product { Barcode = "KYM-24K-050", Name = "Yatırım Külçesi 50 gr (999.9)", Category = GoldCategory.KulceGram, Karat = PurityKarat.Ayar24, Milyem = 0.9999m, Gram = 50.00m, WorkmanshipMilyem = 0.003m, StockQuantity = 3, CriticalStockLevel = 2, CostHasGram = 50.02m, Notes = "999.9 Saf Has" },
                new Product { Barcode = "KYM-SRF-001", Name = "Darphane Çeyrek Altın", Category = GoldCategory.Sarrafiye, Karat = PurityKarat.Ayar22, Milyem = 0.916m, Gram = 1.75m, WorkmanshipMilyem = 0.025m, StockQuantity = 28, CriticalStockLevel = 10, CostHasGram = 1.61m, Notes = "Yeni tarihli" },
                new Product { Barcode = "KYM-SRF-002", Name = "Darphane Yarım Altın", Category = GoldCategory.Sarrafiye, Karat = PurityKarat.Ayar22, Milyem = 0.916m, Gram = 3.50m, WorkmanshipMilyem = 0.022m, StockQuantity = 16, CriticalStockLevel = 5, CostHasGram = 3.22m, Notes = "Yeni tarihli" },
                new Product { Barcode = "KYM-SRF-004", Name = "Darphane Tam Altın", Category = GoldCategory.Sarrafiye, Karat = PurityKarat.Ayar22, Milyem = 0.916m, Gram = 7.00m, WorkmanshipMilyem = 0.020m, StockQuantity = 11, CriticalStockLevel = 4, CostHasGram = 6.44m, Notes = "Yeni tarihli" },
                new Product { Barcode = "KYM-SRF-005", Name = "Ata Lira Cumhuriyet Altını", Category = GoldCategory.Sarrafiye, Karat = PurityKarat.Ayar22, Milyem = 0.916m, Gram = 7.21m, WorkmanshipMilyem = 0.022m, StockQuantity = 7, CriticalStockLevel = 3, CostHasGram = 6.64m, Notes = "Kulpsuz" },
                new Product { Barcode = "KYM-14T-003", Name = "Tektaş Yüzük 14 Ayar", Category = GoldCategory.Taki14K, Karat = PurityKarat.Ayar14, Milyem = 0.585m, Gram = 3.50m, WorkmanshipMilyem = 0.085m, WorkmanshipTl = 1400m, StockQuantity = 6, CriticalStockLevel = 2, CostHasGram = 2.25m, Notes = "Baget / Tektaş montür" },
                new Product { Barcode = "KYM-14T-006", Name = "Dorika Toplu Kolye 14 Ayar", Category = GoldCategory.Taki14K, Karat = PurityKarat.Ayar14, Milyem = 0.585m, Gram = 6.00m, WorkmanshipMilyem = 0.070m, WorkmanshipTl = 950m, StockQuantity = 4, CriticalStockLevel = 2, CostHasGram = 3.80m, Notes = "İtalyan zincir" },
                new Product { Barcode = "KYM-14T-012", Name = "Kelepçe Bileklik 14 Ayar", Category = GoldCategory.Taki14K, Karat = PurityKarat.Ayar14, Milyem = 0.585m, Gram = 12.00m, WorkmanshipMilyem = 0.065m, WorkmanshipTl = 1800m, StockQuantity = 2, CriticalStockLevel = 3, CostHasGram = 7.50m, Notes = "Kritik stok uyarısı" },
                new Product { Barcode = "KYM-14T-018", Name = "Gelin Gerdanlık Seti 14 Ayar", Category = GoldCategory.Taki14K, Karat = PurityKarat.Ayar14, Milyem = 0.585m, Gram = 18.00m, WorkmanshipMilyem = 0.080m, WorkmanshipTl = 3200m, StockQuantity = 3, CriticalStockLevel = 1, CostHasGram = 11.40m, Notes = "Düğün seti" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Accounts.AnyAsync())
        {
            var accounts = new List<Account>
            {
                new() { Name = "Kapalıçarşı Altın Toptan A.Ş.", Phone = "0212 511 40 20", Type = AccountType.Toptanci, HasBalance = -42.50m, TlBalance = -18500m, UsdBalance = 0m, Notes = "Ana 22K burma ve has tedarikçisi" },
                new() { Name = "Anadolu Rafineri & Külçe", Phone = "0212 522 88 10", Type = AccountType.Toptanci, HasBalance = 15.00m, TlBalance = 0m, UsdBalance = 1200m, Notes = "24K külçe ve hurda ramat" },
                new() { Name = "Usta Murat Hasır Atölyesi", Phone = "0532 410 90 12", Type = AccountType.Atolye, HasBalance = -8.20m, TlBalance = -4500m, UsdBalance = 0m, Notes = "Trabzon hasırı & tamir atölyesi" },
                new() { Name = "Mehmet Karahan (VIP Müşteri)", Phone = "0533 219 45 67", Type = AccountType.Musteri, HasBalance = 10.00m, TlBalance = 25000m, UsdBalance = 500m, Notes = "Düğün alışverişi peşin/emanet müşterisi" },
                new() { Name = "Ayşe Demirci", Phone = "0542 874 33 19", Type = AccountType.Musteri, HasBalance = 0m, TlBalance = 4200m, UsdBalance = 0m, Notes = "Sadık takas müşterisi" },
                new() { Name = "Perakende Kasa Müşterisi", Phone = "-", Type = AccountType.Musteri, HasBalance = 0m, TlBalance = 0m, UsdBalance = 0m, Notes = "Genel tezgah müşterisi" }
            };
            db.Accounts.AddRange(accounts);
            db.AccountMovements.AddRange(
                new AccountMovement { Account = accounts[0], Date = DateTime.Now.AddDays(-2), HasDelta = -42.50m, TlDelta = -18500m, Description = "5 adet 22K Burma sevkiyatı borç bakiyesi" },
                new AccountMovement { Account = accounts[3], Date = DateTime.Now.AddDays(-1), HasDelta = 10.00m, TlDelta = 25000m, Description = "Düğün paketi ön kapora emanet" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.CustodialOrders.AnyAsync())
        {
            db.CustodialOrders.AddRange(
                new CustodialOrder { OrderNo = "EMN-2026-01", CustomerName = "Zeynep Kaya", Phone = "0535 612 88 01", OrderKind = "Tamir / Ölçü", Description = "14K Tektaş yüzük 14 numaradan 12 numaraya daraltma", Karat = PurityKarat.Ayar14, Gram = 3.45m, DepositTl = 0m, DueDate = DateTime.Today.AddDays(1), Status = CustodialStatus.Atolyede },
                new CustodialOrder { OrderNo = "EMN-2026-02", CustomerName = "Mehmet Karahan", Phone = "0533 219 45 67", OrderKind = "Emanet", Description = "2 adet 20 gr Adana Burma + 1 Ata Lira düğün emaneti", Karat = PurityKarat.Ayar22, Gram = 47.21m, DepositTl = 25000m, DepositHas = 10.00m, DueDate = DateTime.Today.AddDays(5), Status = CustodialStatus.Hazir },
                new CustodialOrder { OrderNo = "EMN-2026-03", CustomerName = "Fatma Yıldız", Phone = "0544 301 19 44", OrderKind = "Sipariş", Description = "Özel 30 gr Trabzon Hasırı bileklik siparişi", Karat = PurityKarat.Ayar22, Gram = 30.00m, DepositTl = 15000m, DueDate = DateTime.Today.AddDays(4), Status = CustodialStatus.TeslimAlindi },
                new CustodialOrder { OrderNo = "EMN-2026-04", CustomerName = "Ahmet Şahin", Phone = "0532 908 77 11", OrderKind = "Tamir / Ölçü", Description = "22K kelepçe kilit mekanizması tamiri & cila", Karat = PurityKarat.Ayar22, Gram = 14.20m, DepositTl = 500m, DueDate = DateTime.Today, Status = CustodialStatus.Hazir }
            );
            await db.SaveChangesAsync();
        }

        // Idempotently seed all 36+ built-in Turkish jewelry expertise rules on new & existing DBs
        var existingTitles = (await db.AiKnowledgeRules
            .AsNoTracking()
            .Select(r => r.Title)
            .ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var masterMissing = MasterJewelryCorpus.GetMasterRules()
            .Where(r => !existingTitles.Contains(r.Title))
            .ToList();

        if (masterMissing.Count > 0)
        {
            db.AiKnowledgeRules.AddRange(masterMissing);
            await db.SaveChangesAsync();
        }

        if (!await db.SaleTransactions.AnyAsync())
        {
            var math = new GoldMathEngine();
            var rng = new Random(42);
            var hasSell = 3485m;
            var hasBuy = 3440m;
            var usdRate = 38.75m;

            var txs = new List<SaleTransaction>();
            // Seed 14 days of realistic transactions including today (so today has ~24g open has position for a compelling Hedge alert!)
            for (int d = 13; d >= 0; d--)
            {
                var date = DateTime.Today.AddDays(-d).AddHours(10 + (d % 6)).AddMinutes(15);
                var sales = new List<SaleLineInput>();
                var tradeIns = new List<TradeInLineInput>();

                if (d == 0)
                {
                    // Today's sales creating an actionable open has position (~23.8g)
                    sales.Add(new SaleLineInput("Adana Burma Bilezik 20 gr", GoldCategory.BurmaBilezik, PurityKarat.Ayar22, 20m, 0.916m, 2, 0.018m, 0m));
                    tradeIns.Add(new TradeInLineInput("14 Ayar Hurda Takı", PurityKarat.Ayar14, 22m, 0.585m, 0m));

                    var swap = math.CalculateSwapSummary(sales, tradeIns, hasSell, hasBuy, usdRate);
                    txs.Add(BuildTx($"FIS-{date:yyyyMMdd}-01", date, "Mehmet Karahan (VIP Müşteri)", "Nakit TL + Havale", hasSell, hasBuy, swap, "Düğün takası"));

                    var swap2 = math.CalculateSwapSummary(
                        new[] { new SaleLineInput("Darphane Tam Altın", GoldCategory.Sarrafiye, PurityKarat.Ayar22, 7.00m, 0.916m, 2, 0.020m, 0m) },
                        Array.Empty<TradeInLineInput>(),
                        hasSell, hasBuy, usdRate);
                    txs.Add(BuildTx($"FIS-{date:yyyyMMdd}-02", date.AddHours(2), "Perakende Kasa Müşterisi", "Kredi Kartı POS", hasSell, hasBuy, swap2, "Sarrafiye satışı"));
                }
                else
                {
                    var bQty = 1 + (d % 2);
                    sales.Add(new SaleLineInput("Adana Burma Bilezik 20 gr", GoldCategory.BurmaBilezik, PurityKarat.Ayar22, 20m, 0.916m, bQty, 0.018m, 0m));
                    if (d % 3 == 0)
                        sales.Add(new SaleLineInput("Darphane Çeyrek Altın", GoldCategory.Sarrafiye, PurityKarat.Ayar22, 1.75m, 0.916m, 2, 0.025m, 0m));
                    if (d % 2 == 1)
                        sales.Add(new SaleLineInput("Tektaş Yüzük 14 Ayar", GoldCategory.Taki14K, PurityKarat.Ayar14, 3.5m, 0.585m, 1, 0.085m, 1400m));

                    if (d % 2 == 0)
                        tradeIns.Add(new TradeInLineInput("14 Ayar Eski Bilezik Hurda", PurityKarat.Ayar14, 10m + rng.Next(2, 12), 0.585m, 0m));
                    else if (d % 5 == 0)
                        tradeIns.Add(new TradeInLineInput("22 Ayar Hurda Bilezik", PurityKarat.Ayar22, 14m, 0.916m, 0m));

                    var swap = math.CalculateSwapSummary(sales, tradeIns, hasSell - d * 4m, hasBuy - d * 4m, usdRate);
                    txs.Add(BuildTx($"FIS-{date:yyyyMMdd}-01", date, d % 2 == 0 ? "Ayşe Demirci" : "Perakende Kasa Müşterisi", d % 3 == 0 ? "Kredi Kartı POS" : "Nakit TL", hasSell - d * 4m, hasBuy - d * 4m, swap, "Günlük kasa işlemi"));
                }
            }

            db.SaleTransactions.AddRange(txs);
            await db.SaveChangesAsync();
        }

        await seedTx.CommitAsync();
    }

    private static SaleTransaction BuildTx(
        string receiptNo,
        DateTime createdAt,
        string customerName,
        string paymentMethod,
        decimal hasSell,
        decimal hasBuy,
        SwapSummaryResult swap,
        string notes)
    {
        return new SaleTransaction
        {
            ReceiptNo = receiptNo,
            CreatedAt = createdAt,
            CustomerName = customerName,
            PaymentMethod = paymentMethod,
            TransactionType = swap.TransactionType,
            HasSellRateUsed = hasSell,
            HasBuyRateUsed = hasBuy,
            TotalSaleHas = swap.TotalSaleHasWithWorkmanship,
            TotalTradeInHas = swap.TotalTradeInHas,
            NetHasDiff = swap.NetHasDifference,
            TotalWorkmanshipHas = swap.TotalWorkmanshipHas,
            TotalTl = swap.NetPayableTl,
            TotalUsd = swap.NetPayableUsd,
            EstimatedProfitHas = swap.EstimatedProfitHas,
            EstimatedProfitTl = swap.EstimatedProfitTl,
            Notes = notes,
            SaleLines = swap.Sales.Select(s => new SaleLine
            {
                ProductId = s.Input.ProductId,
                ProductName = s.Input.ProductName,
                Category = s.Input.Category,
                Karat = s.Input.Karat,
                Milyem = s.Input.Milyem,
                Gram = s.Input.Gram,
                Quantity = s.Input.Quantity,
                WorkmanshipMilyem = s.Input.WorkmanshipMilyem,
                WorkmanshipTl = s.Input.WorkmanshipTl,
                PureHasGram = s.PureHasGram,
                TotalHasWithWorkmanship = s.TotalHasWithWorkmanship,
                LineTotalTl = s.LineTotalTl
            }).ToList(),
            TradeInLines = swap.TradeIns.Select(t => new TradeInLine
            {
                Description = t.Input.Description,
                Karat = t.Input.Karat,
                Milyem = t.Input.Milyem,
                Gram = t.Input.Gram,
                ScrapDeductionMilyem = t.Input.ScrapDeductionMilyem,
                EffectiveHasGram = t.EffectiveHasGram,
                LineTotalTl = t.LineTotalTl
            }).ToList()
        };
    }
}

