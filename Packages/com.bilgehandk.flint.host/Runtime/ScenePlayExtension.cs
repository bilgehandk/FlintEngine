using System;
using Flint.Core;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// What a package adds to <see cref="ScenePlayApp"/> so that it can play scenes with things the host does not know,
    /// such as the meshes of Flint 3D. The app owns it and disposes it.
    /// </summary>
    public interface IScenePlayExtension : IDisposable
    {
        /// <summary>Adds its components to the schema, unless it has them already.</summary>
        void Register(ComponentSchema schema);

        /// <summary>Starts loading what it needs.</summary>
        void Load(IAssetProvider assets);

        /// <summary>Whether everything arrived, successfully or not.</summary>
        bool IsLoaded { get; }

        /// <summary>Makes what it loaded and returns the names a scene may use for it. Throws for what failed.</summary>
        IAssetNames Build();

        /// <summary>
        /// A timeline was put on an entity of the scene and is about to play: whatever of the extension's the entity has
        /// is remembered as what the tracks are relative to.
        /// </summary>
        void StartTimeline(World world, Entity entity, TimelineLibrary clips, TimelineId clip);

        /// <summary>
        /// Runs in every step, after the timelines have advanced by <paramref name="deltaTime"/> seconds; 0 when they
        /// were only posed at their start.
        /// </summary>
        void PoseTimelines(World world, TimelineView clips, float deltaTime);

        /// <summary>Prepares its picture of the world for a frame.</summary>
        void Render(World world, RenderFrame frame);

        /// <summary>The picture under the sprites, or null.</summary>
        IUnderlay Underlay { get; }
    }

    /// <summary>The form of an <see cref="IScenePlayExtension"/> a <see cref="ScenePlayAsset"/> keeps.</summary>
    public abstract class ScenePlayExtensionAsset : ScriptableObject
    {
        /// <summary>Makes a new extension.</summary>
        public abstract IScenePlayExtension Create();
    }
}
