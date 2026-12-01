"""Blender source for the four-slot ship shelf. Production export excludes references.
Unity coordinates: X right, Y up, Z out of wall. Export basis markers remove
FBX importer axis ambiguity. Usage: blender -b --python author_shelf.py -- REVIEW_DIR
"""
import bpy, math, json, sys
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import numpy as np
HERE=Path(__file__).parent
REVIEW=Path(sys.argv[sys.argv.index('--')+1]);REVIEW.mkdir(parents=True,exist_ok=True)
print('BLENDER_BASELINE',bpy.app.version_string,'addons',list(bpy.context.preferences.addons),'objects',[(o.name,o.type) for o in bpy.data.objects])
# Headless bpy is the available Blender interface; no MCP addon is mounted.
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
scene=bpy.context.scene;scene.unit_settings.system='METRIC';scene.unit_settings.scale_length=1
# Reflect X when reviewing Unity's left-handed coordinates in Blender. Unity +Z-front
# is viewed with +X on screen-left; basis markers preserve the existing runtime poses.
V=lambda p:Vector((-p[0],-p[2],p[1]))
mat=bpy.data.materials.new('ShelfAtlas');mat.use_nodes=True
bs=next(n for n in mat.node_tree.nodes if n.bl_idname=='ShaderNodeBsdfPrincipled')
tex=mat.node_tree.nodes.new('ShaderNodeTexImage');tex.image=bpy.data.images.load(str(HERE/'ShelfAtlas.png'))
mat.node_tree.links.new(tex.outputs['Color'],bs.inputs['Base Color']);bs.inputs['Metallic'].default_value=.35;bs.inputs['Roughness'].default_value=.58
emit=bpy.data.materials.new('StatusLens');emit.use_nodes=True
bs=next(n for n in emit.node_tree.nodes if n.bl_idname=='ShaderNodeBsdfPrincipled');bs.inputs['Base Color'].default_value=(.06,.32,.14,1);bs.inputs['Emission Color'].default_value=(.04,.45,.13,1);bs.inputs['Emission Strength'].default_value=.8
parts=[];lenses=[]
def uv_tile(o,tile):
 uv=o.data.uv_layers.active or o.data.uv_layers.new(name='UVMap')
 tx=tile%4;ty=tile//4
 for face in o.data.polygons:
  normal=face.normal;drop=max(range(3),key=lambda i:abs(normal[i]));axes=[a for a in range(3) if a!=drop]
  coords=[o.data.vertices[o.data.loops[l].vertex_index].co for l in face.loop_indices]
  low=[min(c[a] for c in coords) for a in axes];hi=[max(c[a] for c in coords) for a in axes]
  for l,c in zip(face.loop_indices,coords):
   q=[(c[a]-low[i])/max(hi[i]-low[i],1e-6) for i,a in enumerate(axes)]
   uv.data[l].uv=((tx+.025+.95*q[0])/4,1-(ty+.025+.95*q[1])/4)
def box(name,pos,size,tile=0,bevel=.002,lens=False):
 bpy.ops.mesh.primitive_cube_add(size=1,location=V(pos));o=bpy.context.object;o.name=name;o.dimensions=(size[0],size[2],size[1]);bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
 if bevel:
  m=o.modifiers.new('Formed edges','BEVEL');m.width=bevel;m.segments=2;bpy.ops.object.modifier_apply(modifier=m.name)
 uv_tile(o,tile);o.data.materials.append(emit if lens else mat)
 (lenses if lens else parts).append(o);return o
def bolt(name,x,y):
 bpy.ops.mesh.primitive_cylinder_add(vertices=12,radius=.008,depth=.004,location=V((x,y,.019)),rotation=(math.pi/2,0,0));o=bpy.context.object;o.name=name
 m=o.modifiers.new('Machined edge','BEVEL');m.width=.001;m.segments=1;bpy.ops.object.modifier_apply(modifier=m.name);uv_tile(o,1);o.data.materials.append(mat);parts.append(o)
 box(name+'Slot',(x,y,.0212),(.009,.0013,.0005),2,.0002)
def label(name,pos,w,h,tile):
 x,y,z=pos;verts=[V((x-w/2,y-h/2,z)),V((x+w/2,y-h/2,z)),V((x+w/2,y+h/2,z)),V((x-w/2,y+h/2,z))]
 me=bpy.data.meshes.new(name);me.from_pydata(verts,[],[(3,2,1,0)]);me.update();o=bpy.data.objects.new(name,me);scene.collection.objects.link(o);me.materials.append(mat);uv=me.uv_layers.new()
 # atlas rows measured from top
 rect=(tile*256,512,(tile+1)*256,768) if tile<4 else (0,768,1024,1024)
 a,b,c,d=rect
 # Read left-to-right from Unity +Z, not from the opposite-handed author basis.
 coords=[(c/1024,1-d/1024),(a/1024,1-d/1024),(a/1024,1-b/1024),(c/1024,1-b/1024)]
 for loop in me.loops:uv.data[loop.index].uv=coords[loop.vertex_index]
 parts.append(o);return o
# Folded, chamfered mounting plate and stiffening returns.
box('Backplate',(0,0,.007),(.62,.30,.014),0,.009)
box('UpperReturn',(0,.142,.023),(.582,.016,.040),4,.004)
box('LowerReturn',(0,-.142,.019),(.582,.016,.014),4,.004)
for x in [-.299,.299]:box('SideReturn',(x,0,.026),(.018,.254,.05),4,.004)
for x in [-.278,.278]:
 for y in [-.119,.119]:bolt('MountBolt',x,y)
# Four separate formed cradles: open rear underside clears the real wrist strap.
for i,x in enumerate([-.219,-.073,.073,.219]):
 box('CradleRear',(x,-.038,.029),(.124,.036,.023),4,.003)
 for dx in [-.063,.063]:
  box('CradleCheek',(x+dx,-.082,.103),(.008,.074,.146),1,.003)
  box('IsolatorRail',(x+dx*.96,-.069,.101),(.003,.035,.095),2,.001)
 box('CradleToe',(x,-.114,.131),(.122,.008,.094),1,.003)
 box('ToePad',(x,-.108,.129),(.107,.004,.080),2,.001)
 box('FrontFascia',(x,-.128,.173),(.127,.040,.014),0,.003)
 label('BayLabel',(x-.023,-.128,.1801),.055,.037,i)
 box('LensBezel',(x+.038,-.126,.181),(.034,.018,.003),2,.002)
 box('LensOff',(x+.038,-.126,.183),(.026,.010,.001),6,.001)
 box('Light'+str(i),(x+.038,-.126,.184),(.023,.007,.001),6,.001,lens=True)
# Small ID plaque sits below the folded return; empty-rack inspection can read it.
label('Manufacturer',(0,.119,.0151),.25,.025,4)
# Join only the static production body; lenses remain four named renderers.
bpy.ops.object.select_all(action='DESELECT')
for o in parts:o.select_set(True)
bpy.context.view_layer.objects.active=parts[0];bpy.ops.object.join();body=bpy.context.object;body.name='ShelfBody'
scene.cursor.location=(0,0,0);bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
for o in [body]+lenses:
 bpy.context.view_layer.objects.active=o;o.select_set(True);bpy.ops.object.transform_apply(location=True,rotation=True,scale=True);o.select_set(False)
markers=[]
for name,pos in [('Origin',(0,0,0)),('AxisX',(.1,0,0)),('AxisY',(0,.1,0)),('AxisZ',(0,0,.1))]:
 o=bpy.data.objects.new(name,None);scene.collection.objects.link(o);o.location=V(pos);markers.append(o)
bpy.ops.object.select_all(action='DESELECT')
for o in [body]+lenses+markers:o.select_set(True)
# Discover exporter enum identifiers before choosing the standard Unity convention.
props=bpy.ops.export_scene.fbx.get_rna_type().properties
for key in ['axis_forward','axis_up','apply_scale_options']:print('FBX_ENUM',key,[(i.identifier,i.name) for i in props[key].enum_items])
bpy.ops.export_scene.fbx(filepath=str(HERE/'FlashlightShelf.fbx'),use_selection=True,object_types={'MESH','EMPTY'},use_mesh_modifiers=True,add_leaf_bones=False,bake_anim=False,axis_forward='-Z',axis_up='Y',apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',bake_space_transform=True)
bpy.ops.wm.save_as_mainfile(filepath=str(REVIEW/'FlashlightShelf.blend'))
# Load actual installed BBFlashlight meshes solely for evidence, never FBX export.
ref=json.loads((REVIEW/'reference/basic.json').read_text())['meshes'];items=[]
refmat=bpy.data.materials.new('VanillaReference');refmat.use_nodes=True
pbs=next(n for n in refmat.node_tree.nodes if n.bl_idname=='ShaderNodeBsdfPrincipled');t=refmat.node_tree.nodes.new('ShaderNodeTexImage');t.image=bpy.data.images.load(str(REVIEW/'reference/TinyFlashlightTex.png'));refmat.node_tree.links.new(t.outputs['Color'],pbs.inputs['Base Color']);pbs.inputs['Roughness'].default_value=.48
strapmat=bpy.data.materials.new('WristStrap');strapmat.diffuse_color=(.018,.023,.021,1)
for i,x in enumerate([-.219,-.073,.073,.219]):
 for item in ref:
  me=bpy.data.meshes.new(item['mesh']);verts=[V((p[0]+x,p[1]-.06,p[2]+.10)) for p in item['vertices']];faces=[tuple(reversed(s[k:k+3])) for s in item['submeshes'] for k in range(0,len(s),3)];me.from_pydata(verts,[],faces);me.update();o=bpy.data.objects.new('Reference'+str(i)+item['mesh'],me);scene.collection.objects.link(o);items.append(o);me.materials.append(strapmat if item['mesh']=='Tie' else refmat)
  uv=me.uv_layers.new()
  for loop in me.loops:uv.data[loop.index].uv=item['uv'][loop.vertex_index]
def tree(o):
 return BVHTree.FromPolygons([o.matrix_world@v.co for v in o.data.vertices],[list(p.vertices) for p in o.data.polygons])
bpy.context.view_layer.update();bt=tree(body)
contacts={o.name:len(bt.overlap(tree(o))) for o in items}
print('RACK_REFERENCE_TRIANGLE_INTERSECTIONS',contacts)
(REVIEW/'cradle-intersections.json').write_text(json.dumps(contacts,indent=2))
for o in items:
 pairs=bt.overlap(tree(o))
 if pairs:
  points=[body.data.vertices[v].co for a,b in pairs for v in body.data.polygons[a].vertices]
  print('CONTACT_BOUNDS',o.name,tuple(min(p[k] for p in points) for k in range(3)),tuple(max(p[k] for p in points) for k in range(3)))
# Studio review; no render-only object enters the exported asset.
scene.render.engine='CYCLES';scene.cycles.samples=32
scene.world.color=(.15,.15,.15)
for name,pos,power,size in [('Key',(.4,1.2,1.1),110,1.1),('Fill',(-.7,.5,.4),65,.8),('Top',(0,.8,-.4),80,.7)]:
 data=bpy.data.lights.new(name,'AREA');data.energy=power;data.shape='DISK';data.size=size;o=bpy.data.objects.new(name,data);scene.collection.objects.link(o);o.location=V(pos);o.rotation_euler=(V((0,0,.08))-o.location).to_track_quat('-Z','Y').to_euler()
camdata=bpy.data.cameras.new('Review');cam=bpy.data.objects.new('Review',camdata);scene.collection.objects.link(cam);scene.camera=cam;camdata.type='ORTHO';camdata.ortho_scale=.86
scene.render.resolution_x=1400;scene.render.resolution_y=1000;scene.render.resolution_percentage=100
scene.view_settings.view_transform='AgX'
def render(name,position,target):
 cam.location=V(position);cam.rotation_euler=(V(target)-cam.location).to_track_quat('-Z','Y').to_euler();scene.render.filepath=str(REVIEW/name);bpy.ops.render.render(write_still=True)
render('rack-filled-blender.png',(.53,.42,1.0),(0,-.05,.06))
for o in items:o.hide_render=True
render('rack-empty-blender.png',(.53,.42,1.0),(0,-.01,.06))
print('SHIP_SHELF_AUTHOR_PASS')
