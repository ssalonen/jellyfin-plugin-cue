# jellyfin-plugin-cue

Shows a single-file CUE album as individual tracks in Jellyfin, without splitting the audio.

An album folder holding exactly one `.cue` and exactly one `.flac` normally appears in Jellyfin
as one hour-long track, because Jellyfin core ignores cue sheets entirely. This plugin reads the
sheet, hides the image file, and creates one library item per cue track. Playback serves each
track as a byte range of the original FLAC behind a synthesized header — no `ffmpeg`, no
transcode directory, no second copy of the audio on disk.

That last point is the reason the plugin exists: the image file is usually live torrent payload
being seeded, so splitting it would double the storage.

## What it does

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

## Requirements

- Jellyfin 10.11 (`targetAbi 10.11.0.0`, built against Jellyfin.Controller / Jellyfin.Model 10.11.11).
- FLAC. Other single-file containers (`.ape`, `.wv`, `.tak`) are not sliceable by this plugin
  and are left alone.

## Known limits

- **Boundaries are frame-granular, cue boundaries are not.** A FLAC frame is typically 4096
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

## Install

Add the repository in Dashboard → Plugins → Repositories:

    https://jellyfin.ohcs.io/manifest.json

then install **CUE Sheets** from the catalogue and restart Jellyfin.

## Build

    dotnet test Jellyfin.Plugin.Cue.slnx -c Release
    jprm plugin build . -o artifacts

Releases are cut by pushing a tag `v<version>` that equals the `version` in `build.yaml`.
