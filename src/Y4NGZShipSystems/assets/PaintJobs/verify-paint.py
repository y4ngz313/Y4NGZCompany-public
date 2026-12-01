"""Source and optional built-bundle proof for #1525. No game or Unity writes.
py -3.12 verify-paint.py TEXTURE_DIR REFERENCE_DIR EVIDENCE_DIR [BUNDLE]
Requires Pillow, numpy and (for bundle verification) UnityPy.
"""
import hashlib
import json
from pathlib import Path
import sys
import numpy as np
from PIL import Image, ImageDraw


def main():
    textures, references, evidence = map(Path, sys.argv[1:4])
    evidence.mkdir(parents=True, exist_ok=True)
    inventory = json.loads((textures / 'inventory.json').read_text())
    # PAINT JOBS level order from level 2 (#1760 W13-S5 added the last four).
    schemes = ['hazard-orange', 'deep-navy', 'matte-black',
               'forest-green', 'arctic-white', 'crimson-red', 'safety-yellow']
    families = ['vinyl', 'metal', 'grate']
    assert sorted((r['scheme'], r['family']) for r in inventory['materials']) == \
        sorted((s, f) for s in schemes for f in families), 'inventory is not every scheme x family'
    board = Image.new('RGB', (320 * (len(schemes) + 1), 1080), '#171a20')
    draw = ImageDraw.Draw(board)
    rows = []
    def tile(image, column, row, label, cutout):
        image = image.convert('RGBA')
        if not cutout:
            image.putalpha(255)
        image = image.resize((300, 300), Image.Resampling.NEAREST)
        background = Image.new('RGBA', image.size)
        pixels = np.indices((300, 300)).sum(axis=0) // 16 % 2
        # A neutral checker makes real grate alpha visible, not a painted black hole.
        pattern = np.where(pixels[..., None] == 0, [72, 72, 72, 255], [112, 112, 112, 255]).astype('uint8')
        background = Image.fromarray(pattern, 'RGBA')
        background.alpha_composite(image)
        board.paste(background.convert('RGB'), (column * 320 + 10, row * 350 + 42))
        draw.text((column * 320 + 10, row * 350 + 14), label, fill='white')
    for i, family in enumerate(families):
        original_image = Image.open(references / (family + '.png')).convert('RGBA')
        original = np.asarray(original_image)
        tile(original_image, 0, i, 'Company Standard / ' + family, family == 'grate')
        for material in [r for r in inventory['materials'] if r['family'] == family]:
            albedo_path = textures / material['albedo']
            mask_path = textures / material['mask']
            assert hashlib.sha256(albedo_path.read_bytes()).hexdigest() == material['albedoSha256']
            assert hashlib.sha256(mask_path.read_bytes()).hexdigest() == material['maskSha256']
            albedo = np.asarray(Image.open(albedo_path).convert('RGBA'))
            mask = np.asarray(Image.open(mask_path).convert('RGBA'))
            assert albedo.shape == original.shape == mask.shape
            assert np.array_equal(albedo[:, :, 3], original[:, :, 3]), material['albedo'] + ' alpha changed'
            a = original[:, :, :3] @ np.array([.2126, .7152, .0722])
            b = albedo[:, :, :3] @ np.array([.2126, .7152, .0722])
            correlation = float(np.corrcoef(a.ravel(), b.ravel())[0, 1])
            assert correlation > .98, (material['albedo'], correlation)
            assert np.all(mask[:, :, 1:3] == 255)
            assert mask[:, :, 0].max() <= 115 and mask[:, :, 3].max() <= 97
            rows.append(dict(albedo=material['albedo'], dimensions=material['dimensions'],
                detailCorrelation=correlation, alphaIdentical=True,
                meanRgb=albedo[:, :, :3].mean(axis=(0, 1)).tolist(),
                maskRanges=[[int(mask[:, :, c].min()), int(mask[:, :, c].max())] for c in range(4)]))
            tile(Image.open(albedo_path), schemes.index(material['scheme']) + 1, i,
                 material['scheme'] + ' / ' + family, family == 'grate')
    draw.text((10, 1063), 'Exact vanilla pixel layout; original alpha; no replacement geometry or normals. Native scene lighting needs in-game review.', fill='white')
    board.save(evidence / 'paint-albedo-comparison.png')
    proof = dict(sourceMaps=rows)
    if len(sys.argv) > 4:
        import UnityPy
        from UnityPy.enums import TextureFormat
        bundle = Path(sys.argv[4])
        env = UnityPy.load(str(bundle))
        expected = {r['address'] for r in inventory['materials']}
        assert len(expected) == len(schemes) * len(families) == 21
        assert set(env.container) == expected, sorted(env.container)
        textures_in_bundle = [o.read() for o in env.objects if o.type.name == 'Texture2D']
        assert len(textures_in_bundle) == 42, len(textures_in_bundle)
        assert not any(o.type.name in ('Mesh', 'GameObject', 'AnimationClip') for o in env.objects)
        materials = []
        for address, pointer in sorted(env.container.items()):
            m = pointer.read()
            assert m.m_Shader.read().m_ParsedForm.m_Name == 'HDRP/Lit'
            maps = dict(m.m_SavedProperties.m_TexEnvs)
            floats = dict(m.m_SavedProperties.m_Floats)
            colours = dict(m.m_SavedProperties.m_Colors)
            assert maps['_BaseColorMap'].m_Texture.path_id and maps['_MaskMap'].m_Texture.path_id
            assert not maps['_NormalMap'].m_Texture.path_id
            assert all(getattr(colours['_BaseColor'], c) == 1 for c in 'rgba')
            stem = Path(address).stem
            assert maps['_BaseColorMap'].m_Texture.read().m_Name == stem + '-albedo'
            assert maps['_MaskMap'].m_Texture.read().m_Name == stem + '-mask'
            assert floats['_Metallic'] == floats['_Smoothness'] == 1
            assert floats['_AlphaCutoffEnable'] == (1 if stem.endswith('-grate') else 0)
            for prefix in ('_Metallic', '_AO', '_Smoothness'):
                assert floats[prefix + 'RemapMin'] == 0 and floats[prefix + 'RemapMax'] == 1
            keywords = m.m_ValidKeywords if hasattr(m, 'm_ValidKeywords') else m.m_ShaderKeywords.split()
            assert '_MASKMAP' in keywords
            materials.append(dict(address=address, shader='HDRP/Lit', keywords=keywords,
                maps={p: maps[p].m_Texture.read().m_Name for p in ('_BaseColorMap', '_MaskMap')}))
        texture_rows = []
        for t in textures_in_bundle:
            assert max(t.m_Width, t.m_Height) <= 512
            format_name = TextureFormat(t.m_TextureFormat).name
            assert format_name == ('RGBA32' if '-grate-' in t.m_Name else 'BC7')
            assert [t.m_Width, t.m_Height] == ([127, 256] if '-grate-' in t.m_Name else [512, 512])
            if t.m_Name.endswith('-grate-albedo'):
                source_alpha = np.asarray(Image.open(references / 'grate.png').convert('RGBA'))[:, :, 3]
                assert np.array_equal(np.asarray(t.image)[:, :, 3], source_alpha), t.m_Name + ' bundled cutout changed'
            assert not t.m_IsReadable and t.m_MipCount > 1
            assert t.m_ColorSpace == (1 if t.m_Name.endswith('-albedo') else 0)
            texture_rows.append(dict(name=t.m_Name, dimensions=[t.m_Width, t.m_Height],
                format=format_name, mipCount=t.m_MipCount, readable=t.m_IsReadable, colourSpace=t.m_ColorSpace,
                payloadBytes=len(t.image_data) + t.m_StreamData.size))
        asset_bundle = next(o.read() for o in env.objects if o.type.name == 'AssetBundle')
        assert asset_bundle.m_Name == inventory['bundle'] and not asset_bundle.m_Dependencies
        proof['bundle'] = dict(file=str(bundle), bytes=bundle.stat().st_size,
            sha256=hashlib.sha256(bundle.read_bytes()).hexdigest(), materials=materials, textures=texture_rows)
    (evidence / 'paint-proof.json').write_text(json.dumps(proof, indent=2) + '\n')
    print('SHIP_PAINT_PROOF_PASS', len(rows), 'source pairs', 'bundle verified' if 'bundle' in proof else 'sources only', flush=True)


if __name__ == '__main__':
    main()
