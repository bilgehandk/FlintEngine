using System.Collections.Generic;
using Flint.Core;
using UnityEngine;

namespace Flint.Host
{
    /// <summary>
    /// Describes one entity in the Unity editor: place the object in the Scene view, pick a sprite, add scripts. Playing
    /// or building the scene bakes it into data and removes the object, so no game object per entity exists at run time.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Flint/Flint Entity")]
    public sealed class FlintEntity : MonoBehaviour
    {
        /// <summary>The tag of the entity, for <c>CompareTag</c> and <c>FindWithTag</c>.</summary>
        public string entityTag;
        /// <summary>A sprite whose name is in the atlas.</summary>
        public Sprite sprite;
        /// <summary>Tint.</summary>
        public Color32 color = new Color32(255, 255, 255, 255);
        /// <summary>Sorting layer; higher draws on top.</summary>
        public int sortingOrder;
        /// <summary>Name of an animation clip to play, or empty.</summary>
        public string animationClip;
        /// <summary>The collider.</summary>
        public FlintColliderData collision = new FlintColliderData();
        /// <summary>Whether the walls of the level stop it.</summary>
        public bool tileBody;
        /// <summary>Width and height of the part walls stop.</summary>
        public Vector2 bodySize = Vector2.one;
        /// <summary>Starting velocity.</summary>
        public Vector2 velocity;
        /// <summary>The scripts of the entity; their public fields show in the Inspector.</summary>
        [SerializeReference] public List<FlintBehaviour> behaviours = new List<FlintBehaviour>();
    }
}
