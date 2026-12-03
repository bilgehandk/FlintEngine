using System;
using Flint.Core;
using Unity.Mathematics;

namespace Game.Gems
{
    // snippet:gems-keeper
    /// <summary>Spawns gems from the prefab chosen in the Inspector and counts the ones taken.</summary>
    [Serializable]
    public sealed class GemKeeper : FlintBehaviour
    {
        /// <summary>The prefab of a gem.</summary>
        public FlintPrefabRef gem;
        /// <summary>Gems on the field at the same time.</summary>
        public int gemsAtOnce = 3;
        /// <summary>Half the size of the rectangle gems appear in.</summary>
        public float2 area = new float2(7, 4);
        [NonSerialized] public int score;

        protected override void Start()
        {
            Scene.Prewarm(gem, gemsAtOnce + 1);
            for (var i = 0; i < gemsAtOnce; i++) Spawn();
        }

        /// <summary>Counts a gem that was picked up and puts a new one down.</summary>
        public void Take(Entity taken)
        {
            score++;
            PlaySound("pickup", 0.6f);
            Destroy(taken);
            Spawn();
        }

        // Somewhere in the lower part of the arena that is not inside a wall.
        private void Spawn()
        {
            var walls = Scene.Level.Collision;
            float2 at;
            do at = new float2(Random.Range(-area.x, area.x), Random.Range(-area.y, -area.y * 0.4f));
            while (walls.IsSolid(walls.CellAt(at - 0.4f)) || walls.IsSolid(walls.CellAt(at + 0.4f)));
            Instantiate(gem, at);
        }

        protected override void OnGUI(Ui ui)
        {
            ui.Label(ui.Place(UiAnchor.TopLeft, new float2(18, 5), new float2(2, -2)), "SCORE", 4.5f, TextAlign.Left);
            ui.Number(ui.Place(UiAnchor.TopLeft, new float2(10, 5), new float2(20, -2)), score, 4.5f, TextAlign.Left);
        }
    }
    // endsnippet
}
