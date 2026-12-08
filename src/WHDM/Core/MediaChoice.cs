using System.Text.RegularExpressions;

namespace WHDM.Core;

/// <summary>
/// What the user picked for a video/audio download, turned into yt-dlp (+ ffmpeg) arguments.
/// </summary>
public sealed class MediaChoice
{
    public static readonly string[] VideoQualities = ["Best", "2160p", "1440p", "1080p", "720p", "480p", "360p"];
    public static readonly string[] Containers = ["MP4", "MKV", "WebM", "Original"];
    public static readonly string[] AudioFormats = ["MP3", "M4A", "Opus", "FLAC", "WAV", "Original"];
    public static readonly string[] AudioQualities = ["Best", "320 kbps", "256 kbps", "192 kbps", "128 kbps"];

    public bool Audio { get; set; }

    // Video
    public string Quality { get; set; } = "Best";
    public string Container { get; set; } = "MP4";
    /// <summary>A specific yt-dlp format id chosen from the list, overriding Quality.</summary>
    public MediaFormatOption? Exact { get; set; }

    // Audio
    public string AudioFormat { get; set; } = "MP3";
    public string AudioQuality { get; set; } = "Best";

    // Extras
    public bool Subtitles { get; set; }
    public string SubtitleLanguages { get; set; } = "en";
    public bool SubtitleFiles { get; set; }
    public bool EmbedThumbnail { get; set; } = true;
    public bool Metadata { get; set; } = true;
    public bool Chapters { get; set; } = true;
    public bool SponsorBlock { get; set; }
    public bool SaveThumbnail { get; set; }
    /// <summary>"1:20" or "01:20" or "80" – empty means from the start / to the end.</summary>
    public string SectionStart { get; set; } = "";
    public string SectionEnd { get; set; } = "";
    /// <summary>yt-dlp --playlist-items syntax, e.g. "1-5,8".</summary>
    public string PlaylistItems { get; set; } = "";

    public string Extension => Audio
        ? AudioFormat switch { "MP3" => "mp3", "M4A" => "m4a", "Opus" => "opus", "FLAC" => "flac", "WAV" => "wav", _ => "m4a" }
        : Exact != null && Container == "Original" ? Exact.Ext
        : Container switch { "MKV" => "mkv", "WebM" => "webm", "Original" => "mp4", _ => "mp4" };

    public string Label
    {
        get
        {
            if (Audio) return AudioFormat == "Original" ? "Audio (original)" : $"{AudioFormat} {(AudioQuality == "Best" ? "best" : AudioQuality)}";
            var q = Exact != null ? $"format {Exact.Format.Split('+')[0]}" : Quality;
            return Container == "Original" ? q : $"{q} {Container}";
        }
    }

    public bool NeedsFfmpeg => Audio || Container != "Original" || Exact?.Format.Contains('+') == true || Quality == "Best" ||
                               Subtitles || EmbedThumbnail || Metadata || Chapters || SponsorBlock || HasSection;

    public bool HasSection => SectionStart.Trim().Length > 0 || SectionEnd.Trim().Length > 0;

    /// <summary>The -f selector.</summary>
    public string Format
    {
        get
        {
            if (Audio) return AudioFormat == "M4A" ? "ba[ext=m4a]/ba/b" : "ba/b";
            if (Exact != null) return Exact.Format;
            if (Quality == "Best") return "bv*+ba/b";
            var h = Quality.TrimEnd('p');
            return $"bv*[height<={h}]+ba/b[height<={h}]";
        }
    }

    /// <summary>Everything except -f, output and network options.</summary>
    public List<string> BuildArgs()
    {
        var a = new List<string>();
        if (Audio)
        {
            a.Add("-x");
            if (AudioFormat != "Original") a.AddRange(["--audio-format", AudioFormat.ToLowerInvariant()]);
            var q = AudioQuality == "Best" ? "0" : AudioQuality.Split(' ')[0] + "K";
            if (AudioFormat is not ("FLAC" or "WAV" or "Original")) a.AddRange(["--audio-quality", q]);
        }
        else if (Container != "Original")
        {
            var c = Container.ToLowerInvariant();
            a.AddRange(["--merge-output-format", c, "--remux-video", c]);
        }

        bool embedSubs = Subtitles && !Audio;
        if (embedSubs || SubtitleFiles)
        {
            var langs = string.IsNullOrWhiteSpace(SubtitleLanguages) ? "en" : SubtitleLanguages.Replace(" ", "");
            // "en" also matches regional variants (en-US, en-GB); auto captions are used when no real subtitles exist.
            var expanded = string.Join(",", langs.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l == "all" || l.Contains('*') ? l : $"{l}.*"));
            a.AddRange(["--write-subs", "--write-auto-subs", "--sub-langs", expanded, "--convert-subs", "srt"]);
            if (embedSubs) a.Add("--embed-subs");
        }
        if (EmbedThumbnail && !(Audio && AudioFormat is "WAV" or "Opus") && !(!Audio && Container == "WebM")) a.Add("--embed-thumbnail");
        if (Metadata) a.Add("--embed-metadata");
        if (Chapters && !Audio) a.Add("--embed-chapters");
        if (SponsorBlock) a.AddRange(["--sponsorblock-remove", "sponsor,selfpromo,interaction"]);
        if (SaveThumbnail) a.AddRange(["--write-thumbnail", "--convert-thumbnails", "jpg"]);
        if (HasSection)
        {
            var start = string.IsNullOrWhiteSpace(SectionStart) ? "0" : SectionStart.Trim();
            var end = string.IsNullOrWhiteSpace(SectionEnd) ? "inf" : SectionEnd.Trim();
            a.AddRange(["--download-sections", $"*{start}-{end}", "--force-keyframes-at-cuts"]);
        }
        if (!string.IsNullOrWhiteSpace(PlaylistItems)) a.AddRange(["--playlist-items", PlaylistItems.Replace(" ", "")]);
        return a;
    }

    static readonly Regex TimePattern = new(@"^\d{1,2}(:\d{1,2}){0,2}(\.\d+)?$");

    /// <summary>Returns an error message, or null when the options make sense.</summary>
    public string? Validate()
    {
        foreach (var t in new[] { SectionStart, SectionEnd })
            if (t.Trim().Length > 0 && !TimePattern.IsMatch(t.Trim())) return $"\"{t}\" is not a time. Use 1:30, 01:02:03 or 90.";
        if (PlaylistItems.Trim().Length > 0 && !Regex.IsMatch(PlaylistItems.Replace(" ", ""), @"^[\d:,\-]+$"))
            return "Playlist items look like 1-5,8,10:20.";
        return null;
    }

    /// <summary>The settings' default quality label ("Best quality", "Audio only – MP3", …) as a choice.</summary>
    public static MediaChoice FromDefault(string label)
    {
        var c = new MediaChoice();
        if (label.StartsWith("Audio", StringComparison.OrdinalIgnoreCase))
        {
            c.Audio = true;
            c.AudioFormat = AudioFormats.FirstOrDefault(f => label.Contains(f, StringComparison.OrdinalIgnoreCase)) ?? "MP3";
        }
        else
        {
            c.Quality = VideoQualities.FirstOrDefault(q => q != "Best" && label.StartsWith(q, StringComparison.OrdinalIgnoreCase)) ?? "Best";
        }
        return c;
    }
}
