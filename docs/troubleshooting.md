# Troubleshooting

[Back to the README](../README.md)

## A video site stopped working

Sites change their pages, and yt-dlp catches up within days.

1. Click the **yt-dlp** dot in the status bar to update now, or use **More → Tools → Update yt-dlp**.
2. If it still fails, hover the failed row to read yt-dlp's message:
   - *Sign in to confirm your age* or *members-only*: see [videos that need you to be signed in](video-and-audio.md#videos-that-need-you-to-be-signed-in).
   - *Unsupported URL*: yt-dlp does not know this site. If the page plays a direct `.mp4` or `.m3u8` link, add that link instead.
   - *HTTP Error 403*: the site refused the request. Set **Read cookies from** to your browser so yt-dlp uses your session.

## The video downloaded in low quality, or the MP3 is not an MP3

ffmpeg is missing, so yt-dlp could not merge separate HD video and audio, or convert the audio. Check the **ffmpeg** dot in the status bar and click it to install. See [yt-dlp and ffmpeg](tools.md#without-ffmpeg).

## yt-dlp or ffmpeg will not install

- WHDM downloads them from GitHub. Corporate proxies and firewalls can block that. Download them yourself, put them anywhere, and set their paths in **Settings → Video & audio**.
- If your antivirus quarantined `yt-dlp.exe`, restore it, or allow `%APPDATA%\fezcode\WHDM\tools`.

## A download failed

Hover the row to read the error.

| Error | Meaning |
|---|---|
| Server responded 404 / 410 | The file is gone, or the link expired. Get a fresh link. |
| Server responded 401 / 403 | The link needs a login or a session, or it expired. Copy a fresh link from your browser. |
| Server stopped accepting ranged requests | The server changed its mind mid-download. Right-click → **Download again**. |
| Connection closed before the download finished | The server closed the stream early, and retries ran out. Retry, or raise **Retries**. |

Network errors are retried automatically (*Retries* per connection, with growing pauses) before a download is marked failed.

## Downloads are slow

- Check **Settings → Downloads → Speed limit**. 0 means no limit.
- Some servers throttle each connection. More connections (up to 32) help. Others throttle by address, and more connections do not.
- A download whose server does not allow ranged requests uses a single connection. The add window says so ("single connection, no resume").

## WHDM for Firefox says WHDM is not running

- WHDM must be running. It can sit in the tray.
- The **Firefox** dot in WHDM's status bar must be green. Red means another program uses the port: choose another in **Settings → Desktop → Firefox extension port**, and the same one in the extension's options.
- Only the extension's requests are accepted. A web page cannot talk to WHDM, by design. See [how it talks to WHDM](firefox-extension.md#how-it-talks-to-whdm).

## The add window pops up when I copy links

That is clipboard watching. Turn it off in **Settings → Desktop → Watch the clipboard for download links**.

## WHDM closes to the tray instead of exiting

That is **Keep running in the tray when closed**. Exit from **More → Exit** or the tray menu, or turn the setting off.

## Reporting a bug

Open an [issue](https://github.com/fezcode/WarHeadDownloadManager/issues) with:
- the WHDM version (**More → About WHDM**),
- what you did,
- the error text,
- the contents of `%APPDATA%\fezcode\WHDM\errors.log`, if it exists.

Remove anything private from addresses and paths before posting.
