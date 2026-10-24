"""Read-only FBX metadata check; no Autodesk/Blender install required."""
import collections
import hashlib
import json
from pathlib import Path
import struct
import sys


def inspect(path):
    data = Path(path).read_bytes()
    if not data.startswith(b"Kaydara FBX Binary"):
        raise ValueError("Expected binary FBX")
    version = struct.unpack_from("<I", data, 23)[0]
    wide = version >= 7500
    header = "<QQQ" if wide else "<III"
    header_size = 24 if wide else 12
    null_size = 25 if wide else 13

    def node(position):
        end, count, _ = struct.unpack_from(header, data, position)
        if end == 0:
            return None, position + null_size
        size = data[position + header_size]
        name = data[position + header_size + 1:position + header_size + 1 + size].decode("utf8", "replace")
        position += header_size + 1 + size
        properties = []
        for _ in range(count):
            kind = chr(data[position])
            position += 1
            fmt = {"Y": "<h", "C": "<?", "I": "<i", "F": "<f", "D": "<d", "L": "<q"}.get(kind)
            if fmt:
                properties.append(struct.unpack_from(fmt, data, position)[0])
                position += struct.calcsize(fmt)
            elif kind in "SR":
                length = struct.unpack_from("<I", data, position)[0]
                position += 4
                properties.append(data[position:position + length].decode("utf8", "replace") if kind == "S" else {"bytes": length})
                position += length
            elif kind in "fdlibc":
                length, encoding, byte_count = struct.unpack_from("<III", data, position)
                position += 12
                properties.append({"array": kind, "count": length, "encoding": encoding})
                position += byte_count
            else:
                raise ValueError((name, kind, position))
        children = []
        while position < end - null_size:
            child, position = node(position)
            if child is None:
                break
            children.append(child)
        return {"name": name, "properties": properties, "children": children}, end

    roots = []
    position = 27
    while position < len(data) - null_size:
        item, position = node(position)
        if item is None:
            break
        roots.append(item)
    objects = next(item for item in roots if item["name"] == "Objects")["children"]
    counts = collections.Counter((item["name"], str(item["properties"][2]) if len(item["properties"]) > 2 else "") for item in objects)
    bones = sorted(item["properties"][1].split("\x00")[0] for item in objects if item["name"] == "Model" and item["properties"][2] == "LimbNode")
    animations = []
    for item in objects:
        if item["name"] != "AnimationStack":
            continue
        properties = next((child["children"] for child in item["children"] if child["name"] == "Properties70"), [])
        timing = {prop["properties"][0]: prop["properties"][-1] for prop in properties if prop["name"] == "P"}
        animations.append({"name": item["properties"][1].split("\x00")[0], "seconds": (timing.get("LocalStop", 0) - timing.get("LocalStart", 0)) / 46186158000})
    return {
        "file": str(Path(path).resolve()), "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest(), "fbxVersion": version,
        "objects": {name + ":" + kind: count for (name, kind), count in counts.items()},
        "boneCount": len(bones), "boneNamesSha256": hashlib.sha256("\n".join(bones).encode()).hexdigest(), "animations": animations
    }


if __name__ == "__main__":
    print(json.dumps([inspect(path) for path in sys.argv[1:]], ensure_ascii=False, indent=2))
