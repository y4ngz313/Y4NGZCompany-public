"""Capture the shipped theme bundle's Core HUD prefab-contract inputs offline (#1523).

Reads runtime-assets/y4ngz-ui-themes.bundle with UnityPy 1.25.0 and writes
tests/UiThemeBundleRegression/Fixtures/ui-themes-shipped.txt: the manifest verbatim, then one section per
manifest prefab with the node and animator records UiThemePrefabCapture.cs takes from a loaded prefab.
Component names are namespace-qualified runtime type names (what Type.FullName returns in Unity).

    py -3.12 tests/UiThemeBundleRegression/extract-shipped-fixture.py [--bundle <path>] [--output <path>]

Rerun it whenever a new theme bundle is promoted into runtime-assets/.
"""
from datetime import date
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path
import argparse

import UnityPy

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_BUNDLE = ROOT / "runtime-assets/y4ngz-ui-themes.bundle"
DEFAULT_OUTPUT = ROOT / "tests/UiThemeBundleRegression/Fixtures/ui-themes-shipped.txt"
UNITYPY_VERSION = "1.25.0"
MANIFEST_ADDRESS = "assets/y4ngzui/themes/shared/manifest.txt"
NULL_COMPONENT = "<null>"
FILL_NAMES = {0: "Horizontal", 1: "Vertical", 2: "Radial90", 3: "Radial180", 4: "Radial360"}
FORMAT = r"""
# The prefab sections mirror src/Y4NGZUI/Theme/UiThemePrefabCapture.cs: depth-first, root first, children in
# transform order; components in GameObject component order by namespace-qualified runtime type name.
#
# Format: UTF-8, LF, one record per line; blank lines and lines starting with '#' are ignored.
# A line starting with '[' opens a section; every other line belongs to the open section. Fields are TAB separated.
#   [manifest]                the manifest TextAsset (assets/y4ngzui/themes/shared/manifest.txt) verbatim,
#                             one '<theme>\t<kind>\t<address>' line per entry; join the lines with '\n'.
#   [prefab <address>]        one per manifest entry of kind 'prefab' (address as listed in the manifest),
#                             followed by node lines and animator lines, in capture order.
#   node     <path> <components> <font> <fillMethod> <fillOrigin> <ignoreLayout> <ignoreParentGroups> <active>
#   animator <path> <hasController> <params>
# node fields:
#   path                  child names joined by '/'; the root is the empty string (an empty first field).
#   components            comma-joined namespace-qualified runtime type names (Type.FullName) in component order
#                         (UnityEngine.RectTransform, UnityEngine.CanvasRenderer, UnityEngine.CanvasGroup, ...;
#                         MonoBehaviours by script namespace and class, e.g. UnityEngine.UI.Image,
#                         TMPro.TextMeshProUGUI); a missing script is the literal '<null>'.
#   font                  name of the TextMeshProUGUI's TMP_FontAsset, or '-' (no font).
#   fillMethod/fillOrigin Image fill method name and fillOrigin int when the Image type is Filled, else '-'.
#   ignoreLayout          'true'/'false' from LayoutElement.ignoreLayout, '-' without a LayoutElement.
#   ignoreParentGroups    'true'/'false' from CanvasGroup.ignoreParentGroups, '-' without a CanvasGroup.
#   active                'true'/'false', the GameObject's activeSelf (informational).
# animator fields (one line per node whose first Animator is found, the root included):
#   path                  as for node.
#   hasController         'true'/'false'.
#   params                '-' when hasController is false; otherwise comma-joined 'name:type' pairs in controller
#                         order, type = Unity AnimatorControllerParameterType int (Float=1, Int=3, Bool=4, Trigger=9);
#                         '()' when the controller declares no parameters.
""".strip("\n").split("\n")


def repo_relative(path):
    """Display path for the header: repo-relative when inside the repo, else the bare file name."""
    try:
        return path.resolve().relative_to(ROOT).as_posix()
    except ValueError:
        return path.name


def bool_text(value):
    return "true" if value else "false"


class Bundle:
    def __init__(self, path):
        env = UnityPy.load(str(path))
        assets = list(env.assets)
        assert len(assets) == 1, f"Expected one serialized asset file, found {len(assets)}"
        self.objects = {obj.path_id: obj for obj in env.objects}
        self.cache = {}
        bundle = next(obj.read_typetree() for obj in env.objects if obj.type.name == "AssetBundle")
        self.container = [(address, self.local_id(info["asset"])) for address, info in bundle["m_Container"]]
        self.addresses = {address for address, _ in self.container}

    def tree(self, pid):
        if pid not in self.cache:
            self.cache[pid] = self.objects[pid].read_typetree()
        return self.cache[pid]

    @staticmethod
    def local_id(pointer):
        if not pointer or pointer["m_PathID"] == 0:
            return None
        assert pointer["m_FileID"] == 0, f"Unexpected external contract reference: {pointer}"
        return pointer["m_PathID"]

    def asset_id(self, address, kind):
        found = [pid for name, pid in self.container if name == address and self.objects[pid].type.name == kind]
        assert len(found) == 1, f"{address}: expected one {kind}, found {len(found)}"
        return found[0]

    def type_full_name(self, pid, value):
        """The component's runtime Type.FullName: native types live in UnityEngine, MonoBehaviours take the
        namespace and class recorded on their MonoScript."""
        kind = self.objects[pid].type.name
        if kind != "MonoBehaviour":
            return f"UnityEngine.{kind}"
        script = self.local_id(value.get("m_Script"))
        if script is None:
            return NULL_COMPONENT
        mono_script = self.tree(script)
        namespace = mono_script["m_Namespace"]
        return f"{namespace}.{mono_script['m_ClassName']}" if namespace else mono_script["m_ClassName"]

    def component_records(self, go):
        result = []
        for entry in go["m_Component"]:
            pid = self.local_id(entry["component"])
            if pid is None:
                result.append((NULL_COMPONENT, {}))
                continue
            value = self.tree(pid)
            result.append((self.type_full_name(pid, value), value))
        return result

    def animator_line(self, path, animator):
        controller = self.local_id(animator["m_Controller"])
        if controller is None:
            return "\t".join(("animator", path, "false", "-"))
        value = self.tree(controller)
        names = dict(value["m_TOS"])
        parameters = value["m_Controller"]["m_Values"]["data"]["m_ValueArray"]
        pairs = [f"{names[param['m_ID']]}:{param['m_Type']}" for param in parameters]
        return "\t".join(("animator", path, "true", ",".join(pairs) if pairs else "()"))

    def prefab_section(self, address):
        lines = [f"[prefab {address}]"]
        animators = []

        def visit(pid, path):
            go = self.tree(pid)
            components = self.component_records(go)
            first = {}
            for kind, value in components:
                first.setdefault(kind, value)
            tmp = first.get("TMPro.TextMeshProUGUI")
            font = self.local_id(tmp["m_fontAsset"]) if tmp is not None else None
            image = first.get("UnityEngine.UI.Image")
            filled = image is not None and image["m_Type"] == 3
            layout = first.get("UnityEngine.UI.LayoutElement")
            group = first.get("UnityEngine.CanvasGroup")
            lines.append("\t".join((
                "node", path, ",".join(kind for kind, _ in components),
                self.tree(font)["m_Name"] if font is not None else "-",
                FILL_NAMES[image["m_FillMethod"]] if filled else "-",
                str(image["m_FillOrigin"]) if filled else "-",
                bool_text(layout["m_IgnoreLayout"]) if layout is not None else "-",
                bool_text(group["m_IgnoreParentGroups"]) if group is not None else "-",
                bool_text(go["m_IsActive"]),
            )))
            if "UnityEngine.Animator" in first:
                animators.append(self.animator_line(path, first["UnityEngine.Animator"]))
            transform = next(value for kind, value in components
                             if kind in ("UnityEngine.RectTransform", "UnityEngine.Transform"))
            for child in transform["m_Children"]:
                child_go = self.local_id(self.tree(self.local_id(child))["m_GameObject"])
                name = self.tree(child_go)["m_Name"]
                visit(child_go, f"{path}/{name}" if path else name)

        visit(self.asset_id(address, "GameObject"), "")
        return lines + animators


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n", 1)[0])
    parser.add_argument("--bundle", type=Path, default=DEFAULT_BUNDLE, help="theme bundle to read")
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT, help="fixture to write")
    args = parser.parse_args()

    installed = version("UnityPy")
    assert installed == UNITYPY_VERSION, f"UnityPy {UNITYPY_VERSION} required (installed: {installed})"
    bundle_sha = sha256(args.bundle.read_bytes()).hexdigest().upper()
    bundle = Bundle(args.bundle)

    manifest = bundle.tree(bundle.asset_id(MANIFEST_ADDRESS, "TextAsset"))["m_Script"]
    if isinstance(manifest, bytes):
        manifest = manifest.decode("utf-8")
    manifest = manifest.removeprefix("\ufeff").replace("\r\n", "\n")
    manifest_rows = [line.split("\t") for line in manifest.splitlines() if line and not line.startswith("#")]
    assert {row[2] for row in manifest_rows} == bundle.addresses - {MANIFEST_ADDRESS}, \
        "Manifest entries and bundle addresses disagree"
    prefab_addresses = [address for _, kind, address in manifest_rows if kind == "prefab"]

    output = [
        "# UI themes shipped-bundle fixture (#1523): capture of the shipped theme bundle, extracted offline;"
        " do not edit by hand.",
        "# Regenerate on promote: py -3.12 tests/UiThemeBundleRegression/extract-shipped-fixture.py",
        f"# source: {repo_relative(args.bundle)}",
        f"# sha256: {bundle_sha}",
        f"# unitypy: {installed}",
        f"# extracted: {date.today().isoformat()}",
    ] + FORMAT + ["[manifest]"] + manifest.rstrip("\n").split("\n")
    nodes = 0
    for address in prefab_addresses:
        section = bundle.prefab_section(address)
        nodes += sum(1 for line in section if line.startswith("node\t"))
        output.extend(section)

    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text("\n".join(output) + "\n", encoding="utf-8", newline="\n")
    print(f"{repo_relative(args.output)}: {len(prefab_addresses)} prefabs, {nodes} nodes, "
          f"{len(manifest_rows)} manifest rows from {repo_relative(args.bundle)} ({bundle_sha})")


if __name__ == "__main__":
    main()
