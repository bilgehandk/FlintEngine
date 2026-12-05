# Flint Studio: arayüz ve kullanım planı (UX)

İstek (2026-12-05): Studio'nun arayüzü ve kullanımı Godot ve Unity düzeyine çıksın; sorular kıdemli motor mühendisi
olarak cevaplansın, kullanıcıya soru sorulmasın; en sonda dokümanlar, ekran görüntüleri ve README yenilensin.

## 1. Bulgular

Derlenmiş uygulamanın 2026-12-05 öz sınama görüntülerinden; karşılaştırma Godot'nun "First look at Godot's
interface" sayfası ve Unity 6.3 kılavuzunun Scene view bölümü ile.

| # | Bulgu | Godot / Unity'de |
|---|---|---|
| B1 | Kaydırma çubukları kalın ve beyaz; temayla uyumsuz | İnce, koyu |
| B2 | Alt ve sağ sekmeler panel boyunca gerilmiş düğmeler | Sola yaslı, dar sekmeler; etkin sekmeye tıklayınca alt panel kapanır |
| B3 | Arama kutularında ne aranacağını söyleyen metin yok | Her aramada yer tutucu metin |
| B4 | Araç çubuğu harf düğmeleri; simge yok | Simgeler, kısayol ipucunda |
| B5 | Başlangıç ekranı iki düğme ve ham, kullanıcı adını gösteren yollar | Kartlar: ad, yol, son düzenleme; listeden çıkarma, arama |
| B6 | Yeni proje her zaman platform sahnesiyle başlıyor | Şablon seçilir |
| B7 | Hiyerarşide sprite'ı olmayan varlığın simgesi yok; çocuklar katlanamıyor; yerinde ad değiştirme yok | Tür simgeleri, katlama, F2/Return ile ad değiştirme |
| B8 | "Add Component" uzun, aranamayan bir menü | Aranabilir seçici |
| B9 | Sahne görünümünde sağ tık menüsü ve yakınlaştırma göstergesi yok | İkisi de var |
| B10 | Kaydetme ve hata yalnız alttaki küçük durum satırında | Bildirim balonları; kaydedilmemiş işareti |
| B11 | Kısayolları listeleyen bir yer yok | Kısayol listesi |
| B12 | Dilimleme satırı varlık panelinde sürekli yer kaplıyor; seçili varlık belli değil; sağ tık yok | Seçim vurgusu, bağlam menüsü |

## 2. Kararlar (soru → cevap)

1. **Tüm görünümü yeniden mi yazalım?** Hayır. Düzen (hiyerarşi, görünüm, denetçi, alt panel) iki rakiple aynı;
   eksik olan işçilik ve kullanım kısayolları. Var olan paneller geliştirilir.
2. **Simge dosyası indirelim mi?** Hayır. Simgeler Painter2D ile çizilir: indirme, lisans ve atlas gerekmez, her
   ölçekte keskindir.
3. **Üç üst satır (sayfalar, menü, araç çubuğu) birleşsin mi?** Uygulamada menü ile sayfa düğmeleri tek satıra
   alınmaz; menü Unity içindeki pencerede de gerekli ve sayfaların yalnız birinde var. Bunun yerine satırlar
   sıkılaştırılır.
4. **Her yeni davranış nerede test edilir?** Karar mantığı Studio.Model'de (UnityEngine'siz) birim testle; pencere
   davranışı Studio.Tests'te gerçek pencereyle. Önce kırmızı görülür.
5. **Motorun çalışma zamanı değişir mi?** Hayır; yalnız Studio. Oyunların boyutu ve hızı etkilenmez.
6. **Dil?** Studio İngilizce kalır; dokümanlar iki dilde güncellenir.

## 3. Aşamalar

- **X1 Görünüm:** ince koyu kaydırma çubukları, sola yaslı sekmeler, alt paneli etkin sekmeyle kapatıp açma, arama
  yer tutucuları, boşluk ve renk düzeni.
- **X2 Araç simgeleri:** çizilmiş simgeler, kısayol rozeti.
- **X3 Başlangıç ekranı:** proje kartları (`~` ile kısaltılmış yol, son düzenleme), listeden çıkarma, arama, yeni
  projede tür şablonu seçimi.
- **X4 Hiyerarşi:** tür simgeleri, katlama, yerinde ad değiştirme (F2 / Return), göz düğmesi üzerine gelince.
- **X5 Aranabilir seçici:** "Add Component" için.
- **X6 Sahne görünümü:** sağ tık menüsü (burada varlık ekle…), yakınlaştırma göstergesi ve düğmeleri.
- **X7 Geri bildirim:** bildirim balonları, kaydedilmemiş işareti, kısayol listesi (⌘/).
- **X8 Varlıklar:** seçim vurgusu, bağlam menüsü, dilimleme satırı istenince.
- **X9 Yayın:** ekran görüntüleri yenilenir, dokümanlar (en, tr) ve README güncellenir.

## 4. Kapsam dışı

Görsel betik, eklenti mağazası, sürüklenip her yere takılan paneller, tema seçimi, çoklu açık sahne sekmeleri.
Godot ve Unity'nin gerisinde kalınan bu yerler dokümanda böyle anılır; "onlar kadar iyi" diye bir iddia yazılmaz.

## 5. Durum (2026-12-05)

X1–X9 yapıldı. Derlenen uygulamanın görüntülerine bakınca bulunup düzeltilenler: açılır menüler beyaz temadaydı, aynı
bildirim üst üste yığılıyordu, arama ipuçları yazılmış metin gibi parlaktı, mesh işareti yazı tipinde yoktu, boş
arama sonucu bir şey söylemiyordu. Bir insanın fare ve klavyeyle denemesi yapılmadı; Windows uygulaması
çalıştırılmadı.
