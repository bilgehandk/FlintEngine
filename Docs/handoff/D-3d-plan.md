# D — Flint'e 3D desteği: plan (2026-12-04)

**Durum: 7 karar 2026-12-04’te onaylandı (karar 204–208). D0 ölçüldü: DEVAM (bölüm 9). D1 bitti: `Flint.Core3D`. D2 bitti: `Flint.Host3D`** (Web build doğrulaması D4 örneğiyle yapıldı). **D3 bitti: `.glb` okuyucu, mesh ve malzeme dosyaları, sahne alanları. D4 bitti: ışınla seçme ve Jewels 3D** (PlayMode otomatik hamle testi; Web, iOS Simülatörü ve macOS build’i denendi; fiziksel telefonda denenmedi). **D5 bitti: Studio’da 3D görünüm, gizmo, Inspector, model yerleştirme. D6 bitti: zaman çizelgesinde 3D izler (`position.z`, `scale.z`, kayıt kipi) ve 3D prefab. D7 bitti: macOS ve Web player ölçümleri yayımlandı (bölüm 10); telefon ve Windows ölçülmedi.**

## 1. Amaç ve sınır

Amaç: kart, tahta ve match-3 oyunlarını gerçek 3D nesnelerle yapabilmek. Genel amaçlı bir 3D motor değil.

| İlk sürümde var | İlk sürümde yok |
|---|---|
| Statik mesh, instanced çizim | İskelet animasyonu, blend shape |
| Perspektif ve ortografik kamera | Unity Physics, rigidbody, ragdoll |
| Tek yönlü ışık + ortam ışığı, vertex rengi, tek doku | PBR, gerçek zamanlı gölge, lightmap, post process |
| Leke gölge (zemine çizilen sprite benzeri dörtgen) | Arazi, navmesh |
| Işınla seçme (ışın–kutu, ışın–düzlem) | Mesh collider |
| 2D arayüz ve sprite'lar 3D'nin üstünde | FPS türü (G planında da yok) |
| Konum, dönme, ölçek için zaman çizgisi | Eğri editörü, klip harmanlama |

Ucuz alternatif: Blender'da önceden render edilmiş sprite'larla 2.5D. Motor değişmez, ama kamera ve ışık oynatılamaz.

## 2. Koddaki bugünkü durum

| Parça | Bugün | 3D için |
|---|---|---|
| `Position2D`, `Sprite2D`, `Tilt2D` | `float2` | Değişmez; 3D ayrı bileşenlerle gelir |
| `Camera2D` | Dönmeyen ortografik | Yanına `Camera3D` |
| `SpriteRenderQueue` + `SpriteMeshRenderer` | CPU'da köşe üretir, dinamik mesh | Mesh için ayrı kuyruk ve çizici |
| `Flint/Sprite` shader | `ZWrite Off`, `ZTest Always`, `Transparent` kuyruğu | Değişmez; derinliğe bakmadığı için opak 3D'nin üstüne çizilir (D2'de testle doğrulanacak) |
| `MatchBoard` | Yalnız grid mantığı, çizim bilmez | 3D match-3'te olduğu gibi kullanılır |
| `RadixSort` | Genel anahtar sıralama | Mesh sıralamasında kullanılır |
| `ScenePreview` (Studio) | `CommandBuffer` ile `RenderTexture` | Aynı yola mesh çizimi ve derinlik tamponu eklenir |
| `FLNT` içerik | Tür 1–14 | 15 = mesh, 16 = malzeme |
| Render pipeline | Built-in | Built-in kalır |

## 3. Unity kısıtları

| Bulgu | Sonuç | Kaynak |
|---|---|---|
| `BatchRendererGroup` Built-in pipeline'da çalışmaz; SRP ve SRP Batcher ister | BRG kullanılmaz (URP'ye geçmek ayrı karar) | [SRP Batcher](https://docs.unity3d.com/Manual/SRPBatcher.html), [BRG](https://docs.unity3d.com/Manual/batch-renderer-group-how.html) |
| `RenderMeshIndirect` compute shader isteyen platformlarda çalışır; WebGL 2'de compute yok | İlk yol `RenderMeshInstanced` | [RenderMeshIndirect](https://docs.unity3d.com/6000.2/Documentation/ScriptReference/Graphics.RenderMeshIndirect.html), [WebGL2 / WebGPU](https://docs.unity3d.com/6000.7/Documentation/Manual/web-graphics-apis-intro.html) |
| `RenderMeshInstanced` çağrı başına en çok 1023 örnek; örnek verisine göre 511'e düşebilir | Çizici parti sınırını ölçüp böler | [RenderMeshInstanced](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/graphics/rendermeshinstanced) |

Bu satırlar arama özetlerine dayanır; D0 hepsini bu projede ölçerek doğrular. Örnek başına rengin ayırma yapmadan nasıl verileceği de D0'da belli olur.

## 4. Mimari

```
Flint.Core3D  (Burst, Unity.Mathematics; UnityEngine yok)  → Flint.Core
Flint.Host3D  (çizici, shader)                             → Flint.Host, Flint.Core3D
```

İki ayrı assembly: 2D oyunlar 3D kodunu derlemeye almaz, mevcut determinizm özetleri ve baseline'lar etkilenmez.

- **Bileşenler:** `Position3D`, `Rotation3D` (quaternion), `Scale3D`, `Mesh3D` (mesh, malzeme, renk). Ara değerleme için önceki dönüşüm saklanır.
- **Kare akışı:** dönüşüm job'ı → frustum culling → (malzeme, mesh) anahtarıyla radix sıralama → partilere bölme → instanced çizim. Hepsi 0 B GC.
- **Kamera ve seçme:** `Camera3D` görünüm/projeksiyon matrisi ve ekrandan ışın üretir; seçme ışın–AABB ve ışın–düzlem.
- **Saydamlık:** ilk sürümde mesh'ler opak. Solma, boyut küçültme veya sprite efektiyle yapılır.
- **İçerik:** kendi C# `.glb` okuyucumuz (glTF 2.0 alt kümesi: üçgen, konum, normal, UV0, vertex rengi, tek doku). Paket eklenmez; Unity editörü olmayan Studio uygulamasında da çalışır. Desteklenmeyen özellik açık hatayla reddedilir. Modeller Blender'da kendimiz üretilir.

## 5. Aşamalar

Her aşama test önce yazılarak ilerler; yeni sistemde sıfır-alloc ve performans testi vardır. Bir aşamanın çıkış koşulu sağlanmadan sonrakine geçilmez.

| Aşama | İş | Çıkış koşulu | Büyüklük |
|---|---|---|---|
| **D0** | Deneme: Built-in'de instanced çizim; macOS ve Web'de ölçüm | Bütçe tutuyor mu: devam / dur kararı. Deneme kodu motora girmez | Küçük |
| **D1** | `Flint.Core3D`: bileşenler, `Camera3D`, dönüşüm, culling, sıralama | EditMode testleri, 0 B GC, performans testleri | Orta |
| **D2** | `Flint.Host3D`: çizici, `Flint/Mesh` shader, ışık, leke gölge | Piksel testleri: derinlik doğru, arayüz üstte, Web build'de görünüyor | Orta |
| **D3** | `.glb` okuyucu, `FLNT` mesh ve malzeme, sahne JSON alanları | Bozuk ve desteklenmeyen dosya testleri; gidiş-dönüş testleri | Orta |
| **D4** | Işınla seçme, **Jewels 3D** örnek oyunu | PlayMode'da oynanıyor, otomatik hamle testi, cihaz build'i | Orta |
| **D5** | Studio: 3D sahne görünümü, orbit kamera, 3D gizmo, Inspector, mesh asset'leri | Studio çizim testleri; macOS uygulaması öz sınaması 3D proje kurup derliyor | Büyük |
| **D6** | Zaman çizgisinde 3D izler, 3D prefab | Kayıt kipi ve oynatma testleri | Küçük–orta |
| **D7** | Cihaz ölçümleri, iki dilli doküman, `check_rules.py` kuralları | Ölçümler yayımlanır; ölçülmeyen platform "ölçülmedi" yazar | Orta |

En büyük kalem D5'tir. D4 sonunda Studio desteği olmadan, koddan oynanabilir bir 3D match-3 vardır.

## 6. Bütçeler (öneri, ölçülmedi)

| Senaryo | Hedef |
|---|---|
| 5.000 mesh örneği (≤ 500 üçgen), CPU tarafı, masaüstü | < 2 ms |
| 1.000 mesh örneği, CPU tarafı, orta seviye Android | < 4 ms |
| 8 mesh × 1 malzeme, 5.000 örnek | ≤ 24 çizim çağrısı |
| Hot path GC | 0 B |
| Mevcut 2D bütçeleri | Değişmez |

D0 bunları tutturamazsa sayılar sessizce gevşetilmez; yeni sayı gerekçesiyle onaya sunulur.

## 7. Riskler

- Motorun bakım yüzeyi büyür: iki çizim yolu, Studio'da iki sahne kipi, daha uzun test süresi.
- 2D'de bile Android ve iPhone ölçümleri henüz yok; 3D bütçesi cihazda doğrulanmadan "tutuyor" denemez.
- Mac IL2CPP modülü kurulu değil.
- WebGL 2'de instancing davranışı D0'a kadar varsayımdır.
- Kapsama eşikleri yeni assembly'ler için de gerekir: öneri Core3D %98, Host3D %95.

## 8. Kararlar (onaylandı)

| # | Karar | Önerim |
|---|---|---|
| 1 | Kapsam: yalnız kart / tahta / bulmaca için 3D (bölüm 1) | Evet |
| 2 | Built-in pipeline ve `RenderMeshInstanced`; URP yok | Evet |
| 3 | Ayrı `Flint.Core3D` ve `Flint.Host3D` | Evet |
| 4 | Paketsiz, kendi `.glb` alt küme okuyucumuz | Evet |
| 5 | Bölüm 6'daki bütçeler ve bölüm 7'deki kapsama eşikleri | Evet |
| 6 | Kural değişikliği: "3D yalnız `Flint.*3D` assembly'lerinde, instanced mesh çizimi olarak. Unity Physics, entity başına GameObject veya MeshRenderer, Animator ve DOTS Entities yasak kalır." | Evet |
| 7 | Önce yalnız D0; sonucu gördükten sonra devam kararı | Evet |

6. karar onaylandığında karar 198 güncellenir ve README, `genres.html`, `decisions.html` iki dilde düzeltilir.

## 9. D0 sonucu: devam

Deneme: `tools/spikes/3d-d0/run.sh macos|web [--development]`. Motorun dışında, `Artifacts/` altında kendi projesini kurar. Apple M2 Pro, **pille**, Unity 6000.3.7f1, 2026-12-04. 8 küre mesh (364–480 üçgen), tek malzeme, hepsi kamerada, her karede dönüşüm + culling + sıralama + çizim çağrısı.

| Ölçüm | macOS (Mono, Metal, Burst) | Web (IL2CPP, WebGL 2, headless Chrome) | Bütçe |
|---|---|---|---|
| 1.000 örnek, CPU medyan / p95 | 0,025 / 0,032 ms | 0,085 / 0,100 ms | — |
| 5.000 örnek + renk, CPU medyan / p95 | 0,151 / 0,165 ms | 0,465 / 0,495 ms | < 2 ms (masaüstü) |
| Çizim çağrısı, 5.000 örnek | 24 | 24 | ≤ 24 |
| Kare süresi, 5.000 örnek | 0,40 ms | 1–2 ms (tarayıcı saati kaba) | — |
| 5.000 hücrelik grid pikselleri | 0 yanlış | 0 yanlış | hepsi doğru |
| Derinlik; Flint sprite'ı üstte | geçti | geçti | geçti |
| Ölçülen karelerde GC | 0 B (development build, sayaç 64 KB deneme ayırmasını gördü) | ölçülmedi | 0 B |

Öğrenilenler:

- Örnek başına renk, önceden doldurulmuş `MaterialPropertyBlock` ve sabit boyutlu `Vector4[]` ile ayırmasız verilir.
- Shader'da `assumeuniformscaling forcemaxcount:256` gerekir. Bu olmadan WebGL 2 aynı sahneyi 80 çağrıda çiziyordu. 256 matris, her WebGL 2 cihazında garanti olan 16 KB bloğu doldurur.
- Bir `RenderMeshInstanced` çağrısına 1023 örnek verilebilir; Unity gerektiğinde böler, renkler kaymaz.
- Eşit olmayan ölçek `assumeuniformscaling` ile ışıklandırmayı bozar: ışıklı shader normali buna göre hesaplamalı (D2'de test).
- Web'de Burst yok; sayılar IL2CPP içindir.
- `Flint/Sprite` değişmeden opak mesh'lerin üstüne çiziliyor.

Doğrulanmayanlar: Android, iPhone, Windows, Mac IL2CPP, priz gücü. GPU süreleri güvenilir değil (bazı karelerde 0 döndü). İlk senaryonun bir karesinde 144 B ayırma görüldü; 5.000'lik senaryolarda yok.

**Karar:** bütçenin altında kalındı, D1'e geçilir. Android < 4 ms hedefi cihazda ölçülene kadar açık kalır.

## 10. D7 sonucu

`tools/bench3d.sh macos|web [--development]`, 2026-12-05, Apple M2 Pro, priz gücü. 8 mesh (en çok 80 üçgen), varsayılan malzeme, tek koşu, 600 kare. Tablolar `Docs/src/{en,tr}/performance.html#three-d` altında, kanıt `Perf/evidence/2026-12-05-*3d*` altında (008b6bd klasörleri aracın altı mesh’li eski sürümüdür).

| Bütçe | Sonuç |
|---|---|
| 5.000 örnek, masaüstü CPU < 2 ms | Karşılandı: macOS 0,29 ms, Web 0,68 ms (medyan) |
| 1.000 örnek, orta seviye Android < 4 ms | **Ölçülmedi** |
| ≤ 24 çizim çağrısı | Web 24. macOS development 26 − boş kare 2 = 24. macOS release medyanı 25, boş kare 0: fazladan çağrının kaynağı belirlenmedi, sayaç gürültülü |
| 0 B GC | macOS development’ta 0 ayıran kare; release ve Web’de ölçülemedi |

Ölçülmeyen: Android, iPhone, Windows, Mac IL2CPP, GPU süresi. Eşik değiştirilmedi.
