using System;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class SaveDataTests
    {
        private static SaveData Sample()
        {
            var data = new SaveData { Version = 3 };
            data.SetInt("coins", -42);
            data.SetFloat("volume", 0.25f);
            data.SetBool("sound", true);
            data.SetString("name", "Ağaç ✓");
            data.SetInts("history", new[] { 3, 1, 4, 1, 5 });
            return data;
        }

        [Test]
        public void SaveData_ComesBackAsItWas()
        {
            var back = SaveData.Load(Sample().ToBytes());
            Assert.AreEqual(3, back.Version);
            Assert.AreEqual(5, back.Count);
            Assert.AreEqual(-42, back.GetInt("coins"));
            Assert.AreEqual(0.25f, back.GetFloat("volume"));
            Assert.IsTrue(back.GetBool("sound"));
            Assert.AreEqual("Ağaç ✓", back.GetString("name"));
            CollectionAssert.AreEqual(new[] { 3, 1, 4, 1, 5 }, back.GetInts("history"));
        }

        [Test]
        public void SaveData_AnswersTheFallback_ForWhatIsMissingOrOfAnotherKind()
        {
            var data = Sample();
            Assert.AreEqual(7, data.GetInt("missing", 7));
            Assert.AreEqual(7, data.GetInt("name", 7));
            Assert.AreEqual("none", data.GetString("coins", "none"));
            Assert.AreEqual(0, data.GetInts("missing").Length);
            Assert.IsFalse(data.Has("missing"));
            Assert.IsTrue(data.Remove("coins"));
            Assert.IsFalse(data.Has("coins"));
            data.Clear();
            Assert.AreEqual(0, data.Count);
        }

        [Test]
        public void SaveData_KeepsItsOwnCopyOfLists()
        {
            var list = new[] { 1, 2 };
            var data = new SaveData();
            data.SetInts("a", list);
            list[0] = 9;
            data.GetInts("a")[1] = 9;
            CollectionAssert.AreEqual(new[] { 1, 2 }, data.GetInts("a"));
        }

        [Test]
        public void SaveData_WritesTheSameBytes_WhateverTheOrder()
        {
            var one = new SaveData();
            one.SetInt("a", 1);
            one.SetInt("b", 2);
            var two = new SaveData();
            two.SetInt("b", 2);
            two.SetInt("a", 1);
            CollectionAssert.AreEqual(one.ToBytes(), two.ToBytes());
        }

        [Test]
        public void SaveData_RefusesDamagedFiles()
        {
            var bytes = Sample().ToBytes();
            Assert.Throws<FlintAssetException>(() => SaveData.Load(new byte[3]));
            var cut = new byte[bytes.Length - 1];
            Array.Copy(bytes, cut, cut.Length);
            Assert.Throws<FlintAssetException>(() => SaveData.Load(cut));
            bytes[bytes.Length - 2] ^= 1;
            Assert.Throws<FlintAssetException>(() => SaveData.Load(bytes));
        }

        [Test]
        public void SaveData_SurvivesArbitraryDamageBehindAGoodChecksum([Values(1, 2, 3)] int seed)
        {
            var random = new FlintRandom((ulong)seed);
            var good = Sample().ToBytes();
            for (var i = 0; i < 300; i++)
            {
                var bytes = (byte[])good.Clone();
                bytes[random.NextInt(ContentFormat.HeaderSize, bytes.Length)] = (byte)random.NextUInt();
                ContentFormat.Seal(bytes);
                try
                {
                    SaveData.Load(bytes);
                }
                catch (FlintAssetException)
                {
                    // The only exception a damaged file may cause.
                }
            }
        }

        [Test]
        public void SaveData_NeedsAKey()
        {
            var data = new SaveData();
            Assert.Throws<ArgumentException>(() => data.SetInt("", 1));
            Assert.Throws<ArgumentException>(() => data.GetInt(null));
            Assert.Throws<ArgumentNullException>(() => data.SetString("a", null));
            Assert.Throws<ArgumentNullException>(() => data.SetInts("a", null));
        }

        [Test]
        public void ReadingNumbers_AllocatesNothing()
        {
            var data = Sample();
            var sum = 0f;
            AllocAssert.Zero(() => sum += data.GetInt("coins") + data.GetFloat("volume") + (data.GetBool("sound") ? 1 : 0), 200);
        }
    }
}
