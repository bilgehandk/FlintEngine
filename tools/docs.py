#!/usr/bin/env python3
"""Builds the bilingual documentation site (standard library only).

  tools/docs.py build   write Docs/site (English at the root, Turkish under tr/)
  tools/docs.py check   build, then fail on broken links, unknown snippets, diagrams or demos,
                        languages that drifted apart, or undocumented public API
"""
import html
import json
import pathlib
import re
import shutil
import sys
from html.parser import HTMLParser

import diagrams

ROOT = pathlib.Path(__file__).resolve().parent.parent
SRC = ROOT / "Docs" / "src"
OUT = ROOT / "Docs" / "site"
REPO = "https://github.com/bilgehandk/FlintEngine"
SITE = "https://bilgehandk.github.io/FlintEngine/"
PACKAGES = ["com.bilgehandk.flint.core", "com.bilgehandk.flint.core3d", "com.bilgehandk.flint.host", "com.bilgehandk.flint.host3d", "com.bilgehandk.flint.tools"]

# The first language lives at the root of the site; the others in a folder of their own.
LANGUAGES = ["en", "tr"]

NAV = [
    ("start", ["index", "getting-started", "from-unity", "behaviours", "authoring", "sample-game"]),
    ("editor", ["studio", "studio-app"]),
    ("engine", ["architecture", "ecs", "simulation", "states", "input", "camera", "content", "rendering", "collision", "animation", "particles", "text", "audio", "ui", "saving", "board", "three-d", "genres", "story", "new-system"]),
    ("algorithms", ["algorithms"]),
    ("quality", ["testing", "performance", "build-ci"]),
    ("project", ["decisions", "roadmap", "api"]),
]

TEXT = {
    "en": {
        "name": "English", "start": "Start", "engine": "Engine", "editor": "Editor", "studio": "Flint Studio", "studio-app": "Studio as an application", "algorithms": "Algorithms", "quality": "Quality",
        "project": "Project", "index": "Overview", "getting-started": "Setup and first steps", "from-unity": "Coming from Unity", "behaviours": "Behaviours: coming from Unity", "authoring": "Scenes in the Unity editor", "sample-game": "Sample game: Ember Run",
        "architecture": "Architecture", "ecs": "ECS: entities and components", "simulation": "Time and determinism", "states": "States and scenes",
        "input": "Input", "camera": "Camera", "content": "Content and loading", "rendering": "Rendering", "collision": "Collision", "animation": "Animation", "particles": "Particles", "text": "Text", "audio": "Audio", "ui": "UI and gestures", "saving": "Saving and services", "board": "Cards and boards", "three-d": "3D for boards and cards", "genres": "Card games and match-3", "story": "RPG pieces", "new-system": "Adding a system",
        "algorithms-page": "Algorithm atlas", "testing": "Testing rules", "performance": "Performance",
        "build-ci": "Build and CI", "decisions": "Design decisions", "roadmap": "Roadmap", "api": "API reference",
        "skip": "Skip to content", "menu": "Menu", "search": "Search  ( / )", "search-label": "Search the documentation",
        "theme": "Toggle theme", "language": "Language", "pages": "Pages", "on-page": "On this page",
        "prev": "Previous", "next": "Next",
        "description": "Flint: a data-oriented 2D mini game engine on Unity 6.",
        "noscript": "This interactive demonstration needs JavaScript.",
        "api-lead": "This page is generated from the XML comments in the source code.",
        "member": "Member", "summary": "Description", "inherited": "Inherited from the base declaration.",
    },
    "tr": {
        "name": "Türkçe", "start": "Başlangıç", "engine": "Motor", "editor": "Editör", "studio": "Flint Studio", "studio-app": "Uygulama olarak Studio", "algorithms": "Algoritmalar", "quality": "Kalite",
        "project": "Proje", "index": "Genel bakış", "getting-started": "Kurulum ve ilk adımlar", "from-unity": "Unity'den geliyorsan", "behaviours": "Behaviour'lar: Unity'den gelenler", "authoring": "Unity editöründe sahne", "sample-game": "Örnek oyun: Ember Run",
        "architecture": "Mimari", "ecs": "ECS: entity ve component", "simulation": "Zaman ve determinizm", "states": "Durumlar ve sahneler",
        "input": "Input", "camera": "Kamera", "content": "İçerik ve yükleme", "rendering": "Render", "collision": "Çarpışma", "animation": "Animasyon", "particles": "Parçacıklar", "text": "Metin", "audio": "Ses", "ui": "Arayüz ve dokunma", "saving": "Kayıt ve servisler", "board": "Kart ve tahta oyunları", "three-d": "Tahta ve kart için 3D", "genres": "Kart oyunu ve match-3", "story": "RPG parçaları", "new-system": "Yeni sistem ekleme",
        "algorithms-page": "Algoritma atlası", "testing": "Test kuralları", "performance": "Performans",
        "build-ci": "Build ve CI", "decisions": "Tasarım kararları", "roadmap": "Yol haritası", "api": "API referansı",
        "skip": "İçeriğe geç", "menu": "Menü", "search": "Ara  ( / )", "search-label": "Dokümanlarda ara",
        "theme": "Temayı değiştir", "language": "Dil", "pages": "Sayfalar", "on-page": "Bu sayfada",
        "prev": "Önceki", "next": "Sonraki",
        "description": "Flint: Unity 6 üzerinde veri odaklı 2D mini motor.",
        "noscript": "Bu etkileşimli gösterim JavaScript ister.",
        "api-lead": "Bu sayfa kaynak koddaki XML yorumlarından otomatik üretilir. Açıklamalar kodla aynı dilde (İngilizce) tutulur.",
        "member": "Üye", "summary": "Açıklama", "inherited": "Üst tanımdan devralınır.",
    },
}


def label(lang, slug):
    # "algorithms" names both a navigation group and its page.
    return TEXT[lang]["algorithms-page" if slug == "algorithms" else slug]


errors = []


def snippets():
    found = {}
    paths = list((ROOT / "Packages").rglob("DocsExample*.cs")) + list((ROOT / "Assets/Game").rglob("*.cs"))
    for path in paths:
        for name, body in re.findall(r"// snippet:([\w-]+)\n(.*?)\n[ \t]*// endsnippet", path.read_text(), re.S):
            lines = body.split("\n")
            indent = min(len(l) - len(l.lstrip()) for l in lines if l.strip())
            found[name] = "\n".join(l[indent:] for l in lines)
    return found


def doc_text(lines):
    xml = " ".join(l.strip()[3:].strip() for l in lines)
    if "<inheritdoc" in xml:
        return "\x00inherited"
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
        # A preprocessor line between a comment and its declaration changes nothing about either.
        if line.startswith("#"):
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


def api_page(lang):
    text = TEXT[lang]
    inherited = f"<em>{text['inherited']}</em>"
    parts = [f"<h1>{text['api']}</h1>", f'<p class="lead">{text["api-lead"]}</p>']
    for package in PACKAGES:
        types = {}
        for folder in ("Runtime", "Editor", "Studio/Model", "Studio/UI"):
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
            summary = summary.replace("\x00inherited", inherited)
            parts.append(f'<h3 id="{anchor}"><code>{html.escape(name)}</code></h3><p><code>{html.escape(signature)}</code></p><p>{summary}</p>')
            if entry["members"]:
                rows = "".join(f"<tr><td><code>{html.escape(s)}</code></td><td>{d}</td></tr>" for s, d in entry["members"])
                rows = rows.replace("\x00inherited", inherited)
                parts.append(f'<div class="table"><table><thead><tr><th>{text["member"]}</th><th>{text["summary"]}</th></tr></thead><tbody>{rows}</tbody></table></div>')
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


def layout(lang, slug, body, headings):
    text = TEXT[lang]
    title = label(lang, slug)
    root = "" if lang == LANGUAGES[0] else "../"

    def address(other):
        folder = "" if other == LANGUAGES[0] else other + "/"
        return f"{root}{folder}{slug}.html"

    nav = []
    for group, pages in NAV:
        nav.append(f"<p>{text[group]}</p><ul>")
        for page in pages:
            current = ' aria-current="page"' if page == slug else ""
            nav.append(f'<li><a href="{page}.html"{current}>{label(lang, page)}</a></li>')
        nav.append("</ul>")
    order = [p for _, pages in NAV for p in pages]
    at = order.index(slug)
    pager = ""
    if at > 0:
        pager += f'<a class="prev" href="{order[at - 1]}.html"><small>{text["prev"]}</small>{label(lang, order[at - 1])}</a>'
    if at + 1 < len(order):
        pager += f'<a class="next" href="{order[at + 1]}.html"><small>{text["next"]}</small>{label(lang, order[at + 1])}</a>'
    toc = "".join(f'<li class="{tag}"><a href="#{anchor}">{html.escape(t)}</a></li>' for anchor, tag, t in headings)
    alternates = "".join(f'<link rel="alternate" hreflang="{other}" href="{address(other)}">\n' for other in LANGUAGES)
    choices = "".join(
        f'<li><a href="{address(other)}" hreflang="{other}" lang="{other}"'
        f'{" aria-current=" + chr(34) + "true" + chr(34) if other == lang else ""}>{TEXT[other]["name"]}</a></li>'
        for other in LANGUAGES)
    return f"""<!doctype html>
<html lang="{lang}">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{title} · Flint</title>
<meta name="description" content="{text["description"]}">
<meta property="og:title" content="{title} · Flint">
<meta property="og:description" content="{text["description"]}">
<meta property="og:image" content="{SITE}assets/logo.png">
{alternates}<link rel="icon" href="{root}assets/favicon.png" type="image/png">
<link rel="apple-touch-icon" href="{root}assets/apple-touch-icon.png">
<link rel="stylesheet" href="{root}assets/style.css">
<script>try{{var t=localStorage.getItem("flint-theme");if(t)document.documentElement.dataset.theme=t}}catch(e){{}}</script>
</head>
<body>
<a class="skip" href="#content">{text["skip"]}</a>
<header>
  <button id="menu" aria-label="{text["menu"]}" aria-expanded="false">☰</button>
  <a class="brand" href="index.html"><img src="{root}assets/logo.png" alt="" width="30" height="30">Flint</a>
  <div class="search"><input id="search" type="search" placeholder="{text["search"]}" aria-label="{text["search-label"]}" autocomplete="off"><div id="results" hidden></div></div>
  <button id="theme" aria-label="{text["theme"]}">◐</button>
  <a class="repo" href="{REPO}">GitHub</a>
  <details class="lang"><summary aria-label="{text["language"]}"><span aria-hidden="true">🌐</span> {lang.upper()}</summary><ul>{choices}</ul></details>
</header>
<div class="shell">
  <nav id="sidebar" aria-label="{text["pages"]}">{''.join(nav)}</nav>
  <main id="content"><article>
{body}
  </article><div class="pager">{pager}</div></main>
  <aside aria-label="{text["on-page"]}"><p>{text["on-page"]}</p><ul>{toc}</ul></aside>
</div>
<script src="search-index.js"></script>
<script src="{root}assets/app.js"></script>
<script src="{root}assets/demo-core.js"></script>
<script src="{root}assets/demos.js"></script>
</body>
</html>
"""


MARKER = re.compile(r"<!-- (snippet|diagram|demo):([\w-]+) -->")


def build_language(lang, code, demos):
    out = OUT if lang == LANGUAGES[0] else OUT / lang
    out.mkdir(parents=True, exist_ok=True)
    root = "" if lang == LANGUAGES[0] else "../"
    pages, markers, index = {}, {}, []
    for _, entries in NAV:
        for slug in entries:
            source = SRC / lang / f"{slug}.html"
            if slug != "api" and not source.exists():
                errors.append(f"{lang}/{slug}: page is missing")
                continue
            body = api_page(lang) if slug == "api" else source.read_text()
            markers[slug] = MARKER.findall(body)

            def insert(match):
                kind, name = match.groups()
                if kind == "snippet" and name in code:
                    return f'<pre><code class="cs">{html.escape(code[name], quote=False)}</code></pre>'
                if kind == "diagram" and name in diagrams.DIAGRAMS:
                    return diagrams.render(name, lang)
                if kind == "demo" and name in demos:
                    return f'<div class="demo" data-demo="{name}"><noscript><p>{TEXT[lang]["noscript"]}</p></noscript></div>'
                errors.append(f"{lang}/{slug}: unknown {kind} {name}")
                return ""

            body = MARKER.sub(insert, body).replace("{assets}", root + "assets/")
            parsed = Page()
            parsed.feed(body)
            pages[slug] = parsed
            (out / f"{slug}.html").write_text(layout(lang, slug, body, parsed.headings))
            index.append({"url": f"{slug}.html", "title": label(lang, slug),
                          "headings": [[a, t] for a, _, t in parsed.headings],
                          "text": re.sub(r"\s+", " ", " ".join(parsed.text))})
    (out / "search-index.js").write_text("window.FLINT_INDEX=" + json.dumps(index, ensure_ascii=False) + ";\n")

    for slug, parsed in pages.items():
        for link in parsed.links:
            if re.match(r"(https?:|mailto:)", link):
                continue
            target, _, anchor = link.partition("#")
            name = target[:-5] if target.endswith(".html") and "/" not in target else (slug if not target else None)
            if name is None:
                if not (out / target).exists():
                    errors.append(f"{lang}/{slug}: missing file {target}")
            elif name not in pages:
                errors.append(f"{lang}/{slug}: broken link {link}")
            elif anchor and anchor not in pages[name].ids:
                errors.append(f"{lang}/{slug}: missing anchor {link}")
    return pages, markers


def build():
    if OUT.exists():
        shutil.rmtree(OUT)
    shutil.copytree(SRC / "assets", OUT / "assets")
    code = snippets()
    demos = set(re.findall(r'register\("([\w-]+)"', (SRC / "assets" / "demos.js").read_text()))
    errors.extend(diagrams.problems())
    built = {lang: build_language(lang, code, demos) for lang in LANGUAGES}
    (OUT / ".nojekyll").write_text("")

    # Translations must keep the same structure, so that anchors survive a language switch.
    base_pages, base_markers = built[LANGUAGES[0]]
    for lang in LANGUAGES[1:]:
        pages, markers = built[lang]
        for slug in base_pages:
            if slug == "api" or slug not in pages:
                continue
            ours = [(a, tag) for a, tag, _ in base_pages[slug].headings]
            theirs = [(a, tag) for a, tag, _ in pages[slug].headings]
            if ours != theirs:
                errors.append(f"{lang}/{slug}: headings differ from {LANGUAGES[0]}: {theirs} != {ours}")
            if base_markers[slug] != markers[slug]:
                errors.append(f"{lang}/{slug}: snippets, diagrams or demos differ from {LANGUAGES[0]}")
    for lang in LANGUAGES:
        extra = {p.stem for p in (SRC / lang).glob("*.html")} - {p for _, pages in NAV for p in pages}
        for slug in sorted(extra):
            errors.append(f"{lang}/{slug}: page is not in the navigation")


if __name__ == "__main__":
    command = sys.argv[1] if len(sys.argv) > 1 else "build"
    if command not in ("build", "check"):
        sys.exit(__doc__)
    build()
    for error in errors:
        print("docs:", error)
    print(f"docs: built {OUT.relative_to(ROOT)} with {len(errors)} problem(s)")
    sys.exit(1 if errors and command == "check" else 0)
