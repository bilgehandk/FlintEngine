using System;

namespace Flint.Host
{
    /// <summary>How an answer from outside the game stands.</summary>
    public enum ServiceState
    {
        /// <summary>Still waiting.</summary>
        Pending,
        /// <summary>The advertisement was watched, or the purchase went through.</summary>
        Succeeded,
        /// <summary>It did not happen.</summary>
        Failed,
    }

    /// <summary>
    /// Something asked of a service. The game looks at <see cref="State"/> in its steps; nothing calls back into it.
    /// </summary>
    public sealed class ServiceRequest
    {
        /// <summary>A request that waits for its answer, or one already answered.</summary>
        public ServiceRequest(ServiceState state = ServiceState.Pending) => State = state;

        /// <summary>How it stands.</summary>
        public ServiceState State { get; private set; }

        /// <summary>Whether the answer is there.</summary>
        public bool IsDone => State != ServiceState.Pending;

        /// <summary>Called by the service, once.</summary>
        public void Complete(bool succeeded)
        {
            if (IsDone) throw new InvalidOperationException("The request has been answered.");
            State = succeeded ? ServiceState.Succeeded : ServiceState.Failed;
        }
    }

    /// <summary>Advertisements. Flint ships no SDK; a game implements this around the one it uses.</summary>
    public interface IAdService
    {
        /// <summary>Whether an advertisement for this placement can be shown now.</summary>
        bool IsReady(string placement);

        /// <summary>Shows it; the request succeeds when the player has earned what was promised.</summary>
        ServiceRequest Show(string placement);
    }

    /// <summary>Counting what players do.</summary>
    public interface IAnalyticsService
    {
        /// <summary>Notes that something happened.</summary>
        void Log(string name, int value = 0);
    }

    /// <summary>Purchases with real money.</summary>
    public interface IStoreService
    {
        /// <summary>Whether the player has bought a lasting product.</summary>
        bool Owns(string product);

        /// <summary>Starts a purchase.</summary>
        ServiceRequest Buy(string product);
    }

    /// <summary>
    /// The services of a game. Until something else is put in, advertisements and purchases fail and analytics go
    /// nowhere, so a game runs the same in the editor, in tests and without any SDK.
    /// </summary>
    public sealed class GameServices
    {
        private IAdService ads = Nothing.Instance;
        private IAnalyticsService analytics = Nothing.Instance;
        private IStoreService store = Nothing.Instance;

        /// <summary>Advertisements.</summary>
        public IAdService Ads
        {
            get => ads;
            set => ads = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Analytics.</summary>
        public IAnalyticsService Analytics
        {
            get => analytics;
            set => analytics = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Purchases.</summary>
        public IStoreService Store
        {
            get => store;
            set => store = value ?? throw new ArgumentNullException(nameof(value));
        }

        private sealed class Nothing : IAdService, IAnalyticsService, IStoreService
        {
            public static readonly Nothing Instance = new Nothing();
            public bool IsReady(string placement) => false;
            public ServiceRequest Show(string placement) => new ServiceRequest(ServiceState.Failed);
            public void Log(string name, int value = 0) { }
            public bool Owns(string product) => false;
            public ServiceRequest Buy(string product) => new ServiceRequest(ServiceState.Failed);
        }
    }
}
