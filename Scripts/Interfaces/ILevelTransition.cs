using System;
using System.Collections;

namespace CorePublic.Interfaces
{
    /// <summary>
    /// How the game moves from a won level to the next one, e.g. a camera slide.
    /// Register one with <see cref="Managers.CoreManager.RegisterLevelTransition"/>; without one,
    /// the next level loads directly.
    /// </summary>
    public interface ILevelTransition
    {
        /// <summary>
        /// Plays the transition. Call <paramref name="loadNextLevel"/> exactly once, at the moment
        /// the next level should load (it may be at the start, the middle or the end).
        /// The level counter is already increased when this runs.
        /// <see cref="Managers.CoreManager.IsWinScreenSkipped"/> tells whether the player saw a win screen.
        /// </summary>
        IEnumerator Play(Action loadNextLevel);
    }
}
