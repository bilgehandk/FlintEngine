using Flint.Core;
using Flint.Host;
using Game.Duel;
using Unity.Mathematics;

namespace Game.Editor
{
    /// <summary>Takes the pictures of the card duel for the documentation: the menu, a drag, a table and the end.</summary>
    public static class DuelCapture
    {
        private const int Width = 540;
        private const int Height = 960;

        /// <summary>Writes duel-menu, duel-drag, duel-play and duel-over as PNG files.</summary>
        public static void Capture(string folder)
        {
            using var session = new CaptureSession(Width, Height, DuelSetup.MaterialPath, DuelSetup.Background,
                assets => new DuelGame(assets, new MemorySaveStore()));
            var game = (DuelGame)session.App;
            session.Run(30);
            session.Save(folder, "duel-menu");
            session.Click(new float2(0.5f, 0.5f));
            session.Run(40);
            // A few turns, each side taking the computer's choices, put cards on the table.
            for (var turn = 0; turn < 3; turn++) Turn(session, game);
            DuelOpponent.TryChoose(game.Director.State, out var hand, out var column);
            if (hand >= 0)
            {
                var from = Screen(DuelLayout.Hand(hand, game.Director.State.Bottom.Hand.Length));
                var to = Screen(DuelLayout.Board.Center(new int2(column, 0)));
                session.Hold(from);
                session.Hold(math.lerp(from, to, 0.5f));
                session.Hold(math.lerp(from, to, 0.7f));
                session.Run(10);
                session.Save(folder, "duel-drag");
                session.Hold(to);
                session.Release();
            }

            session.Run(30);
            session.Save(folder, "duel-play");
            for (var turn = 0; turn < DuelRules.Turns && game.Director.Phase != DuelPhase.Over; turn++) Turn(session, game);
            session.Run(60);
            session.Save(folder, "duel-over");
        }

        // Plays one turn of the player the way the computer would, and waits for the answer.
        private static void Turn(CaptureSession session, DuelGame game)
        {
            for (var move = 0; move < DuelRules.Columns && game.Director.Phase == DuelPhase.YourTurn; move++)
            {
                if (!DuelOpponent.TryChoose(game.Director.State, out var hand, out var column)) break;
                session.Click(Screen(DuelLayout.Hand(hand, game.Director.State.Bottom.Hand.Length)));
                session.Click(Screen(DuelLayout.Board.Center(new int2(column, 0))));
                session.Run(10);
            }

            if (game.Director.Phase != DuelPhase.YourTurn) return;
            session.Press(InputButton.Start);
            session.Run(1);
            for (var i = 0; i < 600 && game.Director.Phase == DuelPhase.TheirTurn; i++) session.Run(1);
            session.Run(30);
        }

        private static float2 Screen(float2 world)
        {
            const float aspect = (float)Width / Height;
            var half = math.max(9, 4.4f / aspect);
            return world / (2 * half * new float2(aspect, 1)) + 0.5f;
        }
    }
}
