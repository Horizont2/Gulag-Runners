using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using GulagRunners.Game;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// Measures every marker's mesh as a build processes its scene, so the box a player
    /// bakes is the box the editor baked even if the scene was saved with a stale one.
    /// A mesh that is already batched is left alone and the saved box stands.
    /// </summary>
    sealed class SimColliderMeasure : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (SimCollider marker in root.GetComponentsInChildren<SimCollider>(true))
                marker.Measure();
        }
    }
}
