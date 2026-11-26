# Katkı kuralları

1. Önce test yaz, beklenen nedenle başarısız olduğunu gör, sonra implementasyonu yaz.
2. `tools/test.sh all`, `tools/check_rules.py` ve `tools/docs.py check` yeşil olmadan commit atma.
3. Her public tip ve üyede XML doc olmalı (İngilizce). Doküman sayfaları `Docs/src/` altında (Türkçe).
4. Hot path'te 0 GC ayırma; yeni sistem için sıfır-alloc ve performans testi zorunlu.
5. `[Ignore]` ekleme, testi zayıflatma, baseline'ı sessizce yükseltme.
6. Commit'ler küçük ve anlamlı olsun.

Ayrıntı: [Test kuralları](https://bilgehandk.github.io/FlintEngine/testing.html) · [Yeni sistem ekleme](https://bilgehandk.github.io/FlintEngine/new-system.html)
