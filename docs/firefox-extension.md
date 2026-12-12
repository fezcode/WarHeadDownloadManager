# WHDM for Firefox

[Back to the README](../README.md)

WHDM for Firefox sends Firefox downloads, links, videos and music to WHDM. It is plain JavaScript,
in [`extension/firefox`](../extension/firefox), published on Mozilla's add-on store.

## Installing

1. Install and start WHDM.
2. Open [WHDM for Firefox on Firefox Add-ons](https://addons.mozilla.org/firefox/addon/warhead-download-manager/)
   and click **Add to Firefox**. WHDM links there too: click the **Firefox** dot in its status bar.

It needs Firefox 140 or later on the desktop. The toolbar button turns to **Connected** once WHDM is running.

## What it does

![The Download bar on a video](../extension/listing/screenshots/1-video-bar.png)

| Feature | How to use it |
|---|---|
| Download bar on players | Hover a video: **Download video** opens it in WHDM to choose the quality, **MP3** keeps only the music. On an audio player the bar sits just above it: **Download audio** keeps the original format, **MP3** converts. The cross hides the bar for that player. |
| Take over downloads | Firefox downloads of the file types you choose go to WHDM instead. When WHDM is not running, Firefox keeps the download as usual. |
| Toolbar popup | **Download from this page**, **Audio only (MP3)**, **All links on the page**, and the video, music and streams the page plays, each with a download button and, for music and streams, **MP3**. |
| Right-click a link | *Download with WHDM*, *Download audio (MP3) from this link* |
| Right-click a video or audio | *Download this video or song with WHDM* |
| Right-click an image | *Download image with WHDM* |
| Right-click the page | *Download video from this page*, *Download audio (MP3) from this page*, *Download all links with WHDM…* |
| Right-click a selection | *Download selected links with WHDM…* |
| Keyboard | **Alt+Shift+D** downloads the video or song on the current page |

![The toolbar popup](../extension/listing/screenshots/3-popup.png)

**Video and music on any site.** For YouTube, SoundCloud, Bandcamp, Dailymotion and the other sites
yt-dlp supports, WHDM reads the page itself. On other sites, the extension notices what the page's
players load (including media Firefox replays from its cache) and lists it. If WHDM cannot read a page,
it falls back to that media: for MP3, music comes first. The badge on the toolbar button counts what was
found. Small files (under 300 KB) and stream segments are left out.

**Cookies and referrer.** Each download carries the site's cookies for that address, the page it came
from and Firefox's user agent, so files behind a login download in WHDM as they would in Firefox.

## Options

Open them from the popup (**Options**) or from the add-ons page. Every change saves on the spot.

![Options](../extension/listing/screenshots/4-options.png)

| Option | Default | |
|---|---|---|
| App port | 47800 | Must match **Settings → Desktop → Firefox extension port** in WHDM |
| Send Firefox downloads to WHDM | On | Also switchable in the popup |
| File types | Archives, installers, disc images, video, audio and documents | Space-separated extensions. Empty means every download. |
| Smallest file | 0 KB | Smaller files stay in Firefox |
| List the video, music and streams a page plays | On | Powers the popup list and the badge |
| Show a Download bar on video and audio players | On | Applies to pages opened or reloaded afterwards |

## Privacy

Everything stays on your computer. When you download something, the extension sends its address, the
page it came from and that site's cookies to WHDM at 127.0.0.1, and nowhere else. It collects nothing
and has no analytics.

## How it talks to WHDM

WHDM listens on `127.0.0.1` only (port 47800 by default).

| Request | Purpose |
|---|---|
| `GET /ping` | Is WHDM running? Returns `{"app":"WHDM","version":"…"}`. |
| `POST /add` | Add one download, or several via `items` |
| `POST /show` | Bring WHDM to the front, optionally opening the add window for `url` |

The `POST /add` body is JSON:

| Field | |
|---|---|
| `url` | The address to download |
| `kind` | `auto` (WHDM decides), `file` or `media` |
| `audioFormat` | `mp3`, `m4a`, `opus`, `flac`, `wav` or `original`: save the audio instead of the video |
| `filename`, `title` | Suggested file name, or the page title for videos and songs |
| `referer`, `cookies`, `userAgent` | Sent with the download |
| `mediaHint` | Media the page played, used when yt-dlp cannot read the page |
| `items` | `[{ "url", "filename", "referer", "kind" }]` to open the batch window |

**Security.** WHDM accepts requests only from a browser-extension origin (or no origin) carrying an
`X-WDM` header. A web page cannot add that header without a CORS preflight, which WHDM refuses, so
websites cannot push downloads into WHDM even though it listens locally.

## For maintainers

How the extension is tested in real Firefox, rendered and published is in [AGENTS.md](../AGENTS.md);
the store listing lives in [`extension/listing`](../extension/listing).
