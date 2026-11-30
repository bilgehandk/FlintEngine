using System;
using Flint.TestSupport;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.PerformanceTesting;

namespace Flint.Core.Perf
{
    public sealed class UiTweenPerfTests
    {
        [Test, Performance, Category("Performance")]
        public void Tween_Update100k()
        {
            const int count = 100000;
            using var world = new World(count);
            var tweens = world.Register<Tween2D>(count);
            var positions = world.Register<Position2D>(count);
            var sprites = world.Register<Sprite2D>(1);
            for (var i = 0; i < count; i++)
            {
                var e = world.CreateEntity();
                positions.Add(e, default);
                var tween = Tween2D.Move(0, 10, 1 + i % 7 * 0.1f, (Ease)(i % 7));
                tween.Mode = TweenMode.PingPong;
                tweens.Add(e, tween);
            }

            Action step = () => new TweenJob
            {
                Tweens = tweens.View(), Positions = positions.View(), Sprites = sprites.View(), DeltaTime = 1f / 60,
            }.Run();
            PerfGate.Measure("tween.update.100k", 1.0, step, samples: 100);
        }

        // A busy screen: 60 buttons with labels.
        [Test, Performance, Category("Performance")]
        public void Ui_Frame60Buttons()
        {
            using var library = new SpriteLibrary();
            library.Add("white", new SpriteInfo { Uv = 1, Size = 1 });
            library.Add("sheet", new SpriteInfo { Uv = 1, Size = new float2(10, 1) });
            using var font = BitmapFont.Create(new FontAsset("sheet", new[] { "0123456789" }), library, "digits");
            using var ui = new Ui(font, library, "white", 2048);
            var view = new Rect2D(0, new float2(200, 100));
            Action frame = () =>
            {
                ui.Begin(view, view, default);
                for (var i = 0; i < 60; i++)
                    ui.Button(i + 1, ui.Place(UiAnchor.TopLeft, new float2(18, 8), new float2(i % 10 * 19, -(i / 10) * 9)), "0123456789");
                ui.End();
            };
            PerfGate.Measure("ui.frame.60buttons", 1.0, frame, samples: 100);
            Assert.AreEqual(0, ui.Stream.GrowthCount);
        }
    }
}
