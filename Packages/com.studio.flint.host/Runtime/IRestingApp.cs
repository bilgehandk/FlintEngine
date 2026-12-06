namespace Flint.Host
{
    /// <summary>
    /// An app that can say when nothing on screen moves, so that the host may draw less often and the phone stays cooler.
    /// It is only asked when <see cref="FlintHost"/> has a resting frame interval above 1.
    /// </summary>
    public interface IRestingApp
    {
        /// <summary>
        /// True when the next frames would look like the last one: no animation, no particles, no pointer movement. The
        /// app must turn false at the first input or change, since a resting frame may be drawn some frames late.
        /// </summary>
        bool Resting { get; }
    }
}
