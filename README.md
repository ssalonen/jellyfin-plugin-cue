# CUE Sheets for Jellyfin · MP3 and FLAC

[![Tests](https://github.com/ssalonen/jellyfin-plugin-cue/actions/workflows/ci.yml/badge.svg)](https://github.com/ssalonen/jellyfin-plugin-cue/actions/workflows/ci.yml)

This fork of [OpenHades CUE Sheets](https://gitlab.openhades.com/jellyfin/jellyfin-plugin-cue)
adds virtual tracks for single-file MP3 albums. Jellyfin indexes each track separately while
the original recording stays intact. The plugin targets Jellyfin 12.1 and runs end-to-end
tests on 12.4.

## Install

1. Download the plugin ZIP from the [latest release](https://github.com/ssalonen/jellyfin-plugin-cue/releases/latest).
2. Stop Jellyfin. Put the extracted DLL in a subdirectory of the server's plugins folder.
   This fork shares the upstream plugin ID. Keep just one copy installed and check that
   automatic updates from the upstream catalog won't replace it.
3. Restart Jellyfin. In a Music library, use a separate folder for each album.
   Scan the library, then run **Rebuild cue tracks** if needed.

For example, place `mix.mp3` and `mix.cue` together under `Music/Artist/Mix/`.
The sheet must reference the adjacent MP3 by filename.

```text
PERFORMER "Signal Lab"
TITLE "Mix"
FILE "mix.mp3" MP3
  TRACK 01 AUDIO
    TITLE "Opening"
    INDEX 01 00:00:00
  TRACK 02 AUDIO
    TITLE "Second track"
    INDEX 01 03:12:25
```

The last field of each INDEX is a count of 1/75-second CD frames. Turn off **Hide the
image file** to keep the continuous recording available alongside its tracks. Rescan
after changing this setting.

## Album updates

After creating, updating or removing CUE tracks, the plugin asks Jellyfin to
recalculate the affected album's artists and duration from its current tracks.
This local operation skips locked and unchanged albums and requests no provider
or artwork downloads. **Rebuild cue tracks** reports the number of albums recalculated.

When upgrading from 2.4, previously imported albums with missing artists or zero
duration may need a one-time **Refresh metadata** on those albums after the scan.
An unchanged CUE sheet alone will not trigger a repair.

## MP3 playback

* The scanner supports MPEG-1 Layer III (32, 44.1 or 48 kHz), one CUE and one supported
  audio file per album. Unsupported or ambiguous input stays visible as a regular file.
* Every virtual MP3 track streams the original compressed audio frames. The plugin
  writes no temporary audio and runs no encoder. Jellyfin can still transcode when
  a client's playback profile requires it.
* Each track starts with a generated Xing seek table and a silent frame holding
  any earlier compressed bytes needed by the decoder (the MP3 bit reservoir).
  One preceding source frame, when available, warms up the decoder. Gapless
  delay and padding fields tell the player which samples to skip at both ends.
* Clients that ignore gapless metadata can play a short lead-in or overlap at
  a cut. Use the original recording for uninterrupted playback on those clients.
  If upgrading from 2.1, rescan and rebuild cue tracks to refresh the codec.

### Concatenated MP3s

A CUE track can start or end anywhere on the recording's timeline, including
inside a tagged segment or across multiple joins. Bitrate may change within a
track. Keep the MPEG-1 sample rate and channel count constant.

The plugin skips ID3v1, ID3v2 and Xing/Info metadata and streams the original
MPEG audio frames in order. It honors the first segment's initial delay and the
last segment's end padding when available. It keeps internal delay, padding and
silence. The per-track Xing seek table and HTTP ranges count only bytes served
to the player. There is no temporary assembled audio file.

**Upgrading from 2.3** — Rescan and rebuild cue tracks. Cuts no longer snap to
encoder joins. A sheet timed by adding separately trimmed track lengths may now
place later cuts early. Use times from the continuous audio, including any silence
between parts. One CUE frame is 1/75 of a second.

## FLAC playback and library behavior

- Parses the sidecar `.cue`, falling back to the `CUESHEET` Vorbis comment of the FLAC.
- Resolves every track to an exact sample range, taking the last track's end from the FLAC
  `STREAMINFO` total-sample count.
- Hides the image file from the library, but only where it will be replaced: a direct child of a
  folder Jellyfin resolved as a `MusicAlbum`, whose sheet parsed into usable boundaries. Anything
  the plugin cannot replace — a disc subfolder, a non-music library, a folder that could not be
  read, a sheet the parser rejects — keeps its audio file and its one long track. The folder still
  resolves as an album, because `.cue` counts as an audio extension for album detection.
- Creates one `Audio` item per track under the album, with a deterministic id derived from
  the audio file path and the track number, so ids and play counts survive rescans.
- Serves each track from a plugin endpoint as `fLaC` magic + a patched `STREAMINFO` + a
  copy of the frames in range. FLAC frames are independent, so this needs no decoding.
- Renumbers those frames from zero. A frame header carries its position in the file it was
  encoded into and a player reads that as the playback position, so frames from the middle of an
  album must be renumbered or the track reports the album's clock and seeking runs off the end.
  Renumbering moves the coded number between length classes, so the plugin keeps a map of where
  each frame lands and answers HTTP range requests through it. Seeking inside a track works.
- Removes its own items when the cue sheet, the audio file, or the album goes away. A folder that
  could not be read is skipped whole — nothing is removed, so an I/O error never costs play counts
  or favourites.

## Known limits

- **FLAC boundaries are frame-granular.** A FLAC frame is typically 4096
  samples (~93 ms at 44.1 kHz); a CD frame is 588 samples. They never line up. The cut is
  rounded to a whole frame, and the configuration decides which way: never lose audio of the
  track (default, may leak up to one frame of a neighbour at the head), or never leak a
  neighbour (may lose up to one frame). Sample-exact edges would need re-encoding the two
  boundary frames, which this plugin does not do.
- **Changes only take effect on a library scan**, or on the *Rebuild cue tracks* task. Jellyfin's
  real-time file watcher resolves items by path, and these items have none, so an edited `.cue`
  is not picked up live.
- **No per-track artwork.** Jellyfin's local image provider skips items without a file path, so
  tracks inherit the album's artwork.
- **No ReplayGain / LUFS normalisation, no media segments, no sidecar lyrics** — all of those
  gate on the item having a file path.
- **Multi-file cue sheets are rejected**, not half-supported. A sheet with two `FILE` directives
  is a playlist over already-split files or a multi-disc image; neither is this plugin's job.
- **Multi-disc sets with a cue per disc subfolder are left alone.** Jellyfin resolves the parent
  as the `MusicAlbum` and each `CD1`/`CD2` as a plain folder, which the reconciler never visits,
  so each disc keeps its one long track rather than losing its audio to nothing.
- Orphan cleanup is entirely the plugin's job: the property that lets these items survive a
  rescan (no file path) is the same property that stops Jellyfin ever reaping them. The
  configuration page has a **Remove all cue tracks** button for when that goes wrong.

## Configuration

Dashboard → Plugins → CUE Sheets.

| Setting | Meaning |
| --- | --- |
| Enabled | Build and serve cue tracks at all. |
| Hide the image file | Keep the one hour-long track out of the library. |
| Fall back to the embedded sheet | Read the `CUESHEET` tag when the sidecar sheet is unusable. |
| Store a media stream per track | Show codec, sample rate and bit depth before playback starts. |
| Pregap | Where the audio between `INDEX 00` and `INDEX 01` goes. The default keeps it at the tail of the previous track, which is what EAC "gaps appended" rips expect. Track 1 always starts at sample 0, so hidden pre-track audio is never thrown away. |
| Frame boundaries | Which way a cut inside a FLAC frame is rounded. |
| Fallback encoding | Cue sheets carry no encoding declaration. UTF-8 with or without a BOM is detected; otherwise the candidates are scored and this one wins ties. Default `windows-1250`. |
| Force encoding | Skip detection entirely, for a library where detection gets it wrong. |
| Slice URL lifetime | How long a signed playback URL stays valid. |

## Build and test

With the .NET 10 SDK, run `dotnet test Jellyfin.Plugin.Cue.slnx -c Release`.
On Linux x64, `bash tests/linux.sh` downloads checksum-pinned Jellyfin and FFmpeg
archives and runs the integration suite. On other platforms, set `JELLYFIN` and
`FFMPEG` to the server and encoder executables and run `python3 tests/e2e.py`.

GitHub Actions runs the smoke test on pushes to main, pull requests and manual runs.
It starts a disposable loopback-only Jellyfin instance with the built plugin and a
new Music library. FFmpeg generates seeded pink noise for each case.

| MP3 case | Sample rate | Channels | Encoder settings |
|---|---:|---|---|
| Independent | 44.1 kHz | stereo | 128 kb/s CBR, reservoir off, no Xing |
| Continuous | 44.1 kHz | stereo | 128 kb/s CBR, reservoir on, no Xing |
| Variable | 44.1 kHz | stereo | VBR quality 3, Xing |
| Mono | 32 kHz | mono | 32 kb/s CBR, no Xing |
| HighRate | 48 kHz | stereo | 320 kb/s CBR, Info |
| Average | 48 kHz | stereo | 96 kb/s ABR |

Ten more albums concatenate independently generated stereo MP3s at 44.1 kHz.
The test verifies frame bitrates with ffprobe, then joins the files byte for byte.

| Case | What it checks |
|---|---|
| 128 kb/s CBR → VBR | Cut on the change |
| VBR → 128 kb/s CBR | Cut on the reverse change |
| 128 → 320 kb/s CBR | Cut between two constant bitrates |
| 128 kb/s CBR → VBR → 320 kb/s CBR | Both changes inside one virtual track |
| Xing → Xing → Info | Cumulative timing with repeated gapless headers |
| Info → Xing → Xing | Each part carries its own ID3v2 tag |
| Xing with arbitrary cuts | Two joins inside the same track |
| ID3v2 plus Xing/Info | Cuts inside four sections with three bitrate changes |
| Cut next to a join | One CD frame straddling a tagged join |
| ID3v2 alone | Metadata between raw frames without any Xing header |

The test checks 40 tracks, stable IDs on rebuild, Jellyfin playback, durations,
HTTP ranges, unchanged compressed frames and exact decoded sample counts. It
compares every track against its reference within one 16-bit PCM unit. For raw
joins the reference is the continuous decode. For tagged joins ffprobe extracts the
audio packet offsets independently. The test decodes those packets continuously,
applies only the outer trims, and compares each exact CUE interval. Range requests
start before, on and after a join. No recordings are downloaded.

On macOS, the same test also checks each track’s decoded sample count with Core Audio via `afconvert`.
