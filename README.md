# CUE Sheets for Jellyfin · MP3 and FLAC

[![Tests](https://github.com/ssalonen/jellyfin-plugin-cue/actions/workflows/ci.yml/badge.svg)](https://github.com/ssalonen/jellyfin-plugin-cue/actions/workflows/ci.yml)

This fork of [OpenHades CUE Sheets](https://gitlab.openhades.com/jellyfin/jellyfin-plugin-cue)
adds virtual tracks for single-file MP3 albums. Jellyfin indexes each track separately while
the original recording stays intact. The plugin targets Jellyfin 12.1 and runs end-to-end
tests on 12.4. This is a development build.

## Install

1. Download the **Jellyfin.Plugin.Cue** artifact from a successful
   [main workflow run](https://github.com/ssalonen/jellyfin-plugin-cue/actions/workflows/ci.yml?query=branch%3Amain).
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

## MP3 playback

* The scanner supports MPEG-1 Layer III (32, 44.1 or 48 kHz), one CUE and one supported
  audio file per album. Unsupported or ambiguous input stays visible as a regular file.
* For constant bitrate audio without Xing/Info, the scanner rounds each cut to the nearest
  MP3 frame and checks the bit reservoir. If every cut is independent, the plugin serves
  original MP3 frames directly. This preserves the compressed data. Separately started
  decoders can still have short startup transients.
* Otherwise, including for variable bitrate recordings, Jellyfin's FFmpeg decodes from
  the beginning, trims at the requested samples and writes a temporary 24-bit FLAC track.
  This avoids a second lossy encode. Each request, including a seek, may repeat this work.
  Allow temporary space for concurrent tracks and expect higher startup latency for late
  cuts in long mixes. Temporary tracks are removed when the response closes.
* Both paths support HTTP ranges. Continuous playback across virtual tracks depends
  on the client. Use the original recording for uninterrupted listening.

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

The test starts a temporary loopback-only server, creates a Music library and checks
six virtual tracks, stable IDs on rebuild, playback through Jellyfin, byte ranges
and decoded sample continuity. FFmpeg generates all inputs from deterministic pink
noise at runtime. No recordings or external audio downloads are needed.
