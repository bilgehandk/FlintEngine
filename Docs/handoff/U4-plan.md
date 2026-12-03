# U4 — uGUI ile tasarla, Flint ile çiz

Kullanıcı kararları devretti (2026-12-03); kapsam `U-gaps.md` Q5/Q17/Q18 ve `Q-gaps.md` Q4–Q13.

## Modüller

| Modül | Yer | Arayüz | Gizlediği |
|---|---|---|---|
| `UiRect` | Core | uGUI'nin beş alanı (anchorMin, anchorMax, pivot, position, sizeDelta) + üst dikdörtgen → dikdörtgen | RectTransform matematiği |
| `UiScaler` | Core | mod, referans çözünürlük, match + ekran boyutu → bir tasarım pikselinin dünya boyu | CanvasScaler formülleri |
| `UiScreen` | Core | `Load(bytes)`, `Draw(ui)`, düğüme tipli erişim | ağaç yerleşimi, layout grupları, scroll, kırpma |
| `UiBaker` | Tools | Canvas GameObject → bytes + tipli C# sınıfı | uGUI bileşen okuma, desteklenmeyeni nesne adıyla reddetme |

## Dilimler (her biri: kırmızı test → kod → 0 GC → performans → iki dilli doküman)

1. `UiRect` ve `UiScaler`; oracle: aynı hiyerarşi gerçek `RectTransform` ile kurulup köşeler karşılaştırılır.
2. `Ui.Image` (basit ve sliced, `NineSlice` üstünde) ve `Ui` içinde scroll (stash'teki `ScrollListTests`).
3. `UiScreen` ikili formatı, yerleşim ve çizim; yatay/dikey/ızgara layout (uGUI ile oracle).
4. `UiBaker`: Canvas, CanvasScaler, Image, Text/TMP, Button, Toggle, Slider, ScrollRect, layout grupları.
5. Tipli sınıf üretimi (`menu.Play.Clicked`).
6. Pişti menüsü uGUI ile tasarlanır, ekran görüntüsü dokümana girer.

## Desteklenmeyen (bake hata verir)

Mask/RectMask2D (ScrollRect dışında), ContentSizeFitter, AspectRatioFitter, Outline/Shadow, dönüş ve ölçekli
RectTransform, Filled/Tiled Image, rich text, InputField, Dropdown.

## Bütçe

200 elemanlı bir ekranın yerleşimi ve çizimi editörde 1 ms altında, 0 GC, ek draw call yok.
