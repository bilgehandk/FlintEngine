namespace Flint.Core
{
    /// <content>Translation: a designed text that begins with <c>@</c> names a key of a <see cref="TextTable"/>.</content>
    public sealed partial class UiScreen
    {
        // The key of every node that has one; null for the others.
        private readonly string[] textKeys;
        private TextTable translation;
        private int translated;

        /// <summary>
        /// Fills every text that was designed as <c>@key</c> from the table, and keeps them in its language from then on,
        /// also after <see cref="Reset"/>. A text the game assigns itself is left alone until the next reset. Null
        /// stops translating.
        /// </summary>
        public void Translate(TextTable table)
        {
            translation = table;
            if (table != null) Retranslate();
        }

        private void Retranslate()
        {
            translated = translation.Version;
            for (var i = 0; i < textKeys.Length; i++)
                if (textKeys[i] != null && !states[i].Written)
                    states[i].Text = translation.Get(textKeys[i]);
        }
    }
}
