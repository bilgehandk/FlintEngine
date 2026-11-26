(function () {
  "use strict";
  var root = document.documentElement;
  var turkish = root.lang === "tr";
  var words_ = turkish
    ? { none: "Sonuç yok.", copy: "Kopyala", copied: "Kopyalandı" }
    : { none: "No results.", copy: "Copy", copied: "Copied" };

  // Switching language keeps the section: both languages share their heading ids.
  var language = document.querySelector(".lang");
  language.addEventListener("click", function (e) {
    var link = e.target.closest("a");
    if (link) link.hash = location.hash;
  });
  document.addEventListener("click", function (e) { if (!e.target.closest(".lang")) language.open = false; });
  document.addEventListener("keydown", function (e) { if (e.key === "Escape") language.open = false; });

  document.getElementById("theme").addEventListener("click", function () {
    var dark = root.dataset.theme ? root.dataset.theme === "dark" : matchMedia("(prefers-color-scheme: dark)").matches;
    root.dataset.theme = dark ? "light" : "dark";
    try { localStorage.setItem("flint-theme", root.dataset.theme); } catch (e) { /* storage is optional */ }
  });

  var menu = document.getElementById("menu"), sidebar = document.getElementById("sidebar");
  menu.addEventListener("click", function () {
    menu.setAttribute("aria-expanded", String(sidebar.classList.toggle("open")));
  });

  var input = document.getElementById("search"), results = document.getElementById("results");
  function fold(s) { return s.toLocaleLowerCase(root.lang).replace(/ı/g, "i"); }
  function search(query) {
    var words = fold(query).split(/\s+/).filter(Boolean);
    results.textContent = "";
    results.hidden = !words.length;
    if (!words.length) return;
    var hits = [];
    (window.FLINT_INDEX || []).forEach(function (page) {
      var text = fold(page.text), title = fold(page.title);
      if (!words.every(function (w) { return text.indexOf(w) >= 0 || title.indexOf(w) >= 0; })) return;
      var heading = page.headings.filter(function (h) { return words.some(function (w) { return fold(h[1]).indexOf(w) >= 0; }); })[0];
      var at = Math.max(0, text.indexOf(words[0]) - 50);
      var score = (words.some(function (w) { return title.indexOf(w) >= 0; }) ? 100 : 0) + (heading ? 50 : 0) + text.split(words[0]).length;
      hits.push({
        score: score,
        url: page.url + (heading ? "#" + heading[0] : ""),
        title: page.title + (heading ? " › " + heading[1] : ""),
        excerpt: "…" + page.text.slice(at, at + 140) + "…"
      });
    });
    hits.sort(function (a, b) { return b.score - a.score; }).slice(0, 8).forEach(function (hit) {
      var link = document.createElement("a"), small = document.createElement("small");
      link.href = hit.url;
      link.textContent = hit.title;
      small.textContent = hit.excerpt;
      link.appendChild(small);
      results.appendChild(link);
    });
    if (!hits.length) {
      var empty = document.createElement("p");
      empty.textContent = words_.none;
      results.appendChild(empty);
    }
  }
  input.addEventListener("input", function () { search(input.value); });
  input.addEventListener("keydown", function (e) {
    if (e.key === "Enter" && results.querySelector("a")) results.querySelector("a").click();
  });
  document.addEventListener("keydown", function (e) {
    if (e.key === "/" && document.activeElement !== input) { e.preventDefault(); input.focus(); }
    if (e.key === "Escape") { results.hidden = true; input.blur(); }
  });
  document.addEventListener("click", function (e) {
    if (!e.target.closest(".search")) results.hidden = true;
    if (e.target.closest("#results a")) results.hidden = true;
  });

  var keywords = /^(using|namespace|public|private|internal|static|readonly|struct|class|interface|enum|new|var|void|int|float|double|bool|byte|long|ulong|uint|for|if|else|return|try|finally|ref|in|out|unsafe|const|default|null|true|false|this|foreach)$/;
  document.querySelectorAll("pre code").forEach(function (block) {
    var source = block.textContent;
    if (block.classList.contains("cs")) {
      block.textContent = "";
      source.split(/(\/\/[^\n]*|"[^"\n]*"|\b[a-z]+\b)/).forEach(function (part) {
        var kind = part.indexOf("//") === 0 ? "cm" : part[0] === '"' ? "st" : keywords.test(part) ? "kw" : null;
        if (!kind) { block.appendChild(document.createTextNode(part)); return; }
        var span = document.createElement("span");
        span.className = kind;
        span.textContent = part;
        block.appendChild(span);
      });
    }
    var button = document.createElement("button");
    button.className = "copy";
    button.textContent = words_.copy;
    button.addEventListener("click", function () {
      navigator.clipboard.writeText(source).then(function () {
        button.textContent = words_.copied;
        setTimeout(function () { button.textContent = words_.copy; }, 1500);
      });
    });
    block.parentNode.appendChild(button);
  });
})();
