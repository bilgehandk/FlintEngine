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

**Yalnızca masaüstünde ölçüldü; telefon ölçümü bekleniyor.** Apple M2 Pro'da (macOS Mono player), **8,3 ms'ye** (120 FPS) sığan ölçülmüş en büyük hareketli sprite sayısı **Flint ile 500.000**, bu tek sahne için elle yazılmış Burst job ve mesh ile (C2) 200.000, optimize SpriteRenderer'larla (C1) 10.000. Elle yazılmış Godot `MultiMesh` **1.000.000**'a ulaşıyor.

Yani bu makinede Flint, SpriteRenderer kurulumlarının çok önünde (5.000 sprite'tan itibaren 11 – 48 kat). Elle yazılmış Unity koduna karşı **10.000 ve 25.000'de geride**, **5.000 ve 50.000'de aynı**, **100.000'den itibaren önde** (200.000'den itibaren üçte bir daha az süre); üstelik her karede culling ve sıralama da yapıyor. **C# ile Godot 4.7.2'ye** karşı 25.000'den itibaren sprite başına bir `Sprite2D` node'unun 14 – 33 kat önünde; ama **elle yazılmış Godot `MultiMesh` 100.000 sprite'tan itibaren Flint'i geçiyor, 200.000'den itibaren yaklaşık iki kat** ([ayrıntı](#against-godot)).

Büyük sahneler tüm çekirdeklerde hazırlanıyor; 50.000 sprite'ta bu, editörde hazırlığı 0,57'den 0,20 ms'ye indirdi ([nasıl](https://bilgehandk.github.io/FlintEngine/tr/rendering.html#cores)).

<p align="center">
  <img src="Docs/src/assets/perf/macos-mac14-10-mono-frame-log-tr.svg" alt="C0, C1, C2, Flint A ve Flint B için sprite sayısına göre medyan kare süresi, log ölçek" width="760">
</p>
<p align="center">
  <img src="Docs/src/assets/perf/macos-mac14-10-mono-threads-tr.svg" alt="100.000 sprite'ta ana thread, render thread ve GPU süresi" width="760">
</p>

Kanıt: [`Perf/evidence/2026-12-06-macos-sprites-7bc2ba7`](Perf/evidence/2026-12-06-macos-sprites-7bc2ba7) · ham veri: [`Perf/data/results.csv`](Perf/data/results.csv)

Milisaniye cinsinden medyan kare süresi, üç çalıştırma, Apple M2 Pro, macOS 15.6.1, Unity 6000.3.7f1, Mono player, Burst açık, commit `7bc2ba7`. ⚠: çalıştırmalar arasında %10'dan fazla fark var. Sprite başına bir SpriteRenderer 100.000'in üstünde çalıştırılmadı.

| Sprite | C1: optimize Unity | C2: elle yazılmış job + mesh | Flint A (mesh) | Flint B (instancing) |
|---|---|---|---|---|
| 1.000 | 0,60 | 0,14 ⚠ | 0,20 | 0,11 |
| 5.000 | 2,20 | 0,20 | 0,20 ⚠ | 0,20 |
| 10.000 | 4,41 | 0,20 | 0,30 ⚠ | 0,30 |
| 50.000 | 31,8 | 0,70 | 0,70 ⚠ | 0,71 |
| 100.000 | 71,4 | 1,79 | 1,50 ⚠ | 1,40 |
| 200.000 | ölçülmedi | 4,40 | 2,90 | 2,70 |
| 500.000 | ölçülmedi | 10,9 ⚠ | 7,41 | 7,20 |
| 1.000.000 | ölçülmedi | 25,0 ⚠ | 15,7 | 14,9 |
| Karma oyun sahnesi | ölçülmedi | ölçülmedi | ölçülmedi | ölçülmedi |
| Herhangi bir telefon | ölçülmedi | ölçülmedi | ölçülmedi | ölçülmedi |

<a id="against-godot"></a>**Godot'a karşı (C#)**

Aynı rastgele sayı üreteciyle kurulan aynı sahne, Godot 4.7.2 release paketinde (.NET 9, Mobile renderer, Metal), aynı Mac'te aynı gün, üç çalıştırma, aynı commit.

| Sprite | Godot: sprite başına bir `Sprite2D` node'u | Godot: tüm çekirdeklerde doldurulan elle yazılmış `MultiMesh` | Flint A (mesh) |
|---|---|---|---|
| 1.000 | 0,41 | 0,41 ⚠ | 0,20 |
| 5.000 | 0,77 | 0,41 ⚠ | 0,20 ⚠ |
| 10.000 | 1,60 | 0,44 ⚠ | 0,30 ⚠ |
| 25.000 | 6,88 | 0,52 ⚠ | 0,50 ⚠ |
| 50.000 | 18,6 | 0,89 ⚠ | 0,70 ⚠ |
| 100.000 | 49,4 | 1,28 ⚠ | 1,50 ⚠ |
| 200.000 | ölçülmedi | 1,32 ⚠ | 2,90 |
| 500.000 | ölçülmedi | 4,05 ⚠ | 7,41 |
| 1.000.000 | ölçülmedi | 7,94 ⚠ | 15,7 |

- **Godot'un elle yazılmış `MultiMesh`'i 100.000 sprite'tan itibaren Flint'ten hızlı:** 100.000'de %15, 200.000'den itibaren yaklaşık iki kat. GPU'ya her karede sprite başına 48 bayt gönderiyor, Flint'in mesh yolu 96; olası neden bu, ama henüz kanıtlanmadı. Culling ve sıralama yapmıyor.
- 50.000'e kadar Flint aynı düzeyde veya önde; ancak burada tek sprite'lık bir Godot sahnesi bile 0,39 ms sürüyor, bu civardaki farklar az şey söyler.
- Godot'un node'ları Flint'in epey gerisinde (25.000'den itibaren 14 – 33 kat), Unity'nin SpriteRenderer'larının önünde.
- Bu, bir gün önceki ölçümün yerine geçer: o ölçüm 1,7 ms'lik bir taban bulmuş ve hüküm verememişti; başka programlar çalışırken alınmıştı. Bugünkü üç `MultiMesh` çalıştırmasından biri 10.000 sprite'tan itibaren yine 6,9 ms civarında kaldı; medyan onu dışarıda bırakıyor, işaret de gösteriyor.

Kanıt: [`Perf/evidence/2026-12-06-macos-sprites-godot-7bc2ba7`](Perf/evidence/2026-12-06-macos-sprites-godot-7bc2ba7)

Çöp: bu ölçümde her Unity ve Flint yolu kare başına 0 B ayırdı; geliştirme player'ında ölçüldü ([kanıt](Perf/evidence/2026-12-05-macos-sprites-development-187d797)).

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

> **Sınırlamalar**
> - Telefon, tablet veya Windows ölçümü ve kullanılabilir Web süresi yok. Bu sayılar telefonlar hakkında bir şey söylemez.
> - Godot: yalnızca kare süresi; bellek, telefonlar ve diğer paket türleri ölçülmedi.
> - Tek bilgisayar, Unity `6000.3.7f1`, Mono player (IL2CPP değil), Built-in render pipeline (C1'in URP sürümü henüz yok), vSync kapalı, 1280×720 pencere.
> - Yalnızca hareketli ve hepsi görünür sprite'lar. Karma oyun sahnesi, telefonda açılış, ısınma ve pil ölçülmedi.
> - 2 ms altındaki birçok medyan yaklaşık 0,1–0,2 ms'lik basamaklara oturuyor. Nedeni belirlenmedi; bu kadar küçük farklar az şey söyler.
> - Henüz cihaz fotoğrafı veya Profiler görüntüsü yok; kanıt, ham raporlar ve player günlük satırlarıdır.

[Tüm sayılar ve yöntem](https://bilgehandk.github.io/FlintEngine/tr/performance.html#comparison)

<p align="center">
  <img src="Docs/src/assets/game-run.gif" alt="Örnek oyun Ember Run, yatay ekranda" width="560">
  <img src="Docs/src/assets/game-phone.gif" alt="Aynı oyun dik tutulan telefonda" width="146">
</p>

## Flint nedir?

Pencereyi açmak, girdiyi okumak, ses çalmak, ekran kartıyla konuşmak ve uygulamayı paketlemek Unity'nin işi. **Geri kalan her şey Flint'in:** oyun nesneleri, hareket, çarpışma, animasyon, arayüz ve her karenin hazırlanması.

Ekranda çok sayıda nesne olan 2D, kart veya tahta oyunları yapıyor ve kodunun tam olarak ne kadar zaman harcadığını bilmek istiyorsan sana göre.

- **Masaüstünde hızlı:** Apple M2 Pro'da 50.000 hareketli sprite, kare başına yaklaşık 0,7 ms sürer; neyle karşılaştırıldığı için [Performans](#performans) bölümüne bak.
- **Çöp üretmez:** oyun döngüsü kare başına 0 bayt bellek ayırır; testler bunu denetler.
- **Testli:** 1.000'den fazla test; yavaşlamada kırmızıya dönen performans testleri dahil.
- **Belgeli:** akış şemaları ve etkileşimli gösterimler, Türkçe ve İngilizce.

> **Durum: erken aşama.** Tek bir bilgisayarda (Apple M2 Pro) ve iOS Simulator'da test edildi. Telefonda ölçülmedi. Web paketi headless Chrome'da çalışıyor (Brotli ile 3,38 MB) ama henüz güvenilir süresi yok; Windows denenmedi.

## Kendi projene ekle

*Window → Package Manager → + → Add package from git URL* ile şu beşini sırayla ekle, sonra *Flint → New 2D Game* seçip **Play**'e bas.

```text
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.core
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.core3d
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.host
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.host3d
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.tools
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
Packages/com.studio.flint.core    motorun kendisi (Unity sahne kodu yok)
Packages/com.studio.flint.core3d  kart ve tahta oyunları için 3D (mesh, kamera, model dosyaları)
Packages/com.studio.flint.host    Unity ile konuşan katman
Packages/com.studio.flint.host3d  3D’yi sprite’ların altına çizer
Packages/com.studio.flint.tools   editör, içerik derleyici, paketleme
Assets/Game                       örnek oyun
Docs/src                          doküman kaynakları
tools/                            test, build, doküman ve ekran görüntüsü script'leri
```

## Katıl

Soru, hata bildirimi ve pull request'e açığız. Önce [katkı kurallarını](CONTRIBUTING.md#katkı-kuralları) oku. Flint işine yararsa bir ⭐ başkalarının da bulmasına yardım eder.

Lisans: [MIT](LICENSE)
