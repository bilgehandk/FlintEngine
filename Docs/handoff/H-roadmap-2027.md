# Flint: eksikler, kararlar ve rota

Durum: 2026-12-09. P0 ve P1 yapıldı (0.1.2), P2 sıradaki. Kullanıcı bütün kararları devretti ("tüm yetki sende"); ➡️ satırları
verilmiş karardır. Devredilmeyenler: secret ekleme, indirme, imzalama, eşik ve baseline gevşetme, `git stash` silme.

Kaynaklar: bu repo denetimi, 2026-12-09 tarihli ayrı plan (`claude/bold-rhodes-96464b` dalı,
`Docs/plans/2026-12-09-eksikler-ve-yol-haritasi.md`, R0–R6) ve temiz kurulum denemesi (OpenUPM'den boş projeye).

## Diğer planın denetimi

| İddia | Sonuç |
|---|---|
| CI kapsam filtresi `Flint.Core3D` ve `Flint.Host3D`'yi dışarıda bırakıyor, secret gelince kapı kırmızı olur | **Doğru**, `tools/coverage_gate.py` ikisini istiyor. P0'da düzeltildi |
| CI'da Unity testi, kapsam ve build hiç koşmadı | Doğru (secret yok) |
| README OpenUPM'i anmıyor, Git URL'leri sürümsüz | Doğru. P0'da düzeltildi |
| `GLOSSARY.md` yok, `flint.core` açıklaması eski | Doğru. İkisi de düzeltildi |
| Eski G4 stash'i duruyor | Doğru: 2 Aralık'tan kalma birleştirme stash'i. Silmek geri alınamaz, kullanıcıya bırakıldı |
| iOS boyut kapısı kırmızı (+%13,7 / sınır %10) | Doğrulanmadı (bellek notuna dayanıyor), P3'te ölçülecek |
| Android ve Windows için cihaz alma, bulut çiftliği | **Reddedildi**, aşağıya bak |

Bu plana eklenenler (diğer planda yok): paket içi README/LICENSE/CHANGELOG, Input System desteği, sürüm kayması kontrolü,
web demo, kullanıcı edinimi. Önceki turda yazdığım "iPhone cümlesi ile performans sayfası çelişiyor" notu **yanlıştı**:
"60 kare koştu, 15 çizildi" Lucky Hands dinlenme sahnesi, "saniyede 11,6 çizim" 20.000 sprite'lı enerji sahnesi; ikisi de kanıtlı.

## Kararlar

❓ **Q1** - Android ve Windows cihazı yok. İddia ne olacak?
➡️ Hiçbir iddia. README, OpenUPM sayfası ve paket README'leri "Apple M2 Pro ve iPhone 16e'de ölçüldü; Android ve Windows
ölçülmedi" der. Ölçüm gelene kadar bu cümle kalır; doğrulamadan "destekleniyor" yazılmaz.

❓ **Q2** - Bulut cihaz çiftliği (Firebase Test Lab, Device Farm)?
➡️ Hayır. Hesap açmak ve ücret gerektirir, süre sayıları gürültülü olur, ölçüm kuralı "cihaz sayısı olmadan iddia yok".
Yerine topluluk ölçümü: `.github/ISSUE_TEMPLATE/measurement.yml` ile başkaları kendi cihazının sayısını gönderir.

❓ **Q3** - Windows ve Android'de neyi kanıtlayabiliriz?
➡️ Yalnız "derleniyor". Secret eklenince CI'daki `BuildWindows` ve `BuildAndroid` işleri bunu kanıtlar; çalıştırma ve süre
kanıtı değildir ve öyle yazılır.

❓ **Q4** - Önce özellik mi, doğrulama mı?
➡️ Doğrulama. G8 (RPG örneği), E11 ve açık Studio pencereleri P5'e kadar donuk.

❓ **Q5** - Yeni Input System?
➡️ P2'de ikinci bir `IInputBackend` uyarlayıcısı (`Flint.Host.InputSystem`, ayrı asmdef, `versionDefines` ile isteğe bağlı).
Çekirdek ve oyun kodu değişmez. Şimdi yapılmadı: ~20 üyelik arayüz ve eski `KeyCode` eşlemesi ayrı test ister.

❓ **Q6** - `Samples~` gerekli mi?
➡️ Hayır. *Flint → New 2D Game* zaten çalışan bir oyun üretiyor ve kurulum denemesinde 10 sprite çizip yürüttü.

❓ **Q7** - Web demo?
➡️ P2: Ember Run Pages'te. Brotli başlıkları Pages'te sunulmadığı için sıkıştırmasız boyut ölçülür, karar ona göre.

## Rota

| Faz | İş | Bitti sayılması | Kim | Durum |
|---|---|---|---|---|
| **P0 Giriş kapısı** | Paket başına README, LICENSE.md, CHANGELOG.md ve `.meta`; `package.json` bağlantıları; README'de OpenUPM; eskiyen belge cümleleri; `flint.core` açıklaması; issue şablonları (hata, ölçüm raporu) | `check_packages.py` 0 sorun; docs ve rules yeşil | Ben | Yapıldı |
| **P1 Güven** | CI kapsam filtresi düzeltmesi; `check_packages.py` ve testi CI'da; `install_check.sh --openupm` | Yayından sonra `--openupm 0.1.2` geçer | Ben | Yapıldı, kurulum sürümü yayın sonrası denenir |
| **P2 Deneme** | Input System uyarlayıcısı; Pages'te web demo | Yeni projede ayar değiştirmeden Play | Ben | Sırada |
| **P3 Telefon** | iOS boyut kapısını yeşile çek; dokunma, safe area, ısıl koşu, 3D; 3D'de 25. çağrı | `Perf/evidence`'ta her metrik | Ben (iPhone bağlıyken) | Bekliyor |
| **P4 Secret ve CI** | Unity secret'ları; test, kapsam, 4 derleme yeşil | `main`'de tüm işler yeşil | **Kullanıcı** (secret), ben | Bekliyor |
| **P5 Kullanıcı** | Yayın planı, 5 dış kullanıcı, geri bildirime göre yeni rota; G8 yalnız talep varsa | 5 kayıtlı geri bildirim | Birlikte | Bekliyor |

## Kullanıcıya kalanlar

- GitHub secret'ları `UNITY_LICENSE`, `UNITY_EMAIL`, `UNITY_PASSWORD` (P4). Ben ekleyemem.
- Settings → General → Discussions'ı aç (ben bu ayarı değiştirmem).
- Eski G4 stash'i: `git stash show -p stash@{0}` ile bak, gerekmiyorsa `git stash drop`.
- Android ve Windows ölçümü: cihaz olmadığı için askıda.
