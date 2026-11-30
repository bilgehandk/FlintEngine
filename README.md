<p align="center">
  <img src="Docs/images/logo.png" alt="Flint logo" width="220">
</p>

<h1 align="center">Flint</h1>

<p align="center">
  A data-oriented, 2D-only mini game engine on Unity 6.<br>
  <a href="https://bilgehandk.github.io/FlintEngine/"><strong>Documentation</strong></a> ·
  <a href="#english">English</a> ·
  <a href="#türkçe">Türkçe</a>
</p>

---

## English

Unity is only the platform layer (window, input, audio, GPU, build). Simulation, render preparation, input handling and camera math run in Flint.

📚 **Documentation:** https://bilgehandk.github.io/FlintEngine/ — flowcharts, interactive algorithm demonstrations, API reference.

> **Status:** early development. ECS (M1), sprite rendering (M2), input, camera and time (M3), the content pipeline (M4), collision (M5) and animation, text and audio (M6) work on desktop. A scene editor (Flint Studio), an in-game UI and a sample game are included. Nothing has been measured on a phone.

### What works today

- Generational entities, sparse-set component stores, views for Burst jobs
- A command buffer that Burst jobs can write
- Sprite culling, stable radix sort and quad vertex generation in one Burst job; drawing through dynamic meshes
- Input from keyboard, gamepad, mouse and touch, latched so that no press is lost between fixed steps
- 2D camera with pixel-perfect snapping and safe area; position interpolation; pause and time scale
- Fixed timestep, PCG32 random numbers, deterministic world hash and input replay
- Content pipeline: atlas packer, JSON scenes compiled to verified binaries, prefabs, saving, version migration, non-blocking loading
- Collision: boxes and circles on a hashed grid, swept movement against tile levels
- Immediate mode UI, easing tweens and touch gestures
- **Ember Run**, a tested arcade sample game ([walk through](https://bilgehandk.github.io/FlintEngine/sample-game.html))
- Sprite animation, bitmap text and pooled sound effects
- **Flint Studio**: a scene editor inside Unity with hierarchy, scene view, inspector, assets, genre templates, tilemap painting, undo, command palette and scene play ([guide](https://bilgehandk.github.io/FlintEngine/studio.html))
- A host with a single `MonoBehaviour`, command line builds, app icons
- Behaviour, oracle, invariant, determinism, zero-allocation, pixel read-back and performance tests

### Quick start

Requires Unity `6000.3.7f1`.

```bash
git clone https://github.com/bilgehandk/FlintEngine.git
cd FlintEngine
tools/test.sh all
```

Open `Assets/Game/Scenes/Arcade.unity` and press Play: walk with the arrows or WASD (or drag), dash with Space or a tap, pause with Return. The editor opens with *Flint → Studio*.

### Measurements

Apple M2 Pro, Burst on, medians. Rows are measured in the editor unless noted; there are no mobile measurements.

| Benchmark | Median | Budget |
|---|---|---|
| Velocity integration, 100k entities | 0.14 ms | 0.5 ms |
| World hash, 100k entities | 0.09 ms | 2 ms |
| Create 10k and destroy 10k (command buffer) | 1.5 ms | 4 ms |
| Render preparation, 50k sprites, Y sorted | 0.84 ms | 4 ms |
| The same, interpolated | 0.98 ms | 4 ms |
| Load 10k entities from a scene template and destroy them | 1.3 ms | 4 ms |
| Collision of 5,000 moving bodies | 0.50 ms | 2 ms |
| 100,000 animated sprites | 0.50 ms | 1 ms |
| 50k moving sprites, whole frame (macOS player, M2) | 1.0 ms | 4 ms |
| The same scene with Unity's SpriteRenderer | 35 ms | — |

### Layout

```
Packages/com.studio.flint.core    ECS, time, input state, camera math, content, collision, animation, text, audio, render preparation
Packages/com.studio.flint.host    Unity platform layer
Packages/com.studio.flint.tools   Editor tools and build
Assets/Game                       Sample game (Ember Run) and playground
Assets/Benchmarks                 Render path benchmark
Perf/                             Performance baselines and raw measurements
Docs/src                          Documentation sources (en, tr)
tools/                            Test, build and documentation scripts
```

[Contributing](CONTRIBUTING.md) · [Roadmap](https://bilgehandk.github.io/FlintEngine/roadmap.html) · License: [MIT](LICENSE)

---

## Türkçe

Unity yalnızca platform katmanıdır (pencere, input, ses, GPU, build). Simülasyon, render hazırlığı, input işleme ve kamera matematiği Flint'te çalışır.

📚 **Dokümantasyon:** https://bilgehandk.github.io/FlintEngine/tr/ — akış şemaları, etkileşimli algoritma gösterimleri, API referansı.

> **Durum:** erken geliştirme. ECS (M1), sprite çizimi (M2), input, kamera ve zaman (M3), içerik hattı (M4), çarpışma (M5) ile animasyon, metin ve ses (M6) masaüstünde çalışıyor. Sahne editörü (Flint Studio), oyun içi arayüz ve örnek oyun dahil. Telefonda hiçbir ölçüm yapılmadı.

### Bugün neler var

- Nesil sayaçlı entity'ler, sparse-set component depoları, Burst job'lara açılan view'lar
- Burst içinden yazılabilen command buffer
- Tek Burst job'ında sprite culling, kararlı radix sıralama ve quad vertex üretimi; dinamik mesh ile çizim
- Klavye, gamepad, fare ve dokunma; latch sayesinde sabit adımlar arasında basış kaybolmaz
- Pixel-perfect yuvarlama ve güvenli alanlı 2D kamera; konum interpolasyonu; duraklatma ve zaman ölçeği
- Sabit timestep, PCG32 rastgele sayılar, deterministik dünya hash'i ve input tekrar oynatma
- İçerik hattı: atlas paketleyici, doğrulanmış binary'ye derlenen JSON sahneler, prefab, kaydetme, sürüm migrasyonu, bekletmeyen yükleme
- Çarpışma: hash'li ızgarada kutu ve daire, tile seviyelerine karşı süpürmeli hareket
- Anlık (immediate) arayüz, yumuşatmalı tween ve dokunma hareketleri
- Sprite animasyonu, bitmap metin ve havuzlu ses efektleri
- **Flint Studio**: Unity içinde hiyerarşi, sahne görünümü, inspector, asset'ler, tür şablonları, tilemap boyama, geri alma, komut paleti ve sahne oynatma ([kılavuz](https://bilgehandk.github.io/FlintEngine/tr/studio.html))
- **Ember Run**: testli örnek arcade oyunu ([anlatım](https://bilgehandk.github.io/FlintEngine/tr/sample-game.html))
- Tek `MonoBehaviour`'lu host, komut satırı build'i, uygulama ikonları
- Davranış, oracle, invariant, determinizm, sıfır-alloc, piksel okuma ve performans testleri

### Hızlı başlangıç

Unity `6000.3.7f1` gerekir.

```bash
git clone https://github.com/bilgehandk/FlintEngine.git
cd FlintEngine
tools/test.sh all
```

`Assets/Game/Scenes/Arcade.unity` sahnesini açıp Play'e basın: ok tuşları veya WASD ile (ya da sürükleyerek) yürüyün, Space veya dokunmayla atılın, Return ile duraklatın. Editör *Flint → Studio* ile açılır.

### Ölçümler

Apple M2 Pro, Burst açık, medyan. Aksi belirtilmedikçe editörde ölçüldü; mobil ölçüm yok.

| Benchmark | Medyan | Bütçe |
|---|---|---|
| 100k entity hız entegrasyonu | 0,14 ms | 0,5 ms |
| 100k entity dünya hash'i | 0,09 ms | 2 ms |
| 10k yarat + 10k sil (command buffer) | 1,5 ms | 4 ms |
| 50k sprite render hazırlığı, Y sıralamalı | 0,84 ms | 4 ms |
| Aynısı, interpolasyonlu | 0,98 ms | 4 ms |
| Sahne şablonundan 10k entity yükleme ve silme | 1,3 ms | 4 ms |
| 50k hareketli sprite, tam kare (macOS player, M2) | 1,0 ms | 4 ms |
| Aynı sahne Unity SpriteRenderer ile | 35 ms | — |

### Yapı

```
Packages/com.studio.flint.core    ECS, zaman, input durumu, kamera matematiği, içerik, çarpışma, animasyon, metin, ses, arayüz, render hazırlığı
Packages/com.studio.flint.host    Unity platform katmanı
Packages/com.studio.flint.tools   Editör araçları ve build
Assets/Game                       Örnek oyun (Ember Run) ve oyun alanı
Assets/Benchmarks                 Render yolu benchmark'ı
Perf/                             Performans referansları ve ham ölçümler
Docs/src                          Doküman kaynakları (en, tr)
tools/                            Test, build ve doküman script'leri
```

[Katkı kuralları](CONTRIBUTING.md#katkı-kuralları) · [Yol haritası](https://bilgehandk.github.io/FlintEngine/tr/roadmap.html) · Lisans: [MIT](LICENSE)
