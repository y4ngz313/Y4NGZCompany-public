"""Copy one vanilla DunGen interior (flow, archetypes, tile sets, tiles, door and synced-prop prefabs, meshes)
from the local ripped game project into the CCTV spawn fixture's Unity project. Game assets never enter the
repository: the output directory is the external fixture project.

python PrepareInterior.py <rippedAssets> <outputAssetsDir> --flow Level1Flow --scene Level1Experimentation
       --cache <dir> --remap Unity.ProBuilder=<guid> --remap Unity.AI.Navigation=<guid>

What survives, by value:
  * GameObject/Transform hierarchy, layers, tags, active flags; MeshFilter/MeshRenderer (materials dropped),
    Box/Sphere/Capsule/Mesh colliders (physic materials dropped), kinematic Rigidbody, Light,
    NavMeshObstacle, OffMeshLink.
  * DunGen components (Tile, Doorway, LocalPropSet, RandomPrefab, GlobalProp, ...) and the DunGen
    ScriptableObjects the flow references, under their original script GUID (the runner stages DunGen.dll
    with the ripped GUID).
  * ProBuilderMesh (the facility rooms rebuild their meshes from it at runtime) and the Unity.AI.Navigation
    markups, re-pointed at the fixture's plugin DLL GUIDs (--remap).
  * SpawnSyncedObject points: the component is dropped and its GameObject is renamed with
    ' [SpawnSynced=<prefab>]' so the fixture can replay RoundManager.SpawnSyncedProps.
  * EntranceTeleport, KillLocalPlayer and LungProp: dropped here and restored by the fixture from
    ' [Vanilla=<type>;...]' name markers (root objects are listed in vanilla-roots.json instead, so a tile
    root's name never changes).
Every other game (Assembly-CSharp, HDRP, Netcode) behaviour is dropped.
"""
import argparse, json, os, re, shutil, struct
from pathlib import Path

DUNGEN_DLL = 'DunGen.dll'
KEEP_KINDS = {1, 4, 23, 33, 54, 64, 65, 108, 135, 136, 191, 208, 224}
COLLIDERS = {64, 65, 135, 136}
REMAP_ALLOW = {
    'Unity.ProBuilder': {'UnityEngine.ProBuilder.ProBuilderMesh'},
    'Unity.AI.Navigation': {'Unity.AI.Navigation.NavMeshModifier', 'Unity.AI.Navigation.NavMeshModifierVolume',
                            'Unity.AI.Navigation.NavMeshLink'},
}
RESTORE = {'EntranceTeleport', 'KillLocalPlayer', 'LungProp'}
RUNTIME_DUNGEON_FILE_ID = '-373722530'


def md4(data):
    def f(x, y, z): return (x & y) | (~x & z)
    def g(x, y, z): return (x & y) | (x & z) | (y & z)
    def h(x, y, z): return x ^ y ^ z
    def rot(v, s): v &= 0xFFFFFFFF; return ((v << s) | (v >> (32 - s))) & 0xFFFFFFFF
    msg = bytearray(data); length = 8 * len(data)
    msg.append(0x80)
    while len(msg) % 64 != 56: msg.append(0)
    msg += struct.pack('<Q', length)
    a, b, c, d = 0x67452301, 0xEFCDAB89, 0x98BADCFE, 0x10325476
    for off in range(0, len(msg), 64):
        x = list(struct.unpack('<16I', msg[off:off + 64])); aa, bb, cc, dd = a, b, c, d
        for i in (0, 4, 8, 12):
            a = rot(a + f(b, c, d) + x[i], 3); d = rot(d + f(a, b, c) + x[i + 1], 7)
            c = rot(c + f(d, a, b) + x[i + 2], 11); b = rot(b + f(c, d, a) + x[i + 3], 19)
        for i in (0, 1, 2, 3):
            a = rot(a + g(b, c, d) + x[i] + 0x5A827999, 3); d = rot(d + g(a, b, c) + x[i + 4] + 0x5A827999, 5)
            c = rot(c + g(d, a, b) + x[i + 8] + 0x5A827999, 9); b = rot(b + g(c, d, a) + x[i + 12] + 0x5A827999, 13)
        for i in (0, 2, 1, 3):
            a = rot(a + h(b, c, d) + x[i] + 0x6ED9EBA1, 3); d = rot(d + h(a, b, c) + x[i + 8] + 0x6ED9EBA1, 9)
            c = rot(c + h(d, a, b) + x[i + 4] + 0x6ED9EBA1, 11); b = rot(b + h(c, d, a) + x[i + 12] + 0x6ED9EBA1, 15)
        a, b, c, d = (a + aa) & 0xFFFFFFFF, (b + bb) & 0xFFFFFFFF, (c + cc) & 0xFFFFFFFF, (d + dd) & 0xFFFFFFFF
    return struct.pack('<4I', a, b, c, d)


def script_file_id(namespace, name):
    """Unity's fileID for a MonoBehaviour class inside a plugin DLL."""
    return struct.unpack('<i', md4(('s\0\0\0' + namespace + name).encode('utf-8'))[:4])[0]


assert script_file_id('DunGen', 'Tile') == -976992383, 'Unity script fileID hash self-check failed'

parser = argparse.ArgumentParser()
parser.add_argument('source'); parser.add_argument('output')
parser.add_argument('--flow', default='Level1Flow'); parser.add_argument('--scene', default='Level1Experimentation')
parser.add_argument('--cache', required=True)
parser.add_argument('--remap', action='append', default=[])
args = parser.parse_args()
source, output, cache = Path(args.source), Path(args.output), Path(args.cache)
remap_guid = dict(entry.split('=', 1) for entry in args.remap)
missing_remap = set(REMAP_ALLOW) - set(remap_guid)
if missing_remap: raise SystemExit('missing --remap for ' + ', '.join(sorted(missing_remap)))

# ---- GUID index over the ripped project (cached; the walk reads ~10k metas) ----
cache.mkdir(parents=True, exist_ok=True)
index_path = cache / 'guid-index.json'
index = None
if index_path.exists():
    stored = json.loads(index_path.read_text(encoding='utf-8'))
    if stored.get('source') == str(source): index = stored['index']
if index is None:
    index = {}
    for dirpath, _, files in os.walk(source):
        for name in files:
            if not name.endswith('.meta'): continue
            meta = os.path.join(dirpath, name)
            with open(meta, 'r', encoding='utf-8', errors='ignore') as handle: head = handle.read(256)
            found = re.search(r'^guid: ([0-9a-f]{32})', head, re.M)
            if found: index[found[1]] = os.path.relpath(meta[:-5], source).replace('\\', '/')
    index_path.write_text(json.dumps({'source': str(source), 'index': index}), encoding='utf-8')


def guid_of(relative):
    text = (source / (relative + '.meta')).read_text(encoding='utf-8', errors='ignore')
    return re.search(r'^guid: ([0-9a-f]{32})', text, re.M)[1]


dungen_guid = guid_of('Plugins/' + DUNGEN_DLL)
kept_script_guids = {dungen_guid}
unitynav_rel = 'Plugins/DunGen.Integration.UnityNav.dll'
if (source / unitynav_rel).exists(): kept_script_guids.add(guid_of(unitynav_rel))
script_info = {}


def describe_script(guid):
    """(assembly, full class name) for a ripped .cs script GUID, else None."""
    if guid in script_info: return script_info[guid]
    info = None
    relative = index.get(guid)
    if relative and relative.endswith('.cs') and relative.startswith('Scripts/'):
        assembly = relative.split('/')[1]
        text = (source / relative).read_text(encoding='utf-8', errors='ignore')
        namespace = re.search(r'^\s*namespace\s+([\w.]+)', text, re.M)
        name = Path(relative).stem
        info = (assembly, (namespace[1] + '.' if namespace else '') + name, namespace[1] if namespace else '', name)
    script_info[guid] = info
    return info


def chunks_of(text):
    parts = re.split(r'^--- !u!', text, flags=re.M)
    return parts[0], [p for p in parts[1:]]


def header_of(chunk):
    header, body = chunk.split('\n', 1)
    kind = int(header.split()[0]); identity = int(re.search(r'&(-?\d+)', header)[1])
    return header, kind, identity, body


def field(body, name):
    found = re.search(rf'^  {name}: (.*)$', body, re.M)
    return found[1].strip() if found else None


def ref_id(value):
    found = re.match(r'\{fileID: (-?\d+)', value or '')
    return int(found[1]) if found else 0


output.mkdir(parents=True, exist_ok=True)
copied = {}                    # ripped relative path -> output relative path
queue = []
inventory = {'flow': args.flow, 'scene': args.scene, 'prefabs': {}, 'assets': 0, 'meshes': 0, 'spawnSynced': {},
             'restored': {}, 'dropped': {}, 'remapped': {}}
vanilla_roots = {}


def enqueue(relative):
    if relative and relative not in copied and relative not in queue: queue.append(relative)


def copy_meta(relative, target):
    shutil.copy2(source / (relative + '.meta'), str(target) + '.meta')


def target_for(relative):
    return output / relative


def rewrite_prefab(relative):
    text = (source / relative).read_text(encoding='utf-8')
    prefix, chunks = chunks_of(text)
    records = [header_of(c) for c in chunks]
    by_id = {r[2]: r for r in records}
    go_name, go_transform, transform_go, father, children = {}, {}, {}, {}, {}
    for header, kind, identity, body in records:
        if kind == 1: go_name[identity] = field(body, 'm_Name')
        if kind in (4, 224):
            owner = ref_id(field(body, 'm_GameObject')); transform_go[identity] = owner; go_transform[owner] = identity
            father[identity] = ref_id(field(body, 'm_Father'))
            block = body.split('  m_Children:')[-1].split('  m_Father:')[0]
            children[identity] = [int(c) for c in re.findall(r'^  - \{fileID: (-?\d+)\}', block, re.M)]
    root_transform = next(t for t, f in father.items() if f == 0)
    root_go = transform_go[root_transform]

    def name_path(from_go, to_go):
        steps = []; transform = go_transform[to_go]; stop = go_transform[from_go]
        while transform != stop:
            if transform == 0 or transform not in father: return None
            steps.append(go_name[transform_go[transform]]); transform = father[transform]
        return '/'.join(reversed(steps)) or '.'

    keep_ids, markers, stem = set(), {}, Path(relative).stem
    references = set()
    for header, kind, identity, body in records:
        if kind == 114:
            script = field(body, 'm_Script') or ''
            guid = (re.search(r'guid: ([0-9a-f]{32})', script) or [None, None])[1]
            owner = ref_id(field(body, 'm_GameObject'))
            if guid in kept_script_guids:
                keep_ids.add(identity); references.update(re.findall(r'guid: ([0-9a-f]{32})', body)); continue
            info = describe_script(guid) if guid else None
            if info and info[0] in REMAP_ALLOW and info[1] in REMAP_ALLOW[info[0]]:
                keep_ids.add(identity); inventory['remapped'][info[1]] = inventory['remapped'].get(info[1], 0) + 1
                references.update(re.findall(r'guid: ([0-9a-f]{32})', body.replace(script, ''))); continue
            class_name = info[3] if info else 'unknown'
            if class_name == 'SpawnSyncedObject':
                target = re.search(r'guid: ([0-9a-f]{32})', field(body, 'spawnPrefab') or '')
                prefab = index.get(target[1]) if target else None
                if prefab and prefab.endswith('.prefab'):
                    enqueue(prefab)
                    markers.setdefault(owner, []).append('SpawnSynced=' + prefab)
                    inventory['spawnSynced'][Path(prefab).stem] = inventory['spawnSynced'].get(Path(prefab).stem, 0) + 1
                continue
            if class_name in RESTORE:
                values = ['Vanilla=' + class_name]
                if class_name == 'EntranceTeleport':
                    point = ref_id(field(body, 'entrancePoint'))
                    point_path = '.'
                    if point and point in transform_go:
                        point_path = name_path(owner, transform_go[point])
                        if point_path is None: point_path = '/' + (name_path(root_go, transform_go[point]) or '.')
                    values += ['entranceId=' + (field(body, 'entranceId') or '0'),
                               'isEntranceToBuilding=' + (field(body, 'isEntranceToBuilding') or '0'),
                               'entrancePoint=' + point_path]
                markers.setdefault(owner, []).append(';'.join(values))
                inventory['restored'][class_name] = inventory['restored'].get(class_name, 0) + 1
                continue
            inventory['dropped'][class_name] = inventory['dropped'].get(class_name, 0) + 1
            continue
        if kind in KEEP_KINDS:
            keep_ids.add(identity)
            if kind in (23, 33, 64) or kind in COLLIDERS:
                references.update(re.findall(r'guid: ([0-9a-f]{32})', body))
    pieces = []
    for header, kind, identity, body in records:
        if identity not in keep_ids: continue
        if kind == 1:
            body = re.sub(r'^  - component: \{fileID: (-?\d+)\}\n', lambda m: m[0] if int(m[1]) in keep_ids else '', body, flags=re.M)
            if identity in markers:
                if identity == root_go:
                    vanilla_roots.setdefault(stem, []).extend(markers[identity])
                else:
                    suffix = ''.join(' [' + marker + ']' for marker in markers[identity])
                    body = re.sub(r'^  m_Name: (.*)$', lambda m: '  m_Name: ' + m[1] + suffix, body, count=1, flags=re.M)
        if kind == 23:
            # Materials are not copied, but the slot count stays: ProBuilderMesh builds one submesh per slot.
            body = re.sub(r'^  m_Materials:\n((?:  - .*\n)*)',
                          lambda m: '  m_Materials:\n' + '  - {fileID: 0}\n' * len(m[1].splitlines()) if m[1] else '  m_Materials: []\n',
                          body, flags=re.M)
        if kind in COLLIDERS:
            body = re.sub(r'^  m_Material: \{[^}]*\}$', '  m_Material: {fileID: 0}', body, flags=re.M)
        if kind == 108:
            body = re.sub(r'^  m_(Cookie|Flare): \{[^}]*\}$', r'  m_\1: {fileID: 0}', body, flags=re.M)
        if kind == 114:
            script = field(body, 'm_Script') or ''
            guid = (re.search(r'guid: ([0-9a-f]{32})', script) or [None, None])[1]
            info = describe_script(guid) if guid not in kept_script_guids else None
            if info:
                new = '{fileID: %d, guid: %s, type: 3}' % (script_file_id(info[2], info[3]), remap_guid[info[0]])
                body = body.replace('  m_Script: ' + script, '  m_Script: ' + new, 1)
        pieces.append('--- !u!' + header + '\n' + body)
    for guid in references:
        target = index.get(guid)
        if target and (target.endswith('.prefab') or target.endswith('.asset')): enqueue(target)
    target = target_for(relative); target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(prefix + ''.join(pieces), encoding='utf-8'); copy_meta(relative, target)
    inventory['prefabs'][stem] = {'components': len(pieces), 'markers': sum(len(v) for v in markers.values())}


def copy_asset(relative):
    text_head = (source / relative).read_bytes()[:4096].decode('utf-8', errors='ignore')
    if relative.startswith('Mesh/') or '\nMesh:' in text_head:
        target = target_for(relative); target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source / relative, target); copy_meta(relative, target); inventory['meshes'] += 1
        return
    text = (source / relative).read_text(encoding='utf-8', errors='ignore')
    script = re.search(r'm_Script: \{fileID: -?\d+, guid: ([0-9a-f]{32})', text)
    if not script or script[1] != dungen_guid:
        return  # a game (Assembly-CSharp) ScriptableObject: nothing the dungeon generator reads
    target = target_for(relative); target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(source / relative, target); copy_meta(relative, target); inventory['assets'] += 1
    for guid in set(re.findall(r'guid: ([0-9a-f]{32})', text)):
        referenced = index.get(guid)
        if referenced and (referenced.endswith('.prefab') or referenced.endswith('.asset')): enqueue(referenced)


# ---- the generator settings of the vanilla level scene, by value ----
scene_text = (source / 'Scenes' / (args.scene + '.unity')).read_text(encoding='utf-8', errors='ignore')
_, scene_chunks = chunks_of(scene_text)
scene_records = [header_of(c) for c in scene_chunks]
runtime = next(r for r in scene_records if r[1] == 114 and ('fileID: ' + RUNTIME_DUNGEON_FILE_ID + ',') in (field(r[3], 'm_Script') or '')
               and dungen_guid in (field(r[3], 'm_Script') or ''))
runtime_owner = ref_id(field(runtime[3], 'm_GameObject'))
adapters = [r for r in scene_records if r[1] == 114 and r is not runtime and ref_id(field(r[3], 'm_GameObject')) == runtime_owner
            and any(g in (field(r[3], 'm_Script') or '') for g in kept_script_guids)]
flow_guid = re.search(r'^    DungeonFlow: \{fileID: 11400000, guid: ([0-9a-f]{32})', runtime[3], re.M)[1]
scene_flow = Path(index[flow_guid]).stem
root_go = ref_id(re.search(r'^  Root: (.*)$', runtime[3], re.M)[1])
root_position = [0.0, 0.0, 0.0]
by_go = {ref_id(field(r[3], 'm_GameObject')): r for r in scene_records if r[1] == 4}
by_transform = {r[2]: r for r in scene_records if r[1] == 4}
transform = by_go.get(root_go)
while transform is not None:
    position = re.search(r'^  m_LocalPosition: \{x: ([^,]+), y: ([^,]+), z: ([^}]+)\}', transform[3], re.M)
    root_position = [root_position[i] + float(position[i + 1]) for i in range(3)]
    transform = by_transform.get(ref_id(field(transform[3], 'm_Father')))


def generator_component(record, identity):
    body = re.sub(r'^  m_GameObject: \{fileID: -?\d+\}', '  m_GameObject: {fileID: 1000}', record[3], count=1, flags=re.M)
    body = re.sub(r'\{fileID: (-?\d+)\}', lambda m: '{fileID: 0}' if m[0] != '{fileID: 1000}' else m[0], body)
    return f'--- !u!114 &{identity}\n{body}'


components = [generator_component(runtime, 1002)] + [generator_component(a, 1003 + i) for i, a in enumerate(adapters)]
component_lines = ''.join(f'  - component: {{fileID: {1001 + i}}}\n' for i in range(len(components) + 1))
generator_prefab = ('%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n'
    '--- !u!1 &1000\nGameObject:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n'
    '  m_PrefabAsset: {fileID: 0}\n  serializedVersion: 6\n  m_Component:\n' + component_lines +
    '  m_Layer: 0\n  m_Name: FixtureRuntimeDungeon\n  m_TagString: Untagged\n  m_Icon: {fileID: 0}\n  m_NavMeshLayer: 0\n'
    '  m_StaticEditorFlags: 0\n  m_IsActive: 1\n'
    '--- !u!4 &1001\nTransform:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n'
    '  m_PrefabAsset: {fileID: 0}\n  m_GameObject: {fileID: 1000}\n  serializedVersion: 2\n  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}\n'
    '  m_LocalPosition: {x: 0, y: 0, z: 0}\n  m_LocalScale: {x: 1, y: 1, z: 1}\n  m_ConstrainProportionsScale: 0\n  m_Children: []\n'
    '  m_Father: {fileID: 0}\n  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}\n' + ''.join(components))
(output / 'FixtureRuntimeDungeon.prefab').write_text(generator_prefab, encoding='utf-8')
(output / 'FixtureRuntimeDungeon.prefab.meta').write_text(
    'fileFormatVersion: 2\nguid: 5f1c6a1e0b3d4c2a9e7f00c0c7c75a11\nPrefabImporter:\n  externalObjects: {}\n  userData: \n'
    '  assetBundleName: \n  assetBundleVariant: \n', encoding='utf-8')

# ---- closure from the requested flow (the scene's own flow is only reported) ----
flow_relative = 'MonoBehaviour/' + args.flow + '.asset'
if not (source / flow_relative).exists(): raise SystemExit('flow asset not found: ' + flow_relative)
enqueue(flow_relative)
settings_relative = next((index[g] for g in index if index[g].endswith('Resources/DunGen Settings.asset')), None)
if settings_relative: enqueue(settings_relative)
while queue:
    relative = queue.pop(0)
    if relative in copied: continue
    copied[relative] = True
    if relative.endswith('.prefab'): rewrite_prefab(relative)
    elif relative.endswith('.asset'): copy_asset(relative)
if settings_relative and not (output / settings_relative).exists():
    raise SystemExit('DunGen Settings asset was not copied')

generator = {'flow': args.flow, 'sceneFlow': scene_flow, 'scene': args.scene, 'rootPosition': root_position,
             'adapters': len(adapters), 'dungenGuid': dungen_guid}
(output / 'generator.json').write_text(json.dumps(generator, indent=2), encoding='utf-8')
(output / 'vanilla-roots.json').write_text(json.dumps(
    {'entries': [{'prefab': prefab, 'markers': found} for prefab, found in sorted(vanilla_roots.items())]}, indent=2), encoding='utf-8')
inventory['generator'] = generator
(output / 'inventory.json').write_text(json.dumps(inventory, indent=2, sort_keys=True), encoding='utf-8')
print(f"Prepared {args.flow}: {len(inventory['prefabs'])} prefabs, {inventory['meshes']} meshes, {inventory['assets']} DunGen assets, "
      f"{sum(inventory['spawnSynced'].values())} synced-prop points, restored={inventory['restored']}, remapped={inventory['remapped']}, "
      f"root={root_position}, sceneFlow={scene_flow}, adapters={len(adapters)}")
