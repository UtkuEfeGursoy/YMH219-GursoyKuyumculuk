namespace KuyumcuAI.Core.Domain.Enums;

public enum GoldCategory
{
    BurmaBilezik = 0,
    KulceGram = 1,
    Sarrafiye = 2,
    Taki14K = 3,
    HurdaBozdurma = 4
}

public enum PurityKarat
{
    Ayar24 = 24,
    Ayar22 = 22,
    Ayar18 = 18,
    Ayar14 = 14,
    Ayar8 = 8
}

public enum TransactionType
{
    Satis = 0,
    AlimHurda = 1,
    Takas = 2
}

public enum AccountType
{
    Musteri = 0,
    Toptanci = 1,
    Atolye = 2
}

public enum CustodialStatus
{
    TeslimAlindi = 0,
    Atolyede = 1,
    Hazir = 2,
    TeslimEdildi = 3
}

public static class JewelryEnumExtensions
{
    public static decimal StandardMilyem(this PurityKarat karat) => karat switch
    {
        PurityKarat.Ayar24 => 0.995m,
        PurityKarat.Ayar22 => 0.916m,
        PurityKarat.Ayar18 => 0.750m,
        PurityKarat.Ayar14 => 0.585m,
        PurityKarat.Ayar8 => 0.333m,
        _ => 0.916m
    };

    public static string ToTurkishLabel(this PurityKarat karat) => karat switch
    {
        PurityKarat.Ayar24 => "24 Ayar (Has)",
        PurityKarat.Ayar22 => "22 Ayar (916)",
        PurityKarat.Ayar18 => "18 Ayar (750)",
        PurityKarat.Ayar14 => "14 Ayar (585)",
        PurityKarat.Ayar8 => "8 Ayar (333)",
        _ => "22 Ayar"
    };

    public static string ToTurkishLabel(this GoldCategory cat) => cat switch
    {
        GoldCategory.BurmaBilezik => "Burma Bilezik",
        GoldCategory.KulceGram => "Külçe & Gram",
        GoldCategory.Sarrafiye => "Sarrafiye",
        GoldCategory.Taki14K => "14 Ayar Takı",
        GoldCategory.HurdaBozdurma => "Hurda / Takas",
        _ => cat.ToString()
    };

    public static string ToShowcaseId(this GoldCategory cat) => cat switch
    {
        GoldCategory.BurmaBilezik => "burma",
        GoldCategory.KulceGram => "kulce",
        GoldCategory.Sarrafiye => "sarrafiye",
        GoldCategory.Taki14K => "taki14",
        GoldCategory.HurdaBozdurma => "hurda",
        _ => "burma"
    };

    public static GoldCategory FromShowcaseId(string id) => id switch
    {
        "burma" => GoldCategory.BurmaBilezik,
        "kulce" => GoldCategory.KulceGram,
        "sarrafiye" => GoldCategory.Sarrafiye,
        "taki14" => GoldCategory.Taki14K,
        "hurda" => GoldCategory.HurdaBozdurma,
        _ => GoldCategory.BurmaBilezik
    };
}

