# Firefox extension

[Back to the README](../README.md)

The extension connects Firefox to WHDM. It is plain JavaScript with no build step, in [`extension/firefox`](../extension/firefox).

## Installing

**From a release.**
1. Download `whdm-firefox-<version>.xpi` from the [latest release](https://github.com/fezcode/WarHeadDownloadManager/releases/latest).
2. Open it in Firefox with File → Open File, or drag it into a Firefox window.
3. Release builds of Firefox only install signed add-ons. Until the add-on is signed, use one of the next two ways.

**Temporarily, any Firefox** (until Firefox restarts):
1. Open `about:debugging#/runtime/this-firefox`.
2. Click **Load Temporary Add-on…**.
3. Pick `manifest.json` in the `extension` folder of your WHDM install, or in `extension/firefox` of this repository.

**Permanently, unsigned:**
1. Use Firefox Developer Edition, Nightly or ESR.
2. Set `xpinstall.signatures.required` to `false` in `about:config`.
3. Install the `.xpi`.

**Signing it yourself:** upload the `.xpi` to [addons.mozilla.org](https://addons.mozilla.org/developers/) as an *unlisted* add-on. Mozilla signs it automatically and you get back an `.xpi` that installs everywhere.

In WHDM, clicking the **Firefox** dot in the status bar shows these steps and opens the extension folder.

## What it does

| Feature | How to use it |
|---|---|
| Take over downloads | Downloads of the listed file types go to WHDM instead of Firefox's download panel. If WHDM is not running, Firefox keeps the download. |
| Download bar over videos | Hover a video: **Download video** sends the page (or the frame of an embedded player) to WHDM, **MP3** sends it as audio, and the cross hides the bar for that video. |
| Toolbar popup | **Download video / audio from this page**, **Audio only (MP3)**, **All links…**, **Page address**, the video, audio and streams the page loaded, and a switch for taking over downloads |
| Right-click a link | *Download with WHDM*, *Download audio (MP3) from this link* |
| Right-click a video or audio | *Download this media with WHDM* |
| Right-click an image | *Download image with WHDM* |
| Right-click the page | *Download video from this page*, *Download audio (MP3) from this page*, *Download all links with WHDM…* |
| Right-click a selection | *Download selected links with WHDM…* |
| Keyboard | **Alt+Shift+D** downloads the video on the current page |

**Media detection.** The badge on the toolbar button counts the video, audio and HLS/DASH streams the page loaded. Small files (under 300 KB), stream segments and sites whose raw streams are pieces of adaptive playback (YouTube, Instagram, X and similar) are left out. For those sites, sending the page address is what works.

**Cookies and referrer.** Each download carries the site's cookies for that address, the page it came from and Firefox's user agent. So files behind a login, and videos that need you to be signed in, download as they would in the browser. Nothing else is sent anywhere.

## Options

Open them from the popup (**Options**) or from the add-ons page.

| Option | Default | |
|---|---|---|
| App port | 47800 | Must match **Settings → Integration** in WHDM |
| Send browser downloads to WHDM | On | Also switchable in the popup |
| Only for these file types | Archives, installers, disc images, video, audio and documents | Space-separated extensions. Empty means every download. |
| Ignore files smaller than | 0 KB | Small files stay in Firefox |
| Detect video, audio and streams | On | Powers the badge and the popup list |
| Show a Download bar over videos | On | Reload open pages after changing it |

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
| `audioFormat` | For example `mp3`: extract audio instead of saving the video |
| `filename`, `title` | Suggested file name, or the page title for videos |
| `referer`, `cookies`, `userAgent` | Sent with the download |
| `mediaHint` | A stream address to fall back to when yt-dlp cannot read the page |
| `items` | `[{ "url", "filename", "referer", "kind" }]` to open the batch window |

**Security.** WHDM only accepts requests that come from a browser-extension origin, or have no origin, and that carry an `X-WDM` header. A web page cannot add that header without a CORS preflight, and WHDM refuses preflights. So websites cannot push downloads into WHDM, even though it listens locally.
