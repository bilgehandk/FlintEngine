# Flint: Medium ve diğer kanallar için sıralı plan

Dayanak: 5 Ara 2026 tanıtım planı ve `brag-output/` (YouTube videosu, afiş, açıklama metni). Tek mesaj: "1.000.000 hareketli sprite, 5,82 ms, kare başı 0 B. Unity içinde." Yanına her zaman "Apple M2 Pro" ve "telefon ölçümü yok / var" yazılır.

## 0. Kapı: hiçbir şey yayınlanmadan önce (1–2 hafta)

Bunlar bitmeden video ve yazılar yayınlanmaz, çünkü ilk gelen kişi 5 dakikada denemek isteyecek.

- [ ] v0.1.0 etiketi ve sürüm notu
- [ ] Kurulumu tek adıma indir (5 git URL'si yerine tek paket veya tek komut)
- [ ] Ember Run web sürümü GitHub Pages'te (README'de bağlantı)
- [ ] `com.studio.*` paket adını sana ait adla değiştir
- [ ] Issue şablonları, 10 "good first issue", GitHub Discussions
- [ ] Adı her yerde "Flint Engine" yap
- [ ] README'nin en üstünde bu videonun GIF'i veya bağlantısı

Telefon ölçümü: iPhone'da Lucky Hands ile 60 kare çalışıp 15 çizildiği ölçüldü (Perf/evidence). Android ve Windows senin; yayından önce yapılırsa başlıktaki "phones not measured" ifadesi gerçek sayıyla değişir. Yapılamazsa ifade kalır.

## 1. Yayın sırası (her adım ayrı gün)

| Gün | Kanal | İçerik | Başarı ölçütü |
|---|---|---|---|
| G | YouTube | `brag.mp4`, başlık ve açıklama `share-copy.txt`'te; küçük resim `brag.jpg`; açıklamaya repo ve belgeler | Video yüklendi, bağlantılar çalışıyor |
| G | X, Bluesky | Videonun 22 sn'lik hali + kısa metin | Kısa not, abartı yok |
| G+1 | Medium makale 1 | "Why SpriteRenderer is slow and how I got 1,000,000 sprites to one frame of 5.8 ms" | Okunma, repo tıklaması |
| G+2 | r/Unity3D, r/gamedev | Video + dürüst sınırlar ("hand-written baselines, M2 Pro, phones pending") | 20 anlamlı yorum |
| G+3 | Unity Discussions | Teknik tanıtım, sürümle güncellenir | Soru ve geri bildirim |
| G+5 | Show HN | Denenebilir repo ve web demo; metni ve cevapları sen yazarsın | Bir kez |
| G+7 | Türkçe | LinkedIn ve Türk Unity toplulukları: Türkçe video açıklaması ve doküman | İlk test kullanıcıları |

Kurallar: Show HN arkadaşlardan oy istemeyi yasaklar; Hacker News yapay zekayla yazılmış yorumları kabul etmez, oradaki metni ve cevapları kendin yaz. Proje yapay zekayla geliştirildiyse sorulunca açıkça söyle ve test ile ölçüm kanıtını göster.

## 2. Medium serisi (ayda 1, canonical link repoda)

Her yazı: gerçek ölçüm, çalışan kod parçası, "nerede kırılıyor" bölümü, repoya bağlantı. Etiketler: Unity, GameDev, CSharp, Performance, GameDevelopment.

1. **Aralık/Şubat, lansman:** "SpriteRenderer neden yavaş, 1.000.000 sprite'ı nasıl 5,8 ms'ye indirdim." İçerik: 24 baytlık sprite kaydı, tek draw call, çekirdeklerin GPU belleğine doğrudan yazması, Godot ve Unity karşılaştırması ve adil okuma notları. Kanıt: `Perf/evidence`.
2. **Mart:** "Sıfır GC'li ECS: Unity içinde veri odaklı 2D." Burst işleri, ComponentView, kare başı 0 B kanıtı.
3. **Nisan:** "Canvas'sız oyun arayüzü: Lucky Hands'i SpriteRenderer ile yapmak." Katman ve animasyon sorunları, nasıl çözüldü, tek batch çizim testi, çizimi değişince yenileme (resting) ile telefonda 15/60 kare.
4. **Mayıs:** "Flint Studio: Unity'nin içinde ve dışında çalışan bir editör." Scene/Game görünümü, Finder'dan ses ekleme, kendi testini çalıştıran uygulama.
5. **Haziran:** "Bir hata hikayesi": slime'lar ekran dışına çıkıyordu, para toplanmıyordu: tanı, kırmızı test, düzeltme. (Kısa ve dürüst yazılar güven kazandırır.)
6. **Temmuz:** İlk dış kullanıcının oyunu (varsa), röportaj tarzı.

Türkçe sürüm: her yazının özeti LinkedIn'de, tamamı Medium Türkçe veya dev.to'da; doküman zaten iki dilli.

## 3. Sürekli işler

- 4–6 haftada bir sürüm ve sürüm yazısı (Bevy ritmi)
- Haftada 2 kısa GIF: Studio, ölçüm, bir hata hikayesi
- Ayda 1 dev.to: ECS, Burst, performans testleri
- Üçüncü aydan sonra itch.io jam: Flint şablonu, sonra kendi mini jam'in
- Flint ile küçük bir kart veya puzzle oyunu mağazaya çıkar; "nasıl yaptım" yazısı en etkili tanıtım

## 4. Ölçütler ve karar noktası

| Dönem | Hedef |
|---|---|
| Lansman haftası | 300 yıldız, 20 anlamlı geri bildirim |
| 3 ay | 3 dış katkıcı |
| 6 ay | 10 yabancı geliştirici oyun yapıyor |

Altı ay sonunda dış kullanıcı yoksa daha çok tanıtım yapma; 5 geliştiriciyle konuş ve konumlandırmayı değiştir. Hedef sayılar öneridir, sektör ortalaması değildir.

## 5. Bu belgede senin kararın olan yerler

- Yayın tarihi (kapı maddeleri bitince)
- Telefon ölçümü (Android, Windows) yapılıp yapılmayacağı
- Hesap açma ve gönderme: Medium, Reddit, Hacker News, X hesaplarında yayını ben yapmam; metinleri hazırlarım, sen gönderirsin
