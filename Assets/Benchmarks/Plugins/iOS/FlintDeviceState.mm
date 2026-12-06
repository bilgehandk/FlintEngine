// What the benchmark reads from the phone while it runs: how hot it is and whether the system saves power.
#import <Foundation/Foundation.h>

extern "C" int FlintThermalState(void)
{
    return (int)[[NSProcessInfo processInfo] thermalState];
}

extern "C" int FlintLowPowerMode(void)
{
    return [[NSProcessInfo processInfo] isLowPowerModeEnabled] ? 1 : 0;
}
