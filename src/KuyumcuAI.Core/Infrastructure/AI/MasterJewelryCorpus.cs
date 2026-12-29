using KuyumcuAI.Core.Domain.Entities;
using KuyumcuAI.Core.Domain.Enums;

namespace KuyumcuAI.Core.Infrastructure.AI;

/// <summary>
/// Pre-trained domain knowledge base for Turkish jewelry stores so the assistant
/// works out of the box without requiring the customer to teach basic rules.
/// </summary>
public static class MasterJewelryCorpus
{
    public const decimal CriticalOpenHasGrams = 25m;

    public static IReadOnlyList<AiKnowledgeRule> GetMasterRules() => new List<AiKnowledgeRule>
    {
        // --- 22 Ayar Bilezik ve Örme Grubu ---
        new()
        {
            Title = "Adana Burma Standart İşçilik",
            Category = "IscilikPolitikasi",
            TriggerKeywords = "adana burma, burma, bilezik, 22 ayar",
            Content = "Adana Burma bilezikler 22 ayar (0.916 milyem) olarak satılır. Standart tezgâh işçiliği 18 milyemdir; 3 adet ve üzeri düğün alımlarında işçilik 14 milyeme düşürülebilir.",
            AliasCategory = GoldCategory.BurmaBilezik,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.018m,
            IsActive = true
        },
        new()
        {
            Title = "Üçlü Burma Bilezik",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "uclu burma, 3lu burma, uc burma",
            Content = "Üçlü (3'lü) burma bilezikler 22 ayar (916 milyem) olup genellikle 20–35 gr aralığında üretilir; standart işçiliği 20 milyemdir.",
            AliasCategory = GoldCategory.BurmaBilezik,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.020m,
            IsActive = true
        },
        new()
        {
            Title = "Halep Burma Bilezik",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "halep burma, halep, antep burma",
            Content = "Halep / Antep burma bilezikler 22 ayar (916 milyem) sert burgu modeldir. Standart işçilik 19–22 milyem bandındadır.",
            AliasCategory = GoldCategory.BurmaBilezik,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.021m,
            IsActive = true
        },
        new()
        {
            Title = "Ajda Bilezik",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "ajda, ajda bilezik, düz ajda, zigzag ajda",
            Content = "Ajda bilezikler 22 ayar (916 milyem), yüksek talep gören hafif/ince klasik yatırım-kullanım bileziğidir. Standart işçiliği 22 milyemdir.",
            AliasCategory = GoldCategory.BurmaBilezik,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.022m,
            IsActive = true
        },
        new()
        {
            Title = "Şarnel ve Kibrit Çöpü Bilezik",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "sarnel, kibrit copu, ince bilezik",
            Content = "Şarnel ve kibrit çöpü bilezikler 22 ayar (916 milyem) olup standart tezgâh işçiliği 20 milyemdir. İnce yapıları sebebiyle ezilme kontrolü yapılarak teslim edilir.",
            AliasCategory = GoldCategory.BurmaBilezik,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.020m,
            IsActive = true
        },
        new()
        {
            Title = "Trabzon Hasırı Takma Adı & Tarifesi",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "trabzon, hasir, mega hasir, orme bilezik",
            Content = "Trabzon hasırı el örmesi 22 ayar (916 milyem) prestij ürünüdür. Standart işçiliği 35 milyem olarak uygulanır; bozdurmada işçilik düşülerek has değerinden hesaplanır.",
            AliasCategory = GoldCategory.BurmaBilezik,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.035m,
            IsActive = true
        },
        new()
        {
            Title = "Akıtma Set ve Kolye",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "akitma, akitma set, akitma kolye",
            Content = "Akıtma setler 22 ayar (916 milyem) özel el işçiliğidir. Standart işçilik tarifesi 32 milyemdir.",
            AliasCategory = GoldCategory.BurmaBilezik,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.032m,
            IsActive = true
        },
        new()
        {
            Title = "Mega ve Burgu Bilezik",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "mega, burgu, mega burma, mega bilezik",
            Content = "Mega ve burgu bilezikler 22 ayar (916 milyem) kalın tasarım bileziklerdir; standart işçilik tarifesi 24 milyemdir.",
            AliasCategory = GoldCategory.BurmaBilezik,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.024m,
            IsActive = true
        },

        // --- Sarrafiye ve Darphane Grubu ---
        new()
        {
            Title = "Çeyrek (Küçük) Altın",
            Category = "Sarrafiye",
            TriggerKeywords = "ceyrek, kucuk altin, ceyrek altin",
            Content = "Darphane Çeyrek (Küçük) Altın 22 ayar (916 milyem), brüt 1.75 gr, has karşılığı ~1.603 gr'dır. Satışta gram×milyem yerine canlı Darphane Çeyrek satış kuru esas alınır.",
            AliasCategory = GoldCategory.Sarrafiye,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.025m,
            IsActive = true
        },
        new()
        {
            Title = "Yarım Altın",
            Category = "Sarrafiye",
            TriggerKeywords = "yarim, yarim altin",
            Content = "Darphane Yarım Altın 22 ayar (916 milyem), brüt 3.50 gr, has karşılığı ~3.206 gr'dır. Canlı Darphane Yarım satış kuru uygulanır.",
            AliasCategory = GoldCategory.Sarrafiye,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.022m,
            IsActive = true
        },
        new()
        {
            Title = "Tam (Ziynet) Altın",
            Category = "Sarrafiye",
            TriggerKeywords = "tam, ziynet, tam altin, butun altin",
            Content = "Darphane Tam (Ziynet) Altın 22 ayar (916 milyem), brüt 7.00 gr, has karşılığı ~6.412 gr'dır. Eski ve yeni tarihli farkı tezgâhta ayrıca belirtilir.",
            AliasCategory = GoldCategory.Sarrafiye,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.020m,
            IsActive = true
        },
        new()
        {
            Title = "Gremse (İki Buçukluk) Altın",
            Category = "Sarrafiye",
            TriggerKeywords = "gremse, iki bucukluk, 2.5luk, gremse altin",
            Content = "Gremse (İki Buçukluk) Altın 22 ayar (916 milyem), brüt 17.50 gr (2.5 adet Tam Ziynet ağırlığında), has karşılığı ~16.03 gr'dır.",
            AliasCategory = GoldCategory.Sarrafiye,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.020m,
            IsActive = true
        },
        new()
        {
            Title = "Beşibiryerde (Beşli Ziynet)",
            Category = "Sarrafiye",
            TriggerKeywords = "besibiryerde, besli, besli altin",
            Content = "Beşibiryerde (Beşli Ziynet) 22 ayar (916 milyem), brüt 35.00 gr (5 adet Tam Ziynet), has karşılığı ~32.06 gr'dır. Yüksek tutar sebebiyle MASAK kimlik kontrolü önerilir.",
            AliasCategory = GoldCategory.Sarrafiye,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.022m,
            IsActive = true
        },
        new()
        {
            Title = "Ata Lira (Cumhuriyet Altını)",
            Category = "Sarrafiye",
            TriggerKeywords = "ata, ata lira, cumhuriyet altini, cumhuriyet",
            Content = "Ata Lira (Cumhuriyet Altını) 22 ayar (916 milyem), brüt 7.21 gr (has ~6.604 gr), genellikle kulpsuz basılan ve darphane farkı korunan yatırım altınıdır.",
            AliasCategory = GoldCategory.Sarrafiye,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.022m,
            IsActive = true
        },
        new()
        {
            Title = "Reşat ve Hamit Altını",
            Category = "Sarrafiye",
            TriggerKeywords = "resat, hamit, resat altin",
            Content = "Reşat ve Hamit altınlar 22 ayar (916 milyem), brüt ~7.20 gr ağırlığındadır. Koleksiyon ve takı talebine göre Darphane Tam/Ata'nın üzerinde primle işlem görür.",
            AliasCategory = GoldCategory.Sarrafiye,
            AliasKarat = PurityKarat.Ayar22,
            AliasWorkmanshipMilyem = 0.030m,
            IsActive = true
        },
        new()
        {
            Title = "Eski ve Yeni Tarihli Sarrafiye Farkı",
            Category = "Sarrafiye",
            TriggerKeywords = "eski tarih, yeni tarih, kulp, kulplu, sarrafiye fark",
            Content = "Yeni tarihli (içinde bulunulan yıl baskılı) sarrafiye altınlar eski tarihli sarrafiyeye göre daha yüksek alım-satım fiyatıyla işlem görür; kulplu/ezilmiş sarrafiyede kulp ağırlığı hurda gibi değerlendirilebilir.",
            IsActive = true
        },

        // --- 24 Ayar Külçe, Gram ve Has ---
        new()
        {
            Title = "1 gr – 10 gr Paketli Gram Altın (İAR / Nadir)",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "gram altin, iar, nadir, paketli gram, vakumlu altin",
            Content = "1 gr, 2.5 gr, 5 gr ve 10 gr vakumlu/sertifikalı gram altınlar 24 ayar (0.995 veya 0.9999 milyem) olup ambalaj açılmadan satılır. İşçilik 4–6 milyem civarındadır.",
            AliasCategory = GoldCategory.KulceGram,
            AliasKarat = PurityKarat.Ayar24,
            AliasWorkmanshipMilyem = 0.006m,
            IsActive = true
        },
        new()
        {
            Title = "50 gr ve 100 gr Yatırım Külçesi",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "kulce, 50 gr, 100 gr, yatirim kulcesi, 999.9",
            Content = "50 gr ve 100 gr rafineri külçeleri 999.9 (24 ayar saf has) sertifikalı yatırım ürünleridir; dar işçilik marjıyla (2–4 milyem) fiyatlanır.",
            AliasCategory = GoldCategory.KulceGram,
            AliasKarat = PurityKarat.Ayar24,
            AliasWorkmanshipMilyem = 0.003m,
            IsActive = true
        },
        new()
        {
            Title = "Çekili / Astar Has Altın (995 vs 999.9)",
            Category = "GenelBilgi",
            TriggerKeywords = "cekili, astar, 995, 999, saf has, has farki",
            Content = "Piyasa hası çoğunlukla 995 milyem (0.995) referansıyla işlem görür; 999.9 saflıktaki külçe has 995'e göre ~%0.49 daha yüksek has içeriğine sahiptir.",
            IsActive = true
        },

        // --- 14 Ayar Fantezi Takı ve Pırlanta ---
        new()
        {
            Title = "14 Ayar Tektaş ve Baget Yüzük",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "tektas, baget, yuzuk, pirlanta, montur",
            Content = "14 ayar (585 milyem) tektaş ve baget yüzüklerde altın işçiliğine ek olarak taş ve mıhlama bedeli (sabit TL işçilik) eklenir. Hurda alımında sentetik taş ağırlığı düşülmelidir.",
            AliasCategory = GoldCategory.Taki14K,
            AliasKarat = PurityKarat.Ayar14,
            AliasWorkmanshipMilyem = 0.085m,
            IsActive = true
        },
        new()
        {
            Title = "Dorika Toplu Kolye ve Bileklik",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "dorika, italyan zincir, toplu kolye",
            Content = "Dorika toplu kolyeler ve bileklikler genellikle 14 ayar (585 milyem) İtalyan işçilikli modellerdir; standart işçilik 70 milyem ve model bazlı sabit TL işçilik içerir.",
            AliasCategory = GoldCategory.Taki14K,
            AliasKarat = PurityKarat.Ayar14,
            AliasWorkmanshipMilyem = 0.070m,
            IsActive = true
        },
        new()
        {
            Title = "Su Yolu Bileklik ve Gerdanlık",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "su yolu, suyolu, tenis bileklik, gerdanlik",
            Content = "Su yolu (tenis) bileklik ve gerdanlıklar taşlı 14 ayar ürünlerdir; taş yoğunluğuna göre yüksek işçilik uygulanır ve tartımda taş ağırlığı brütten ayrı hesaplanır.",
            AliasCategory = GoldCategory.Taki14K,
            AliasKarat = PurityKarat.Ayar14,
            AliasWorkmanshipMilyem = 0.095m,
            IsActive = true
        },
        new()
        {
            Title = "Gurmet ve Ataç Zincir",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "gurmet, atac zincir, zincir, halat zincir",
            Content = "Gurmet, halat ve ataç zincirler 14 ayar (585 milyem) günlük kullanım takılarıdır; standart işçiliği 65 milyem civarındadır.",
            AliasCategory = GoldCategory.Taki14K,
            AliasKarat = PurityKarat.Ayar14,
            AliasWorkmanshipMilyem = 0.065m,
            IsActive = true
        },
        new()
        {
            Title = "14 Ayar Kelepçe Bileklik",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "kelepce, kelepce bileklik, cartier, kaburga",
            Content = "14 ayar (585 milyem) kelepçe bilekliklerde yay/kilit mekanizmasında çelik tel bulunabilir; hurda alımında yay ağırlığı kontrol edilmelidir. İşçilik ~65 milyemdir.",
            AliasCategory = GoldCategory.Taki14K,
            AliasKarat = PurityKarat.Ayar14,
            AliasWorkmanshipMilyem = 0.065m,
            IsActive = true
        },
        new()
        {
            Title = "Alyans (Evlilik Yüzüğü)",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "alyans, soz yuzugu, nisan yuzugu",
            Content = "Alyanslar çoğunlukla 14 ayar (585 milyem) veya 22 ayar (916 milyem) çift olarak satılır; ölçü değişimi/lazer isim yazımı teslim fişinde not edilmelidir.",
            AliasCategory = GoldCategory.Taki14K,
            AliasKarat = PurityKarat.Ayar14,
            AliasWorkmanshipMilyem = 0.060m,
            IsActive = true
        },
        new()
        {
            Title = "Çocuk Künyesi ve İsimlik",
            Category = "UrunTakmaAdi",
            TriggerKeywords = "kunye, cocuk kunyesi, isimlik, bileklik kunye",
            Content = "14 ayar çocuk künyeleri ve isimlikler genellikle 1.5–4 gr ağırlığındadır; lazer kazıma sonrası iade/değişimde işçilik bedeli düşülür.",
            AliasCategory = GoldCategory.Taki14K,
            AliasKarat = PurityKarat.Ayar14,
            AliasWorkmanshipMilyem = 0.075m,
            IsActive = true
        },
        new()
        {
            Title = "Pırlanta 4C Kalite Standardı",
            Category = "GenelBilgi",
            TriggerKeywords = "pirlanta, 4c, karat, berraklik, renk, kesim, gia, hrd",
            Content = "Pırlanta değerlemesinde 4C (Carat/Karat, Color/Renk D–Z, Clarity/Berraklık IF–SI, Cut/Kesim) ve GIA/HRD sertifika numarası esas alınır.",
            IsActive = true
        },

        // --- Hurda, Fire, Ramat ve Atölye ---
        new()
        {
            Title = "Hurda Altın Bozdurma & Takas Kuralı",
            Category = "MusteriKurali",
            TriggerKeywords = "hurda, bozdurma, takas, eski altin, kesinti",
            Content = "Müşteri hurda getirdiğinde 8 ayar 0.333, 14 ayar 0.585, 18 ayar 0.750, 22 ayar 0.916 milyemden has alış kuru üzerinden hesaplanır. Yeni ürün takasında has farkı + işçilik tahsil edilir.",
            AliasCategory = GoldCategory.HurdaBozdurma,
            AliasKarat = PurityKarat.Ayar14,
            IsActive = true
        },
        new()
        {
            Title = "Ramat, Pota ve Cila Fire Oranları",
            Category = "GenelBilgi",
            TriggerKeywords = "ramat, fire, pota, cila, eritme, lehim",
            Content = "Hurda altın eritilirken lehim, kir, taş tozu ve cila kaynaklı 5–35 milyem arasında fire oluşabilir. İleri çekmecedeki Hurda Fire (Milyem) alanı bu kesintiyi otomatik has düşümüne yansıtır.",
            IsActive = true
        },
        new()
        {
            Title = "Mıhlama ve Taş Ağırlığı Düşümü",
            Category = "MusteriKurali",
            TriggerKeywords = "tasli, tas dusumu, mihlama, zirkon, sentetik tas",
            Content = "Taşlı 14K/18K hurdalarda zirkon ve sentetik taşlar altın ağırlığına dahil edilmez; tartım öncesi taşın tahmini karat/gram ağırlığı düşülerek müşteriye şeffaf bilgi verilir.",
            IsActive = true
        },
        new()
        {
            Title = "Atölye Tamir ve Ölçü Akışı",
            Category = "GenelBilgi",
            TriggerKeywords = "tamir, olcu, daraltma, genisletme, kaynak, emanet",
            Content = "Tamir ve ölçü işlemlerinde ayar, giriş gramı, kapora ve teslim tarihi Emanet/Tamir ekranında kayıt altına alınmalı ve müşteriye QR kodlu Teslim Fişi PDF'i verilmelidir.",
            IsActive = true
        },

        // --- Mevzuat, Vergi, Muhasebe ve Risk ---
        new()
        {
            Title = "MASAK Kimlik Tespiti Yükümlülüğü",
            Category = "Mevzuat",
            TriggerKeywords = "masak, kimlik, tc, tckn, yuksek tutar, nakit sinir",
            Content = "Kuyumculukta yüksek tutarlı peşin alım/satımlarda ve şüpheli işlemlerde MASAK mevzuatı gereği müşteri kimlik tespiti (TCKN, ad-soyad, adres) yapılmalı ve belgeler saklanmalıdır.",
            IsActive = true
        },
        new()
        {
            Title = "VUK m.234 Gider Pusulası Kuralı",
            Category = "Mevzuat",
            TriggerKeywords = "gider pusulasi, vuk, belge, imza, hurda faturasi",
            Content = "Nihai tüketiciden hurda/eski altın alımında VUK m.234 kapsamında satıcı adı-soyadı, TCKN, adres, tarih ve ıslak imza içeren Gider Pusulası düzenlenmelidir. Gürsoy Kuyumculuk hurda fişleri bu beyan bloğunu otomatik basar.",
            IsActive = true
        },
        new()
        {
            Title = "KDVK m.17/4-g Külçe/Has İstisnası ve İşçilik KDV",
            Category = "Mevzuat",
            TriggerKeywords = "kdv, vergi, istisna, kdvk, fatura",
            Content = "KDVK m.17/4-g uyarınca külçe altın/has değer teslimleri KDV'den istisna olabilir; ancak işçilik ve değerli taş bedelleri yürürlükteki KDV oranına tabi tutulur. Kesin beyan için mali müşavir teyidi esastır.",
            IsActive = true
        },
        new()
        {
            Title = "Has Açık Pozisyon (Hedge) Eşiği",
            Category = "GenelBilgi",
            TriggerKeywords = "acik pozisyon, hedge, risk, toptanci, has",
            Content = $"Günlük net satılan has ile geri alınan hurda has arasındaki fark 12 gramı geçtiğinde 'Dikkat', 30 gramı geçtiğinde 'Kritik' alarmı verilir; 7 günlük gözcü açık has riski eşiği {CriticalOpenHasGrams:0} gramdır ve toptancıdan has bağlanması önerilir.",
            IsActive = true
        },
        new()
        {
            Title = "Toptancı Has Bağlama ve Konsinye Prensibi",
            Category = "IscilikPolitikasi",
            TriggerKeywords = "has baglama, konsinye, cantaci, toptanci borc",
            Content = "Kur yükseliş riskinden korunmak için satılan has kadar toptancıya gün içinde TL->Has bağlama yapılmalıdır. Cari işaret sözleşmesinde '+' alacağımızı, '-' borcumuzu ifade eder.",
            IsActive = true
        },
        new()
        {
            Title = "Pazarlıkta Has Koruması ve İskonto Limiti",
            Category = "MusteriKurali",
            TriggerKeywords = "iskonto, indirim, pazarlik, vip, dugun paketi, zarar",
            Content = "Has altın değerinden kesinlikle iskonto verilmez; indirim yalnızca işçilik marjından yapılır. Kasiyer yetkisi en fazla %5 iskonto ile sınırlıdır; üstü ve zararına satış Yönetici PIN onayı gerektirir.",
            IsActive = true
        },
        new()
        {
            Title = "Düğün Paketi Fiyatlama Politikası",
            Category = "MusteriKurali",
            TriggerKeywords = "dugun, set, gelin, paket, coklu alim",
            Content = "50 gram üzeri düğün paketlerinde (ör. Adana Burma + Ata Lira + 14K set) işçilikte %15'e kadar indirim uygulanabilir; ödeme öncesi kur kilidi (F10) açılması önerilir.",
            IsActive = true
        },

        // --- Gürsoy Kuyumculuk Sistem & İş Akışı Rehberi ---
        new()
        {
            Title = "Sistem Kısayolları ve Ekran Rehberi",
            Category = "SistemRehberi",
            TriggerKeywords = "kisayol, tus, ekran, nasil, yardim, rehber, menu",
            Content = "Gürsoy Kuyumculuk ekran kısayolları: F1 Satış ve Takas Kasası, F2 Günlük Özet ve Risk, F3 Ürün ve Stok, F4 Müşteri ve Toptancı Carileri, F5 Emanet ve Tamir, F6 NİSA Asistan, F7 Fiş ve Sertifika, F8 Müşteri Canlı Kur Panosu, Ctrl+Space Sesli Komut.",
            IsActive = true
        },
        new()
        {
            Title = "Parçalı Ödeme ve Kasa Tahsilatı",
            Category = "SistemRehberi",
            TriggerKeywords = "parcali odeme, nakit kart, pos, havale, eft, dolar, usd, tahsilat",
            Content = "Satış kasasında Nakit TL, Kredi Kartı POS, Havale/EFT, USD Nakit, Cari Hesaba Yaz ve Parçalı Ödeme (Nakit + Kart) desteklenir. Sesli olarak 'ödeme şeklini kart yap' veya 'parçalı ödeme seç' denilebilir.",
            IsActive = true
        },
        new()
        {
            Title = "TL Bakiyesini Has Altına Bağlama",
            Category = "SistemRehberi",
            TriggerKeywords = "tl has bagla, baglama, kur sabitleme, borc kapatma",
            Content = "Müşteri ve Toptancı (F4) ekranındaki 'TL -> Has Bağla' işlemi ile açık TL alacağı veya borcu güncel canlı has kurundan has altına çevrilir ve cari hareket ekstresine otomatik işlenir.",
            IsActive = true
        },
        new()
        {
            Title = "Fiş İptali ve Ters Kayıt (IPT)",
            Category = "SistemRehberi",
            TriggerKeywords = "iptal, fis iptali, geri al, ters kayit, ipt",
            Content = "Tamamlanmış bir satış yalnızca Yönetici PIN onayıyla Fiş ve Sertifika (F7) ekranından iptal edilir. İptal edilen kayıt 'IPT-' önekli ters kayıt olarak oluşur, stoklar ve cari bakiyeler otomatik geri yüklenir.",
            IsActive = true
        },
        new()
        {
            Title = "Gider Pusulası ve Hurda Belgeleme",
            Category = "SistemRehberi",
            TriggerKeywords = "gider pusulasi, imza, belge, makbuz, hurda teslim",
            Content = "Müşteriden eski/hurda altın alımı yapıldığında F7 ekranından Gider Pusulası ve Takas Fişi PDF olarak üretilir; belgede teslim eden müşteri beyanı ve imza alanı yer alır.",
            IsActive = true
        },
        new()
        {
            Title = "Sepet Bekletme ve Kur Kilitleme",
            Category = "SistemRehberi",
            TriggerKeywords = "sepet beklet, park et, kur kilitle, fiyat sabitle",
            Content = "Yoğunlukta aktif sepet beklemeye alınarak (Beklet) sıradaki müşteriye geçilebilir. Yüksek tutarlı pazarlıklarda 'Kuru Kilitle' açılarak canlı kur dalgalanması dondurulur.",
            IsActive = true
        },
        new()
        {
            Title = "Emanet ve Tamir Teslim Süreci",
            Category = "SistemRehberi",
            TriggerKeywords = "emanet surec, tamir surec, teslim fisi, barkod, termin",
            Content = "Emanet ve tamir kayıtları F5 ekranında 'Teslim Alındı -> Atölyede -> Hazır -> Teslim Edildi' adımlarıyla izlenir. Her kayıt için QR kodlu teslim makbuzu PDF olarak yazdırılabilir.",
            IsActive = true
        },
        new()
        {
            Title = "Müşteri Ekranı ve Canlı Kur Panosu",
            Category = "SistemRehberi",
            TriggerKeywords = "musteri ekrani, ikinci monitor, pano, canli kur",
            Content = "F8 veya 'müşteri ekranını aç' komutuyla ikinci ekranda Gürsoy Kuyumculuk Canlı Kur Panosu açılır; kurlar 5 saniyede bir güncellenir ve aktif sepet özeti müşteriye canlı yansır.",
            IsActive = true
        }
    };
}
