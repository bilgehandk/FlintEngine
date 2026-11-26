# ⚡ Flint

Unity 6 üzerinde çalışan, **veri odaklı, yalnızca 2D** bir mini oyun motoru. Unity sadece platform katmanıdır (pencere, input, ses, GPU, build); simülasyon, render hazırlığı ve çarpışma Flint'te çalışır.

📚 **Dokümantasyon:** https://bilgehandk.github.io/FlintEngine/

> **Durum:** erken geliştirme. Core ECS, iskelet ve render'ın CPU hazırlığı hazır; **henüz ekrana çizmiyor**.

## Bugün neler var

- Nesil sayaçlı entity'ler, sparse-set component depoları, Burst job'lara açılan view'lar
- Burst içinden yazılabilen command buffer
- Sprite culling, kararlı radix sıralama ve quad vertex üretimi (tek Burst job)
- Sabit timestep, PCG32 RNG, deterministik dünya hash'i
- Tek `MonoBehaviour`'lu host döngüsü
- Komut satırı build script'i (Android AAB ve iOS Xcode projesi yerelde alındı)
- Davranış, oracle, invariant, determinizm, sıfır-alloc ve performans testleri

## Hızlı başlangıç

Unity `6000.3.7f1` gerekir.

```bash
git clone https://github.com/bilgehandk/FlintEngine.git
cd FlintEngine
tools/test.sh all
```

## İlk ölçümler

Apple M2 Pro, Unity editörü, Burst açık. Mobil ve player ölçümü henüz yok.

| Benchmark | Medyan | Bütçe |
|---|---|---|
| 100k entity hız entegrasyonu | 0,14 ms | 0,5 ms |
| 100k entity dünya hash'i | 0,09 ms | 2 ms |
| 10k yarat + 10k sil (command buffer) | 1,54 ms | 4 ms |
| 50k sprite render hazırlığı (Y sıralamalı, çizim hariç) | 0,82 ms | 4 ms |

## Yapı

```
Packages/com.studio.flint.core    ECS ve simülasyon
Packages/com.studio.flint.host    Unity platform katmanı
Packages/com.studio.flint.tools   Editör araçları ve build
Assets/Game                       Örnek oyun (M8)
Perf/baselines                    Performans referansları
Docs/src                          Doküman kaynakları
tools/                            Test, build ve doküman script'leri
```

Katkı kuralları: [CONTRIBUTING.md](CONTRIBUTING.md). Lisans: [MIT](LICENSE).
