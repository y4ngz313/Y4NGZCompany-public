"""Render the packed shelf colour atlas from a Blender material/text scene.

Run: blender --background --factory-startup --python author_atlas.py
The .blend is the editable atlas source; no external image generator is used.
"""
from pathlib import Path
import ast
import random
import bpy

out = Path(__file__).parent
random.seed(1525)
print("ATLAS_INITIAL_SCENE", [(o.name, o.type) for o in bpy.data.objects])
print("ATLAS_ADDONS", list(bpy.context.preferences.addons.keys()))
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
scene = bpy.context.scene


def enum_label(owner, property_name, label):
    items = owner.bl_rna.properties[property_name].enum_items
    choices = [(item.identifier, item.name) for item in items]
    print("ATLAS_ENUM", property_name, choices)
    match = next((item.identifier for item in items if item.name == label), None)
    if match is None:
        # Blender's RNA list omits dynamic OCIO choices; its setter exposes them.
        try:
            setattr(owner, property_name, "__discover_available_choices__")
        except TypeError as error:
            dynamic = ast.literal_eval(str(error).rsplit("not found in ", 1)[1])
            print("ATLAS_DYNAMIC_ENUM", property_name, dynamic)
            match = next(value for value in dynamic if value == label)
    if match is None:
        raise ValueError("Unavailable Blender enum label: " + label)
    setattr(owner, property_name, match)


def linear(value):
    value /= 255
    return value / 12.92 if value <= .04045 else ((value + .055) / 1.055) ** 2.4


def colour(rgb):
    return (*[linear(value) for value in rgb], 1)


def material(name, rgb, mottled=False):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = colour(rgb)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    nodes.clear()
    output = nodes.new("ShaderNodeOutputMaterial")
    emission = nodes.new("ShaderNodeEmission")
    emission.inputs["Color"].default_value = colour(rgb)
    mat.node_tree.links.new(emission.outputs["Emission"], output.inputs["Surface"])
    if mottled:
        noise = nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = 150
        noise.inputs["Detail"].default_value = 2
        ramp = nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].color = colour([max(0, v - 5) for v in rgb])
        ramp.color_ramp.elements[1].color = colour([min(255, v + 5) for v in rgb])
        mat.node_tree.links.new(noise.outputs["Fac"], ramp.inputs["Fac"])
        mat.node_tree.links.new(ramp.outputs["Color"], emission.inputs["Color"])
    return mat


def rectangle(name, x, top, width, height, mat, depth=0):
    mesh = bpy.data.meshes.new(name)
    bottom = 1024 - top - height
    mesh.from_pydata([(x, bottom, depth), (x + width, bottom, depth),
                     (x + width, bottom + height, depth), (x, bottom + height, depth)],
                    [], [(0, 1, 2, 3)])
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    mesh.materials.append(mat)
    return obj


font = bpy.data.fonts.load("C:/Windows/Fonts/bahnschrift.ttf")


def text(name, body, x, top, size, mat):
    curve = bpy.data.curves.new(name, "FONT")
    curve.body = body
    curve.font = font
    curve.size = size
    curve.resolution_u = 8
    obj = bpy.data.objects.new(name, curve)
    scene.collection.objects.link(obj)
    obj.location = (x, 1024 - top - size * .95, .2)
    curve.materials.append(mat)


# Palette matches the subdued green utility surfaces beside vanilla BBFlashlight.
palette = [(46, 65, 64), (99, 106, 103), (23, 29, 28), (134, 105, 57),
           (34, 47, 46), (158, 161, 146), (40, 73, 58), (210, 193, 146)]
for tile, rgb in enumerate(palette):
    x, top = (tile % 4) * 256, (tile // 4) * 256
    rectangle("Surface%02d" % tile, x, top, 256, 256,
              material("Surface%02d" % tile, rgb, True))
    if tile in [0, 1, 4, 5]:
        scuff = material("Scuff%02d" % tile,
                         (70, 77, 71) if tile in [0, 4] else (116, 122, 115))
        for index in range(26):
            rectangle("Scuff%02d-%02d" % (tile, index), x + random.randrange(8, 244),
                      top + random.randrange(8, 244), random.randrange(2, 12), 1, scuff, .1)

label = material("LabelEnamel", (33, 45, 44))
letter = material("WarmStencil", (199, 194, 163))
secondary = material("SecondaryStencil", (153, 163, 145))
rule = material("LabelRule", (89, 109, 96))
for index in range(4):
    x = index * 256
    rectangle("SlotLabel%d" % index, x, 512, 256, 256, label)
    text("SlotNumber%d" % index, "0%d" % (index + 1), x + 26, 537, 60, letter)
    text("Ready%d" % index, "READY", x + 26, 619, 24, secondary)
    rectangle("LabelRule%d" % index, x + 25, 664, 195, 2, rule, .1)

rectangle("UtilityPlate", 0, 768, 1024, 256, material("UtilityEnamel", (35, 48, 46)))
text("UtilityTitle", "UTILITY  /  LIGHT RACK", 28, 791, 68,
     material("UtilityTitlePaint", (201, 196, 165)))
text("UtilityDetail", "04  /  PORTABLE HAND LAMPS     -     SHIP SYSTEMS", 30, 887, 28,
     material("UtilityDetailPaint", (143, 156, 143)))

camera_data = bpy.data.cameras.new("AtlasCamera")
camera = bpy.data.objects.new("AtlasCamera", camera_data)
scene.collection.objects.link(camera)
camera.location = (512, 512, 1000)
enum_label(camera_data, "type", "Orthographic")
camera_data.ortho_scale = 1024
camera_data.clip_end = 2000
scene.camera = camera
enum_label(scene.render, "engine", "EEVEE")
scene.render.resolution_x = scene.render.resolution_y = 1024
scene.render.resolution_percentage = 100
enum_label(scene.view_settings, "view_transform", "Standard")
scene.view_settings.exposure = 0
scene.view_settings.gamma = 1
scene.render.dither_intensity = 0
enum_label(scene.render.image_settings, "file_format", "PNG")
enum_label(scene.render.image_settings, "color_mode", "RGB")
scene.render.filepath = str(out / "ShelfAtlas.png")
bpy.ops.wm.save_as_mainfile(filepath=str(out / "ShelfAtlas.blend"))
bpy.ops.render.render(write_still=True)
print("SHELF_ATLAS_BLENDER_PASS", scene.render.filepath)
