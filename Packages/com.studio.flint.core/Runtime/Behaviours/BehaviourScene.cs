using System;
using System.Collections.Generic;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Profiling;

namespace Flint.Core
{
    /// <summary>
    /// Runs the <see cref="FlintBehaviour"/> scripts of a world. One <see cref="FixedStep"/> does, in this order:
    /// <list type="number">
    /// <item>remembers positions for interpolation and says goodbye to entities destroyed from outside;</item>
    /// <item><c>Start</c> for new behaviours, then due timers, then <c>Update</c>;</item>
    /// <item>tweens, movement by velocity and against the <see cref="Level"/>;</item>
    /// <item><c>OnWallHit</c>, then <c>OnTriggerEnter2D</c>, <c>OnTriggerStay2D</c> and <c>OnTriggerExit2D</c>;</item>
    /// <item><c>LateUpdate</c>, then the destruction asked for during the step.</item>
    /// </list>
    /// Behaviours attached during a step start in the next one. Steps do not allocate once the lists have reached the
    /// size the game needs.
    /// </summary>
    public sealed partial class BehaviourScene : IDisposable
    {
        private const float TimerSlack = 1e-5f;
        private static readonly ProfilerMarker Marker = new ProfilerMarker("Flint.Behaviours.Step");

        private readonly List<FlintBehaviour> active;
        private readonly List<FlintBehaviour> pending;
        private readonly List<Timer> timers;
        private readonly List<Entity> doomed;
        private readonly List<Delayed> delayed;
        private readonly List<Entity> tagged;
        private readonly Dictionary<Type, int> orders = new Dictionary<Type, int>();
        private readonly Dictionary<FlintPrefab, PrefabPool> pools = new Dictionary<FlintPrefab, PrefabPool>();
        private readonly ComponentStore<Position2D> positions;
        private readonly ComponentStore<PreviousPosition2D> previous;
        private readonly ComponentStore<Velocity2D> velocities;
        private readonly ComponentStore<Collider2D> colliders;
        private readonly ComponentStore<TileBody2D> bodies;
        private readonly ComponentStore<Tween2D> tweens;
        private readonly ComponentStore<Sprite2D> sprites;
        private CollisionDetector detector;
        private ContactTracker tracker;
        private FlintBehaviour[] heads;
        private Slot[] slots;
        private readonly int capacity;
        private double elapsed;
        private int removals;
        private bool stepping;
        // Behaviours attached but not woken yet.
        private readonly List<FlintBehaviour> waking;
        private int holding;

        /// <summary>
        /// Creates a scene over <paramref name="world"/> and registers the standard component stores it does not have
        /// yet, each for <paramref name="capacity"/> components.
        /// </summary>
        public BehaviourScene(World world, int capacity, ulong seed = 1)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            this.capacity = capacity;
            ComponentSchema.CreateStandard().RegisterStores(world, capacity);
            positions = world.Store<Position2D>();
            previous = world.Store<PreviousPosition2D>();
            velocities = world.Store<Velocity2D>();
            colliders = world.Store<Collider2D>();
            bodies = world.Store<TileBody2D>();
            tweens = world.Store<Tween2D>();
            sprites = world.Store<Sprite2D>();
            active = new List<FlintBehaviour>(capacity);
            pending = new List<FlintBehaviour>(capacity);
            timers = new List<Timer>(capacity);
            doomed = new List<Entity>(capacity);
            delayed = new List<Delayed>(capacity);
            tagged = new List<Entity>(capacity);
            waking = new List<FlintBehaviour>(capacity);
            heads = new FlintBehaviour[capacity];
            slots = new Slot[capacity];
            var contacts = Math.Max(capacity * 4, 64);
            detector = new CollisionDetector(capacity, contacts);
            tracker = new ContactTracker(contacts);
            Random = new SceneRandom(seed);
        }

        /// <summary>The world the scene runs in.</summary>
        public World World { get; }

        /// <summary>The tile level bodies move against; null lets them move freely. The scene does not dispose it.</summary>
        public TileLevel Level { get; set; }

        /// <summary>The seeded random numbers of the scene.</summary>
        public SceneRandom Random { get; }

        /// <summary>Time of the running or last step.</summary>
        public FlintTime Time { get; private set; }

        /// <summary>Input of the running or last step.</summary>
        public FlintInput Input { get; private set; }

        /// <summary>Behaviours attached to living entities.</summary>
        public int Count => active.Count + pending.Count - removals;

        /// <summary>Creates an entity with a position, and a tag if given.</summary>
        public Entity Create(float2 position, string tag = null)
        {
            ThrowIfDisposed();
            var entity = World.CreateEntity();
            positions.Add(entity, new Position2D { Value = position });
            previous.Add(entity, new PreviousPosition2D { Value = position });
            if (tag != null) SetTag(entity, tag);
            return entity;
        }

        /// <summary>Attaches a new <typeparamref name="T"/> to an entity and calls its <c>Awake</c>.</summary>
        public T Add<T>(Entity entity) where T : FlintBehaviour, new()
        {
            var behaviour = new T();
            Add(entity, behaviour);
            return behaviour;
        }

        /// <summary>Attaches a behaviour that has never been attached before and calls its <c>Awake</c>.</summary>
        public void Add(Entity entity, FlintBehaviour behaviour)
        {
            ThrowIfDisposed();
            if (behaviour == null) throw new ArgumentNullException(nameof(behaviour));
            if (behaviour.scene != null) throw new InvalidOperationException($"This {behaviour.GetType().Name} is already attached.");
            if (!World.IsAlive(entity)) throw new ArgumentException($"{entity} is not alive.", nameof(entity));
            if (!positions.Has(entity))
            {
                positions.Add(entity, default);
                previous.Add(entity, default);
            }

            var mark = waking.Count;
            Attach(entity, behaviour);
            waking.Add(behaviour);
            Wake(mark);
        }

        /// <summary>
        /// Runs <paramref name="build"/> and only then calls <c>Awake</c> on every behaviour it attached, in order, as when
        /// Unity loads a scene: in <c>Awake</c> they can already find each other.
        /// </summary>
        public void AwakeTogether(Action build)
        {
            ThrowIfDisposed();
            if (build == null) throw new ArgumentNullException(nameof(build));
            var mark = waking.Count;
            holding++;
            try
            {
                build();
            }
            finally
            {
                holding--;
            }

            Wake(mark);
        }

        /// <summary>Makes an entity from a prefab: its components first, then every behaviour, then their <c>Awake</c>.</summary>
        public Entity Instantiate(FlintPrefab prefab, float2 position)
        {
            ThrowIfDisposed();
            if (prefab == null) throw new ArgumentNullException(nameof(prefab));
            var entity = Create(position, prefab.Tag);
            for (var i = 0; i < prefab.Parts.Count; i++) prefab.Parts[i].AddTo(World, entity);
            pools.TryGetValue(prefab, out var pool);
            var mark = waking.Count;
            for (var i = 0; i < prefab.Behaviours.Count; i++)
            {
                var recipe = prefab.Behaviours[i];
                var reused = pool != null && i < pool.Free.Length && pool.Free[i].Count > 0;
                var behaviour = reused ? pool.Free[i].Pop() : recipe.Create();
                behaviour.scene = null;
                behaviour.Enabled = true;
                behaviour.started = false;
                behaviour.removed = false;
                // A prefab may have got more behaviours since it was prewarmed.
                behaviour.pool = pool != null && i < pool.Free.Length ? pool : null;
                behaviour.poolSlot = i;
                recipe.Setup(behaviour);
                Attach(entity, behaviour);
                waking.Add(behaviour);
            }

            // Every behaviour is there before the first one wakes, so they can find each other.
            Wake(mark);
            return entity;
        }

        // Wakes what was attached since the mark; what an Awake attaches wakes inside it.
        private void Wake(int mark)
        {
            if (holding > 0) return;
            var end = waking.Count;
            try
            {
                for (var i = mark; i < end; i++) waking[i].InvokeAwake();
            }
            finally
            {
                waking.RemoveRange(mark, waking.Count - mark);
            }
        }

        /// <summary>
        /// Creates <paramref name="count"/> sets of the prefab's behaviours ahead of time. Instances of a prewarmed
        /// prefab give their behaviour objects back when destroyed and reuse them, so spawning does not allocate. A
        /// reused object keeps the fields <c>setup</c> does not write: reset those in <c>Awake</c>.
        /// </summary>
        public void Prewarm(FlintPrefab prefab, int count)
        {
            ThrowIfDisposed();
            if (prefab == null) throw new ArgumentNullException(nameof(prefab));
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            if (!pools.TryGetValue(prefab, out var pool)) pools.Add(prefab, pool = new PrefabPool(prefab.Behaviours.Count));
            for (var i = 0; i < pool.Free.Length; i++)
                while (pool.Free[i].Count < count)
                    pool.Free[i].Push(prefab.Behaviours[i].Create());
        }

        /// <summary>
        /// Destroys an entity at the end of the running or next step, or after <paramref name="delay"/> seconds of
        /// simulation. Dead entities are ignored.
        /// </summary>
        public void Destroy(Entity entity, float delay = 0)
        {
            ThrowIfDisposed();
            if (float.IsNaN(delay)) throw new ArgumentOutOfRangeException(nameof(delay));
            if (!World.IsAlive(entity)) return;
            if (delay > 0) delayed.Add(new Delayed { Entity = entity, Remaining = delay });
            else doomed.Add(entity);
        }

        /// <summary>The first behaviour of a type on an entity, or null.</summary>
        public T GetBehaviour<T>(Entity entity) where T : class
        {
            if (!World.IsAlive(entity)) return null;
            for (var behaviour = HeadOf(entity); behaviour != null; behaviour = behaviour.nextOnEntity)
                if (behaviour is T found) return found;
            return null;
        }

        /// <summary>Replaces the contents of a list by the behaviours of a living entity, in the order they run.</summary>
        public void ScriptsOf(Entity entity, List<FlintBehaviour> into)
        {
            ThrowIfDisposed();
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Clear();
            if (!World.IsAlive(entity)) return;
            for (var behaviour = HeadOf(entity); behaviour != null; behaviour = behaviour.nextOnEntity)
                if (!behaviour.removed) into.Add(behaviour);
        }

        /// <summary>The tag of a living entity, or null.</summary>
        public string TagOf(Entity entity) =>
            World.IsAlive(entity) && (uint)entity.Index < (uint)slots.Length && slots[entity.Index].Owner == entity
                ? slots[entity.Index].Tag
                : null;

        /// <summary>Whether a living entity carries a tag.</summary>
        public bool CompareTag(Entity entity, string tag) => tag != null && string.Equals(TagOf(entity), tag, StringComparison.Ordinal);

        /// <summary>A living entity with the tag, or <see cref="Entity.Null"/>.</summary>
        public Entity FindWithTag(string tag)
        {
            for (var i = 0; i < tagged.Count; i++)
                if (CompareTag(tagged[i], tag)) return tagged[i];
            return Entity.Null;
        }

        /// <summary>Gives a living entity a tag, or takes it away with null.</summary>
        public void SetTag(Entity entity, string tag)
        {
            if (!World.IsAlive(entity)) throw new ArgumentException($"{entity} is not alive.", nameof(entity));
            Cover(entity.Index);
            ref var slot = ref slots[entity.Index];
            // Also drops what a destroyed entity that had the same index left behind.
            if (slot.Tag != null) Untag(entity.Index);
            if (tag == null) return;
            slot.Owner = entity;
            slot.Tag = tag;
            slot.At = tagged.Count;
            tagged.Add(entity);
        }

        /// <summary>Advances the game by one fixed step.</summary>
        public void FixedStep(in InputState input, float deltaTime)
        {
            ThrowIfDisposed();
            if (!(deltaTime >= 0) || float.IsInfinity(deltaTime)) throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (stepping) throw new InvalidOperationException("A step is already running.");
            stepping = true;
            try
            {
                using (Marker.Auto()) Step(input, deltaTime);
            }
            finally
            {
                stepping = false;
            }
        }

        /// <summary>Releases native memory. Behaviours are not told; destroy their entities first if they should be.</summary>
        public void Dispose()
        {
            if (detector == null) return;
            detector.Dispose();
            tracker.Dispose();
            sequences?.Dispose();
            sequences = null;
            detector = null;
            tracker = null;
        }

        internal float2 VelocityOf(Entity entity) => velocities.TryGet(entity, out var velocity) ? velocity.Value : float2.zero;

        internal void SetVelocity(Entity entity, float2 value)
        {
            if (velocities.Has(entity)) velocities.Get(entity).Value = value;
            else velocities.Add(entity, new Velocity2D { Value = value });
        }

        internal void AddTimer(FlintBehaviour owner, int id, float seconds, float interval)
        {
            if (!(seconds >= 0) || float.IsInfinity(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            timers.Add(new Timer { Owner = owner, Life = owner.life, Id = id, Remaining = seconds, Interval = interval });
        }

        internal void CancelTimers(FlintBehaviour owner, int id)
        {
            for (var i = 0; i < timers.Count; i++)
            {
                var timer = timers[i];
                if (timer.Owner != owner || timer.Id != id) continue;
                timer.Owner = null;
                timers[i] = timer;
            }
        }

        /// <summary>
        /// Calls <c>Start</c> on behaviours added since the last step and carries out destructions that are due, without
        /// advancing the game. The host uses it after loading and while paused. Not allowed during a step.
        /// </summary>
        public void StartNew()
        {
            ThrowIfDisposed();
            if (stepping) throw new InvalidOperationException("A step is already running.");
            stepping = true;
            try
            {
                Time = new FlintTime(0, (float)elapsed);
                Admit();
                Bury();
                StartWaiting();
                Animate(0);
                Flush(0);
                Compact();
            }
            finally
            {
                stepping = false;
            }
        }

        private void StartWaiting()
        {
            for (var i = 0; i < active.Count; i++)
            {
                var behaviour = active[i];
                if (behaviour.started || !Runs(behaviour)) continue;
                behaviour.started = true;
                behaviour.InvokeStart();
            }
        }

        private void Step(in InputState input, float deltaTime)
        {
            elapsed += deltaTime;
            Time = new FlintTime(deltaTime, (float)elapsed);
            Input = ReadInput(input, deltaTime);
            new SnapshotPositionsJob { Positions = positions.View(), Previous = previous.View() }.Run();
            Admit();
            Bury();

            StartWaiting();
            RingTimers(deltaTime);
            for (var i = 0; i < active.Count; i++)
                if (Listens(active[i])) active[i].InvokeUpdate();

            shake.Step(deltaTime);
            Move(deltaTime);
            Animate(deltaTime);
            HitWalls();
            Touch();

            for (var i = 0; i < active.Count; i++)
                if (Listens(active[i])) active[i].InvokeLateUpdate();

            Flush(deltaTime);
            Compact();
        }

        private bool Runs(FlintBehaviour behaviour) => !behaviour.removed && behaviour.Enabled && World.IsAlive(behaviour.entity);

        private bool Listens(FlintBehaviour behaviour) => behaviour.started && Runs(behaviour);

        // Puts new behaviours into their place in the execution order.
        private void Admit()
        {
            for (var i = 0; i < pending.Count; i++)
            {
                var behaviour = pending[i];
                if (behaviour.removed)
                {
                    Release(behaviour);
                    continue;
                }

                int low = 0, high = active.Count;
                while (low < high)
                {
                    var middle = (low + high) / 2;
                    if (active[middle].order <= behaviour.order) low = middle + 1;
                    else high = middle;
                }

                active.Insert(low, behaviour);
            }

            pending.Clear();
        }

        // Says goodbye for entities that were destroyed directly in the world.
        private void Bury()
        {
            for (var i = 0; i < active.Count; i++)
            {
                var behaviour = active[i];
                if (!behaviour.removed && !World.IsAlive(behaviour.entity)) Remove(behaviour);
            }

            Compact();
        }

        private void Move(float deltaTime)
        {
            if (sequences != null && playing.Count > 0)
                new TweenSequenceJob { Playing = playing.View(), Tweens = tweens.View(), Sequences = sequences.View() }.Run();
            if (tweens.Count > 0)
                new TweenJob { Tweens = tweens.View(), Positions = positions.View(), Sprites = sprites.View(), DeltaTime = deltaTime }.Run();
            var level = Level;
            if (level?.Collision == null)
            {
                new IntegrateVelocityJob { Velocities = velocities.View(), Positions = positions.View(), DeltaTime = deltaTime }.RunOnAllCores();
                return;
            }

            new IntegrateFreeVelocityJob { Velocities = velocities.View(), Positions = positions.View(), Bodies = bodies.View(), DeltaTime = deltaTime }.Run();
            new MoveAndSlideJob
            {
                Bodies = bodies.View(), Positions = positions.View(), Velocities = velocities.View(),
                Map = level.Collision.View(), DeltaTime = deltaTime,
            }.Run();
        }

        private void HitWalls()
        {
            if (Level?.Collision == null) return;
            for (var i = 0; i < bodies.Count; i++)
            {
                var entity = bodies.EntityAt(i);
                var hits = bodies.Get(entity).Hits;
                if (hits == TileHits.None) continue;
                for (var behaviour = HeadOf(entity); behaviour != null; behaviour = behaviour.nextOnEntity)
                    if (Listens(behaviour)) behaviour.InvokeWallHit(hits);
            }
        }

        private void Touch()
        {
            detector.Detect(colliders.View(), positions.View());
            tracker.Update(detector.Contacts);
            for (var i = 0; i < tracker.BeganCount; i++)
            {
                var pair = tracker.Began(i);
                Tell(pair.A, pair.B, Trigger.Enter);
                Tell(pair.B, pair.A, Trigger.Enter);
            }

            for (var i = 0; i < detector.Count; i++)
            {
                var contact = detector[i];
                Tell(contact.A, contact.B, Trigger.Stay);
                Tell(contact.B, contact.A, Trigger.Stay);
            }

            for (var i = 0; i < tracker.EndedCount; i++)
            {
                var pair = tracker.Ended(i);
                Tell(pair.A, pair.B, Trigger.Exit);
                Tell(pair.B, pair.A, Trigger.Exit);
            }
        }

        private void Tell(Entity entity, Entity other, Trigger trigger)
        {
            for (var behaviour = HeadOf(entity); behaviour != null; behaviour = behaviour.nextOnEntity)
            {
                if (!Listens(behaviour)) continue;
                if (trigger == Trigger.Enter) behaviour.InvokeTriggerEnter(other);
                else if (trigger == Trigger.Stay) behaviour.InvokeTriggerStay(other);
                else behaviour.InvokeTriggerExit(other);
            }
        }

        private void RingTimers(float deltaTime)
        {
            // Timers set while ringing wait for the next step.
            var count = timers.Count;
            for (var i = 0; i < count; i++)
            {
                var timer = timers[i];
                var owner = timer.Owner;
                if (owner == null || owner.life != timer.Life || !Listens(owner)) continue;
                timer.Remaining -= deltaTime;
                if (timer.Remaining > TimerSlack)
                {
                    timers[i] = timer;
                    continue;
                }

                // A repeating timer rings at most once a step and does not pile up what it missed.
                if (timer.Interval > 0) timer.Remaining = math.max(timer.Remaining + timer.Interval, 0);
                else timer.Owner = null;
                timers[i] = timer;
                owner.InvokeTimer(timer.Id);
            }

            var kept = 0;
            for (var i = 0; i < timers.Count; i++)
            {
                var timer = timers[i];
                if (timer.Owner != null && timer.Owner.life == timer.Life && !timer.Owner.removed) timers[kept++] = timer;
            }

            timers.RemoveRange(kept, timers.Count - kept);
        }

        private void Flush(float deltaTime)
        {
            var kept = 0;
            for (var i = 0; i < delayed.Count; i++)
            {
                var wait = delayed[i];
                wait.Remaining -= deltaTime;
                if (wait.Remaining <= TimerSlack) doomed.Add(wait.Entity);
                else if (World.IsAlive(wait.Entity)) delayed[kept++] = wait;
            }

            delayed.RemoveRange(kept, delayed.Count - kept);
            // OnDestroy may destroy more; the list grows while it is walked.
            for (var i = 0; i < doomed.Count; i++)
            {
                var entity = doomed[i];
                if (!World.IsAlive(entity)) continue;
                for (var behaviour = HeadOf(entity); behaviour != null; behaviour = behaviour.nextOnEntity)
                    if (!behaviour.removed) Remove(behaviour);
                if (TagOf(entity) != null) Untag(entity.Index);
                if ((uint)entity.Index < (uint)heads.Length) heads[entity.Index] = null;
                World.DestroyEntity(entity);
            }

            doomed.Clear();
        }

        private void Remove(FlintBehaviour behaviour)
        {
            behaviour.removed = true;
            removals++;
            behaviour.InvokeDestroy();
            var index = behaviour.entity.Index;
            if (!World.IsAlive(behaviour.entity) && HeadOf(behaviour.entity) != null) heads[index] = null;
        }

        // Takes removed behaviours out of the list, and only then lets their objects be used again.
        private void Compact()
        {
            if (removals == 0) return;
            var kept = 0;
            for (var i = 0; i < active.Count; i++)
            {
                var behaviour = active[i];
                if (behaviour.removed) Release(behaviour);
                else active[kept++] = behaviour;
            }

            active.RemoveRange(kept, active.Count - kept);
        }

        private void Release(FlintBehaviour behaviour)
        {
            removals--;
            // Timers of this life must not ring for the next one.
            behaviour.life++;
            behaviour.nextOnEntity = null;
            behaviour.pool?.Free[behaviour.poolSlot].Push(behaviour);
        }

        private void Attach(Entity entity, FlintBehaviour behaviour)
        {
            var type = behaviour.GetType();
            if (!orders.TryGetValue(type, out var order))
            {
                var attribute = (FlintOrderAttribute)Attribute.GetCustomAttribute(type, typeof(FlintOrderAttribute));
                orders.Add(type, order = attribute?.Order ?? 0);
            }

            behaviour.scene = this;
            behaviour.entity = entity;
            behaviour.order = order;
            behaviour.nextOnEntity = null;
            Cover(entity.Index);
            // The chain of an entity is in execution order too, for the callbacks that walk it.
            var head = HeadOf(entity);
            if (head == null || head.order > order)
            {
                behaviour.nextOnEntity = head;
                heads[entity.Index] = behaviour;
            }
            else
            {
                while (head.nextOnEntity != null && head.nextOnEntity.order <= order) head = head.nextOnEntity;
                behaviour.nextOnEntity = head.nextOnEntity;
                head.nextOnEntity = behaviour;
            }

            pending.Add(behaviour);
        }

        private FlintBehaviour HeadOf(Entity entity)
        {
            if ((uint)entity.Index >= (uint)heads.Length) return null;
            var head = heads[entity.Index];
            return head != null && head.entity == entity ? head : null;
        }

        private void Cover(int index)
        {
            if (index < heads.Length) return;
            var size = Math.Max(index + 1, heads.Length * 2);
            Array.Resize(ref heads, size);
            Array.Resize(ref slots, size);
        }

        private void Untag(int index)
        {
            var at = slots[index].At;
            var last = tagged[tagged.Count - 1];
            tagged[at] = last;
            slots[last.Index].At = at;
            tagged.RemoveAt(tagged.Count - 1);
            slots[index] = default;
        }

        private void ThrowIfDisposed()
        {
            if (detector == null) throw new ObjectDisposedException(nameof(BehaviourScene));
        }

        private enum Trigger
        {
            Enter,
            Stay,
            Exit,
        }

        private struct Timer
        {
            public FlintBehaviour Owner;
            public int Life;
            public int Id;
            public float Remaining;
            public float Interval;
        }

        private struct Delayed
        {
            public Entity Entity;
            public float Remaining;
        }

        private struct Slot
        {
            public Entity Owner;
            public string Tag;
            public int At;
        }
    }
}
