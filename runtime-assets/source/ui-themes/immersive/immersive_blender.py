"""Blender side of author-immersive-hud.py: run by it as  blender -b --factory-startup -P immersive_blender.py -- <job.json>.

A job holds any of:
    sheet   render the sprite shapes flat into a premultiplied linear float array (.npy)
    build   build hud-elements.blend (one collection per element, one object per part), then export
    export  {blend, folder}: open an edited hud-elements.blend and export it again

Export: one FBX per element collection, into mesh/Immersive/<collection>.fbx.

Blender axes in the .blend: x = frame x, z = -frame y, y = depth away from the eye, so Front view shows the HUD as
on screen. The FBX export (forward Z, up Y, transform baked) lands the mesh data in Unity as x, -frame y, depth.
Vertex colours are a byte colour attribute "Col" (sRGB bytes, straight alpha), exported as sRGB so the bytes
arrive unchanged. UV map "UV" is the sheet, "UV2" is (along, band).
"""
import json
import math
import os
import sys
import bpy
import numpy as np

SHEET_SOURCE = 'SpriteSheetSource'


def load(path):
    d = np.load(path)
    return d['v'], d['c'], d['uv'], d['uv2'], d['t']


def new_object(name, arrays, collection, material, byte_colour, offset=(0.0, 0.0)):
    """arrays in frame px (x, y down, z away) -> Blender (x, z, -y). byte_colour: colours are sRGB bytes with
    straight alpha (the element meshes); else premultiplied linear floats (the sheet's render shapes)."""
    v, c, uv, uv2, t = arrays
    co = np.stack([v[:, 0] + offset[0], v[:, 2], -(v[:, 1] + offset[1])], 1)
    me = bpy.data.meshes.new(name)
    me.from_pydata(co.tolist(), [], t.tolist())
    loops = np.zeros(len(me.loops), np.int32)
    me.loops.foreach_get('vertex_index', loops)
    for layer, data in (('UV', uv), ('UV2', uv2)):
        me.uv_layers.new(name=layer).data.foreach_set('uv', data[loops].astype(np.float32).ravel())
    col = me.color_attributes.new(name='Col', type='BYTE_COLOR' if byte_colour else 'FLOAT_COLOR', domain='POINT')
    col.data.foreach_set('color_srgb' if byte_colour else 'color', c.astype(np.float32).ravel())
    me.color_attributes.active_color = col
    me.color_attributes.render_color_index = 0
    me.materials.append(material)
    me.update()
    ob = bpy.data.objects.new(name, me)
    collection.objects.link(ob)
    return ob


def material(name, straight):
    """A viewing aid, and the sheet's render material. straight: the vertex colour is a colour with straight
    alpha (shown as colour x alpha over the scene x (1 - alpha)); else it is premultiplied already."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    add = nt.nodes.new('ShaderNodeAddShader')
    emit = nt.nodes.new('ShaderNodeEmission')
    transp = nt.nodes.new('ShaderNodeBsdfTransparent')
    vcol = nt.nodes.new('ShaderNodeVertexColor')
    vcol.layer_name = 'Col'
    rgb, alpha = vcol.outputs['Color'], vcol.outputs['Alpha']
    if straight:
        mul = nt.nodes.new('ShaderNodeMix')
        mul.data_type, mul.blend_type = 'RGBA', 'MULTIPLY'
        mul.inputs['Factor'].default_value = 1.0
        grey_a = nt.nodes.new('ShaderNodeCombineColor')
        for k in ('Red', 'Green', 'Blue'):
            nt.links.new(alpha, grey_a.inputs[k])
        nt.links.new(rgb, mul.inputs['A'])
        nt.links.new(grey_a.outputs['Color'], mul.inputs['B'])
        rgb = mul.outputs['Result']
    inv = nt.nodes.new('ShaderNodeMath')
    inv.operation = 'SUBTRACT'
    inv.inputs[0].default_value = 1.0
    nt.links.new(alpha, inv.inputs[1])
    grey = nt.nodes.new('ShaderNodeCombineColor')
    for k in ('Red', 'Green', 'Blue'):
        nt.links.new(inv.outputs['Value'], grey.inputs[k])
    nt.links.new(grey.outputs['Color'], transp.inputs['Color'])
    nt.links.new(rgb, emit.inputs['Color'])
    nt.links.new(emit.outputs['Emission'], add.inputs[0])
    nt.links.new(transp.outputs['BSDF'], add.inputs[1])
    nt.links.new(add.outputs['Shader'], out.inputs['Surface'])
    m.surface_render_method = 'BLENDED'
    m.use_backface_culling = False
    return m


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    return bpy.context.scene


def render_sheet(job):
    """Orthographic, one render pixel per sheet texel, film transparent: the render is premultiplied linear."""
    w, h = job['size']
    scene = clear()
    engines = {e.identifier for e in type(scene.render).bl_rna.properties['engine'].enum_items}
    scene.render.engine = 'BLENDER_EEVEE' if 'BLENDER_EEVEE' in engines else 'BLENDER_EEVEE_NEXT'
    scene.render.film_transparent = True
    scene.render.filter_size = 0.6
    scene.eevee.taa_render_samples = 32
    scene.view_settings.view_transform = 'Standard'
    scene.render.resolution_x, scene.render.resolution_y, scene.render.resolution_percentage = w, h, 100
    scene.render.image_settings.file_format = 'OPEN_EXR'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.image_settings.color_depth = '32'
    mat = material('M_SheetRender', straight=False)
    for src in job['objects']:
        ob = new_object(src['name'], load(src['npz']), scene.collection, mat, byte_colour=False)
        ob.location = (-w / 2.0, 0.0, h / 2.0)
    cam = bpy.data.objects.new('SheetCam', bpy.data.cameras.new('SheetCam'))
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = float(w)
    cam.data.clip_start, cam.data.clip_end = 0.1, 100.0
    cam.location = (0.0, -10.0, 0.0)
    cam.rotation_euler = (math.pi / 2.0, 0.0, 0.0)
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.filepath = job['tmp']
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(job['tmp'])
    px = np.zeros(w * h * 4, np.float32)
    img.pixels.foreach_get(px)
    np.save(job['out'], px.reshape(h, w, 4)[::-1])
    print('IMMERSIVE SHEET', job['out'])


def build(job):
    scene = clear()
    scene.name = 'ImmersiveHud'
    mat = material('M_VisorHud', straight=True)
    plain = material('M_SheetSource', straight=False)
    for el in job['elements']:
        coll = bpy.data.collections.new(el['name'])
        scene.collection.children.link(coll)
        for part in el['parts']:
            ob = new_object(part['name'], load(part['npz']), coll, mat, byte_colour=True)
            me = ob.data
            flat = all(abs(v.co.y) < 1e-6 for v in me.vertices)
            print('IMMERSIVE PART', el['name'], ob.name, len(me.vertices), len(me.polygons), 'flat' if flat else 'deep',
                  'faces toward the eye', sum(1 for p in me.polygons if p.normal.y < 0))
    src = bpy.data.collections.new(SHEET_SOURCE)
    scene.collection.children.link(src)
    for s in job['sprite_sources']:
        # the sheet's own texel space, parked 400 px above the frame so it does not sit on the HUD
        new_object(s['name'], load(s['npz']), src, plain, byte_colour=False, offset=(0.0, -400.0))
    bpy.context.preferences.filepaths.save_version = 0              # no .blend1 beside the file
    bpy.ops.wm.save_as_mainfile(filepath=job['blend'], compress=True, relative_remap=False)
    export({el['name']: el['fbx'] for el in job['elements']})


def export(files):
    """files: collection name -> FBX path. Mesh objects only, colours as the sRGB bytes they are."""
    for name, path in files.items():
        bpy.ops.object.select_all(action='DESELECT')
        for ob in bpy.data.collections[name].objects:
            ob.select_set(ob.type == 'MESH')
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'}, use_mesh_modifiers=False,
                                 mesh_smooth_type='OFF', colors_type='SRGB', axis_forward='Z', axis_up='Y',
                                 bake_space_transform=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
                                 global_scale=1.0, bake_anim=False, add_leaf_bones=False, use_custom_props=False,
                                 path_mode='STRIP', embed_textures=False)
        print('IMMERSIVE FBX', name, path)


def main():
    with open(sys.argv[sys.argv.index('--') + 1]) as f:
        job = json.load(f)
    if 'sheet' in job:
        render_sheet(job['sheet'])
    if 'build' in job:
        build(job['build'])
    if 'export' in job:
        bpy.ops.wm.open_mainfile(filepath=job['export']['blend'])
        folder = job['export']['folder']
        export({c.name: os.path.join(folder, c.name + '.fbx') for c in bpy.context.scene.collection.children if c.name != SHEET_SOURCE})
    print('IMMERSIVE DONE')


main()
