using UnityEngine;

namespace CorePublic.SaveSystem
{
    /// <summary>
    /// Writes the save once per frame, however many values changed in it, and before the phone may close the game.
    /// <see cref="SaveStore"/> creates it; never add it to a scene.
    /// </summary>
    [AddComponentMenu("")]
    [DefaultExecutionOrder(32000)] // after everything that changes values in the frame
    internal class SaveStoreRunner : MonoBehaviour
    {
        // When the disk is full, don't try (and log an error) every frame.
        private const float RetrySeconds = 5;
        private float _nextTry;

        private void LateUpdate()
        {
            if (Time.unscaledTime < _nextTry) return;
            if (!SaveStore.Save()) _nextTry = Time.unscaledTime + RetrySeconds;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) SaveStore.Save();
        }

        private void OnApplicationQuit() => SaveStore.Save();

        private void OnDestroy() => SaveStore.Save();
    }
}
