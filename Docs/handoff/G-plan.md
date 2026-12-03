# Tür desteği planı (G fazları)

2026-12-01'de kullanıcıyla iki soru turunda (grilling) anlaşıldı; kullanıcı iki turda da "hepsi evet" dedi.

## Kararlar

1. FPS yok: 3D kuralı sürüyor. Nişancı ihtiyaçları 2D'de (RPG dövüşü: mermi, nişan alma) karşılanır.
2. Sıra: hyper casual → kart/tahta → RPG.
3. Bir tür; oynanabilir örnek oyun, Studio şablonu ve görselli doküman sayfası olunca "destekleniyor" sayılır.
4. Önce ortak temel.
5. Mobil servisler: motorda yalnızca titreşim ve boş arayüzler; SDK paketlenmez.
6. Ağ yok. Sıra tabanlı çekirdek deterministik; aynı cihazda iki oyuncu ve basit bilgisayar rakip.
7. Hyper casual örneği: tek parmakla şerit kaçışı (engel, para, hızlanan bölümler).
8. Kart/tahta örneği: üç sütunlu kart düellosu (sürükle-bırak, bilgisayar rakip, geri alma).
9. RPG örneği: köy ve zindan, gerçek zamanlı dövüş, iki karakterle konuşma, envanter, bir görev, kayıt.
10. İçerik: JSON tabloları, seçenekli diyalog düğümleri, adlandırılmış bayraklar; script dili yok; Studio'da tablo ve diyalog editörü.
11. Tek dünya; sahne değişince yalnızca "kalıcı" işaretli entity'ler kalır; üstünde küçük bir durum yığını.
12. Fazlar sorulmadan sırayla uygulanır, her fazın sonunda rapor. Yalnızca eşik/baseline gevşetme, paket indirme gibi
    kullanıcının kararı olan yerlerde durulur.

## Fazlar

| Faz | İçerik |
|---|---|
| G1 ✅ | Oyun durumu yığını ve sahne geçişi (kalıcı entity'ler, geçiş efekti): `StateStack`, `ScreenTransition`, `SceneStage`, `Persistent2D` |
| G2 ✅ | Sıralı tween ve temas başladı/bitti olayları: `TweenSequences`, `TweenSequenceJob`, `ContactTracker` |
| G3 ✅ | Kamera takibi, sınırlar ve sarsıntı: `CameraRig`, `CameraShake`, `Camera2D.ClampedTo` |
| G4 ✅ | Kaydırılabilir liste, nine-slice, yapılı kayıt, titreşim ve servis arayüzleri |
| G5 ✅ | Hyper casual örnek oyun: Şerit Kaçışı (`Assets/Game/Dash`) |
| G6 ✅ | Kart/tahta parçaları (`PointerDrag`, `UndoHistory`, `BoardGrid`, `HandLayout`) ve kart düellosu (`Assets/Game/Duel`) |
| G7 | RPG parçaları (çok katmanlı/otomatik tile, yol bulma, diyalog, veri tabloları) |
| G8 | RPG örnek oyunu |
