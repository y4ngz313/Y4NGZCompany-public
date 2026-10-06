"""Copy collision/navigation-only fixtures from a local extracted game project; never ship game assets."""
import sys, re, shutil, json
from pathlib import Path
import yaml
source, output = map(Path, sys.argv[1:3])
output.mkdir(parents=True, exist_ok=True)
keep = {1,4,64,65,135,136,154,191,196,218}
needed=set(); inventory=json.loads((output/'inventory.json').read_text()) if (output/'inventory.json').exists() else {}
names = sys.argv[3:] or ['Level7Offense','Level4March','Level3Vow','Level10Adamance','Level5Rend','Level1Experimentation','Level2Assurance']
for name in names:
    scene=source/'Scenes'/f'{name}.unity'
    chunks=re.split(r'^--- !u!',scene.read_text(),flags=re.M)[1:]
    records=[]; entrance=None; transform_go={}; node_count=0; navigation=None; surface=None; ladders=[]
    for chunk in chunks:
        header,body=chunk.split('\n',1); kind=int(header.split()[0]); identity=int(header.split('&')[1].split()[0])
        if kind==4:transform_go[identity]=int(re.search(r'm_GameObject: \{fileID: (\d+)',body)[1])
        if kind==114 and 'm_NavMeshData:' in body:
            navigation=yaml.safe_load(body)['MonoBehaviour']['m_NavMeshData'].get('guid')
            if navigation:needed.add(navigation);surface=yaml.safe_load(body)['MonoBehaviour']['m_GameObject']['fileID']
        if kind==114 and 'entrancePoint:' in body:
            value=yaml.safe_load(body)['MonoBehaviour']
            if value.get('isEntranceToBuilding')==1 and value.get('entranceId')==0:entrance=value['entrancePoint']['fileID']
        if kind==114 and '  isLadder: 1' in body:
            value=yaml.safe_load(body)['MonoBehaviour']
            ladders.append({k:value[k]['fileID'] for k in ('topOfLadderPosition','bottomOfLadderPosition','ladderPlayerPositionNode')})
        if kind in keep:records.append((kind,identity,body))
    ids={i for _,i,_ in records}; pieces=[]
    for kind,identity,body in records:
        if kind==1:
            body=re.sub(r'^  - component: \{fileID: (\d+)\}\n',lambda m:m[0] if int(m[1]) in ids else '',body,flags=re.M)
            if 'm_TagString: OutsideAINode' in body:
                body=re.sub(r'^  m_Name:.*$',f'  m_Name: FixtureOutsideNode{node_count}',body,flags=re.M);node_count+=1
            if identity==surface:body=re.sub(r'^  m_Name:.*$','  m_Name: FixtureNavSurface',body,flags=re.M)
            if identity==transform_go.get(entrance):body=re.sub(r'^  m_Name:.*$','  m_Name: FixtureMainEntrance',body,flags=re.M)
            for index,ladder in enumerate(ladders):
                for key,transform_id in ladder.items():
                    if identity==transform_go.get(transform_id):body=re.sub(r'^  m_Name:.*$',f'  m_Name: FixtureLadder{index}_{key}',body,flags=re.M)
            body=re.sub(r'^  m_TagString:.*$','  m_TagString: Untagged',body,flags=re.M)
        if kind in {64,154,191,196,218}:needed.update(re.findall(r'guid: ([0-9a-f]{32})',body))
        pieces.append(f'--- !u!{kind} &{identity}\n{body}')
    (output/f'{name}.unity').write_text('%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n'+''.join(pieces))
    (output/(name+'.navguid')).write_text(navigation or '')
    inventory[name]={'nodes':node_count,'components':len(records),'source':str(scene),'navigation':navigation}
needed.discard('00000000000000000000000000000000')
assets=output/'Geometry';assets.mkdir(exist_ok=True);found=set()
for meta in source.rglob('*.meta'):
    match=re.search(r'^guid: ([0-9a-f]{32})',meta.read_text(errors='ignore')[:1024],re.M)
    if match and match[1] in needed:
        asset=meta.with_suffix(''); target=assets/(match[1]+asset.suffix)
        shutil.copy2(asset,target);shutil.copy2(meta,str(target)+'.meta');found.add(match[1])
missing=needed-found
# Built-in material references do not contain collision or navigation data.
missing={g for g in missing if not g.startswith('0000000000000000')}
if missing:raise RuntimeError('Missing scene asset GUIDs: '+', '.join(missing))
(output/'inventory.json').write_text(json.dumps(inventory,indent=2))
print('Prepared '+', '.join(names)+' collision fixtures; copied',len(found),'geometry/navigation assets.')
