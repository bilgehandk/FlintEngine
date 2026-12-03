# Contributing

**English** · [Türkçe](#katkı-kuralları)

1. Write the test first, see it fail for the expected reason, then write the implementation.
2. Do not commit unless `tools/test.sh all`, `tools/check_rules.py`, `tools/docs.py check`, `node tools/test_demos.js`, `python3 tools/test_perf_gate.py`, `python3 tools/test_measure.py`, `python3 tools/test_perf_report.py` and `python3 tools/test_serve_web.py` are green.
3. Every public type and member has XML documentation in English.
4. Documentation pages exist in both languages (`Docs/src/en`, `Docs/src/tr`) with the same headings, diagrams and examples.
5. No garbage allocation in hot paths; a new system needs a zero-allocation test and a performance test.
6. Never add `[Ignore]`, weaken a test or raise a performance baseline silently.
7. Keep commits small and meaningful.

Details: [Testing rules](https://bilgehandk.github.io/FlintEngine/testing.html) · [Adding a system](https://bilgehandk.github.io/FlintEngine/new-system.html)

---

# Katkı kuralları

[English](#contributing) · **Türkçe**

1. Önce test yaz, beklenen nedenle başarısız olduğunu gör, sonra implementasyonu yaz.
2. `tools/test.sh all`, `tools/check_rules.py`, `tools/docs.py check`, `node tools/test_demos.js`, `python3 tools/test_perf_gate.py`, `python3 tools/test_measure.py`, `python3 tools/test_perf_report.py` ve `python3 tools/test_serve_web.py` yeşil olmadan commit atma.
3. Her public tip ve üyede İngilizce XML doc olmalı.
4. Doküman sayfaları iki dilde bulunur (`Docs/src/en`, `Docs/src/tr`); başlıklar, şemalar ve örnekler aynıdır.
5. Hot path'te 0 GC ayırma; yeni sistem için sıfır-alloc ve performans testi zorunlu.
6. `[Ignore]` ekleme, testi zayıflatma, baseline'ı sessizce yükseltme.
7. Commit'ler küçük ve anlamlı olsun.

Ayrıntı: [Test kuralları](https://bilgehandk.github.io/FlintEngine/tr/testing.html) · [Yeni sistem ekleme](https://bilgehandk.github.io/FlintEngine/tr/new-system.html)
