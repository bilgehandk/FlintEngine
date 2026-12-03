using System;
using System.Collections.Generic;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed class BehaviourTests
    {
        private const float Step = 0.1f;

        private class Probe : FlintBehaviour
        {
            public List<string> Log;
            public string Name = "a";

            protected override void Awake() => Log?.Add(Name + ".awake");
            protected override void Start() => Log?.Add(Name + ".start");
            protected override void Update() => Log?.Add(Name + ".update");
            protected override void LateUpdate() => Log?.Add(Name + ".late");
            protected override void OnDestroy() => Log?.Add(Name + ".destroy");
        }

        [FlintOrder(-1)]
        private sealed class Early : Probe
        {
        }

        private sealed class Script : FlintBehaviour
        {
            public Action<Script> OnStart, OnUpdate;
            public Action<Script, Entity> Entered, Stayed, Exited;
            public Action<Script, int> Rang;
            public Action<Script, TileHits> Hit;

            public BehaviourScene S => Scene;
            public ref float2 P => ref Position;
            public float2 V { get => Velocity; set => Velocity = value; }
            public FlintTime T => Time;
            public FlintInput I => Input;
            public FlintTimers Clock => Timer;
            public void Kill(Entity e, float after = 0) => Destroy(e, after);
            public Entity Spawn(FlintPrefab prefab, float2 at) => Instantiate(prefab, at);

            protected override void Start() => OnStart?.Invoke(this);
            protected override void Update() => OnUpdate?.Invoke(this);
            protected override void OnTriggerEnter2D(Entity other) => Entered?.Invoke(this, other);
            protected override void OnTriggerStay2D(Entity other) => Stayed?.Invoke(this, other);
            protected override void OnTriggerExit2D(Entity other) => Exited?.Invoke(this, other);
            protected override void OnTimer(int id) => Rang?.Invoke(this, id);
            protected override void OnWallHit(TileHits hits) => Hit?.Invoke(this, hits);
        }

        private World world;
        private BehaviourScene scene;
        private List<string> log;

        [SetUp]
        public void SetUp()
        {
            world = new World(256);
            scene = new BehaviourScene(world, 256);
            log = new List<string>();
        }

        [TearDown]
        public void TearDown()
        {
            scene.Dispose();
            world.Dispose();
        }

        private void Run(int steps = 1, InputState input = default)
        {
            for (var i = 0; i < steps; i++) scene.FixedStep(input, Step);
        }

        private Probe Add(string name, Entity entity)
        {
            var probe = new Probe { Log = log, Name = name };
            scene.Add(entity, probe);
            return probe;
        }

        private Script Add(float2 at = default) => scene.Add<Script>(scene.Create(at));

        [Test]
        public void Lifecycle_RunsInUnitysOrder()
        {
            var e = scene.Create(0);
            Add("a", e);
            CollectionAssert.AreEqual(new[] { "a.awake" }, log);
            Run(2);
            CollectionAssert.AreEqual(new[] { "a.awake", "a.start", "a.update", "a.late", "a.update", "a.late" }, log);
            log.Clear();
            scene.Destroy(e);
            Assert.IsTrue(world.IsAlive(e), "destruction waits for the end of the step");
            Run();
            CollectionAssert.AreEqual(new[] { "a.update", "a.late", "a.destroy" }, log);
            Assert.IsFalse(world.IsAlive(e));
            Assert.AreEqual(0, scene.Count);
        }

        [Test]
        public void BehavioursRunInTheOrderTheyWereAdded_UnlessTheirClassAsksOtherwise()
        {
            var e = scene.Create(0);
            Add("b", e);
            Add("c", scene.Create(0));
            var early = new Early { Log = log, Name = "z" };
            scene.Add(e, early);
            log.Clear();
            Run();
            CollectionAssert.AreEqual(new[] { "z.start", "b.start", "c.start", "z.update", "b.update", "c.update", "z.late", "b.late", "c.late" }, log);
        }

        private sealed class Heard : FlintBehaviour
        {
            public List<string> Log;
            protected override void OnTriggerEnter2D(Entity other) => Log.Add("plain");
        }

        [FlintOrder(-1)]
        private sealed class HeardFirst : FlintBehaviour
        {
            public List<string> Log;
            protected override void OnTriggerEnter2D(Entity other) => Log.Add("early");
        }

        [Test]
        public void CallbacksOfOneEntity_FollowTheClassOrderToo()
        {
            var a = scene.Create(0);
            scene.Add(a, new Heard { Log = log });
            scene.Add(a, new HeardFirst { Log = log });
            var b = scene.Create(0);
            world.Store<Collider2D>().Add(a, Collider2D.Circle(1));
            world.Store<Collider2D>().Add(b, Collider2D.Circle(1));
            Run();
            CollectionAssert.AreEqual(new[] { "early", "plain" }, log);
        }

        [Test]
        public void APrefabWithOrderedBehaviours_WakesThemInPrefabOrder()
        {
            var prefab = new FlintPrefab()
                .WithBehaviour(() => new Probe(), p => { ((Probe)p).Log = log; ((Probe)p).Name = "b"; })
                .WithBehaviour(() => new Early(), p => { ((Probe)p).Log = log; ((Probe)p).Name = "z"; });
            scene.Instantiate(prefab, 0);
            CollectionAssert.AreEqual(new[] { "b.awake", "z.awake" }, log);
        }

        [Test]
        public void StartNew_StartsAndCleansUpWithoutStepping()
        {
            var probe = Add("a", scene.Create(0));
            var gone = scene.Create(0);
            scene.Destroy(gone);
            scene.StartNew();
            CollectionAssert.AreEqual(new[] { "a.awake", "a.start" }, log);
            Assert.IsFalse(world.IsAlive(gone));
            scene.StartNew();
            Run();
            CollectionAssert.AreEqual(new[] { "a.awake", "a.start", "a.update", "a.late" }, log);
        }

        private sealed class Leaves : FlintBehaviour
        {
            public int Deep;
            protected override void OnDestroy()
            {
                if (Deep <= 0) return;
                var e = Scene.Create(0);
                Scene.Add(e, new Leaves { Deep = Deep - 1 });
            }
        }

        [TestCase(1)]
        [TestCase(1000)]
        public void Clear_LeavesNothing_EvenWhenOnDestroyMakesMore(int deep)
        {
            scene.Add(scene.Create(0), new Leaves { Deep = deep });
            scene.Clear();
            Assert.AreEqual(0, world.EntityCount);
            Assert.AreEqual(0, scene.Count);
            Run();
        }

        [Test]
        public void APrefabThatGrewAfterPrewarm_StillWorks()
        {
            var prefab = new FlintPrefab().WithBehaviour<Probe>();
            scene.Prewarm(prefab, 1);
            prefab.WithBehaviour<Probe>();
            scene.Destroy(scene.Instantiate(prefab, 0));
            Run();
            Assert.AreEqual(0, scene.Count);
        }

        [Test]
        public void TheShake_CanBeTunedInPlace()
        {
            scene.Shake.Add(1);
            Assert.AreEqual(1, scene.Shake.Trauma);
        }

        [Test]
        public void AwakeTogether_WakesAfterEverythingExists()
        {
            var found = new List<Entity>();
            scene.AwakeTogether(() =>
            {
                var a = Add("a", scene.Create(0, "first"));
                CollectionAssert.IsEmpty(log);
                Add("b", scene.Create(0, "second"));
            });
            CollectionAssert.AreEqual(new[] { "a.awake", "b.awake" }, log);
            Assert.Throws<ArgumentNullException>(() => scene.AwakeTogether(null));
        }

        [Test]
        public void ASequence_PlaysItsStepsOnAnEntity()
        {
            var sequence = scene.AddSequence(new[] { Tween2D.Move(0, new float2(1, 0), Step * 2), Tween2D.Move(new float2(1, 0), new float2(1, 3), Step * 2) });
            var e = scene.Create(0);
            scene.PlaySequence(e, sequence);
            Run(2);
            Assert.AreEqual(1, scene.PositionOf(e).x, 1e-4f);
            Run(3);
            Assert.AreEqual(3, scene.PositionOf(e).y, 1e-4f);
        }

        [Test]
        public void ABehaviourAddedDuringUpdate_StartsInTheNextStep()
        {
            var first = Add();
            first.OnUpdate = s =>
            {
                s.OnUpdate = null;
                Add("n", s.S.Create(0));
            };
            Run();
            CollectionAssert.AreEqual(new[] { "n.awake" }, log);
            Run();
            CollectionAssert.AreEqual(new[] { "n.awake", "n.start", "n.update", "n.late" }, log);
        }

        [Test]
        public void ADisabledBehaviour_IsNotCalled()
        {
            var probe = Add("a", scene.Create(0));
            probe.Enabled = false;
            Run();
            CollectionAssert.AreEqual(new[] { "a.awake" }, log);
            probe.Enabled = true;
            Run();
            CollectionAssert.Contains(log, "a.start");
        }

        [Test]
        public void AnEntityDestroyedBehindTheScenesBack_StillSaysGoodbye()
        {
            var e = scene.Create(0);
            Add("a", e);
            Run();
            world.DestroyEntity(e);
            log.Clear();
            Run();
            CollectionAssert.AreEqual(new[] { "a.destroy" }, log);
            Assert.AreEqual(0, scene.Count);
        }

        [Test]
        public void PositionAndVelocity_MoveTheEntity()
        {
            var script = Add(new float2(1, 2));
            script.OnStart = s => s.V = new float2(10, 0);
            Run(3);
            Assert.AreEqual(4, script.P.x, 1e-5f);
            script.P.y = 7;
            Assert.AreEqual(7, world.Store<Position2D>().Get(script.Entity).Value.y);
            // The step before is kept for interpolation.
            Assert.AreEqual(3, world.Store<PreviousPosition2D>().Get(script.Entity).Value.x, 1e-5f);
        }

        [Test]
        public void TimeAndInput_ReadLikeUnitys()
        {
            var script = Add();
            var seen = new List<string>();
            script.OnUpdate = s => seen.Add(FormattableString.Invariant($"{s.T.deltaTime:0.0} {s.T.time:0.0} {s.I.GetButtonDown(InputButton.Primary)} {s.I.GetButton(InputButton.Primary)} {s.I.GetButtonUp(InputButton.Primary)} {s.I.Move.x} {s.I.mousePosition.x}"));
            var input = new InputState
            {
                Pressed = RawInput.Bit(InputButton.Primary), Held = RawInput.Bit(InputButton.Primary),
                Move = new float2(1, 0), PointerWorld = new float2(5, 0),
            };
            Run(1, input);
            Run(1, new InputState { Released = RawInput.Bit(InputButton.Primary) });
            CollectionAssert.AreEqual(new[] { "0.1 0.1 True True False 1 5", "0.1 0.2 False False True 0 0" }, seen);
        }

        [Test]
        public void Input_MouseScrollDelta_IsTheWheelOfTheStep()
        {
            var script = Add();
            var seen = 0f;
            script.OnUpdate = s => seen = s.I.mouseScrollDelta.y;
            Run(1, new InputState { Scroll = new float2(0, -2) });
            Assert.AreEqual(-2, seen);
        }

        [Test]
        public void Triggers_EnterStayAndExit_OnBothSides()
        {
            var a = Add(0);
            var b = Add(new float2(10, 0));
            scene.World.Store<Collider2D>().Add(a.Entity, Collider2D.Box(1));
            scene.World.Store<Collider2D>().Add(b.Entity, Collider2D.Box(1));
            var events = new List<string>();
            a.Entered = (s, o) => events.Add("a enter " + (o == b.Entity));
            a.Stayed = (s, o) => events.Add("a stay");
            a.Exited = (s, o) => events.Add("a exit");
            b.Entered = (s, o) => events.Add("b enter " + (o == a.Entity));
            Run();
            CollectionAssert.IsEmpty(events);
            b.P = new float2(1, 0);
            Run(2);
            b.P = new float2(10, 0);
            Run();
            CollectionAssert.AreEqual(new[] { "a enter True", "b enter True", "a stay", "a stay", "a exit" }, events);
        }

        [Test]
        public void DestroyingTheOtherInATrigger_IsSafe()
        {
            var a = Add(0);
            var b = Add(new float2(1, 0));
            world.Store<Collider2D>().Add(a.Entity, Collider2D.Box(1));
            world.Store<Collider2D>().Add(b.Entity, Collider2D.Box(1));
            var calls = 0;
            a.Entered = (s, o) => s.Kill(o);
            b.Entered = (s, o) => calls++;
            Run(2);
            Assert.AreEqual(1, calls, "it is destroyed at the end of the step, so it still hears of the touch");
            Assert.IsFalse(world.IsAlive(b.Entity));
        }

        [Test]
        public void Walls_StopABody_AndSayWhichSide()
        {
            var library = new SpriteLibrary();
            library.Add("wall", new SpriteInfo { Uv = 1, Size = 1, Pivot = 0.5f });
            var asset = TileMapAsset.Load(TileMapJson.Compile(
                @"{ ""format"": ""flint.tilemap"", ""version"": 1, ""tileSize"": 1, ""tiles"": [ { ""sprite"": ""wall"", ""solid"": true } ], ""rows"": [ ""..0"", ""..0"", ""..0"" ] }"));
            using var map = TileLevel.Create(asset, library);
            scene.Level = map;
            var min = asset.Origin;
            var script = Add(min + new float2(0.5f, 1.5f));
            world.Store<TileBody2D>().Add(script.Entity, new TileBody2D { HalfSize = 0.4f });
            script.OnStart = s => s.V = new float2(20, 0);
            var hits = TileHits.None;
            script.Hit = (s, h) => hits = h;
            Run(3);
            Assert.AreEqual(min.x + 1.6f, script.P.x, 1e-3f);
            Assert.AreNotEqual(TileHits.None, hits);
        }

        [Test]
        public void Timers_RingOnce_OrAgainAndAgain_AndCanBeCancelled()
        {
            var script = Add();
            var rings = new List<int>();
            script.Rang = (s, id) => rings.Add(id);
            script.OnStart = s =>
            {
                s.Clock.After(0.25f, 1);
                s.Clock.Every(0.2f, 2);
            };
            Run(6);
            CollectionAssert.AreEqual(new[] { 2, 1, 2, 2 }, rings);
            script.Clock.Cancel(2);
            rings.Clear();
            Run(6);
            CollectionAssert.IsEmpty(rings);
        }

        [Test]
        public void Destroy_CanWait()
        {
            var script = Add();
            var e = scene.Create(0);
            script.OnStart = s => s.Kill(e, 0.25f);
            Run(2);
            Assert.IsTrue(world.IsAlive(e));
            Run();
            Assert.IsFalse(world.IsAlive(e));
        }

        private sealed class Bullet : FlintBehaviour
        {
            public float speed;
            public int awoken;
            protected override void Awake() => awoken++;
            protected override void Start() => Velocity = new float2(speed, 0);
        }

        [Test]
        public void APrefab_MakesEntitiesWithItsPartsAndBehaviours()
        {
            var prefab = new FlintPrefab("bullet").With(Collider2D.Box(0.2f)).WithBehaviour<Bullet>(b => b.speed = 5);
            var e = scene.Instantiate(prefab, new float2(1, 1));
            Assert.AreEqual("bullet", scene.TagOf(e));
            Assert.IsTrue(scene.CompareTag(e, "bullet"));
            Assert.AreEqual(e, scene.FindWithTag("bullet"));
            Assert.IsTrue(world.Store<Collider2D>().Has(e));
            Assert.AreEqual(5, scene.GetBehaviour<Bullet>(e).speed);
            Run();
            Assert.AreEqual(1.5f, world.Store<Position2D>().Get(e).Value.x, 1e-5f);
            scene.Destroy(e);
            Run();
            Assert.AreEqual(Entity.Null, scene.FindWithTag("bullet"));
            Assert.IsNull(scene.GetBehaviour<Bullet>(e));
        }

        [Test]
        public void APrewarmedPrefab_ReusesItsBehaviours_AndAllocatesNothing()
        {
            var prefab = new FlintPrefab("bullet").With(Collider2D.Box(0.2f)).WithBehaviour<Bullet>(b => b.speed = 1);
            scene.Prewarm(prefab, 8);
            var first = scene.GetBehaviour<Bullet>(scene.Instantiate(prefab, 0));
            scene.Destroy(first.Entity);
            Run();
            for (var i = 0; i < 20; i++)
            {
                var e = scene.Instantiate(prefab, i * 3);
                scene.Destroy(e);
                Run();
            }

            Action step = () =>
            {
                var e = scene.Instantiate(prefab, 0);
                scene.Destroy(e, 0.15f);
                scene.FixedStep(default, Step);
            };
            AllocAssert.Zero(step, 200, warmup: 10);
            Assert.AreEqual(0, world.GrowthCount);
        }

        private sealed class Walker : FlintBehaviour
        {
            protected override void Update() => Position += Input.Move * Time.deltaTime;
            protected override void OnTriggerStay2D(Entity other) => Position += new float2(0, 1e-6f);
        }

        [Test]
        public void RunningBehaviours_AllocatesNothing()
        {
            for (var i = 0; i < 100; i++)
            {
                var e = scene.Create(new float2(i % 10, i / 10));
                scene.Add<Walker>(e);
                world.Store<Collider2D>().Add(e, Collider2D.Box(0.6f));
            }

            var input = new InputState { Move = new float2(1, 0) };
            AllocAssert.Zero(() => scene.FixedStep(input, Step), 100, warmup: 5);
        }

        [Test]
        public void TheSameInputGivesTheSameWorld()
        {
            ulong Play()
            {
                using var w = new World(64);
                using var s = new BehaviourScene(w, 64, seed: 7);
                var spawner = s.Add<Script>(s.Create(0));
                var prefab = new FlintPrefab("x").WithBehaviour<Bullet>(b => b.speed = 2);
                spawner.OnUpdate = x => x.Spawn(prefab, new float2(x.S.Random.Range(-5f, 5f), x.S.Random.Range(0, 10)));
                for (var i = 0; i < 30; i++) s.FixedStep(default, Step);
                return w.ComputeHash();
            }

            Assert.AreEqual(Play(), Play());
        }

        [Test]
        public void MisuseIsRefused()
        {
            var script = Add();
            Assert.Throws<InvalidOperationException>(() => scene.Add(script.Entity, script), "already attached");
            Assert.Throws<ArgumentException>(() => scene.Add<Script>(Entity.Null));
            Assert.Throws<ArgumentNullException>(() => scene.Add(script.Entity, (FlintBehaviour)null));
            Assert.Throws<ArgumentNullException>(() => scene.Instantiate(null, 0));
        }
    }
}
