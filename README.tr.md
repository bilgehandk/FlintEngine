<p align="center">
  <img src="Docs/images/logo.png" alt="Flint logosu" width="180">
</p>

<h1 align="center">Flint</h1>

<p align="center">
  <strong>Unity 6 üzerinde çalışan, küçük ve hızlı, yalnızca 2D bir oyun motoru.</strong>
</p>

<p align="center">
  <a href="README.md">English</a> · <strong>Türkçe</strong><br>
  <a href="https://bilgehandk.github.io/FlintEngine/tr/">Dokümantasyon</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/tr/sample-game.html">Örnek oyun</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/tr/studio.html">Editör</a> ·
  <a href="https://bilgehandk.github.io/FlintEngine/tr/roadmap.html">Yol haritası</a>
</p>

<p align="center">
  <img src="Docs/src/assets/game-run.gif" alt="Örnek oyun Ember Run, yatay ekranda" width="560">
  <img src="Docs/src/assets/game-phone.gif" alt="Aynı oyun dik tutulan telefonda" width="146">
</p>

## Flint nedir?

Pencereyi açmak, girdiyi okumak, ses çalmak, ekran kartıyla konuşmak ve uygulamayı paketlemek Unity'nin işi. **Geri kalan her şey Flint'in:** oyun nesneleri, hareket, çarpışma, animasyon, arayüz ve her karenin hazırlanması.

Ekranda çok sayıda nesne olan 2D oyunlar yapıyor ve kodunun tam olarak ne kadar zaman harcadığını bilmek istiyorsan sana göre.

- **Masaüstünde hızlı:** Apple M2 Pro'da (macOS Mono player) 50.000 hareketli sprite, kare başına yaklaşık 1 ms sürer. Yalnızca masaüstünde ölçüldü; telefon ölçümü bekleniyor.
- **Çöp üretmez:** oyun döngüsü kare başına 0 bayt bellek ayırır; testler bunu denetler.
- **Testli:** 1.000'den fazla test; yavaşlamada kırmızıya dönen performans testleri dahil.
- **Belgeli:** akış şemaları ve etkileşimli gösterimler, Türkçe ve İngilizce.

> **Durum: erken aşama.** Tek bir bilgisayarda (Apple M2 Pro) ve iOS Simulator'da test edildi. Telefonda ölçülmedi; Web ve Windows paketleri denenmedi.

## Kendi projene ekle

*Window → Package Manager → + → Add package from git URL* ile şu üçünü sırayla ekle, sonra *Flint → New 2D Game* seçip **Play**'e bas.

```text
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.core
https://github.com/bilgehandk/FlintEngine.git?path=/Packages/com.studio.flint.host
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
| Editör | **Flint Studio**: sahne ve tile, şablonlar, cihaz ekranı önizlemesi, atlas ve performans sekmeleri, UI tasarımcısı, animasyon ve efekt editörleri |
| Paketleme | Boyut denetimli komut satırı build'i |

## Editör: Flint Studio

Unity içinde bir pencere (*Flint → Studio*): sprite yerleştir, tile boya, değerleri düzenle ve oynat.

<p align="center">
  <img src="Docs/src/assets/studio.png" alt="Flint Studio" width="720">
</p>

Telefon ya da masaüstü ekranını görün, atlas ve performans bütçelerini denetleyin, menü tasarlayın:

<p align="center">
  <img src="Docs/src/assets/studio-performance.png" alt="Telefon ekranı çerçevesiyle performans sekmesi" width="356">
  <img src="Docs/src/assets/ui-designer.png" alt="UI tasarımcısı" width="356">
</p>

Yaygın oyun türleri için hazır başlangıç düzenleri gelir:

<p align="center">
  <img src="Docs/src/assets/template-platformer.png" alt="Platform şablonu" width="236">
  <img src="Docs/src/assets/template-rpg.png" alt="RPG odası şablonu" width="236">
  <img src="Docs/src/assets/template-cards.png" alt="Kart masası şablonu" width="236">
</p>

Şablonlar yer tutucu çizimli seviye düzenleridir; hazır oyun kuralı içermez.

## Performans

Apple M2 Pro, Burst açık, medyan değerler; aksi yazmıyorsa Unity editöründe ölçüldü. Henüz telefon ölçümü yok. [Yöntem ve tüm sayılar](https://bilgehandk.github.io/FlintEngine/tr/performance.html).

| Ölçülen | Süre | Bütçe |
|---|---|---|
| 100.000 entity'yi hareket ettirmek | 0,14 ms | 0,5 ms |
| 10.000 entity yaratıp silmek | 0,78 ms | 4 ms |
| 50.000 sprite'ı çizime hazırlamak | 0,82 ms | 4 ms |
| 5.000 hareketli cismin çarpışması | 0,53 ms | 2 ms |
| 100.000 sprite'ı canlandırmak | 0,50 ms | 1 ms |
| 100.000 parçacığı hareket ettirip sprite yapmak | 0,42 ms | 2 ms |
| 50.000 hareketli sprite, tam kare (macOS player) | 1,0 ms | 4 ms |
| Aynı sahne saf kurulumla (sprite başına GameObject + SpriteRenderer; optimize Unity değil) | 35 ms | — |

## Testleri çalıştır

```bash
tools/test.sh all
```

## Klasörler

```
Packages/com.studio.flint.core    motorun kendisi (Unity sahne kodu yok)
Packages/com.studio.flint.host    Unity ile konuşan katman
Packages/com.studio.flint.tools   editör, içerik derleyici, paketleme
Assets/Game                       örnek oyun
Docs/src                          doküman kaynakları
tools/                            test, build, doküman ve ekran görüntüsü script'leri
```

## Katıl

Soru, hata bildirimi ve pull request'e açığız. Önce [katkı kurallarını](CONTRIBUTING.md#katkı-kuralları) oku. Flint işine yararsa bir ⭐ başkalarının da bulmasına yardım eder.

Lisans: [MIT](LICENSE)
