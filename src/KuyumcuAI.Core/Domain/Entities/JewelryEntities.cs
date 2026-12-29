using KuyumcuAI.Core.Domain.Enums;

namespace KuyumcuAI.Core.Domain.Entities;

public class Product : BaseEntity
{
    public string Barcode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public GoldCategory Category { get; set; }
    public PurityKarat Karat { get; set; }
    public decimal Milyem { get; set; }
    public decimal Gram { get; set; }
    public decimal WorkmanshipMilyem { get; set; }
    public decimal WorkmanshipTl { get; set; }
    public int StockQuantity { get; set; }
    public int CriticalStockLevel { get; set; } = 3;
    public decimal CostHasGram { get; set; }
    public string Notes { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    public override string GetEntitySummary() =>
        $"{Barcode} - {Name} ({Gram:N3} gr, Milyem: {Milyem:0.####}, Stok: {StockQuantity})";

    public override bool IsValid(out string error)
    {
        if (string.IsNullOrWhiteSpace(Barcode))
        {
            error = "Barkod alanı boş bırakılamaz.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(Name))
        {
            error = "Ürün adı boş bırakılamaz.";
            return false;
        }
        if (Gram <= 0m)
        {
            error = "Ürün gramajı sıfırdan büyük olmalıdır.";
            return false;
        }
        if (Milyem <= 0m || Milyem > 1m)
        {
            error = "Milyem değeri 0 ile 1 arasında olmalıdır.";
            return false;
        }
        if (StockQuantity < 0)
        {
            error = "Stok miktarı negatif olamaz.";
            return false;
        }
        error = string.Empty;
        return true;
    }
}

public class GoldRate : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public decimal BuyPrice { get; set; }
    public decimal SellPrice { get; set; }
    public decimal SpreadPercent { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public override string GetEntitySummary() =>
        $"{DisplayName} ({Code}) — Alış: {BuyPrice:N2} ₺ / Satış: {SellPrice:N2} ₺";
}

public class Account : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public AccountType Type { get; set; }
    public decimal HasBalance { get; set; }
    public decimal TlBalance { get; set; }
    public decimal UsdBalance { get; set; }
    public string Notes { get; set; } = string.Empty;
    public List<AccountMovement> Movements { get; set; } = new();

    public override string GetEntitySummary() =>
        $"{Name} ({Type}) — Has: {HasBalance:N4} gr / TL: {TlBalance:N2} ₺";

    public override bool IsValid(out string error)
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            error = "Cari ünvanı / adı boş bırakılamaz.";
            return false;
        }
        error = string.Empty;
        return true;
    }
}

public class AccountMovement : BaseEntity
{
    public int AccountId { get; set; }
    public Account? Account { get; set; }
    public DateTime Date { get; set; } = DateTime.Now;
    public decimal HasDelta { get; set; }
    public decimal TlDelta { get; set; }
    public decimal UsdDelta { get; set; }
    public string Description { get; set; } = string.Empty;

    public override string GetEntitySummary() =>
        $"Cari #{AccountId} | Has: {HasDelta:+0.0000;-0.0000;0.0000} / TL: {TlDelta:+0.00;-0.00;0.00} ({Description})";
}

public class SaleTransaction : BaseEntity
{
    public string ReceiptNo { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public int? AccountId { get; set; }
    public Account? Account { get; set; }
    public string CustomerName { get; set; } = "Perakende Müşteri";
    public TransactionType TransactionType { get; set; }
    public string PaymentMethod { get; set; } = "Nakit TL";
    public decimal HasSellRateUsed { get; set; }
    public decimal HasBuyRateUsed { get; set; }
    public decimal TotalSaleHas { get; set; }
    public decimal TotalTradeInHas { get; set; }
    public decimal NetHasDiff { get; set; }
    public decimal TotalWorkmanshipHas { get; set; }
    public decimal TotalTl { get; set; }
    public decimal TotalUsd { get; set; }
    public decimal EstimatedProfitHas { get; set; }
    public decimal EstimatedProfitTl { get; set; }
    public string Notes { get; set; } = string.Empty;
    public List<SaleLine> SaleLines { get; set; } = new();
    public List<TradeInLine> TradeInLines { get; set; } = new();

    public override string GetEntitySummary() =>
        $"{ReceiptNo} — {CustomerName} | {TransactionType} | {TotalTl:N2} ₺";
}

public class SaleLine : BaseEntity
{
    public int SaleTransactionId { get; set; }
    public SaleTransaction? SaleTransaction { get; set; }
    public int? ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public GoldCategory Category { get; set; }
    public PurityKarat Karat { get; set; }
    public decimal Milyem { get; set; }
    public decimal Gram { get; set; }
    public int Quantity { get; set; } = 1;
    public decimal WorkmanshipMilyem { get; set; }
    public decimal WorkmanshipTl { get; set; }
    public decimal PureHasGram { get; set; }
    public decimal TotalHasWithWorkmanship { get; set; }
    public decimal LineTotalTl { get; set; }

    public override string GetEntitySummary() =>
        $"{Quantity}x {ProductName} ({Gram:N2} gr) — {LineTotalTl:N2} ₺";
}

public class TradeInLine : BaseEntity
{
    public int SaleTransactionId { get; set; }
    public SaleTransaction? SaleTransaction { get; set; }
    public string Description { get; set; } = string.Empty;
    public PurityKarat Karat { get; set; }
    public decimal Milyem { get; set; }
    public decimal Gram { get; set; }
    public decimal ScrapDeductionMilyem { get; set; }
    public decimal EffectiveHasGram { get; set; }
    public decimal LineTotalTl { get; set; }

    public override string GetEntitySummary() =>
        $"Hurda: {Description} ({Gram:N2} gr → {EffectiveHasGram:N4} gr Has)";
}

public class CustodialOrder : BaseEntity
{
    public string OrderNo { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string OrderKind { get; set; } = "Emanet";
    public string Description { get; set; } = string.Empty;
    public PurityKarat Karat { get; set; } = PurityKarat.Ayar22;
    public decimal Gram { get; set; }
    public decimal DepositTl { get; set; }
    public decimal DepositHas { get; set; }
    public DateTime DueDate { get; set; } = DateTime.Today.AddDays(3);
    public CustodialStatus Status { get; set; } = CustodialStatus.TeslimAlindi;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public override string GetEntitySummary() =>
        $"{OrderNo} — {CustomerName} ({OrderKind}, {Gram:N2} gr, {Status})";

    public override bool IsValid(out string error)
    {
        if (string.IsNullOrWhiteSpace(CustomerName))
        {
            error = "Müşteri adı boş bırakılamaz.";
            return false;
        }
        if (Gram <= 0m)
        {
            error = "Emanet/tamir gramajı sıfırdan büyük olmalıdır.";
            return false;
        }
        if (DepositTl < 0m || DepositHas < 0m)
        {
            error = "Kapora tutarı negatif olamaz.";
            return false;
        }
        error = string.Empty;
        return true;
    }
}

public class AiKnowledgeRule : BaseEntity
{
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = "GenelBilgi";
    public string TriggerKeywords { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public GoldCategory? AliasCategory { get; set; }
    public PurityKarat? AliasKarat { get; set; }
    public decimal? AliasWorkmanshipMilyem { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public override string GetEntitySummary() =>
        $"{Title} [{Category}] ({(IsActive ? "Aktif" : "Pasif")})";
}

public class AuditLog : BaseEntity
{
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string ActorName { get; set; } = string.Empty;
    public string ActorRole { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;

    public override string GetEntitySummary() =>
        $"[{CreatedAt:dd.MM.yyyy HH:mm}] {ActorName} ({ActorRole}) → {Action}";
}
