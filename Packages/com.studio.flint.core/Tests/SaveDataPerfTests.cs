using Flint.TestSupport;
using NUnit.Framework;
using Unity.PerformanceTesting;

namespace Flint.Core.Tests
{
    public sealed class SaveDataPerfTests
    {
        // A whole save of a large game, written and read back, in the time of a frame.
        [Test, Performance]
        public void WritingAndReading_AThousandValues()
        {
            var data = new SaveData();
            for (var i = 0; i < 1000; i++)
            {
                if (i % 4 == 0) data.SetString("name" + i, "value " + i);
                else data.SetInt("number" + i, i);
            }

            PerfGate.Measure("save.roundtrip.1000values", 8.0, () => SaveData.Load(data.ToBytes()), samples: 100);
        }
    }
}
