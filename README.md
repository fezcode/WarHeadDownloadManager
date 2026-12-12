<p align="center">
  <img src="docs/images/icon.png" width="112" alt="WHDM icon: a warhead with a yellow band on an olive tile">
</p>

<h1 align="center">WarHead Download Manager</h1>

<p align="center">
  Multi-connection downloads that resume where they stopped, video and music from 1800+ sites,<br>
  MP3 in one click, and WHDM for Firefox to send it all from the browser.
</p>

<p align="center">
  <a href="https://github.com/fezcode/WarHeadDownloadManager/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/fezcode/WarHeadDownloadManager?color=F2C230&labelColor=23271F&style=flat-square"></a>
  <img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-A1A694?labelColor=23271F&style=flat-square">
  <img alt="WinUI 3" src="https://img.shields.io/badge/WinUI-3-A1A694?labelColor=23271F&style=flat-square">
  <a href="LICENSE.txt"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-A1A694?labelColor=23271F&style=flat-square"></a>
</p>

<p align="center">
  <a href="https://github.com/fezcode/WarHeadDownloadManager/releases/latest"><b>Download for Windows</b></a>
  &nbsp;&middot;&nbsp;
  <a href="docs/user-guide.md">User guide</a>
  &nbsp;&middot;&nbsp;
  <a href="https://addons.mozilla.org/firefox/addon/warhead-download-manager/">WHDM for Firefox</a>
</p>

<br>

![WHDM downloading two large files over 16 connections each, with finished, failed, MP4 and MP3 downloads in the list](docs/images/main-window.png)

## What it does

**Files, fast.** WHDM opens up to 32 connections per file and keeps all of them busy: whenever one finishes its part, it takes over half of the largest part still downloading. The bar at the bottom of the window shows each connection's piece filling in. Pause, close the app or lose the network, and the download resumes from where it stopped.

**Video and music from almost anywhere.** YouTube, Dailymotion, Vimeo, X, TikTok, Instagram, SoundCloud, Twitch, Reddit and the [other sites yt-dlp supports](https://github.com/yt-dlp/yt-dlp/blob/master/supportedsites.md), any page with an embedded player, and raw HLS (`.m3u8`) and DASH (`.mpd`) streams.

**Video or audio, your choice.** Save a video in the quality and container you want, or keep only the sound as MP3, M4A, Opus, FLAC or WAV. You can also:
- Embed cover art and tags.
- Add subtitles in your languages.
- Cut sponsor segments.
- Clip just the minute you need.
- Pick items from a playlist.

**Out of your way.** WHDM finds yt-dlp and ffmpeg on its own, or sets them up the first time it starts, and keeps yt-dlp current. Nothing has to be installed by hand or added to PATH.

<table>
  <tr>
    <td width="50%"><img src="docs/images/add-video.png" alt="Add download window for a YouTube video: best quality, MP4"></td>
    <td width="50%"><img src="docs/images/add-audio.png" alt="Add download window in audio mode: MP3 with cover art, tags, subtitles, clip and playlist options"></td>
  </tr>
  <tr>
    <td>Paste a link and WHDM works out what it is. Pages with video get quality and container choices.</td>
    <td>Switch to Audio for MP3 and friends. More options adds cover art, subtitles, SponsorBlock and clipping.</td>
  </tr>
</table>

## Features

| | |
|---|---|
| **Downloads** | Up to 32 connections per file with dynamic segmentation. Resume after pause, crash or reboot. Automatic retries with backoff. |
| **Queue** | Limit how many downloads run at once. A global speed limit. Start now, or add paused and start later. |
| **Video** | Best, 2160p, 1440p, 1080p, 720p, 480p, 360p or an exact format. MP4, MKV, WebM or the original container. Whole playlists or chosen items. |
| **Audio** | MP3, M4A, Opus, FLAC, WAV or the original stream, at best quality or 320, 256, 192 or 128 kbps. |
| **Extras** | Cover art, title and artist tags, chapters, embedded or separate subtitles, SponsorBlock, start-to-end clipping, thumbnail images. |
| **Organizing** | Files sort into Video, Music, Documents, Compressed, Programs, Images and Other folders. The sidebar filters by status and type, and search narrows the list. |
| **Desktop** | Clipboard watching, drag and drop of links, a tray icon with notifications, a batch window for many links at once, and a single instance that receives links from the command line. |
| **Firefox** | WHDM for Firefox takes over browser downloads, puts a Download video / MP3 bar on video and audio players, lists the media a page plays and adds right-click actions. |
| **Look** | Olive-drab surfaces with one signal color you choose, dark or light theme, adjustable glass. |

## Install

1. Download `WHDM-Setup-<version>.exe` from the [latest release](https://github.com/fezcode/WarHeadDownloadManager/releases/latest) and run it. It installs for your user only, so it needs no administrator rights.
2. Start WHDM. On the first start it sets up yt-dlp and ffmpeg in the background. The status bar shows them turning green.
3. Add [WHDM for Firefox](https://addons.mozilla.org/firefox/addon/warhead-download-manager/), or paste a link with **Ctrl+V**, drop one on the window, or copy one while WHDM runs.

Requirements: Windows 10 version 1809 or later, or Windows 11, on x64. The installer brings its own .NET and Windows App SDK runtimes.

## WHDM for Firefox

![The Download bar on a music player: Download audio and MP3](extension/listing/screenshots/2-music-bar.png)

[WHDM for Firefox](https://addons.mozilla.org/firefox/addon/warhead-download-manager/) sends downloads, video and music from Firefox to WHDM.

- **Download bar:** hover a video or an audio player for **Download video** or **Download audio**, and **MP3**.
- **Takeover:** Firefox downloads of the file types you choose go to WHDM. When WHDM isn't running, Firefox keeps them as usual.
- **Popup:** lists the video, music and streams the page plays, one click each.
- **Right-click actions:** links, media, a page's audio as MP3, every link on a page.

Everything stays on your computer: the extension talks only to WHDM at 127.0.0.1. See the [extension guide](docs/firefox-extension.md).

## Settings

![Settings, Appearance section: theme, app color swatches, glass transparency](docs/images/settings.png)

Settings cover appearance, download behavior, video and audio defaults, and desktop and Firefox behavior. See the [settings reference](docs/user-guide.md#settings).

## Documentation

| Guide | What is in it |
|---|---|
| [User guide](docs/user-guide.md) | The main window, adding downloads, the queue, shortcuts, tray and clipboard, every setting |
| [Video and audio](docs/video-and-audio.md) | Modes and options, how they map to yt-dlp and ffmpeg, playlists, clips, sign-in-only videos |
| [WHDM for Firefox](docs/firefox-extension.md) | Installing, every feature, options, privacy, and the local protocol between extension and app |
| [yt-dlp and ffmpeg](docs/tools.md) | How WHDM finds, installs and updates them, and how to use your own copies |
| [Architecture](docs/architecture.md) | How the downloader, the queue and the media pipeline work |
| [Building and releasing](docs/building-and-releasing.md) | Building from source, versioning, the Forge installer and the release checklist |
| [Troubleshooting](docs/troubleshooting.md) | Sites that stop working, failed downloads, the extension not connecting |

## Build from source

You need Windows and the .NET 10 SDK.

```powershell
git clone https://github.com/fezcode/WarHeadDownloadManager.git
cd WarHeadDownloadManager
.\build.ps1                       # app in dist\win-x64
.\build-installer.ps1             # dist\installer\WHDM-Setup-<version>.exe (needs ../Forge)
```

For development, `dotnet run --project src/WHDM`.

## License

MIT. See [LICENSE.txt](LICENSE.txt).

WHDM drives [yt-dlp](https://github.com/yt-dlp/yt-dlp) (Unlicense) and [ffmpeg](https://ffmpeg.org) (LGPL/GPL) as separate programs that it downloads from their official releases. Download only what you have the right to download, and respect the terms of the sites you use.
