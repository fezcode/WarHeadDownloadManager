# Video and audio

[Back to the README](../README.md)

WHDM downloads from video and music sites through [yt-dlp](https://github.com/yt-dlp/yt-dlp), and uses [ffmpeg](https://ffmpeg.org) to merge, convert and tag the result. Both are managed for you. See [yt-dlp and ffmpeg](tools.md).

## What works

- **Sites:** YouTube (videos, Shorts, playlists, channels), Dailymotion, Vimeo, X, TikTok, Instagram, Facebook, SoundCloud, Bandcamp, Twitch, Reddit, Bilibili and the rest of the [sites yt-dlp supports](https://github.com/yt-dlp/yt-dlp/blob/master/supportedsites.md).
- **Embedded players:** any page with a player that yt-dlp's generic extractor can read.
- **Streams:** HLS (`.m3u8`) and DASH (`.mpd`) links.
- **Pages yt-dlp cannot read:** if the Firefox extension saw a stream on the page, WHDM falls back to that stream.

## Video

![Video mode](images/add-video.png)

| Quality | What yt-dlp is asked for |
|---|---|
| Best | The best video and the best audio, merged |
| 2160p … 360p | The best video up to that height, plus the best audio |
| Exact format | One entry from the site's own format list (resolution, codec, size). Video-only formats get the best audio added automatically. |

| Container | |
|---|---|
| MP4 | Plays everywhere. The default. |
| MKV | Holds any codec and subtitle format without conversion |
| WebM | VP9/AV1 with Opus, as many sites serve it |
| Original | Whatever the site provides, no remuxing |

## Audio

![Audio mode with more options](images/add-audio.png)

Switch to **Audio** to keep only the sound.

| Format | Notes |
|---|---|
| MP3 | Plays everywhere. Cover art and tags are embedded. |
| M4A | AAC. Usually copied without re-encoding when the site offers it. |
| Opus | Smallest files for the quality |
| FLAC, WAV | Lossless containers. The source is still the site's compressed audio. |
| Original | The site's own audio stream, untouched |

Bitrate is **Best** (variable, highest quality) or a fixed 320, 256, 192 or 128 kbps. FLAC, WAV and Original ignore it.

## More options

Open **More options** in the add window.

| Option | Effect | yt-dlp arguments |
|---|---|---|
| Embed cover art | The video thumbnail becomes the file's cover | `--embed-thumbnail` |
| Title, artist, chapters | Tags from the site, plus chapter markers in videos | `--embed-metadata --embed-chapters` |
| Cut sponsor segments | Removes sponsor, self-promotion and interaction reminders reported to SponsorBlock | `--sponsorblock-remove sponsor,selfpromo,interaction` |
| Save thumbnail image | Writes the thumbnail next to the file as JPG | `--write-thumbnail --convert-thumbnails jpg` |
| Embed subtitles | Subtitles in the languages below, inside the video. Auto captions are used when there are no real ones. | `--write-subs --write-auto-subs --sub-langs … --embed-subs` |
| Save subtitle files | The same subtitles as `.srt` files next to the video, or next to the audio file | `--write-subs --write-auto-subs --sub-langs … --convert-subs srt` |
| Subtitles (languages) | Comma-separated codes such as `en,tr`, or `all`. `en` also matches `en-US` and `en-GB`. | `--sub-langs en.*,tr.*` |
| Clip | Only the part between two times, written as `1:30`, `01:02:03` or `90`. Leave one side empty for "from the start" or "to the end". | `--download-sections "*1:30-2:45" --force-keyframes-at-cuts` |
| Playlist | Download the whole playlist. Items limits it, for example `1-5,8,10:20`. | `--yes-playlist --playlist-items …` |

Cover art is skipped for formats that cannot carry it (WAV and Opus audio, WebM video).

## Playlists

- **A playlist link** (for example `youtube.com/playlist?list=…`) is always downloaded as a playlist.
- **A video link with `list=` in it** offers **Whole playlist**. Leave it off to save just that video.

A playlist downloads into a folder named after it, with files numbered in playlist order (`001 - Title.mp4`). Its row shows `LIST` and reports *Item 3/12* while running.

## Speed

For streams, WHDM asks yt-dlp to fetch that many fragments in parallel (*Connections*, up to 16). The global speed limit also applies to yt-dlp.

## Videos that need you to be signed in

Age-restricted, members-only and private-but-shared videos need your browser's session.

1. Downloads sent from the Firefox extension already include the site's cookies for that page. Nothing else is needed in most cases.
2. Otherwise, set **Settings → Video & audio → Read cookies from** to the browser you are signed in with. yt-dlp reads its cookies directly.

Chromium browsers lock their cookie database while running. If reading fails, close the browser, or use Firefox.

## When a site stops working

Sites change, and yt-dlp follows within days. WHDM updates its own yt-dlp weekly. To update now, click the yt-dlp dot in the status bar, or use **More → Tools → Update yt-dlp**. See [Troubleshooting](troubleshooting.md).
