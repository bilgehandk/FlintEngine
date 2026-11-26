using Flint.Core;

namespace Flint.Host
{
    /// <summary>The game side of the host loop. Implementations only see Flint.Core types.</summary>
    public interface IFlintApp
    {
        /// <summary>Called once: register components and create the initial entities.</summary>
        void Initialize(World world);

        /// <summary>Advances the simulation by exactly one fixed step.</summary>
        void FixedStep(World world, float deltaTime);

        /// <summary>
        /// Prepares the frame. <paramref name="alpha"/> interpolates between the last two steps.
        /// Whatever <paramref name="sprites"/> holds afterwards is drawn; it keeps its content until the next <c>Prepare</c>.
        /// </summary>
        void Render(World world, float alpha, SpriteRenderQueue sprites);
    }
}
