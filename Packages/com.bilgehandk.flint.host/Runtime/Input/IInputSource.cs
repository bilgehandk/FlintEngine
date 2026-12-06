using Flint.Core;

namespace Flint.Host
{
    /// <summary>Anything that can report input: the platform, a recording, a bot or a test.</summary>
    public interface IInputSource
    {
        /// <summary>
        /// Fills <paramref name="input"/> with the observations since the previous call. The host calls it exactly once per frame.
        /// <paramref name="input"/> holds the previous result on entry, so values such as the pointer position may be left untouched.
        /// </summary>
        void Poll(ref RawInput input);
    }

    /// <summary>A source that can report typing. The host tells it every frame what is being edited.</summary>
    public interface ITextInputSource : IInputSource
    {
        /// <summary>The text of the field being edited, or null: only then does the source report typing.</summary>
        void Edit(TextBuffer text);
    }
}
