"""Capture the shipped visor bundle's object table offline (#1789 W4-C, W5-A).

Reads runtime-assets/y4ngz-ui-visor.bundle with UnityPy 1.25.0 and writes
tests/UiVisorBundleRegression/Fixtures/ui-visor-shipped.txt: a header (bundle SHA-256, UnityPy version),
then one tab-separated row per container address, sorted:
    <address> <width> <height> <wrap> <filter> <format> <mips> <colour space>
wrap is Repeat or Clamp when U and V agree (else U/V); colour space is sRGB or Linear (m_ColorSpace 1 / 0).
A Shader row is `<address> Shader <parsed shader name>` (m_ParsedForm.m_Name); any other object is `<address> <type>`.

    py -3.12 tests/UiVisorBundleRegression/extract-shipped-fixture.py [--bundle <path>] [--output <path>]

Rerun it whenever a new visor bundle is promoted into runtime-assets/. The output is deterministic.
"""
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path
import argparse

import UnityPy
from UnityPy.enums import TextureFormat

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_BUNDLE = ROOT / "runtime-assets/y4ngz-ui-visor.bundle"
DEFAULT_OUTPUT = ROOT / "tests/UiVisorBundleRegression/Fixtures/ui-visor-shipped.txt"
UNITYPY_VERSION = "1.25.0"
WRAP = {0: "Repeat", 1: "Clamp", 2: "Mirror", 3: "MirrorOnce"}
FILTER = {0: "Point", 1: "Bilinear", 2: "Trilinear"}


def format_name(value):
    """UnityPy may hand back the enum or a bare int; the fixture always records the enum name (BC7, BC5, BC4)."""
    return TextureFormat(int(value)).name


def rows(bundle_path):
    env = UnityPy.load(str(bundle_path))
    out = []
    for address, ref in env.container.items():
        obj = ref.deref() if hasattr(ref, "deref") else ref
        if obj.type.name == "Shader":
            out.append(f"{address}\tShader\t{obj.read().m_ParsedForm.m_Name}")
            continue
        if obj.type.name != "Texture2D":
            out.append(f"{address}\t{obj.type.name}")
            continue
        tex = obj.read()
        settings = tex.m_TextureSettings
        wu, wv = WRAP[int(settings.m_WrapU)], WRAP[int(settings.m_WrapV)]
        wrap = wu if wu == wv else f"{wu}/{wv}"
        colour = {1: "sRGB", 0: "Linear"}.get(int(tex.m_ColorSpace), str(tex.m_ColorSpace))
        out.append("\t".join([address, str(tex.m_Width), str(tex.m_Height), wrap, FILTER[int(settings.m_FilterMode)],
                              format_name(tex.m_TextureFormat), str(tex.m_MipCount), colour]))
    return sorted(out)


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n", 1)[0])
    parser.add_argument("--bundle", type=Path, default=DEFAULT_BUNDLE)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    args = parser.parse_args()
    if version("UnityPy") != UNITYPY_VERSION:
        raise SystemExit(f"UnityPy {UNITYPY_VERSION} required, found {version('UnityPy')}")
    bundle_sha = sha256(args.bundle.read_bytes()).hexdigest()
    lines = [
        "# y4ngz-ui-visor.bundle offline capture (#1789 W4-C); regenerate with extract-shipped-fixture.py on promote.",
        f"# bundle-sha256 {bundle_sha}",
        f"# unitypy {UNITYPY_VERSION}",
        "# address\twidth\theight\twrap\tfilter\tformat\tmips\tcolourspace",
    ] + rows(args.bundle)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    print(f"Wrote {args.output} with {len(lines) - 4} rows from {args.bundle.name} ({bundle_sha})")


if __name__ == "__main__":
    main()
