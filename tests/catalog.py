"""Install a package and exercise the real Jellyfin plugin updater on loopback."""
from functools import partial
import hashlib
from http.server import SimpleHTTPRequestHandler
from socketserver import ThreadingTCPServer
import json
from pathlib import Path
import shutil
import tempfile
import threading
import time
from urllib.error import URLError
from urllib.parse import quote
import zipfile

from e2e import add_library, call, cases, configure, dll, generate, running, startup

release = Path("artifacts/release")
package, = json.loads((release / "manifest.json").read_text())
guid = package["guid"]
name = package["name"]
latest = package["versions"][0]
previous = "2.5.0.0"


def restart_check(version):
    for _ in range(120):
        try:
            plugins = call("/Plugins")
            break
        except (URLError, TimeoutError):
            time.sleep(.5)
    else:
        raise TimeoutError("Jellyfin did not restart")
    matching = [p for p in plugins if p["Id"].replace("-", "") == guid.replace("-", "") and p["Status"] == "Active"]
    assert len(matching) == 1 and matching[0]["Version"] == version, matching
    assert matching[0]["Name"] == name, matching
    print("Active after restart", name, version, flush=True)


def repository(url):
    call("/Repositories", [{"Name": "CUE", "Url": url, "Enabled": True}])
    found, = [p for p in call("/Packages") if p["name"] == name]
    return found["versions"][0]["version"]


def install():
    call("/Packages/Installed/" + quote(name) + "?assemblyGuid=" + guid, {})


def tracks():
    for i in range(60):
        if i == 4:
            call("/Library/Refresh", {})
        rows = call("/Items?Recursive=true&IncludeItemTypes=Audio")["Items"]
        if len(rows) == 2:
            return {r["Name"]: r["Id"] for r in rows}
        time.sleep(1)
    raise AssertionError(rows)


def play(uid):
    data = call(f"/Audio/{uid}/stream?static=true", raw=True)
    assert len(data) > 2000 and data[:1] == b"\xff", (len(data), data[:12])


def exercise(root, url):
    configure(root)
    with running(root):
        startup()
        assert repository(url) == previous
        install()
    config = "/Plugins/" + guid + "/Configuration"
    with running(root):
        restart_check(previous)
        settings = call(config)
        settings["TokenLifetimeMinutes"] = 345
        call(config, settings)
        generate(root / "music/Signal Lab/Variable", *cases[2])
        add_library(root)
        ids = tracks()
        assert set(ids) == {"Variable 1", "Variable 2"}, ids
        play(ids["Variable 1"])
        assert repository(url.replace("previous.json", "manifest.json")) == latest["version"]
        tasks = [t for t in call("/ScheduledTasks") if t["Key"] == "PluginUpdates"]
        assert len(tasks) == 1, [t["Key"] for t in call("/ScheduledTasks")]
        task = tasks[0]
        call("/ScheduledTasks/Running/" + task["Id"], {})
        for _ in range(120):
            time.sleep(.5)
            state = call("/ScheduledTasks/" + task["Id"])
            if state["State"] == "Idle" and state.get("LastExecutionResult") != task.get("LastExecutionResult"):
                break
        assert state["State"] == "Idle" and state["LastExecutionResult"]["Status"] == "Completed", state
    with running(root):
        restart_check(latest["version"])
        assert call(config)["TokenLifetimeMinutes"] == 345
        assert call("/CueSheets/Rebuild", {})["Failed"] == 0
        assert tracks() == ids
        play(ids["Variable 2"])
        print("Catalog install, scheduled upgrade, settings, IDs and playback passed", flush=True)


def serve(root):
    web = root / "web"
    web.mkdir()
    with ThreadingTCPServer(("127.0.0.1", 0), partial(SimpleHTTPRequestHandler, directory=web)) as http:
        host = f"http://127.0.0.1:{http.server_address[1]}/"
        archive = Path(latest["sourceUrl"]).name
        shutil.copy(release / archive, web)
        shutil.copy("assets/cue.png", web)
        base = dict(package, imageUrl=host+"cue.png")
        current = dict(latest, sourceUrl=host+archive)
        old_zip = web / "previous.zip"
        with zipfile.ZipFile(old_zip, "w") as z:
            z.write(Path("artifacts/previous") / dll.name, dll.name)
        old = dict(current, version=previous, sourceUrl=host+old_zip.name,
                   checksum=hashlib.md5(old_zip.read_bytes(), usedforsecurity=False).hexdigest())
        (web / "previous.json").write_text(json.dumps([dict(base, versions=[old])]))
        (web / "manifest.json").write_text(json.dumps([dict(base, versions=[current, old])]))
        threading.Thread(target=http.serve_forever, daemon=True).start()
        try:
            exercise(root, host+"previous.json")
        finally:
            http.shutdown()


if __name__ == "__main__":
    with tempfile.TemporaryDirectory(dir=Path.cwd()) as tmp:
        serve(Path(tmp).resolve())
