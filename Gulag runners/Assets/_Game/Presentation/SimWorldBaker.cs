using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using GulagRunners.Sim;

namespace GulagRunners.Game
{
    /// <summary>
    /// Bakes scene colliders, ladders, gates, closing walls, poison pool and chests
    /// into one deterministic fixed-point SimWorld.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class SimWorldBaker : MonoBehaviour
    {
        public static SimWorldBaker Instance { get; private set; }

        [Header("What to bake")]
        public bool bakeUnityColliders = true;
        public LayerMask solidLayers = ~0;
        public LayerMask oneWayLayers = 0;
        public LayerMask ladderLayers = 0;
        public bool includeTriggers;

        [Header("The gameplay plane")]
        public bool restrictToPlane = true;
        public float planeZ;
        public float planeThickness = 1.5f;
        public bool planeFiltersMarked = true;
        public bool dropBackdrop = true;
        public float backdropBehind = 0.5f;

        [Header("Ladders")]
        public bool ladderCutsHatch;

        [Header("Slopes")]
        public float slopeStep = 0.2f;
        public float slopeMinRise = 0.12f;
        public float hatchMargin = 0.1f;
        public float hatchMinOverlap = 0.05f;

        [Header("Options")]
        [Tooltip("Editor convenience while dragging platforms; ignored in builds.")]
        public bool rebakeEveryFrame;
        public bool drawBakedBoxes = true;
        public bool logBakeReport = true;

        public SimWorld World { get; private set; }
        public Chest[] ChestSources { get; private set; } = System.Array.Empty<Chest>();
        public float[] LadderDepths { get; private set; } = System.Array.Empty<float>();
        public string LastReport { get; private set; } = "not baked yet";

        readonly List<Rect> _gizmoSolid = new List<Rect>();
        readonly List<Rect> _gizmoOneWay = new List<Rect>();
        readonly List<Rect> _gizmoLadder = new List<Rect>();
        readonly List<SimCollider> _markedBuffer = new List<SimCollider>();
        readonly List<Collider> _colliderBuffer = new List<Collider>();
        readonly List<Chest> _chestBuffer = new List<Chest>();
        readonly List<Chest> _chestSources = new List<Chest>();
        readonly List<Rect> _gizmoChest = new List<Rect>();
        readonly List<float> _ladderDepth = new List<float>();
        readonly List<ArenaGate> _gateBuffer = new List<ArenaGate>();
        readonly List<ArenaGate> _gates = new List<ArenaGate>();
        readonly List<List<Rect>> _gateRects = new List<List<Rect>>();
        readonly List<List<Span>> _gateSpans = new List<List<Span>>();
        readonly HashSet<int> _wallOwners = new HashSet<int>();
        readonly HashSet<int> _poolOwners = new HashSet<int>();
        readonly List<Rect> _gizmoGate = new List<Rect>();

        void Awake()
        {
            Instance = this;
            Bake();
        }

        void OnEnable()
        {
            if (Instance == null) Instance = this;
        }

        void Start()
        {
            if (World == null || World.Solids.Length == 0) Bake();
        }

        void LateUpdate()
        {
            // Never rebake mid-match in a player build.
            if (rebakeEveryFrame && Application.isEditor) Bake();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        [ContextMenu("Bake now")]
        public SimWorld Bake()
        {
            Physics.SyncTransforms();

            List<Aabb> solids = new List<Aabb>();
            List<Aabb> oneWay = new List<Aabb>();
            List<Aabb> ladders = new List<Aabb>();
            List<Span> solidZ = new List<Span>();
            List<Span> oneWayZ = new List<Span>();
            List<Span> ladderZ = new List<Span>();
            List<Span> ladderLean = new List<Span>();
            List<Span> ladderLeanZ = new List<Span>();
            List<ChestDef> chests = new List<ChestDef>();

            _gizmoSolid.Clear();
            _gizmoOneWay.Clear();
            _gizmoLadder.Clear();
            _gizmoChest.Clear();
            _gizmoGate.Clear();
            _chestSources.Clear();
            _ladderDepth.Clear();

            CollectGates();

            List<WallDef> walls = new List<WallDef>();
            _wallOwners.Clear();
            foreach (GameObject root in RootObjects())
            {
                foreach (ClosingWall w in root.GetComponentsInChildren<ClosingWall>(true))
                {
                    if (w == null || !w.enabled || !w.gameObject.activeInHierarchy) continue;

                    w.Measure();
                    walls.Add(w.ToDef());
                    foreach (Transform t in w.GetComponentsInChildren<Transform>(true))
                        _wallOwners.Add(t.gameObject.GetInstanceID());
                }
            }

            Aabb poison = default;
            Span poisonZ = Span.Everywhere;
            int pools = 0;
            _poolOwners.Clear();
            foreach (GameObject root in RootObjects())
            {
                foreach (PoisonPool p in root.GetComponentsInChildren<PoisonPool>(true))
                {
                    if (p == null || !p.enabled || !p.gameObject.activeInHierarchy) continue;

                    p.Measure();
                    pools++;
                    if (pools == 1)
                    {
                        poison = p.ToBox();
                        poisonZ = p.ToSpan();
                    }
                    foreach (Transform t in p.GetComponentsInChildren<Transform>(true))
                        _poolOwners.Add(t.gameObject.GetInstanceID());
                }
            }

            if (pools > 1)
                Debug.LogWarning(
                    $"{name}: {pools} PoisonPool(s) in this arena and the simulation holds one level.", this);

            int roots = 0, slopes = 0, markedSeen = 0, markedSkipped = 0, markedIgnored = 0, markedOffPlane = 0,
                chestsSeen = 0, chestsSkipped = 0;
            List<string> rootNames = new List<string>();
            int collidersSeen = 0, skippedTrigger = 0, skippedPlayer = 0, skippedLayer = 0,
                skippedAlreadyMarked = 0, skippedInactive = 0, skippedChest = 0, skippedDepth = 0,
                backdrop = 0, gated = 0;

            HashSet<int> handled = new HashSet<int>();
            List<Aabb> culled = new List<Aabb>();

            foreach (GameObject root in RootObjects())
            {
                roots++;
                if (rootNames.Count < 12) rootNames.Add(root.name);

                // 1. Explicitly marked SimCollider objects.
                root.GetComponentsInChildren(true, _markedBuffer);
                foreach (SimCollider c in _markedBuffer)
                {
                    markedSeen++;
                    handled.Add(c.gameObject.GetInstanceID());
                    if (_wallOwners.Contains(c.gameObject.GetInstanceID())) continue;
                    if (_poolOwners.Contains(c.gameObject.GetInstanceID())) continue;

                    if (!c.enabled || !c.gameObject.activeInHierarchy)
                    { markedSkipped++; continue; }
                    if (c.kind == SimColliderKind.Ignore) { markedIgnored++; continue; }

                    Bounds mb = c.WorldBounds;
                    if (IsBackdrop(mb)) { backdrop++; continue; }

                    if (planeFiltersMarked && restrictToPlane && !ReachesPlane(mb))
                    {
                        markedOffPlane++;
                        if (c.kind == SimColliderKind.Solid)
                            culled.Add(SimCollider.RectToAabb(
                                new Rect(mb.min.x, mb.min.y, mb.size.x, mb.size.y)));
                        continue;
                    }

                    Span mz = new Span(ToFix(mb.min.z), ToFix(mb.max.z));
                    if (TakeForGate(c.gameObject, c.kind, in mb, mz)) { gated++; continue; }

                    if (c.kind == SimColliderKind.Solid &&
                        TrySlope(c.transform, c.GetComponent<Collider>(), solids))
                        slopes++;
                    else
                        Add(c.kind, new Rect(mb.min.x, mb.min.y, mb.size.x, mb.size.y),
                            solids, oneWay, ladders, mb.center.z);

                    Fill(solidZ, solids.Count, mz);
                    Fill(oneWayZ, oneWay.Count, mz);
                    Fill(ladderZ, ladders.Count, mz);
                    FillLean(ladderLean, ladderLeanZ, ladders.Count, c.transform,
                             c.GetComponent<Collider>());
                }

                // 2. Chests.
                root.GetComponentsInChildren(true, _chestBuffer);
                foreach (Chest chest in _chestBuffer)
                {
                    chestsSeen++;
                    handled.Add(chest.gameObject.GetInstanceID());
                    if (!chest.enabled || !chest.gameObject.activeInHierarchy)
                    { chestsSkipped++; continue; }
                    chests.Add(chest.ToDef());
                    _chestSources.Add(chest);
                    _gizmoChest.Add(chest.ToRect());
                }

                if (!bakeUnityColliders) continue;

                // 3. Remaining ordinary Unity colliders.
                root.GetComponentsInChildren(true, _colliderBuffer);
                foreach (Collider col in _colliderBuffer)
                {
                    collidersSeen++;
                    if (col == null || !col.enabled || !col.gameObject.activeInHierarchy)
                    { skippedInactive++; continue; }
                    if (col.isTrigger && !includeTriggers) { skippedTrigger++; continue; }
                    if (handled.Contains(col.gameObject.GetInstanceID()))
                    { skippedAlreadyMarked++; continue; }
                    if (_wallOwners.Contains(col.gameObject.GetInstanceID())) continue;
                    if (_poolOwners.Contains(col.gameObject.GetInstanceID())) continue;
                    if (col.GetComponentInParent<PlayerController>() != null)
                    { skippedPlayer++; continue; }
                    if (col.GetComponentInParent<Chest>() != null)
                    { skippedChest++; continue; }

                    Bounds cb = SimCollider.WorldBox(col.transform, col);
                    if (IsBackdrop(cb)) { backdrop++; continue; }
                    if (restrictToPlane && !ReachesPlane(cb))
                    {
                        skippedDepth++;
                        culled.Add(SimCollider.RectToAabb(
                            new Rect(cb.min.x, cb.min.y, cb.size.x, cb.size.y)));
                        continue;
                    }

                    int layerBit = 1 << col.gameObject.layer;
                    SimColliderKind kind;
                    if ((ladderLayers.value & layerBit) != 0) kind = SimColliderKind.Ladder;
                    else if ((oneWayLayers.value & layerBit) != 0) kind = SimColliderKind.OneWay;
                    else if ((solidLayers.value & layerBit) != 0) kind = SimColliderKind.Solid;
                    else { skippedLayer++; continue; }

                    Span cz = new Span(ToFix(cb.min.z), ToFix(cb.max.z));
                    if (TakeForGate(col.gameObject, kind, in cb, cz)) { gated++; continue; }

                    if (kind == SimColliderKind.Solid && TrySlope(col.transform, col, solids))
                        slopes++;
                    else
                        Add(kind, new Rect(cb.min.x, cb.min.y, cb.size.x, cb.size.y),
                            solids, oneWay, ladders, cb.center.z);

                    Fill(solidZ, solids.Count, cz);
                    Fill(oneWayZ, oneWay.Count, cz);
                    Fill(ladderZ, ladders.Count, cz);
                    // Keep LadderLean/LadderLeanZ strictly parallel with Ladders for layer-baked ladders too.
                    FillLean(ladderLean, ladderLeanZ, ladders.Count, col.transform, col);
                }
            }

            bool bandTookEverything = solids.Count == 0 && culled.Count > 0;
            if (bandTookEverything)
            {
                solids.AddRange(culled);
                Fill(solidZ, solids.Count, Span.Everywhere);
            }

            int grown = GrowLaddersToTheFloor(ladders, ladderZ, solids, solidZ);
            int hatches = ladderCutsHatch ? CutHatches(solids, solidZ, ladders) : 0;

            if (solidZ.Count != solids.Count)
            {
                Debug.LogError($"Bake: {solids.Count} solid(s) but {solidZ.Count} depth(s).");
                while (solidZ.Count < solids.Count) solidZ.Add(Span.Everywhere);
                if (solidZ.Count > solids.Count)
                    solidZ.RemoveRange(solids.Count, solidZ.Count - solids.Count);
            }

            GateDef[] gateDefs = new GateDef[_gates.Count];
            List<int> gateOf = new List<int>(solids.Count + 8);
            for (int i = 0; i < solids.Count; i++) gateOf.Add(-1);

            for (int g = 0; g < _gates.Count; g++)
            {
                bool any = false;
                Aabb box = default;
                Span span = default;

                for (int b = 0; b < _gateRects[g].Count; b++)
                {
                    Rect r = _gateRects[g][b];
                    Aabb added = SimCollider.RectToAabb(r);

                    solids.Add(added);
                    solidZ.Add(_gateSpans[g][b]);
                    gateOf.Add(g);
                    _gizmoGate.Add(r);

                    if (!any) { box = added; span = _gateSpans[g][b]; any = true; }
                    else
                    {
                        box = Union(in box, in added);
                        span = new Span(Fix.Min(span.Min, _gateSpans[g][b].Min),
                                        Fix.Max(span.Max, _gateSpans[g][b].Max));
                    }
                }

                gateDefs[g] = new GateDef
                {
                    Box = box,
                    Span = any ? span : Span.Everywhere,
                    Order = _gates[g].order,
                    When = _gates[g].when,
                    Toward = _gates[g].toward
                };

                _gates[g].Baked(g);

                if (!any)
                    Debug.LogWarning(
                        $"{name}: the gate \"{_gates[g].name}\" baked no boxes.", _gates[g]);
            }

            World = new SimWorld
            {
                Gates = gateDefs,
                Walls = walls.ToArray(),
                Poison = poison,
                PoisonZ = poisonZ,
                SolidGate = gateOf.ToArray(),
                Solids = solids.ToArray(),
                OneWay = oneWay.ToArray(),
                Ladders = ladders.ToArray(),
                Chests = chests.ToArray(),
                SolidZ = solidZ.ToArray(),
                OneWayZ = oneWayZ.ToArray(),
                LadderZ = ladderZ.ToArray(),
                LadderLean = ladderLean.ToArray(),
                LadderLeanZ = ladderLeanZ.ToArray()
            };
            ChestSources = _chestSources.ToArray();
            LadderDepths = _ladderDepth.ToArray();

            LastReport =
                $"{roots} roots [{string.Join(", ", rootNames)}]; {markedSeen} SimCollider " +
                $"({markedSkipped} inactive, {markedIgnored} ignored, " +
                $"{markedOffPlane} off the plane), {backdrop} backdrop, " +
                $"{collidersSeen} Unity collider (skipped: {skippedAlreadyMarked} already marked, " +
                $"{skippedTrigger} trigger, {skippedPlayer} on a player, {skippedChest} on a chest, " +
                $"{skippedDepth} off the plane, {skippedLayer} wrong layer, " +
                $"{skippedInactive} inactive) -> baked {World.Solids.Length} solid " +
                $"({hatches} cut by ladders), " +
                $"{World.OneWay.Length} one-way, {World.Ladders.Length} ladder " +
                $"({grown} grown down to the floor below), " +
                $"{World.Gates.Length} gate ({gated} box(es)), " +
                (World.HasPoison
                    ? $"poison from y {World.Poison.MinY} to y {World.Poison.MaxY}, "
                    : "no poison, ") +
                $"{slopes} slope(s) cut into steps, " +
                $"{World.Chests.Length} chest ({chestsSkipped} inactive of {chestsSeen} seen)";

            if (markedSeen > 0 && markedSkipped == markedSeen)
                Debug.LogError($"{name}: every SimCollider was skipped as inactive.\n{LastReport}", this);

            if (bandTookEverything)
                Debug.LogError(
                    $"{name}: the gameplay plane (z {planeZ} +-{planeThickness}) culled EVERY solid box.\n{LastReport}",
                    this);

            if (Application.isPlaying)
            {
                if (!rebakeEveryFrame) WriteDump();

                if (World.Solids.Length == 0)
                    Debug.LogError($"{name}: baked no solid boxes.\n{LastReport}", this);
                else if (World.Solids.Length < 4)
                    Debug.LogWarning($"{name}: only {World.Solids.Length} solid boxes baked.\n{LastReport}", this);
                else if (logBakeReport)
                    Debug.Log($"{name}: {LastReport}", this);
            }

            return World;
        }

        static Fix ToFix(float metres) => Fix.FromMilli(Mathf.RoundToInt(metres * 1000f));

        static Aabb Union(in Aabb a, in Aabb b) => new Aabb(
            Fix.Min(a.MinX, b.MinX), Fix.Min(a.MinY, b.MinY),
            Fix.Max(a.MaxX, b.MaxX), Fix.Max(a.MaxY, b.MaxY));

        void CollectGates()
        {
            _gates.Clear();
            _gateRects.Clear();
            _gateSpans.Clear();

            foreach (GameObject root in RootObjects())
            {
                root.GetComponentsInChildren(true, _gateBuffer);
                foreach (ArenaGate g in _gateBuffer)
                {
                    if (g == null || !g.enabled || !g.gameObject.activeInHierarchy) continue;
                    _gates.Add(g);
                }
            }

            _gates.Sort((a, b) =>
            {
                int byWhen = ((byte)a.when).CompareTo((byte)b.when);
                if (byWhen != 0) return byWhen;
                int byOrder = a.order.CompareTo(b.order);
                return byOrder != 0 ? byOrder : string.CompareOrdinal(a.name, b.name);
            });

            if (_gates.Count > MatchMotor.MaxGates)
            {
                Debug.LogWarning(
                    $"{name}: {_gates.Count} gates in this scene and only {MatchMotor.MaxGates} can be tracked.",
                    this);
                _gates.RemoveRange(MatchMotor.MaxGates, _gates.Count - MatchMotor.MaxGates);
            }

            for (int i = 0; i < _gates.Count; i++)
            {
                _gateRects.Add(new List<Rect>());
                _gateSpans.Add(new List<Span>());
                _gates[i].Baked(-1);
            }
        }

        bool TakeForGate(GameObject owner, SimColliderKind kind, in Bounds box, Span z)
        {
            if (_gates.Count == 0 || kind != SimColliderKind.Solid) return false;

            ArenaGate gate = owner.GetComponentInParent<ArenaGate>();
            if (gate == null) return false;

            int index = _gates.IndexOf(gate);
            if (index < 0) return false;

            _gateRects[index].Add(new Rect(box.min.x, box.min.y, box.size.x, box.size.y));
            _gateSpans[index].Add(z);
            return true;
        }

        static void Fill(List<Span> depths, int upTo, Span z)
        {
            while (depths.Count < upTo) depths.Add(z);
        }

        static readonly Vector3[] _corners = new Vector3[8];

        void FillLean(List<Span> leanX, List<Span> leanZ, int upTo, Transform t, Collider col)
        {
            while (leanX.Count < upTo)
            {
                Corners(t, col);
                int[] order = { 0, 1, 2, 3, 4, 5, 6, 7 };
                System.Array.Sort(order, (p, q) => _corners[p].y.CompareTo(_corners[q].y));

                float bx = 0f, tx = 0f, bz = 0f, tz = 0f;
                for (int i = 0; i < 4; i++) { bx += _corners[order[i]].x; bz += _corners[order[i]].z; }
                for (int i = 4; i < 8; i++) { tx += _corners[order[i]].x; tz += _corners[order[i]].z; }
                leanX.Add(new Span(ToFix(bx / 4f), ToFix(tx / 4f)));
                leanZ.Add(new Span(ToFix(bz / 4f), ToFix(tz / 4f)));
            }
        }

        static void Corners(Transform t, Collider col)
        {
            Bounds local = SimCollider.LocalBox(t, col);
            Vector3 centre = local.center;
            Vector3 e = local.extents;
            int n = 0;
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
            for (int k = -1; k <= 1; k += 2)
                _corners[n++] = t.TransformPoint(centre + new Vector3(e.x * i, e.y * j, e.z * k));
        }

        bool TrySlope(Transform t, Collider col, List<Aabb> solids)
        {
            if (slopeStep <= 0.01f) return false;
            if (col != null && !(col is BoxCollider)) return false;

            Corners(t, col);

            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                if (_corners[i].x < minX) minX = _corners[i].x;
                if (_corners[i].x > maxX) maxX = _corners[i].x;
                if (_corners[i].y < minY) minY = _corners[i].y;
            }
            if (maxX - minX < slopeStep) return false;

            float riseL = TopAt(minX), riseR = TopAt(maxX);
            if (Mathf.Abs(riseL - riseR) < slopeMinRise) return false;

            int steps = Mathf.Clamp(Mathf.CeilToInt((maxX - minX) / slopeStep), 1, 64);
            float run = (maxX - minX) / steps;
            for (int i = 0; i < steps; i++)
            {
                float a = minX + run * i, b = a + run;
                float top = TopAt((a + b) * 0.5f);
                if (top - minY <= 0.001f) continue;

                Rect r = new Rect(a, minY, b - a, top - minY);
                solids.Add(SimCollider.RectToAabb(r));
                _gizmoSolid.Add(r);
            }
            return true;
        }

        static float TopAt(float x)
        {
            float top = float.MinValue;
            for (int i = 0; i < 8; i++)
            for (int j = i + 1; j < 8; j++)
            {
                Vector2 p = _corners[i], q = _corners[j];
                if (p.x == q.x) continue;
                if (x < Mathf.Min(p.x, q.x) || x > Mathf.Max(p.x, q.x)) continue;
                float y = p.y + (q.y - p.y) * (x - p.x) / (q.x - p.x);
                if (y > top) top = y;
            }
            return top;
        }

        static Fix Highest(List<Aabb> solids, List<Span> solidZ, Fix left, Fix right,
                           Span lane, Fix below, out bool found)
        {
            found = false;
            Fix top = default;

            for (int s = 0; s < solids.Count; s++)
            {
                Aabb floor = solids[s];
                if (floor.MaxY > below) continue;
                if (floor.MaxX <= left || floor.MinX >= right) continue;

                Span fz = s < solidZ.Count ? solidZ[s] : Span.Everywhere;
                if (fz.Max <= lane.Min || fz.Min >= lane.Max) continue;

                if (!found || floor.MaxY > top) { top = floor.MaxY; found = true; }
            }
            return top;
        }

        static Fix Step => Fix.FromMilli(300);

        static int GrowLaddersToTheFloor(List<Aabb> ladders, List<Span> ladderZ,
                                         List<Aabb> solids, List<Span> solidZ)
        {
            if (ladders.Count == 0 || solids.Count == 0) return 0;

            Fix inset = Fix.FromMilli(100);
            int grown = 0;

            for (int i = 0; i < ladders.Count; i++)
            {
                Aabb ladder = ladders[i];
                Span lane = i < ladderZ.Count ? ladderZ[i] : Span.Everywhere;

                Fix left = ladder.MinX + inset;
                Fix right = ladder.MaxX - inset;
                if (right <= left) { left = ladder.MinX; right = ladder.MaxX; }

                Fix landing = Highest(solids, solidZ, left, right, lane,
                                      ladder.MaxY + Step, out bool haveLanding);
                if (!haveLanding) continue;

                Fix top = Highest(solids, solidZ, left, right, lane,
                                  landing - Step, out bool haveFloor);
                if (!haveFloor || top >= ladder.MinY) continue;

                ladder.MinY = top;
                ladders[i] = ladder;
                grown++;
            }

            return grown;
        }

        int CutHatches(List<Aabb> solids, List<Span> depths, List<Aabb> ladders)
        {
            if (ladders.Count == 0 || solids.Count == 0) return 0;

            Fix margin = Fix.FromMilli(Mathf.RoundToInt(Mathf.Max(0f, hatchMargin) * 1000f));
            Fix minOverlap = Fix.FromMilli(Mathf.RoundToInt(Mathf.Max(0f, hatchMinOverlap) * 1000f));
            Fix sliver = Fix.FromMilli(50);
            int cut = 0;

            List<Aabb> working = new List<Aabb>(solids.Count + ladders.Count);
            List<Span> workingZ = new List<Span>(solids.Count + ladders.Count);

            foreach (Aabb ladder in ladders)
            {
                Fix holeMin = ladder.MinX - margin;
                Fix holeMax = ladder.MaxX + margin;

                working.Clear();
                workingZ.Clear();
                for (int s = 0; s < solids.Count; s++)
                {
                    Aabb solid = solids[s];
                    Span z = s < depths.Count ? depths[s] : Span.Everywhere;

                    bool crossesX = solid.MinX < holeMax && solid.MaxX > holeMin;
                    Fix overlapY = Fix.Min(solid.MaxY, ladder.MaxY)
                                 - Fix.Max(solid.MinY, ladder.MinY);

                    if (!crossesX || overlapY <= minOverlap)
                    {
                        working.Add(solid);
                        workingZ.Add(z);
                        continue;
                    }

                    cut++;

                    if (holeMin - solid.MinX > sliver)
                    {
                        working.Add(new Aabb(solid.MinX, solid.MinY, holeMin, solid.MaxY));
                        workingZ.Add(z);
                    }

                    if (solid.MaxX - holeMax > sliver)
                    {
                        working.Add(new Aabb(holeMax, solid.MinY, solid.MaxX, solid.MaxY));
                        workingZ.Add(z);
                    }
                }

                solids.Clear();
                solids.AddRange(working);
                depths.Clear();
                depths.AddRange(workingZ);
            }

            return cut;
        }

        bool IsBackdrop(Bounds b) => dropBackdrop && b.min.z >= planeZ + backdropBehind;

        bool ReachesPlane(Bounds b) =>
            b.max.z >= planeZ - planeThickness && b.min.z <= planeZ + planeThickness;

        IEnumerable<GameObject> RootObjects()
        {
            Scene scene = gameObject.scene;
            if (!scene.IsValid() || !scene.isLoaded) scene = SceneManager.GetActiveScene();
            if (!scene.IsValid()) yield break;

            foreach (GameObject go in scene.GetRootGameObjects()) yield return go;
        }

        void Add(SimColliderKind kind, Rect r,
                 List<Aabb> solids, List<Aabb> oneWay, List<Aabb> ladders, float depth)
        {
            if (r.width <= 0f || r.height <= 0f) return;

            Aabb box = SimCollider.RectToAabb(r);
            switch (kind)
            {
                case SimColliderKind.OneWay: oneWay.Add(box); _gizmoOneWay.Add(r); break;
                case SimColliderKind.Ladder:
                    ladders.Add(box); _gizmoLadder.Add(r); _ladderDepth.Add(depth); break;
                default: solids.Add(box); _gizmoSolid.Add(r); break;
            }
        }

        // ------------------------------------------------------------------ bake dump
        //
        // The handshake can say two devices baked different arenas; it cannot say WHICH box.
        // So every bake in play writes its boxes, in millimetres and with the object each came
        // from, to persistentDataPath -- which the editor and a desktop player share -- and
        // compares itself with the other side's file. Testing a build against the editor on
        // one machine then names the object that differs instead of leaving it to be guessed.

        static string _dumpMine, _dumpTheirs;

        void WriteDump()
        {
            string scene = gameObject.scene.name;
            string side = Application.isEditor ? "editor" : "player";
            string other = Application.isEditor ? "player" : "editor";
            string dir = Application.persistentDataPath;
            _dumpMine = System.IO.Path.Combine(dir, $"bake {scene} {side}.txt");
            _dumpTheirs = System.IO.Path.Combine(dir, $"bake {scene} {other}.txt");

            var text = new System.Text.StringBuilder();
            text.AppendLine($"{scene} {side} fingerprint {World.Fingerprint():X8} "
                            + $"{System.DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            DumpBoxes(text, "solid", World.Solids, World.SolidZ);
            DumpBoxes(text, "oneway", World.OneWay, World.OneWayZ);
            DumpBoxes(text, "ladder", World.Ladders, World.LadderZ);
            text.AppendLine($"chests {World.Chests.Length} gates {World.Gates.Length} "
                            + $"walls {World.Walls.Length}");

            try
            {
                System.IO.File.WriteAllText(_dumpMine, text.ToString());
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"{name}: could not write {_dumpMine}: {e.Message}", this);
                return;
            }

            string diff = FirstDifference();
            if (diff == null)
                Debug.Log($"{name}: bake written to {_dumpMine}", this);
            else if (diff.Length == 0)
                Debug.Log($"{name}: this {side} bakes {scene} exactly as the {other} did", this);
            else
                Debug.LogError($"{name}: the {side} and the {other} bake {scene} differently. {diff}",
                               this);
        }

        void DumpBoxes(System.Text.StringBuilder text, string what, Aabb[] boxes, Span[] depth)
        {
            for (int i = 0; i < boxes.Length; i++)
            {
                Aabb b = boxes[i];
                string z = depth != null && i < depth.Length
                    ? $" z {depth[i].Min.ToMilli()}..{depth[i].Max.ToMilli()}"
                    : "";
                text.AppendLine($"{what} {i}: x {b.MinX.ToMilli()}..{b.MaxX.ToMilli()} "
                                + $"y {b.MinY.ToMilli()}..{b.MaxY.ToMilli()}{z} <- {Blame(b)}");
            }
        }

        /// <summary>
        /// The first box the two sides disagree on, both versions with the object each came
        /// from; empty when they agree; null when there is no other side to compare with.
        /// Files only, no Unity calls, so the netcode can ask it from anywhere.
        /// </summary>
        public static string FirstDifference()
        {
            if (_dumpMine == null || _dumpTheirs == null) return null;
            try
            {
                if (!System.IO.File.Exists(_dumpTheirs)) return null;
                string[] mine = System.IO.File.ReadAllLines(_dumpMine);
                string[] theirs = System.IO.File.ReadAllLines(_dumpTheirs);
                string when = theirs.Length > 0 ? theirs[0] : "?";

                int n = Mathf.Max(mine.Length, theirs.Length);
                for (int i = 1; i < n; i++)
                {
                    string a = i < mine.Length ? mine[i] : "(nothing)";
                    string b = i < theirs.Length ? theirs[i] : "(nothing)";
                    if (Numbers(a) == Numbers(b)) continue;
                    return $"First difference -- here: {a} | there: {b} | (other side: {when})";
                }
                return "";
            }
            catch (System.Exception)
            {
                return null;
            }
        }

        static string Numbers(string line)
        {
            int cut = line.IndexOf(" <- ", System.StringComparison.Ordinal);
            return cut < 0 ? line : line.Substring(0, cut);
        }

        public string Blame(Aabb box)
        {
            float x0 = box.MinX.ToMilli() / 1000f, x1 = box.MaxX.ToMilli() / 1000f;
            float y0 = box.MinY.ToMilli() / 1000f, y1 = box.MaxY.ToMilli() / 1000f;

            string best = null;
            float bestMiss = float.MaxValue;

            foreach (GameObject root in RootObjects())
            {
                root.GetComponentsInChildren(true, _markedBuffer);
                foreach (SimCollider c in _markedBuffer)
                {
                    if (c == null) continue;
                    Consider(c.name + " (marked " + c.kind + ")", c.WorldBounds,
                             c.transform, ref best, ref bestMiss, x0, y0, x1, y1);
                }

                root.GetComponentsInChildren(true, _colliderBuffer);
                foreach (Collider col in _colliderBuffer)
                {
                    if (col == null) continue;
                    Consider(col.name + " (" + col.GetType().Name + " on the art)",
                             SimCollider.WorldBox(col.transform, col), col.transform,
                             ref best, ref bestMiss, x0, y0, x1, y1);
                }
            }

            if (best == null) return "nothing in the scene matches that box";
            return bestMiss <= 0.02f
                ? best
                : best + $" — nearest match, {bestMiss:0.00} m out";
        }

        static void Consider(string what, Bounds b, Transform t,
                             ref string best, ref float bestMiss,
                             float x0, float y0, float x1, float y1)
        {
            float miss = Mathf.Abs(b.min.x - x0) + Mathf.Abs(b.max.x - x1)
                       + Mathf.Abs(b.min.y - y0) + Mathf.Abs(b.max.y - y1);
            if (miss >= bestMiss) return;
            bestMiss = miss;
            best = Path(t) + " — " + what +
                   $", {b.size.x:0.00} x {b.size.y:0.00} x {b.size.z:0.00} m at z " +
                   $"{b.min.z:0.00}..{b.max.z:0.00}";
        }

        static readonly string[] LadderWords =
            { "ladder", "rung", "драбин", "лестниц", "сходин" };

        [ContextMenu("Audit the bake")]
        public void AuditBake()
        {
            Bake();

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.Append(name).Append(" — bake audit\n");
            sb.Append("  ").Append(LastReport).Append('\n');

            bool anyLadderLayer = ladderLayers.value != 0;
            sb.Append($"\n  Ladder Layers is {(anyLadderLayer ? "set" : "EMPTY")}.\n");

            List<string> wrong = new List<string>();
            List<string> right = new List<string>();
            int unmarked = 0;

            foreach (GameObject root in RootObjects())
            {
                root.GetComponentsInChildren(true, _colliderBuffer);
                foreach (Collider col in _colliderBuffer)
                {
                    if (col == null) continue;

                    SimCollider marker = col.GetComponent<SimCollider>();
                    if (marker == null) unmarked++;
                    if (!LooksLikeLadder(col.name)) continue;

                    bool byMarker = marker != null && marker.kind == SimColliderKind.Ladder;
                    bool byLayer = (ladderLayers.value & (1 << col.gameObject.layer)) != 0;

                    if (byMarker || byLayer) right.Add(col.name);
                    else wrong.Add($"{Path(col.transform)} — " +
                                   (marker == null ? "no SimCollider" : $"SimCollider is {marker.kind}") +
                                   $", layer {LayerMask.LayerToName(col.gameObject.layer)}");
                }
            }

            sb.Append($"\n  {unmarked} collider(s) carry no SimCollider.\n");
            if (wrong.Count == 0)
                sb.Append($"\n  All ladder-named objects bake properly ({right.Count} named, {World.Ladders.Length} baked).\n");
            else
            {
                sb.Append($"\n  {wrong.Count} object(s) named like a ladder do not bake as one:\n");
                foreach (string w in wrong) sb.Append("    ").Append(w).Append('\n');
            }

            Debug.Log(sb.ToString(), this);
        }

        static bool LooksLikeLadder(string objectName)
        {
            string lower = objectName.ToLowerInvariant();
            foreach (string word in LadderWords)
                if (lower.Contains(word)) return true;
            return false;
        }

        static string Path(Transform t)
        {
            string path = t.name;
            for (Transform p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        void OnDrawGizmosSelected()
        {
            if (!drawBakedBoxes) return;
            if (!Application.isPlaying && World == null) Bake();

            Draw(_gizmoSolid, new Color(0.2f, 0.9f, 1f, 0.8f));
            Draw(_gizmoOneWay, new Color(1f, 0.85f, 0.2f, 0.8f));
            Draw(_gizmoLadder, new Color(0.4f, 1f, 0.4f, 0.8f));
            Draw(_gizmoChest, new Color(1f, 0.45f, 0.85f, 0.8f));
            Draw(_gizmoGate, new Color(0.55f, 0.75f, 1f, 0.9f));
        }

        void Draw(List<Rect> rects, Color color)
        {
            Gizmos.color = color;
            foreach (Rect r in rects)
                Gizmos.DrawWireCube(new Vector3(r.center.x, r.center.y, 0f),
                                    new Vector3(r.width, r.height, 0.05f));
        }
    }
}