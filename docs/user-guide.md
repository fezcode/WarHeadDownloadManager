# User guide

[Back to the README](../README.md)

- [The main window](#the-main-window)
- [Adding downloads](#adding-downloads)
- [Running, pausing and the queue](#running-pausing-and-the-queue)
- [Finding and opening downloads](#finding-and-opening-downloads)
- [Tray, clipboard and drag and drop](#tray-clipboard-and-drag-and-drop)
- [Keyboard shortcuts](#keyboard-shortcuts)
- [Settings](#settings)
- [Where WHDM keeps things](#where-whdm-keeps-things)

## The main window

![The main window](images/main-window.png)

**Title bar.**
- **Add URL** opens the add window.
- Resume, Pause, Remove and Show in folder act on the selected downloads.
- The **More** menu holds batch adding, Resume all, Pause all, Clear finished, Delete with files, tools and About.
- **Search** filters the list by name or address.

**Sidebar.**
- **Status** filters: All, Downloading, Unfinished, Finished and Failed.
- **Type** filters: Video, Music, Documents, Compressed, Programs, Images and Other.
- The number on the right is how many downloads each one holds.

**The list.** One row per download:

| Column | Shows |
|---|---|
| Type | The file type, such as `MP4`, `ZIP`, `PDF`, or `LIST` for a playlist |
| Name | The file name |
| Size | The full size once known |
| Progress | A bar and a percentage, or Done, Failed, Queued, Paused or Merge (ffmpeg at work) |
| Speed, Left | Current speed and estimated time left, while running |

Each row ends with two buttons. The first does the obvious next thing: pause a running download, resume a paused one, retry a failed one, or open a finished one. The second shows the file in its folder, with it selected in Explorer. Hover a row to see more, such as the number of connections or the error message.

**Details.** Select one download to see its address, where it is saved, the engine used (HTTP or yt-dlp with the chosen format), size and date. For a multi-connection download, the bar shows every connection's part of the file as it fills in.

**Status bar.**
- **Left:** a one-minute speed graph, the total speed, and how many downloads are running and queued.
- **Right:** a dot each for yt-dlp, ffmpeg and Firefox. Green means ready. Click a red dot to fix it, or the Firefox dot to get WHDM for Firefox. See [yt-dlp and ffmpeg](tools.md).

## Adding downloads

Open the add window with **Add URL**, **Ctrl+N**, or by pasting a link anywhere in the window with **Ctrl+V**. Links also arrive from [WHDM for Firefox](firefox-extension.md), the clipboard, drag and drop, and the command line (`WHDM.exe <url>`).

The window looks at the link before you choose anything:

- **A file** (for example a `.zip` or `.iso`): WHDM shows its size and whether the server allows resuming and multiple connections.
- **A page with video or music:** yt-dlp reads it, and WHDM shows the title, length and uploader, with video and audio choices. See [Video and audio](video-and-audio.md).
- **A stream** (`.m3u8`, `.mpd`): treated like a video page.
- **A page without media:** saved as a file.

The fields:

| Field | Meaning |
|---|---|
| File name | Suggested from the server or the video title. Change it freely. WHDM adds `(1)`, `(2)` when the name is taken. |
| Folder | Your download folder, plus a type subfolder when that setting is on. |
| Connections | Parallel connections for this file, or parallel fragments for a stream. Greyed out when the server does not allow ranged requests. |

**Download** starts right away, unless the queue is full. **Download later** adds the download paused. Several add windows can be open at once.

**Many links at once.** **More → Add several links** opens the batch window. It is filled from the clipboard, and you can paste more. Tick the links you want, filter them by text or file type, choose a folder, then **Download** or **Add paused**. WHDM for Firefox's *Download all links* opens the same window.

## Running, pausing and the queue

- **Download** runs up to *Downloads at once* items together (3 by default). The rest wait as **Queued** and start by themselves.
- **Resume** (the play button) starts a download immediately, even past the limit.
- **Pause** stops a download and keeps everything downloaded so far. Resuming continues from there, also after closing WHDM or restarting Windows.
- **Failed** downloads keep their error. Hover the row to read it, and click retry to try again. Network problems are retried automatically first (*Retries*, 10 by default, with growing pauses).
- **Download again** (right-click) starts over from zero.
- **Remove** takes a download off the list. For an unfinished one, its partial data is deleted. **Delete with files** also deletes finished files.

## Finding and opening downloads

- Double-click a finished download, or press **Enter**, to open it. Double-clicking an unfinished one resumes it.
- **Show in folder** (toolbar, row button or right-click) opens Explorer with the file selected.
- Right-click → **Copy address** copies the original link.

## Tray, clipboard and drag and drop

- **Closing the window** keeps WHDM running in the tray, so downloads continue. Click the tray icon to bring it back. Right-click it for New download, Resume all, Pause all and Exit. Turn this off with *Keep running in the tray when closed*.
- **Notifications** appear when a download finishes or fails. Click one to open the file's folder.
- **Clipboard:** copy a download link (a file with a known extension, a video page, or a stream) and the add window opens. Turn this off with *Watch the clipboard*.
- **Drag a link** onto the window to add it. Drop several, and the batch window opens.
- **Exit** from the More menu or the tray. Running downloads are paused, and you can resume them next time.

## Keyboard shortcuts

| Keys | Action |
|---|---|
| Ctrl+N | New download |
| Ctrl+V | Add the link on the clipboard (outside text boxes) |
| Ctrl+F | Search |
| Ctrl+, | Settings |
| Enter | Open the selected download, or resume it if unfinished |
| Delete | Remove the selected downloads |
| Shift+Delete | Remove and delete their files |
| Ctrl+A | Select all |
| Enter, Esc | In the add window: download, close |

## Settings

Open with the gear in the title bar, or **Ctrl+,**. Changes to appearance show immediately. The rest apply when you press **Done**.

![Settings](images/settings.png)

### Appearance

| Setting | Default | |
|---|---|---|
| Window theme | Dark | Light, Dark, or follow Windows |
| App color | Signal (yellow) | The single accent: progress, speed, buttons, selection. Six presets or any custom color. |
| Glass transparency | 30% | How much of the desktop shows through the window background |

### Downloads

| Setting | Default | |
|---|---|---|
| Download folder | `Downloads\WHDM` in your user folder | |
| Sort into category folders | On | Video, Music, Documents, Compressed, Programs, Images, Other |
| Connections per file | 8 | 1 to 32 |
| Downloads at once | 3 | 1 to 20 |
| Speed limit | 0 (none) | In KB/s, shared by all downloads |
| Retries | 10 | Per connection, with growing pauses |
| Resume unfinished downloads on start | Off | Otherwise they wait as Paused |
| Notify when a download finishes | On | |
| User agent | A current Firefox | Sent with file downloads |

### Video and audio

| Setting | Default | |
|---|---|---|
| Default quality | Best quality | Preselected in the add window, and used when a download is added without asking |
| Prefer MP4 when merging | On | |
| Install and update yt-dlp and ffmpeg automatically | On | See [yt-dlp and ffmpeg](tools.md) |
| Read cookies from | None | Read a browser's cookies for videos that need you to be signed in |
| yt-dlp.exe, ffmpeg.exe | Found automatically | Point at your own copies |

### Desktop

| Setting | Default | |
|---|---|---|
| Firefox extension port | 47800 | Must match the port in WHDM for Firefox's options |
| Show the New download window for downloads from the browser | On | Off: browser downloads start right away with the defaults |
| Watch the clipboard for download links | On | |
| Keep running in the tray when closed | On | |

## Where WHDM keeps things

| What | Where |
|---|---|
| Settings | `%APPDATA%\fezcode\WHDM\settings.json` |
| The download list, including resume state | `%APPDATA%\fezcode\WHDM\downloads.json` |
| yt-dlp and ffmpeg installed by WHDM | `%APPDATA%\fezcode\WHDM\tools` |
| Unexpected errors, for bug reports | `%APPDATA%\fezcode\WHDM\errors.log` |
| Files being downloaded | Next to the final file, as `<name>.wdmpart` until complete |

Uninstalling keeps this folder unless you tick *Also remove my settings and data*. Downloaded files are never touched.
