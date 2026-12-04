# S — Ayrı Studio uygulaması

Bitti: `tools/studio_app.sh macos|windows|open|selftest [--build]`; kararlar tur 35; sayfa `studio-app.html`.
Açık: Windows'ta hiç çalıştırılmadı; uygulamayı bir insanın fare/klavyeyle denemesi; imza/noter; dağıtımdan önce
Unity lisans koşulları; masaüstünden dosya sürükleme; uygulamada diyalog/tablo editör pencereleri (G7).

# P — Performans doğrulama (sürüyor)

Kaynak plan: kullanıcının "Flint Performance Validation" metni; kararlar: Docs/src/*/decisions.html tur 34.

Bitti
- Player ölçüm koşucusu (c0, c1, c2, flintA, flintB), JSON rapor, `tools/bench.sh macos`, `tools/perf_report.py`
  (veri `Perf/data/results.csv`, grafikler `Docs/src/assets/perf/`, kanıt `Perf/evidence/`).
- macOS Mono player: üç çalıştırmalı karşılaştırma; geliştirme player'ında 0 B çöp (sayaç kanıtlı).
- README(.tr), Genel Bakış, Performans sayfaları; "Editör penceresi olmadan" bölümü.
- Android APK ve iOS Xcode projesi paketleniyor.
- Boş Unity projesine karşı boyut ve macOS açılış süresi: `tools/startup_size.sh`.

Açık
- Cihaz ölçümü: orta (ve düşük) seviye Android, iPhone 16e (imza kullanıcıda). Isınma ve pil.
- Web modülü kuruldu; örnek oyun ve ölçüm sayfası headless Chrome'da çalışıyor. Web süreleri geçersiz işaretli
  (pil + uyku): prize takılı, uyanık Mac'te `tools/bench_web.sh 3` tekrarlanacak. Web'de Burst kapalı.
- Mac IL2CPP modülü indirildi ama macOS, Unity.app içine kopyalamayı engelledi; kullanıcı kuracak
  (`unity install-modules --editor-version 6000.3.7f1 -m mac-il2cpp`), sonra `tools/bench.sh macos-il2cpp 3`.
- Windows makinesi yok.
- Karma iş yükü (Ember Run), 500 ölçeği, C1 sürümüne karşı açılış ve boyut, telefonda açılış.
- C1'in URP/SRP Batcher sürümü. 2 ms altı sürelerdeki 0,1–0,2 ms basamaklarının nedeni.
- Masaüstünde C2, Flint A'dan hızlı; fark hazırlık (culling + sıralama + quad yazımı). Telefonda darboğaz
  ölçülmeden optimize edilmez.
- Linux CI baseline'ı (P7).
