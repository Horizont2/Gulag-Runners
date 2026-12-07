using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// The Friends package is optional, so its code sits behind GULAG_FRIENDS. This keeps the
    /// define in step with the package: added when Unity.Services.Friends loads, removed when
    /// it does not, on every script reload. The menu item installs the package.
    /// </summary>
    public static class FriendsSetup
    {
        const string Define = "GULAG_FRIENDS";
        const string Package = "com.unity.services.friends";

        static readonly NamedBuildTarget[] Targets =
        {
            NamedBuildTarget.Android, NamedBuildTarget.iOS, NamedBuildTarget.Standalone,
        };

        [MenuItem("Tools/Gulag Runners/Online/Install the Friends service")]
        public static void Install()
        {
            UnityEditor.PackageManager.Client.Add(Package);
            Debug.Log($"Installing {Package}. Once it has loaded, {Define} is defined on its own " +
                      "and the friends list goes live. Friends has to be enabled for the project " +
                      "on the Unity dashboard too.");
        }

        [InitializeOnLoadMethod]
        static void Sync() => EditorApplication.delayCall += Apply;

        static void Apply()
        {
            bool installed = false;
            foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetType("Unity.Services.Friends.FriendsService", false) != null) { installed = true; break; }

            foreach (NamedBuildTarget target in Targets)
            {
                string now = PlayerSettings.GetScriptingDefineSymbols(target);
                List<string> defines = new List<string>(now.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
                bool has = defines.Contains(Define);
                if (has == installed) continue;
                if (installed) defines.Add(Define);
                else defines.Remove(Define);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
                Debug.Log($"{Define} {(installed ? "added" : "removed")} for {target.TargetName}.");
            }
        }
    }
}
