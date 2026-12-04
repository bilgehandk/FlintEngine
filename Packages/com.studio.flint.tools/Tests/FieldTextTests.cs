using System;
using System.Globalization;
using System.Threading;
using Flint.Core;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Tools.Tests
{
    // The debugger shows component fields as text and reads changed text back.
    public sealed class FieldTextTests
    {
        private enum Shape { Round, Square }

        private static object Parse(Type type, string text)
        {
            Assert.IsTrue(FieldText.TryParse(type, text, out var value), text);
            return value;
        }

        [TestCase(typeof(int), "-4")]
        [TestCase(typeof(uint), "4000000000")]
        [TestCase(typeof(short), "-3")]
        [TestCase(typeof(ushort), "60000")]
        [TestCase(typeof(byte), "255")]
        [TestCase(typeof(long), "-9000000000")]
        [TestCase(typeof(float), "1.5")]
        [TestCase(typeof(double), "0.25")]
        [TestCase(typeof(bool), "True")]
        [TestCase(typeof(float2), "1.5, -2")]
        [TestCase(typeof(float3), "1, 2, 3")]
        [TestCase(typeof(float4), "1, 2, 3, 4.5")]
        [TestCase(typeof(int2), "3, -4")]
        [TestCase(typeof(Shape), "Square")]
        [TestCase(typeof(string), "any text, at all")]
        public void WhatIsShown_ReadsBackAsItself(Type type, string text) => Assert.AreEqual(text, FieldText.Format(Parse(type, text)));

        [TestCase(typeof(int), "1.5")]
        [TestCase(typeof(byte), "256")]
        [TestCase(typeof(float), "fast")]
        [TestCase(typeof(float2), "1")]
        [TestCase(typeof(float2), "1, 2, 3")]
        [TestCase(typeof(float2), "1, x")]
        [TestCase(typeof(int2), "1, 2.5")]
        [TestCase(typeof(Shape), "Triangle")]
        [TestCase(typeof(Shape), "7")]
        [TestCase(typeof(Entity), "3")]
        [TestCase(typeof(float), null)]
        public void WhatDoesNotFit_IsRefused(Type type, string text) => Assert.IsFalse(FieldText.TryParse(type, text, out _));

        [Test]
        public void OnlyKnownTypes_CanBeChanged()
        {
            Assert.IsTrue(FieldText.CanEdit(typeof(float2)));
            Assert.IsTrue(FieldText.CanEdit(typeof(Shape)));
            Assert.IsFalse(FieldText.CanEdit(typeof(Entity)));
            Assert.IsFalse(FieldText.CanEdit(typeof(SpriteId)));
            Assert.AreEqual("null", FieldText.Format(null));
        }

        [Test]
        public void NumbersLookTheSame_InEveryLanguage()
        {
            var before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
                Assert.AreEqual("1.5, 2", FieldText.Format(new float2(1.5f, 2)));
                Assert.AreEqual(1.5f, Parse(typeof(float), "1.5"));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }
    }
}
