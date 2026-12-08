# Architecture

[Back to the README](../README.md)

WHDM is a single WinUI 3 process (C#, .NET 10, Windows App SDK 1.8), unpackaged and self-contained. External work is done by yt-dlp and ffmpeg as child processes.

```
src/WHDM/
  App.xaml(.cs)            single instance, palette resources, startup
  Core/
    HttpDownloader.cs      multi-connection segmented downloader
    MediaDownloader.cs     yt-dlp: probe formats, download, parse progress
    MediaChoice.cs         video/audio options -> yt-dlp/ffmpeg arguments
    DownloadManager.cs     list, queue, scheduling, persistence
    BrowserBridge.cs       127.0.0.1 HTTP endpoint for the extension
    Tools.cs               find, install and update yt-dlp and ffmpeg
    Store.cs               settings.json and downloads.json
    AppSettings.cs, Util.cs, SpeedLimiter.cs
  Models/DownloadItem.cs   a download and its segments
  Chrome/                  palette, glass backdrop, window chrome, tray icon (Win32)
  Views/                   main window, add window, batch window, settings dialog
extension/firefox/         WebExtension (background, content script, popup, options)
```

## Segmented HTTP downloads

`HttpDownloader` handles anything that is a plain file.

1. **Probe.** A `GET` with `Range: bytes=0-0`.
   - `206 Partial Content` with a total size means the server supports resuming and parallel connections.
   - The file name comes from `Content-Disposition`, or from the final address after redirects, with an extension guessed from the MIME type if needed.
2. **Preallocate.** The `.wdmpart` file is sized to the total, so every connection writes at its own offset with `RandomAccess.WriteAsync`. There is no shared stream and no lock around writes.
3. **Dynamic segmentation.** The file starts as one segment `[0, size-1]`. Each connection asks for work:
   - First it takes an unstarted segment.
   - Otherwise it splits the segment with the most bytes left at its midpoint and takes the upper half.
   - Splits stop below 2 × 512 KB.

   Fast connections keep taking work from slow ones, so all of them finish together.
4. **Safety of splits.** A split only moves a segment's end forward of its current position by at least 512 KB, and reads are 64 KB at most. So a running connection never writes past its new end. It notices the shrunk end before its next read and returns.
5. **Resilience.**
   - A stalled read (30 s without data) or a dropped connection reconnects from the segment's current position.
   - Errors retry with exponential backoff up to *Retries*.
   - 404, 410, 401 and 416 fail immediately.
6. **Resume.** Segment boundaries and progress are saved in `downloads.json`. Resuming re-opens the `.wdmpart` and continues every unfinished segment.
7. **Finish.** When every segment is done, the file is renamed from `.wdmpart` to its final name, choosing `name (1).ext` if something took the name meanwhile.

Servers without range support get a single streamed connection, which restarts from zero after a failure. A shared token bucket (`SpeedLimiter`) applies the global speed limit across all connections.

## Video and audio

`MediaDownloader` runs `yt-dlp`.

- **Probe.** `yt-dlp -J` returns the title, duration, uploader and format list. With `--flat-playlist` it returns a playlist's entries instead. The add window turns this into quality choices.
- **Download.** The arguments are built by `MediaChoice` (see [Video and audio](video-and-audio.md) for the full mapping).
  - Progress arrives through a custom `--progress-template` line, prefixed `[wdm]`, with bytes, total, speed, playlist index and fragment counts.
  - The final path arrives through `--print after_move:filepath`, so WHDM knows the real file name after merging or conversion.
  - `ERROR:` lines become the download's error message.
- **Pause.** Kills the process tree, ffmpeg included. Resuming reruns yt-dlp, which continues its own `.part` files.
- **Cookies.** Cookies from the extension are written to a temporary Netscape cookie file scoped to the site, passed with `--cookies`, and deleted afterwards. Alternatively, `--cookies-from-browser` uses a browser directly.

## Queue and persistence

`DownloadManager` owns the list on the UI thread.

- `Pump()` starts queued items while fewer than *Downloads at once* are running. Every job runs on the thread pool and reports its final state back through the UI `SynchronizationContext`.
- State is saved to `downloads.json` every few seconds while anything runs, and at exit. Saving takes each item's lock, so segment lists are captured consistently.
- At start, items that were running are set to Paused, or Queued with *Resume unfinished downloads on start*.

## Browser bridge

`BrowserBridge` is a small HTTP/1.1 server on `TcpListener` bound to `127.0.0.1`. It is deliberately not `HttpListener`, which needs URL ACLs. Its endpoints and origin rules are described in [Firefox extension](firefox-extension.md#how-it-talks-to-whdm). It also serves single-instance handoff: a second `WHDM.exe <url>` posts `/show` to the running one and exits.

## Window and look

- **Title bar.** Every window draws its own (`ExtendsContentIntoTitleBar`) with WHDM's caption buttons.
- **Backdrop.** Desktop acrylic tinted with the drab base color.
- **Palette.** `Palette` recolors shared brushes in place when the accent changes, so every open window follows. It also registers WinUI's own accent keys (accent buttons, toggles, check boxes, sliders) on each window root, because control templates resolve those from the element tree before application resources.
- **Tray, notifications and clipboard.** These are plain Win32 (`Shell_NotifyIcon`, `AddClipboardFormatListener`) on the main window's HWND through a window subclass. WinUI 3 has no tray API.
