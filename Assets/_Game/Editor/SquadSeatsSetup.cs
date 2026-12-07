using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using GulagRunners.Game;
using GulagRunners.Net;
using GulagRunners.Sim;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// Two on two needs four fighters in every arena. Player 3 is a copy of Player 1 and
    /// Player 4 a copy of Player 2, so each side keeps its look; both are saved switched off
    /// and only <see cref="SquadMatch"/> wakes them, so a one-on-one never sees them. Each
    /// gets its own spawn marker next to its side's, and a FighterBrain for the seats nobody
    /// takes. Safe to run again: existing seats are kept and only re-wired.
    /// </summary>
    public static class SquadSeatsSetup
    {
        const float Beside = 0.3f;

        [MenuItem("Tools/Gulag Runners/Setup/Add 2v2 seats to every arena")]
        public static void Run()
        {
            List<string> scenes = new List<string>();
            foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
                if (s.enabled && !string.IsNullOrEmpty(s.path)) scenes.Add(s.path);

            if (scenes.Count == 0) { Debug.LogWarning("No scenes are enabled in the build settings."); return; }
            if (!EditorUtility.DisplayDialog("Add 2v2 seats?",
                    $"This opens and SAVES {scenes.Count} scene(s). Arenas get Player 3 and Player 4 " +
                    "(switched off) and a SquadMatch; scenes without fighters are left alone.",
                    "Add them", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            string openedAt = SceneManager.GetActiveScene().path;
            List<string> did = new List<string>();
            try
            {
                for (int i = 0; i < scenes.Count; i++)
                {
                    EditorUtility.DisplayProgressBar("Adding 2v2 seats", scenes[i], (i + 0.5f) / scenes.Count);
                    Scene scene = EditorSceneManager.OpenScene(scenes[i], OpenSceneMode.Single);
                    if (!Seat(out string said)) continue;
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    did.Add($"{scene.name}: {said}");
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                if (!string.IsNullOrEmpty(openedAt)) EditorSceneManager.OpenScene(openedAt, OpenSceneMode.Single);
            }

            Debug.Log(did.Count == 0
                ? "2v2 seats: no arena had two fighters to copy."
                : "2v2 seats:\n  " + string.Join("\n  ", did) +
                  "\nMove the \"Spawn — Player 3/4\" markers if a fighter starts somewhere odd.");
        }

        /// <summary>The open scene. False when it has no one-on-one to extend.</summary>
        public static bool Seat(out string said)
        {
            said = "";
            MatchState match = Object.FindFirstObjectByType<MatchState>();
            if (match == null || match.fighters == null || match.fighters.Count < 2 ||
                match.fighters[0] == null || match.fighters[1] == null)
                return false;

            // The one-on-one list stays a one-on-one list; SquadMatch adds the extra two.
            Undo.RecordObject(match, "Add 2v2 seats");
            while (match.fighters.Count > 2) match.fighters.RemoveAt(match.fighters.Count - 1);
            EditorUtility.SetDirty(match);

            PlayerController one = match.fighters[0], two = match.fighters[1];
            float middle = (Feet(one).x + Feet(two).x) * 0.5f;

            PlayerController[] extra = new PlayerController[2];
            List<string> made = new List<string>();
            for (int i = 0; i < 2; i++)
            {
                PlayerController from = i == 0 ? one : two;
                string called = $"Player {3 + i}";
                extra[i] = Existing(called, from);
                if (extra[i] == null)
                {
                    extra[i] = Copy(from, called, 2 + i, middle);
                    made.Add(called);
                }
                Brain(extra[i]);
                if (extra[i].gameObject.activeSelf)
                {
                    Undo.RecordObject(extra[i].gameObject, "Add 2v2 seats");
                    extra[i].gameObject.SetActive(false);
                }
            }

            GameObject host = Object.FindFirstObjectByType<NetMatch>() != null
                ? Object.FindFirstObjectByType<NetMatch>().gameObject
                : match.gameObject;
            SquadMatch squad = Object.FindFirstObjectByType<SquadMatch>(FindObjectsInactive.Include);
            if (squad == null) squad = Undo.AddComponent<SquadMatch>(host);

            Undo.RecordObject(squad, "Add 2v2 seats");
            squad.match = match;
            squad.extraSeats = extra;
            squad.hud = Object.FindFirstObjectByType<HudView>(FindObjectsInactive.Include);
            squad.result = Object.FindFirstObjectByType<MatchResultView>(FindObjectsInactive.Include);
            squad.recorder = Object.FindFirstObjectByType<MatchRecorder>(FindObjectsInactive.Include);
            squad.view = Object.FindFirstObjectByType<SideViewCamera>(FindObjectsInactive.Include);
            EditorUtility.SetDirty(squad);

            said = made.Count > 0 ? $"made {string.Join(", ", made)}" : "seats already there, re-wired";
            return true;
        }

        static PlayerController Existing(string called, PlayerController beside)
        {
            Transform parent = beside.transform.parent;
            foreach (PlayerController p in Object.FindObjectsByType<PlayerController>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (p.name == called && p.transform.parent == parent) return p;
            return null;
        }

        static PlayerController Copy(PlayerController from, string called, int index, float middle)
        {
            GameObject go = Object.Instantiate(from.gameObject, from.transform.parent);
            go.name = called;
            go.transform.SetSiblingIndex(from.transform.GetSiblingIndex() + 1);
            Undo.RegisterCreatedObjectUndo(go, "Add 2v2 seats");

            PlayerController made = go.GetComponent<PlayerController>();
            made.playerIndex = index;

            // A step towards the middle of the arena, so two fighters on one side do not
            // start inside each other.
            Vector3 feet = Feet(from);
            feet.x += feet.x < middle ? Beside : -Beside;

            GameObject marker = new GameObject($"Spawn — {called}");
            Undo.RegisterCreatedObjectUndo(marker, "Add 2v2 seats");
            if (from.spawnPoint != null) marker.transform.SetParent(from.spawnPoint.parent, false);
            marker.transform.position = feet;
            SpawnPointMarker drawn = Undo.AddComponent<SpawnPointMarker>(marker);
            drawn.player = made;
            made.spawnPoint = marker.transform;

            go.transform.position = feet + Vector3.up * made.visualYOffset;
            EditorUtility.SetDirty(made);
            return made;
        }

        static void Brain(PlayerController fighter)
        {
            FighterBrain brain = fighter.GetComponent<FighterBrain>();
            if (brain == null)
            {
                brain = Undo.AddComponent<FighterBrain>(fighter.gameObject);
                brain.skill = BotSkill.Hunter;
                brain.tuning = BotConfig.For(BotSkill.Hunter);
            }
            Undo.RecordObject(brain, "Add 2v2 seats");
            brain.self = fighter;
            brain.target = null;
            brain.takeOver = false;
            EditorUtility.SetDirty(brain);
        }

        static Vector3 Feet(PlayerController p)
        {
            if (p.spawnPoint != null) return p.spawnPoint.position;
            Vector3 feet = p.transform.position;
            feet.y -= p.visualYOffset;
            return feet;
        }
    }
}
