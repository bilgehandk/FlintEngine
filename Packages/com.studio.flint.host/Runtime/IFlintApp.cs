using Flint.Core;

namespace Flint.Host
{
    /// <summary>
    /// An app that spends its first frames loading. The loop simulates nothing past the step that finishes loading, and
    /// that frame's input and time are not given to the game, so a game starts the same however long its content took.
    /// </summary>
    public interface ILoadingApp
    {
        /// <summary>Whether the content is there.</summary>
        bool IsLoaded { get; }
    }

    /// <summary>An app whose game is a <see cref="BehaviourScene"/>, so that tools can show its tags and scripts.</summary>
    public interface ISceneApp
    {
        /// <summary>The scene, or null before the world exists.</summary>
        BehaviourScene Scene { get; }
    }

    /// <summary>An app that makes the device shake. The loop binds its queue before <see cref="IFlintApp.Initialize"/>.</summary>
    public interface IHapticApp
    {
        /// <summary>Gives the app the queue of the loop.</summary>
        void BindHaptics(HapticQueue haptics);
    }

    /// <summary>The device side of vibration.</summary>
    public interface IHapticOutput
    {
        /// <summary>Shakes once.</summary>
        void Play(Haptic strength);
    }

    /// <summary>The game side of the host loop. Implementations only see Flint.Core types and <see cref="RenderFrame"/>.</summary>
    public interface IFlintApp
    {
        /// <summary>Called once: register components and create the initial entities.</summary>
        void Initialize(World world);

        /// <summary>
        /// Advances the simulation by exactly one fixed step. The result must depend only on the world,
        /// <paramref name="input"/> and the app's own deterministic state.
        /// </summary>
        void FixedStep(World world, in InputState input, float deltaTime);

        /// <summary>
        /// Prepares the frame: move <see cref="RenderFrame.Camera"/>, then prepare <see cref="RenderFrame.Sprites"/>.
        /// Whatever the queue holds afterwards is drawn; it keeps its content until the next <c>Prepare</c>.
        /// </summary>
        void Render(World world, RenderFrame frame);
    }

    /// <summary>An app with text fields: while it edits one, the host asks for typing and a phone shows its keyboard.</summary>
    public interface ITextApp
    {
        /// <summary>The text being edited, or null. <see cref="Ui.EditedText"/> of the app's interface.</summary>
        TextBuffer EditedText { get; }
    }
}
