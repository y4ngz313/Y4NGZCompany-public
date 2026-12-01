"""Capture the shipped Security Drone assets' runtime-contract inputs offline (#1741 B2).

Reads runtime-assets/lethalcctv-fixtures.bundle with UnityPy 1.25.0 and writes
tests/CctvGameplayRegression/Fixtures/security-drone-shipped.txt: every container address (the production
short-name rule resolves against the whole bundle, so uniqueness needs all of them), then for the SecurityDrone and SecurityDroneBay prefabs every node (path relative to the
root, component type names), the Animator controller parameters, the Light flags, and the eleven AudioClips.
SecurityDroneBundleChecks.cs judges the fixture against the names the B2 code resolves.

    py -3.12 tests/CctvGameplayRegression/extract-security-drone-fixture.py [--bundle <path>] [--output <path>]

Rerun it whenever lethalcctv-fixtures.bundle is promoted into runtime-assets/.
"""
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path
import argparse
import posixpath

import UnityPy

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_BUNDLE = ROOT / "runtime-assets/lethalcctv-fixtures.bundle"
DEFAULT_OUTPUT = ROOT / "tests/CctvGameplayRegression/Fixtures/security-drone-shipped.txt"
UNITYPY_VERSION = "1.25.0"
PREFABS = ("SecurityDrone", "SecurityDroneBay")
CLIPS = ("drone_hover_loop", "drone_death", "drone_bay_open", "drone_bay_close",
         "drone_laser", "drone_charge", "drone_chirp_spotted", "drone_chirp_lost", "drone_chirp_hit",
         "drone_powerup", "drone_bay_launch")
NULL_COMPONENT = "<null>"
PARAM_TYPES = {1: "Float", 3: "Int", 4: "Bool", 9: "Trigger"}
FORMAT = r"""
# Format: UTF-8, LF, one record per line; blank lines and lines starting with '#' are ignored.
# A line starting with '[' opens a section; every other line belongs to the open section. Fields are TAB separated.
#   [containers]              one 'container <address> <assetType>' line per AssetBundle container entry, sorted
#                             (the address is the container path, lower-case, with extension).
#   [prefab <ShortName>]      one per prefab, followed by node, animator and light lines in capture order.
#   node     <path> <components> <active>
#   animator <path> <hasController> <params>
#   light    <path> <enabled>
#   [clips]                   one 'clip <ShortName> <channels> <frequency>' line per AudioClip.
# node fields:
#   path        child names joined by '/', relative to the prefab root; the root is the empty string.
#   components  comma-joined runtime type names (UnityEngine.<Type>; a MonoBehaviour takes its script's
#               namespace and class; a missing script is the literal '<null>'), in GameObject component order.
#   active      'true'/'false', the GameObject's activeSelf.
# animator fields (one line per node whose first Animator is found, the root included):
#   hasController 'true'/'false'; params '-' without a controller, '()' without parameters, else comma-joined
#   'name:Type' pairs in controller order, Type in Float, Int, Bool, Trigger.
#   states <path> <names>     follows its animator line when the controller has states: comma-joined state short
#   names in controller order (the names Animator.Play and Animator.StringToHash resolve on layer 0).
# light fields: 'enabled' is the Light component's own enabled flag ('true'/'false'), not the GameObject's.
""".strip("\n").split("\n")


def repo_relative(path):
    """Display path for the header: repo-relative when inside the repo, else the bare file name."""
    try:
        return path.resolve().relative_to(ROOT).as_posix()
    except ValueError:
        return path.name


def bool_text(value):
    return "true" if value else "false"


def short_name(address):
    """The production rule (CctvFixtureAddress.ShortNameOf): file name without extension."""
    return posixpath.splitext(posixpath.basename(address))[0]


class Bundle:
    def __init__(self, path):
        env = UnityPy.load(str(path))
        assert len(list(env.assets)) == 1, "Expected one serialized asset file"
        self.objects = {obj.path_id: obj for obj in env.objects}
        self.cache = {}
        bundle = next(obj.read_typetree() for obj in env.objects if obj.type.name == "AssetBundle")
        self.container = [(address, self.local_id(info["asset"])) for address, info in bundle["m_Container"]]

    def tree(self, pid):
        if pid not in self.cache:
            self.cache[pid] = self.objects[pid].read_typetree()
        return self.cache[pid]

    @staticmethod
    def local_id(pointer):
        if not pointer or pointer["m_PathID"] == 0:
            return None
        assert pointer["m_FileID"] == 0, f"Unexpected external reference: {pointer}"
        return pointer["m_PathID"]

    def asset_id(self, name, kind):
        found = [pid for address, pid in self.container
                 if short_name(address).lower() == name.lower() and self.objects[pid].type.name == kind]
        assert len(found) == 1, f"{name}: expected one {kind}, found {len(found)}"
        return found[0]

    def type_full_name(self, pid, value):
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

    def animator_lines(self, path, animator):
        controller = self.local_id(animator["m_Controller"])
        if controller is None:
            return ["\t".join(("animator", path, "false", "-"))]
        value = self.tree(controller)
        names = dict(value["m_TOS"])
        parameters = value["m_Controller"]["m_Values"]["data"]["m_ValueArray"]
        pairs = [f"{names[param['m_ID']]}:{PARAM_TYPES[param['m_Type']]}" for param in parameters]
        states = [names[state["data"]["m_NameID"]]
                  for machine in value["m_Controller"]["m_StateMachineArray"]
                  for state in machine["data"]["m_StateConstantArray"]]
        lines = ["\t".join(("animator", path, "true", ",".join(pairs) if pairs else "()"))]
        if states:
            lines.append("\t".join(("states", path, ",".join(states))))
        return lines

    def prefab_section(self, name):
        lines = [f"[prefab {name}]"]
        extras = []

        def visit(pid, path):
            go = self.tree(pid)
            components = self.component_records(go)
            first = {}
            for kind, value in components:
                first.setdefault(kind, value)
            lines.append("\t".join(("node", path, ",".join(kind for kind, _ in components),
                                    bool_text(go["m_IsActive"]))))
            if "UnityEngine.Animator" in first:
                extras.extend(self.animator_lines(path, first["UnityEngine.Animator"]))
            if "UnityEngine.Light" in first:
                extras.append("\t".join(("light", path, bool_text(first["UnityEngine.Light"]["m_Enabled"]))))
            transform = next(value for kind, value in components if kind == "UnityEngine.Transform")
            for child in transform["m_Children"]:
                child_go = self.local_id(self.tree(self.local_id(child))["m_GameObject"])
                child_name = self.tree(child_go)["m_Name"]
                visit(child_go, f"{path}/{child_name}" if path else child_name)

        visit(self.asset_id(name, "GameObject"), "")
        return lines + extras

    def clip_line(self, name):
        clip = self.tree(self.asset_id(name, "AudioClip"))
        return "\t".join(("clip", name, str(clip["m_Channels"]), str(clip["m_Frequency"])))


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n", 1)[0])
    parser.add_argument("--bundle", type=Path, default=DEFAULT_BUNDLE, help="fixtures bundle to read")
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT, help="fixture to write")
    args = parser.parse_args()

    installed = version("UnityPy")
    assert installed == UNITYPY_VERSION, f"UnityPy {UNITYPY_VERSION} required (installed: {installed})"
    bundle_sha = sha256(args.bundle.read_bytes()).hexdigest().upper()
    bundle = Bundle(args.bundle)

    output = [
        "# Security Drone shipped-bundle fixture (#1741 B2): capture of the shipped drone assets, extracted offline;"
        " do not edit by hand.",
        "# Regenerate on promote: py -3.12 tests/CctvGameplayRegression/extract-security-drone-fixture.py",
        f"# source: {repo_relative(args.bundle)}",
        f"# sha256: {bundle_sha}",
        f"# unitypy: {installed}",
    ] + FORMAT + ["[containers]"]
    addresses = sorted(bundle.container)
    for address, pid in addresses:
        output.append("\t".join(("container", address, bundle.objects[pid].type.name)))
    nodes = 0
    for name in PREFABS:
        section = bundle.prefab_section(name)
        nodes += sum(1 for line in section if line.startswith("node\t"))
        output.extend(section)
    output.append("[clips]")
    output.extend(bundle.clip_line(name) for name in CLIPS)

    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text("\n".join(output) + "\n", encoding="utf-8", newline="\n")
    print(f"{repo_relative(args.output)}: {len(addresses)} containers, {len(PREFABS)} prefabs, {nodes} nodes, "
          f"{len(CLIPS)} clips from {repo_relative(args.bundle)} ({bundle_sha})")


if __name__ == "__main__":
    main()
