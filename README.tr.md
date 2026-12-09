<p align="center">
  <img src="Docs/images/logo.png" alt="Flint logosu" width="180">
</p>

<h1 align="center">Flint</h1>

<p align="center">
  <strong>Unity 6 üzerinde çalışan küçük ve hızlı bir oyun motoru: 2D oyunlar ve 3D kart, tahta, bulmaca oyunları için.</strong>
</p>

<p align="center">
  <a href="README.md">English</a> · <strong>Türkçe</strong><br>
  <a href="https://bilgehandk.github.io/FlintEngine/tr/">Dokümantasyon</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/tr/sample-game.html">Örnek oyun</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/tr/studio.html">Editör</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/tr/roadmap.html">Yol haritası</a>
</p>

## Performans

Apple M2 Pro'da (macOS Mono player) **Flint 1.000.000 hareketli sprite'ı karede 5,82 ms'de çiziyor.** Bu tek sahne için elle yazılmış Burst job ve mesh 23,2 ms, C# ile elle yazılmış Godot `MultiMesh` 7,49 ms istiyor. Flint **5.000'den itibaren ölçülen her sayıda** diğerlerinin en iyisiyle aynı ya da önde; üstelik her karede culling ve sıralama da yapıyor.

<p align="center">
  <img src="Docs/src/assets/perf/macos-mac14-10-mono-frame-log-tr.svg" alt="Sprite sayısına göre medyan kare süresi, log ölçek" width="760">
</p>

Milisaniye cinsinden medyan kare süresi, üç çalıştırma, Apple M2 Pro, macOS 15.6.1, Unity 6000.3.7f1, Mono player, Burst açık, Godot 4.7.2 .NET release paketi, 2026-12-06, commit `b3e3f31`. ⚠: çalıştırmalar arasında %10'dan fazla fark var.

| Sprite | C1: optimize Unity | C2: elle yazılmış Unity job + mesh | Godot C#: elle yazılmış `MultiMesh` | **Flint (varsayılan)** |
|---|---|---|---|---|
| 1.000 | 0,60 | 0,14 ⚠ | 0,41 ⚠ | **0,13** |
| 5.000 | 2,20 | 0,20 | 0,40 | **0,20** |
| 10.000 | 4,40 | 0,20 | 0,42 | **0,20** |
| 25.000 | 12,7 | 0,40 | 0,51 | **0,30** |
| 50.000 | 31,5 | 0,70 | 0,78 ⚠ | **0,40** |
| 100.000 | 70,6 | 1,59 | 0,83 | **0,50** |
| 200.000 | ölçülmedi | 4,19 | 1,26 | **0,90** |
| 500.000 | ölçülmedi | 10,3 | 3,71 | **2,55** |
| 1.000.000 | ölçülmedi | 23,2 | 7,49 | **5,82** |

**Karma oyun sahnesi** (sprite'ların onda üçü hareketli, onda ikisi animasyonlu, yarısı dekor; elle yazılmış yollar yalnızca değişeni yazar, Flint her karede hepsini hazırlar):

| Sprite | C1: optimize Unity | C2: elle yazılmış Unity job + mesh | Godot C#: elle yazılmış `MultiMesh` | **Flint (varsayılan)** |
|---|---|---|---|---|
| 10.000 | 4,31 | 0,20 | 0,44 | **0,20** |
| 100.000 | 68,9 | 1,59 | 0,91 ⚠ | **0,60** |
| 1.000.000 | ölçülmedi | 22,6 | 8,17 | **5,70** |

- **Nasıl:** her sprite GPU'ya [24 bayt](https://bilgehandk.github.io/FlintEngine/tr/rendering.html#records) olarak tek draw call'da gider ve macOS’ta bütün çekirdeklerle doğrudan GPU belleğine yazılır; mesh yolu (Web, özel shader, dilimli ve maskeli kareler) 96 bayt gönderir.
- **Adil okuyun:** elle yazılmış karşılaştırmalar iyi ama mümkün olan en iyisi değil; aynı tekniği elle yazan biri farkın çoğunu kapatır. Yaklaşık 0,5 ms'nin altında Godot'un kendi tabanı (tek sprite için 0,39 ms) karşılaştırılacak az şey bırakır.
- Tek bilgisayar, bütün sprite'lar görünür. Windows ve Android ölçülmedi.

Kanıt: [Unity ve Flint](Perf/evidence/2026-12-06-macos-sprites-b3e3f31) · [Godot](Perf/evidence/2026-12-06-macos-sprites-godot-b3e3f31) · karma sahne: [Unity](Perf/evidence/2026-12-06-macos-mixed-dd6a208), [Godot](Perf/evidence/2026-12-06-macos-mixed-godot-dd6a208) · ham veri: [`Perf/data/results.csv`](Perf/data/results.csv)

Geliştirme player’ında Flint’in sprite yolları bir milyona kadar her sayıda **karede 0 B** ayırıyor ([kanıt](Perf/evidence/2026-12-06-macos-sprites-development-aa7a4a8)).

Flint bir Unity oyununu küçültmüyor veya daha hızlı açmıyor: boş projeye göre örnek, Android paketine 2,5 MB, macOS açılışına 0,1 sn ekliyor ([kanıt](Perf/evidence/2026-12-03-macos-startup-size-058d554)).

**Kendin yeniden üret**

```bash
tools/test.sh all
```

```bash
tools/bench.sh macos 3
```

```bash
tools/startup_size.sh
```

```bash
tools/bench_godot.sh measure 3
```

Ölçüm betiği player'ı paketler, her yolu ayrı bir süreçte çalıştırır, veri dosyasına satır ekler ve grafikleri yeniden çizer. Godot betiği hiçbir şey indirmez: beklediği dosyalar başlığında yazılı.

[Tüm sayılar, yöntem ve sınırlamalar](https://bilgehandk.github.io/FlintEngine/tr/performance.html#comparison)

<p align="center">
  <img src="Docs/src/assets/game-run.gif" alt="Örnek oyun Ember Run, yatay ekranda" width="560">
  <img src="Docs/src/assets/game-phone.gif" alt="Aynı oyun dik tutulan telefonda" width="146">
</p>

<p align="center">
  <img src="Docs/src/assets/lucky-play.png" alt="Lucky Hands, arayüzünün tamamı sprite olan bir poker roguelike" width="220">
  <img src="Docs/src/assets/lucky-shop.png" alt="Dükkânı" width="220">
</p>

*Lucky Hands*, Blender'da çizilmiş kart ve jokerli bir poker roguelike: her panel, kart ve sayı tek akıştaki bir sprite'tır, Canvas yok ([örnek](https://bilgehandk.github.io/FlintEngine/tr/sample-game.html#lucky)).


## Flint nedir?

Pencereyi açmak, girdiyi okumak, ses çalmak, ekran kartıyla konuşmak ve uygulamayı paketlemek Unity'nin işi. **Geri kalan her şey Flint'in:** oyun nesneleri, hareket, çarpışma, animasyon, arayüz ve her karenin hazırlanması.

Ekranda çok sayıda nesne olan 2D, kart veya tahta oyunları yapıyor ve kodunun tam olarak ne kadar zaman harcadığını bilmek istiyorsan sana göre.

- **Masaüstünde hızlı:** Apple M2 Pro'da 50.000 hareketli sprite kare başına yaklaşık 0,4 ms, bir milyonu 5,8 ms sürer; neyle karşılaştırıldığı için [Performans](#performans) bölümüne bak.
- **Çöp üretmez:** oyun döngüsü kare başına 0 bayt bellek ayırır; testler bunu denetler.
- **Testli:** 1.000'den fazla test; yavaşlamada kırmızıya dönen performans testleri dahil.
- **Belgeli:** akış şemaları ve etkileşimli gösterimler, Türkçe ve İngilizce.

> **Durum: erken aşama.** Tek bir bilgisayarda (Apple M2 Pro), iOS Simulator'da ve bir iPhone 16e'de (yalnız sprite süreleri) test edildi. Android ve Windows denenmedi. Web paketi (Brotli ile 3,38 MB) headless Chrome'da ölçüldü: elle yazılmış SpriteRenderer yollarından yaklaşık 15 kat hızlı, ama 100.000 sprite'ta elle yazılmış mesh yolundan 2,6 kat yavaş; orada Burst ve thread yok (`SpriteDrawing.Textures` %21 azaltır, performans sayfasına bakın).

## Kendi projene ekle

[OpenUPM](https://openupm.com) ile: `openupm add com.bilgehandk.flint.tools`, sonra *Flint → New 2D Game* seçip **Play**'e bas. CLI yoksa `Packages/manifest.json` dosyasına şunu ekle ve beş paketi *Package Manager → My Registries* üzerinden kur:

```json
"scopedRegistries": [ { "name": "OpenUPM", "url": "https://package.openupm.com", "scopes": ["com.bilgehandk"] } ]
```

Ya da *Window → Package Manager → + → Add package from git URL* ile şu beşini sırayla ekle (sürümü sabitlemek için her birinin sonuna `#v0.1.2` ekle):

```text
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.bilgehandk.flint.core
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.bilgehandk.flint.core3d
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.bilgehandk.flint.host
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.bilgehandk.flint.host3d
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.bilgehandk.flint.tools
```

[Ayrıntılar](https://bilgehandk.github.io/FlintEngine/tr/getting-started.html#install) · [Unity'den geliyorsan](https://bilgehandk.github.io/FlintEngine/tr/from-unity.html)

## Üç adımda dene

Unity `6000.3.7f1` gerekir.

1. Depoyu indir.

   ```bash
   git clone https://github.com/bilgehandk/FlintEngine.git
   ```

2. Klasörü Unity Hub'da aç.
3. `Assets/Game/Scenes/Arcade.unity` sahnesini aç ve **Play**'e bas.

Ok tuşları veya WASD ile (ya da sürükleyerek) yürü, Space veya dokunmayla atıl, Return ile duraklat.

## Koddan bir örnek

```csharp
using var world = new World(entityCapacity: 1000);
var positions = world.Register<Position2D>(1000);
var velocities = world.Register<Velocity2D>(1000);

var entity = world.CreateEntity();
positions.Add(entity, new Position2D { Value = new float2(0, 0) });
velocities.Add(entity, new Velocity2D { Value = new float2(60, 0) });

// Bütün entity'leri Burst ile derlenen tek bir job hareket ettirir.
new IntegrateVelocityJob
{
    Positions = positions.View(),
    Velocities = velocities.View(),
    DeltaTime = 1f / 60,
}.Run();
```

## İçinde neler var

| Alan | Sana sundukları |
|---|---|
| Oyun nesneleri | Entity ve component, command buffer, deterministik sabit zaman adımı, tekrar oynatma |
| Çizim | Ayıklama ve sıralama için tek Burst job, pixel-perfect kamera, bitmap metin |
| Girdi | Klavye, fare, dokunma, gamepad (gerçek bir kolda henüz denenmedi), dokunma hareketleri |
| Oyun hissi | Sprite animasyonu, tween, Burst parçacıkları, ses efekti ve müzik, menü ve skor ekranı |
| Dünya | Kutu ve daire çarpışması, tile seviyeleri |
| İçerik | Atlas paketleyici, binary'ye derlenen JSON sahneler, prefab, kaydetme |
| Editör | **Flint Studio**: sahne ve tile, taşıma, döndürme ve ölçek tutamaçları, anahtar kare zaman çizgisi, boyutlanan paneller, konsol, prefab, tablolar, sayfa dilimleme, şablonlar, cihaz ekranı önizlemesi, UI tasarımcısı, animasyon ve efekt editörleri |
| Kart ve match-3 | Sürükleme, geri alma, yelpaze el, iki yüzlü kartlar, [match-3 kuralları](https://bilgehandk.github.io/FlintEngine/tr/genres.html) |
| 3D | Kart, tahta ve bulmaca oyunları için ([plan](https://bilgehandk.github.io/FlintEngine/tr/decisions.html#round-37)). [Çekirdek, çizim, model dosyaları, seçme ve Studio görünümü](https://bilgehandk.github.io/FlintEngine/tr/three-d.html) hazır, [3D zaman çizelgeleri](https://bilgehandk.github.io/FlintEngine/tr/three-d.html#timelines), 3D prefab ve bir [match-3 örneği](https://bilgehandk.github.io/FlintEngine/tr/sample-game.html#jewels-3d) ile. Tek bir Mac’te macOS ve Web player’larında [ölçüldü](https://bilgehandk.github.io/FlintEngine/tr/performance.html#three-d); telefonda ve Windows’ta ölçülmedi |
| Paketleme | Boyut denetimli komut satırı build'i |

## Editör: Flint Studio

Unity içinde bir pencere (*Flint → Studio*) **ya da kendi başına bir uygulama** (macOS ve Windows): sprite yerleştir, tile boya, değerleri düzenle ve oynat. Unity uygulamayı bir kez derler; sonrasında yalnız oyun derlemek için gerekir ([nasıl](https://bilgehandk.github.io/FlintEngine/tr/studio-app.html)). Windows uygulaması Windows'ta hiç çalıştırılmadı.

```bash
tools/studio_app.sh macos
```

```bash
tools/studio_app.sh open
```

<p align="center">
  <img src="Docs/src/assets/studio-app.png" alt="macOS uygulaması olarak çalışan Flint Studio" width="720">
</p>

<p align="center">
  <img src="Docs/src/assets/studio-timeline.png" alt="Flint Studio animasyon zaman çizgisi" width="720">
</p>

Açılışta son projelerini gösterir; gereken şey bir sağ tık ya da birkaç harf ötede: sahnede menü, aranabilir component ve kısayol listesi (⌘/), F2 ile ad değiştirme ve az önce ne olduğunu söyleyen bildirim. Sahneler sekmelerde açılır ve paneller taşınabilir; entity'ler kopyalanıp yapıştırılır; asset adı değişince onu gösterenler de değişir, silinen geri getirilebilir; betik sayfası oyunun C# kodunu okur ve değiştirir. Ayrı pencereler, kod tamamlama, betik hata ayıklama ve başka konularda [hâlâ Godot ve Unity'nin gerisinde](https://bilgehandk.github.io/FlintEngine/tr/studio.html#compare).

<p align="center">
  <img src="Docs/src/assets/studio-start.png" alt="Son projelerle başlangıç ekranı" width="356">
  <img src="Docs/src/assets/studio-scene-menu.png" alt="Sahne görünümü menüsü" width="356">
</p>

<p align="center">
  <img src="Docs/src/assets/studio-components.png" alt="Yazarak component ekleme" width="356">
  <img src="Docs/src/assets/studio-shortcuts.png" alt="Aranabilir kısayol listesi" width="356">
</p>

<p align="center">
  <img src="Docs/src/assets/studio-tabs.png" alt="Sekmelerdeki sahneler" width="356">
  <img src="Docs/src/assets/studio-scripts.png" alt="Betik sayfası" width="356">
</p>

Anahtarlar arası eğriler, ebeveyn ve prefab, ses mikseri ve girdi haritası aynı yerde düzenlenir:

<p align="center">
  <img src="Docs/src/assets/studio-curve.png" alt="İki anahtar arasında eğri" width="356">
  <img src="Docs/src/assets/studio-prefab.png" alt="Çocuk entity ve prefab kopyası" width="356">
</p>

<p align="center">
  <img src="Docs/src/assets/studio-mixer.png" alt="Ses mikseri" width="356">
  <img src="Docs/src/assets/studio-input.png" alt="Girdi haritası" width="356">
</p>

Telefon ya da masaüstü ekranını görün, atlas ve performans bütçelerini denetleyin, menü tasarlayın:

<p align="center">
  <img src="Docs/src/assets/studio-performance.png" alt="Masaüstü ekranında performans sekmesi" width="356">
  <img src="Docs/src/assets/ui-designer.png" alt="UI tasarımcısı" width="356">
</p>

Kart ve tahta oyunları için ilk 3D çizim (kodla yapıldı):

<p align="center">
  <img src="Docs/src/assets/three-d-table.png" alt="Gölgeli 3D kart masası" width="720">
</p>

Tahtası 3D olan match-3 örneği, iOS Simülatöründe:

<p align="center">
  <img src="Docs/src/assets/jewels-3d.png" alt="3D Jewels" width="236">
</p>

Yaygın oyun türleri için hazır başlangıç düzenleri gelir:

<p align="center">
  <img src="Docs/src/assets/template-platformer.png" alt="Platform şablonu" width="236">
  <img src="Docs/src/assets/template-rpg.png" alt="RPG odası şablonu" width="236">
  <img src="Docs/src/assets/template-cards.png" alt="Kart masası şablonu" width="236">
</p>

Şablonlar yer tutucu çizimli seviye düzenleridir; hazır oyun kuralı içermez.

## Editör mikro ölçümleri

Apple M2 Pro, Burst açık, medyan değerler; player'da değil Unity editöründe ölçüldü. [Yöntem ve tüm sayılar](https://bilgehandk.github.io/FlintEngine/tr/performance.html#measurements).

| Ölçülen | Süre | Bütçe |
|---|---|---|
| 100.000 entity'yi hareket ettirmek | 0,14 ms | 0,5 ms |
| 10.000 entity yaratıp silmek | 0,78 ms | 4 ms |
| Y sıralı 50.000 sprite'ı çizime hazırlamak | 0,41 ms | 4 ms |
| 5.000 hareketli cismin çarpışması | 0,53 ms | 2 ms |
| 100.000 sprite'ı canlandırmak | 0,50 ms | 1 ms |
| 100.000 parçacığı hareket ettirip sprite yapmak | 0,42 ms | 2 ms |

## Testleri çalıştır

```bash
tools/test.sh all
```

## Klasörler

```
Packages/com.bilgehandk.flint.core    motorun kendisi (Unity sahne kodu yok)
Packages/com.bilgehandk.flint.core3d  kart ve tahta oyunları için 3D (mesh, kamera, model dosyaları)
Packages/com.bilgehandk.flint.host    Unity ile konuşan katman
Packages/com.bilgehandk.flint.host3d  3D’yi sprite’ların altına çizer
Packages/com.bilgehandk.flint.tools   editör, içerik derleyici, paketleme
Assets/Game                       örnek oyun
Docs/src                          doküman kaynakları
tools/                            test, build, doküman ve ekran görüntüsü script'leri
```

## Katıl

Soru, hata bildirimi ve pull request'e açığız. Önce [katkı kurallarını](CONTRIBUTING.md#katkı-kuralları) oku. Flint işine yararsa bir ⭐ başkalarının da bulmasına yardım eder.

Lisans: [MIT](LICENSE). Üçüncü taraf çalışmalar: [bildirimler](THIRD_PARTY_NOTICES.md).
