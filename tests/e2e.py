"""Start a disposable Jellyfin instance and verify tracks using generated test signals."""
import array
from contextlib import contextmanager
import json
import os
from pathlib import Path
import secrets
import shutil
import socket
import subprocess
import tempfile
import time
import wave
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

# name, sample rate, channels, encoder settings
cases = [
    ("Independent", 44100, 2, ["-b:a", "128k", "-reservoir", "0", "-write_xing", "0"]),
    ("Continuous", 44100, 2, ["-b:a", "128k", "-write_xing", "0"]),
    ("Variable", 44100, 2, ["-q:a", "3"]),
    ("Mono", 32000, 1, ["-b:a", "32k", "-write_xing", "0"]),
    ("HighRate", 48000, 2, ["-b:a", "320k"]),
    ("Average", 48000, 2, ["-abr", "1", "-b:a", "96k"]),
]

def generate(folder, name, rate, channels, args):
    folder.mkdir(parents=True)
    subprocess.run([ffmpeg, "-v", "error", "-f", "lavfi", "-i",
                    f"anoisesrc=color=pink:sample_rate={rate}:duration=5:seed=9",
                    "-ac", str(channels), "-c:a", "libmp3lame", *args, str(folder / "mix.mp3")], check=True)
    cut = round(157 * rate / 75) * channels * 2
    data = pcm(folder / "mix.mp3")
    return album(folder, name, rate, channels, [data[:cut], data[cut:]])

def album(folder, name, rate, channels, references, runs=None):
    lines = ['PERFORMER "Signal Lab"', f'TITLE "{name}"', 'FILE "mix.mp3" MP3']
    position = 0
    for i, data in enumerate(references, 1):
        seconds, frame = divmod(round(position * 75 / rate), 75)
        lines.extend([f'  TRACK {i:02} AUDIO', f'    TITLE "{name} {i}"',
                      f'    INDEX 01 00:{seconds:02}:{frame:02}'])
        position += len(data) // (channels * 2)
    (folder / "mix.cue").write_text("\n".join(lines) + "\n")
    return name, rate, channels, references, runs

# Assemble bytes directly. A muxer could rewrite or discard inner Xing/Info tags.
joins = [
    ("CBR to VBR", [128, None], False, False),
    ("VBR to CBR", [None, 128], False, False),
    ("CBR 128 to 320", [128, 320], False, False),
    ("Across joins", [128, None, 320], False, False),
    ("Repeated Xing", [None, None, 128], True, False),
    ("Repeated ID3", [128, None, None], True, True),
    ("Span Xing", [None, 128, None], True, False, [65, 455]),
    ("Span ID3", [128, None, 320, None], True, True, [102, 333, 607]),
    ("Near join", [None, 128, None], True, True, [188, 189, 378]),
    ("ID3 only", [128, None, 320], False, True, [67, 457]),
]

def concatenate(root, folder, name, modes, tagged, id3, cuts=None):
    runs = []
    leading = trailing = 0
    folder.mkdir(parents=True)
    parts, decoded = [], []
    for i, bitrate in enumerate(modes):
        path = root / f"{name}-{i}.mp3"
        settings = ["-b:a", f"{bitrate}k"] if bitrate else ["-q:a", "3"]
        subprocess.run([ffmpeg, "-v", "error", "-f", "lavfi", "-i",
                        f"anoisesrc=color=pink:sample_rate=44100:duration={2.501 if tagged else 2.52}:seed={53+i}",
                        "-ac", "2", "-c:a", "libmp3lame", *settings,
                        "-write_xing", str(int(tagged)), "-id3v2_version", "3" if id3 else "0",
                        str(path)], check=True)
        data = path.read_bytes()
        assert data.startswith(b"ID3") == id3
        if tagged:
            assert (b"Info" if bitrate else b"Xing") in data[:512]
        # Verify the actual audio frame sizes, excluding any tag frame.
        packets = json.loads(subprocess.check_output([
            str(Path(ffmpeg).with_name("ffprobe")), "-v", "error", "-show_packets",
            "-show_entries", "packet=pos,size:packet_side_data=skip_samples,discard_padding",
            "-of", "json", str(path)]))["packets"]
        rates = {round(int(packet["size"]) * 44100 / 144000) for packet in packets}
        runs.append(b"".join(data[int(packet["pos"]):int(packet["pos"])+int(packet["size"])]
                             for packet in packets))
        if tagged:
            if i == 0:
                leading = packets[0]["side_data_list"][0]["skip_samples"]
                first_join = len(packets) * 1152 - leading
            trailing = packets[-1]["side_data_list"][0]["discard_padding"]
        assert (rates == {bitrate} if bitrate else len(rates) > 1), (name, rates)
        parts.append(data)
        decoded.append(pcm(path))

    original = folder / "mix.mp3"
    original.write_bytes(b"".join(parts))
    if tagged or id3:
        # Independent oracle: decode ffprobe's audio packets in a single pass.
        # Keep every internal sample, trimming only the album's outermost edges.
        raw = root / f"{name}-packets.mp3"
        raw.write_bytes(b"".join(runs))
        continuous = pcm(raw)
        data = continuous[leading * 4:len(continuous) - trailing * 4]
        if tagged:
            assert len(data) > sum(map(len, decoded)), name
        if name == "Near join":
            assert cuts[0] * 588 < first_join < cuts[1] * 588
        if cuts is None:
            # Keep the CUE sheets from the original repeated-header regression cases.
            cuts = [round(sum(map(len, decoded[:n])) / (588 * 4)) for n in range(1, len(parts))]
        points = [0, *(cut * 588 * 4 for cut in cuts), len(data)]
        decoded = [data[a:b] for a, b in zip(points, points[1:])]
    else:
        # Without gapless tags an MP3 player sees one continuous decoder timeline.
        data = pcm(original)
        assert len(data) == sum(map(len, decoded))
        if len(parts) == 3:
            # Exercise playback through both changes inside one virtual track.
            cut = 44100 * 4
        else:
            cut = round(len(decoded[0]) / (588 * 4)) * 588 * 4
            assert cut == len(decoded[0]), "The bitrate change must coincide with the CUE"
        decoded = [data[:cut], data[cut:]]
    return album(folder, name, 44100, 2, decoded, runs)

def pcm(path):
    return subprocess.check_output([ffmpeg, "-v", "error", "-i", str(path),
                                    "-f", "s16le", "pipe:1"])

def startup():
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
    return login

def add_library(root):
    call("/Library/VirtualFolders?name=Audio&collectionType=music&refreshLibrary=true",
         {"LibraryOptions": {"PathInfos": [{"Path": str(root / "music")}],
                             "EnableRealtimeMonitor": False, "EnableInternetProviders": False,
                             "TypeOptions": [{"Type": kind, "MetadataFetchers": [], "ImageFetchers": []}
                                             for kind in ("MusicArtist", "MusicAlbum", "Audio")]}})

def verify(root, albums):
    login = startup()
    add_library(root)
    def items():
        return call("/Items?Recursive=true&IncludeItemTypes=Audio&Fields=Path,MediaSources")["Items"]
    expected = sum(len(refs) for _, _, _, refs, _ in albums)
    for _ in range(90):
        if _ == 4:
            call("/Library/Refresh", {})
        tracks = items()
        if len(tracks) == expected:
            break
        time.sleep(1)
    print("Library", [(t["Name"], t.get("Container")) for t in tracks], flush=True)
    assert len(tracks) == expected
    ids = {t["Name"]: t["Id"] for t in tracks}
    # Wait until post-scan writes are complete before measuring a no-op rebuild.
    for _ in range(120):
        if not any(t["Key"] == "RefreshLibrary" and t["State"] != "Idle" for t in call("/ScheduledTasks")):
            break
        time.sleep(1)
    else:
        raise TimeoutError("Library scan did not finish")
    verify_albums(root, items, albums)
    assert ids == {t["Name"]: t["Id"] for t in items()}
    for name, rate, channels, references, runs in albums:
        original = root / "music" / "Signal Lab" / name / "mix.mp3"
        source = original.read_bytes()
        audio = b"".join(runs) if runs else source
        joins_checked = set()
        for part, reference in enumerate(references, 1):
            uid = ids[f"{name} {part}"]
            info = call("/Items/" + uid + "/PlaybackInfo?UserId=" + login["User"]["Id"])
            media = next(m for m in info["MediaSources"] if "/CueSlice/" in m.get("Path", ""))
            assert media["Container"] == "mp3"
            samples = len(reference) // (channels * 2)
            assert abs(media["RunTimeTicks"] * rate / 10_000_000 - samples) < 1, (name, part)
            path = "/CueSlice/" + media["Path"].split("/CueSlice/")[1]
            data = call(path, raw=True)
            streamed = call(f"/Audio/{uid}/stream?static=true&mediaSourceId={media['Id']}", raw=True)
            assert streamed == data, (len(streamed), len(data))
            assert call(path, raw=True, headers={"Range": "bytes=17-120"}) == data[17:121]
            middle = len(data) // 2
            assert call(path, raw=True, headers={"Range": f"bytes={middle}-"}) == data[middle:]
            # Only the two prefix frames are synthesized. All remaining bytes must
            # match the original MPEG packets in sequence, excluding tags.
            header = 2 * (144000 * 320 // rate)
            offset = audio.find(data[header:])
            assert len(data) > header and offset >= 0, (name, part)
            assert int.from_bytes(data[(21 if channels == 1 else 36)+12:][:4], "big") == len(data)
            if name == "Near join" and part == 2:
                # The one-CD-frame track must straddle the restart itself.
                assert offset < len(runs[0]) < offset + len(data) - header
            if runs:
                for n in range(1, len(runs)):
                    join = header + sum(map(len, runs[:n])) - offset
                    if header < join < len(data):
                        for start in (join - 17, join, join + 1):
                            section = call(path, raw=True, headers={"Range": f"bytes={start}-{start+63}"})
                            assert section == data[start:start+64], (name, part, join, start)
                        joins_checked.add(n)
            output = root / f"{name}-{part}.mp3"
            output.write_bytes(data)
            decoded = pcm(output)
            assert len(decoded) == len(reference), (name, part, len(decoded), len(reference))
            errors = [abs(a-b) for a,b in zip(array.array("h", reference), array.array("h", decoded))]
            assert max(errors) <= 1, (name, part, max(errors), errors.index(max(errors)))
            if shutil.which("afconvert"):
                # Core Audio recognizes the LAME gapless marker but ignores Lavf.
                wav = output.with_suffix(".wav")
                subprocess.run(["afconvert", "-f", "WAVE", "-d", f"LEI16@{rate}",
                                str(output), str(wav)], check=True)
                with wave.open(str(wav)) as native:
                    assert native.getnframes() * channels * 2 == len(decoded), (name, part, native.getnframes())
            print(name, part, rate, channels, "MP3", len(data), len(decoded), flush=True)
        if name in ("Span Xing", "Span ID3", "ID3 only"):
            assert len(joins_checked) == len(runs) - 1, (name, joins_checked)
        assert source == original.read_bytes()

    removed = call("/CueSheets/RemoveAll", {})
    assert removed["Removed"] == expected and removed["Recalculated"] == len(albums), removed
    assert not removed["Failed"] and not items()
    assert call("/CueSheets/RemoveAll", {})["Recalculated"] == 0


def verify_albums(root, items, albums):
    def snapshot():
        rows = call("/Items?Recursive=true&IncludeItemTypes=MusicAlbum&Fields=AlbumArtist")["Items"]
        return {a["Name"]: (a["Id"], a.get("AlbumArtist"), sorted(a["Artists"]), a.get("RunTimeTicks", 0))
                for a in rows}

    def rebuild(count, endpoint="Rebuild"):
        result = call("/CueSheets/" + endpoint, {})
        print(endpoint, result, flush=True)
        assert result["Failed"] == 0 and result["Recalculated"] == count, result
        if not count:
            assert not any(result[k] for k in ("Created", "Updated", "Removed")), result
        return result

    initial = snapshot()
    tracks = items()
    assert len(initial) == len(albums)
    for name, *_ in albums:
        duration = sum(t["RunTimeTicks"] for t in tracks if t["Album"] == name)
        assert initial[name][1:] == ("Signal Lab", ["Signal Lab"], duration) and duration > 0, initial[name]
    rebuild(0)

    folder = root / "music" / "Signal Lab" / "Variable"
    cue = folder / "mix.cue"
    original = cue.read_text()
    edited = original.replace('TITLE "Variable 2"', 'TITLE "Variable 2"\n    PERFORMER "Guest"')
    cue.write_text(edited)
    result = rebuild(1)
    assert result["Updated"] and not result["Created"] and not result["Removed"]
    changed = snapshot()
    assert changed["Variable"][2] == ["Guest", "Signal Lab"], changed
    assert all(changed[k] == initial[k] for k in initial if k != "Variable")
    rebuild(0)

    cue.write_text(edited.split("  TRACK 02")[0])
    assert rebuild(1)["Removed"] == 1
    remaining = [t for t in items() if t["Album"] == "Variable"]
    assert len(remaining) == 1
    # Jellyfin truncates ticks per track, so one track can be one tick longer than two.
    single = snapshot()["Variable"]
    assert single[:3] == initial["Variable"][:3] and single[3] == remaining[0]["RunTimeTicks"], single
    cue.unlink()
    assert rebuild(1)["Removed"] == 1
    assert not any(t["Album"] == "Variable" for t in items())
    empty = snapshot()["Variable"]
    assert not any(empty[1:]), empty
    rebuild(0)
    cue.write_text(original)
    assert rebuild(1)["Created"] == 2
    assert snapshot() == initial
    rebuild(0)

def configure(root):
    global base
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

@contextmanager
def running(root):
    global proc
    with (root / "output").open("a") as log:
        proc = subprocess.Popen([server, "--nowebclient", "--datadir", str(root/"data"),
            "--configdir", str(root/"config"), "--cachedir", str(root/"cache"),
            "--logdir", str(root/"logs"), "--ffmpeg", str(Path(ffmpeg).resolve())],
            cwd=root, stdout=log, stderr=subprocess.STDOUT)
        try:
            yield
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

if __name__ == "__main__":
    with tempfile.TemporaryDirectory(dir=Path.cwd()) as tmp:
        root = Path(tmp).resolve()
        plugins = root / "data/plugins/Cue"
        plugins.mkdir(parents=True)
        shutil.copy(dll, plugins)
        music = root / "music/Signal Lab"
        albums = [generate(music / case[0], *case) for case in cases]
        albums.extend(concatenate(root, music / case[0], *case) for case in joins)
        configure(root)
        with running(root):
            verify(root, albums)
