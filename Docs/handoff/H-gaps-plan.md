# H — Unity ve Godot'ya göre eksikler: tasarım kararları (2026-12-04)

Kullanıcı eksik listesini verdi: "soru sorma, kıdemli motor mühendisi olarak kendin cevapla, temiz kodla yap". Sorular ve verilen cevaplar aşağıda. Sıra: H1 → H2 → H3 → H4 → H5 → H6 → 3D (D1–D6, bkz. `D-3d-plan.md`) → H7.

Her aşamada: test önce, 0 B GC ve performans testi (yeni sistem), İngilizce XML doc, iki dilli doküman, tam test yeşilken commit.

## H1 — Ebeveyn ve çocuk

| Soru | Karar | Neden |
|---|---|---|
| Veri nasıl? | Tek bileşen `Child2D`: ebeveyn entity'si ve yerel konum, dönme, ölçek | Ebeveyni olmayan entity hiçbir şey ödemez |
| Dünya değeri nereye yazılır? | `Position2D`; sprite varsa `Sprite2D.Rotation` ve `Scale` | Çizim, çarpışma ve seçme yolu değişmez |
| Ebeveynin dönmesi ve ölçeği? | Ebeveynin `Sprite2D`'sinden; yoksa 0 ve 1. Görünmeyen eksen için sprite'sız `Sprite2D` | İkinci bir transform bileşeni eklenmez |
| Ters ölçek? | Çocuğun yeri ve dönüş yönü aynalanır | Unity ve Godot davranışı |
| Sıra? | Burst job her çocuğu ebeveyninden sonra çözer; döngüdeki çocuklara dokunulmaz | Depolama sırasından bağımsız |
| Ebeveyn yok olursa? | `DestroyOrphans` çağrılırsa çocuklar da yok olur; çağrılmazsa yerinde kalır | Yapısal değişiklik açıkça istenir |
| İçerik? | `flint.child`; ebeveyn adla yazılır (entity referansı zaten var) | Yeni dosya biçimi gerekmez |
| Studio? | Hierarchy ağaç gösterir; ebeveyn yap / ayır dünya konumunu korur; silme ve çoğaltma alt ağacı kapsar | |

## H2 — Prefab bağlantısı ve override

| Soru | Karar | Neden |
|---|---|---|
| Sahnede ne saklanır? | `"prefab": "ad"` ve yalnız farklı olan alanlar | Prefab değişince kopyalar kendiliğinden güncellenir |
| Birleştirme ne zaman? | Derlemede ve Studio'da; oyun birleşik sonucu okur | Çalışma zamanı maliyeti yok |
| Bileşen silme? | `"removed": [anahtar]` | Miras alınan bileşen çıkarılabilmeli |
| Inspector? | Override edilen alan işaretli; alan için geri al, entity için "prefab'a uygula" ve "bağı kopar" | Unity akışı |
| Çok entity'li prefab? | Bu aşamada yok; prefab tek entity | Çocuk başına override kimlik ister; eksik listesinde kalır |
| Dosya yoksa? | Derleme açık hata verir | Sessizce boş entity üretilmez |

## H3 — Eğri, olay, harmanlama

| Soru | Karar | Neden |
|---|---|---|
| Eğri biçimi? | Anahtar başına kübik Bézier (`Ease.Curve` + iki kontrol noktası) | CSS ve Godot ile aynı, eski dosyalar değişmez |
| Olaylar? | Klipte (zaman, ad); job geçilen olayları sabit boyutlu kuyruğa yazar | 0 B GC; oyun adımdan sonra okur |
| Döngü ve ters oynatma? | Geçilen her olay yön sırasıyla bir kez | |
| Harmanlama? | `CrossFade(klip, süre)`: eski ve yeni klip örneklenip karıştırılır | Durum makinesi oyunda kalır |
| Studio? | Zaman çizgisinde seçili iz için eğri görünümü, sürüklenen anahtar ve kontrol noktaları, olay satırı | |

## H4 — Maske, 9-slice, adlı katmanlar

| Soru | Karar | Neden |
|---|---|---|
| Sahne 9-slice? | `Sliced2D`: boyut ve kenarlar; hazırlama job'ında 9 quad | Sıralama doğru, ek çizim çağrısı yok |
| Maske biçimi? | Dikdörtgen: `Mask2D` ve `Masked2D`; quad CPU'da kırpılır | Stencil ek çağrı ister. Alfa biçimli maske yok |
| Döndürülmüş sprite maskede? | Merkezi içerideyse tam çizilir | Akış kırpmasıyla aynı davranış |
| Katman adları? | `layers.json`: ad ve değer; sahnede `"Layer": "Efekt"` ya da `"Efekt+2"` | "Order in layer" karşılığı; ikili biçim değişmez |

## H5 — Mikser ve input haritası

| Soru | Karar | Neden |
|---|---|---|
| Mikser? | `mixer.json`: bus'lar (ses düzeyi, sessiz, alçak geçiren kesim, başka bus çalınca kısma) | Unity'nin AudioMixer asset'i çalışma zamanında yapılamaz |
| Web? | Düzey, sessiz ve kısma çalışır; filtre Web'de yok ve bu yazılır | WebGL filtre bileşenlerini desteklemez |
| Input haritası? | `input.json`: yerleşik düğmeler ve adlı özel eylemler → tuşlar | `ulong` maskede boş bit var |
| Studio? | Mikser penceresi; input penceresinde "tuşa bas" ile atama | |

## H6 — Canlı profiler ve debugger

| Soru | Karar | Neden |
|---|---|---|
| Ölçüm kaynağı? | Host'un kendi zamanlayıcıları ve sayaçları | `ProfilerRecorder` özel marker'ları release build'de güvenilir değil |
| Debugger? | Duraklat, tek sabit adım, zaman ölçeği, canlı entity listesi ve bileşen değerleri, collider çizimi | Script debugger'ı IDE'nin işi |

## H7 — Deneme

Studio uygulaması fare ve klavyeyle denenir (ekran erişimi kullanıcı onayı ister). Gerçek telefon: cihaz bağlıysa ve imzalama hazırsa; değilse "denenmedi" yazılır.
