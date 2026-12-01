using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using GulagRunners.Game;

namespace GulagRunners.GameEditor
{
    /// <summary>
    /// Makes an arena's collision the shape of its art, and keeps it that way in a build.
    ///
    /// Two faults, both of which have cost days, and both of which a new arena is born with:
    ///
    /// ART COLLIDERS. The props come out of asset packs with their own colliders, and with
    /// Bake Unity Colliders on every one of them becomes a solid box nobody placed -- 35 of
    /// them in Arena_Mine, crates across a walkway, lanterns in mid-air, a shield hung on a
    /// wall whose bounds reached far enough forward to block the middle of Arena_Nordic. An
    /// arena's shape is its SimColliders; this turns the flag off.
    ///
    /// A MARKER WITH NO COLLIDER. SimCollider reads its shape from a Collider if it has one
    /// and from MeshFilter.sharedMesh if it does not -- and in a player, Unity's static
    /// batching has combined every Batching Static mesh into one and left sharedMesh
    /// pointing at THAT, whose bounds span the whole batch. So the same marker is a
    /// one-metre cube in the editor and a box the size of the level in the build: the world
    /// fingerprint disagrees at the handshake, the two simulations part a second later, and
    /// what the player sees is a fighter thrown into the air and walls where no art is.
    /// This gives each one a BoxCollider of exactly the box it bakes today, so the number
    /// does not move and stops depending on whether the mesh got batched.
    ///
    /// Run it on a new arena, and again after any scene is replaced wholesale.
    /// </summary>
    public static class ArenaCollisionSetup
    {
        [MenuItem("Tools/Gulag Runners/Setup/Make this arena's collision match its art")]
        public static void Run()
        {
            Scene scene = SceneManager.GetActiveScene();
            int boxes = 0, already = 0;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (SimCollider marker in root.GetComponentsInChildren<SimCollider>(true))
                {
                    if (marker.kind == SimColliderKind.Ignore) continue;
                    if (marker.GetComponent<Collider>() != null) { already++; continue; }

                    // The box it bakes RIGHT NOW, read before anything is added, so the
                    // arena keeps the shape it has. A disabled trigger: PhysX neither
                    // collides with it nor pays for it, and the bake reads the shape rather
                    // than the physics.
                    Bounds local = SimCollider.LocalBox(marker.transform, null);
                    BoxCollider box = Undo.AddComponent<BoxCollider>(marker.gameObject);
                    box.center = local.center;
                    box.size = local.size;
                    box.isTrigger = true;
                    box.enabled = false;
                    boxes++;
                }
            }

            SimWorldBaker baker = Object.FindFirstObjectByType<SimWorldBaker>();
            int art = 0;
            if (baker != null && baker.bakeUnityColliders)
            {
                // Count what the flag was feeding in, so the report says what went away
                // rather than only that a tick box moved.
                foreach (GameObject root in scene.GetRootGameObjects())
                    foreach (Collider col in root.GetComponentsInChildren<Collider>(true))
                    {
                        if (col.isTrigger && !baker.includeTriggers) continue;
                        if (col.GetComponent<SimCollider>() != null) continue;
                        if (col.GetComponentInParent<PlayerController>() != null) continue;
                        if (col.GetComponentInParent<Chest>() != null) continue;
                        Bounds b = SimCollider.WorldBox(col.transform, col);
                        if (baker.dropBackdrop && b.min.z >= baker.planeZ + baker.backdropBehind)
                            continue;
                        if (baker.restrictToPlane &&
                            (b.min.z > baker.planeZ + baker.planeThickness ||
                             b.max.z < baker.planeZ - baker.planeThickness))
                            continue;
                        art++;
                    }

                Undo.RecordObject(baker, "Arena collision");
                baker.bakeUnityColliders = false;
            }

            if (boxes > 0 || art > 0) EditorSceneManager.MarkSceneDirty(scene);

            Debug.Log(
                $"{scene.name}: {boxes} marked box(es) given a Collider so a build bakes what "
                + $"the editor does ({already} had one already)"
                + (baker == null ? "; no SimWorldBaker in this scene"
                   : art > 0 ? $"; Bake Unity Colliders turned off, which takes {art} "
                               + "collider(s) that came with the art out of the bake"
                   : "; Bake Unity Colliders was already off"));
        }
    }
}
