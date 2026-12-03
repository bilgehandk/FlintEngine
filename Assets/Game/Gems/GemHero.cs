using System;
using Flint.Core;
using Unity.Mathematics;

namespace Game.Gems
{
    // snippet:gems-hero
    /// <summary>Walks with the keys or towards a held finger. Its speed is set in the Inspector.</summary>
    [Serializable]
    public sealed class GemHero : FlintBehaviour
    {
        /// <summary>World units walked in a second.</summary>
        public float speed = 6;

        protected override void Update()
        {
            var move = Input.Move;
            if (math.all(move == 0) && Input.GetButton(InputButton.Pointer))
            {
                var pull = Input.mousePosition - Position;
                if (math.length(pull) > 0.2f) move = math.normalize(pull);
            }

            Velocity = move * speed;
        }

        protected override void OnTriggerEnter2D(Entity other)
        {
            if (Scene.CompareTag(other, "gem")) Scene.GetBehaviour<GemKeeper>(Scene.FindWithTag("keeper")).Take(other);
        }
    }
    // endsnippet
}
