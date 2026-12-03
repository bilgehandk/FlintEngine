using Flint.TestSupport;
using NUnit.Framework;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class StoryPerfTests
    {
        [Test, Performance, Category("Performance")]
        public void Dialogue_AThousandAnswers()
        {
            var asset = DialogueJson.Parse("{ \"format\": \"flint.dialogue\", \"version\": 1, \"dialogues\": { \"d\": { " +
                "\"start\": [ { \"node\": \"a\", \"if\": [ { \"flag\": \"met\", \"below\": 1000000 } ] } ], \"nodes\": { " +
                "\"a\": { \"text\": \"?\", \"set\": [ { \"flag\": \"met\", \"add\": 1 } ], \"choices\": [ " +
                "{ \"text\": \"one\", \"to\": \"a\", \"if\": [ { \"flag\": \"met\", \"atLeast\": 1 } ] }, " +
                "{ \"text\": \"two\", \"to\": \"a\", \"set\": [ { \"flag\": \"two\", \"to\": 1 } ] } ] } } } } }");
            var runner = new DialogueRunner(asset, new SaveData());
            runner.Start("d");
            runner.Choose(1);
            PerfGate.Measure("story.dialogue.1k", 2.0, () =>
            {
                for (var i = 0; i < 1000; i++) runner.Choose(i & 1);
            }, samples: 100);
        }

        [Test, Performance, Category("Performance")]
        public void Table_TenThousandReads()
        {
            const int rows = 1000;
            var ids = new string[rows];
            var values = new int[rows];
            for (var i = 0; i < rows; i++)
            {
                ids[i] = "item" + i;
                values[i] = i;
            }

            var table = new DataTable(new[] { "id", "price" }, new System.Array[] { ids, values });
            var column = table.Column("price");
            var sum = 0;
            PerfGate.Measure("story.table.10k", 2.0, () =>
            {
                for (var i = 0; i < 10000; i++)
                    if (table.TryRow(ids[i % rows], out var row)) sum += table.GetInt(row, column);
            }, samples: 100);
            Assert.Greater(sum, 0);
        }
    }
}
