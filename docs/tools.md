# yt-dlp and ffmpeg

[Back to the README](../README.md)

| Tool | Used for | Needed for |
|---|---|---|
| [yt-dlp](https://github.com/yt-dlp/yt-dlp) | Reading video and music pages, choosing formats, downloading streams | Anything from a video or music site |
| [ffmpeg](https://ffmpeg.org) (with ffprobe) | Merging HD video with audio, MP3 and other conversions, cover art, tags, subtitles, clipping | Most video downloads in HD, and all audio extraction |

Plain file downloads need neither.

## They never have to be on PATH

WHDM looks for each tool in this order and uses the first one it finds:

1. The path set in **Settings → Video & audio**.
2. A `tools` folder next to `WHDM.exe`.
3. WHDM's own tools folder: `%APPDATA%\fezcode\WHDM\tools`.
4. Every folder on PATH.

Whichever copy it finds, WHDM runs it by its full path, and hands ffmpeg's location to yt-dlp explicitly with `--ffmpeg-location`. A copy that is only on PATH works. So does a portable copy that is not on PATH at all.

## Automatic setup

With **Install and update yt-dlp and ffmpeg automatically** on (the default):

- **On start:** if a tool is missing, WHDM downloads it into its tools folder, with progress in the notice bar. File downloads work meanwhile.
  - yt-dlp comes from its [official releases](https://github.com/yt-dlp/yt-dlp/releases) (about 20 MB).
  - ffmpeg and ffprobe come from the [BtbN builds](https://github.com/BtbN/FFmpeg-Builds/releases) (about 80 MB to download).
- **Once a week:** WHDM updates its own yt-dlp by running `yt-dlp -U`, because sites change often.
  - Copies you installed yourself (winget, Scoop, Chocolatey, pip, or a path set in Settings) are never updated or replaced.
- **On failure:** WHDM says which tool failed and why. Click its dot in the status bar to try again.

With the setting off, WHDM still finds existing copies and offers to install a missing tool when you open a video link.

## Status bar dots

| Dot | Meaning | Clicking it |
|---|---|---|
| yt-dlp | Green: found. Red: missing. | Missing: installs it. Present: updates it now. |
| ffmpeg | Green: found. Red: missing. | Missing: installs it. Present: shows the path in use. |
| Firefox | Green: ready for WHDM for Firefox. Red: the port is taken. | Shows the extension and opens its Firefox Add-ons page |

The same actions are under **More → Tools**: Install yt-dlp, Update yt-dlp, Install ffmpeg, Open data folder.

## Using your own copies

To pin a specific build, put its path in **Settings → Video & audio → yt-dlp.exe / ffmpeg.exe**, or drop the executables into a `tools` folder next to `WHDM.exe`. WHDM never updates a copy it did not install.

## Without ffmpeg

Downloads still work, with limits:

- Video: yt-dlp picks the best single file that already contains video and audio. That is often 720p or lower.
- Audio: kept in the site's format. No MP3 conversion, cover art or tags.
- Clipping, subtitles embedding and container conversion are unavailable.

The add window warns before such a download and offers to install ffmpeg.
