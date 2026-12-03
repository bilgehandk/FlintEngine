using System;
using System.Collections.Generic;
using Flint.Core;
using NUnit.Framework;

namespace Flint.Host.EditorTests
{
    public sealed class ServiceTests
    {
        private sealed class Buzzer : IFlintApp, IHapticApp
        {
            private HapticQueue haptics;
            public bool Wish;
            public void BindHaptics(HapticQueue queue) => haptics = queue;
            public void Initialize(World world) => Assert.IsNotNull(haptics, "bound before the game is built");

            public void FixedStep(World world, in InputState input, float deltaTime)
            {
                if (!Wish) return;
                Wish = false;
                haptics.Play(Haptic.Light);
                haptics.Play(Haptic.Medium);
            }

            public void Render(World world, RenderFrame frame) { }
        }

        private sealed class Felt : IHapticOutput
        {
            public readonly List<Haptic> All = new List<Haptic>();
            public void Play(Haptic strength) => All.Add(strength);
        }

        [Test]
        public void TheLoopHandsTheBuzzOfAFrameToTheDevice()
        {
            var app = new Buzzer();
            var felt = new Felt();
            using var loop = new HostLoop(app, 4) { HapticOutput = felt };
            loop.Frame(1.0 / 60);
            app.Wish = true;
            loop.Frame(1.0 / 60);
            loop.Frame(1.0 / 60);

            CollectionAssert.AreEqual(new[] { Haptic.Medium }, felt.All);
        }

        [Test]
        public void GoingBack_DoesNotBuzzAgain()
        {
            var felt = new Felt();
            var apps = new List<Buzzer>();
            using var rewind = new FlintRewind(_ =>
                {
                    apps.Add(new Buzzer { Wish = true });
                    return apps[apps.Count - 1];
                }, new MemorySaveStore(), new RewindSettings { Capacity = 10, Haptics = felt });
            rewind.Frame(1.0 / 60);
            rewind.Frame(1.0 / 60);
            Assert.AreEqual(1, felt.All.Count);

            rewind.Seek(2);
            rewind.Frame(1.0 / 60);

            Assert.AreEqual(1, felt.All.Count);
        }

        [Test]
        public void TheDeviceOutput_StaysQuietWhereNothingCanShake()
        {
            var output = new UnityHapticOutput();
            Assert.DoesNotThrow(() =>
            {
                output.Play(Haptic.None);
                output.Play(Haptic.Heavy);
            });
        }

        [Test]
        public void WithoutASdk_AdsAndPurchasesFail_AndNothingIsOwned()
        {
            var services = new GameServices();
            Assert.IsFalse(services.Ads.IsReady("end"));
            Assert.AreEqual(ServiceState.Failed, services.Ads.Show("end").State);
            Assert.IsFalse(services.Store.Owns("gold"));
            Assert.AreEqual(ServiceState.Failed, services.Store.Buy("gold").State);
            Assert.DoesNotThrow(() => services.Analytics.Log("level", 3));
            Assert.Throws<ArgumentNullException>(() => services.Ads = null);
            Assert.Throws<ArgumentNullException>(() => services.Store = null);
            Assert.Throws<ArgumentNullException>(() => services.Analytics = null);
        }

        [Test]
        public void ARequestIsAnsweredOnce()
        {
            var request = new ServiceRequest();
            Assert.IsFalse(request.IsDone);
            request.Complete(true);
            Assert.IsTrue(request.IsDone);
            Assert.AreEqual(ServiceState.Succeeded, request.State);
            Assert.Throws<InvalidOperationException>(() => request.Complete(false));
        }
    }
}
