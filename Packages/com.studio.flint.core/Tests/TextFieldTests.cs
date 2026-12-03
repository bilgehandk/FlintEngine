using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Mathematics;

namespace Flint.Core.Tests
{
    public sealed unsafe class TextFieldTests
    {
        private SpriteLibrary library;
        private BitmapFont font;
        private Ui ui;
        private TextBuffer name;
        private bool changed;
        private bool submitted;
        private bool pressedButton;
        private float volume;
        // One UI unit is one world unit.
        private static readonly Rect2D View = new Rect2D(new float2(-100, -50), new float2(100, 50));
        private static readonly Rect2D Field = new Rect2D(new float2(0, 0), new float2(60, 10));
        private static readonly Rect2D Other = new Rect2D(new float2(0, 20), new float2(60, 30));
        private static readonly float2 OnField = new float2(5, 5);
        private static readonly float2 Nowhere = new float2(-90, -40);

        [SetUp]
        public void SetUp()
        {
            library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = 2, Pivot = 0.5f });
            library.Add("sheet", new SpriteInfo { Uv = new float4(0, 0, 1, 1), Size = new float2(10, 1), Pivot = 0 });
            font = BitmapFont.Create(new FontAsset("sheet", new[] { "ABCDEFGHI0" }), library, "ui");
            ui = new Ui(font, library, "white", 512);
            name = new TextBuffer(12);
            volume = 0.5f;
        }

        [TearDown]
        public void TearDown()
        {
            ui.Dispose();
            font.Dispose();
            library.Dispose();
        }

        private static InputState At(float2 at) => new InputState { Pointer = (at - View.Min) / (View.Max - View.Min) };

        private static InputState Press(float2 at)
        {
            var input = At(at);
            input.Pressed = input.Held = RawInput.Bit(InputButton.Pointer);
            return input;
        }

        private static InputState Release(float2 at)
        {
            var input = At(at);
            input.Released = RawInput.Bit(InputButton.Pointer);
            return input;
        }

        private static InputState Key(InputButton button)
        {
            var input = At(Nowhere);
            input.Pressed = input.Held = RawInput.Bit(button);
            return input;
        }

        private static InputState Typing(string text)
        {
            var input = At(Nowhere);
            foreach (var c in text) input.Typed.Add(c);
            return input;
        }

        private void Frame(InputState input, bool field = true, bool enabled = true)
        {
            changed = submitted = false;
            ui.Begin(View, View, input);
            pressedButton = ui.Button(1, Other, "A");
            if (field) changed = ui.TextField(2, Field, name, out submitted, "AB", enabled);
            ui.Slider(3, new Rect2D(new float2(0, -20), new float2(60, -10)), ref volume);
            ui.End();
        }

        private void Click(float2 at)
        {
            Frame(Press(at));
            Frame(Release(at));
        }

        [Test]
        public void TypedText_HoldsUpToItsCapacity()
        {
            var typed = new TypedText();
            const string text = "ABCDEFGHIJ";
            for (var i = 0; i < text.Length; i++) Assert.AreEqual(i < TypedText.Capacity, typed.Add(text[i]));
            Assert.AreEqual(TypedText.Capacity, typed.Count);
            for (var i = 0; i < typed.Count; i++) Assert.AreEqual(text[i], typed[i]);
            Assert.Throws<ArgumentOutOfRangeException>(() => { var _ = typed[TypedText.Capacity]; });
            Assert.Throws<ArgumentOutOfRangeException>(() => { var _ = new TypedText()[0]; });
        }

        [Test]
        public void InputLatch_Typing_ReachesTheFrameAndTheNextStepOnce()
        {
            var latch = new InputLatch();
            var first = new RawInput();
            first.Typed.Add('A');
            var second = new RawInput();
            second.Typed.Add('ç');
            Assert.AreEqual(1, latch.Sample(first).Typed.Count);
            Assert.AreEqual('ç', latch.Sample(second).Typed[0]);
            var step = latch.Consume().Typed;
            Assert.AreEqual(2, step.Count);
            Assert.AreEqual('A', step[0]);
            Assert.AreEqual('ç', step[1]);
            Assert.AreEqual(0, latch.Consume().Typed.Count);
            latch.Sample(first);
            latch.DiscardEdges();
            Assert.AreEqual(0, latch.Consume().Typed.Count);
        }

        [Test]
        public void TextBuffer_KeepsPrintableCharactersUpToItsCapacity()
        {
            var text = new TextBuffer(3);
            Assert.IsTrue(text.Append('ş'));
            Assert.IsFalse(text.Append('\t'), "control characters are not text");
            Assert.IsFalse(text.Append('\uD83D'), "half of an emoji is not either");
            Assert.IsTrue(text.Append('B'));
            Assert.IsTrue(text.Append('C'));
            Assert.IsFalse(text.Append('D'));
            Assert.AreEqual("şBC", text.ToString());
            Assert.IsTrue(text.RemoveLast());
            Assert.AreEqual(2, text.Length);
            text.Set("ABCDEF");
            Assert.AreEqual("ABC", text.ToString());
            text.Clear();
            Assert.IsFalse(text.RemoveLast());
            Assert.AreEqual(3, text.Capacity);
            Assert.Throws<ArgumentOutOfRangeException>(() => new TextBuffer(0));
        }

        [Test]
        public void Click_StartsEditing_AndTypingChangesTheText()
        {
            Frame(Typing("A"));
            Assert.AreEqual(0, name.Length, "nobody asked for the keys yet");
            Click(OnField);
            Assert.IsTrue(ui.IsEditingText);
            Assert.AreSame(name, ui.EditedText);
            Frame(Typing("BCD"));
            Assert.IsTrue(changed);
            Assert.AreEqual("BCD", name.ToString());
            Frame(Typing("\b\bE"));
            Assert.AreEqual("BE", name.ToString());
            Frame(At(Nowhere));
            Assert.IsFalse(changed);
        }

        [TestCase("\r")]
        [TestCase("\n")]
        public void Enter_Submits_AndEndsEditing(string enter)
        {
            Click(OnField);
            Frame(Typing("A" + enter + "B"));
            Assert.IsTrue(submitted);
            Assert.AreEqual("A", name.ToString(), "what follows is not part of it");
            Assert.IsFalse(ui.IsEditingText);
            Assert.IsNull(ui.EditedText);
        }

        [Test]
        public void PressElsewhere_Back_Disabling_OrLeavingTheFieldOut_EndsEditing()
        {
            Click(OnField);
            Frame(Press(Nowhere));
            Assert.IsFalse(ui.IsEditingText);

            Click(OnField);
            Frame(Key(InputButton.Back));
            Assert.IsFalse(ui.IsEditingText);

            Click(OnField);
            Frame(At(Nowhere), enabled: false);
            Assert.IsFalse(ui.IsEditingText);

            Click(OnField);
            Frame(At(Nowhere), field: false);
            Assert.IsFalse(ui.IsEditingText);

            Click(OnField);
            ui.StopEditing();
            Assert.IsFalse(ui.IsEditingText);
        }

        [Test]
        public void WhileEditing_TheKeysThatAreLettersDoNotMoveOrPressWidgets()
        {
            // The keys reach the field, the second widget, and Primary starts editing.
            Frame(At(Nowhere));
            Frame(Key(InputButton.Down));
            Frame(Key(InputButton.Down));
            var start = Key(InputButton.Primary);
            start.Typed.Add(' ');
            Frame(start);
            Assert.IsTrue(ui.IsEditingText);
            Assert.AreEqual(0, name.Length, "the space that started it is not typed");

            Frame(Key(InputButton.Down));
            Frame(Key(InputButton.Right));
            Assert.AreEqual(0.5f, volume);
            Frame(Key(InputButton.Primary));
            Assert.IsFalse(pressedButton);
            Assert.IsTrue(ui.IsEditingText);
            Frame(Typing("\r"));
            Assert.IsTrue(submitted);
        }

        [Test]
        public void Field_ShowsThePlaceholderThenTheTextWithACaret()
        {
            // The button draws its background and one letter, the slider two bars.
            const int others = 4;
            Frame(At(Nowhere));
            Assert.AreEqual(others + 3, ui.Stream.Count, "background and the two letters of the placeholder");
            Click(OnField);
            ui.DeltaTime = 0;
            Frame(At(Nowhere));
            Assert.AreEqual(others + 3, ui.Stream.Count, "background, the line that marks it, and the caret");
            Frame(Typing("ABC"));
            Assert.AreEqual(others + 6, ui.Stream.Count);
            ui.DeltaTime = 0.6f;
            Frame(At(Nowhere));
            Assert.AreEqual(others + 5, ui.Stream.Count, "the caret blinks");
        }

        [Test]
        public void Field_ShowsTheEndOfTextThatIsTooLong()
        {
            name = new TextBuffer(40);
            name.Set("ABCDEFGHIABCDEFGHIABCDEFGHI");
            Frame(At(Nowhere));
            Assert.Less(ui.Stream.Count - 5, name.Length);
            Assert.Greater(ui.Stream.Count - 5, 0);
        }

        [Test]
        public void Editing_AllocatesNothing()
        {
            Click(OnField);
            var type = Typing("AB");
            var erase = Typing("\b\b");
            ui.DeltaTime = 0.1f;
            AllocAssert.Zero(() =>
            {
                Frame(type);
                Frame(erase);
            }, 100);
        }
    }
}
