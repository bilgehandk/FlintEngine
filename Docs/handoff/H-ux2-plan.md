# Flint Studio: Godot ve Unity farkını kapatma (UX 2)

İstek (2026-12-05): kopyala-yapıştır, asset yeniden adlandırma ve silme, kalan farklar ve görülen diğer arayüz
eksikleri; sorular kıdemli motor mühendisi olarak cevaplansın; dokümanlar yeni görüntülerle güncellensin.
Karşılaştırma: Godot belgeleri ("First look at Godot's interface", "Customizing the interface", godot-docs deposu).

## 1. Sorular ve cevaplar

1. **Pano ne taşır?** Metin: geçerli bir `flint.scene` JSON'u, sistem panosunda. Sahneler ve projeler arasında
   çalışır, dosyaya elle de yapıştırılabilir. Çocuklar ebeveynle birlikte gider.
2. **Yapıştırınca adlar ve referanslar?** Adlar boş olan ilk ada döner; yapıştırılanlar arasındaki referanslar
   kopyalara bakar; dışarıyı gösteren referans hedef sahnede o ad varsa korunur, yoksa boşalır. Tek geri alma adımı.
3. **Asset adı değişince onu anan dosyalar?** Aynı işlemde yeniden yazılır; yalnız ilgili metin parçası değişir,
   dosyanın biçimi korunur. `.meta` dosyası birlikte taşınır (Unity kimliği kalır). Açık sahnelerde kaydedilmemiş
   iş varsa işlem reddedilir.
4. **C# kodundaki adlar?** Değiştirilmez (güvenli yapılamaz); onay penceresi hangi dosyaların adı andığını söyler.
5. **Silme kalıcı mı?** Hayır. Dosya `Library/FlintStudio/Trash` altına taşınır, *Restore deleted asset* geri
   getirir. Kullanılan bir asset silinmeden önce kullanan dosyalar gösterilir.
6. **Hangi asset'ler?** Dosyası kendine ait olanlar: sprite, sahne (tile ve zaman çizgisiyle), prefab, model, arayüz,
   tablo, font. Klip ve efekt bir dosyanın içindeki adlardır; kendi editörlerinde adlandırılır.
7. **Sahne sekmeleri?** Her sekmenin kendi oturumu, seçimi ve geri alma geçmişi vardır. Kaydedilmemiş sekme ●
   taşır; kapatırken sorulur.
8. **Panel yerleştirme?** Sekmeler sol, sağ ve alt paneller arasında taşınır (sağ tık menüsü ve sürükleme),
   yerleşim hatırlanır, *Reset layout* döndürür. Ayrı pencereye koparma yapılmaz: uygulama tek pencerelidir.
9. **Betik editörü?** C# dosyaları için Script sayfası: dosya listesi, satır numaraları, renklendirme, kaydetme,
   şablondan yeni davranış, dış editörde açma. Derleme ve hata ayıklama Unity'nindir; yeni bir betik dili yoktur.
10. **Diğerleri?** Dikkat dağıtmayan mod, arayüz ölçeği, paletten tile türü silme.

## 2. Aşamalar

Y1 kopyala/kes/yapıştır · Y2 asset adlandırma/silme/geri getirme · Y3 sahne sekmeleri · Y4 panel yerleşimi ·
Y5 betik sayfası · Y6 dikkat dağıtmayan mod, ölçek, palet · Y7 elle deneme · Y8 görüntüler, dokümanlar, README.

## 3. Yapılamayanlar

Windows'ta çalıştırma (bilgisayar yok), Android ölçümü (cihaz yok), iOS boyut tabanını yükseltmek (kullanıcı onayı),
eklenti mağazası, görsel betik, betik hata ayıklayıcısı.

## 4. Durum

Y1–Y6 ve Y8 yapıldı. Y7 (elle deneme) yapılamadı: ekran denetimi için macOS izinleri verilmemiş. Bunun yerine
uygulamanın kendi denemesi genişletildi (37 kontrol) ve görüntüler tek tek incelendi; bulunan kusurlar düzeltildi:
pencerenin altında açılan sağ tık menüsü sıkışıyordu, ekran dışındaki asset'in ad alanı görünmüyordu, sekmeler ve
betik listesi uygulamada düğme kutusu gibi duruyordu, dar paneldeki Console çubuğu kesiliyordu.
