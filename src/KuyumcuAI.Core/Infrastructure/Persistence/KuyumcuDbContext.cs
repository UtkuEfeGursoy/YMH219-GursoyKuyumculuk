using KuyumcuAI.Core.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuAI.Core.Infrastructure.Persistence;

public class KuyumcuDbContext : DbContext
{
    public KuyumcuDbContext(DbContextOptions<KuyumcuDbContext> options) : base(options)
    {
    }

    public DbSet<Product> Products => Set<Product>();
    public DbSet<GoldRate> GoldRates => Set<GoldRate>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<AccountMovement> AccountMovements => Set<AccountMovement>();
    public DbSet<SaleTransaction> SaleTransactions => Set<SaleTransaction>();
    public DbSet<SaleLine> SaleLines => Set<SaleLine>();
    public DbSet<TradeInLine> TradeInLines => Set<TradeInLine>();
    public DbSet<CustodialOrder> CustodialOrders => Set<CustodialOrder>();
    public DbSet<AiKnowledgeRule> AiKnowledgeRules => Set<AiKnowledgeRule>();
    public DbSet<AiInteractionTrace> AiInteractionTraces => Set<AiInteractionTrace>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Product>(e =>
        {
            e.HasIndex(x => x.Barcode).IsUnique();
            e.Property(x => x.Milyem).HasPrecision(10, 4);
            e.Property(x => x.Gram).HasPrecision(10, 3);
            e.Property(x => x.WorkmanshipMilyem).HasPrecision(10, 4);
            e.Property(x => x.WorkmanshipTl).HasPrecision(14, 2);
            e.Property(x => x.CostHasGram).HasPrecision(12, 4);
        });

        modelBuilder.Entity<GoldRate>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.BuyPrice).HasPrecision(14, 2);
            e.Property(x => x.SellPrice).HasPrecision(14, 2);
            e.Property(x => x.SpreadPercent).HasPrecision(6, 3);
        });

        modelBuilder.Entity<Account>(e =>
        {
            e.HasIndex(x => x.Name);
            e.Property(x => x.HasBalance).HasPrecision(12, 4);
            e.Property(x => x.TlBalance).HasPrecision(14, 2);
            e.Property(x => x.UsdBalance).HasPrecision(14, 2);
        });

        modelBuilder.Entity<SaleTransaction>(e =>
        {
            e.HasIndex(x => x.ReceiptNo).IsUnique();
            e.HasIndex(x => x.CreatedAt);
            e.Property(x => x.HasSellRateUsed).HasPrecision(14, 2);
            e.Property(x => x.HasBuyRateUsed).HasPrecision(14, 2);
            e.Property(x => x.TotalSaleHas).HasPrecision(12, 4);
            e.Property(x => x.TotalTradeInHas).HasPrecision(12, 4);
            e.Property(x => x.NetHasDiff).HasPrecision(12, 4);
            e.Property(x => x.TotalWorkmanshipHas).HasPrecision(12, 4);
            e.Property(x => x.TotalTl).HasPrecision(14, 2);
            e.Property(x => x.TotalUsd).HasPrecision(14, 2);
            e.Property(x => x.EstimatedProfitHas).HasPrecision(12, 4);
            e.Property(x => x.EstimatedProfitTl).HasPrecision(14, 2);
        });

        modelBuilder.Entity<SaleLine>(e =>
        {
            e.HasIndex(x => x.ProductId);
            e.Property(x => x.Milyem).HasPrecision(10, 4);
            e.Property(x => x.Gram).HasPrecision(10, 3);
            e.Property(x => x.WorkmanshipMilyem).HasPrecision(10, 4);
            e.Property(x => x.WorkmanshipTl).HasPrecision(14, 2);
            e.Property(x => x.PureHasGram).HasPrecision(12, 4);
            e.Property(x => x.TotalHasWithWorkmanship).HasPrecision(12, 4);
            e.Property(x => x.LineTotalTl).HasPrecision(14, 2);
        });

        modelBuilder.Entity<TradeInLine>(e =>
        {
            e.Property(x => x.Milyem).HasPrecision(10, 4);
            e.Property(x => x.Gram).HasPrecision(10, 3);
            e.Property(x => x.ScrapDeductionMilyem).HasPrecision(10, 4);
            e.Property(x => x.EffectiveHasGram).HasPrecision(12, 4);
            e.Property(x => x.LineTotalTl).HasPrecision(14, 2);
        });

        modelBuilder.Entity<AccountMovement>(e =>
        {
            e.HasIndex(x => x.Date);
            e.HasOne(x => x.Account)
                .WithMany(a => a.Movements)
                .HasForeignKey(x => x.AccountId)
                .OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.HasDelta).HasPrecision(12, 4);
            e.Property(x => x.TlDelta).HasPrecision(14, 2);
            e.Property(x => x.UsdDelta).HasPrecision(14, 2);
        });

        modelBuilder.Entity<CustodialOrder>(e =>
        {
            e.HasIndex(x => x.OrderNo).IsUnique();
            e.HasIndex(x => x.DueDate);
            e.Property(x => x.Gram).HasPrecision(10, 3);
            e.Property(x => x.DepositTl).HasPrecision(14, 2);
            e.Property(x => x.DepositHas).HasPrecision(12, 4);
        });

        modelBuilder.Entity<AiKnowledgeRule>(e =>
        {
            e.HasIndex(x => x.Category);
            e.HasIndex(x => x.Title);
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<AiInteractionTrace>(e =>
        {
            e.HasIndex(x => x.CreatedAt);
        });
    }
}

