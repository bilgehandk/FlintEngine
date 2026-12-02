using System;
using System.Collections.Generic;
using Flint.Core;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>The shape of an authored collider.</summary>
    public enum FlintShape
    {
        /// <summary>The entity has no collider.</summary>
        None,
        /// <summary>A box.</summary>
        Box,
        /// <summary>A circle.</summary>
        Circle,
    }

    /// <summary>A collider as the Inspector shows it. Sizes are in world units before the object's scale.</summary>
    [Serializable]
    public sealed class FlintColliderData
    {
        /// <summary>None, box or circle.</summary>
        public FlintShape shape;
        /// <summary>Width and height of a box.</summary>
        public Vector2 size = Vector2.one;
        /// <summary>Radius of a circle.</summary>
        public float radius = 0.5f;
        /// <summary>Centre relative to the entity.</summary>
        public Vector2 offset;
        /// <summary>Bits of the layers the collider is on.</summary>
        public uint layers = 1;
        /// <summary>Bits of the layers it touches.</summary>
        public uint mask = uint.MaxValue;
    }

    /// <summary>One baked entity.</summary>
    [Serializable]
    public sealed class FlintEntityData
    {
        /// <summary>The name of the object it came from.</summary>
        public string name;
        /// <summary>The tag, or empty.</summary>
        public string tag;
        /// <summary>Position in world units.</summary>
        public Vector2 position;
        /// <summary>Counter clockwise rotation in degrees.</summary>
        public float rotation;
        /// <summary>Scale of the object.</summary>
        public Vector2 scale = Vector2.one;
        /// <summary>Name of the sprite in the atlas, or empty.</summary>
        public string sprite;
        /// <summary>Tint.</summary>
        public Color32 color = new Color32(255, 255, 255, 255);
        /// <summary>Sorting layer.</summary>
        public int layer;
        /// <summary>Name of the animation clip that plays, or empty.</summary>
        public string animation;
        /// <summary>The collider.</summary>
        public FlintColliderData collision = new FlintColliderData();
        /// <summary>Whether the walls of the level stop it.</summary>
        public bool tileBody;
        /// <summary>Width and height of the part walls stop.</summary>
        public Vector2 bodySize = Vector2.one;
        /// <summary>Starting velocity.</summary>
        public Vector2 velocity;
        /// <summary>The scripts with their Inspector values.</summary>
        [SerializeReference] public List<FlintBehaviour> behaviours = new List<FlintBehaviour>();
    }

    /// <summary>A baked prefab, found by the identifier of its asset.</summary>
    [Serializable]
    public sealed class FlintPrefabData
    {
        /// <summary>The identifier of the prefab asset.</summary>
        public string guid;
        /// <summary>What its instances are made of.</summary>
        public FlintEntityData entity;
    }

    /// <summary>Everything baked from an authored scene.</summary>
    [Serializable]
    public sealed class FlintLevelData
    {
        /// <summary>The entities of the scene, in hierarchy order.</summary>
        public List<FlintEntityData> entities = new List<FlintEntityData>();
        /// <summary>The prefabs the scene's scripts refer to.</summary>
        public List<FlintPrefabData> prefabs = new List<FlintPrefabData>();
    }
}
