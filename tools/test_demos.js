#!/usr/bin/env node
// Checks the interactive documentation demos against the same cases as the C# tests.
"use strict";
const assert = require("assert");
const core = require("../Docs/src/assets/demo-core.js");

let passed = 0;
function test(name, body) {
  try { body(); passed++; } catch (error) { console.error("FAIL " + name + ": " + error.message); process.exitCode = 1; }
}
let state = 12345;
function random(max) { state = (state * 1103515245 + 12345) % 2147483648; return (state >>> 8) % max; }

test("sparse set matches a map oracle", () => {
  const set = core.sparseCreate(16), oracle = new Map();
  for (let i = 0; i < 5000; i++) {
    const entity = random(16);
    if (random(2)) {
      assert.strictEqual(core.sparseAdd(set, entity, i), !oracle.has(entity));
      if (!oracle.has(entity)) oracle.set(entity, i);
    } else assert.strictEqual(core.sparseRemove(set, entity) !== null, oracle.delete(entity));
    assert.strictEqual(set.data.length, oracle.size);
    for (const [key, value] of oracle) assert.strictEqual(set.data[core.sparseIndexOf(set, key)], value);
    set.entities.forEach((e, dense) => assert.strictEqual(set.sparse[e], dense + 1));
  }
});

test("timestep: 2.5 steps give two steps and alpha one half", () => {
  const t = core.timestepCreate(60, 5);
  assert.strictEqual(core.timestepAdvance(t, 2.5 / 60), 2);
  assert.ok(Math.abs(core.timestepAlpha(t) - 0.5) < 1e-9);
});

test("timestep: exact frames always give exactly one step", () => {
  const t = core.timestepCreate(60, 5);
  for (let i = 0; i < 10000; i++) assert.strictEqual(core.timestepAdvance(t, 1 / 60), 1);
});

test("timestep: long frames are capped and the excess dropped", () => {
  const t = core.timestepCreate(60, 5);
  assert.strictEqual(core.timestepAdvance(t, 1), 5);
  assert.ok(Math.abs(t.dropped - 55 / 60) < 1e-9);
  [-1, NaN, Infinity].forEach((dt) => assert.strictEqual(core.timestepAdvance(t, dt), 0));
});

test("radix sort is stable and sorted", () => {
  for (let run = 0; run < 200; run++) {
    const keys = Array.from({ length: random(20) }, () => random(256));
    const passes = core.radixPasses(keys, 4, 2);
    const result = passes[passes.length - 1].output.map((item) => item.index);
    const expected = keys.map((_, i) => i).sort((a, b) => keys[a] - keys[b] || a - b);
    assert.deepStrictEqual(result, expected, keys.join(","));
  }
});

test("radix sort skips a digit shared by all keys", () => {
  assert.strictEqual(core.radixPasses([0x31, 0x32, 0x30], 4, 2)[1].skipped, true);
});

test("latch: every press reaches exactly one step", () => {
  const latch = core.latchCreate();
  let previous = 0, pending = 0;
  for (let frame = 0; frame < 3000; frame++) {
    const held = random(8);
    core.latchSample(latch, held);
    pending |= held & ~previous;
    previous = held;
    for (let i = random(3); i > 0; i--) {
      assert.strictEqual(core.latchConsume(latch).pressed, pending);
      pending = 0;
    }
  }
});

test("latch: a tap that is never held still arrives", () => {
  const latch = core.latchCreate();
  core.latchSample(latch, 0, 1, 1);
  const step = core.latchConsume(latch);
  assert.deepStrictEqual([step.pressed, step.released, step.held], [1, 1, 0]);
});

test("prepare culls strictly and sorts by layer, Y flag, height, storage", () => {
  const view = { minX: -5, maxX: 5, minY: -5, maxY: 5 };
  const s = (x, y, layer, ysort) => ({ x, y, layer, ysort, size: 2 });
  assert.deepStrictEqual(core.prepare([s(6, 0, 0, false), s(5.9, 0, 0, false)], view), [1]);
  const sprites = [s(0, -1, 0, true), s(0, 0, 1, false), s(0, 3, 0, true), s(0, 2, 0, false), s(0, -3, 0, false)];
  assert.deepStrictEqual(core.prepare(sprites, view), [3, 4, 2, 0, 1]);
});

test("pixel perfect matches the C# cases", () => {
  const cases = [[1920, 1080, 5, 16, 5.625], [1920, 1080, 8.4375, 16, 8.4375], [320, 180, 100, 16, 5.625], [100, 50, 5, 100, 0.25]];
  for (const [w, h, half, ppu, expected] of cases)
    assert.ok(Math.abs(core.pixelPerfect(0, 0, half, w, h, ppu).halfHeight - expected) < 1e-9);
  assert.strictEqual(core.pixelPerfect(1, 1, 0, 100, 100, 16).zoom, null);
});

test("atlas packer matches the C# cases and never overlaps", () => {
  const squares = [[32, 32], [32, 32], [32, 32], [32, 32]];
  assert.deepStrictEqual([core.pack(squares, 0, 4096).width, core.pack(squares, 0, 4096).height], [64, 64]);
  assert.deepStrictEqual([core.pack(squares, 2, 4096).width, core.pack(squares, 2, 4096).height], [128, 128]);
  assert.strictEqual(core.pack([[65, 1]], 0, 64), null);
  assert.strictEqual(core.pack([[63, 63]], 1, 64), null);
  assert.strictEqual(core.pack([], 2, 4096).width, 16);
  for (let run = 0; run < 200; run++) {
    const padding = random(4);
    const sizes = Array.from({ length: 1 + random(60) }, () => [1 + random(69), 1 + random(69)]);
    const result = core.pack(sizes, padding, 2048);
    assert.ok(result);
    const boxes = result.positions.map((p, i) => [p[0] - padding, p[1] - padding, p[0] + sizes[i][0] + padding, p[1] + sizes[i][1] + padding]);
    boxes.forEach((a, i) => {
      assert.ok(a[0] >= 0 && a[1] >= 0 && a[2] <= result.width && a[3] <= result.height);
      boxes.slice(0, i).forEach((b) => assert.ok(!(a[0] < b[2] && b[0] < a[2] && a[1] < b[3] && b[1] < a[3])));
    });
  }
});

test("broadphase finds every overlapping pair once", () => {
  for (let run = 0; run < 200; run++) {
    const bodies = Array.from({ length: 2 + random(60) }, () => ({
      x: random(400) / 10 - 20, y: random(400) / 10 - 20,
      hx: (1 + random(run % 10 === 0 ? 200 : 25)) / 10, hy: (1 + random(25)) / 10, circle: random(2) === 0,
    }));
    const expected = [];
    bodies.forEach((a, i) => bodies.forEach((b, j) => { if (i < j && core.overlapShapes(a, b)) expected.push(i + "-" + j); }));
    const result = core.broadphase(bodies, run % 3 === 0 ? 0.5 + random(10) : 0);
    assert.deepStrictEqual(result.contacts.map((p) => p.join("-")).sort(), expected.sort());
    assert.strictEqual(new Set(result.tested.map((p) => p.join("-"))).size, result.tested.length);
  }
  const touching = [{ x: 0, y: 0, hx: 1, hy: 1 }, { x: 2, y: 0, hx: 1, hy: 1 }];
  assert.strictEqual(core.broadphase(touching, 0).contacts.length, 0);
  assert.strictEqual(core.broadphase(touching, 0).cellSize, 4);
});

test("tile movement matches the C# cases", () => {
  const walls = new Set(["5,2", "1,2", "3,4", "3,0"]);
  const move = (set, c, h, d) => core.tileMove((x, y) => set.has(x + "," + y), 8, 6, c, [h, h], d);
  const near = (result, x, y, hits) => {
    assert.ok(Math.abs(result.position[0] - x) < 1e-4 && Math.abs(result.position[1] - y) < 1e-4, result.position.join());
    assert.deepStrictEqual(result.hits, hits);
  };
  near(move(walls, [3.5, 2.5], 0.4, [5, 0]), 4.6, 2.5, ["right"]);
  near(move(walls, [3.5, 2.5], 0.4, [-5, 0]), 2.4, 2.5, ["left"]);
  near(move(walls, [3.5, 2.5], 0.4, [0, 5]), 3.5, 3.6, ["up"]);
  near(move(walls, [3.5, 2.5], 0.4, [0, -5]), 3.5, 1.4, ["down"]);
  near(move(new Set(["4,1"]), [0.5, 1.5], 0.25, [1e9, 0]), 3.75, 1.5, ["right"]);
  const floor = new Set(Array.from({ length: 8 }, (_, x) => x + ",0"));
  near(move(floor, [1.5, 1.5], 0.5, [3, 0]), 4.5, 1.5, []);
  near(move(floor, [1.5, 1.5], 0.5, [0, -1]), 1.5, 1.5, ["down"]);
});

test("animation matches the C# cases", () => {
  const d = [0.1, 0.2, 0.1];
  const at = (loop, time, speed, delta) => core.animate(d, loop, time, speed, delta);
  assert.strictEqual(at(true, 0, 1, 0.15).frame, 1);
  const wrapped = at(true, 0.15, 1, 0.3);
  assert.ok(Math.abs(wrapped.time - 0.05) < 1e-9 && wrapped.frame === 0);
  const ended = at(false, 0.35, 1, 1);
  assert.ok(ended.finished && ended.frame === 2);
  assert.strictEqual(at(false, 0.4, -2, 0.1).frame, 1);
  assert.ok(Math.abs(at(true, 0, -1, 0.1).time - 0.3) < 1e-9);
  assert.strictEqual(at(true, 0.15, NaN, 0.1).time, 0);
  assert.strictEqual(core.animate([0.25, 0.25], false, 0.25, 0, 0).frame, 1);
});

test("voice allocation matches the C# cases", () => {
  const pool = core.voicePool(3);
  assert.deepStrictEqual([core.acquire(pool, 5, 0, 10), core.acquire(pool, 1, 0.1, 10), core.acquire(pool, 1, 0.2, 10)], [0, 1, 2]);
  assert.strictEqual(core.acquire(pool, 1, 0.3, 10), 1);
  assert.strictEqual(core.acquire(pool, 1, 0.4, 10), 2);
  assert.strictEqual(core.acquire(pool, 0, 0.5, 10), -1);
  const two = core.voicePool(2);
  core.acquire(two, 0, 0, 1);
  core.acquire(two, 0, 0, 0.5);
  assert.strictEqual(core.acquire(two, 0, 0.6, 0.1), 1);
});

test("easing curves match the C# values", () => {
  const known = [["Linear", 0.25, 0.25], ["QuadIn", 0.5, 0.25], ["QuadOut", 0.5, 0.75], ["QuadInOut", 0.25, 0.125],
    ["QuadInOut", 0.75, 0.875], ["CubicOut", 0.5, 0.875], ["SineInOut", 0.5, 0.5], ["BackOut", 0.5, 1.0876975]];
  known.forEach(([name, t, value]) => assert.ok(Math.abs(core.ease(name, t) - value) < 1e-5, name));
  core.EASES.forEach((name) => {
    assert.ok(Math.abs(core.ease(name, 0)) < 1e-9 && Math.abs(core.ease(name, 1) - 1) < 1e-9, name);
    assert.strictEqual(core.ease(name, NaN), core.ease(name, 0));
  });
});

console.log("demos: " + passed + " passed" + (process.exitCode ? ", some failed" : ""));
