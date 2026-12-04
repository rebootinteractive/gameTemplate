using UnityEngine;
using CorePublic.Managers;
namespace CorePublic.Helpers
{
    /// <summary>Pauses and resumes the level from UnityEvents (e.g. a button). This component is the pause owner.</summary>
    public class GamePauser: MonoBehaviour
    {
        public void PauseGame()
        {
            CoreManager.Instance.AddPause(this);
        }

        public void ResumeGame()
        {
            CoreManager.Instance.RemovePause(this);
        }

        private void OnDestroy()
        {
            if (CoreManager.Instance) CoreManager.Instance.RemovePause(this);
        }
    }
}
