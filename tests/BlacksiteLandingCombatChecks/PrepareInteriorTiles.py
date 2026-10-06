"""Copy collision/navigation-only interior tile fixtures from a local extracted game project; never ship game assets.

python PrepareInteriorTiles.py <rippedAssetsRoot> <projectDir>/Assets/InteriorTiles HallwayCorner LargeForkTileB <MansionTile> <MineshaftTile>
"""
import sys, re, shutil, json, struct
from pathlib import Path
source, output = map(Path, sys.argv[1:3])
names = sys.argv[3:] or ['HallwayCorner', 'LargeForkTileB', 'KitchenTile', 'MineshaftStartTile']
output.mkdir(parents=True, exist_ok=True)
# GameObject, Transform, MeshRenderer, MeshFilter, MeshCollider, BoxCollider, SphereCollider, CapsuleCollider, OffMeshLink,
# NavMeshObstacle (the live dungeon keeps them: the bake ignores them, then they carve at runtime), and Rigidbody and
# Animator, which BlacksiteClutterObstacle.IsStaticLevelGeometry reads (every Rigidbody on these tiles is kinematic;
# an Animator keeps no controller here, so nothing moves).
keep = {1, 4, 23, 33, 54, 64, 65, 95, 135, 136, 191, 208}
colliders = {64: 'mesh', 65: 'box', 135: 'sphere', 136: 'capsule'}
# Unity.AI.Navigation script GUIDs: the bake's NavMeshModifier markups and NavMeshModifierVolume boxes.
MODIFIER, VOLUME = '1e3fdca004f2d45fe8abbed571a8abd5', '35e95dc5ff2b64380880dd7ac5922847'
def field(body, name): return re.search(rf'^  {name}: (.*)$', body, flags=re.M)[1].strip()
def vector(body, name): return [float(v) for v in re.fullmatch(r'\{x: ([^,]+), y: ([^,]+), z: ([^}]+)\}', field(body, name)).groups()]
def agents(body):
    raw = field(body, 'm_AffectedAgents')
    # The ripper prints the components' default list {-1} (every agent type) as 'ffffff/f'.
    if raw == 'ffffff/f': return [-1]
    if not re.fullmatch(r'(?:[0-9a-f]{8})+', raw): raise RuntimeError(f'unreadable m_AffectedAgents {raw!r}')
    return list(struct.unpack(f'<{len(raw) // 8}i', bytes.fromhex(raw)))
# #874 S0: the Mansion and Mineshaft tiles the Parity group runs are the third and fourth names; each
# must have >= 4 AINodes (the defaults: KitchenTile 5, MineshaftStartTile 17).
if len(names) != 4: raise SystemExit('usage: PrepareInteriorTiles.py <source> <output> HallwayCorner LargeForkTileB <MansionTile> <MineshaftTile>')
choice = {'mansion': names[2], 'mineshaft': names[3]}
needed = set(); inventory = {'choice': choice, 'tiles': {}}
for name in names:
    prefab = source/'GameObject'/f'{name}.prefab'
    chunks = re.split(r'^--- !u!', prefab.read_text(encoding='utf-8'), flags=re.M)[1:]
    records = []; node_count = 0; nodes = []; links = 0; obstacles = 0; counts = {v: 0 for v in colliders.values()}
    builders = []; markups = []; volumes = []; prop_sets = []; global_props = []
    transform_go = {}; go_transform = {}; children = {}; father = {}
    for chunk in chunks:
        header, body = chunk.split('\n', 1); kind = int(header.split()[0]); identity = int(header.split('&')[1].split()[0])
        if kind == 4:
            go = int(re.search(r'^  m_GameObject: \{fileID: (\d+)\}', body, flags=re.M)[1])
            transform_go[identity] = go; go_transform[go] = identity
            children[identity] = [int(c) for c in re.findall(r'^  - \{fileID: (\d+)\}', body.split('  m_Father:')[0].split('  m_Children:')[-1], flags=re.M)]
            father[identity] = int(re.search(r'^  m_Father: \{fileID: (\d+)\}', body, flags=re.M)[1])
        # The facility rooms are ProBuilder meshes: the MeshFilter and MeshCollider are empty in the
        # prefab and ProBuilderMesh rebuilds them at runtime from its own positions and faces.
        if kind == 114 and '  m_MeshFormatVersion:' in body:
            positions = [float(v) for p in re.findall(r'^  - \{x: ([^,]+), y: ([^,]+), z: ([^}]+)\}$', body.split('  m_Positions:')[1].split('\n  m_')[0], flags=re.M) for v in p]
            triangles = [i for hexed in re.findall(r'^  - m_Indexes: ([0-9a-f]*)$', body, flags=re.M) for i in struct.unpack(f'<{len(hexed) // 8}i', bytes.fromhex(hexed))]
            builders.append((int(re.search(r'^  m_GameObject: \{fileID: (\d+)\}', body, flags=re.M)[1]), positions, triangles))
        if kind == 114 and re.search(rf'^  m_Script: .*guid: ({MODIFIER}|{VOLUME})', body, flags=re.M):
            owner = int(re.search(r'^  m_GameObject: \{fileID: (\d+)\}', body, flags=re.M)[1])
            common = {'enabled': field(body, 'm_Enabled') == '1', 'agents': agents(body), 'area': int(field(body, 'm_Area'))}
            if MODIFIER in field(body, 'm_Script'):
                markups.append((owner, dict(common, **{k: field(body, 'm_' + k[0].upper() + k[1:]) == '1' for k in
                    ('overrideArea', 'ignoreFromBuild', 'applyToChildren', 'overrideGenerateLinks', 'generateLinks')})))
            else:
                volumes.append((owner, dict(common, center=vector(body, 'm_Center'), size=vector(body, 'm_Size'))))
        # DunGen's LocalPropSet: at generation it keeps PropCount of its Props candidates and destroys
        # the rest; GlobalProp objects are kept or destroyed by the dungeon-wide prop group counts.
        if kind == 114 and re.search(r'^  PropCount:\n    Min: -?\d+\n    Max: -?\d+$', body, flags=re.M):
            owner = int(re.search(r'^  m_GameObject: \{fileID: (\d+)\}', body, flags=re.M)[1])
            table = body.split('\n  Props:\n', 1)[1].split('\n  PropCount:\n', 1)[0]
            count = re.search(r'^  PropCount:\n    Min: (-?\d+)\n    Max: (-?\d+)$', body, flags=re.M)
            prop_sets.append((owner, {'enabled': field(body, 'm_Enabled') == '1', 'min': int(count[1]), 'max': int(count[2]),
                                      'candidates': [int(c) for c in re.findall(r'^    - Value: \{fileID: (\d+)\}$', table, flags=re.M)]}))
        if kind == 114 and re.search(r'^  PropGroupID: -?\d+$', body, flags=re.M):
            owner = int(re.search(r'^  m_GameObject: \{fileID: (\d+)\}', body, flags=re.M)[1])
            global_props.append((owner, {'group': int(field(body, 'PropGroupID'))}))
        if kind in keep: records.append((kind, identity, body))
    def path(go):
        steps = []; transform = go_transform[go]
        while father[transform]: steps.append(children[father[transform]].index(transform)); transform = father[transform]
        return '/'.join(str(s) for s in reversed(steps))
    names_by_go = {i: re.search(r'^  m_Name: (.*)$', b, flags=re.M)[1] for k, i, b in records if k == 1}
    probuilder = [{'path': path(go), 'name': names_by_go[go], 'positions': positions, 'triangles': triangles} for go, positions, triangles in builders]
    (output/f'{name}.probuilder.json').write_text(json.dumps({'meshes': probuilder}))
    placed = lambda found: [dict(values, path=path(go), name=names_by_go[go]) for go, values in found]
    (output/f'{name}.modifiers.json').write_text(json.dumps({'markups': placed(markups), 'volumes': placed(volumes)}))
    def candidate(go):
        if go == 0: return None
        if go not in names_by_go: raise RuntimeError(f'{name}: LocalPropSet candidate {go} is not a GameObject of the tile')
        return {'path': path(go), 'name': names_by_go[go]}
    sets = [dict(values, candidates=[candidate(c) for c in values['candidates']]) for _, values in prop_sets]
    (output/f'{name}.propsets.json').write_text(json.dumps({'sets': [dict(s, path=path(go), name=names_by_go[go]) for s, (go, _) in zip(sets, prop_sets)],
                                                           'globals': placed(global_props)}))
    ids = {i for _, i, _ in records}; pieces = []
    for kind, identity, body in records:
        if kind == 1:
            body = re.sub(r'^  - component: \{fileID: (\d+)\}\n', lambda m: m[0] if int(m[1]) in ids else '', body, flags=re.M)
            # The fixture project has no AINode tag: the node is carried by its name instead.
            if re.search(r'^  m_TagString: AINode$', body, flags=re.M):
                renamed = f'FixtureAINode{node_count}'; node_count += 1
                nodes.append({'name': renamed, 'source': re.search(r'^  m_Name: (.*)$', body, flags=re.M)[1]})
                body = re.sub(r'^  m_Name:.*$', f'  m_Name: {renamed}', body, flags=re.M)
            body = re.sub(r'^  m_TagString:.*$', '  m_TagString: Untagged', body, flags=re.M)
        if kind == 23:
            # Materials carry no geometry; the bake reads the MeshFilter's mesh.
            body = re.sub(r'^  m_Materials:\n(?:  - .*\n)*', '  m_Materials: []\n', body, flags=re.M)
        if kind in colliders:
            # A physic material changes friction, never a sweep or a bake.
            body = re.sub(r'^  m_Material: \{[^}]*\}$', '  m_Material: {fileID: 0}', body, flags=re.M)
            counts[colliders[kind]] += 1
        if kind == 191: links += 1
        if kind == 208: obstacles += 1
        if kind == 95:
            # Only the component's presence matters (IsStaticLevelGeometry); no controller or avatar is copied.
            body = re.sub(r'^  m_(Avatar|Controller): \{[^}]*\}$', r'  m_\1: {fileID: 0}', body, flags=re.M)
        if kind in {23, 33, 64, 65, 135, 136}: needed.update(re.findall(r'guid: ([0-9a-f]{32})', body))
        pieces.append(f'--- !u!{kind} &{identity}\n{body}')
    (output/f'{name}.prefab').write_text('%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n' + ''.join(pieces), encoding='utf-8')
    inventory['tiles'][name] = {'nodes': nodes, 'links': links, 'obstacles': obstacles, 'markups': len(markups), 'volumes': len(volumes),
                                'propSets': len(prop_sets), 'globalProps': len(global_props),
                                'colliders': counts, 'probuilder': [m['name'] for m in probuilder],
                                'components': len(records), 'source': str(prefab)}
for tile in choice.values():
    if len(inventory['tiles'][tile]['nodes']) < 4: raise RuntimeError(f'{tile} has fewer than 4 AINodes')
needed.discard('00000000000000000000000000000000')
assets = output/'Geometry'; assets.mkdir(exist_ok=True); found = set()
for meta in source.rglob('*.meta'):
    match = re.search(r'^guid: ([0-9a-f]{32})', meta.read_text(errors='ignore')[:1024], re.M)
    if match and match[1] in needed:
        asset = meta.with_suffix(''); target = assets/(match[1] + asset.suffix)
        shutil.copy2(asset, target); shutil.copy2(meta, str(target) + '.meta'); found.add(match[1])
missing = needed - found
# Built-in mesh references (Cube, Cylinder) resolve inside the editor itself.
missing = {g for g in missing if not g.startswith('0000000000000000')}
if missing: raise RuntimeError('Missing tile asset GUIDs: ' + ', '.join(sorted(missing)))
(output/'inventory.json').write_text(json.dumps(inventory, indent=2))
print('Prepared ' + ', '.join(names) + ' interior tile fixtures; copied', len(found), 'geometry assets.')
