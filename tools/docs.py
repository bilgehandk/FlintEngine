#!/usr/bin/env python3
"""Builds the documentation site (standard library only).

  tools/docs.py build   write Docs/site
  tools/docs.py check   build, then fail on broken links, unknown snippets or undocumented public API
"""
import html
import json
import pathlib
import re
import shutil
import sys
from html.parser import HTMLParser

ROOT = pathlib.Path(__file__).resolve().parent.parent
SRC = ROOT / "Docs" / "src"
OUT = ROOT / "Docs" / "site"
REPO = "https://github.com/bilgehandk/FlintEngine"
PACKAGES = ["com.studio.flint.core", "com.studio.flint.host", "com.studio.flint.tools"]

NAV = [
    ("Başlangıç", [("index", "Genel bakış"), ("getting-started", "Kurulum ve ilk adımlar")]),
    ("Motor", [("architecture", "Mimari"), ("ecs", "ECS: entity ve component"),
               ("simulation", "Zaman, rastgelelik, determinizm"), ("rendering", "Render hazırlığı"), ("new-system", "Yeni sistem ekleme")]),
    ("Kalite", [("testing", "Test kuralları"), ("performance", "Performans"), ("build-ci", "Build ve CI")]),
    ("Proje", [("decisions", "Tasarım kararları"), ("roadmap", "Yol haritası"), ("api", "API referansı")]),
]

errors = []


def snippets():
    found = {}
    for path in (ROOT / "Packages").rglob("DocsExample*.cs"):
        for name, body in re.findall(r"// snippet:([\w-]+)\n(.*?)\n[ \t]*// endsnippet", path.read_text(), re.S):
            lines = body.split("\n")
            indent = min(len(l) - len(l.lstrip()) for l in lines if l.strip())
            found[name] = "\n".join(l[indent:] for l in lines)
    return found


def doc_text(lines):
    xml = " ".join(l.strip()[3:].strip() for l in lines)
    if "<inheritdoc" in xml:
        return "<em>Üst tanımdan devralınır.</em>"
    match = re.search(r"<summary>(.*?)</summary>", xml, re.S)
    text = match.group(1) if match else ""
    text = re.sub(r'<(?:see|paramref|typeparamref)\s+(?:cref|name)="([^"]+)"\s*/>', lambda m: "\x01" + m.group(1) + "\x02", text)
    text = re.sub(r"</?c>", "`", text)
    text = html.escape(text.strip(), quote=False)
    text = text.replace("\x01", "<code>").replace("\x02", "</code>")
    return re.sub(r"`([^`]*)`", r"<code>\1</code>", text)


def api_of(path):
    """Yields (type, signature, summary) for public declarations, tracking the enclosing public type."""
    pending, attributes_open, stack, depth = [], 0, [], 0
    interface_depth = None
    hidden = None
    for number, raw in enumerate(path.read_text().split("\n"), 1):
        line = raw.strip()
        if line.startswith("///"):
            pending.append(line)
            continue
        if line.startswith("["):
            if not re.match(r"\[.*\]\s*(public|protected)", line):
                continue
            line = re.sub(r"^(\[[^\]]*\]\s*)+", "", line)
        # Members of non-public types are not part of the API.
        if hidden is None and re.match(r"(internal|private)\b.*\b(class|struct|interface|enum)\s+\w+", line):
            hidden = depth
        if hidden is not None:
            depth += raw.count("{") - raw.count("}")
            if depth <= hidden and "}" in raw:
                hidden = None
            pending = []
            continue
        if line.startswith("public "):
            signature = re.split(r"\s*(?:\{|=>)", line)[0].rstrip(" ;")
            kind = re.search(r"\b(class|struct|interface|enum)\s+(\w+(?:<[\w, ]+>)?)", signature)
            enclosing = stack[-1][1] if stack else None
            if kind:
                enclosing = kind.group(2)
                stack.append((depth, enclosing))
                if kind.group(1) == "interface":
                    interface_depth = depth
            if not pending:
                errors.append(f"{path.relative_to(ROOT)}:{number}: public declaration without XML doc")
            yield enclosing, signature, doc_text(pending), bool(kind)
        elif interface_depth is not None and depth == interface_depth + 1 and line.endswith(");"):
            if not pending:
                errors.append(f"{path.relative_to(ROOT)}:{number}: interface member without XML doc")
            yield stack[-1][1], line.rstrip(";"), doc_text(pending), False
        if line and not line.startswith("["):
            pending = []
        depth += raw.count("{") - raw.count("}")
        while stack and depth <= stack[-1][0] and "}" in raw:
            if interface_depth == stack[-1][0]:
                interface_depth = None
            stack.pop()


def api_page():
    parts = ["<h1>API referansı</h1>",
             '<p class="lead">Bu sayfa kaynak koddaki XML yorumlarından otomatik üretilir. Açıklamalar kodla aynı dilde (İngilizce) tutulur.</p>']
    for package in PACKAGES:
        types = {}
        for folder in ("Runtime", "Editor"):
            for path in sorted((ROOT / "Packages" / package / folder).rglob("*.cs")):
                for owner, signature, summary, is_type in api_of(path):
                    entry = types.setdefault(owner, {"head": None, "members": []})
                    if is_type:
                        entry["head"] = (signature, summary)
                    else:
                        entry["members"].append((signature, summary))
        parts.append(f'<h2 id="{package.split(".")[-1]}">{package}</h2>')
        for name in sorted(types):
            entry = types[name]
            signature, summary = entry["head"] or (name, "")
            anchor = re.sub(r"\W+", "-", name).strip("-")
            parts.append(f'<h3 id="{anchor}"><code>{html.escape(name)}</code></h3><p><code>{html.escape(signature)}</code></p><p>{summary}</p>')
            if entry["members"]:
                rows = "".join(f"<tr><td><code>{html.escape(s)}</code></td><td>{d}</td></tr>" for s, d in entry["members"])
                parts.append(f'<div class="table"><table><thead><tr><th>Üye</th><th>Açıklama</th></tr></thead><tbody>{rows}</tbody></table></div>')
    return "\n".join(parts)


class Page(HTMLParser):
    def __init__(self):
        super().__init__()
        self.ids, self.links, self.text, self.headings, self._heading = set(), [], [], [], None

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if "id" in attrs:
            if attrs["id"] in self.ids:
                errors.append(f"duplicate id {attrs['id']}")
            self.ids.add(attrs["id"])
        for key in ("href", "src"):
            if key in attrs:
                self.links.append(attrs[key])
        if tag in ("h2", "h3") and "id" in attrs:
            self._heading = [attrs["id"], tag, ""]

    def handle_endtag(self, tag):
        if self._heading and tag == self._heading[1]:
            self.headings.append(self._heading)
            self._heading = None

    def handle_data(self, data):
        self.text.append(data)
        if self._heading:
            self._heading[2] += data


def layout(slug, title, body, headings):
    nav = []
    for group, pages in NAV:
        nav.append(f"<p>{group}</p><ul>")
        for page, label in pages:
            current = ' aria-current="page"' if page == slug else ""
            nav.append(f'<li><a href="{page}.html"{current}>{label}</a></li>')
        nav.append("</ul>")
    order = [p for _, pages in NAV for p in pages]
    at = [p for p, _ in order].index(slug)
    pager = ""
    if at > 0:
        pager += f'<a class="prev" href="{order[at - 1][0]}.html"><small>Önceki</small>{order[at - 1][1]}</a>'
    if at + 1 < len(order):
        pager += f'<a class="next" href="{order[at + 1][0]}.html"><small>Sonraki</small>{order[at + 1][1]}</a>'
    toc = "".join(f'<li class="{tag}"><a href="#{anchor}">{html.escape(text)}</a></li>' for anchor, tag, text in headings)
    return f"""<!doctype html>
<html lang="tr">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{title} · Flint</title>
<meta name="description" content="Flint: Unity 6 üzerinde veri odaklı 2D mini motor.">
<link rel="icon" href="assets/favicon.svg" type="image/svg+xml">
<link rel="stylesheet" href="assets/style.css">
<script>try{{var t=localStorage.getItem("flint-theme");if(t)document.documentElement.dataset.theme=t}}catch(e){{}}</script>
</head>
<body>
<a class="skip" href="#content">İçeriğe geç</a>
<header>
  <button id="menu" aria-label="Menü" aria-expanded="false">☰</button>
  <a class="brand" href="index.html"><img src="assets/favicon.svg" alt="" width="22" height="22">Flint</a>
  <div class="search"><input id="search" type="search" placeholder="Ara  ( / )" aria-label="Dokümanlarda ara" autocomplete="off"><div id="results" hidden></div></div>
  <button id="theme" aria-label="Temayı değiştir">◐</button>
  <a href="{REPO}">GitHub</a>
</header>
<div class="shell">
  <nav id="sidebar" aria-label="Sayfalar">{''.join(nav)}</nav>
  <main id="content"><article>
{body}
  </article><div class="pager">{pager}</div></main>
  <aside aria-label="Bu sayfada"><p>Bu sayfada</p><ul>{toc}</ul></aside>
</div>
<script src="search-index.js"></script>
<script src="assets/app.js"></script>
</body>
</html>
"""


def build():
    if OUT.exists():
        shutil.rmtree(OUT)
    shutil.copytree(SRC / "assets", OUT / "assets")
    code = snippets()
    pages, index = {}, []
    for _, entries in NAV:
        for slug, title in entries:
            body = api_page() if slug == "api" else (SRC / f"{slug}.html").read_text()

            def insert(match):
                name = match.group(1)
                if name not in code:
                    errors.append(f"{slug}: unknown snippet {name}")
                    return ""
                return f'<pre><code class="cs">{html.escape(code[name], quote=False)}</code></pre>'

            body = re.sub(r"<!-- snippet:([\w-]+) -->", insert, body)
            parsed = Page()
            parsed.feed(body)
            pages[slug] = parsed
            (OUT / f"{slug}.html").write_text(layout(slug, title, body, parsed.headings))
            index.append({"url": f"{slug}.html", "title": title,
                          "headings": [[a, t] for a, _, t in parsed.headings],
                          "text": re.sub(r"\s+", " ", " ".join(parsed.text))})
    (OUT / "search-index.js").write_text("window.FLINT_INDEX=" + json.dumps(index, ensure_ascii=False) + ";\n")
    (OUT / ".nojekyll").write_text("")

    for slug, parsed in pages.items():
        for link in parsed.links:
            if re.match(r"(https?:|mailto:)", link):
                continue
            target, _, anchor = link.partition("#")
            name = target[:-5] if target.endswith(".html") else (slug if not target else None)
            if name is None:
                if not (OUT / target).exists():
                    errors.append(f"{slug}: missing file {target}")
            elif name not in pages:
                errors.append(f"{slug}: broken link {link}")
            elif anchor and anchor not in pages[name].ids:
                errors.append(f"{slug}: missing anchor {link}")


if __name__ == "__main__":
    command = sys.argv[1] if len(sys.argv) > 1 else "build"
    if command not in ("build", "check"):
        sys.exit(__doc__)
    build()
    for error in errors:
        print("docs:", error)
    print(f"docs: built {OUT.relative_to(ROOT)} with {len(errors)} problem(s)")
    sys.exit(1 if errors and command == "check" else 0)
