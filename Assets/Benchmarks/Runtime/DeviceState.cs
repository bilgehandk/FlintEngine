using System.Runtime.InteropServices;

namespace Flint.Benchmarks
{
    /// <summary>What a phone says about its heat and power saving; -1 where the platform does not say.</summary>
    public static class DeviceState
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int FlintThermalState();
        [DllImport("__Internal")] private static extern int FlintLowPowerMode();

        /// <summary>0 nominal, 1 fair, 2 serious, 3 critical.</summary>
        public static int Thermal => FlintThermalState();

        /// <summary>1 when Low Power Mode is on.</summary>
        public static int LowPower => FlintLowPowerMode();
#else
        /// <summary>0 nominal, 1 fair, 2 serious, 3 critical.</summary>
        public static int Thermal => -1;

        /// <summary>1 when Low Power Mode is on.</summary>
        public static int LowPower => -1;
#endif
    }
}
