using System;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class DialogueTests
    {
        // An elder who asks for help, remembers the answer and thanks once the ring was found.
        private const string Json = @"{ ""format"": ""flint.dialogue"", ""version"": 1, ""dialogues"": {
            ""elder"": {
              ""start"": [ { ""node"": ""thanks"", ""if"": [ { ""flag"": ""ring"", ""atLeast"": 1 } ] },
                         { ""node"": ""again"", ""if"": [ { ""flag"": ""quest"", ""is"": 1 } ] },
                         { ""node"": ""hello"" } ],
              ""nodes"": {
                ""hello"": { ""speaker"": ""@elder"", ""text"": ""Will you help?"", ""set"": [ { ""flag"": ""met"", ""add"": 1 } ],
                  ""choices"": [
                    { ""text"": ""Yes"", ""to"": ""good"", ""set"": [ { ""flag"": ""quest"", ""to"": true } ] },
                    { ""text"": ""Again you?"", ""if"": [ { ""flag"": ""met"", ""atLeast"": 2 } ] },
                    { ""text"": ""No"" } ] },
                ""good"": { ""speaker"": ""@elder"", ""text"": ""Find my ring."", ""next"": ""bye"" },
                ""bye"": { ""text"": ""Farewell."" },
                ""again"": { ""text"": ""The ring?"", ""choices"": [ { ""text"": ""Not yet"", ""if"": [ { ""flag"": ""ring"", ""below"": 1 }, { ""flag"": ""quest"", ""not"": 0 } ] } ] },
                ""thanks"": { ""text"": ""Thank you!"", ""set"": [ { ""flag"": ""quest"", ""to"": 2 } ] }
              } },
            ""door"": { ""start"": ""shut"", ""nodes"": {
              ""shut"": { ""text"": ""Locked."", ""next"": ""sigh"",
                ""choices"": [ { ""text"": ""Open"", ""if"": [ { ""flag"": ""key"", ""atLeast"": 1 } ] } ] },
              ""sigh"": { ""text"": ""Hm."" } } },
            ""sign"": { ""start"": ""read"", ""nodes"": { ""read"": { ""text"": ""North: the dungeon."" } } }
        } }";

        private SaveData flags;
        private DialogueRunner talk;

        [SetUp]
        public void SetUp()
        {
            flags = new SaveData();
            talk = new DialogueRunner(DialogueAsset.Load(DialogueJson.Compile(Json)), flags);
        }

        [Test]
        public void ATalk_WalksItsNodes_AndChoicesSetFlags()
        {
            Assert.IsFalse(talk.IsRunning);
            Assert.IsTrue(talk.Start("elder"));
            Assert.AreEqual("@elder", talk.Speaker);
            Assert.AreEqual("Will you help?", talk.Text);
            Assert.AreEqual(1, talk.Flag("met"));
            Assert.AreEqual(2, talk.ChoiceCount, "one is not offered yet");
            Assert.AreEqual("No", talk.ChoiceText(1));
            Assert.IsFalse(talk.Advance(), "a choice is asked for");
            Assert.IsTrue(talk.Choose(0));
            Assert.AreEqual(1, talk.Flag("quest"));
            Assert.AreEqual("Find my ring.", talk.Text);
            Assert.AreEqual(0, talk.ChoiceCount);
            Assert.IsFalse(talk.Choose(0));
            Assert.IsTrue(talk.Advance());
            Assert.AreEqual("Farewell.", talk.Text);
            Assert.AreEqual("", talk.Speaker);
            Assert.IsTrue(talk.Advance());
            Assert.IsFalse(talk.IsRunning);
            Assert.IsFalse(talk.Advance());
        }

        [Test]
        public void TheFlags_ChooseWhereATalkStarts_AndAreSavedValues()
        {
            talk.Start("elder");
            talk.Choose(1);
            Assert.IsFalse(talk.IsRunning, "a choice without a target ends the talk");
            talk.Start("elder");
            Assert.AreEqual(3, talk.ChoiceCount, "met twice");
            talk.Choose(0);
            talk.Start("elder");
            Assert.AreEqual("The ring?", talk.Text);
            Assert.AreEqual(1, talk.ChoiceCount);
            talk.SetFlag("ring", 1);
            talk.Start("elder");
            Assert.AreEqual("Thank you!", talk.Text);
            Assert.AreEqual(2, flags.GetInt("flag.quest"));
            Assert.AreEqual(2, SaveData.Load(flags.ToBytes()).GetInt("flag.quest"));
        }

        [Test]
        public void ANodeWhoseChoicesAreAllHidden_SimplyGoesOn()
        {
            talk.Start("door");
            Assert.AreEqual(0, talk.ChoiceCount);
            talk.SetFlag("key", 1);
            Assert.AreEqual(0, talk.ChoiceCount, "what is offered stays while the node is shown");
            Assert.IsTrue(talk.Advance());
            Assert.AreEqual("Hm.", talk.Text);
            talk.Start("door");
            Assert.AreEqual(1, talk.ChoiceCount);
            Assert.IsFalse(talk.Advance());
        }

        [Test]
        public void UnknownTalks_AndBadChoices_AreRefused()
        {
            Assert.IsFalse(talk.Start("nobody"));
            Assert.IsFalse(talk.IsRunning);
            talk.Start("elder");
            Assert.IsFalse(talk.Choose(-1));
            Assert.IsFalse(talk.Choose(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => talk.ChoiceText(2));
            Assert.Throws<ArgumentNullException>(() => talk.Start(null));
            Assert.Throws<ArgumentNullException>(() => new DialogueRunner(null, flags));
            Assert.Throws<ArgumentNullException>(() => new DialogueRunner(talk.Asset, null));
            CollectionAssert.AreEqual(new[] { "elder", "door", "sign" }, talk.Asset.Names);
        }

        [Test]
        public void Talking_AllocatesNothingOnceItsFlagsExist()
        {
            Action walk = () =>
            {
                talk.Start("elder");
                if (talk.ChoiceCount > 0) talk.Choose(0);
                while (talk.IsRunning && talk.Advance()) { }
                talk.Start("sign");
                talk.Advance();
                talk.SetFlag("quest", 0);
            };
            walk();
            walk();
            AllocAssert.Zero(walk);
        }

        [Test]
        public void TheBinaryForm_KeepsEverything_AndRefusesDamage()
        {
            var bytes = DialogueJson.Compile(Json);
            CollectionAssert.AreEqual(bytes, DialogueAsset.Load(bytes).ToBytes());
            var random = new FlintRandom(5);
            for (var n = 0; n < 3000; n++)
            {
                var file = (byte[])bytes.Clone();
                for (var k = 0; k <= n % 3; k++)
                    file[random.NextInt(ContentFormat.HeaderSize, file.Length)] = (byte)random.NextInt(0, 256);
                ContentFormat.Seal(file);
                try
                {
                    DialogueAsset.Load(file);
                }
                catch (FlintAssetException)
                {
                }
            }

            Assert.Throws<ArgumentNullException>(() => DialogueAsset.Load(null));
        }

        [TestCase(@"""dialogues"": { ""a"": { ""start"": ""x"", ""nodes"": {} } }", "x")]
        [TestCase(@"""dialogues"": { ""a"": { ""start"": ""n"", ""nodes"": { ""n"": { ""text"": ""t"", ""next"": ""gone"" } } } }", "gone")]
        [TestCase(@"""dialogues"": { ""a"": { ""start"": ""n"", ""nodes"": { ""n"": { ""text"": ""t"", ""choices"": [ { ""text"": ""c"", ""to"": ""gone"" } ] } } } }", "gone")]
        [TestCase(@"""dialogues"": { ""a"": { ""start"": ""n"", ""nodes"": { ""n"": {} } } }", "text")]
        [TestCase(@"""dialogues"": { ""a"": { ""start"": ""n"", ""nodes"": { ""n"": { ""text"": ""t"", ""mood"": 1 } } } }", "mood")]
        [TestCase(@"""dialogues"": { ""a"": { ""start"": ""n"", ""nodes"": { ""n"": { ""text"": ""t"", ""set"": [ { ""flag"": ""f"" } ] } } } }", "to")]
        [TestCase(@"""dialogues"": { ""a"": { ""start"": ""n"", ""nodes"": { ""n"": { ""text"": ""t"", ""set"": [ { ""flag"": """", ""to"": 1 } ] } } } }", "flag")]
        [TestCase(@"""dialogues"": { ""a"": { ""start"": [ { ""node"": ""n"", ""if"": [ { ""flag"": ""f"", ""is"": 1, ""not"": 2 } ] } ], ""nodes"": { ""n"": { ""text"": ""t"" } } } }", "one")]
        [TestCase(@"""dialogues"": { ""a"": { ""start"": [], ""nodes"": { ""n"": { ""text"": ""t"" } } } }", "start")]
        [TestCase(@"""dialogues"": { ""a"": { ""start"": ""n"", ""nodes"": { ""n"": { ""text"": ""t"", ""set"": [ { ""flag"": ""f"", ""to"": 1.5 } ] } } } }", "whole")]
        public void Compile_Errors_NameTheProblem(string body, string mentions)
        {
            var error = Assert.Throws<FlintAssetException>(() =>
                DialogueJson.Compile(@"{ ""format"": ""flint.dialogue"", ""version"": 1, " + body + " }"));
            StringAssert.Contains(mentions, error.Message);
        }
    }
}
