using Flint.Core;
using NUnit.Framework;

namespace Flint.Host.EditorTests
{
    // The documentation site quotes the marked regions, so they are compiled and run with every test pass.
    public sealed class DocsExampleSaveTests
    {
        [Test]
        public void SavingAGame()
        {
            ISaveStore store = new MemorySaveStore();   // in the player: new PlayerPrefsSaveStore()

            // snippet:save-data
            var data = store.LoadData("slot1");          // empty when nothing was saved
            if (data.Version < 2)
            {
                data.SetInt("lives", 3);                 // what version 2 added
                data.Version = 2;
            }

            data.SetString("name", "Ada");
            data.SetInts("unlocked", new[] { 1, 2, 5 });
            store.StoreData("slot1", data);
            // endsnippet

            Assert.AreEqual(3, store.LoadData("slot1").GetInt("lives"));
        }

        // snippet:haptic
        private sealed class Spike : FlintBehaviour
        {
            protected override void OnTriggerEnter2D(Entity other)
            {
                Scene.Vibrate(Haptic.Heavy);             // the strongest wish of a frame wins
                Destroy(other);
            }
        }
        // endsnippet

        // snippet:services
        // Your own class around the advertisement SDK of your choice.
        private sealed class EagerAds : IAdService
        {
            public bool IsReady(string placement) => true;
            public ServiceRequest Show(string placement) => new ServiceRequest(ServiceState.Succeeded);
        }

        private sealed class Reward
        {
            private ServiceRequest ad;
            public int Lives = 0;

            public void Ask(GameServices services) => ad = services.Ads.Show("extra-life");

            public void Step()                           // look every step, nothing calls back
            {
                if (ad == null || !ad.IsDone) return;
                if (ad.State == ServiceState.Succeeded) Lives++;
                ad = null;
            }
        }
        // endsnippet

        [Test]
        public void ARewardFromAnAdvertisement()
        {
            var services = new GameServices { Ads = new EagerAds() };
            var reward = new Reward();
            reward.Ask(services);
            reward.Step();
            reward.Step();

            Assert.AreEqual(1, reward.Lives);
        }

        [Test]
        public void ATouchOfASpikeShakes()
        {
            using var world = new World(4);
            var haptics = new HapticQueue();
            using var scene = new BehaviourScene(world, 4) { Haptics = haptics };
            var spike = scene.Create(0);
            scene.Add<Spike>(spike);
            var ball = scene.Create(0);
            world.Store<Collider2D>().Add(spike, Collider2D.Circle(1));
            world.Store<Collider2D>().Add(ball, Collider2D.Circle(1));

            scene.FixedStep(default, 1f / 60);

            Assert.AreEqual(Haptic.Heavy, haptics.Take(1));
        }
    }
}
