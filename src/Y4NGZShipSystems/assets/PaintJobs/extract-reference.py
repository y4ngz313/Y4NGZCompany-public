"""Extract immutable paint references from an installed game (never ship originals).
py -3.12 extract-reference.py GAME_DATA ARTIFACT_REFERENCE_DIRECTORY
Requires UnityPy 1.25.0 and Pillow. Inputs are validated, not name-guessed.
"""
import hashlib
import json
from pathlib import Path
import sys
import UnityPy

SOURCES = {
    'vinyl': ('sharedassets3.assets', 778, 'TexturesCom_FloorVinyl_512_roughness', (512, 512)),
    'metal': ('sharedassets1.assets', 654, 'TexturesCom_Metal_GalvanizedSteel_Old_512_albedo', (512, 512)),
    'grate': ('sharedassets1.assets', 707, 'MetalGrate 3', (127, 256)),
}


def main():
    data, out = map(Path, sys.argv[1:])
    out.mkdir(parents=True, exist_ok=True)
    files = {}
    rows = []
    for family, (file, path_id, name, size) in SOURCES.items():
        if file not in files:
            files[file] = UnityPy.load(str(data / file))
        obj = next(o for o in files[file].objects
                   if o.type.name == 'Texture2D' and o.path_id == path_id
                   and o.assets_file.name == file)
        texture = obj.read()
        assert texture.m_Name == name, (texture.m_Name, name)
        assert (texture.m_Width, texture.m_Height) == size
        image = texture.image.convert('RGBA')
        destination = out / (family + '.png')
        image.save(destination)
        rows.append(dict(family=family, file=file, pathId=path_id, name=name,
                         dimensions=size, sha256=hashlib.sha256(destination.read_bytes()).hexdigest(),
                         alphaExtrema=image.getchannel('A').getextrema()))
    (out / 'reference.json').write_text(json.dumps(dict(unityPy=UnityPy.__version__, sources=rows), indent=2))
    print('SHIP_PAINT_REFERENCE_PASS', json.dumps(rows), flush=True)


if __name__ == '__main__':
    main()
