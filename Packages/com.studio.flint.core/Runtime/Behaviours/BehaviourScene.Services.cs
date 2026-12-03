using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Flint.Core
{
    /// <content>What behaviours reach for besides entities: camera, time scale, drawing, sound and effects.</content>
    public sealed partial class BehaviourScene
    {
        private readonly Dictionary<string, FlintPrefab> registered = new Dictionary<string, FlintPrefab>(StringComparer.Ordinal);
        private GestureRecognizer gestures;
        private CameraShake shake = CameraShake.Create(0.3f);
        private ComponentStore<SpriteAnimation2D> animations;
        private AnimationLibrary clips;
        private SoundId music;
        private float musicVolume = 1;
        private bool soundOn = true;
        private float timeScale = 1;
        private float aspect = 1;
        private TweenSequences sequences;
        private ComponentStore<TweenSequence2D> playing;
        // How often Clear destroys what OnDestroy made before it stops telling.
        private const int ClearRounds = 8;

        /// <summary>Where wishes to vibrate go; the host gives it. Null means nothing shakes.</summary>
        public HapticQueue Haptics { get; set; }

        /// <summary>Asks the device to shake once this frame, if it can.</summary>
        public void Vibrate(Haptic strength) => Haptics?.Play(strength);

        /// <summary>The camera the host draws with.</summary>
        public Camera2D Camera { get; set; } = new Camera2D(0, 5);

        /// <summary>Width of the screen divided by its height; the host keeps it up to date.</summary>
        public float Aspect
        {
            get => aspect;
            set => aspect = value > 0 && !float.IsInfinity(value) ? value : 1;
        }

        /// <summary>How fast the game runs, like <c>Time.timeScale</c>: 0 pauses it. The host applies it.</summary>
        public float TimeScale
        {
            get => timeScale;
            set
            {
                if (!(value >= 0) || float.IsPositiveInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
                timeScale = value;
            }
        }

        /// <summary>
        /// Whether up, down and the primary button move through and press the interface. Turn it off while those keys
        /// belong to the game; pointer and touch still work.
        /// </summary>
        public bool GuiTakesKeys { get; set; } = true;

        /// <summary>Whatever runs the scene, so behaviours can reach it through <c>Game&lt;T&gt;()</c>.</summary>
        public object Context { get; set; }

        /// <summary>The sprites of the game.</summary>
        public SpriteLibrary Sprites { get; set; }

        /// <summary>The animation clips of the game. Setting them makes the scene advance sprite animations.</summary>
        public AnimationLibrary Clips
        {
            get => clips;
            set
            {
                clips = value;
                if (value != null && animations == null)
                    animations = World.Find<SpriteAnimation2D>() ?? World.Register<SpriteAnimation2D>(capacity);
            }
        }

        /// <summary>The particle effects of the game.</summary>
        public ParticlePool Particles { get; set; }

        /// <summary>The queue sounds are played through.</summary>
        public AudioQueue Audio { get; set; }

        /// <summary>The names of the sounds.</summary>
        public SoundCatalog Sounds { get; set; }

        /// <summary>The music player of the host.</summary>
        public MusicPlayer Music { get; set; }

        /// <summary>The camera shake, by reference so that it can be tuned in place.</summary>
        public ref CameraShake Shake => ref shake;

        /// <summary>Whether sounds and music are heard.</summary>
        public bool SoundOn
        {
            get => soundOn;
            set
            {
                soundOn = value;
                ApplyMusic(0.3f);
            }
        }

        /// <summary>Makes a prefab reachable under the identifier a <see cref="FlintPrefabRef"/> holds.</summary>
        public void RegisterPrefab(string guid, FlintPrefab prefab)
        {
            if (string.IsNullOrEmpty(guid)) throw new ArgumentException("A prefab needs an identifier.", nameof(guid));
            registered[guid] = prefab ?? throw new ArgumentNullException(nameof(prefab));
        }

        /// <summary>The prefab a reference names.</summary>
        public FlintPrefab Resolve(FlintPrefabRef reference)
        {
            if (!reference.IsSet) throw new InvalidOperationException("No prefab was chosen for this field.");
            return registered.TryGetValue(reference.guid, out var prefab)
                ? prefab
                : throw new InvalidOperationException($"The prefab {reference.guid} was not baked with the scene.");
        }

        /// <summary>Makes an entity from a prefab chosen in the Inspector.</summary>
        public Entity Instantiate(FlintPrefabRef reference, float2 position) => Instantiate(Resolve(reference), position);

        /// <summary>Prewarms a prefab chosen in the Inspector.</summary>
        public void Prewarm(FlintPrefabRef reference, int count) => Prewarm(Resolve(reference), count);

        /// <summary>The position of an entity, by reference.</summary>
        public ref float2 PositionOf(Entity entity) => ref positions.Get(entity).Value;

        /// <summary>Moves an entity at once: unlike writing its position, nothing is drawn on the way there.</summary>
        public void Teleport(Entity entity, float2 position)
        {
            positions.Get(entity).Value = position;
            if (previous.Has(entity)) previous.Get(entity).Value = position;
        }

        /// <summary>Gives an entity a component, replacing one of the same type, like <c>AddComponent</c>.</summary>
        public void Set<T>(Entity entity, in T component) where T : unmanaged
        {
            var store = World.Store<T>();
            if (store.Has(entity)) store.Set(entity, component);
            else store.Add(entity, component);
        }

        /// <summary>A white sprite of the given name at its natural size, for prefabs and new entities.</summary>
        public Sprite2D NewSprite(string name, short layer = 0)
        {
            if (Sprites == null) throw new InvalidOperationException("The scene has no sprites.");
            return new Sprite2D { Sprite = Sprites.Find(name), Color = uint.MaxValue, Scale = 1, Layer = layer };
        }

        /// <summary>Plays an animation clip on an entity that has a sprite.</summary>
        public void PlayAnimation(Entity entity, string clip)
        {
            if (clips == null) throw new InvalidOperationException("The scene has no animation clips.");
            var animation = SpriteAnimation2D.Play(clips.Find(clip));
            if (animations.Has(entity)) animations.Set(entity, animation);
            else animations.Add(entity, animation);
        }

        /// <summary>
        /// Adds tweens that play one after the other, like a DOTween sequence; see <see cref="TweenSequences.Add"/>. Make
        /// sequences when the game loads: <see cref="Clear"/> forgets them.
        /// </summary>
        public SequenceId AddSequence(IReadOnlyList<Tween2D> steps, bool loop = false)
        {
            ThrowIfDisposed();
            if (playing == null) playing = World.Find<TweenSequence2D>() ?? World.Register<TweenSequence2D>(capacity);
            return (sequences ??= new TweenSequences()).Add(steps, loop);
        }

        /// <summary>Plays a sequence on an entity from its first step.</summary>
        public void PlaySequence(Entity entity, SequenceId sequence)
        {
            if (sequences == null || sequence.Value == 0) throw new InvalidOperationException("There is no such sequence.");
            if (!tweens.Has(entity)) tweens.Add(entity, default);
            Set(entity, TweenSequence2D.Play(sequence));
        }

        /// <summary>Plays a sound by name; silent when there is no such clip or the sound is off.</summary>
        public void PlaySound(string name, float volume = 1)
        {
            if (soundOn && Audio != null && Sounds != null && Sounds.TryFind(name, out var sound)) Audio.Play(sound, volume);
        }

        /// <summary>Plays a music track by name, fading over from the one before; the same track only changes volume.</summary>
        public void PlayMusic(string name, float volume = 1)
        {
            if (Sounds == null || !Sounds.TryFind(name, out var track)) return;
            music = track;
            musicVolume = volume;
            ApplyMusic(0.5f);
        }

        /// <summary>Fades the music out.</summary>
        public void StopMusic()
        {
            music = default;
            ApplyMusic(0.5f);
        }

        /// <summary>Bursts a particle effect by name; nothing happens without <see cref="Particles"/>.</summary>
        public void Burst(string effect, float2 position)
        {
            if (Particles != null) Particles.Burst(Particles.Find(effect), position);
        }

        /// <summary>Shakes the camera; <paramref name="trauma"/> adds up to 1.</summary>
        public void ShakeCamera(float trauma) => shake.Add(trauma);

        /// <summary>How far the shake moves the camera in this frame.</summary>
        public float2 ShakeOffset(float alpha) => shake.OffsetAt(alpha);

        /// <summary>Calls <c>OnRender</c> on every running behaviour.</summary>
        public void Render(float alpha)
        {
            ThrowIfDisposed();
            for (var i = 0; i < active.Count; i++)
                if (Listens(active[i])) active[i].InvokeRender(alpha);
        }

        /// <summary>
        /// Calls <c>OnGUI</c> on every running behaviour, between <see cref="Ui.Begin"/> and <see cref="Ui.End"/>. While
        /// it runs, <see cref="Input"/> is the input of the frame, so keys work in menus also when the game is paused.
        /// </summary>
        public void DrawGui(Ui ui, in InputState frameInput)
        {
            ThrowIfDisposed();
            if (ui == null) throw new ArgumentNullException(nameof(ui));
            var step = Input;
            Input = new FlintInput(frameInput, default, false);
            try
            {
                for (var i = 0; i < active.Count; i++)
                    if (Listens(active[i])) active[i].InvokeGui(ui);
            }
            finally
            {
                Input = step;
            }
        }

        /// <summary>
        /// Destroys every entity of the world, like loading a scene again: behaviours get <c>OnDestroy</c>, and timers,
        /// contacts, particles, shake and time scale start over. Not allowed during a step.
        /// </summary>
        public void Clear()
        {
            ThrowIfDisposed();
            if (stepping) throw new InvalidOperationException("The scene cannot be cleared during a step.");
            // OnDestroy may make more entities, which are destroyed in turn.
            for (var round = 0; World.EntityCount > 0; round++)
            {
                using var all = new NativeList<Entity>(World.EntityCount, Allocator.Temp);
                World.CollectEntities(all);
                for (var i = 0; i < all.Length; i++) doomed.Add(all[i]);
                Admit();
                // Whoever keeps coming back after that many rounds goes without being told.
                if (round >= ClearRounds)
                    for (var i = 0; i < active.Count; i++)
                        if (!active[i].removed)
                        {
                            active[i].removed = true;
                            removals++;
                        }

                Flush(0);
                Compact();
            }

            Admit();
            Compact();
            sequences?.Dispose();
            sequences = null;
            doomed.Clear();
            delayed.Clear();
            timers.Clear();
            tagged.Clear();
            pools.Clear();
            registered.Clear();
            Array.Clear(slots, 0, slots.Length);
            tracker.Clear();
            gestures = default;
            shake.Reset();
            Particles?.Clear();
            timeScale = 1;
            GuiTakesKeys = true;
        }

        private FlintInput ReadInput(in InputState input, float deltaTime)
        {
            var gestured = gestures.Update(input, deltaTime, aspect, out var gesture);
            return new FlintInput(input, gesture, gestured);
        }

        private void Animate(float deltaTime)
        {
            if (clips == null || animations.Count == 0) return;
            new AnimateSpritesJob { Animations = animations.View(), Sprites = sprites.View(), Clips = clips.Table.View(), DeltaTime = deltaTime }.Run();
        }

        private void ApplyMusic(float fade)
        {
            if (Music == null) return;
            if (soundOn && music.Value != 0) Music.Play(music, fade, musicVolume);
            else Music.Stop(fade);
        }
    }
}
