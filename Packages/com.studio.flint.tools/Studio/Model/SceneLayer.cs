using System.Globalization;
using Flint.Core;

namespace Flint.Studio
{
    /// <summary>A sprite's layer as a scene writes it: a number, or the name of a layer with an order inside it.</summary>
    public static class SceneLayer
    {
        /// <summary>The name and the order inside it; a number has no name and is its own order.</summary>
        public static (string name, int order) Read(SceneValue written)
        {
            var text = written.AsText();
            if (text == null) return (null, (int)written.AsNumber());
            var sign = text.IndexOfAny(new[] { '+', '-' });
            if (sign < 0) return (text, 0);
            int.TryParse(text.Substring(sign), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var order);
            return (text.Substring(0, sign), order);
        }

        /// <summary>What a scene writes for a name and an order inside it, or for a plain number without a name.</summary>
        public static SceneValue Write(string name, int order)
        {
            if (name == null) return SceneValue.Number(order);
            return SceneValue.Text(order == 0 ? name : name + order.ToString("+0;-0", CultureInfo.InvariantCulture));
        }

        /// <summary>The layer value the compiled scene will have; 0 for a name that is not among the layers.</summary>
        public static short Value(SortingLayers layers, SceneValue written)
        {
            if (written.AsText() == null) return (short)written.AsNumber();
            return layers.TryResolve(written.AsText(), out var named) ? named : (short)0;
        }
    }
}
