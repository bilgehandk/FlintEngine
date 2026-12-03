using System;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <summary>
    /// A script on an entity, written like a Unity <c>MonoBehaviour</c>: override <see cref="Awake"/>,
    /// <see cref="Start"/>, <see cref="Update"/> and the other callbacks and attach it with
    /// <see cref="BehaviourScene.Add{T}"/>. <see cref="Update"/> runs once per fixed simulation step, so
    /// <c>Time.deltaTime</c> is constant and the same input always gives the same game.
    /// </summary>
    /// <remarks>
    /// Behaviours are meant for the tens or hundreds of things that have rules of their own. Use components and jobs
    /// for crowds of thousands that all do the same.
    /// </remarks>
    [Serializable]
    public abstract class FlintBehaviour
    {
        internal BehaviourScene scene;
        internal Entity entity;
        internal FlintBehaviour nextOnEntity;
        internal PrefabPool pool;
        internal int poolSlot;
        internal int order;
        internal int life;
        internal bool started;
        internal bool removed;

        /// <summary>The entity this behaviour is attached to.</summary>
        public Entity Entity => entity;

        /// <summary>A disabled behaviour gets no callbacks, and its timers wait.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>The scene the behaviour runs in.</summary>
        protected BehaviourScene Scene => scene ?? throw new InvalidOperationException($"{GetType().Name} is not attached to a scene yet.");

        /// <summary>Time of the running step, like Unity's <c>Time</c>.</summary>
        protected FlintTime Time => Scene.Time;

        /// <summary>Input of the running step, like Unity's <c>Input</c>.</summary>
        protected FlintInput Input => Scene.Input;

        /// <summary>The scene's seeded random numbers, like Unity's <c>Random</c>.</summary>
        protected SceneRandom Random => Scene.Random;

        /// <summary>Timers that call <see cref="OnTimer"/>; the replacement for <c>Invoke</c> and waiting coroutines.</summary>
        protected FlintTimers Timer => new FlintTimers(this);

        /// <summary>
        /// Position of the entity in world units, like <c>transform.position</c>. It is a reference into the component
        /// storage: use it at once and do not keep it across <see cref="Instantiate"/> or adding components.
        /// </summary>
        protected ref float2 Position => ref Scene.PositionOf(entity);

        /// <summary>Velocity in world units per second. Setting it makes the entity move by itself.</summary>
        protected float2 Velocity
        {
            get => Scene.VelocityOf(entity);
            set => Scene.SetVelocity(entity, value);
        }

        /// <summary>The sprite of the entity; it has to have one.</summary>
        protected ref Sprite2D Sprite => ref Get<Sprite2D>();

        /// <summary>
        /// A component of this entity, by reference, like <c>GetComponent</c> but without a copy to write back. Throws
        /// when the entity has none.
        /// </summary>
        protected ref T Get<T>() where T : unmanaged => ref Scene.World.Store<T>().Get(entity);

        /// <summary>Gives this entity a component, replacing one of the same type, like <c>AddComponent</c>.</summary>
        protected void Set<T>(in T component) where T : unmanaged => Scene.Set(entity, component);

        /// <summary>Moves this entity at once, without interpolating from where it was.</summary>
        protected void Teleport(float2 position) => Scene.Teleport(entity, position);

        /// <summary>Destroys an entity at the end of the step, or after <paramref name="delay"/> seconds.</summary>
        protected void Destroy(Entity target, float delay = 0) => Scene.Destroy(target, delay);

        /// <summary>Makes an entity from a prefab at a position.</summary>
        protected Entity Instantiate(FlintPrefab prefab, float2 position) => Scene.Instantiate(prefab, position);

        /// <summary>Makes an entity from a prefab chosen in the Inspector.</summary>
        protected Entity Instantiate(FlintPrefabRef prefab, float2 position) => Scene.Instantiate(prefab, position);

        /// <summary>Called at once when the behaviour is attached.</summary>
        protected virtual void Awake() { }

        /// <summary>Called before the first <see cref="Update"/>.</summary>
        protected virtual void Start() { }

        /// <summary>Called once per fixed step, before things move.</summary>
        protected virtual void Update() { }

        /// <summary>Called once per fixed step, after movement and collision callbacks.</summary>
        protected virtual void LateUpdate() { }

        /// <summary>Called when the entity is destroyed.</summary>
        protected virtual void OnDestroy() { }

        /// <summary>The entity's collider has started to overlap another's.</summary>
        protected virtual void OnTriggerEnter2D(Entity other) { }

        /// <summary>Called every step the colliders overlap, the first one included.</summary>
        protected virtual void OnTriggerStay2D(Entity other) { }

        /// <summary>The overlap is over. <paramref name="other"/> may have been destroyed meanwhile.</summary>
        protected virtual void OnTriggerExit2D(Entity other) { }

        /// <summary>The entity's <see cref="TileBody2D"/> ran into solid tiles of the scene's level.</summary>
        protected virtual void OnWallHit(TileHits hits) { }

        /// <summary>A timer set through <see cref="Timer"/> rang.</summary>
        protected virtual void OnTimer(int id) { }

        /// <summary>Called once per frame before drawing, also while the game is paused; place the camera here.</summary>
        protected virtual void OnRender(float alpha) { }

        /// <summary>
        /// Draws the interface of the behaviour, like Unity's <c>OnGUI</c>: called once per frame, also while the game
        /// is paused. Buttons answer here.
        /// </summary>
        protected virtual void OnGUI(Ui ui) { }

        /// <summary>The game that runs the scene, as given to <see cref="BehaviourScene.Context"/>.</summary>
        protected T Game<T>() where T : class => Scene.Context as T;

        /// <summary>Plays a sound by name; silent when the game has no such clip or the sound is off.</summary>
        protected void PlaySound(string name, float volume = 1) => Scene.PlaySound(name, volume);

        /// <summary>Bursts a particle effect by name.</summary>
        protected void Burst(string effect, float2 position) => Scene.Burst(effect, position);

        /// <summary>Plays an animation clip on this entity's sprite.</summary>
        protected void PlayAnimation(string clip) => Scene.PlayAnimation(entity, clip);

        /// <summary>Plays a sequence of tweens on this entity, see <see cref="BehaviourScene.AddSequence"/>.</summary>
        protected void PlaySequence(SequenceId sequence) => Scene.PlaySequence(entity, sequence);

        internal void InvokeRender(float alpha) => OnRender(alpha);
        internal void InvokeGui(Ui ui) => OnGUI(ui);
        internal void InvokeAwake() => Awake();
        internal void InvokeStart() => Start();
        internal void InvokeUpdate() => Update();
        internal void InvokeLateUpdate() => LateUpdate();
        internal void InvokeDestroy() => OnDestroy();
        internal void InvokeTriggerEnter(Entity other) => OnTriggerEnter2D(other);
        internal void InvokeTriggerStay(Entity other) => OnTriggerStay2D(other);
        internal void InvokeTriggerExit(Entity other) => OnTriggerExit2D(other);
        internal void InvokeWallHit(TileHits hits) => OnWallHit(hits);
        internal void InvokeTimer(int id) => OnTimer(id);
    }

    /// <summary>
    /// Runs a behaviour class before or after others: lower numbers run first, the default is 0. Behaviours with the
    /// same number run in the order they were attached.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class FlintOrderAttribute : Attribute
    {
        /// <summary>Creates the attribute.</summary>
        public FlintOrderAttribute(int order) => Order = order;

        /// <summary>The position in the execution order.</summary>
        public int Order { get; }
    }
}
