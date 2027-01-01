"""Start a disposable Jellyfin instance and verify tracks using generated test signals."""
import array
import json
import os
from pathlib import Path
import secrets
import shutil
import socket
import subprocess
import tempfile
import time
from urllib.request import Request, urlopen
from urllib.error import URLError

ffmpeg = os.path.abspath(shutil.which(os.environ.get("FFMPEG", "ffmpeg")))
server = os.path.abspath(shutil.which(os.environ.get("JELLYFIN", "jellyfin")))
dll = Path("Jellyfin.Plugin.Cue/bin/Release/net10.0/Jellyfin.Plugin.Cue.dll")
assert ffmpeg and server and dll.exists()
auth = 'MediaBrowser Client="CUE Test", Device="CI", DeviceId="cue-ci", Version="1"'

def call(path, body=None, raw=False, headers=None):
    req = Request(base + path, None if body is None else json.dumps(body).encode(),
                  {"Authorization": auth, "Content-Type": "application/json", **(headers or {})})
    with urlopen(req, timeout=30) as resp:
        data = resp.read()
        return data if raw else json.loads(data) if data else None

def generate(folder, name, args):
    folder.mkdir(parents=True)
    subprocess.run([ffmpeg, "-v", "error", "-f", "lavfi", "-i",
                    "anoisesrc=color=pink:sample_rate=44100:duration=5:seed=9",
                    "-ac", "2", "-c:a", "libmp3lame", *args, str(folder / "mix.mp3")], check=True)
    (folder / "mix.cue").write_text(f'''PERFORMER "Signal Lab"
TITLE "{name}"
FILE "mix.mp3" MP3
  TRACK 01 AUDIO
    TITLE "{name} First"
    INDEX 01 00:00:00
  TRACK 02 AUDIO
    TITLE "{name} Second"
    INDEX 01 00:02:00
''')

def pcm(data):
    return subprocess.check_output([ffmpeg, "-v", "error", "-i", "pipe:0",
                                    "-f", "s16le", "pipe:1"], input=data)

def verify(root):
    global auth
    for _ in range(120):
        try:
            if call("/Startup/Configuration") is not None:
                break
        except (URLError, TimeoutError) as error:
            if _ == 60:
                print(error, flush=True)
            if proc.poll() is not None:
                raise RuntimeError("Server exited")
            time.sleep(.5)
    else:
        raise RuntimeError("Server did not start")
    print("Server ready", flush=True)
    password = secrets.token_urlsafe(24)
    call("/Startup/Configuration", dict(UICulture="en-US", MetadataCountryCode="US",
                                        PreferredMetadataLanguage="en"))
    call("/Startup/User")
    call("/Startup/User", dict(Name="tester", Password=password))
    call("/Startup/Complete", {})
    login = call("/Users/AuthenticateByName", dict(Username="tester", Pw=password))
    auth += ', Token="' + login["AccessToken"] + '"'
    call("/Library/VirtualFolders?name=Audio&collectionType=music&refreshLibrary=true",
         {"LibraryOptions": {"PathInfos": [{"Path": str(root / "music")}],
                             "EnableRealtimeMonitor": False, "EnableInternetProviders": False,
                             "TypeOptions": [{"Type": kind, "MetadataFetchers": [], "ImageFetchers": []}
                                             for kind in ("MusicArtist", "MusicAlbum", "Audio")]}})
    def items():
        return call("/Items?Recursive=true&IncludeItemTypes=Audio&Fields=Path,MediaSources")["Items"]
    for _ in range(90):
        if _ == 4:
            call("/Library/Refresh", {})
        tracks = items()
        if len(tracks) == 6:
            break
        time.sleep(1)
    print("Library", [(t["Name"], t.get("Container")) for t in tracks], flush=True)
    assert len(tracks) == 6
    ids = {t["Name"]: t["Id"] for t in tracks}
    assert call("/CueSheets/Rebuild", {})["Failed"] == 0
    assert ids == {t["Name"]: t["Id"] for t in items()}
    for name in ("Independent", "Continuous", "Variable"):
        source = (root / "music" / "Signal Lab" / name / "mix.mp3").read_bytes()
        chunks = []
        for part in ("First", "Second"):
            uid = ids[name + " " + part]
            info = call("/Items/" + uid + "/PlaybackInfo?UserId=" + login["User"]["Id"])
            media = next(m for m in info["MediaSources"] if "/CueSlice/" in m.get("Path", ""))
            assert media["Container"] == ("mp3" if name == "Independent" else "flac")
            path = "/CueSlice/" + media["Path"].split("/CueSlice/")[1]
            data = call(path, raw=True)
            streamed = call(f"/Audio/{uid}/stream?static=true&mediaSourceId={media['Id']}", raw=True)
            assert streamed == data, (len(streamed), len(data))
            assert call(path, raw=True, headers={"Range": "bytes=17-120"}) == data[17:121]
            assert len(pcm(data)) > 44100 * 4
            chunks.append(data)
            print(name, part, media["Container"], len(data), flush=True)
        if name == "Independent":
            assert b"".join(chunks) == source[source.index(b"\xff\xfb"):]
        else:
            assert len(pcm(chunks[0])) == 2 * 44100 * 4
            reference = subprocess.check_output([ffmpeg, "-v", "error", "-i",
                str(root / "music" / "Signal Lab" / name / "mix.mp3"), "-f", "s16le", "pipe:1"])
            decoded = b"".join(map(pcm, chunks))
            assert len(decoded) == len(reference), (len(decoded), len(reference))
            assert max(abs(a-b) for a,b in zip(array.array("h", reference), array.array("h", decoded))) <= 1

with tempfile.TemporaryDirectory(dir=Path.cwd()) as tmp:
    root = Path(tmp).resolve()
    plugins = root / "data/plugins/Cue"
    plugins.mkdir(parents=True)
    shutil.copy(dll, plugins)
    music = root / "music/Signal Lab"
    generate(music / "Independent", "Independent", ["-b:a", "128k", "-reservoir", "0", "-write_xing", "0"])
    generate(music / "Continuous", "Continuous", ["-b:a", "128k", "-write_xing", "0"])
    generate(music / "Variable", "Variable", ["-q:a", "3"])
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    base = f"http://127.0.0.1:{port}"
    (root / "config").mkdir()
    (root / "config/network.xml").write_text(f"""<NetworkConfiguration>
<InternalHttpPort>{port}</InternalHttpPort><PublicHttpPort>{port}</PublicHttpPort>
<LocalNetworkAddresses><string>127.0.0.1</string></LocalNetworkAddresses>
<EnableRemoteAccess>false</EnableRemoteAccess><AutoDiscovery>false</AutoDiscovery>
</NetworkConfiguration>""")
    with (root / "output").open("w") as log:
        proc = subprocess.Popen([server, "--nowebclient", "--datadir", str(root/"data"),
            "--configdir", str(root/"config"), "--cachedir", str(root/"cache"),
            "--logdir", str(root/"logs"), "--ffmpeg", str(Path(ffmpeg).resolve())],
            cwd=root, stdout=log, stderr=subprocess.STDOUT)
        try:
            verify(root)
        except Exception:
            print((root/"output").read_text()[-3500:])
            raise
        finally:
            proc.terminate()
            try:
                proc.wait(timeout=5)
            except subprocess.TimeoutExpired:
                proc.kill()
                proc.wait()
