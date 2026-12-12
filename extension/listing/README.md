# WHDM for Firefox: store listing

Everything Mozilla's add-on store (AMO) shows for the extension, kept with the code.

| | |
|---|---|
| Listing | https://addons.mozilla.org/firefox/addon/warhead-download-manager/ |
| Add-on id | `whdm@fezcode.local` (permanent) |
| Slug | `warhead-download-manager` (permanent) |
| Categories | Download Management; Photos, Music & Videos |
| License | MIT |
| Platforms | Firefox desktop only (not Firefox for Android: it needs the Windows app) |
| Privacy policy | none: the add-on collects no data (`data_collection_permissions: none`) |
| First version | 1.1.0, submitted 2026-12-12 |

## Files

| File | Form field |
|---|---|
| `summary.txt` | Summary (at most 250 characters) |
| `description.txt` | Description (AMO supports some Markdown: bold, lists, links) |
| `reviewer-notes.txt` | Notes to Reviewer: what each permission is for |
| `captions.txt` | Screenshot captions, one per screenshot, tab-separated |
| `screenshots/` | 1280x800 screenshots, in display order |
| `../firefox/icons/icon-128.png` | Listing icon |

Screenshots are made in real Firefox from demo pages, never from personal data. See AGENTS.md
for how the extension is tested and rendered.

## New versions

`.\version.ps1 -Bump patch`, then `.\publish-extension.ps1 -ReleaseNotes "..."` with the AMO API keys
(https://addons.mozilla.org/developers/addon/api/key/). It uploads, waits for validation and adds the
version to this listing; Mozilla reviews it before it goes out.

To submit by hand instead: build the package with `.\publish-extension.ps1 -DryRun` (it writes
`dist\whdm-firefox-<version>.xpi`), then on the Developer Hub choose Upload New Version.

## Answers used in the submission form

- How to distribute: On this site (listed).
- Compatible applications: Firefox only.
- Source code needed: No. The package is the hand-written source, with no build step,
  generator, minifier or bundler.
- Experimental: no. Requires payment, non-free services or additional hardware: no (the WHDM app is free).
- Support website: https://github.com/fezcode/WarHeadDownloadManager/issues
- Homepage: https://github.com/fezcode/WarHeadDownloadManager
