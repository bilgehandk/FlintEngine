// Interactive demonstrations. The algorithms live in demo-core.js; this file only draws them.
(function () {
  "use strict";
  var core = window.FlintDemoCore;
  var lang = document.documentElement.lang === "tr" ? "tr" : "en";
  var demos = {};
  function register(name, build) { demos[name] = build; }
  function t(en, tr) { return lang === "tr" ? tr : en; }

  function el(parent, tag, text, className) {
    var node = document.createElement(tag);
    if (text !== undefined && text !== null) node.textContent = text;
    if (className) node.className = className;
    parent.appendChild(node);
    return node;
  }
  function button(parent, text, action, primary) {
    var node = el(parent, "button", text, primary ? "primary" : null);
    node.type = "button";
    node.addEventListener("click", action);
    return node;
  }
  function row(parent, title) {
    var node = el(parent, "div", null, "row");
    el(node, "b", title);
    return node;
  }
  function cells(parent, title, values, highlight) {
    var node = row(parent, title);
    values.forEach(function (value, i) { el(node, "span", value, "cell" + (highlight && highlight(i) ? " on" : "")); });
    if (!values.length) el(node, "span", "∅", "cell off");
  }
  function slider(parent, text, min, max, step, value, changed) {
    var label = el(parent, "label", text);
    var input = el(label, "input");
    input.type = "range";
    input.min = min; input.max = max; input.step = step; input.value = value;
    var shown = el(label, "span", value);
    input.addEventListener("input", function () { shown.textContent = input.value; changed(Number(input.value)); });
    return input;
  }

  register("sparse-set", function (box) {
    var set, touched, message;
    var controls = el(box, "div", null, "controls");
    var view = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    var SIZE = 8;
    function reset() {
      set = core.sparseCreate(SIZE);
      [2, 5, 0, 6].forEach(function (e) { core.sparseAdd(set, e, "v" + e); });
      touched = [];
      message = t("Click an entity to add or remove its component.", "Component eklemek ya da silmek için bir entity'ye tıklayın.");
    }
    el(controls, "span", t("Entity:", "Entity:"));
    for (var e = 0; e < SIZE; e++) (function (entity) {
      button(controls, String(entity), function () {
        if (core.sparseIndexOf(set, entity) < 0) {
          core.sparseAdd(set, entity, "v" + entity);
          touched = [set.data.length - 1];
          message = t("Add " + entity + ": appended at dense slot " + touched[0] + ".",
            entity + " eklendi: yoğun dizinin " + touched[0] + ". slotuna.");
        } else {
          var result = core.sparseRemove(set, entity);
          touched = result.moved === null ? [] : [result.dense];
          message = result.moved === null
            ? t("Remove " + entity + ": it was last, nothing moved.", entity + " silindi: sondaydı, hiçbir şey taşınmadı.")
            : t("Remove " + entity + ": entity " + result.moved + " moved into slot " + result.dense + ".",
              entity + " silindi: " + result.moved + " numaralı entity " + result.dense + ". slota taşındı.");
        }
        draw();
      });
    })(e);
    button(controls, t("Reset", "Sıfırla"), function () { reset(); draw(); });
    function draw() {
      view.textContent = "";
      cells(view, t("entity index", "entity index"), set.sparse.map(function (_, i) { return i; }));
      cells(view, "sparse", set.sparse.map(function (v) { return v === 0 ? "·" : v - 1; }),
        function (i) { return set.sparse[i] > 0; });
      cells(view, t("dense slot", "yoğun slot"), set.data.map(function (_, i) { return i; }));
      cells(view, "entities", set.entities, function (i) { return touched.indexOf(i) >= 0; });
      cells(view, "data", set.data, function (i) { return touched.indexOf(i) >= 0; });
      status.textContent = message;
    }
    reset(); draw();
  });

  register("timestep", function (box) {
    var state, frame = 22;
    var controls = el(box, "div", null, "controls");
    slider(controls, t("Frame time (ms)", "Kare süresi (ms)"), 1, 150, 1, frame, function (v) { frame = v; });
    button(controls, t("Next frame", "Sonraki kare"), function () { advance(); }, true);
    button(controls, t("Reset", "Sıfırla"), function () { reset(); });
    var meter = row(box, "accumulator");
    var bar = el(meter, "div", null, "bar");
    var fill = el(bar, "i");
    var history = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    var steps = [];
    function reset() { state = core.timestepCreate(60, 5); steps = []; draw(null); }
    function advance() {
      var due = core.timestepAdvance(state, frame / 1000);
      steps.push(due);
      if (steps.length > 14) steps.shift();
      draw(due);
    }
    function draw(due) {
      var alpha = core.timestepAlpha(state);
      fill.style.width = (alpha * 100).toFixed(1) + "%";
      history.textContent = "";
      cells(history, t("steps per frame", "karedeki adım"), steps, function (i) { return i === steps.length - 1; });
      status.textContent = (due === null ? t("60 Hz: one step is 16.7 ms. ", "60 Hz: bir adım 16,7 ms. ")
        : t("Ran " + due + " step(s). ", due + " adım koştu. "))
        + "tick = " + state.tick + ", alpha = " + alpha.toFixed(2)
        + ", " + t("dropped = ", "atılan = ") + (state.dropped * 1000).toFixed(1) + " ms";
    }
    reset();
  });

  register("radix", function (box) {
    var passes, at;
    var controls = el(box, "div", null, "controls");
    button(controls, t("Next pass", "Sonraki geçiş"), function () { at = Math.min(at + 1, passes.length - 1); draw(); }, true);
    button(controls, t("Previous", "Önceki"), function () { at = Math.max(at - 1, 0); draw(); });
    button(controls, t("New keys", "Yeni anahtarlar"), function () { shuffle(); });
    var view = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    function hex(key) { return (key < 16 ? "0" : "") + key.toString(16).toUpperCase(); }
    function shuffle() {
      var keys = [];
      for (var i = 0; i < 9; i++) keys.push(Math.floor(Math.random() * 4) * 16 + Math.floor(Math.random() * 6));
      passes = core.radixPasses(keys, 4, 2);
      at = 0;
      draw();
    }
    function draw() {
      var pass = passes[at];
      var digit = function (key) { return (key >>> pass.shift) & 15; };
      view.textContent = "";
      cells(view, t("input", "girdi"), pass.input.map(function (i) { return hex(i.key); }));
      var used = pass.counts.map(function (c, b) { return b; }).filter(function (b) { return pass.counts[b] > 0; });
      cells(view, t("digit", "basamak"), used.map(function (b) { return b.toString(16).toUpperCase(); }));
      cells(view, t("count", "sayı"), used.map(function (b) { return pass.counts[b]; }));
      cells(view, t("start offset", "başlangıç"), used.map(function (b) { return pass.offsets[b]; }));
      cells(view, t("output", "çıktı"), pass.output.map(function (i) { return hex(i.key); }),
        function (i) { return !pass.skipped && i > 0 && digit(pass.output[i].key) === digit(pass.output[i - 1].key); });
      status.textContent = t("Pass ", "Geçiş ") + (at + 1) + "/" + passes.length + ": "
        + (at === 0 ? t("low digit", "düşük basamak") : t("high digit", "yüksek basamak"))
        + (pass.skipped ? t(". Every key shares it, so the pass is skipped.", ". Tüm anahtarlarda aynı, geçiş atlanır.")
          : t(". Equal digits keep their previous order.", ". Eşit basamaklar önceki sırasını korur."));
    }
    shuffle();
  });

  register("input-latch", function (box) {
    var latch, down = false, log;
    var controls = el(box, "div", null, "controls");
    var hold = button(controls, "", function () { down = !down; label(); });
    var tapped = false;
    button(controls, t("Tap between polls", "İki poll arasında dokun"), function () { tapped = true; message(t("The next poll will report a tap.", "Sonraki poll bir dokunuş bildirecek.")); });
    [0, 1, 3].forEach(function (count) {
      button(controls, t("Frame with " + count + " step(s)", count + " adımlı kare"), function () { run(count); }, true);
    });
    button(controls, t("Reset", "Sıfırla"), function () { reset(); });
    var view = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    function label() { hold.textContent = down ? t("Button: held (click to release)", "Tuş: basılı (bırakmak için tıkla)") : t("Button: up (click to hold)", "Tuş: serbest (basmak için tıkla)"); }
    function message(text) { status.textContent = text; }
    function describe(state) {
      var parts = [];
      if (state.pressed) parts.push("pressed");
      if (state.released) parts.push("released");
      if (state.held) parts.push("held");
      return parts.join(" + ") || "—";
    }
    function reset() { latch = core.latchCreate(); down = false; tapped = false; log = []; label(); draw(); }
    function run(count) {
      var frame = core.latchSample(latch, down ? 1 : 0, tapped && !down ? 1 : 0, tapped && !down ? 1 : 0);
      tapped = false;
      var steps = [];
      for (var i = 0; i < count; i++) steps.push(describe(core.latchConsume(latch)));
      log.push({ frame: describe(frame), steps: steps, waiting: latch.pressed || latch.released ? describe({ pressed: latch.pressed, released: latch.released }) : "—" });
      if (log.length > 6) log.shift();
      draw();
    }
    function draw() {
      view.textContent = "";
      log.forEach(function (entry, i) {
        cells(view, t("frame sees ", "kare görür ") + "[" + entry.frame + "]",
          entry.steps.map(function (s, k) { return t("step ", "adım ") + (k + 1) + ": " + s; })
            .concat([t("waiting: ", "bekleyen: ") + entry.waiting]),
          function () { return i === log.length - 1; });
      });
      message(log.length ? t("A press appears in exactly one step, even if some frames run none.", "Bir basış, bazı karelerde adım koşmasa da tam bir adımda görünür.")
        : t("Hold or tap the button, then run frames.", "Tuşu basılı tutun ya da dokunun, sonra kare koşturun."));
    }
    reset();
  });

  register("culling", function (box) {
    var NS = "http://www.w3.org/2000/svg";
    var sprites = [
      { x: -13, y: 3, size: 3, layer: 0, ysort: true }, { x: -7, y: -2, size: 3, layer: 0, ysort: true },
      { x: -5.5, y: 0.2, size: 3, layer: 0, ysort: true }, { x: -1, y: 4, size: 2, layer: 1, ysort: false },
      { x: 2, y: -3, size: 4, layer: 0, ysort: false }, { x: 6, y: 1, size: 3, layer: 0, ysort: true },
      { x: 7.5, y: -0.8, size: 3, layer: 0, ysort: true }, { x: 13, y: -3, size: 2, layer: 1, ysort: false },
    ];
    var center = 0;
    var controls = el(box, "div", null, "controls");
    slider(controls, t("Camera x", "Kamera x"), -12, 12, 0.5, 0, function (v) { center = v; draw(); });
    var holder = el(box, "div");
    var order = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    function shape(parent, name, attributes) {
      var node = document.createElementNS(NS, name);
      Object.keys(attributes).forEach(function (k) { node.setAttribute(k, attributes[k]); });
      parent.appendChild(node);
      return node;
    }
    function draw() {
      var view = { minX: center - 8, maxX: center + 8, minY: -5, maxY: 5 };
      var visible = core.prepare(sprites, view);
      holder.textContent = "";
      var svg = shape(holder, "svg", { viewBox: "-22 -8 44 16", role: "img", "aria-label": t("Sprites and the camera rectangle", "Sprite'lar ve kamera dikdörtgeni") });
      var drawn = visible.concat(sprites.map(function (_, i) { return i; }).filter(function (i) { return visible.indexOf(i) < 0; }));
      // Visible sprites are painted in draw order, so later ones cover earlier ones as in the engine.
      drawn.forEach(function (i) {
        var s = sprites[i], on = visible.indexOf(i) >= 0;
        shape(svg, "rect", { x: s.x - s.size / 2, y: -s.y - s.size / 2, width: s.size, height: s.size, rx: 0.3, "class": on ? "box hot" : "box", "stroke-width": 0.1, style: "stroke-width:.12;opacity:" + (on ? 1 : 0.4) });
        var text = shape(svg, "text", { x: s.x, y: -s.y + 0.4, "text-anchor": "middle", style: "font-size:1.2px" });
        text.textContent = i;
      });
      shape(svg, "rect", { x: view.minX, y: -view.maxY, width: 16, height: 10, fill: "none", style: "stroke:var(--accent);stroke-width:.2;stroke-dasharray:.6 .4" });
      order.textContent = "";
      cells(order, t("draw order", "çizim sırası"), visible);
      cells(order, t("layer", "katman"), visible.map(function (i) { return sprites[i].layer; }));
      cells(order, "Y sort", visible.map(function (i) { return sprites[i].ysort ? t("yes", "evet") : "—"; }));
      status.textContent = visible.length + "/" + sprites.length + t(" sprites visible. Only visible ones are sorted and written.", " sprite görünür. Yalnızca görünenler sıralanıp yazılır.");
    }
    draw();
  });

  register("pixel-perfect", function (box) {
    var half = 5, ppu = 16, height = 1080;
    var controls = el(box, "div", null, "controls");
    slider(controls, t("Requested half height", "İstenen yarım yükseklik"), 1, 20, 0.25, half, function (v) { half = v; draw(); });
    slider(controls, t("Screen height (px)", "Ekran yüksekliği (px)"), 180, 2160, 20, height, function (v) { height = v; draw(); });
    slider(controls, "PPU", 8, 64, 8, ppu, function (v) { ppu = v; draw(); });
    var view = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    function draw() {
      var width = Math.round(height * 16 / 9);
      var result = core.pixelPerfect(0.013, 0.027, half, width, height, ppu);
      view.textContent = "";
      cells(view, t("wanted zoom", "istenen zoom"), [(height / (2 * half * ppu)).toFixed(3)]);
      cells(view, t("integer zoom", "tam sayı zoom"), [result.zoom + "×"], function () { return true; });
      cells(view, t("half height", "yarım yükseklik"), [result.halfHeight.toFixed(4)]);
      cells(view, t("snapped center", "yuvarlanan merkez"), [result.x.toFixed(5), result.y.toFixed(5)]);
      status.textContent = t("One art pixel covers " + result.zoom + " screen pixels; the visible height is " + (2 * result.halfHeight).toFixed(2) + " units.",
        "Bir sanat pikseli " + result.zoom + " ekran pikseli kaplar; görünen yükseklik " + (2 * result.halfHeight).toFixed(2) + " birim.");
    }
    draw();
  });

  register("atlas-packer", function (box) {
    var NS = "http://www.w3.org/2000/svg";
    var sizes, padding = 2;
    var controls = el(box, "div", null, "controls");
    button(controls, t("Add a sprite", "Sprite ekle"), function () { add(1); draw(); }, true);
    button(controls, t("Add 10", "10 ekle"), function () { add(10); draw(); });
    button(controls, t("Reset", "Sıfırla"), function () { reset(); draw(); });
    slider(controls, "padding", 0, 8, 1, padding, function (v) { padding = v; draw(); });
    var holder = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    function side() { return [8, 16, 16, 24, 32, 32, 48, 64][Math.floor(Math.random() * 8)]; }
    function add(count) { for (var i = 0; i < count && sizes.length < 80; i++) sizes.push([side(), side()]); }
    function reset() { sizes = [[64, 64], [32, 48], [48, 16], [16, 16], [32, 32]]; }
    function draw() {
      var result = core.pack(sizes, padding, 1024);
      holder.textContent = "";
      if (!result) { status.textContent = t("They do not fit into 1024 × 1024.", "1024 × 1024'e sığmıyor."); return; }
      var svg = document.createElementNS(NS, "svg");
      svg.setAttribute("viewBox", "-1 -1 " + (result.width + 2) + " " + (result.height + 2));
      svg.setAttribute("style", "max-height:340px;margin:0 auto");
      svg.setAttribute("role", "img");
      svg.setAttribute("aria-label", t("Packed atlas", "Paketlenmiş atlas"));
      function rect(x, y, w, h, style) {
        var r = document.createElementNS(NS, "rect");
        r.setAttribute("x", x); r.setAttribute("y", y); r.setAttribute("width", w); r.setAttribute("height", h);
        r.setAttribute("style", style);
        svg.appendChild(r);
      }
      rect(0, 0, result.width, result.height, "fill:var(--bg);stroke:var(--muted)");
      var used = 0;
      sizes.forEach(function (s, i) {
        var x = result.positions[i][0], y = result.positions[i][1];
        used += s[0] * s[1];
        // The atlas origin is the lower left corner, as for texture coordinates.
        if (padding) rect(x - padding, result.height - y - s[1] - padding, s[0] + 2 * padding, s[1] + 2 * padding, "fill:var(--accent);opacity:.18");
        rect(x, result.height - y - s[1], s[0], s[1], "fill:var(--accent-soft);stroke:var(--accent);stroke-width:.8");
      });
      holder.appendChild(svg);
      status.textContent = sizes.length + t(" sprites in ", " sprite, atlas ") + result.width + " × " + result.height + ", "
        + Math.round(100 * used / (result.width * result.height)) + t("% of the pixels used.", "% doluluk.");
    }
    reset(); draw();
  });

  var SVG = "http://www.w3.org/2000/svg";
  function drawing(parent, width, height, label) {
    var svg = document.createElementNS(SVG, "svg");
    svg.setAttribute("viewBox", "0 0 " + width + " " + height);
    svg.setAttribute("style", "max-height:340px;margin:0 auto");
    svg.setAttribute("role", "img");
    svg.setAttribute("aria-label", label);
    parent.appendChild(svg);
    return function (tag, attributes) {
      var node = document.createElementNS(SVG, tag);
      Object.keys(attributes).forEach(function (key) { node.setAttribute(key, attributes[key]); });
      svg.appendChild(node);
      return node;
    };
  }

  register("broadphase", function (box) {
    var bodies, cell = 0, WIDTH = 40, HEIGHT = 24;
    var controls = el(box, "div", null, "controls");
    button(controls, t("New bodies", "Yeni gövdeler"), function () { scatter(); draw(); }, true);
    button(controls, t("Add a giant", "Dev ekle"), function () { bodies.push({ x: 20, y: 12, hx: 11, hy: 6, circle: false }); draw(); });
    slider(controls, t("Cell size (0 = automatic)", "Hücre boyutu (0 = otomatik)"), 0, 12, 0.5, cell, function (v) { cell = v; draw(); });
    var holder = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    function scatter() {
      bodies = [];
      for (var i = 0; i < 40; i++)
        bodies.push({ x: 1 + Math.random() * (WIDTH - 2), y: 1 + Math.random() * (HEIGHT - 2),
          hx: 0.4 + Math.random(), hy: 0.4 + Math.random(), circle: i % 2 === 0 });
    }
    function draw() {
      var result = core.broadphase(bodies, cell);
      var touching = {};
      result.contacts.forEach(function (p) { touching[p[0]] = touching[p[1]] = true; });
      holder.textContent = "";
      var add = drawing(holder, WIDTH, HEIGHT, t("Bodies on the grid", "Izgaradaki gövdeler"));
      add("rect", { x: 0, y: 0, width: WIDTH, height: HEIGHT, style: "fill:var(--bg)" });
      for (var x = 0; x <= WIDTH; x += result.cellSize) add("line", { x1: x, x2: x, y1: 0, y2: HEIGHT, style: "stroke:var(--muted);stroke-width:.04" });
      for (var y = 0; y <= HEIGHT; y += result.cellSize) add("line", { x1: 0, x2: WIDTH, y1: HEIGHT - y, y2: HEIGHT - y, style: "stroke:var(--muted);stroke-width:.04" });
      bodies.forEach(function (b, i) {
        var style = (touching[i] ? "fill:var(--accent-soft);stroke:var(--accent)" : "fill:none;stroke:var(--muted)")
          + ";stroke-width:.12" + (result.large.indexOf(i) >= 0 ? ";stroke-dasharray:.5 .3;fill-opacity:.4" : "");
        if (b.circle) add("circle", { cx: b.x, cy: HEIGHT - b.y, r: b.hx, style: style });
        else add("rect", { x: b.x - b.hx, y: HEIGHT - b.y - b.hy, width: 2 * b.hx, height: 2 * b.hy, style: style });
      });
      var all = bodies.length * (bodies.length - 1) / 2;
      status.textContent = bodies.length + t(" bodies: ", " gövde: ") + result.tested.length + t(" pairs tested instead of ", " çift test edildi, ızgarasız ")
        + all + t("", " olurdu") + ", " + result.contacts.length + t(" contacts", " temas") + t(", cell ", ", hücre ") + result.cellSize.toFixed(1)
        + (result.large.length ? t(", dashed: outside the grid", ", kesikli: ızgara dışında") : "") + ".";
    }
    scatter(); draw();
  });

  register("tile-move", function (box) {
    var WIDTH = 16, HEIGHT = 9, tiles, position, half = [0.4, 0.4], reach = 1;
    var controls = el(box, "div", null, "controls");
    [["←", -1, 0], ["→", 1, 0], ["↑", 0, 1], ["↓", 0, -1], ["↗", 1, 1], ["↘", 1, -1]].forEach(function (m) {
      button(controls, m[0], function () { step(m[1] * reach, m[2] * reach); });
    });
    slider(controls, t("Distance per move", "Hamle başına mesafe"), 0.25, 12, 0.25, reach, function (v) { reach = v; });
    button(controls, t("Reset", "Sıfırla"), function () { reset(); draw([]); });
    var holder = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    function reset() {
      tiles = {};
      for (var x = 0; x < WIDTH; x++) tiles[x + ",0"] = tiles[x + "," + (HEIGHT - 1)] = true;
      for (var y = 0; y < HEIGHT; y++) tiles["0," + y] = tiles[(WIDTH - 1) + "," + y] = true;
      ["5,1", "5,2", "5,3", "9,5", "10,5", "11,5", "12,2"].forEach(function (k) { tiles[k] = true; });
      position = [2.5, 2.5];
    }
    function solid(x, y) { return !!tiles[x + "," + y]; }
    function step(dx, dy) {
      var result = core.tileMove(solid, WIDTH, HEIGHT, position, half, [dx, dy]);
      position = result.position;
      draw(result.hits);
    }
    function draw(hits) {
      holder.textContent = "";
      var add = drawing(holder, WIDTH, HEIGHT, t("A box in a tile level", "Tile seviyesinde bir kutu"));
      for (var y = 0; y < HEIGHT; y++)
        for (var x = 0; x < WIDTH; x++) (function (x, y) {
          var tile = add("rect", { x: x + 0.02, y: HEIGHT - y - 0.98, width: 0.96, height: 0.96,
            style: "cursor:pointer;fill:" + (solid(x, y) ? "var(--muted)" : "var(--bg)") });
          tile.addEventListener("click", function () { tiles[x + "," + y] = !tiles[x + "," + y]; draw([]); });
        })(x, y);
      add("rect", { x: position[0] - half[0], y: HEIGHT - position[1] - half[1], width: 2 * half[0], height: 2 * half[1],
        style: "fill:var(--accent)" });
      var names = { left: t("left", "sol"), right: t("right", "sağ"), up: t("top", "üst"), down: t("bottom", "alt") };
      status.textContent = "x = " + position[0].toFixed(2) + ", y = " + position[1].toFixed(2) + ". "
        + (hits.length ? t("Blocked: ", "Engellenen taraf: ") + hits.map(function (h) { return names[h]; }).join(", ")
          : t("Click a tile to change it.", "Değiştirmek için bir tile'a tıklayın."));
    }
    reset(); draw([]);
  });

  register("animation", function (box) {
    var durations = [0.1, 0.2, 0.1, 0.15], loop = true, speed = 1, state = { time: 0, frame: 0, finished: false };
    var controls = el(box, "div", null, "controls");
    button(controls, t("Step 50 ms", "50 ms ilerlet"), function () { step(); }, true);
    var mode = button(controls, "", function () { loop = !loop; step(0); });
    slider(controls, t("Speed", "Hız"), -2, 2, 0.25, speed, function (v) { speed = v; });
    button(controls, t("Reset", "Sıfırla"), function () { state = { time: 0, frame: 0, finished: false }; draw(); });
    var view = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    function step(delta) {
      state = core.animate(durations, loop, state.time, speed, delta === 0 ? 0 : 0.05);
      draw();
    }
    function draw() {
      mode.textContent = loop ? t("Looping", "Döngülü") : t("Once", "Bir kez");
      view.textContent = "";
      cells(view, t("frame", "kare"), durations.map(function (_, i) { return i; }), function (i) { return i === state.frame; });
      cells(view, "ms", durations.map(function (d) { return Math.round(d * 1000); }), function (i) { return i === state.frame; });
      status.textContent = t("time = ", "zaman = ") + state.time.toFixed(3) + " s" + (state.finished ? ", Finished" : "");
    }
    draw();
  });

  register("voices", function (box) {
    var pool, now, message;
    var controls = el(box, "div", null, "controls");
    [[0, t("Footstep (priority 0)", "Adım (öncelik 0)")], [1, t("Shot (priority 1)", "Atış (öncelik 1)")],
      [5, t("Alarm (priority 5)", "Alarm (öncelik 5)")]].forEach(function (kind) {
      button(controls, kind[1], function () {
        var voice = core.acquire(pool, kind[0], now, 3);
        message = voice < 0 ? t("Dropped: every voice plays something more important.", "Düşürüldü: bütün kanallar daha önemli bir şey çalıyor.")
          : t("Voice ", "Kanal ") + voice;
        draw();
      });
    });
    button(controls, t("Wait 1 s", "1 sn bekle"), function () { now += 1; message = ""; draw(); }, true);
    button(controls, t("Reset", "Sıfırla"), function () { reset(); draw(); });
    var view = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    function reset() { pool = core.voicePool(3); now = 0; message = t("Each sound lasts 3 s.", "Her ses 3 sn sürer."); }
    function draw() {
      view.textContent = "";
      var busy = function (i) { return pool.voices[i].end > now; };
      cells(view, t("voice", "kanal"), pool.voices.map(function (_, i) { return i; }), busy);
      cells(view, t("priority", "öncelik"), pool.voices.map(function (v) { return v.end > now ? v.priority : "·"; }), busy);
      cells(view, t("seconds left", "kalan sn"), pool.voices.map(function (v) { return v.end > now ? v.end - now : "·"; }), busy);
      status.textContent = message;
    }
    reset(); draw();
  });

  register("easing", function (box) {
    var name = "BackOut", at = 0.5;
    var controls = el(box, "div", null, "controls");
    core.EASES.forEach(function (ease) { button(controls, ease, function () { name = ease; draw(); }); });
    slider(controls, t("Time", "Zaman"), 0, 1, 0.01, at, function (v) { at = v; draw(); });
    var holder = el(box, "div");
    var status = el(box, "p", null, "status");
    status.setAttribute("aria-live", "polite");
    function draw() {
      holder.textContent = "";
      var add = drawing(holder, 120, 80, t("Easing curve", "Yumuşatma eğrisi"));
      function x(t) { return 10 + t * 100; }
      function y(v) { return 65 - v * 50; }
      [0, 1].forEach(function (v) { add("line", { x1: 10, x2: 110, y1: y(v), y2: y(v), style: "stroke:var(--muted);stroke-width:.3" }); });
      var points = [];
      for (var i = 0; i <= 60; i++) points.push(x(i / 60) + "," + y(core.ease(name, i / 60)));
      add("polyline", { points: points.join(" "), style: "fill:none;stroke:var(--accent);stroke-width:1" });
      var value = core.ease(name, at);
      add("circle", { cx: x(at), cy: y(value), r: 2, style: "fill:var(--accent)" });
      add("rect", { x: x(Math.max(Math.min(value, 1.1), 0)) - 3, y: 71, width: 6, height: 6, style: "fill:var(--accent-soft);stroke:var(--accent);stroke-width:.4" });
      status.textContent = name + "(" + at.toFixed(2) + ") = " + value.toFixed(3);
    }
    draw();
  });

  document.querySelectorAll(".demo[data-demo]").forEach(function (box) {
    var build = demos[box.getAttribute("data-demo")];
    if (!build) return;
    box.textContent = "";
    build(box);
  });
})();
