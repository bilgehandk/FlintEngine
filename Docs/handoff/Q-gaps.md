# Unity / Godot karşısında kalan eksikler (grilling)

2026-12-03'te kullanıcı tüm kararları devretti ("bana sormadan devam et, tüm yetki sende"). Bu yüzden sorular
cevaplarıyla birlikte yazıldı; ➡️ satırları alınmış karardır. Devredilmeyen iki şey: dosya indirme (her seferinde ad,
boyut, kaynak ile sorulur) ve test eşiklerini ya da baseline'ları gevşetmek.

## Tur 1 — "Godot ve Unity gibi" ne demek?

❓ **Q1** — Hedef her özellikte eşitlik mi?
➡️ Hayır. 3D, fizik motoru, ağ, script dili yasak. Hedef: 2D mobil/PC oyununda bir Unity kullanıcısının her gün
kullandığı şeylerin Flint karşılığı olsun; olmayan şey "unsupported" diye açıkça hata versin ya da belgelensin.

❓ **Q2** — En büyük eksik nerede?
➡️ UI. Kod katmanı (behaviour), sahne kurma ve yazı artık var; arayüz hâlâ elle verilen sayı kimlikleri ve
dikdörtgenlerle yazılıyor. Sıra: UI → kurulum/öğrenme → inceleme araçları → oyun servisleri → tür fazları.

❓ **Q3** — "Her şey %99 üstü" neyin yüzdesi?
➡️ Ölçülebilir tek karşılığı: test geçme oranı %100 ve satır kapsamı %99 üstü. Bugün: Core %98,1, Host %98,4,
Studio.Model %99,6, Studio %87,6, Tools %77,3. Eşikler gevşetilmez, yalnız yükseltilir. IMGUI çizim kodu gibi
otomatik testi anlamsız kalan yer çıkarsa sayısıyla yazılır; test sayısı için boş test eklenmez.

## Tur 2 — Arayüz (uGUI / Godot Control karşılaştırması)

| # | Unity / Godot'ta var | Flint bugün | ➡️ Karar | Faz |
|---|---|---|---|---|
| Q4 | RectTransform: min/max anchor, pivot, esneme | 9 sabit köşe, sabit boy | Aynı matematik; sonuç uGUI ile testte karşılaştırılır | U4 |
| Q5 | Canvas Scaler (referans çözünürlük, match) | Yalnız yüksekliğe göre | Aynı üç mod | U4 |
| Q6 | Image: sprite, tint, nine-slice | Yalnız düz renk panel | Var olan atlas sprite'ı, 9 parça | U4 |
| Q7 | ScrollRect / ScrollContainer, kırpma | Yok | CPU'da quad kırpma; shader ve ek draw call yok | U4 |
| Q8 | Horizontal/Vertical/Grid layout | Yok | Aynı alanlar (padding, spacing, child alignment) | U4 |
| Q9 | `onClick`, adla erişim | Sayı kimliği, `IndexOf("play")` | Üretilen tipli sınıf: `menu.Play.Clicked` | U4 |
| Q10 | Yazı: TMP | U3 ile TTF ve Türkçe | Kerning ve rich text sonraya | ✅ |
| Q11 | InputField / LineEdit | Yok | Mobil klavye host işi; ayrı faz | U7 |
| Q12 | Geçiş ve animasyon (DOTween, AnimationPlayer) | Tween var, UI'ya bağlı değil | Eleman başına göster/gizle geçişi | U7 |
| Q13 | Tema / stil | Tek renk seti | uGUI'deki renkler bake edilir; ayrı tema sistemi yok | U4 |
| Q14 | Yerelleştirme | Yok | Anahtar→metin tablosu, dil değişimi, TR/EN örneği | U7 |

## Tur 3 — Kod, araç, oyun

| # | Eksik | ➡️ Karar | Faz |
|---|---|---|---|
| Q15 | Mevcut projeye kurulum (Git URL), şablon | Yapılacak | U5 |
| Q16 | "Unity/Godot'tan geliyorsan" sözlüğü | İki dilli sayfa | U5 |
| Q17 | Play sırasında Inspector: entity ve behaviour alanlarını görme | Editör penceresi | U6 |
| Q18 | Kayıt yalnız `int` | Tipli anahtarlar, blob, sürüm | G4 |
| Q19 | Titreşim, analitik/reklam/satın alma arayüzleri | Boş uygulamalı arayüzler; SDK yok | G4 |
| Q20 | 2D ışık, özel shader | Yapılmayacak (şimdilik): draw call bütçesini böler | — |
| Q21 | Yol bulma, davranış ağacı | RPG fazında ızgara A* | G7 |
| Q22 | Gerçek cihaz ölçümü | Kullanıcının cihazı ve imzası gerekir; yapılamaz, her raporda yazılır | — |

## Sıra

U4 → U5 → U6 → G4 kalanı → U7 → G5–G8. Her faz: test önce, 0 GC testi ve performans testi, iki dilli doküman,
ekran görüntüsü, tam test, commit.
