"""Read the vanilla AnimatedObjectTrigger, InteractTrigger and DoorLock fields of modded interior prefabs; read-only.

The ModdedDoors group loads the REAL prefabs from the installed interior bundles, but this editor fixture cannot bind
their Assembly-CSharp scripts: the bundles name the assembly 'Assembly-CSharp', the user-script assembly the fixture
project never builds (the game's copy is a plugin here), so those components load as missing scripts. This reads each
one's serialized fields from the same bundle with UnityPy and writes them for ModdedDoorChecks.cs, which puts them
back on the fixture bridges (FixtureAnimatedTrigger, FixtureInteractTrigger), and each DoorLock's door fields for
DoorSawSurveyChecks.cs, which puts them on the DoorLock bridge (FixtureDoor). Nothing is copied into the project.

py -3 ExtractModdedDoorControls.py <out.txt> <bundle> <root> [<bundle> <root> ...]

One tab-separated record per line. A path is the child indices from the root joined by '/' (the root is ''); a
reference is '<path>|<GameObject, a Unity class or a script class>|<ordinal among that type on its GameObject>'.
  root       <root name>  <bundle>
  network    <path>  <GameObject names joined by '/'>   (a GameObject carrying a NetworkObject, the authored identity)
  doorlock   <path>  <ordinal>  <GameObject names joined by '/'>  <canBeLocked 0|1>  <doorTrigger>  <doorTriggerB>  <twinDoor>
             (a DoorLock; each of its door fields a reference, '-' for none, '?' for one that leaves the prefab)
  component  <path>  <class>  <ordinal>  <enabled 0|1>  <GameObject names joined by '/'>
  value      <field>  bool|int|float|string|ref|none  <value>
  call       <event>  <target reference or ->  <target assembly type>  <method>  <mode>  <call state>
             <object argument reference or ->  <object argument type>  <int>  <float>  <string>  <bool 0|1>
  skipped    <field>  <why>
"""
import sys
import UnityPy

CLASSES = ("AnimatedObjectTrigger", "InteractTrigger")
HEADER = {"m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset", "m_GameObject",
          "m_Enabled", "m_Script", "m_Name", "m_EditorHideFlags", "m_EditorClassIdentifier"}


def text(value):
    return str(value).replace("\\", "\\\\").replace("\t", "\\t").replace("\r", "\\r").replace("\n", "\\n")


def is_pointer(value):
    return isinstance(value, dict) and set(value) == {"m_FileID", "m_PathID"}


def extract(env, bundle, root_name, out):
    objects = {(o.assets_file.name, o.path_id): o for o in env.objects}
    transforms, game_objects = {}, {}
    for key, o in objects.items():
        if o.type.name in ("Transform", "RectTransform"):
            transforms[key] = o.read_typetree()
        elif o.type.name == "GameObject":
            game_objects[key] = o.read_typetree()

    def game_object_of(key):
        return (key[0], transforms[key]["m_GameObject"]["m_PathID"])

    roots = [k for k in transforms if transforms[k]["m_Father"]["m_PathID"] == 0
             and game_objects.get(game_object_of(k), {}).get("m_Name") == root_name]
    if len(roots) != 1:
        raise SystemExit(f"{bundle}: {len(roots)} prefab roots named {root_name!r}, expected 1")

    scripts = {}

    def script_class(file, pointer):
        key = (file, pointer["m_FileID"], pointer["m_PathID"])
        if key not in scripts:
            o = objects.get((file, pointer["m_PathID"])) if pointer["m_FileID"] == 0 else None
            if o is None and pointer["m_FileID"] > 0:
                name = next(v.assets_file for k, v in objects.items() if k[0] == file).externals[pointer["m_FileID"] - 1].name
                name = name.lower().split("/")[-1]
                o = next((v for k, v in objects.items() if k[0].lower() == name and k[1] == pointer["m_PathID"]), None)
            scripts[key] = o.read_typetree()["m_ClassName"] if o is not None else "?"
        return scripts[key]

    # Every GameObject and component under the root: its path, type and ordinal, so a reference resolves on the instance.
    where, records, networks, locks = {}, [], [], []

    def walk(key, path, names):
        go_key = game_object_of(key)
        go = game_objects[go_key]
        where[go_key] = (path, "GameObject", 0)
        seen = {}
        for entry in go["m_Component"]:
            pointer = entry["component"]
            component_key = (key[0], pointer["m_PathID"])
            o = objects.get(component_key) if pointer["m_FileID"] == 0 else None
            if o is None:
                continue
            kind = o.type.name
            data = None
            if kind == "MonoBehaviour":
                data = o.read_typetree()
                kind = script_class(key[0], data["m_Script"])
            ordinal = seen.get(kind, 0)
            seen[kind] = ordinal + 1
            where[component_key] = (path, kind, ordinal)
            if kind in CLASSES:
                records.append((path, kind, ordinal, data, names))
            elif kind == "DoorLock":
                locks.append((path, ordinal, data, names))
            elif kind == "NetworkObject":
                networks.append((path, names))
        for index, child in enumerate(transforms[key]["m_Children"]):
            child_key = (key[0], child["m_PathID"])
            if child_key in transforms:
                child_name = game_objects[game_object_of(child_key)]["m_Name"]
                walk(child_key, f"{path}/{index}" if path else str(index), f"{names}/{child_name}")

    root = roots[0]
    walk(root, "", root_name)

    def reference(file, pointer):
        if pointer["m_PathID"] == 0:
            return "-"
        found = where.get((file, pointer["m_PathID"])) if pointer["m_FileID"] == 0 else None
        return None if found is None else f"{found[0]}|{found[1]}|{found[2]}"

    out.write(f"root\t{text(root_name)}\t{text(bundle)}\n")
    for path, names in networks:
        out.write(f"network\t{path}\t{text(names)}\n")
    file = root[0]
    for path, ordinal, data, names in locks:
        door_fields = [reference(file, data.get(field) or {"m_FileID": 0, "m_PathID": 0}) or "?"
                       for field in ("doorTrigger", "doorTriggerB", "twinDoor")]
        out.write("\t".join(["doorlock", path, str(ordinal), text(names), "1" if data.get("canBeLocked", 1) else "0"]
                            + door_fields) + "\n")
    for path, kind, ordinal, data, names in records:
        out.write(f"component\t{path}\t{kind}\t{ordinal}\t{1 if data.get('m_Enabled', 1) else 0}\t{text(names)}\n")
        for field, value in data.items():
            if field in HEADER:
                continue
            if isinstance(value, bool):
                out.write(f"value\t{field}\tbool\t{1 if value else 0}\n")
            elif isinstance(value, int):
                out.write(f"value\t{field}\tint\t{value}\n")
            elif isinstance(value, float):
                out.write(f"value\t{field}\tfloat\t{value!r}\n")
            elif isinstance(value, str):
                out.write(f"value\t{field}\tstring\t{text(value)}\n")
            elif is_pointer(value):
                ref = reference(file, value)
                if ref is None:
                    out.write(f"skipped\t{field}\tthe reference leaves the prefab\n")
                elif ref == "-":
                    out.write(f"value\t{field}\tnone\t-\n")
                else:
                    out.write(f"value\t{field}\tref\t{ref}\n")
            elif isinstance(value, dict) and isinstance(value.get("m_PersistentCalls"), dict):
                for call in value["m_PersistentCalls"].get("m_Calls", []):
                    arguments = call.get("m_Arguments", {})
                    target = reference(file, call["m_Target"]) or "?"
                    argument = reference(file, arguments.get("m_ObjectArgument", {"m_FileID": 0, "m_PathID": 0})) or "?"
                    out.write("\t".join(["call", field, target, text(call.get("m_TargetAssemblyTypeName", "")),
                                         text(call.get("m_MethodName", "")), str(call.get("m_Mode", 1)),
                                         str(call.get("m_CallState", 2)), argument,
                                         text(arguments.get("m_ObjectArgumentAssemblyTypeName", "")),
                                         str(arguments.get("m_IntArgument", 0)), repr(float(arguments.get("m_FloatArgument", 0.0))),
                                         text(arguments.get("m_StringArgument", "")),
                                         "1" if arguments.get("m_BoolArgument", False) else "0"]) + "\n")
            else:
                out.write(f"skipped\t{field}\t{type(value).__name__}\n")
    return len(records)


def main():
    if len(sys.argv) < 4 or len(sys.argv) % 2 != 0:
        raise SystemExit("usage: ExtractModdedDoorControls.py <out.txt> <bundle> <root> [<bundle> <root> ...]")
    pairs = list(zip(sys.argv[2::2], sys.argv[3::2]))
    loaded = {}
    with open(sys.argv[1], "w", encoding="utf-8", newline="\n") as out:
        for bundle, root in pairs:
            if bundle not in loaded:
                loaded[bundle] = UnityPy.load(bundle)
            count = extract(loaded[bundle], bundle, root, out)
            print(f"ExtractModdedDoorControls: {root}: {count} trigger components from {bundle}")


if __name__ == "__main__":
    main()
