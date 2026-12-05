"""Flowcharts of the documentation, rendered to inline SVG in every language (standard library only).

A diagram is a small grid: every node has a column and a row, edges are routed orthogonally.
Rendering fails when a label does not fit its box or an edge runs through a node, so a broken
picture breaks the documentation check instead of reaching the site.
"""
import html

BOX_W, BOX_H = 184, 48
DEC_W, DEC_H = 200, 72
LINE = 15
MARGIN = 12
# Longest line that fits, in characters, per node kind.
FIT = {"step": 27, "hot": 27, "term": 24, "dec": 21}


class Node:
    def __init__(self, key, col, row, kind, en, tr):
        self.key, self.col, self.row, self.kind = key, col, row, kind
        self.text = {"en": en, "tr": tr}


class Edge:
    def __init__(self, source, target, label=None, route=None, channel=26):
        self.source, self.target, self.label, self.route, self.channel = source, target, label, route, channel


YES = {"en": "yes", "tr": "evet"}
NO = {"en": "no", "tr": "hayır"}


class Diagram:
    def __init__(self, title_en, title_tr, nodes, edges, col_width=232, row_height=86):
        self.title = {"en": title_en, "tr": title_tr}
        self.nodes = {n.key: n for n in nodes}
        self.edges = edges
        self.col_width, self.row_height = col_width, row_height

    def box(self, node):
        cx = node.col * self.col_width + self.col_width / 2
        cy = node.row * self.row_height + self.row_height / 2
        w, h = (DEC_W, DEC_H) if node.kind == "dec" else (BOX_W, BOX_H)
        lines = max(len(t.split("\n")) for t in node.text.values())
        h = max(h, lines * LINE + 18)
        return cx, cy, w, h

    def path(self, edge):
        """Returns the corner points of an edge."""
        a, b = self.nodes[edge.source], self.nodes[edge.target]
        ax, ay, aw, ah = self.box(a)
        bx, by, bw, bh = self.box(b)
        same_col, same_row = abs(ax - bx) < 1, abs(ay - by) < 1
        route = edge.route
        if route is None:
            if same_col:
                route = "straight" if by > ay else "left"
            elif same_row:
                route = "straight"
            else:
                route = "hv" if a.kind == "dec" else "vhv"
        side = 1 if bx > ax else -1
        if route == "straight":
            if same_col:
                down = 1 if by > ay else -1
                return [(ax, ay + down * ah / 2), (bx, by - down * bh / 2)]
            return [(ax + side * aw / 2, ay), (bx - side * bw / 2, by)]
        if route == "hv":  # leave sideways, arrive from above or below
            down = 1 if by > ay else -1
            return [(ax + side * aw / 2, ay), (bx, ay), (bx, by - down * bh / 2)]
        if route == "vh":  # leave downwards or upwards, arrive sideways
            down = 1 if by > ay else -1
            return [(ax, ay + down * ah / 2), (ax, by), (bx - side * bw / 2, by)]
        if route == "vhv":
            down = 1 if by > ay else -1
            mid = by - down * (bh / 2 + 14)
            return [(ax, ay + down * ah / 2), (ax, mid), (bx, mid), (bx, by - down * bh / 2)]
        if route in ("left", "right"):  # loop around through a free channel
            sign = -1 if route == "left" else 1
            x = (min if sign < 0 else max)(ax + sign * aw / 2, bx + sign * bw / 2) + sign * edge.channel
            return [(ax + sign * aw / 2, ay), (x, ay), (x, by), (bx + sign * bw / 2, by)]
        raise ValueError(f"unknown route {route}")

    def problems(self, name):
        found = []
        for node in self.nodes.values():
            for lang, text in node.text.items():
                for line in text.split("\n"):
                    if len(line) > FIT[node.kind]:
                        found.append(f"diagram {name}: '{line}' ({lang}) is too long for a {node.kind} node")
        keys = list(self.nodes)
        for i, first in enumerate(keys):
            for second in keys[i + 1:]:
                ax, ay, aw, ah = self.box(self.nodes[first])
                bx, by, bw, bh = self.box(self.nodes[second])
                if abs(ax - bx) < (aw + bw) / 2 and abs(ay - by) < (ah + bh) / 2:
                    found.append(f"diagram {name}: nodes {first} and {second} overlap")
        for edge in self.edges:
            points = self.path(edge)
            for (x1, y1), (x2, y2) in zip(points, points[1:]):
                for key, node in self.nodes.items():
                    cx, cy, w, h = self.box(node)
                    # Shrunk by a pixel so that touching the endpoints does not count.
                    if (min(x1, x2) < cx + w / 2 - 1 and max(x1, x2) > cx - w / 2 + 1
                            and min(y1, y2) < cy + h / 2 - 1 and max(y1, y2) > cy - h / 2 + 1):
                        found.append(f"diagram {name}: edge {edge.source}->{edge.target} runs through {key}")
        return found

    def render(self, name, lang):
        boxes = [self.box(n) for n in self.nodes.values()]
        paths = [(e, self.path(e)) for e in self.edges]
        xs = [cx - w / 2 for cx, _, w, _ in boxes] + [cx + w / 2 for cx, _, w, _ in boxes]
        ys = [cy - h / 2 for _, cy, _, h in boxes] + [cy + h / 2 for _, cy, _, h in boxes]
        xs += [x for _, p in paths for x, _ in p]
        ys += [y for _, p in paths for _, y in p]
        left, top = min(xs) - MARGIN, min(ys) - MARGIN
        width, height = max(xs) - left + MARGIN, max(ys) - top + MARGIN
        title = html.escape(self.title[lang])
        marker = f"arrow-{name}"
        out = [f'<figure class="diagram"><svg viewBox="{left:g} {top:g} {width:g} {height:g}" '
               f'style="max-width:{width:g}px;min-width:{min(width, 520):g}px" role="img" aria-label="{title}">',
               f'<defs><marker id="{marker}" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto">'
               f'<path class="head" d="M0 0L10 5L0 10z"/></marker></defs>']
        for edge, points in paths:
            d = "M" + "L".join(f"{x:g} {y:g}" for x, y in points)
            out.append(f'<path class="arrow" d="{d}" marker-end="url(#{marker})"/>')
        for node in self.nodes.values():
            cx, cy, w, h = self.box(node)
            if node.kind == "dec":
                out.append(f'<path class="dec" d="M{cx:g} {cy - h / 2:g}L{cx + w / 2:g} {cy:g}L{cx:g} {cy + h / 2:g}L{cx - w / 2:g} {cy:g}z"/>')
            else:
                css = {"step": "box", "hot": "box hot", "term": "box term"}[node.kind]
                radius = h / 2 if node.kind == "term" else 8
                out.append(f'<rect class="{css}" x="{cx - w / 2:g}" y="{cy - h / 2:g}" width="{w:g}" height="{h:g}" rx="{radius:g}"/>')
            lines = node.text[lang].split("\n")
            start = cy - (len(lines) - 1) * LINE / 2 + 4
            for i, line in enumerate(lines):
                out.append(f'<text x="{cx:g}" y="{start + i * LINE:g}">{html.escape(line)}</text>')
        # Labels last, so that boxes never cover them.
        for edge, points in paths:
            if not edge.label:
                continue
            (x1, y1), (x2, _) = points[0], points[1]
            if abs(x1 - x2) < 1:
                x, y, anchor = x1 + 7, y1 + 14, "start"
            else:
                sign = 1 if x2 > x1 else -1
                x, y, anchor = x1 + sign * 5, y1 - 7, "start" if sign > 0 else "end"
            out.append(f'<text class="label" style="text-anchor:{anchor}" x="{x:g}" y="{y:g}">{html.escape(edge.label[lang])}</text>')
        out.append(f"</svg><figcaption>{title}</figcaption></figure>")
        return "".join(out)


def _chain(*keys):
    return [Edge(a, b) for a, b in zip(keys, keys[1:])]


N = Node
E = Edge

DIAGRAMS = {
    "layers": Diagram(
        "Dependency direction: arrows point at what a layer is allowed to use",
        "Bağımlılık yönü: oklar bir katmanın kullanabildiği şeyi gösterir",
        [N("game", 0, 0, "step", "Game\ngame code", "Game\noyun kodu"),
         N("host", 1, 0, "step", "Flint.Host\nUnity platform layer", "Flint.Host\nUnity platform katmanı"),
         N("core", 2, 0, "hot", "Flint.Core\nECS, time, input, camera", "Flint.Core\nECS, zaman, input, kamera"),
         N("tools", 1, 1, "step", "Flint.Tools\neditor only", "Flint.Tools\nyalnızca editör"),
         N("unity", 0, 1, "term", "Unity engine", "Unity motoru")],
        [E("game", "host"), E("host", "core"), E("tools", "host"), E("host", "unity", route="vhv")]),

    "frame": Diagram(
        "One frame in HostLoop.Frame",
        "HostLoop.Frame içinde bir kare",
        [N("poll", 0, 0, "term", "Poll input once", "Input'u bir kez oku"),
         N("latch", 0, 1, "step", "InputLatch.Sample\nkeeps button edges", "InputLatch.Sample\ntuş kenarlarını tutar"),
         N("time", 0, 2, "step", "FixedTimestep.Advance\ndt × TimeScale", "FixedTimestep.Advance\ndt × TimeScale"),
         N("due", 0, 3, "dec", "A fixed step\nstill due?", "Bekleyen sabit\nadım var mı?"),
         N("step", 0, 4, "hot", "Consume input\nFixedStep(world, …)", "Input'u tüket\nFixedStep(world, …)"),
         N("render", 1, 3, "step", "Render(world, frame)\ncamera + Prepare", "Render(world, frame)\nkamera + Prepare"),
         N("draw", 1, 4, "step", "Draw sprite meshes", "Sprite mesh'lerini çiz"),
         N("camera", 1, 5, "term", "Apply camera to Unity", "Kamerayı Unity'ye uygula")],
        _chain("poll", "latch", "time", "due")
        + [E("due", "step", YES), E("step", "due", route="left"),
           E("due", "render", NO, route="straight"), E("render", "draw"), E("draw", "camera")]),

    "behaviour-step": Diagram(
        "One fixed step of a BehaviourScene",
        "BehaviourScene'in bir sabit adımı",
        [N("start", 0, 0, "term", "FixedStep(input, dt)", "FixedStep(input, dt)"),
         N("new", 0, 1, "step", "Start for new ones\nthen due timers", "Yenilere Start\nsonra zamanlayıcılar"),
         N("update", 0, 2, "hot", "Update()", "Update()"),
         N("move", 0, 3, "step", "tweens, velocity,\nwalls of the level", "tween, hız,\nbölüm duvarları"),
         N("hit", 1, 3, "step", "OnWallHit, trigger\nEnter, Stay, Exit", "OnWallHit, tetik\nEnter, Stay, Exit"),
         N("late", 1, 2, "step", "LateUpdate()", "LateUpdate()"),
         N("end", 1, 1, "term", "Destroy what was\nasked for", "İstenenleri\nyok et")],
        [E("start", "new"), E("new", "update"), E("update", "move"), E("move", "hit"), E("hit", "late"), E("late", "end")]),

    "authoring-bake": Diagram(
        "From the Scene view to the running game",
        "Scene görünümünden çalışan oyuna",
        [N("edit", 0, 0, "term", "Scene you edit", "Düzenlediğin sahne"),
         N("copy", 0, 1, "step", "Play or build:\nUnity copies it", "Play ya da build:\nUnity kopyalar"),
         N("bake", 0, 2, "hot", "FlintBaker reads\nentities and prefabs", "FlintBaker entity ve\nprefab'ları okur"),
         N("strip", 0, 3, "step", "authoring objects\nare removed", "tasarım nesneleri\nsilinir"),
         N("run", 0, 4, "term", "FlintSceneApp plays", "FlintSceneApp oynatır")],
        [E("edit", "copy"), E("copy", "bake"), E("bake", "strip"), E("strip", "run")]),

    "entity-create": Diagram(
        "CreateEntity: recycled slots are reused last in, first out",
        "CreateEntity: boşalan slotlar son giren ilk çıkar sırasıyla kullanılır",
        [N("start", 0, 0, "term", "CreateEntity()", "CreateEntity()"),
         N("free", 0, 1, "dec", "Free list\nnot empty?", "Boş liste\ndolu mu?"),
         N("reuse", 1, 2, "step", "Pop slot\ngeneration + 1", "Slotu al\nnesil + 1"),
         N("new", 0, 2, "step", "Append slot\ngeneration = 1", "Yeni slot ekle\nnesil = 1"),
         N("done", 0, 3, "term", "Entity(index, gen)", "Entity(index, nesil)")],
        [E("start", "free"), E("free", "reuse", YES), E("free", "new", NO), E("new", "done"), E("reuse", "done", route="vhv")]),

    "entity-destroy": Diagram(
        "DestroyEntity: old handles stop matching immediately",
        "DestroyEntity: eski handle'lar anında geçersizleşir",
        [N("start", 0, 0, "term", "Destroy(entity)", "Destroy(entity)"),
         N("alive", 0, 1, "dec", "Generation matches\nand is odd?", "Nesil eşleşiyor\nve tek mi?"),
         N("no", 1, 1, "term", "return false", "false döner"),
         N("max", 0, 2, "dec", "Generation is\nint.MaxValue?", "Nesil\nint.MaxValue mu?"),
         N("retire", 1, 2, "step", "Retire the slot\nforever", "Slotu kalıcı\nemekli et"),
         N("push", 0, 3, "step", "generation + 1 (even)\npush to free list", "nesil + 1 (çift)\nboş listeye ekle")],
        [E("start", "alive"), E("alive", "no", NO), E("alive", "max", YES), E("max", "retire", YES), E("max", "push", NO)]),

    "sparse-remove": Diagram(
        "Component removal: swap the last element into the gap, O(1)",
        "Component silme: son eleman boşluğa taşınır, O(1)",
        [N("start", 0, 0, "term", "Remove(entity)", "Remove(entity)"),
         N("find", 0, 1, "step", "dense = sparse[index] - 1", "dense = sparse[index] - 1"),
         N("has", 0, 2, "dec", "dense ≥ 0 and\nsame generation?", "dense ≥ 0 ve\naynı nesil mi?"),
         N("no", 1, 2, "term", "return false", "false döner"),
         N("last", 0, 3, "dec", "Is it the last\nelement?", "Son eleman\nmı?"),
         N("move", 1, 4, "hot", "Copy last into dense\nfix its sparse entry", "Son elemanı taşı\nsparse kaydını düzelt"),
         N("shrink", 0, 5, "step", "sparse[index] = 0\nlength - 1", "sparse[index] = 0\nuzunluk - 1")],
        [E("start", "find"), E("find", "has"), E("has", "no", NO), E("has", "last", YES), E("last", "move", NO),
         E("last", "shrink", YES), E("move", "shrink", route="vhv")]),

    "playback": Diagram(
        "Command buffer playback, in recording order",
        "Command buffer oynatma, kayıt sırasıyla",
        [N("start", 0, 0, "term", "Playback(buffer)", "Playback(buffer)"),
         N("more", 0, 1, "dec", "Commands\nleft?", "Komut\nkaldı mı?"),
         N("end", -1, 1, "term", "Clear buffer\nreturn counts", "Tamponu temizle\nsayıları döndür"),
         N("create", 0, 2, "dec", "Is it\nCreate?", "Create\nmi?"),
         N("make", 1, 2, "step", "Create entity\nremember placeholder", "Entity yarat\nyer tutucuyu eşle"),
         N("resolve", 0, 3, "step", "Resolve placeholder", "Yer tutucuyu çöz"),
         N("alive", 0, 4, "dec", "Target\nalive?", "Hedef\ncanlı mı?"),
         N("skip", 1, 4, "step", "Ignored + 1", "Ignored + 1"),
         N("apply", 0, 5, "hot", "Destroy / Set / Remove\nApplied + 1", "Destroy / Set / Remove\nApplied + 1")],
        [E("start", "more"), E("more", "end", NO), E("more", "create", YES), E("create", "make", YES),
         E("create", "resolve", NO), E("resolve", "alive"), E("alive", "skip", NO), E("alive", "apply", YES),
         E("apply", "more", route="right", channel=258), E("skip", "more", route="right"), E("make", "more", route="right")]),

    "timestep": Diagram(
        "Fixed timestep with a cap against the spiral of death",
        "Spiral of death sınırlı sabit timestep",
        [N("start", 0, 0, "term", "Advance(dt)", "Advance(dt)"),
         N("valid", 0, 1, "dec", "dt finite\nand > 0?", "dt sonlu\nve > 0 mı?"),
         N("zero", 1, 1, "step", "dt = 0", "dt = 0"),
         N("sum", 0, 2, "step", "accumulator += dt\ndue = floor(acc / step)", "accumulator += dt\ndue = floor(acc / step)"),
         N("sub", 0, 3, "step", "accumulator -=\ndue × step", "accumulator -=\ndue × step"),
         N("cap", 0, 4, "dec", "due > 5?", "due > 5 mi?"),
         N("drop", 1, 4, "step", "DroppedTime += excess\ndue = 5", "DroppedTime += fazlası\ndue = 5"),
         N("end", 0, 5, "term", "return due\nalpha = acc / step", "due döndür\nalpha = acc / step")],
        [E("start", "valid"), E("valid", "zero", NO), E("valid", "sum", YES), E("zero", "sum", route="vhv"),
         E("sum", "sub"), E("sub", "cap"), E("cap", "drop", YES), E("cap", "end", NO), E("drop", "end", route="vhv")]),

    "latch": Diagram(
        "InputLatch: edges wait until a fixed step consumes them",
        "InputLatch: kenarlar bir sabit adım tüketene kadar bekler",
        [N("sample", 0, 0, "term", "Frame: Sample(raw)", "Kare: Sample(raw)"),
         N("edges", 0, 1, "step", "pressed = new downs\nreleased = new ups", "pressed = yeni basışlar\nreleased = yeni bırakışlar"),
         N("pend", 0, 2, "step", "pending |= edges", "pending |= kenarlar"),
         N("paused", 0, 3, "dec", "TimeScale\n== 0?", "TimeScale\n== 0 mı?"),
         N("discard", 1, 3, "step", "DiscardEdges()", "DiscardEdges()"),
         N("steps", 0, 4, "dec", "Step\ndue?", "Adım\nvar mı?"),
         N("consume", 1, 4, "hot", "Consume(): step gets\npending, then clears", "Consume(): adım\npending'i alır, siler"),
         N("end", 0, 5, "term", "Edges survive a\nframe without steps", "Adımsız karede\nkenarlar korunur")],
        [E("sample", "edges"), E("edges", "pend"), E("pend", "paused"), E("paused", "discard", YES),
         E("paused", "steps", NO), E("discard", "steps", route="vhv"), E("steps", "consume", YES), E("steps", "end", NO),
         E("consume", "end", route="vhv")]),

    "touch": Diagram(
        "Choosing the finger that drives the pointer",
        "İşaretçiyi yöneten parmağın seçimi",
        [N("start", 0, 0, "term", "Poll()", "Poll()"),
         N("any", 0, 1, "dec", "Any\ntouches?", "Dokunuş\nvar mı?"),
         N("mouse", 1, 1, "step", "Follow the mouse\nif there is one", "Varsa fareyi\nizle"),
         N("primary", 0, 2, "dec", "Primary finger\nstill listed?", "Birincil parmak\nlistede mi?"),
         N("follow", 1, 2, "hot", "Report position\nrelease when it ends", "Konumu bildir\nbitince bırak"),
         N("new", 0, 3, "dec", "A finger that\nis new?", "Yeni bir\nparmak var mı?"),
         N("adopt", 1, 3, "step", "It becomes primary\npressed", "Birincil olur\nbasıldı"),
         N("keep", 0, 4, "term", "Keep last position", "Son konumu koru")],
        [E("start", "any"), E("any", "mouse", NO), E("any", "primary", YES), E("primary", "follow", YES),
         E("primary", "new", NO), E("new", "adopt", YES), E("new", "keep", NO)]),

    "pixel-perfect": Diagram(
        "PixelPerfect.Snap",
        "PixelPerfect.Snap",
        [N("start", 0, 0, "term", "camera, screen, ppu", "kamera, ekran, ppu"),
         N("valid", 0, 1, "dec", "All values\nusable?", "Değerler\ngeçerli mi?"),
         N("same", 1, 1, "term", "Return unchanged", "Değiştirmeden dön"),
         N("zoom", 0, 2, "step", "zoom = floor(screenH /\n(2 × halfH × ppu))", "zoom = floor(ekranH /\n(2 × halfH × ppu))"),
         N("one", 0, 3, "step", "zoom = max(zoom, 1)", "zoom = max(zoom, 1)"),
         N("half", 0, 4, "step", "halfH = screenH /\n(2 × ppu × zoom)", "halfH = ekranH /\n(2 × ppu × zoom)"),
         N("snap", 0, 5, "hot", "Round the lower left\ncorner to whole pixels", "Sol alt köşeyi tam\npiksele yuvarla")],
        [E("start", "valid"), E("valid", "same", NO), E("valid", "zoom", YES), E("zoom", "one"), E("one", "half"), E("half", "snap")]),

    "interpolation": Diagram(
        "Drawing between two fixed steps",
        "İki sabit adım arasını çizmek",
        [N("snap", 0, 0, "step", "Step N starts:\nprevious = position", "Adım N başı:\nprevious = position"),
         N("move", 1, 0, "step", "Systems move\nposition", "Sistemler position'ı\ndeğiştirir"),
         N("alpha", 2, 0, "step", "alpha = time left\nover / step length", "alpha = artan süre\n/ adım uzunluğu"),
         N("draw", 2, 1, "hot", "draw at lerp(previous,\nposition, alpha)", "lerp(previous,\nposition, alpha) çiz")],
        _chain("snap", "move", "alpha", "draw")),

    "prepare": Diagram(
        "Render preparation",
        "Render hazırlığı",
        [N("loop", 0, 0, "dec", "Next\nsprite?", "Sıradaki\nsprite?"),
         N("valid", 0, 1, "dec", "Known sprite with\na position?", "Geçerli sprite ve\nkonum var mı?"),
         N("place", 0, 2, "step", "lerp position, apply\npivot, scale, rotation", "konumu lerp'le, pivot,\nölçek, dönme uygula"),
         N("visible", 0, 3, "dec", "Bounds overlap\nthe view?", "Sınır kutusu\ngörünümde mi?"),
         N("key", 0, 4, "step", "key = layer : depth", "anahtar = katman : y"),
         N("sort", 1, 0, "hot", "Stable radix sort", "Kararlı radix sort"),
         N("write", 1, 1, "term", "Write 4 vertices\nper quad", "Quad başına\n4 vertex yaz")],
        [E("loop", "valid", YES), E("valid", "place", YES), E("place", "visible"), E("visible", "key", YES),
         E("key", "loop", route="left", channel=34), E("valid", "loop", NO, route="left", channel=34),
         E("visible", "loop", NO, route="left", channel=34), E("loop", "sort", NO), E("sort", "write")], col_width=250),

    "prepare-cores": Diagram(
        "Preparation of a large scene",
        "Büyük bir sahnenin hazırlığı",
        [N("cull", 0, 0, "step", "Cull blocks\n(every core)", "Blokları ele\n(her çekirdek)"),
         N("close", 0, 1, "step", "Close the gaps", "Boşlukları kapat"),
         N("count", 0, 2, "step", "Count a digit\n(every core)", "Bir basamağı say\n(her çekirdek)"),
         N("place", 0, 3, "step", "Work out places", "Yerleri hesapla"),
         N("scatter", 0, 4, "step", "Scatter\n(every core)", "Dağıt\n(her çekirdek)"),
         N("write", 1, 4, "hot", "Write quads\n(every core)", "Quad'ları yaz\n(her çekirdek)"),
         N("join", 1, 3, "term", "Join the batches", "Batch'leri birleştir")],
        [E("cull", "close"), E("close", "count"), E("count", "place"), E("place", "scatter"),
         E("scatter", "write"), E("write", "join")], col_width=250),

    "radix": Diagram(
        "LSD radix sort over 48-bit keys",
        "48 bit anahtarlarda LSD radix sort",
        [N("hist", 0, 0, "step", "One scan: histograms\nof all 6 bytes", "Tek tarama: 6 baytın\nhistogramı"),
         N("pass", 0, 1, "dec", "Next byte,\nlowest first?", "Sıradaki bayt\n(düşükten)?"),
         N("done", 1, 1, "term", "Return the buffer\nholding the result", "Sonucu tutan\ntamponu döndür"),
         N("same", 0, 2, "dec", "All keys share\nthis byte?", "Tüm anahtarlarda\naynı mı?"),
         N("offsets", 0, 3, "step", "Counts → start offsets", "Sayılar → başlangıçlar"),
         N("scatter", 0, 4, "hot", "Copy items in order\nswap the buffers", "Sırayla dağıt\ntamponları değiştir")],
        [E("hist", "pass"), E("pass", "done", NO), E("pass", "same", YES), E("same", "offsets", NO),
         E("same", "pass", YES, route="right"), E("offsets", "scatter"), E("scatter", "pass", route="left")]),

    "perf-gate": Diagram(
        "Performance gate",
        "Performans kapısı",
        [N("run", 0, 0, "term", "Warm up, then sample", "Isın, sonra örnekle"),
         N("burst", 0, 1, "dec", "Burst\nenabled?", "Burst\naçık mı?"),
         N("ignore", 1, 1, "term", "Ignored\n(no budget meaning)", "Atlanır\n(bütçe anlamsız)"),
         N("budget", 0, 2, "dec", "median ≤\nbudget?", "medyan ≤\nbütçe mi?"),
         N("fail1", 1, 2, "term", "FAIL", "BAŞARISIZ"),
         N("base", 0, 3, "dec", "median ≤ baseline\n× 1.10?", "medyan ≤ baseline\n× 1.10 mu?"),
         N("third", 1, 3, "dec", "third\nlaunch?", "üçüncü\naçılış mı?"),
         N("fail2", 1, 4, "term", "FAIL: regression", "BAŞARISIZ: gerileme"),
         N("pass", 0, 4, "term", "PASS", "GEÇTİ")],
        [E("run", "burst"), E("burst", "ignore", NO), E("burst", "budget", YES), E("budget", "fail1", NO),
         E("budget", "base", YES), E("base", "third", NO), E("base", "pass", YES), E("third", "fail2", YES),
         E("third", "run", NO, route="right")]),

    "broadphase": Diagram(
        "Finding the candidate pairs",
        "Aday çiftleri bulma",
        [N("gather", 0, 0, "step", "Gather valid bodies,\npick the cell size", "Geçerli gövdeleri topla,\nhücre boyutunu seç"),
         N("big", 0, 1, "dec", "more than\n16 cells?", "16 hücreden\nfazla mı?"),
         N("large", 1, 1, "step", "Large list: tested\nagainst everything", "Büyük listesi: her\nşeyle test edilir"),
         N("file", 0, 2, "step", "One entry per\ncovered cell", "Kaplanan her hücre\niçin bir kayıt"),
         N("sort", 0, 3, "hot", "Counting sort by\nhashed cell", "Hash'lenmiş hücreye\ngöre sayma sıralaması"),
         N("corner", 0, 4, "dec", "pair's reference\ncell?", "çiftin referans\nhücresi mi?"),
         N("skip", 1, 4, "term", "Skip: tested\nelsewhere", "Atla: başka yerde\ntest edilir"),
         N("test", 0, 5, "term", "Masks, then shape test", "Maske, sonra şekil testi")],
        [E("gather", "big"), E("big", "large", YES), E("big", "file", NO), E("file", "sort"), E("sort", "corner"),
         E("corner", "skip", NO), E("corner", "test", YES)]),

    "narrowphase": Diagram(
        "Shape test of one pair",
        "Bir çiftin şekil testi",
        [N("kind", 0, 0, "dec", "two boxes?", "iki kutu mu?"),
         N("boxes", 1, 0, "step", "Overlap on both axes;\nnormal: the smaller", "İki eksende örtüşme;\nnormal: küçük olan"),
         N("circles", 0, 1, "dec", "two circles?", "iki daire mi?"),
         N("round", 1, 1, "step", "Center distance <\nsum of radii", "Merkez uzaklığı <\nyarıçap toplamı"),
         N("closest", 0, 2, "step", "Closest point of the\nbox to the center", "Kutunun merkeze\nen yakın noktası"),
         N("inside", 0, 3, "dec", "center inside\nthe box?", "merkez kutunun\niçinde mi?"),
         N("exit", 1, 3, "term", "Out through the\nnearest side", "En yakın kenardan\ndışarı"),
         N("dist", 0, 4, "term", "Distance < radius", "Uzaklık < yarıçap")],
        [E("kind", "boxes", YES), E("kind", "circles", NO), E("circles", "round", YES), E("circles", "closest", NO),
         E("closest", "inside"), E("inside", "exit", YES), E("inside", "dist", NO)]),

    "tile-move": Diagram(
        "Moving a body along one axis",
        "Gövdeyi bir eksende taşıma",
        [N("span", 0, 0, "step", "Rows the box spans\nacross the motion", "Kutunun harekete dik\nkapladığı sıralar"),
         N("line", 0, 1, "step", "Next line of tiles\nahead of the edge", "Kenarın önündeki\nsıradaki tile dizisi"),
         N("within", 0, 2, "dec", "within the\nmove?", "hareket\niçinde mi?"),
         N("free", 1, 2, "term", "Take the whole move", "Hareketin tamamı"),
         N("solid", 0, 3, "dec", "any tile\nsolid?", "katı tile\nvar mı?"),
         N("stop", 0, 4, "term", "Stop at its face,\nreport the side", "Yüzünde dur,\ntarafı bildir")],
        [E("span", "line"), E("line", "within"), E("within", "free", NO), E("within", "solid", YES),
         E("solid", "stop", YES), E("solid", "line", NO, route="right")]),

    "animation": Diagram(
        "One animation in one step",
        "Bir animasyon, bir adım",
        [N("advance", 0, 0, "step", "time += delta × speed", "zaman += delta × hız"),
         N("loop", 0, 1, "dec", "looping\nclip?", "döngülü\nklip mi?"),
         N("wrap", 1, 1, "step", "Wrap the time\ninto the clip", "Zamanı klibin\niçine sar"),
         N("clamp", 0, 2, "step", "Clamp to the clip,\nset Finished", "Klibe sıkıştır,\nFinished yaz"),
         N("find", 0, 3, "hot", "First frame ending\nafter the time", "Zamandan sonra biten\nilk kare"),
         N("write", 0, 4, "term", "Write Sprite2D.Sprite", "Sprite2D.Sprite yaz")],
        [E("advance", "loop"), E("loop", "wrap", YES), E("loop", "clamp", NO), E("clamp", "find"),
         E("wrap", "find", route="vh"), E("find", "write")]),

    "text": Diagram(
        "From characters to quads",
        "Karakterden quad'a",
        [N("line", 0, 0, "step", "Measure the line,\nshift for alignment", "Satırı ölç,\nhizaya göre kaydır"),
         N("glyph", 0, 1, "dec", "glyph or\nfallback?", "glif ya da\nyedek var mı?"),
         N("gap", 1, 1, "step", "Leave a gap", "Boşluk bırak"),
         N("add", 0, 2, "step", "Add a sprite\nto the stream", "Akışa sprite\nekle"),
         N("pen", 0, 3, "step", "Advance the pen", "Kalemi ilerlet"),
         N("queue", 0, 4, "term", "Cull, sort and batch\nwith all sprites", "Tüm sprite'larla ele,\nsırala, batch'le")],
        [E("line", "glyph"), E("glyph", "gap", NO), E("glyph", "add", YES), E("add", "pen"),
         E("gap", "pen", route="vh"), E("pen", "queue")]),

    "voices": Diagram(
        "Choosing a voice",
        "Kanal seçimi",
        [N("free", 0, 0, "dec", "a free\nvoice?", "boş kanal\nvar mı?"),
         N("use", 1, 0, "term", "Use the first one", "İlkini kullan"),
         N("victim", 0, 1, "step", "Least important,\nthen oldest voice", "En önemsiz, sonra\nen eski kanal"),
         N("more", 0, 2, "dec", "more important\nthan the new one?", "yenisinden daha\nönemli mi?"),
         N("drop", 1, 2, "term", "Drop the request", "İsteği düşür"),
         N("steal", 0, 3, "term", "Take it over", "Devral")],
        [E("free", "use", YES), E("free", "victim", NO), E("victim", "more"), E("more", "drop", YES), E("more", "steal", NO)]),

    "studio": Diagram(
        "One change in the editor",
        "Editörde bir değişiklik",
        [N("input", 0, 0, "step", "Window: click, drag\nor field edit", "Pencere: tık, sürükle\nveya alan girişi"),
         N("session", 0, 1, "step", "StudioSession picks\nthe entities", "StudioSession\nentity'leri seçer"),
         N("edit", 0, 2, "step", "SceneEdit builds\nthe new scene text", "SceneEdit yeni\nsahne metnini kurar"),
         N("ok", 0, 3, "dec", "does it\ncompile?", "derleniyor\nmu?"),
         N("refuse", 1, 3, "term", "Keep the old one,\nshow why", "Eskisi kalır,\nneden gösterilir"),
         N("commit", 0, 4, "hot", "New undo step,\nraise Changed", "Yeni geri alma adımı,\nChanged olayı"),
         N("draw", 0, 5, "term", "Panels refresh, engine\nqueue draws", "Paneller yenilenir,\nmotor kuyruğu çizer")],
        [E("input", "session"), E("session", "edit"), E("edit", "ok"), E("ok", "refuse", NO), E("ok", "commit", YES), E("commit", "draw")]),

    "ui-click": Diagram(
        "When is a button clicked?",
        "Düğme ne zaman tıklanır?",
        [N("press", 0, 0, "dec", "pointer pressed\non it?", "işaretçi üstünde\nbasıldı mı?"),
         N("own", 1, 0, "step", "It becomes the\nactive widget", "Etkin bileşen\no olur"),
         N("release", 0, 1, "dec", "released on it\nwhile active?", "etkinken üstünde\nbırakıldı mı?"),
         N("key", 0, 2, "dec", "focused and\nPrimary pressed?", "odakta ve Primary\nbasıldı mı?"),
         N("click", 1, 2, "hot", "Clicked", "Tıklandı"),
         N("none", 0, 3, "term", "Nothing", "Bir şey olmaz")],
        [E("press", "own", YES), E("press", "release", NO), E("own", "release", route="vh"), E("release", "click", YES, route="hv"),
         E("release", "key", NO), E("key", "click", YES), E("key", "none", NO)]),

    "tdd": Diagram(
        "The working loop for every change",
        "Her değişiklik için çalışma döngüsü",
        [N("test", 0, 0, "step", "Write behaviour,\nalloc and perf tests", "Davranış, alloc ve\nperf testi yaz"),
         N("red", 0, 1, "dec", "Fail for the\nexpected reason?", "Beklenen nedenle\nkırmızı mı?"),
         N("code", 0, 2, "step", "Smallest\nimplementation", "En küçük\nimplementasyon"),
         N("green", 0, 3, "dec", "All suites\ngreen?", "Tüm testler\nyeşil mi?"),
         N("commit", 0, 4, "term", "Refactor, commit", "Refactor, commit")],
        [E("test", "red"), E("red", "code", YES), E("red", "test", NO, route="right"), E("code", "green"),
         E("green", "code", NO, route="right"), E("green", "commit", YES)]),

    "build": Diagram(
        "BuildScript and its exit codes",
        "BuildScript ve çıkış kodları",
        [N("start", 0, 0, "term", "-executeMethod Build…", "-executeMethod Build…"),
         N("module", 0, 1, "dec", "Platform module\ninstalled?", "Platform modülü\nkurulu mu?"),
         N("two", 1, 1, "term", "exit 2", "çıkış 2"),
         N("scene", 0, 2, "dec", "A scene is\nenabled?", "Etkin sahne\nvar mı?"),
         N("three", 1, 2, "term", "exit 3", "çıkış 3"),
         N("apply", 0, 3, "step", "Apply the profile\nbuild the player", "Profili uygula\nplayer'ı derle"),
         N("ok", 0, 4, "dec", "Build\nsucceeded?", "Build\nbaşarılı mı?"),
         N("one", 1, 4, "term", "exit 1", "çıkış 1"),
         N("zero", 0, 5, "term", "exit 0", "çıkış 0")],
        [E("start", "module"), E("module", "two", NO), E("module", "scene", YES), E("scene", "three", NO),
         E("scene", "apply", YES), E("apply", "ok"), E("ok", "one", NO), E("ok", "zero", YES)]),

    "content": Diagram(
        "From source files to entities",
        "Kaynak dosyalardan entity'lere",
        [N("src", 0, 0, "step", "PNG folders\nscene JSON", "PNG klasörleri\nsahne JSON'u"),
         N("compile", 1, 0, "step", "ContentCompiler\n(editor)", "ContentCompiler\n(editör)"),
         N("out", 2, 0, "step", "texture .png\n.atlas / .scene bytes", "doku .png\n.atlas / .scene bytes"),
         N("provider", 2, 1, "step", "IAssetProvider\nStreamingAssets", "IAssetProvider\nStreamingAssets"),
         N("parse", 1, 1, "step", "Load: verify\nchecksum and structure", "Load: checksum ve\nyapı doğrulaması"),
         N("bind", 0, 1, "hot", "Bind: types, versions,\nsprites, references", "Bind: tip, sürüm,\nsprite, referans"),
         N("make", 0, 2, "term", "Instantiate()", "Instantiate()")],
        _chain("src", "compile", "out", "provider", "parse", "bind", "make")),

    "bind": Diagram(
        "SceneAsset.Bind reports every problem before the world changes",
        "SceneAsset.Bind her sorunu dünya değişmeden bildirir",
        [N("sprites", 0, 0, "dec", "All sprite names\nloaded?", "Sprite adlarının\nhepsi yüklü mü?"),
         N("type", 0, 1, "dec", "Key in schema,\nstore registered?", "Anahtar şemada,\ndepo kayıtlı mı?"),
         N("newer", 0, 2, "dec", "File version\nnewer than code?", "Dosya sürümü\nkoddan yeni mi?"),
         N("up", 0, 3, "step", "Run migrations\none version at a time", "Migrasyonları sürüm\nsürüm uygula"),
         N("size", 0, 4, "dec", "Size matches,\nreferences valid?", "Boyut uyuyor,\nreferans geçerli mi?"),
         N("ok", 0, 5, "term", "SceneTemplate", "SceneTemplate"),
         N("fail", 1.15, 2, "hot", "FlintAssetException\nworld untouched", "FlintAssetException\ndünya dokunulmamış")],
        [E("sprites", "type", YES), E("type", "newer", YES), E("newer", "up", NO), E("up", "size"), E("size", "ok", YES),
         E("sprites", "fail", NO), E("type", "fail", NO), E("newer", "fail", YES),
         E("size", "fail", NO)]),

    "loading": Diagram(
        "Loading without blocking, deterministic once ready",
        "Beklemeden yükleme, hazır olunca deterministik",
        [N("init", 0, 0, "term", "Initialize: start loads", "Initialize: yüklemeyi aç"),
         N("step", 0, 1, "step", "FixedStep", "FixedStep"),
         N("done", 0, 2, "dec", "All requests\ndone?", "İsteklerin hepsi\nbitti mi?"),
         N("wait", 1, 2, "step", "Return: world\nunchanged", "Dön: dünya\ndeğişmez"),
         N("ok", 0, 3, "dec", "All\nsucceeded?", "Hepsi\nbaşarılı mı?"),
         N("throw", 1, 3, "term", "Throw with the error", "Hatayla istisna fırlat"),
         N("build", 0, 4, "hot", "Load, bind,\ninstantiate: ready", "Yükle, bağla,\nyarat: hazır")],
        [E("init", "step"), E("step", "done"), E("done", "wait", NO), E("wait", "step", route="vh"),
         E("done", "ok", YES), E("ok", "throw", NO), E("ok", "build", YES)]),

    "packer": Diagram(
        "Atlas packing: MaxRects, best short side fit",
        "Atlas paketleme: MaxRects, en iyi kısa kenar",
        [N("sort", 0, 0, "step", "Sort rectangles:\nlargest side first", "Dikdörtgenleri sırala:\nbüyük kenar önce"),
         N("size", 0, 1, "step", "Next power of two\natlas, smallest first", "Sıradaki ikinin kuvveti\natlas, küçükten"),
         N("more", 0, 2, "dec", "Rectangle\nleft?", "Dikdörtgen\nkaldı mı?"),
         N("done", 1, 2, "term", "Success", "Başarılı"),
         N("fit", 0, 3, "dec", "Fits a free\narea?", "Boş bir alana\nsığıyor mu?"),
         N("grow", -1, 3, "step", "Give up this\natlas size", "Bu atlas boyutundan\nvazgeç"),
         N("place", 0, 4, "hot", "Place where the short\nleftover is smallest", "Kısa artığın en küçük\nolduğu yere koy"),
         N("split", 0, 5, "step", "Split free areas,\ndrop contained ones", "Boş alanları böl,\niçtekileri at")],
        [E("sort", "size"), E("size", "more"), E("more", "done", NO), E("more", "fit", YES), E("fit", "grow", NO),
         E("grow", "size", route="vh"),
         E("fit", "place", YES), E("place", "split"), E("split", "more", route="left", channel=24)], col_width=250),

    "batching": Diagram(
        "When a new draw call starts",
        "Yeni draw call ne zaman başlar",
        [N("quad", 0, 0, "term", "Next sorted quad", "Sıradaki sıralı quad"),
         N("first", 0, 1, "dec", "First quad of a\n16-bit chunk?", "16 bit chunk'ın\nilk quad'ı mı?"),
         N("page", 0, 2, "dec", "Atlas page\nchanged?", "Atlas sayfası\ndeğişti mi?"),
         N("same", 0, 3, "step", "Extend the batch", "Batch'i uzat"),
         N("new", 1, 2, "hot", "Open a new batch", "Yeni batch aç")],
        [E("quad", "first"), E("first", "new", YES), E("first", "page", NO), E("page", "new", YES), E("page", "same", NO)]),

    "hash": Diagram(
        "World.ComputeHash",
        "World.ComputeHash",
        [N("reg", 0, 0, "step", "Entity generations\nand free list", "Entity nesilleri\nve boş liste"),
         N("stores", 1, 0, "step", "Each store: size,\ncount, entities, data", "Her depo: boyut, sayı,\nentity'ler, veri"),
         N("chain", 2, 0, "hot", "xxHash3, chained\nthrough the seed", "xxHash3, seed ile\nzincirlenir")],
        _chain("reg", "stores", "chain")),
}


def render(name, lang):
    return DIAGRAMS[name].render(name, lang)


def problems():
    return [p for name, diagram in DIAGRAMS.items() for p in diagram.problems(name)]
