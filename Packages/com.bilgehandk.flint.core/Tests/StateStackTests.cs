using System;
using Flint.TestSupport;
using NUnit.Framework;

namespace Flint.Core.Tests
{
    public sealed class StateStackTests
    {
        private const int Menu = 1;
        private const int Play = 2;
        private const int Pause = 3;

        private static string Changes(StateStack stack)
        {
            var text = string.Empty;
            while (stack.Apply(out var change)) text += $"{change.Kind}:{change.From}>{change.To} ";
            return text.TrimEnd();
        }

        [Test]
        public void Requests_WaitUntilTheyAreApplied()
        {
            var stack = new StateStack();
            Assert.AreEqual(0, stack.Current);
            stack.Push(Menu);
            Assert.AreEqual(0, stack.Current);
            Assert.AreEqual("Push:0>1", Changes(stack));
            Assert.AreEqual(Menu, stack.Current);
            Assert.AreEqual(1, stack.Depth);
        }

        [Test]
        public void PushPopReplaceAndReset_ChangeTheTop_InTheOrderAsked()
        {
            var stack = new StateStack();
            stack.Push(Menu);
            stack.Replace(Play);
            stack.Push(Pause);
            Assert.AreEqual("Push:0>1 Replace:1>2 Push:2>3", Changes(stack));
            Assert.IsTrue(stack.Contains(Play), "paused over the game");
            Assert.IsFalse(stack.Contains(Menu));
            stack.Pop();
            Assert.AreEqual("Pop:3>2", Changes(stack));
            stack.Push(Pause);
            stack.Reset(Menu);
            Assert.AreEqual("Push:2>3 Reset:3>1", Changes(stack));
            Assert.AreEqual(1, stack.Depth);
            stack.Pop();
            Assert.AreEqual("Pop:1>0", Changes(stack));
        }

        [Test]
        public void ARequestThatCannotBeDone_IsSkipped()
        {
            var stack = new StateStack(2);
            stack.Pop();
            Assert.AreEqual(string.Empty, Changes(stack), "nothing to pop");
            stack.Replace(Play);
            Assert.AreEqual("Replace:0>2", Changes(stack), "replacing nothing puts the state there");
            stack.Push(Pause);
            stack.Push(Menu);
            Assert.AreEqual("Push:2>3", Changes(stack), "the stack is full");
            Assert.AreEqual(1, stack.Dropped);
        }

        [Test]
        public void TooManyRequests_AreDropped_AndStatesMustBePositive()
        {
            var stack = new StateStack(2);
            for (var i = 0; i < 20; i++) stack.Replace(Play);
            Assert.Greater(stack.Dropped, 0);
            Assert.Throws<ArgumentOutOfRangeException>(() => stack.Push(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => stack.Replace(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => stack.Reset(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new StateStack(0));
        }

        [Test]
        public void Using_AllocatesNothing()
        {
            var stack = new StateStack();
            AllocAssert.Zero(() =>
            {
                stack.Push(Menu);
                stack.Pop();
                while (stack.Apply(out _)) { }
            });
        }

        [Test]
        public void Transition_CoversTheScreen_SwapsOnce_AndUncovers()
        {
            var transition = default(ScreenTransition);
            Assert.IsFalse(transition.Active);
            Assert.IsFalse(transition.Update(1));
            Assert.AreEqual(0, transition.Cover);
            transition.Start(2);
            Assert.IsTrue(transition.Active);
            Assert.IsFalse(transition.Update(0.5f));
            Assert.AreEqual(0.5f, transition.Cover, 1e-6f);
            Assert.IsTrue(transition.Update(0.5f), "fully covered");
            Assert.AreEqual(1, transition.Cover, 1e-6f);
            Assert.IsFalse(transition.Update(0.5f));
            Assert.AreEqual(0.5f, transition.Cover, 1e-6f);
            Assert.IsFalse(transition.Update(5));
            Assert.IsFalse(transition.Active);
            Assert.AreEqual(0, transition.Cover);
        }

        [Test]
        public void Transition_ALongFrame_StillSwapsExactlyOnce_AndShowsTheCover()
        {
            var transition = default(ScreenTransition);
            transition.Start(1);
            Assert.IsTrue(transition.Update(10));
            Assert.AreEqual(1, transition.Cover, 1e-6f, "the frame of the swap is hidden");
            Assert.IsFalse(transition.Update(0.25f));
            Assert.AreEqual(0.5f, transition.Cover, 1e-6f);
        }

        [Test]
        public void Transition_OfNoTime_SwapsAtTheNextUpdate_AndBadStepsDoNothing()
        {
            var transition = default(ScreenTransition);
            transition.Start(0);
            Assert.IsTrue(transition.Update(0.1f));
            transition.Update(0.1f);
            Assert.IsFalse(transition.Active);
            transition.Start(1);
            Assert.IsFalse(transition.Update(-1));
            Assert.IsFalse(transition.Update(float.NaN));
            Assert.AreEqual(0, transition.Cover);
            transition.Start(float.NaN);
            Assert.IsTrue(transition.Update(0.1f));
        }
    }
}
