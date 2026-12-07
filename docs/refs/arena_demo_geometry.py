"""Bakes Arena_Forest.unity the way SimWorldBaker does, so the harness measures the real level.

The location in Arena_Demo was built in 3D by hand. The simulation is flat, so what the fight
actually happens on is not the geometry in the scene view — it is the set of boxes the bake
produces from it: scenery culled by depth, anything marked Ignore dropped, and a hatch cut
through every solid a ladder passes through. Reading the scene file and doing exactly that is
the only way to test the level we ship rather than a description of it.

Mirrors: SimWorldBaker.Bake, SimWorldBaker.CutHatches, SimCollider.WorldRect.
"""
import math
import os
import re

from sim_motor_mirror import X, C

SCENE = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                     "..", "..", "Assets", "Scenes", "Arena_Forest.unity")

SIM_COLLIDER_GUID = "a92ea500d0103a36b3143c8a534b18b2"
CHEST_GUID = "b133d746e1ad16c0613fc1ce415afb0c"
PLAYER_GUID = "882fe3a922af38d6658c85cd54734955"
BAKER_GUID = "dbc7640cd37666d57e8cc1de33f92772"
GATE_GUID = "2d7a16f4c8b94e03a5f61d820c74b9e5"

# Unity's built-in meshes, as (local centre, local half-extents). Cylinder and Capsule are TWO
# units tall, which is the whole reason the bake may not assume a unit cube.
PRIMITIVE_BOX = {
    "10202": ([0.0, 0.0, 0.0], [0.5, 0.5, 0.5]),    # Cube
    "10206": ([0.0, 0.0, 0.0], [0.5, 1.0, 0.5]),    # Cylinder
    "10207": ([0.0, 0.0, 0.0], [0.5, 0.5, 0.5]),    # Sphere
    "10208": ([0.0, 0.0, 0.0], [0.5, 1.0, 0.5]),    # Capsule
    "10209": ([0.0, 0.0, 0.0], [5.0, 0.0, 5.0]),    # Plane
    "10210": ([0.0, 0.0, 0.0], [0.5, 0.5, 0.0]),    # Quad
}

SOLID, ONEWAY, LADDER, IGNORE = 0, 1, 2, 3


# ---------------------------------------------------------------- the scene file

def _docs(text):
    out = {}
    for m in re.finditer(r'^--- !u!(\d+) &(\d+)(?: stripped)?\n', text, re.M):
        nxt = text.find('\n--- !u!', m.end())
        out[int(m.group(2))] = (int(m.group(1)),
                                text[m.end(): nxt if nxt != -1 else len(text)])
    return out


def _vec(body, name, default=None):
    m = re.search(r'^\s{2}' + re.escape(name) + r':\s*\{(.*?)\}', body, re.M | re.S)
    if not m:
        return default
    d = {}
    for kv in m.group(1).split(','):
        k, _, v = kv.partition(':')
        d[k.strip()] = float(v)
    return d


class _ZeroMatch:
    @staticmethod
    def group(_):
        return 0


_ZERO = _ZeroMatch()


def _ref(body, name):
    m = re.search(r'^\s{2}' + re.escape(name) + r':\s*\{fileID: (-?\d+)', body, re.M)
    return int(m.group(1)) if m else 0


def _field(body, name, cast=float, default=None):
    # (.+?) rather than (\S+): a value with a space in it is still a value, and m_Name is
    # the one that matters — "Player 1" used to read back as nothing at all.
    m = re.search(r'^\s+' + re.escape(name) + r': (.+?)\s*$', body, re.M)
    return cast(m.group(1)) if m else default


def _qmat(q):
    x, y, z, w = q
    n = math.sqrt(x * x + y * y + z * z + w * w) or 1.0
    x, y, z, w = x / n, y / n, z / n, w / n
    return [[1 - 2 * (y * y + z * z), 2 * (x * y - w * z), 2 * (x * z + w * y)],
            [2 * (x * y + w * z), 1 - 2 * (x * x + z * z), 2 * (y * z - w * x)],
            [2 * (x * z - w * y), 2 * (y * z + w * x), 1 - 2 * (x * x + y * y)]]


def _mul(a, b):
    return [[sum(a[i][k] * b[k][j] for k in range(3)) for j in range(3)] for i in range(3)]


def _apply(m, v):
    return [sum(m[i][k] * v[k] for k in range(3)) for i in range(3)]


_PREFABS = {}


def _prefab(guid):
    """The one chest prefab behind a guid: its root transform, reach box and Chest fields."""
    if guid in _PREFABS:
        return _PREFABS[guid]
    root = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                        "..", "..", "Assets")
    path = None
    for base, _dirs, files in os.walk(root):
        for f in files:
            if f.endswith('.prefab.meta'):
                if f'guid: {guid}' in open(os.path.join(base, f), encoding='utf-8',
                                           errors='ignore').read():
                    path = os.path.join(base, f[:-5])
                    break
        if path:
            break
    if path is None:
        _PREFABS[guid] = None
        return None
    text = open(path, encoding='utf-8').read()
    docs = _docs(text)
    chest = next((b for cls, b in docs.values()
                  if cls == 114 and f'guid: {CHEST_GUID}' in b), None)
    if chest is None:
        _PREFABS[guid] = dict(text=text)        # some other prefab; not a chest
        return _PREFABS[guid]
    owner = _ref(chest, 'm_GameObject')
    box = next(b for cls, b in docs.values()
               if cls == 65 and _ref(b, 'm_GameObject') == owner)
    tr = next(b for cls, b in docs.values()
              if cls == 4 and _ref(b, 'm_GameObject') == owner)
    go = next(b for fid, (cls, b) in docs.items() if cls == 1 and fid == owner)
    _PREFABS[guid] = dict(
        text=text,
        pos=_vec(tr, 'm_LocalPosition', {'x': 0, 'y': 0, 'z': 0}),
        scale=_vec(tr, 'm_LocalScale', {'x': 1, 'y': 1, 'z': 1}),
        centre=_vec(box, 'm_Center', {'x': 0, 'y': 0, 'z': 0}),
        size=_vec(box, 'm_Size', {'x': 1, 'y': 1, 'z': 1}),
        kind=_field(chest, 'kind', int, 0),
        contents=_field(chest, 'contents', int, 0),
        name=_field(go, 'm_Name', str, 'chest'))
    return _PREFABS[guid]


class Scene:
    """Just enough of Unity's transform hierarchy to reproduce Collider.bounds."""

    def __init__(self, path=SCENE):
        self.docs = _docs(open(path, encoding='utf-8').read())
        self.transforms, self.gos = {}, {}
        for fid, (cls, body) in self.docs.items():
            if cls == 4:
                self.transforms[fid] = dict(
                    go=_ref(body, 'm_GameObject'),
                    pos=_vec(body, 'm_LocalPosition', {'x': 0, 'y': 0, 'z': 0}),
                    rot=_vec(body, 'm_LocalRotation', {'x': 0, 'y': 0, 'z': 0, 'w': 1}),
                    scale=_vec(body, 'm_LocalScale', {'x': 1, 'y': 1, 'z': 1}),
                    parent=_ref(body, 'm_Father'))
            elif cls == 1:
                comps = []
                lst = re.search(r'  m_Component:\n((?:  - component: \{fileID: -?\d+\}\n)*)', body)
                if lst and lst.group(1):
                    comps = [int(v) for v in re.findall(r'fileID: (-?\d+)', lst.group(1))]
                self.gos[fid] = dict(name=_field(body, 'm_Name', str, ''),
                                     active=_field(body, 'm_IsActive', int, 1),
                                     comps=comps)
        self.tr_of_go = {v['go']: k for k, v in self.transforms.items() if v['go']}
        self._fixed = {}                     # synthetic transforms, already in world
        self.instanced = self._adopt_instances()
        self.inside_prefabs = self._adopt_prefab_markers()
        self._art = None

    def prefab_art(self):
        """Where every prefab instance in the scene STANDS, with its name.

        The scene lists an instance and nothing else -- no renderers, no bounds -- so a
        check that walks the scene's renderers sees an arena made of whatever was built
        by hand and none of what it was dressed with. In Arena_Mine that is almost all
        of it, and the first thing it cost was a false alarm: a rule asking what is
        drawn below the lowest floor reported a void under a mine somebody had just
        spent an afternoon filling with rock.

        Positions and not boxes, deliberately. Reading every mesh is slow and, for the
        one case that matters most, wrong: a weapon hangs off a hand bone at whatever
        size the model came in at, because ItemModels.Fit sizes it when the game runs,
        so the file says a spear is 158 m tall. Where a thing stands is in the scene,
        is exact, and is enough to answer whether anything is down there at all.

        Kept out of self.gos on purpose: art is not collision, and anything the bake
        walks becomes collision.
        """
        if self._art is not None:
            return self._art

        self._art = []
        self.art_unplaceable = 0
        for fid, (cls, body) in sorted(self.docs.items()):
            if cls != 1001:
                continue
            placed = _instance_basis(self, fid)
            if placed is None:
                self.art_unplaceable += 1
                continue
            name = re.search(r'propertyPath: m_Name\n\s+value: ([^\n]*)', body)
            self._art.append((placed[0], name.group(1).strip() if name else 'a prefab'))
        return self._art

    def _adopt_prefab_markers(self):
        """Markers that live INSIDE a prefab, which the scene file does not mention at all.

        Everything above reads the scene. A component added to an INSTANCE is in the scene
        as an ordinary MonoBehaviour, and _adopt_instances finds it. A component that is
        part of the PREFAB is not in the scene in any form -- no document, no stripped
        shell, nothing -- and this harness was simply blind to it.

        Unity is not: SimWorldBaker walks GetComponentsInChildren, which does not care
        where a component came from. So the two disagreed, and the way that fails is the
        worst available -- the arena works in the editor while the checks report an arena
        with no ladders in it, which is indistinguishable from the checks being right.

        It matters now because the right place for a ladder's climbable box is INSIDE the
        ladder. A box kept in step with art by hand goes out of step with it the first
        time somebody nudges the art, which is exactly what happened to the mine's two.

        What this cannot do is resolve a prefab nested inside another prefab, so it counts
        those rather than quietly measuring a smaller arena.
        """
        self.nested_skipped = 0
        found = {}
        for fid, (cls, body) in sorted(self.docs.items()):
            if cls != 1001:
                continue
            src = re.search(r'm_SourcePrefab: \{fileID: \d+, guid: ([0-9a-f]{32})', body)
            if not src:
                continue
            path = _asset_of(src.group(1))
            if path is None or not path.endswith('.prefab'):
                continue
            try:
                inner = _docs(open(path, encoding='utf-8', errors='ignore').read())
            except OSError:
                continue
            if not any(c == 114 and SIM_COLLIDER_GUID in b for c, b in inner.values()):
                continue

            placed = _instance_basis(self, fid)
            if placed is None:
                continue
            origin, basis = placed
            gone = {int(v) for v in re.findall(
                r'm_RemovedComponents:\n((?:  - \{fileID: -?\d+, guid: [0-9a-f]{32}, '
                r'type: \d\}\n)+)', body) for v in re.findall(r'fileID: (-?\d+)', v)}
            nested = any(c == 1001 for c, _b in inner.values())

            for cfid, (ccls, cbody) in sorted(inner.items()):
                if ccls != 114 or SIM_COLLIDER_GUID not in cbody or cfid in gone:
                    continue
                owner = _ref(cbody, 'm_GameObject')
                chain = _prefab_chain(inner, owner)
                if chain is None:
                    self.nested_skipped += 1 if nested else 0
                    continue
                lo, lb = chain

                tfid = -(abs(hash((fid, cfid))) % (1 << 50)) - (1 << 52)
                while tfid in self.transforms or tfid in self._fixed:
                    tfid -= 1
                gfid, cid = tfid - 1, tfid - 2
                while gfid in self.gos:
                    gfid -= 3
                while cid in self.docs:
                    cid -= 3

                self._fixed[tfid] = ([origin[i] + _apply(basis, lo)[i] for i in range(3)],
                                     _mul(basis, lb))
                self.transforms[tfid] = dict(go=gfid, pos={'x': 0, 'y': 0, 'z': 0},
                                             rot={'x': 0, 'y': 0, 'z': 0, 'w': 1},
                                             scale={'x': 1, 'y': 1, 'z': 1}, parent=0)
                self.tr_of_go[gfid] = tfid
                self.docs[cid] = (114, cbody)

                comps = [cid]
                boxer = _prefab_box_doc(inner, owner)
                if boxer is not None:
                    bid = cid - 1
                    while bid in self.docs:
                        bid -= 1
                    self.docs[bid] = boxer
                    comps.append(bid)

                self.gos[gfid] = dict(
                    name=_field(inner.get(owner, (0, ''))[1], 'm_Name', str, 'inside a prefab'),
                    active=1, comps=comps, source=str(owner), guid=src.group(1))
                found[gfid] = fid
        return found


    def _adopt_instances(self):
        """Markers that were added to a PREFAB INSTANCE, which the loop above cannot see.

        A prefab instance does not write its GameObjects into the scene. It writes one
        PrefabInstance block, and a "stripped" GameObject -- no name, no components, no
        transform -- for each one the scene refers to. So a SimCollider added to an
        instance lands in the file as an ordinary MonoBehaviour whose m_GameObject points
        at a shell, and reading only real GameObjects misses it completely.

        That is not an edge case here. It is how all four ladders are marked, and the
        harness duly reported zero ladders in an arena that has four of them -- the whole
        route between storeys, invisible to every test in this folder while Unity had it
        right all along. The Nordic arena is 165 prefab instances and would be a blank
        sheet for the same reason.

        What it CANNOT do is place a marker added to a child of an instance: that needs
        the prefab's own hierarchy, and a model prefab's internals are inside the .fbx.
        Every marker this project adds goes on the instance root -- that is what the
        setup tools do, and what Unity shows you when you select one -- so the root's
        transform is used and `assumed_root` counts how often that assumption was made,
        rather than letting it pass silently.
        """
        self.assumed_root = 0
        found = {}
        for fid, (cls, body) in self.docs.items():
            if cls != 1001:
                continue
            added = re.findall(r'addedObject: \{fileID: (-?\d+)\}', body)
            if not added:
                continue

            mods = dict(re.findall(r'propertyPath: (\S+)\n\s+value: ([^\n]*)', body))
            def mod(name, default):
                try:
                    return float(mods[name].strip())
                except (KeyError, ValueError):
                    return default

            owners = {}
            for ref in added:
                cls2, comp = self.docs.get(int(ref), (0, ''))
                if not comp:
                    continue
                owners.setdefault(_ref(comp, 'm_GameObject'), []).append(int(ref))

            for owner, comps in owners.items():
                # A stripped GameObject IS in self.gos -- the loop above reads it, finds
                # no name and no components, and files an empty shell. That shell is the
                # thing to fill in, so "already known" is not a reason to skip: it is the
                # symptom. Only an object with a transform of its own is left alone.
                if not owner or owner in self.tr_of_go:
                    continue
                self.assumed_root += 1
                tfid = -abs(fid)                       # a transform id of its own
                self.transforms[tfid] = dict(
                    go=owner,
                    pos={a: mod('m_LocalPosition.' + a, 0.0) for a in 'xyz'},
                    rot={a: mod('m_LocalRotation.' + a, 1.0 if a == 'w' else 0.0)
                         for a in 'xyzw'},
                    scale={a: mod('m_LocalScale.' + a, 1.0) for a in 'xyz'},
                    # NOT _ref: inside a PrefabInstance this field lives under
                    # m_Modification at four spaces, and _ref only matches two. It
                    # therefore read 0 -- "parented to the scene root" -- for every
                    # instance in the project. Invisible in Arena_Forest, whose Arena
                    # root sits at the origin, and worth twenty-one metres in the
                    # Nordic arena, whose Arena root is at z +21.19: the two ladders
                    # came out stranded in empty space and were duly culled off the
                    # plane, which looked exactly like somebody having misplaced them.
                    parent=int((re.search(r'm_TransformParent: \{fileID: (-?\d+)\}',
                                          body) or _ZERO).group(1)))
                self.tr_of_go[owner] = tfid
                # Where it came from, so local_box can go and read the prefab when the
                # scene has nothing to measure. Without this the object is a unit cube.
                src = re.search(
                    r'm_CorrespondingSourceObject: \{fileID: (-?\d+), guid: ([0-9a-f]{32})',
                    self.docs.get(owner, (0, ''))[1])
                prefab = re.search(r'm_SourcePrefab: \{fileID: \d+, guid: ([0-9a-f]{32})', body)
                self.gos[owner] = dict(
                    name=mods.get('m_Name', '').strip() or f'instance {fid}',
                    active=int(mod('m_IsActive', 1.0)),
                    comps=comps,
                    source=src.group(1) if src else None,
                    guid=(src.group(2) if src else
                          (prefab.group(1) if prefab else None)))
                found[owner] = fid
        return found

    # --- transforms

    def basis(self, tfid):
        # A marker that lives INSIDE a prefab has no transform chain in the scene, so its
        # world placement is worked out once and kept here rather than composed on the
        # way up. Decomposing a chain back into one position, rotation and scale is only
        # exact when nothing in it shears, and there is no reason to find out the hard way.
        if tfid in self._fixed:
            return self._fixed[tfid]

        chain = []
        cur = tfid
        while cur in self.transforms:
            chain.append(self.transforms[cur])
            cur = self.transforms[cur]['parent']
        origin, basis = [0.0, 0.0, 0.0], [[1, 0, 0], [0, 1, 0], [0, 0, 1]]
        for tr in reversed(chain):
            p, s = tr['pos'], tr['scale']
            lp = _apply(basis, [p['x'], p['y'], p['z']])
            origin = [origin[i] + lp[i] for i in range(3)]
            basis = _mul(basis, _qmat((tr['rot']['x'], tr['rot']['y'],
                                      tr['rot']['z'], tr['rot'].get('w', 1))))
            basis = [[basis[i][0] * s['x'], basis[i][1] * s['y'], basis[i][2] * s['z']]
                     for i in range(3)]
        return origin, basis

    def active(self, go):
        """A GameObject is only in the bake if nothing above it is switched off."""
        cur = self.tr_of_go.get(go)
        while cur in self.transforms:
            if not self.gos.get(self.transforms[cur]['go'], {}).get('active', 1):
                return False
            cur = self.transforms[cur]['parent']
        return True

    # --- prefab instances

    def prefab_chests(self):
        """The chests, which are prefab instances: the component lives in the prefab file.

        SimWorldBaker finds them with GetComponentsInChildren, which does not care whether an
        object came from a prefab. A harness that only reads the scene file does, so it has to
        open the prefab and apply the instance's overrides itself — otherwise the level tests
        green with no loot in it at all.
        """
        out = []
        for fid, (cls, body) in sorted(self.docs.items()):
            if cls != 1001:
                continue
            src = re.search(r'm_SourcePrefab: \{fileID: \d+, guid: (\w+)', body)
            if not src:
                continue
            prefab = _prefab(src.group(1))
            if prefab is None or CHEST_GUID not in prefab['text']:
                continue
            mods = dict(re.findall(r'propertyPath: (\S+)\n      value: (\S*)', body))
            pos = [float(mods.get('m_LocalPosition.' + a, prefab['pos'][a])) for a in 'xyz']
            scale = [float(mods.get('m_LocalScale.' + a, prefab['scale'][a])) for a in 'xyz']
            origin, basis = self.basis(_ref(body, 'm_TransformParent'))
            wp = [origin[i] + _apply(basis, pos)[i] for i in range(3)]
            centre, size = prefab['centre'], prefab['size']
            half = [size['x'] / 2 * scale[0], size['y'] / 2 * scale[1], size['z'] / 2 * scale[2]]
            c = [wp[i] + _apply(basis, [centre['x'] * scale[0], centre['y'] * scale[1],
                                        centre['z'] * scale[2]])[i] for i in range(3)]
            ext = [sum(abs(basis[i][k]) * half[k] for k in range(3)) for i in range(3)]
            lo = [c[i] - ext[i] for i in range(3)]
            hi = [c[i] + ext[i] for i in range(3)]
            out.append((_aabb(lo, hi),
                        int(mods.get('kind', prefab['kind'])),
                        int(mods.get('contents', prefab['contents'])),
                        mods.get('m_Name', prefab['name'])))
        return out

    # --- colliders

    def local_box(self, go):
        """The box this object occupies in its OWN space, exactly as SimCollider.LocalBox:
        the BoxCollider's if it has one, the mesh's own bounds if it has a mesh, a unit cube
        when it has neither. Unity's Cylinder and Capsule meshes are TWO units tall, so a
        unit cube guessed at the pivot bakes a pillar at half its visible height."""
        for c in self.gos[go]['comps']:
            cls, body = self.docs.get(c, (0, ''))
            if cls == 65:                                   # BoxCollider
                centre = _vec(body, 'm_Center', {'x': 0, 'y': 0, 'z': 0})
                size = _vec(body, 'm_Size', {'x': 1, 'y': 1, 'z': 1})
                return ([centre['x'], centre['y'], centre['z']],
                        [size['x'] / 2, size['y'] / 2, size['z'] / 2])
        for c in self.gos[go]['comps']:
            cls, body = self.docs.get(c, (0, ''))
            if cls == 114 and 'meshBox:' in body:           # SimCollider's measured mesh
                m = re.search(r'meshBox:\n\s+m_Center: (\{[^}]*\})\n\s+m_Extent: (\{[^}]*\})',
                              body)
                if m:
                    c3 = _vec('  m_Center: ' + m.group(1), 'm_Center')
                    e3 = _vec('  m_Extent: ' + m.group(2), 'm_Extent')
                    if c3 and e3 and any(e3[a] for a in 'xyz'):
                        return ([c3['x'], c3['y'], c3['z']], [e3['x'], e3['y'], e3['z']])
        for c in self.gos[go]['comps']:
            cls, body = self.docs.get(c, (0, ''))
            if cls != 33:                                   # MeshFilter
                continue
            m = re.search(r'm_Mesh: \{fileID: (-?\d+)', body)
            if m and m.group(1) in PRIMITIVE_BOX:
                return PRIMITIVE_BOX[m.group(1)]
            break
        got = self._prefab_box(go)
        if got is not None:
            return got
        return ([0.0, 0.0, 0.0], [0.5, 0.5, 0.5])

    def _prefab_box(self, go):
        """The box of an object that lives inside a prefab, read from the prefab.

        Everything above looks at the SCENE, and an object adopted from a prefab
        instance has almost nothing there -- its collider and its mesh are in the prefab
        file. Falling through to a unit cube is how both of Demo loc2's ladders came out
        0.61 m tall: a cube the size of the instance's scale, where the real ladder is
        2.2 m and the only way between floors. At runtime SimCollider.WorldBounds asks
        the Collider component and gets the right answer, so a harness that guesses a
        cube disagrees with the game about whether the arena can be climbed at all.
        """
        import os as _os
        src = self.gos[go].get('source')
        guid = self.gos[go].get('guid')
        if not src or not guid:
            return None
        try:
            from collider_check import guid_index, mesh_bounds
        except Exception:
            return None
        path = guid_index().get(guid)
        if not path or not _os.path.exists(path) or not path.endswith('.prefab'):
            return None
        text = open(path, encoding='utf-8', errors='ignore').read()

        name = None
        gm = re.search(r'--- !u!1 &%s\nGameObject:\n((?:.*\n)*?)(?=--- !u!)' % src, text)
        if gm:
            nm = re.search(r'm_Name: (.*)', gm.group(1))
            name = nm.group(1) if nm else None

        for cls, kind in ((65, 'BoxCollider'), (64, 'MeshCollider'), (33, 'MeshFilter')):
            for m in re.finditer(r'--- !u!%d &-?\d+\n%s:\n((?:.*\n)*?)(?=--- !u!|\Z)'
                                 % (cls, kind), text):
                body = m.group(1)
                if _ref(body, 'm_GameObject') != int(src):
                    continue
                if kind == 'BoxCollider':
                    c = _vec(body, 'm_Center', {'x': 0, 'y': 0, 'z': 0})
                    s = _vec(body, 'm_Size', {'x': 1, 'y': 1, 'z': 1})
                    return ([c['x'], c['y'], c['z']],
                            [s['x'] / 2, s['y'] / 2, s['z'] / 2])
                mm = re.search(r'm_Mesh: \{fileID: (-?\d+), guid: ([0-9a-f]{32})', body)
                if not mm:
                    continue
                got = mesh_bounds(mm.group(2), name)
                if got is None:
                    continue
                lo, hi = got
                return ([(lo[k] + hi[k]) / 2 for k in range(3)],
                        [(hi[k] - lo[k]) / 2 for k in range(3)])
        return None

    def bounds(self, go):
        """World-space Collider.bounds of the first collider on this object, or None."""
        for c in self.gos[go]['comps']:
            cls, body = self.docs.get(c, (0, ''))
            if cls == 65:                                   # BoxCollider
                centre = _vec(body, 'm_Center', {'x': 0, 'y': 0, 'z': 0})
                size = _vec(body, 'm_Size', {'x': 1, 'y': 1, 'z': 1})
                half = [size['x'] / 2, size['y'] / 2, size['z'] / 2]
            elif cls == 136:                                # CapsuleCollider
                centre = _vec(body, 'm_Center', {'x': 0, 'y': 0, 'z': 0})
                r = _field(body, 'm_Radius', float, 0.5)
                h = _field(body, 'm_Height', float, 2.0)
                axis = _field(body, 'm_Direction', int, 1)
                half = [r, r, r]
                half[axis] = max(r, h / 2)
            else:
                continue
            origin, basis = self.basis(self.tr_of_go[go])
            lc = _apply(basis, [centre['x'], centre['y'], centre['z']])
            wc = [origin[i] + lc[i] for i in range(3)]
            ext = [sum(abs(basis[i][k]) * half[k] for k in range(3)) for i in range(3)]
            return [wc[i] - ext[i] for i in range(3)], [wc[i] + ext[i] for i in range(3)]

        # No collider at all: SimCollider.RotatedBounds takes the box from the MESH, and
        # places it with TransformPoint, so a mesh whose pivot is not its centre gets a box
        # that sits on the mesh rather than beside it.
        if self.script(go, SIM_COLLIDER_GUID) is not None:
            origin, basis = self.basis(self.tr_of_go[go])
            centre, half = self.local_box(go)
            lc = _apply(basis, centre)
            wc = [origin[i] + lc[i] for i in range(3)]
            ext = [sum(abs(basis[i][k]) * half[k] for k in range(3)) for i in range(3)]
            return [wc[i] - ext[i] for i in range(3)], [wc[i] + ext[i] for i in range(3)]
        return None

    def _unused(self, go, centre, size, half, basis, origin):
        if True:
            lc = _apply(basis, [centre['x'], centre['y'], centre['z']])
            wc = [origin[i] + lc[i] for i in range(3)]
            ext = [sum(abs(basis[i][k]) * half[k] for k in range(3)) for i in range(3)]
            return [wc[i] - ext[i] for i in range(3)], [wc[i] + ext[i] for i in range(3)]
        return None

    def renders(self, go):
        """Does this object actually draw anything. An invisible collider cannot occlude."""
        return any(self.docs.get(c, (0, ''))[0] in (23, 137)       # Mesh/SkinnedMeshRenderer
                   for c in self.gos[go]['comps'])

    def occluders(self, plane_z):
        """Everything drawn between the camera and the gameplay plane, nearest first.

        SideViewCamera stands at planeZ - distance and looks along +Z, so anything with a
        smaller Z than the plane is between it and the fight. In a level modelled in 3D that
        set is the whole answer to "why can I not see my own fighter".
        """
        out = []
        for fid in self.gos:
            if fid not in self.tr_of_go or not self.renders(fid):
                continue
            b = self.bounds(fid)
            if b is None or b[0][2] >= plane_z:
                continue
            out.append((self.gos[fid]['name'], b[0], b[1]))
        out.sort(key=lambda r: r[1][2])
        return out

    def corners(self, go):
        """The eight world corners of this box, as (x, y, z). A tilted plank's silhouette is
        not its bounding box, and baking the box is what makes a ramp a wall. Z comes along
        because a ladder's lean is a question about depth as much as about X."""
        centre, half = self.local_box(go)
        origin, basis = self.basis(self.tr_of_go[go])
        out = []
        for i in (-1, 1):
            for j in (-1, 1):
                for k in (-1, 1):
                    local = [centre[0] + half[0] * i,
                             centre[1] + half[1] * j,
                             centre[2] + half[2] * k]
                    w = _apply(basis, local)
                    out.append((origin[0] + w[0], origin[1] + w[1], origin[2] + w[2]))
        return out

    def visual_offsets(self):
        """Where each fighter's MODEL sits relative to the body the simulation moves.

        Render() writes the simulated slice into the PlayerController's own transform.z every
        frame, so a visual root pushed forward in Z is the model and the body coming apart:
        the fighter collides where the simulation says and is drawn somewhere else, standing
        on nothing. Here it was 2.92 m — three metres in front of the platform under his feet.
        """
        out = []
        for fid, (cls, body) in self.docs.items():
            if cls != 114 or f'guid: {PLAYER_GUID}' not in body:
                continue
            go = _ref(body, 'm_GameObject')
            name = self.gos[go]['name'] if go in self.gos else '?'
            vr = re.search(r'visualRoot: \{fileID: (-?\d+)\}', body)
            if not vr or vr.group(1) == '0':
                out.append((name, (0.0, 0.0, 0.0)))
                continue
            out.append((name, self._local_pos(int(vr.group(1)))))
        return sorted(out)

    def _local_pos(self, tfid):
        """A transform's local position, read the way Unity reads it: a stripped prefab
        transform keeps its position in the PrefabInstance's modification list."""
        cls, body = self.docs.get(tfid, (0, ''))
        inst = re.search(r'm_PrefabInstance: \{fileID: (\d+)\}', body)
        src_tf = re.search(r'm_CorrespondingSourceObject: \{fileID: (-?\d+)', body)
        if inst and inst.group(1) != '0' and src_tf:
            _, ibody = self.docs.get(int(inst.group(1)), (0, ''))
            # Match the modification by TARGET. One PrefabInstance carries overrides for every
            # object in the prefab, bones included, so the first m_LocalPosition.x in the list
            # is almost never the root's.
            v = []
            for axis in 'xyz':
                m = re.search(
                    r'- target: \{fileID: ' + src_tf.group(1) + r',[^\n]*\n'
                    r'\s+propertyPath: m_LocalPosition\.' + axis + r'\n'
                    r'\s+value: ([-\d.eE+]+)', ibody)
                v.append(float(m.group(1)) if m else 0.0)
            return tuple(v)
        p = _vec(body, 'm_LocalPosition', {'x': 0, 'y': 0, 'z': 0})
        return (p['x'], p['y'], p['z'])

    def prefab_players(self):
        """Fighters that are prefab instances: index, x, feet y, facing, z."""
        found = []
        for fid, (cls, body) in self.docs.items():
            if cls != 1001:
                continue

            src_guid = re.search(r'm_SourcePrefab: \{fileID: \d+, guid: ([0-9a-f]{32})', body)
            if src_guid is None:
                continue
            prefab = _prefab(src_guid.group(1))
            if prefab is None or PLAYER_GUID not in prefab['text']:
                continue

            pos = {}
            for axis in 'xyz':
                m = re.search(r'propertyPath: m_LocalPosition\.' + axis
                              + r'\n      value: ([-\d.eE+]+)', body)
                pos[axis] = float(m.group(1)) if m else 0.0

            # The controller's own settings live in the prefab unless this instance says
            # otherwise, so an override wins and the asset is the fallback.
            def setting(name, cast, default):
                m = re.search(r'propertyPath: ' + name + r'\n      value: ([-\d.eE+]+)', body)
                if m:
                    return cast(float(m.group(1)))
                pbody = re.search(r'guid: ' + PLAYER_GUID + r'[^\n]*\n(?:.*\n)*?',
                                  prefab['text'])
                return _field(prefab['text'], name, cast, default)

            offset = setting('visualYOffset', float, 0.0)
            found.append((setting('playerIndex', int, len(found)),
                          pos['x'], pos['y'] - offset,
                          setting('spawnFacing', int, 1), pos['z']))
        return found

    def baker_field(self, name, cast=float, default=None):
        """One value off the scene's SimWorldBaker, so a test can measure against what the
        scene actually asks for rather than against a number copied into the test."""
        body = next((b for fid, (cls, b) in self.docs.items()
                     if cls == 114 and f'guid: {BAKER_GUID}' in b), None)
        if body is None:
            raise SystemExit('this scene has no SimWorldBaker in it')
        return _field(body, name, cast, default)

    def trigger(self, go):
        for c in self.gos[go]['comps']:
            cls, body = self.docs.get(c, (0, ''))
            if cls in (65, 136) and _field(body, 'm_IsTrigger', int, 0):
                return True
        return False

    def script(self, go, guid):
        for c in self.gos[go]['comps']:
            cls, body = self.docs.get(c, (0, ''))
            if cls == 114 and f'guid: {guid}' in body and _field(body, 'm_Enabled', int, 1):
                return body
        return None

    def ancestor_has(self, go, guid):
        cur = self.tr_of_go.get(go)
        while cur in self.transforms:
            owner = self.transforms[cur]['go']
            if owner in self.gos and self.script(owner, guid) is not None:
                return True
            cur = self.transforms[cur]['parent']
        return False


# ---------------------------------------------------------------- the bake

def _aabb(lo, hi):
    return (X(lo[0]), X(lo[1]), X(hi[0]), X(hi[1]))


def _top_at(corners, x):
    """The highest the silhouette reaches at this x. Convex, so a scan over edges is exact."""
    top = None
    for i in range(len(corners)):
        for j in range(i + 1, len(corners)):
            px, py = corners[i][0], corners[i][1]
            qx, qy = corners[j][0], corners[j][1]
            if px == qx or x < min(px, qx) or x > max(px, qx):
                continue
            y = py + (qy - py) * (x - px) / (qx - px)
            if top is None or y > top:
                top = y
    return top


def ladder_lean(corners, axis=0):
    """Where a ladder's centre line is at its foot and at its head, on one axis. A leaning
    ladder's box is wider than the ladder, and climbing the middle of the box is climbing the
    air beside it. axis 0 is X, axis 2 is depth: one propped against a walkway leans in both."""
    by_y = sorted(corners, key=lambda c: c[1])
    bottom = sum(c[axis] for c in by_y[:4]) / 4
    top = sum(c[axis] for c in by_y[4:]) / 4
    return (X(bottom), X(top))


def slope_steps(corners, step, min_rise):
    """A tilted box cut into a staircase that follows its top edge, or None if it is a box."""
    if step <= 0.01:
        return None
    xs = [c[0] for c in corners]
    lo_x, hi_x, lo_y = min(xs), max(xs), min(c[1] for c in corners)
    if hi_x - lo_x < step:
        return None
    if abs(_top_at(corners, lo_x) - _top_at(corners, hi_x)) < min_rise:
        return None

    count = max(1, min(64, int(math.ceil((hi_x - lo_x) / step))))
    run = (hi_x - lo_x) / count
    out = []
    for i in range(count):
        a = lo_x + run * i
        b = a + run
        # The surface at the MIDDLE of the step, not the higher of its two ends: taking the
        # high end puts every step above the board it stands in for, and a fighter walking
        # down the ramp walks down it through the air.
        top = _top_at(corners, (a + b) / 2)
        if top - lo_y <= 0.001:
            continue
        out.append(((a, lo_y, 0.0), (b, top, 0.0)))
    return out or None


# How much slack there is around a floor top. A ladder's foot or head modelled within
# this of a slab is standing on it rather than beside it. Mirrors SimWorldBaker.Step.
STEP = X(0.3)


def _highest(solids, solidz, left, right, lane, below):
    """The highest floor top at or below a line, among solids where the ladder stands."""
    top = None
    for s, floor in enumerate(solids):
        if floor[3] > below:
            continue
        if floor[2] <= left or floor[0] >= right:
            continue
        fz = solidz[s] if s < len(solidz) else (X(-1000.0), X(1000.0))
        if fz[1] <= lane[0] or fz[0] >= lane[1]:
            continue
        if top is None or floor[3] > top:
            top = floor[3]
    return top


def grow_ladders(ladders, ladderz, solids, solidz):
    """Brings every ladder's foot down to the top of the floor beneath it.

    The mirror of SimWorldBaker.GrowLaddersToTheFloor, number for number. The floor
    beneath is the HIGHEST solid under the ladder's foot that stands where the ladder
    stands -- overlapping it across, and on a slice the ladder is also on. Across is
    measured a tenth of a metre in from each side, because a ladder modelled flush with
    the end of a walkway touches the next platform along by a millimetre and that is not
    what it stands on.

    Returns how many were grown; zero for an arena whose ladders were authored properly.
    """
    if not ladders or not solids:
        return 0

    inset = X(0.1)
    grown = 0

    for i, lad in enumerate(ladders):
        lane = ladderz[i] if i < len(ladderz) else (X(-1000.0), X(1000.0))
        left, right = lad[0] + inset, lad[2] - inset
        if right <= left:
            left, right = lad[0], lad[2]

        # TWO floors, not one. The first version of this took "the highest floor under
        # the foot" and moved Nordic's upper ladder from y 2.31 to y 0.05, because its
        # foot sits two centimetres BELOW its own landing -- one ladder across two
        # storeys, and a hole in the floor between them. The landing is found from the
        # ladder's TOP, and the floor it is climbed from is the one below that.
        landing = _highest(solids, solidz, left, right, lane, lad[3] + STEP)
        if landing is None:
            continue
        top = _highest(solids, solidz, left, right, lane, landing - STEP)
        if top is None or top >= lad[1]:
            continue

        ladders[i] = (lad[0], top, lad[2], lad[3])
        grown += 1

    return grown


def cut_hatches(solids, depths, ladders, margin, min_overlap):
    """SimWorldBaker.CutHatches: a ladder opens a hole through anything it runs through.

    A solid the ladder only stands on keeps its floor: the ladder has to reach min_overlap into
    it first. Vlad's right-hand ladder is modelled one centimetre inside its own platform, and
    without that test the fighter who spawns there drops through a 0.78 m hole.

    The DEPTHS come through with their boxes. They are a parallel array by index and this
    inserts, removes and reorders, so padding the list afterwards -- which is what the baker
    used to do -- left every solid past the first hole wearing another solid's slice of the
    level: the walkway with the ground floor's depth, the ground floor with the back wall's.
    A fighter dropping through a hatch then met nothing on his own slice and fell out of the
    arena, which is measurable here and is why ladderCutsHatch is switched off in the scene.
    """
    m = X(margin)
    tol = X(min_overlap)
    sliver = X(0.05)
    cut = 0
    for lad in ladders:
        working, workingz = [], []
        for s, z in zip(solids, depths):
            lo, hi = lad[0] - m, lad[2] + m
            overlap_y = min(s[3], lad[3]) - max(s[1], lad[1])
            if not (s[0] < hi and s[2] > lo) or overlap_y <= tol:
                working.append(s)
                workingz.append(z)
                continue
            cut += 1
            if lo - s[0] > sliver:
                working.append((s[0], s[1], lo, s[3]))
                workingz.append(z)
            if s[2] - hi > sliver:
                working.append((hi, s[1], s[2], s[3]))
                workingz.append(z)
        solids, depths = working, workingz
    return solids, depths, cut


def _gate_of(sc, go):
    """Which ArenaGate owns this box, by its gameobject id, or None."""
    cur = sc.tr_of_go.get(go)
    while cur in sc.transforms:
        owner = sc.transforms[cur]['go']
        if owner in sc.gos and sc.script(owner, GATE_GUID) is not None:
            return owner
        cur = sc.transforms[cur]['parent']
    return None


def bake(scene=None, report=False):
    sc = scene or Scene()
    baker = next((b for fid, (cls, b) in sc.docs.items()
                  if cls == 114 and f'guid: {BAKER_GUID}' in b), None)
    if baker is None:
        raise SystemExit('this scene has no SimWorldBaker in it')
    plane_z = _field(baker, 'planeZ', float, 0.0)
    thickness = _field(baker, 'planeThickness', float, 1.5)
    restrict = _field(baker, 'restrictToPlane', int, 1)
    cuts_hatch = _field(baker, 'ladderCutsHatch', int, 0)
    filters_marked = _field(baker, 'planeFiltersMarked', int, 1)
    margin = _field(baker, 'hatchMargin', float, 0.1)
    min_overlap = _field(baker, 'hatchMinOverlap', float, 0.05)
    bake_unity = _field(baker, 'bakeUnityColliders', int, 1)
    drop_backdrop = _field(baker, 'dropBackdrop', int, 1)
    backdrop_behind = _field(baker, 'backdropBehind', float, 0.5)

    def is_backdrop(b):
        """Behind the fight rather than part of it, judged on the box's nearest face."""
        return bool(drop_backdrop) and b[0][2] >= plane_z + backdrop_behind

    solids, oneway, ladders, chests = [], [], [], []
    solidz, onewayz, ladderz, ladderlean = [], [], [], []
    ladderleanz = []
    culled = []
    gates = {}
    slopes = 0
    step_m = _field(baker, 'slopeStep', float, 0.2)
    min_rise = _field(baker, 'slopeMinRise', float, 0.12)

    def fill(depths, upto, z):
        while len(depths) < upto:
            depths.append(z)
    marked, ignored, off_plane, triggers, on_player, on_chest = 0, 0, 0, 0, 0, 0
    backdrop = 0
    handled = set()

    # 1. SimCollider wins, and is never depth-culled: it is an explicit decision.
    for go in sorted(sc.gos):
        body = sc.script(go, SIM_COLLIDER_GUID)
        if body is None:
            continue
        # A marker claims the object whether or not it is switched on: turning it off means no
        # collision, not "fall back to the BoxCollider the art came with".
        handled.add(go)
        if not sc.active(go):
            continue
        marked += 1
        kind = _field(body, 'kind', int, 0)
        if kind == IGNORE:
            ignored += 1
            continue
        b = sc.bounds(go)
        if b is None:
            continue
        # The backdrop is dropped outright, and never to the rescue list: a location with no
        # floor left needs its band moved, and the backdrop is not the floor it is missing.
        if is_backdrop(b):
            backdrop += 1
            continue
        # A marker says WHAT a box is, not that it is on the gameplay plane.
        if filters_marked and restrict and not (b[1][2] >= plane_z - thickness
                                                and b[0][2] <= plane_z + thickness):
            off_plane += 1
            if kind == SOLID:
                culled.append(_aabb(*b))
            continue
        mz = (X(b[0][2]), X(b[1][2]))

        # A shutter is not part of the arena until the closing phase reaches it, so it is set
        # aside here and appended after the hatch cutting — which is what the baker does, and
        # the reason the gate numbers can be an array parallel to the solid list at all.
        gate = _gate_of(sc, go)
        if gate is not None and kind == SOLID:
            gates.setdefault(gate, []).append((_aabb(*b), mz))
            continue

        cut = slope_steps(sc.corners(go), step_m, min_rise) if kind == SOLID else None
        if cut:
            slopes += 1
            for lo2, hi2 in cut:
                solids.append(_aabb(lo2, hi2))
        else:
            (solids if kind == SOLID else oneway if kind == ONEWAY else ladders).append(_aabb(*b))
        fill(solidz, len(solids), mz)
        fill(onewayz, len(oneway), mz)
        fill(ladderz, len(ladders), mz)
        while len(ladderlean) < len(ladders):
            cn = sc.corners(go)
            ladderlean.append(ladder_lean(cn, 0))
            ladderleanz.append(ladder_lean(cn, 2))

    # 2. Chests, before the ordinary colliders, so a chest never becomes a wall.
    for go in sorted(sc.gos):
        body = sc.script(go, CHEST_GUID)
        if body is None:
            continue
        handled.add(go)
        if not sc.active(go):
            continue
        b = sc.bounds(go)
        if b is not None:
            chests.append((_aabb(*b), _field(body, 'kind', int, 0),
                           _field(body, 'contents', int, 0), sc.gos[go]['name']))
    chests += sc.prefab_chests()

    # 3. Then every other collider in the scene -- and ONLY with Bake Unity Colliders on.
    #
    # It is off in every arena, and the reason is worth the line. The arenas are authored
    # with SimColliders; the art that fills them came from asset packs and carries its own
    # colliders, which this pass turned into collision nobody placed -- 35 boxes in the
    # mine alone, crates across a walkway, lanterns in mid-air, a shield hung on a wall
    # that reached far enough forward to block the middle of Arena_Nordic. None of it was
    # visible to this harness either, because those colliders live inside prefab files;
    # collider_check resolves them and now fails an arena that bakes any.
    for go in (sorted(sc.gos) if bake_unity else ()):
        if go in handled or not sc.active(go):
            continue
        b = sc.bounds(go)
        if b is None:
            continue
        if sc.trigger(go):
            triggers += 1
            continue
        if sc.ancestor_has(go, PLAYER_GUID):
            on_player += 1
            continue
        if sc.ancestor_has(go, CHEST_GUID):
            on_chest += 1
            continue
        lo, hi = b
        if is_backdrop(b):
            backdrop += 1
            continue
        if restrict and not (hi[2] >= plane_z - thickness and lo[2] <= plane_z + thickness):
            off_plane += 1
            culled.append(_aabb(lo, hi))
            continue
        cz = (X(lo[2]), X(hi[2]))
        cut = slope_steps(sc.corners(go), step_m, min_rise)
        if cut:
            slopes += 1
            for lo2, hi2 in cut:
                solids.append(_aabb(lo2, hi2))
        else:
            solids.append(_aabb(lo, hi))
        fill(solidz, len(solids), cz)

    # A band that culls the whole arena is a band in the wrong place, not an empty arena.
    band_took_everything = not solids and culled
    if band_took_everything:
        solids.extend(culled)
        fill(solidz, len(solids), (X(-1000.0), X(1000.0)))

    # A LADDER HAS TO REACH THE FLOOR IT IS CLIMBED FROM. Mirrors
    # SimWorldBaker.GrowLaddersToTheFloor; see the argument there. Before the hatch cut,
    # exactly as in the baker, because a ladder that has just been lengthened is the one
    # that should cut the slab it now reaches.
    grown = grow_ladders(ladders, ladderz, solids, solidz)

    hatches = 0
    if cuts_hatch:
        solids, solidz, hatches = cut_hatches(solids, solidz, ladders, margin, min_overlap)

    # A safety net now rather than the mechanism. The two disagreeing means boxes are
    # wearing each other's depths, and a silent pad is how that stayed hidden.
    if len(solidz) != len(solids):
        raise SystemExit(f'bake: {len(solids)} solid(s) but {len(solidz)} depth(s) -- '
                         'every box past the shorter list is on the wrong slice')

    # Now the shutters, on the end, in the order they will shut — which is the sort, because
    # gate n is bit n of one word and the clock spreads them across the shutter window in
    # array order (docs/01). Name breaks a tie, as in the baker.
    gate_defs = []
    solid_gate = [-1] * len(solids)
    for owner in sorted(gates, key=lambda g: (_field(sc.script(g, GATE_GUID), 'when', int, 0),
                                              _field(sc.script(g, GATE_GUID), 'order', int, 0),
                                              sc.gos[g]['name'])):
        body = sc.script(owner, GATE_GUID)
        boxes = gates[owner]
        index = len(gate_defs)
        box = boxes[0][0]
        span = boxes[0][1]
        for b, z in boxes:
            solids.append(b)
            solidz.append(z)
            solid_gate.append(index)
            box = (min(box[0], b[0]), min(box[1], b[1]), max(box[2], b[2]), max(box[3], b[3]))
            span = (min(span[0], z[0]), max(span[1], z[1]))
        gate_defs.append(dict(name=sc.gos[owner]['name'], box=box, span=span,
                              order=_field(body, 'order', int, 0),
                              when=_field(body, 'when', int, 0),
                              toward=_field(body, 'toward', int, 1),
                              boxes=len(boxes)))

    if report:
        print(f"bake: plane z {plane_z} +-{thickness} -> {len(solids)} solid "
              f"({hatches} cut by ladders), {len(oneway)} one-way, {len(ladders)} ladder, "
              f"{len(gate_defs)} gate, {len(chests)} chest; {marked} marked "
              f"({ignored} ignored), "
              f"{off_plane} off the plane, {backdrop} backdrop, {triggers} trigger, "
              f"{on_player} on a fighter, {on_chest} on a chest, "
              f"{slopes} slope(s) cut into steps")

    return {"solid": solids, "oneway": oneway, "ladder": ladders, "chest": chests,
            "solidz": solidz, "onewayz": onewayz, "ladderz": ladderz,
            "ladderlean": ladderlean, "ladderleanz": ladderleanz,
            "gate": gate_defs, "solidgate": solid_gate}


def world(report=False):
    b = bake(report=report)

    # The gameplay plane the fight happens at, taken from the scene exactly as
    # PlayerController takes it from the fighter's own Z. The motor needs it to bring a body
    # back onto the plane after a fall, so it belongs to the level, not to the test.
    sp = spawns()
    if sp:
        C["HOME"] = X(sp[0][3])

    w = {k: b[k] for k in ("solid", "oneway", "ladder",
                           "solidz", "onewayz", "ladderz",
                           "ladderlean", "ladderleanz")}
    w["solidgate"] = b["solidgate"]
    w["gate"] = b["gate"]
    w["gatesshut"] = 0
    return w


INTRO_CAMERA_GUID = "4e8b15c0d7a2496fb3e09c742a5d1f68"



def opening_shots(scene=None):
    """Each round-intro camera's authored opening shot, as (position, rotation, viewport).

    The shot is composed by hand in the scene, which means it can be composed WRONG by hand
    in the scene — and the way that fails is the cage being off the edge of the frame, which
    is exactly what happened and took three rounds to find. So it is measured.
    """
    sc = scene or Scene()
    out = []
    for go in sorted(sc.gos):
        body = sc.script(go, INTRO_CAMERA_GUID)
        if body is None:
            continue
        shot = re.search(r'openingShot: \{fileID: (\d+)\}', body)
        if not shot or shot.group(1) == "0":
            continue
        tr = sc.transforms.get(int(shot.group(1)))
        if tr is None:
            continue
        cam_tr = sc.transforms[sc.tr_of_go[go]]
        rect = None
        for c in sc.gos[go]['comps']:
            cls, b = sc.docs.get(c, (0, ''))
            if cls == 20:
                r = re.search(r'm_NormalizedViewPortRect:\n(?:.*\n){0,2}?\s*serializedVersion: 2'
                              r'\n\s*x: ([-\d.]+)\n\s*y: ([-\d.]+)\n\s*width: ([-\d.]+)'
                              r'\n\s*height: ([-\d.]+)', b)
                fov = re.search(r'field of view: ([\d.]+)', b)
                if r:
                    rect = (float(r.group(3)), float(r.group(4)),
                            float(fov.group(1)) if fov else 30.0)
        out.append((sc.gos[go]['name'], tr['pos'], tr['rot'], rect))
    return out


CAGE_DOOR_GUID = "9c4a0db75e1f4e3380c2a6f91b4d7e05"


def cage_grilles(scene=None):
    """Each cage's lifting grille, as the box the camera has to have in shot."""
    sc = scene or Scene()
    out = []
    for go in sorted(sc.gos):
        body = sc.script(go, CAGE_DOOR_GUID)
        if body is None:
            continue
        tr = sc.transforms[sc.tr_of_go[go]]
        door = re.search(r'door: \{fileID: (\d+)\}', body)
        bars = sc.transforms.get(int(door.group(1))) if door else None
        widest = 0.0
        for t in sc.transforms.values():
            if bars is not None and t['parent'] == int(door.group(1)):
                widest = max(widest, abs(t['pos']['x']))
        out.append(dict(x=tr['pos']['x'], z=tr['pos']['z'], floor=tr['pos']['y'],
                        span=widest))
    return out


CAMERA_GUID = "b921a9be9303a1887f282de341a5ae31"


def cameras(scene=None):
    """Every SideViewCamera in the scene, as the numbers that decide what it frames."""
    sc = scene or Scene()
    out = []
    for fid, (cls, body) in sorted(sc.docs.items()):
        if cls != 114 or f'guid: {CAMERA_GUID}' not in body:
            continue
        lo = _vec(body, 'bordersMin', {'x': 0, 'y': 0})
        hi = _vec(body, 'bordersMax', {'x': 0, 'y': 0})
        out.append(dict(
            planeZ=_field(body, 'planeZ', float, 0.0),
            fov=_field(body, 'fieldOfView', float, 30.0),
            pitch=_field(body, 'pitchDegrees', float, 12.0),
            fraction=_field(body, 'bodyScreenFraction', float, 0.18),
            aspect=_field(body, 'deviceAspect', float, 19.5 / 9),
            min=(lo['x'], lo['y']), max=(hi['x'], hi['y'])))
    return out


def camera(scene=None):
    """Where the first camera ends up, worked out the way SideViewCamera.Place does."""
    sc = scene or Scene()
    cam = cameras(sc)[0]
    body_h = 0.91
    for fid, (cls, b) in sc.docs.items():
        if cls == 114 and f'guid: {PLAYER_GUID}' in b:
            m = re.search(r'^    bodyHeight: (\S+)$', b, re.M)
            if m:
                body_h = float(m.group(1))
            break
    height = body_h / max(0.02, cam['fraction'])
    pitch = math.radians(cam['pitch'])
    distance = height * 0.5 * math.cos(pitch) / math.tan(math.radians(cam['fov'] / 2))
    # deviceAspect 0 means "do not letterbox", which is an editor convenience. What the
    # fighter actually plays on is still a phone, so that is what the framing is measured
    # against.
    aspect = cam['aspect'] if cam['aspect'] > 0.01 else 19.5 / 9
    return dict(height=height, distance=distance, aspect=aspect,
                planeZ=cam['planeZ'],
                z=cam['planeZ'] - distance * math.cos(pitch),
                rise=distance * math.sin(pitch))


def spawns(scene=None):
    """Where the two fighters' feet start, straight out of the scene.

    A fighter may be an object in the scene or an instance of a player prefab — Vlad made both
    of them prefabs so the two stay in step — so this reads either. For an instance the
    position is in the PrefabInstance's modification list and everything else is in the prefab
    asset, overridden per instance where it differs; reading only the scene finds nothing at
    all, which is how the whole arena test came to have no fighters in it.
    """
    sc = scene or Scene()
    out = []

    for go in sorted(sc.gos):
        body = sc.script(go, PLAYER_GUID)
        if body is None:
            continue
        tr = sc.transforms[sc.tr_of_go[go]]
        offset = _field(body, 'visualYOffset', float, 0.0)
        out.append((_field(body, 'playerIndex', int, 0),
                    tr['pos']['x'], tr['pos']['y'] - offset,
                    _field(body, 'spawnFacing', int, 1),
                    tr['pos']['z']))

    out += sc.prefab_players()
    return [s[1:] for s in sorted(out)]


if __name__ == '__main__':
    W = bake(report=True)
    print("\ngates:")
    for i, g in enumerate(W["gate"]):
        print(f"  {i} {g['name']:18s} order {g['order']} when {g['when']} "
              f"toward {g['toward']}  X {g['box'][0]/65536:6.2f}..{g['box'][2]/65536:6.2f}  "
              f"Y {g['box'][1]/65536:5.2f}..{g['box'][3]/65536:5.2f}  "
              f"Z {g['span'][0]/65536:5.2f}..{g['span'][1]/65536:5.2f}")

    for name, boxes in (("solid", W["solid"]), ("ladder", W["ladder"])):
        print(f"\n{name}:")
        for b in sorted(boxes, key=lambda b: (b[1], b[0])):
            print(f"  X {b[0]/65536:7.2f}..{b[2]/65536:7.2f}  Y {b[1]/65536:6.2f}..{b[3]/65536:6.2f}")
    print("\nchests:")
    for box, kind, contents, name in W["chest"]:
        print(f"  {name:24s} kind={kind} contents={contents:2d}  "
              f"X {box[0]/65536:6.2f}..{box[2]/65536:6.2f}  Y {box[1]/65536:5.2f}..{box[3]/65536:5.2f}")
    print("\nspawns:", [f"p{i + 1} ({x:.2f}, {y:.2f}, z {z:.2f}) facing {f:+d}"
                        for i, (x, y, f, z) in enumerate(spawns())])


def arena_scenes():
    """The scenes a match can actually be played in, found rather than listed.

    Every check here used to default to the files whose NAME begins with "Arena", which
    is a convention and not a fact: the mine is called "Demo loc2" and was invisible to
    all of them. What makes a scene an arena is being in the map pool -- that is the
    list the game itself deals from -- so that is the list. The name prefix stays as
    well, for an arena built but not yet dealt.
    """
    import os as _os
    import re as _re

    here = _os.path.dirname(_os.path.abspath(__file__))
    scenes = _os.path.join(here, '..', '..', 'Assets', 'Scenes')
    found = []

    pool = _os.path.join(here, '..', '..', 'Assets', '_Game',
                         'Maps', 'MapPool.asset')
    if _os.path.exists(pool):
        text = open(pool, encoding='utf-8', errors='ignore').read()
        for name in _re.findall(r'^\s*- scene: (.+?)\s*$', text, _re.M):
            if _os.path.exists(_os.path.join(scenes, name + '.unity')):
                found.append(name + '.unity')

    for f in sorted(_os.listdir(scenes)):
        if f.endswith('.unity') and f.startswith('Arena') and f not in found:
            found.append(f)
    return found


# ------------------------------------------------- reading inside a prefab

_ASSETS = {}


def _asset_of(guid):
    """The file a guid names. Built once, for the whole Assets tree."""
    import os as _os
    if not _ASSETS:
        root = _os.path.join(_os.path.dirname(_os.path.abspath(__file__)),
                             '..', '..', 'Assets')
        for base, dirs, files in _os.walk(root):
            dirs[:] = [d for d in dirs if not d.startswith('.')]
            for f in files:
                if not f.endswith('.meta'):
                    continue
                try:
                    head = open(_os.path.join(base, f), encoding='utf-8',
                                errors='ignore').read(400)
                except OSError:
                    continue
                m = re.search(r'guid: ([0-9a-f]{32})', head)
                if m:
                    _ASSETS[m.group(1)] = _os.path.join(base, f[:-5])
    return _ASSETS.get(guid)


def _instance_basis(scene, fid):
    """Where a prefab instance stands in the world, out of its own modifications."""
    body = scene.docs[fid][1]
    mods = dict(re.findall(r'propertyPath: (\S+)\n\s+value: ([^\n]*)', body))

    def mod(name, default):
        try:
            return float(mods[name].strip())
        except (KeyError, ValueError):
            return default

    pos = [mod('m_LocalPosition.' + a, 0.0) for a in 'xyz']
    rot = (mod('m_LocalRotation.x', 0.0), mod('m_LocalRotation.y', 0.0),
           mod('m_LocalRotation.z', 0.0), mod('m_LocalRotation.w', 1.0))
    scl = [mod('m_LocalScale.' + a, 1.0) for a in 'xyz']

    basis = _qmat(rot)
    basis = [[basis[i][0] * scl[0], basis[i][1] * scl[1], basis[i][2] * scl[2]]
             for i in range(3)]

    parent = int((re.search(r'm_TransformParent: \{fileID: (-?\d+)\}', body)
                  or _ZERO).group(1))
    if not parent:
        return pos, basis
    if parent not in scene.transforms:
        # Hung off a bone inside ANOTHER prefab -- a weapon in a fighter's hand. Its
        # placement is in a third file and this is not the function to guess it in.
        # Saying so beats answering with the instance's own local position, which is
        # what this used to do: it put a spear 158 m tall at the bottom of the mine and
        # a check duly reported the mine as full of spear.
        return None
    porigin, pbasis = scene.basis(parent)
    return ([porigin[i] + _apply(pbasis, pos)[i] for i in range(3)],
            _mul(pbasis, basis))


def _prefab_chain(inner, owner):
    """(position, basis) of an object inside a prefab, relative to that prefab's root.

    None when the chain does not reach a root -- a nested prefab, whose own transform
    lives in a third file and is not this function's to guess at.
    """
    trs = {fid: body for fid, (cls, body) in inner.items() if cls == 4}
    by_go = {_ref(b, 'm_GameObject'): fid for fid, b in trs.items()}
    cur = by_go.get(owner)
    if cur is None:
        return None
    chain = []
    for _ in range(64):
        chain.append(trs[cur])
        nxt = _ref(trs[cur], 'm_Father')
        if not nxt:
            break
        if nxt not in trs:
            return None
        cur = nxt
    else:
        return None

    origin, basis = [0.0, 0.0, 0.0], [[1, 0, 0], [0, 1, 0], [0, 0, 1]]
    for body in reversed(chain):
        p = _vec(body, 'm_LocalPosition', {'x': 0, 'y': 0, 'z': 0})
        s = _vec(body, 'm_LocalScale', {'x': 1, 'y': 1, 'z': 1})
        r = _vec(body, 'm_LocalRotation', {'x': 0, 'y': 0, 'z': 0, 'w': 1})
        lp = _apply(basis, [p['x'], p['y'], p['z']])
        origin = [origin[i] + lp[i] for i in range(3)]
        basis = _mul(basis, _qmat((r['x'], r['y'], r['z'], r.get('w', 1))))
        basis = [[basis[i][0] * s['x'], basis[i][1] * s['y'], basis[i][2] * s['z']]
                 for i in range(3)]
    return origin, basis


def _prefab_box_doc(inner, owner):
    """The BoxCollider document on an object inside a prefab, if it has one."""
    for _fid, (cls, body) in inner.items():
        if cls == 65 and _ref(body, 'm_GameObject') == owner:
            return (65, body)
    return None



def _prefab_bounds(guid):
    """The union of every mesh inside a prefab, in the prefab's own space. Cached."""
    if guid in _PREFAB_BOUNDS:
        return _PREFAB_BOUNDS[guid]
    _PREFAB_BOUNDS[guid] = None

    path = _asset_of(guid)
    if path is None or not path.endswith('.prefab'):
        return None
    try:
        inner = _docs(open(path, encoding='utf-8', errors='ignore').read())
    except OSError:
        return None
    try:
        from collider_check import mesh_bounds
    except Exception:
        return None

    names = {}
    for fid, (cls, body) in inner.items():
        if cls == 1:
            names[fid] = _field(body, 'm_Name', str, '')

    lo = [None, None, None]
    hi = [None, None, None]
    for fid, (cls, body) in inner.items():
        if cls != 33:                                   # MeshFilter
            continue
        owner = _ref(body, 'm_GameObject')
        chain = _prefab_chain(inner, owner)
        if chain is None:
            continue
        m = re.search(r'm_Mesh: \{fileID: (-?\d+), guid: ([0-9a-f]{32})', body)
        if not m:
            continue
        box = PRIMITIVE_BOX.get(m.group(1))
        if box is not None:
            centre, half = box
            mlo = [centre[k] - half[k] for k in range(3)]
            mhi = [centre[k] + half[k] for k in range(3)]
        else:
            got = mesh_bounds(m.group(2), names.get(owner))
            if got is None:
                continue
            mlo, mhi = got

        origin, basis = chain
        centre = [(mlo[k] + mhi[k]) / 2 for k in range(3)]
        half = [(mhi[k] - mlo[k]) / 2 for k in range(3)]
        wc = [origin[i] + _apply(basis, centre)[i] for i in range(3)]
        ext = [sum(abs(basis[i][k]) * half[k] for k in range(3)) for i in range(3)]
        for k in range(3):
            a, b = wc[k] - ext[k], wc[k] + ext[k]
            lo[k] = a if lo[k] is None else min(lo[k], a)
            hi[k] = b if hi[k] is None else max(hi[k], b)

    if lo[0] is None:
        return None
    _PREFAB_BOUNDS[guid] = (lo, hi)
    return _PREFAB_BOUNDS[guid]

