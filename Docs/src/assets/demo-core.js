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

  var core = {
    sparseCreate: sparseCreate, sparseIndexOf: sparseIndexOf, sparseAdd: sparseAdd, sparseRemove: sparseRemove,
    timestepCreate: timestepCreate, timestepAdvance: timestepAdvance, timestepAlpha: timestepAlpha,
    radixPasses: radixPasses,
    latchCreate: latchCreate, latchSample: latchSample, latchConsume: latchConsume,
    overlaps: overlaps, prepare: prepare, pixelPerfect: pixelPerfect,
  };
  if (typeof module !== "undefined" && module.exports) module.exports = core;
  else root.FlintDemoCore = core;
})(this);
