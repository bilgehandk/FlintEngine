using Flint.Core;
using NUnit.Framework;

namespace Flint.Host.EditorTests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleAudioTests
    {
        // snippet:audio
        public sealed class Cannon : IFlintApp, IAudioApp
        {
            private AudioQueue audio;
            private SoundId shot;

            // Called before Initialize. Sounds are the clips assigned to FlintHost, found by clip name.
            public void BindAudio(AudioQueue queue, SoundCatalog sounds)
            {
                audio = queue;
                shot = sounds.Find("shot");
            }

            public void Initialize(World world) { }

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                if (input.WasPressed(InputButton.Primary)) audio.Play(shot, volume: 0.8f, priority: 1);
            }

            public void Render(World world, RenderFrame frame) { }
        }
        // endsnippet

        private sealed class Output : IAudioOutput
        {
            public int Plays;
            public void Play(int voice, SoundId sound, float volume, float pitch) => Plays++;
        }

        private sealed class PressOnce : IInputSource
        {
            private bool pressed;

            public void Poll(ref RawInput input)
            {
                input.Pressed = pressed ? 0 : RawInput.Bit(InputButton.Primary);
                pressed = true;
            }
        }

        [Test]
        public void Docs_AudioExample_PlaysTheShot()
        {
            var output = new Output();
            using var loop = new HostLoop(new Cannon(), 1, input: new PressOnce(),
                sounds: new SoundCatalog(new[] { "shot" }, new[] { 0.2f }), audio: output);
            loop.Frame(1.0 / 60);
            loop.Frame(1.0 / 60);
            Assert.AreEqual(1, output.Plays);
        }
    }
}
