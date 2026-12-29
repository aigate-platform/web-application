"""Read-only comparison of the public OpenAPI, UI registry and original C-02 snapshot."""

import json
import zipfile
from pathlib import Path

import yaml


docs = Path(__file__).resolve().parents[2]
with zipfile.ZipFile(next((docs / "reference").glob("*микросервисы.zip"))) as archive:
    source = next(name for name in archive.namelist()
                  if name.endswith("/C-02_Backend_API/appendices/openapi/public-api.yaml"))
    original = yaml.safe_load(archive.read(source))

current = yaml.safe_load((docs / "api/public-api.yaml").read_bytes())
registry = json.loads((docs / "api/operations.json").read_bytes())
verbs = {"get", "post", "put", "patch", "delete", "head", "options", "trace"}


def operations(spec):
    return {(method.upper(), path): operation
            for path, group in spec["paths"].items()
            for method, operation in group.items() if method in verbs}


before, after = operations(original), operations(current)
print(f"C-02: {len(before)}, docs/api: {len(after)}")
for key in sorted(before.keys() | after.keys()):
    if before.get(key) != after.get(key):
        print("+" if key not in before else "-" if key not in after else "~", *key)
old, new = (spec["components"]["schemas"] for spec in (original, current))
print("Schema changes:", sorted(k for k in old.keys() | new.keys() if old.get(k) != new.get(k)))

rows = {(row["method"], row["path"]): row for row in registry}
if len(rows) != len(registry) or rows.keys() != after.keys():
    raise SystemExit(f"Duplicate or mismatched method/path in operations.json: {rows.keys() ^ after.keys()}")
for key, op in after.items():
    checks = {
        "operation_id": op["operationId"],
        "required_headers": sorted(p["name"] for p in op.get("parameters", [])
                                   if p.get("in") == "header" and p.get("required")),
        "response_codes": sorted(map(str, op["responses"])),
        "request_content_types": sorted(op.get("requestBody", {}).get("content", {})),
    }
    for field, expected in checks.items():
        value = rows[key][field]
        if (sorted(value) if isinstance(value, list) else value) != expected:
            raise SystemExit(f"Mismatch in operations.json: {key} {field}")
print("Public OpenAPI and operations.json match on the checked fields.")
