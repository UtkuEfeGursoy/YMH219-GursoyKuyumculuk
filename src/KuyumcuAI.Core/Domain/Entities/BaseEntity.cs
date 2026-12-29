namespace KuyumcuAI.Core.Domain.Entities;

/// <summary>
/// Tüm veritabanı varlık sınıflarının türediği soyut temel sınıf (Inheritance & Abstraction).
/// Ortak birincil anahtar (Id), özet metni ve doğrulama sözleşmesini sağlar.
/// </summary>
public abstract class BaseEntity
{
    public int Id { get; set; }

    /// <summary>
    /// Varlığın kısa okunabilir özetini döndürür (Polymorphism).
    /// </summary>
    public virtual string GetEntitySummary() => $"{GetType().Name} #{Id}";

    /// <summary>
    /// Temel iş kuralı doğrulaması yapar; alt sınıflar kendi kurallarıyla geçersiz kılar (override).
    /// </summary>
    public virtual bool IsValid(out string error)
    {
        error = string.Empty;
        return true;
    }
}
