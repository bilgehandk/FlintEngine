using System;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class MusicTests
    {
        private static readonly SoundCatalog Catalog = new SoundCatalog(new[] { "a", "b", "c" }, new[] { 10f, 10f, 10f });
        private static SoundId A => Catalog.Find("a");
        private static SoundId B => Catalog.Find("b");
        private static SoundId C => Catalog.Find("c");

        // The deck that holds a track.
        private static MusicDeck Of(MusicPlayer player, SoundId track)
        {
            for (var i = 0; i < MusicPlayer.Decks; i++)
                if (player.Deck(i).Track.Value == track.Value) return player.Deck(i);
            return default;
        }

        [Test]
        public void ANewPlayer_IsSilent()
        {
            var player = new MusicPlayer();
            Assert.AreEqual(0, player.Current.Value);
            Assert.AreEqual(1, player.Volume);
            for (var i = 0; i < MusicPlayer.Decks; i++) Assert.AreEqual(0, player.Deck(i).Track.Value);
        }

        [Test]
        public void Play_FadesTheTrackIn()
        {
            var player = new MusicPlayer();
            player.Play(A, 2, 0.8f);
            Assert.AreEqual(A.Value, player.Current.Value);
            Assert.AreEqual(0, Of(player, A).Volume);
            player.Update(0.5f);
            Assert.AreEqual(0.2f, Of(player, A).Volume, 1e-6f);
            player.Update(10);
            Assert.AreEqual(0.8f, Of(player, A).Volume, 1e-6f);
        }

        [Test]
        public void WithoutAFade_ChangesAreImmediate()
        {
            var player = new MusicPlayer();
            player.Play(A, 0);
            Assert.AreEqual(1, Of(player, A).Volume);
            player.Stop(0);
            Assert.AreEqual(0, player.Current.Value);
            Assert.AreEqual(0, Of(player, A).Volume);
        }

        [Test]
        public void SwitchingWithoutAFade_LetsTheOldTrackGo()
        {
            var player = new MusicPlayer();
            player.Play(A, 0);
            player.Play(B, 0);
            Assert.AreEqual(1, Of(player, B).Volume, 1e-6f);
            Assert.AreEqual(0, Of(player, A).Track.Value, "a track at no volume must not keep a looping voice busy");
            player.Update(1);
            Assert.AreEqual(0, Of(player, A).Track.Value);
        }

        [Test]
        public void AnotherTrack_CrossfadesOnTheOtherDeck_AndTheOldOneIsLetGo()
        {
            var player = new MusicPlayer();
            player.Play(A, 0);
            player.Play(B, 1);
            player.Update(0.25f);
            Assert.AreEqual(0.75f, Of(player, A).Volume, 1e-6f);
            Assert.AreEqual(0.25f, Of(player, B).Volume, 1e-6f);
            player.Update(0.75f);
            Assert.AreEqual(1, Of(player, B).Volume, 1e-6f);
            Assert.AreEqual(0, Of(player, A).Track.Value, "a silent deck holds nothing");
        }

        [Test]
        public void PlayingTheCurrentTrackAgain_DoesNotRestartIt()
        {
            var player = new MusicPlayer();
            player.Play(A, 0);
            var start = Of(player, A).Start;
            player.Play(A, 1, 0.5f);
            player.Update(1);
            Assert.AreEqual(start, Of(player, A).Start);
            Assert.AreEqual(0.5f, Of(player, A).Volume, 1e-6f);
        }

        [Test]
        public void GoingBackDuringAFade_PicksTheTrackUpWhereItIs()
        {
            var player = new MusicPlayer();
            player.Play(A, 0);
            var start = Of(player, A).Start;
            player.Play(B, 1);
            player.Update(0.5f);
            player.Play(A, 1);
            Assert.AreEqual(start, Of(player, A).Start);
            Assert.AreEqual(0.5f, Of(player, A).Volume, 1e-6f, "from the volume it had");
            player.Update(1);
            Assert.AreEqual(1, Of(player, A).Volume, 1e-6f);
            Assert.AreEqual(0, Of(player, B).Track.Value);
        }

        [Test]
        public void AThirdTrack_ReplacesTheQuieterDeck()
        {
            var player = new MusicPlayer();
            player.Play(A, 0);
            player.Play(B, 1);
            player.Update(0.75f);
            player.Play(C, 1);
            Assert.AreEqual(0, Of(player, A).Track.Value, "a quarter loud, it makes room");
            Assert.AreEqual(0.75f, Of(player, B).Volume, 1e-6f);
            Assert.AreEqual(C.Value, player.Current.Value);
        }

        [Test]
        public void TheSameDeck_StartsAnewForANewTrack()
        {
            var player = new MusicPlayer();
            player.Play(A, 0);
            var first = Of(player, A).Start;
            player.Stop(0);
            player.Play(A, 0);
            Assert.AreNotEqual(first, Of(player, A).Start, "after stopping it begins again");
        }

        [Test]
        public void Stop_FadesOut()
        {
            var player = new MusicPlayer();
            player.Play(A, 0);
            player.Stop(2);
            Assert.AreEqual(0, player.Current.Value);
            player.Update(1);
            Assert.AreEqual(0.5f, Of(player, A).Volume, 1e-6f);
            player.Update(1);
            Assert.AreEqual(0, Of(player, A).Track.Value);
        }

        [Test]
        public void Volume_ScalesEveryDeck_AndStaysBetweenZeroAndOne()
        {
            var player = new MusicPlayer { Volume = 0.5f };
            player.Play(A, 0, 0.5f);
            Assert.AreEqual(0.25f, Of(player, A).Volume, 1e-6f);
            player.Volume = 7;
            Assert.AreEqual(1, player.Volume);
            player.Volume = -1;
            Assert.AreEqual(0, player.Volume);
            player.Volume = float.NaN;
            Assert.AreEqual(0, player.Volume, "ignored");
            Assert.AreEqual(A.Value, Of(player, A).Track.Value, "muted music keeps playing");
        }

        [Test]
        public void UnusualArguments_AreHarmless()
        {
            var player = new MusicPlayer();
            player.Play(default);
            Assert.AreEqual(0, player.Current.Value);
            player.Play(A, float.NaN, float.NaN);
            Assert.AreEqual(1, Of(player, A).Volume);
            player.Play(B, -1, 5);
            Assert.AreEqual(1, Of(player, B).Volume);
            player.Play(C, 1);
            player.Update(-1);
            player.Update(float.NaN);
            Assert.AreEqual(0, Of(player, C).Volume);
            Assert.Throws<ArgumentOutOfRangeException>(() => player.Deck(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => player.Deck(-1));
        }

        [Test]
        public void Updating_AllocatesNothing()
        {
            var player = new MusicPlayer();
            AllocAssert.Zero(() =>
            {
                player.Play(A, 0.1f);
                player.Update(0.05f);
                player.Play(B, 0.1f);
                player.Update(0.05f);
                player.Deck(0);
            });
        }
    }
}
