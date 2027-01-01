"""Package the tested DLL and prepare a Jellyfin catalog update without publishing it."""
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import re
import subprocess
import zipfile

repo = "ssalonen/jellyfin-plugin-cue"
out = Path("artifacts/release")
out.mkdir(parents=True, exist_ok=True)
metadata = json.loads(subprocess.check_output([
    "ruby", "-ryaml", "-rjson", "-e", 'puts YAML.safe_load(File.read("build.yaml")).to_json'
]))
version = metadata["version"]
if not re.fullmatch(r"[0-9]+(?:\.[0-9]+){3}", version):
    raise ValueError("Expected a four-part release version")
tag = "v" + version
archive = out / f"Jellyfin-CUE-{version}.zip"
dll = Path("Jellyfin.Plugin.Cue/bin/Release/net10.0/Jellyfin.Plugin.Cue.dll")
with zipfile.ZipFile(archive, "w") as package:
    # Fixed timestamps keep the archive stable for a given DLL.
    package.writestr(zipfile.ZipInfo(dll.name), dll.read_bytes(), zipfile.ZIP_DEFLATED)
data = archive.read_bytes()
(out / (archive.name + ".sha256")).write_text(f"{hashlib.sha256(data).hexdigest()}  {archive.name}\n")
entry = {k: metadata[k].strip() for k in ("category", "guid", "name", "description", "owner", "overview")}
entry["imageUrl"] = f"https://raw.githubusercontent.com/{repo}/{tag}/assets/cue.png"
previous = []
catalog = Path("manifest.json")
if catalog.exists():
    old, = json.loads(catalog.read_text())
    if old["guid"] != entry["guid"]:
        raise ValueError("Unexpected change in plugin identity")
    previous = old["versions"]
    if tuple(map(int, previous[0]["version"].split("."))) > tuple(map(int, version.split("."))):
        raise ValueError("Refusing to downgrade the catalog")
notes = metadata["changelog"].strip()
entry["versions"] = [{
    "version": version,
    "changelog": notes,
    "targetAbi": metadata["targetAbi"],
    "sourceUrl": f"https://github.com/{repo}/releases/download/{tag}/{archive.name}",
    "checksum": hashlib.md5(data, usedforsecurity=False).hexdigest(),  # Jellyfin package format
    "timestamp": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
}] + [v for v in previous if v["version"] != version]
(out / "manifest.json").write_text(json.dumps([entry], ensure_ascii=False, indent=2) + "\n")
(out / "notes.md").write_text(f"""{notes}

### Install from Jellyfin

Add this repository under **Dashboard → Plugins → Repositories**, then install **{entry['name']}** from the catalog and restart Jellyfin.

`https://raw.githubusercontent.com/{repo}/main/manifest.json`

If migrating from the original CUE plugin or this fork through 2.5.0.0, [follow the one-time migration steps](https://github.com/{repo}#migration) first. Never run both plugins together.
""")
