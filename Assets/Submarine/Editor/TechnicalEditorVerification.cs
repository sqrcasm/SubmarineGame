using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SubmarineGame.Technical.Editor
{
    [InitializeOnLoad]
    public static class TechnicalEditorVerification
    {
        const string PendingKey = "Submarine.Technical.OfflineProofPending";
        static TechnicalEditorVerification() { EditorApplication.playModeStateChanged += OnPlayMode; }
        [MenuItem("Submarine/Verify offline in Play Mode")]
        public static void VerifyOffline()
        {
            if (EditorApplication.isPlaying) throw new System.InvalidOperationException("Exit Play Mode first.");
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty) throw new System.InvalidOperationException("Save the open scene first.");
            EditorSceneManager.OpenScene(TechnicalSceneBuilder.ScenePath);
            SessionState.SetBool(PendingKey, true);
            EditorApplication.isPlaying = true;
        }
        static void OnPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(PendingKey, false)) return;
            SessionState.SetBool(PendingKey, false);
            EditorApplication.delayCall += () => Object.FindAnyObjectByType<TechnicalProofDriver>().Begin("offline", Path.GetFullPath("Logs/TechnicalDive/offline-editor.txt"));
        }
    }
}
