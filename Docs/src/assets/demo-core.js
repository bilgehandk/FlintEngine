// The algorithms of the interactive demos, kept apart from the page so that tools/test_demos.js can test them.
// Each one mirrors the C# implementation it illustrates.
(function (root) {
  "use strict";

  // ComponentStore<T>: dense arrays plus a sparse index (dense slot + 1, 0 means absent).
  function sparseCreate(size) {
    var sparse = [];
    for (var i = 0; i < size; i++) sparse.push(0);
    return { sparse: sparse, entities: [], data: [] };
  }
  function sparseIndexOf(set, entity) { return set.sparse[entity] - 1; }
  function sparseAdd(set, entity, value) {
    if (sparseIndexOf(set, entity) >= 0) return false;
    set.entities.push(entity);
    set.data.push(value);
    set.sparse[entity] = set.data.length;
    return true;
  }
  function sparseRemove(set, entity) {
    var dense = sparseIndexOf(set, entity);
    if (dense < 0) return null;
    var last = set.data.length - 1, moved = null;
    if (dense !== last) {
      moved = set.entities[last];
      set.entities[dense] = moved;
      set.data[dense] = set.data[last];
      set.sparse[moved] = dense + 1;
    }
    set.sparse[entity] = 0;
    set.entities.pop();
    set.data.pop();
    return { dense: dense, moved: moved };
  }

  // FixedTimestep.Advance.
  var TOLERANCE = 1e-9;
  function timestepCreate(hz, maxSteps) { return { step: 1 / hz, max: maxSteps, accumulator: 0, tick: 0, dropped: 0 }; }
  function timestepAdvance(t, dt) {
    if (!(dt > 0) || dt === Infinity) dt = 0;
    t.accumulator += dt;
    var due = Math.floor((t.accumulator + TOLERANCE) / t.step);
    t.accumulator = Math.max(0, t.accumulator - due * t.step);
    if (due > t.max) {
      t.dropped += (due - t.max) * t.step;
      due = t.max;
    }
    t.tick += due;
    return due;
  }
  function timestepAlpha(t) { return Math.min(t.accumulator / t.step, 0.999999); }

  // RadixSort.Sort, here with small digits so that every bucket fits on screen.
  function radixPasses(keys, bits, digits) {
    var items = keys.map(function (key, index) { return { key: key, index: index }; });
    var buckets = 1 << bits, passes = [];
    for (var pass = 0; pass < digits; pass++) {
      var shift = pass * bits, counts = [], offsets = [], offset = 0, i, b;
      for (b = 0; b < buckets; b++) counts.push(0);
      for (i = 0; i < items.length; i++) counts[(items[i].key >>> shift) & (buckets - 1)]++;
      // A digit shared by every key cannot change the order.
      var skipped = items.length < 2 || counts[(items[0].key >>> shift) & (buckets - 1)] === items.length;
      var output = items;
      for (b = 0; b < buckets; b++) { offsets.push(offset); offset += counts[b]; }
      if (!skipped) {
        var next = offsets.slice();
        output = new Array(items.length);
        for (i = 0; i < items.length; i++) output[next[(items[i].key >>> shift) & (buckets - 1)]++] = items[i];
      }
      passes.push({ shift: shift, counts: counts, offsets: offsets, skipped: skipped, input: items, output: output });
      items = output;
    }
    return passes;
  }

  // InputLatch for button bit masks.
  function latchCreate() { return { held: 0, pressed: 0, released: 0 }; }
  function latchSample(latch, held, pressed, released) {
    var before = latch.held;
    var frame = { held: held, pressed: (held | (pressed || 0)) & ~before, released: (before | (released || 0)) & ~held };
    latch.held = held;
    latch.pressed |= frame.pressed;
    latch.released |= frame.released;
    return frame;
  }
  function latchConsume(latch) {
    var step = { held: latch.held, pressed: latch.pressed, released: latch.released };
    latch.pressed = latch.released = 0;
    return step;
  }

  // SpriteCulling + sort order: strict overlap, then layer, then Y (higher first), then storage order.
  function overlaps(a, b) { return a.minX < b.maxX && b.minX < a.maxX && a.minY < b.maxY && b.minY < a.maxY; }
  function prepare(sprites, view) {
    var visible = [];
    sprites.forEach(function (s, index) {
      var half = s.size / 2;
      if (overlaps({ minX: s.x - half, maxX: s.x + half, minY: s.y - half, maxY: s.y + half }, view))
        visible.push({ sprite: s, index: index });
    });
    // Sprites without Y sorting stay underneath the sorted ones of the same layer.
    visible.sort(function (a, b) {
      return a.sprite.layer - b.sprite.layer || (a.sprite.ysort ? 1 : 0) - (b.sprite.ysort ? 1 : 0)
        || (a.sprite.ysort ? b.sprite.y - a.sprite.y : 0) || a.index - b.index;
    });
    return visible.map(function (v) { return v.index; });
  }

  // PixelPerfect.Snap.
  function pixelPerfect(centerX, centerY, halfHeight, width, height, ppu) {
    if (!(ppu > 0) || !isFinite(ppu) || !(halfHeight > 0) || width <= 0 || height <= 0)
      return { x: centerX, y: centerY, halfHeight: halfHeight, zoom: null };
    var zoom = Math.max(1, Math.floor(height / (2 * halfHeight * ppu) + 1e-4));
    var scale = zoom * ppu;
    function snap(center, size) { return (Math.round(center * scale - size / 2) + size / 2) / scale; }
    return { x: snap(centerX, width), y: snap(centerY, height), halfHeight: height / 2 / scale, zoom: zoom };
  }

  // AtlasPacker.TryPack: MaxRects, best short side fit, smallest power-of-two atlas first.
  function pack(sizes, padding, maxSide) {
    var area = 0, order = sizes.map(function (_, i) { return i; });
    sizes.forEach(function (s) { area += (s[0] + 2 * padding) * (s[1] + 2 * padding); });
    order.sort(function (a, b) {
      return Math.max(sizes[b][0], sizes[b][1]) - Math.max(sizes[a][0], sizes[a][1])
        || sizes[b][0] * sizes[b][1] - sizes[a][0] * sizes[a][1] || a - b;
    });
    var candidates = [];
    for (var w = 16; w <= maxSide; w *= 2)
      for (var h = 16; h <= maxSide; h *= 2) if (w * h >= area) candidates.push([w, h]);
    candidates.sort(function (a, b) {
      return a[0] * a[1] - b[0] * b[1] || Math.max(a[0], a[1]) - Math.max(b[0], b[1]) || b[0] - a[0];
    });
    for (var c = 0; c < candidates.length; c++) {
      var positions = place(sizes, order, padding, candidates[c]);
      if (positions) return { width: candidates[c][0], height: candidates[c][1], positions: positions };
    }
    return null;
  }
  function place(sizes, order, padding, atlas) {
    var free = [{ x0: 0, y0: 0, x1: atlas[0], y1: atlas[1] }], positions = new Array(sizes.length);
    for (var n = 0; n < order.length; n++) {
      var index = order[n], w = sizes[index][0] + 2 * padding, h = sizes[index][1] + 2 * padding;
      var best = null, score = null;
      free.forEach(function (f) {
        var lx = f.x1 - f.x0 - w, ly = f.y1 - f.y0 - h;
        if (lx < 0 || ly < 0) return;
        var s = [Math.min(lx, ly), Math.max(lx, ly), f.y0, f.x0];
        for (var i = 0; score && i < 4; i++) {
          if (s[i] > score[i]) return;
          if (s[i] < score[i]) break;
          if (i === 3) return;
        }
        best = f;
        score = s;
      });
      if (!best) return null;
      var used = { x0: best.x0, y0: best.y0, x1: best.x0 + w, y1: best.y0 + h };
      positions[index] = [used.x0 + padding, used.y0 + padding];
      free = split(free, used);
    }
    return positions;
  }
  function split(free, used) {
    var result = free.slice();
    for (var i = free.length - 1; i >= 0; i--) {
      var a = result[i];
      if (!(a.x0 < used.x1 && a.y0 < used.y1 && used.x0 < a.x1 && used.y0 < a.y1)) continue;
      result.splice(i, 1);
      if (used.x0 > a.x0) result.push({ x0: a.x0, y0: a.y0, x1: used.x0, y1: a.y1 });
      if (used.x1 < a.x1) result.push({ x0: used.x1, y0: a.y0, x1: a.x1, y1: a.y1 });
      if (used.y0 > a.y0) result.push({ x0: a.x0, y0: a.y0, x1: a.x1, y1: used.y0 });
      if (used.y1 < a.y1) result.push({ x0: a.x0, y0: used.y1, x1: a.x1, y1: a.y1 });
    }
    for (var k = result.length - 1; k >= 0; k--) {
      var inner = result[k];
      var contained = result.some(function (o, j) {
        return j !== k && inner.x0 >= o.x0 && inner.y0 >= o.y0 && inner.x1 <= o.x1 && inner.y1 <= o.y1;
      });
      if (contained) result.splice(k, 1);
    }
    return result;
  }

  // CollisionDetector's grid: bodies are {x, y, hx, hy, circle}; returns contacts and the pairs that were tested.
  function overlapShapes(a, b) {
    var dx = b.x - a.x, dy = b.y - a.y;
    if (!a.circle && !b.circle) return a.hx + b.hx - Math.abs(dx) > 0 && a.hy + b.hy - Math.abs(dy) > 0;
    if (a.circle && b.circle) return dx * dx + dy * dy < (a.hx + b.hx) * (a.hx + b.hx);
    var box = a.circle ? b : a, round = a.circle ? a : b;
    var ox = round.x - box.x, oy = round.y - box.y;
    var px = ox - Math.max(-box.hx, Math.min(box.hx, ox)), py = oy - Math.max(-box.hy, Math.min(box.hy, oy));
    return (px === 0 && py === 0) || px * px + py * py < round.hx * round.hx;
  }
  function broadphase(bodies, cellSize) {
    function half(b) { return { x: b.hx, y: b.circle ? b.hx : b.hy }; }
    if (!cellSize) {
      var sum = 0;
      bodies.forEach(function (b) { var h = half(b); sum += 2 * Math.max(h.x, h.y); });
      cellSize = bodies.length ? 2 * sum / bodies.length : 1;
    }
    function cell(v) { return Math.floor(v / cellSize); }
    var grid = {}, ranges = [], large = [], tested = [], contacts = [];
    bodies.forEach(function (b, i) {
      var h = half(b), r = { x0: cell(b.x - h.x), y0: cell(b.y - h.y), x1: cell(b.x + h.x), y1: cell(b.y + h.y) };
      r.large = (r.x1 - r.x0 + 1) * (r.y1 - r.y0 + 1) > 16;
      ranges.push(r);
      if (r.large) { large.push(i); return; }
      for (var y = r.y0; y <= r.y1; y++)
        for (var x = r.x0; x <= r.x1; x++) (grid[x + "," + y] = grid[x + "," + y] || []).push(i);
    });
    function test(i, j) {
      tested.push([i, j]);
      if (overlapShapes(bodies[i], bodies[j])) contacts.push([i, j]);
    }
    ranges.forEach(function (r, i) {
      if (r.large) { for (var j = i + 1; j < bodies.length; j++) test(i, j); return; }
      for (var y = r.y0; y <= r.y1; y++)
        for (var x = r.x0; x <= r.x1; x++)
          grid[x + "," + y].forEach(function (j) {
            if (j > i && Math.max(r.x0, ranges[j].x0) === x && Math.max(r.y0, ranges[j].y0) === y) test(i, j);
          });
      large.forEach(function (j) { if (j > i) test(i, j); });
    });
    return { cellSize: cellSize, contacts: contacts, tested: tested, large: large };
  }

  // TilemapView.Move with the origin at zero and tiles of size one; solid(x, y) is false outside the map.
  function tileMove(solid, width, height, center, half, delta) {
    var position = [center[0], center[1]], size = [width, height], hits = [], slack = 1e-4;
    for (var axis = 0; axis < 2; axis++) {
      var d = delta[axis], other = 1 - axis;
      if (d === 0 || !isFinite(d)) continue;
      var first = Math.max(Math.floor(position[other] - half[other] + slack), 0);
      var last = Math.min(Math.ceil(position[other] + half[other] - slack) - 1, size[other] - 1);
      var forward = d > 0 ? 1 : -1, edge = position[axis] + forward * half[axis], reach = edge + d;
      var from = forward > 0 ? Math.max(Math.ceil(edge - slack), 0) : Math.min(Math.floor(edge + slack) - 1, size[axis] - 1);
      var to = forward > 0 ? Math.min(Math.ceil(reach - slack) - 1, size[axis] - 1) : Math.max(Math.floor(reach + slack), 0);
      var blocked = false;
      for (var line = from; !blocked && first <= last && (to - line) * forward >= 0; line += forward)
        for (var across = first; across <= last && !blocked; across++)
          if (solid(axis === 0 ? line : across, axis === 0 ? across : line)) {
            position[axis] = (forward > 0 ? line : line + 1) - forward * half[axis];
            hits.push(axis === 0 ? (forward > 0 ? "right" : "left") : (forward > 0 ? "up" : "down"));
            blocked = true;
          }
      if (!blocked) position[axis] += d;
    }
    return { position: position, hits: hits };
  }

  // AnimateSpritesJob for one animation: frames are durations; returns the new time, the frame and the finished flag.
  function animate(durations, loop, time, speed, delta) {
    var length = durations.reduce(function (a, b) { return a + b; }, 0);
    var next = time + delta * speed, finished = false;
    if (!isFinite(next)) next = 0;
    if (loop) {
      if (next >= length || next < 0) {
        next -= length * Math.floor(next / length);
        if (!(next >= 0 && next < length)) next = 0;
      }
    } else {
      next = Math.min(Math.max(next, 0), length);
      finished = (speed > 0 && next >= length) || (speed < 0 && next <= 0);
    }
    var frame = 0, end = 0;
    for (var i = 0; i < durations.length - 1; i++) { end += durations[i]; if (end <= next) frame = i + 1; }
    return { time: next, frame: frame, finished: finished };
  }

  // VoicePool.Acquire: voices are {end, priority, order}.
  function voicePool(count) {
    var voices = [];
    for (var i = 0; i < count; i++) voices.push({ end: -Infinity, priority: 0, order: 0 });
    return { voices: voices, sequence: 0 };
  }
  function acquire(pool, priority, now, length) {
    var chosen = -1, v = pool.voices;
    for (var i = 0; i < v.length; i++) {
      if (now >= v[i].end) { chosen = i; break; }
      if (chosen < 0 || v[i].priority < v[chosen].priority || (v[i].priority === v[chosen].priority && v[i].order < v[chosen].order)) chosen = i;
    }
    if (now < v[chosen].end && v[chosen].priority > priority) return -1;
    v[chosen] = { end: now + length, priority: priority, order: ++pool.sequence };
    return chosen;
  }

  // Easing.Apply.
  var EASES = ["Linear", "QuadIn", "QuadOut", "QuadInOut", "CubicOut", "SineInOut", "BackOut"];
  function ease(name, t) {
    t = t > 0 ? Math.min(t, 1) : 0;
    var back = t - 1, k = 1.70158;
    if (name === "QuadIn") return t * t;
    if (name === "QuadOut") return t * (2 - t);
    if (name === "QuadInOut") return t < 0.5 ? 2 * t * t : 1 - 2 * back * back;
    if (name === "CubicOut") return 1 + back * back * back;
    if (name === "SineInOut") return 0.5 - 0.5 * Math.cos(Math.PI * t);
    if (name === "BackOut") return 1 + (k + 1) * back * back * back + k * back * back;
    return t;
  }

  var core = {
    EASES: EASES, ease: ease,
    animate: animate, voicePool: voicePool, acquire: acquire,
    broadphase: broadphase, overlapShapes: overlapShapes, tileMove: tileMove,
    pack: pack,
    sparseCreate: sparseCreate, sparseIndexOf: sparseIndexOf, sparseAdd: sparseAdd, sparseRemove: sparseRemove,
    timestepCreate: timestepCreate, timestepAdvance: timestepAdvance, timestepAlpha: timestepAlpha,
    radixPasses: radixPasses,
    latchCreate: latchCreate, latchSample: latchSample, latchConsume: latchConsume,
    overlaps: overlaps, prepare: prepare, pixelPerfect: pixelPerfect,
  };
  if (typeof module !== "undefined" && module.exports) module.exports = core;
  else root.FlintDemoCore = core;
})(this);
