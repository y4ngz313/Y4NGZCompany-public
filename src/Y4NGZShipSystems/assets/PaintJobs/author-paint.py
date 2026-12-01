"""Blender 5.1 paint authoring, without geometry or replacement normals (#1525).
blender --background --factory-startup --python author-paint.py -- REFERENCE_DIR OUTPUT_DIR
REFERENCE_DIR is extract-reference.py's immutable installed-game export. OUTPUT_DIR
contains the 42 production PNGs and inventory.json; no vanilla image is copied there.
All calculations use encoded sRGB for colour grading; mask bytes are linear data.
"""
import hashlib
import json
from pathlib import Path
import sys
import bpy
import numpy as np

# Order is the PAINT JOBS level order (level 2 first); keep it in step with ShipPaintScheme.
# #1760 W13-S5 added the last four. Their brightest channel stays at or under 198, so only
# about 1% of vinyl texels (its brightest scratches, detail up to 1.37x) clip to white.
PALETTES = {
    'hazard-orange': ((180, 87, 30), .24),
    'deep-navy': ((36, 57, 86), .20),
    'matte-black': ((37, 40, 43), .13),
    'forest-green': ((50, 84, 44), .18),
    'arctic-white': ((184, 192, 198), .22),
    'crimson-red': ((150, 30, 40), .24),
    'safety-yellow': ((194, 164, 30), .24),
}
FAMILIES = {'vinyl': '', 'metal': '-metal', 'grate': '-grate'}
EXPECTED = {
    'vinyl': '3b39a80ced32cf7912c282d8e40d7caeafebd00ff1e051c9a6708eb4cba43927',
    'metal': '3456cdfaf1bb7a788eeb113be957eb2872194aa71ebf582837a15137560a34c2',
    'grate': '2b7f4f483564d66d5460d89924372a42d424d9be3348fbcac427847cb03e0ca9',
}


def enum_set(owner, key, identifier):
    # Resolve Blender enums against this installed version, not an assumed ordinal.
    choices = owner.bl_rna.properties[key].enum_items
    owner.__setattr__(key, next(item.identifier for item in choices if item.identifier == identifier))


def save_image(path, pixels, size):
    image = bpy.data.images.new(path.stem, width=size[0], height=size[1], alpha=True)
    image.colorspace_settings.name = 'Non-Color'
    image.pixels.foreach_set(np.clip(pixels, 0, 1).astype(np.float32).ravel())
    enum_set(image, 'file_format', 'PNG')
    image.filepath_raw = str(path)
    image.save()
    bpy.data.images.remove(image)


def main():
    reference, output = (Path(p).resolve() for p in sys.argv[sys.argv.index('--') + 1:])
    output.mkdir(parents=True, exist_ok=True)
    print('BLENDER_SCENE', bpy.app.version_string,
          [(o.name, o.type) for o in bpy.context.scene.objects],
          'addons', list(bpy.context.preferences.addons.keys()), flush=True)
    rows = []
    for family, suffix in FAMILIES.items():
        path = reference / (family + '.png')
        assert hashlib.sha256(path.read_bytes()).hexdigest() == EXPECTED[family], 'Reference changed: ' + family
        image = bpy.data.images.load(str(path), check_existing=False)
        image.colorspace_settings.name = 'Non-Color'
        size = tuple(image.size)
        original = np.empty(size[0] * size[1] * 4, dtype=np.float32)
        image.pixels.foreach_get(original)
        original = original.reshape(size[1], size[0], 4)
        bpy.data.images.remove(image)
        luminance = original[:, :, :3] @ np.array([.2126, .7152, .0722], dtype=np.float32)
        solid = original[:, :, 3] >= .5 if family == 'grate' else np.ones(luminance.shape, dtype=bool)
        mean = float(luminance[solid].mean())
        # A monotonic grade retains every panel, scratch and dirt mark. No UV masks,
        # flat-colour fill, artificial noise or invented hazard stripe replaces detail.
        detail = np.maximum(luminance / mean, .01) ** .90
        if family == 'metal':
            # Galvanized steel has only ~1% contrast. Keep its tiny wear readable
            # after dark-paint 8-bit quantization, without inventing surface detail.
            detail = np.maximum(1 + (detail - 1) * 3.5, .01)
        wear = np.clip((detail - 1.15) / .85, 0, 1)
        for scheme, (colour, smoothness) in PALETTES.items():
            stem = scheme + suffix
            albedo = original.copy()
            albedo[:, :, :3] = detail[:, :, None] * (np.array(colour) / 255.)
            # The brightest original scratches expose a restrained neutral edge.
            albedo[:, :, :3] = albedo[:, :, :3] * (1 - wear[:, :, None] * .12) + wear[:, :, None] * .035
            mask = np.ones_like(original)
            mask[:, :, 0] = .12 + .33 * wear  # painted steel, with exposed wear
            mask[:, :, 1] = 1  # original albedo already carries dirt; avoid double AO
            mask[:, :, 2] = 1  # HDRP detail mask, not an unused black channel
            mask[:, :, 3] = np.clip(smoothness + .035 * (detail - 1) + .10 * wear, .07, .38)
            colour_path = output / (stem + '-albedo.png')
            mask_path = output / (stem + '-mask.png')
            save_image(colour_path, albedo, size)
            save_image(mask_path, mask, size)
            rows.append(dict(scheme=scheme, family=family,
                address='assets/y4ngz/shipsystems/paint/' + stem + '.mat',
                albedo=colour_path.name, mask=mask_path.name, dimensions=size,
                albedoSha256=hashlib.sha256(colour_path.read_bytes()).hexdigest(),
                maskSha256=hashlib.sha256(mask_path.read_bytes()).hexdigest()))
    inventory = dict(bundle='y4ngz-ship-paint.bundle', authoring='Blender ' + bpy.app.version_string,
        companyStandard='Runtime restores exact original material references; no donor asset.',
        sourceReferences=json.loads((reference / 'reference.json').read_text())['sources'],
        colours={k: list(v[0]) for k, v in PALETTES.items()},
        maskChannels=['metallic', 'ambient occlusion', 'detail mask', 'smoothness'],
        imports=dict(opaque='BC7 512x512', grate='RGBA32 127x256: original NPOT layout and cutout pixels preserved',
            maxSize=512, mipmaps=True, readable=False, albedoSrgb=True, maskSrgb=False),
        runtimeCopy=dict(textures=['_BaseColorMap', '_MaskMap'], baseColor=[1, 1, 1, 1],
            enableKeyword='_MASKMAP', remaps=[0, 1], preserve='Original normal maps, UVs, cutout, shader and unrelated properties.'),
        materials=rows)
    (output / 'inventory.json').write_text(json.dumps(inventory, indent=2) + '\n')
    print('SHIP_PAINT_AUTHOR_PASS', len(rows), 'materials', len(rows) * 2, 'maps', flush=True)


if __name__ == '__main__':
    main()
