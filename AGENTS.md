# WHDM working and release notes

WHDM (WarHead Download Manager) is a WinUI 3 app (C# / .NET 10 / Windows App SDK 1.8),
published unpackaged and self-contained for `win-x64`. The installer is built with Forge (sibling
`../Forge`). A plain-JavaScript Firefox extension lives in `extension/firefox` but is not released yet:
its UI in the app is hidden, the docs do not mention it, and `build.ps1` bundles it only with
`-WithExtension`. Keep it that way until the extension is released.

## Ground rules

- No Node, npm or bundlers. The extension has no build step.
- Settings and data live in `%APPDATA%\fezcode\WHDM`; yt-dlp and ffmpeg are managed by the
  app in its `tools` folder and must keep working without PATH (see docs/tools.md).
- Screenshots and docs must not show personal directories. Stage screenshots with the
  download folder set to `C:\Users\Public\Downloads\WHDM` and remove the files afterwards.
- Design: compact, aligned, olive-drab surfaces with one signal color. Check alignment on
  zoomed captures of WHDM's own windows (PrintWindow by handle), never the foreground.

## Commit messages

A normal title and body. For multiline messages write a UTF-8 file and use
`git commit -F <file>`. Verify the commit landed before tagging.

## Versions

`src/WHDM/WHDM.csproj` `<Version>` is the single source of truth. `version.ps1` keeps
`forge.toml` and `extension/firefox/manifest.json` in step. Edit versions only through it.

```powershell
.\version.ps1                  # report + consistency
.\version.ps1 -RequireBuild    # also check dist/win-x64
.\version.ps1 -Bump patch
```

## RELEASE workflow

Only an explicit request to release triggers this. Stop and report any failure.

1. `.\version.ps1 -Bump patch` (default) or `-Set x.y.z`; verify with `.\version.ps1`.
2. `.\build-installer.ps1` writes `dist/installer/WHDM-Setup-<version>.exe` after checking the
   published binary's version. Forge needs `../Forge/build/forge.exe` (`gobake build` there).
3. Commit the intended changes (never `dist/`), push `origin main`
   (`https://github.com/fezcode/WarHeadDownloadManager`); inspect `git remote -v`, never force-push.
4. Tag `vX.Y.Z` on that commit, push the tag, and
   `gh release create vX.Y.Z <setup.exe> --title "WHDM vX.Y.Z" --notes-file <file>`.
   Notes start with `## What's new`, then `### <feature>` sections, then `## Install`.
5. Verify the Setup asset on the release.

## Build maintenance

- `build.ps1` replaces only `dist/win-x64`; old installers stay in `dist/installer`.
- Keep the Forge id `com.fezcode.whdm` stable.
