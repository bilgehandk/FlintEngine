using Flint.Core;

namespace Flint.Host
{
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
}
