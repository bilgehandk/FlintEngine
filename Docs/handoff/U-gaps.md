# Unity geliştiricisi gözüyle Flint: eksikler ve plan (U fazları)

**Durum:** taslak. 1. karar turu onaylandı ("hepsi evet", 2026-12-02); 2. tur da onaylandı (2026-12-02); karar açık kalmadı, U fazları sırayla uygulanıyor.

**İstek (2026-12-02):** Kodlama C# ile ve Unity gibi olsun; Unity kullanabilen biri rahat etsin. Kodlamada ve UI'da
Unity örnek alınsın, mümkünse daha iyisi yapılsın.

## 1. Kısa teşhis

Flint'in çekirdeği hızlı ve testli, ama **yazma deneyimi bir motor programcısına göre**. Unity bilen biri bugün ilk
oyununda şunlarla karşılaşır:

- Oyunun tamamı tek bir sınıfta: `IFlintApp` (`Initialize`, `FixedStep`, `Render`). Örnekler büyüyor: `ArcadeApp`
  622 satır, `PistiApp` 788 satır.
- Her bileşen deposu elle kaydediliyor ve alanlarda tutuluyor; bileşen struct'larında dolgu (padding) yasak.
- İçerik yükleme elle: yedi ayrı `AssetRequest` ve hepsini tek tek soran bir `IsDone` zinciri.
- Sahne JSON dosyası; nesneye ada göre indeksle ulaşılıyor (`scene.IndexOf("coin")`).
- Sahne Unity'nin Scene görünümünde değil, ayrı bir pencerede (Flint Studio) düzenleniyor.
- UI'da widget kimlikleri elle verilen sayılar (`ui.Button(41, ...)`), hiyerarşi yok.

Bunların hiçbiri hata değil; hepsi hız için seçildi. Eksik olan, üstlerindeki **tanıdık katman**.

## 2. Eksik tablosu

Büyüklük: K (küçük, ~1 faz parçası), O (orta, ~1 faz), B (büyük, birden çok faz). Öncelik: 1 en yüksek.

### 2.1 Kodlama

| # | Unity'de alışılan | Flint'te bugün | Öneri | Unity'den iyi olabileceği yer | Boy | Önc. |
|---|---|---|---|---|---|---|
| K1 | `MonoBehaviour`: `Awake/Start/Update/FixedUpdate/OnDestroy` | Yok; tek `IFlintApp` | `FlintBehaviour`: entity başına C# sınıfı, aynı yaşam döngüsü, önceden havuzlanmış | Deterministik sabit adım, 0 GC, sahne olmadan test | B | 1 |
| K2 | `transform.position`, `GetComponent<T>()` | `positions.Get(entity).Value` | `Position`, `Sprite` gibi hazır üyeler; `Get<T>()` ref döndürür | Kopyalayıp geri yazma hatası yok | O | 1 |
| K3 | `Time.deltaTime`, `Input.GetKeyDown`, `Random.Range` | `deltaTime` ve `InputState` parametre; `FlintRandom` | Aynı adlarla behaviour üyeleri (statik global değil) | Kayıttan tekrar oynatma bozulmaz | K | 1 |
| K4 | `Instantiate(prefab)`, `Destroy(obj, t)`, `Find` | `template.Instantiate()`, `world.DestroyEntity` | `Instantiate`, `Destroy` (gecikmeli de), etiketle bulma | Havuz yerleşik | O | 1 |
| K5 | `OnTriggerEnter2D`, `OnCollisionEnter2D` | `CollisionDetector` + `ContactTracker` elle okunuyor | Aynı adlarla geri çağrılar | Sıra deterministik | O | 1 |
| K6 | Coroutine, `Invoke` | `TweenSequences`, elle sayaçlar | `After(saniye)`, `Every(saniye)`, sıra kurucu (coroutine her çağrıda bellek ayırır) | Duraklatma ve kayıtla uyumlu | O | 2 |
| K7 | Script oluştur menüsü, boş şablon | Yok | *Create → Flint → Behaviour / System* şablonları | Test dosyası da üretilir | K | 2 |
| K8 | Hiyerarşi: parent/child transform | Yok | `Parent2D` bileşeni ve tek job ile dünya konumu | Derinlik sınırlı, hızlı | O | 2 |
| K9 | `Debug.Log`, Gizmos, Inspector'da canlı değer | Log var; canlı entity incelemesi yok | Play'de entity listesi, değer izleme, çarpışma çizimi | Kare kare geri sarma (determinizm sayesinde) | B | 2 |

### 2.2 Sahne ve içerik

| # | Unity'de alışılan | Flint'te bugün | Öneri | Boy | Önc. |
|---|---|---|---|---|---|
| S1 | Scene görünümünde sürükle-bırak | Studio penceresi ve JSON | Unity sahnesinde Flint authoring bileşenleri; build'de binary'ye "bake" (çalışırken GameObject yok) | B | 1 |
| S2 | Inspector'da `public` alanlar | Şemaya kayıtlı bileşenler | Behaviour alanları Inspector'da görünür ve bake edilir | O | 1 |
| S3 | Prefab, iç içe prefab, override | JSON prefab | Unity prefab'ları bake edilir | O | 2 |
| S4 | `ScriptableObject` veri | Yok (G7'de JSON tablo planlı) | ScriptableObject ile yaz, binary'ye bake et | O | 2 |
| S5 | PNG sürükle, kullan | `*.atlas` klasörü + derleme menüsü | Kaydedince otomatik derleme; sprite doğrudan Inspector'dan seçilir | O | 1 |
| S6 | Animator / Animation penceresi | JSON + animasyon editörü | Basit durum geçişli animasyon seti (Animator yasak kalır) | O | 3 |

### 2.3 UI

| # | Unity'de alışılan | Flint'te bugün | Öneri | Boy | Önc. |
|---|---|---|---|---|---|
| U1 | Canvas, hiyerarşi, `RectTransform` (anchor min/max, pivot, stretch) | 9 sabit köşe, düz liste | Unity'de uGUI'nin bir alt kümesiyle tasarla; build'de Flint UI verisine bake et | B | 1 |
| U2 | `Image`, nine-slice | Yalnız düz renk panel; element türleri: panel, yazı, sayı, buton, anahtar, kaydırıcı, çubuk | Image ve nine-slice | O | 1 |
| U3 | Layout Group, Content Size Fitter | Yok | Yatay, dikey, ızgara düzeni | O | 2 |
| U4 | `ScrollRect` | Yok (G4'te planlıydı) | Kaydırılabilir liste, kırpma | O | 2 |
| U5 | `button.onClick.AddListener`, kodda ada göre erişim | Elle verilen sayı kimlikleri, `menu.IndexOf("play")` | Üretilen tipli sınıf: `menu.Play.Clicked` (derleme anında hata) | O | 1 |
| U6 | TextMeshPro: TTF, orantılı yazı, her dil | Yalnız eşit genişlikli bitmap font; Pişti fontunda küçük harf ve Türkçe harf yok | TTF → atlas (build'de), orantılı genişlik, Türkçe | B | 1 |
| U7 | UI geçiş ve animasyonu | Elle tween | Element başına giriş/çıkış geçişi | K | 3 |

### 2.4 Kurulum ve öğrenme

| # | Eksik | Öneri | Boy | Önc. |
|---|---|---|---|---|
| O1 | Kullanmak için depoyu klonlamak gerekiyor | Mevcut projeye Git URL ile paket kurulumu | O | 2 |
| O2 | "Yeni 2D oyun" başlangıcı yok | Hazır şablon sahne ve ilk script | K | 2 |
| O3 | Unity → Flint karşılık sözlüğü yok | Dokümanda iki dilli "Unity'den geliyorsan" sayfası | K | 1 |
| O4 | IDE'de örnekli XML açıklamaları az | Sık kullanılan üyelere `<example>` | K | 3 |

## 3. Hedeflenen kod (öneri, henüz yok)

```csharp
public sealed class Hero : FlintBehaviour
{
    public float speed = 4;              // Inspector'da görünür
    public FlintPrefab spark;
    int score;

    protected override void Update()
    {
        Velocity = Input.Move * speed;
        if (Input.GetButtonDown(InputButton.Primary)) Instantiate(spark, Position);
    }

    protected override void OnTriggerEnter2D(Entity other)
    {
        if (!HasTag(other, "coin")) return;
        score += 10;
        Destroy(other);
    }
}
```

## 4. Kurallarla gerilim

| Kural | Etki |
|---|---|
| Entity başına GameObject yasak | Authoring (S1) GameObject'i **yalnız editörde** kullanır; çalışan oyunda yoktur. Yine de karar senin. |
| Entity başına uGUI yasak | uGUI yalnız tasarım aracı olur (U1); çalışırken Flint çizer. |
| Animator, SpriteRenderer yasak | Aynen kalır; authoring önizlemesi Flint'in kendi çizimidir. |
| Script dili yok | Aynen kalır; her şey C#. |
| Hot path'te 0 GC, `GetComponent` yasak | Behaviour katmanı havuzlu olur; `Get<T>()` bileşen deposundan okur, Unity'nin `GetComponent`'i değildir. |
| Performans > doğruluk > sadelik | Behaviour katmanı isteğe bağlıdır; binlerce nesne için job yolu aynen kalır. Behaviour için ayrı bütçe konur. |

## 5. Önerilen fazlar (karar turundan sonra kesinleşir)

| Faz | İçerik | Bitti sayılması |
|---|---|---|
| U1 | `FlintBehaviour`, yaşam döngüsü, `Time`/`Input`/`Instantiate`/`Destroy`, çarpışma geri çağrıları | Ember Run'ın bir kopyası bu API ile, belirgin biçimde daha kısa |
| U2 | Unity sahnesinde authoring ve bake; Inspector alanları; prefab | Sahne hiç JSON yazmadan kurulur |
| U3 | TTF'den font atlası, Türkçe | Türkçe menü |
| U4 | uGUI alt kümesinden bake, tipli UI sınıfı, Image, nine-slice, layout, scroll (G4'ün UI kısmı buraya girer) | Pişti menüsü uGUI ile tasarlanmış |
| U5 | Kurulum paketi, şablon, "Unity'den geliyorsan" sayfası | Boş projede 30 dakikada oynanabilir prototip |
| U6 | Play sırasında inceleme ve geri sarma | |
| sonra | G4'ün kalanı (kayıt, titreşim, servisler) ve G5–G8 yeni API ile | |

G4 için yazılan kırmızı testler `git stash` içinde duruyor ("G4 taslak testleri").

## 6. Karar turu 1 (onaylandı: hepsi evet)

| # | Soru | Önerim |
|---|---|---|
| 1 | Başarı ölçütü: Unity bilen biri, motorun içini okumadan 30 dakikada hareket eden karakter, çarpışma ve skor yapabilsin mi? | Evet |
| 2 | İki katman: az sayıda nesne için `FlintBehaviour`, kalabalıklar için bugünkü job yolu? | Evet |
| 3 | Adlar Unity ile aynı olsun (`Update`, `Instantiate`, `Input.GetButtonDown`), ama statik global yerine behaviour üyesi? | Evet |
| 4 | Sahne Unity'nin Scene görünümünde kurulsun ve build'de bake edilsin; GameObject yalnız editörde? | Evet |
| 5 | UI, uGUI'nin belgelenmiş bir alt kümesiyle tasarlanıp bake edilsin? | Evet |
| 6 | Studio'nun sahne ve UI düzenleyicisine yatırım dursun; atlas, performans, animasyon, efekt, tilemap kalsın? | Evet |
| 7 | Bugünkü API aynen kalsın, yeni katman üstüne eklensin? | Evet |
| 8 | G4–G8 beklesin, önce U fazları? | Evet |
| 9 | Yazı için TTF'den derlenen font (Türkçe dahil) U fazlarına girsin? | Evet |
| 10 | Behaviour bütçesi: 10.000 behaviour'ın `Update`'i masaüstünde 2 ms altında ve 0 GC? | Evet |

## 7. Karar turu 2 (onaylandı: hepsi evet)

Kontrol edilenler: `com.unity.ugui` 2.0.0 editörle birlikte geliyor (internetten indirme gerekmez) ama projede henüz
ekli değil.

| # | Soru | Önerim |
|---|---|---|
| 11 | Behaviour Unity'de nasıl eklenir? Tek bir `FlintEntity` bileşeni, içinde behaviour listesi (`SerializeReference`); script üstüne sürüklenebilir, alanları Inspector'da görünür | Evet. Behaviour düz C# sınıfı kalır, GameObject'e bağlı olmaz |
| 12 | Bir entity'de birden çok behaviour olabilsin | Evet, Unity'deki gibi |
| 13 | `Update` sabit 60 Hz adımda çalışsın (ayrı `FixedUpdate` yok), kare başına çizim için `OnRender` | Evet. Tek güncelleme, deterministik |
| 14 | Çalışma sırası yaratılış sırası; gerekirse sınıfa sıra numarası | Evet |
| 15 | Çarpışma: `OnTriggerEnter2D/Stay2D/Exit2D(Entity other)` ve tile duvarı için `OnWallHit`; fizik tepkisi olmadığı için `OnCollision` adı kullanılmasın | Evet |
| 16 | Coroutine yerine `Timer.After(saniye, kimlik)` / `Every` ve `OnTimer(kimlik)`; bellek ayırmaz | Evet |
| 17 | uGUI ilk sürümü: Canvas ve Canvas Scaler, RectTransform, Image (düz ve sliced), TMP yazı, Button, Toggle, Slider, ScrollRect, yatay/dikey/ızgara layout; desteklenmeyen bileşen bake'te hata verir | Evet |
| 18 | `com.unity.ugui` 2.0.0 projeye eklensin (yalnız tasarım ve bake için) | Evet |
| 19 | Mevcut JSON sahneler ve iki örnek oyun olduğu gibi çalışsın; dönüştürücü yazılmasın | Evet |
| 20 | Kurulum Git URL ile; paket kayıt sunucusu yok; 0.x boyunca kırıcı değişiklik değişiklik günlüğüyle serbest | Evet |
| 21 | TTF için depoya açık lisanslı (OFL) bir font eklensin | Evet; hangi font olduğu ve nereden indirileceği U3'te ayrıca sorulur |

Fazlar sorulmadan sırayla yürütülür; indirme gibi kullanıcının kararı olan yerlerde durulur.
