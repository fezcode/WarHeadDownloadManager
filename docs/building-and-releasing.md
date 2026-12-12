# Building and releasing

[Back to the README](../README.md)

## Requirements

- Windows 10 1809+ or Windows 11, x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- For the installer only: [Forge](https://github.com/fezcode/Forge) cloned next to this repository and built with `gobake build` (produces `../Forge/build/forge.exe`)

NuGet restores only from nuget.org (`nuget.config` clears machine-wide sources), so a broken global feed cannot break the build.

## Building

| Command | Result |
|---|---|
| `dotnet run --project src/WHDM` | Debug build, run |
| `.\build.ps1` | Self-contained Release publish in `dist\win-x64` |
| `.\build-installer.ps1` | `build.ps1`, version check, then `dist\installer\WHDM-Setup-<version>.exe` |

`build.ps1`:
1. Stops a WHDM running from this repository.
2. Publishes self-contained, carrying the .NET and Windows App SDK runtimes. WinUI 3 cannot be single-file, so the whole folder ships.
3. Fails if `WHDM.exe`, `WHDM.dll`, `WHDM.pri`, the icon or the compiled XAML (`*.xbf`) is missing.

## Versions

`src/WHDM/WHDM.csproj` `<Version>` is the source of truth. The About dialog and the bridge's `/ping` read the version from the assembly. `version.ps1` keeps the other copies in step: the `forge.toml` app version, its wizard strings and registry value.

```powershell
.\version.ps1                  # report every location and whether they agree
.\version.ps1 -RequireBuild    # also check the published dist\win-x64 binary
.\version.ps1 -Bump patch      # 1.0.0 -> 1.0.1 everywhere, then verify
.\version.ps1 -Set 1.2.0
```

Change versions only through the script.

## The installer

`forge.toml` describes the Forge installer:
- **Install:** per-user to `%LOCALAPPDATA%\Programs\WHDM`, so no elevation.
- **Wizard:** glass theme, with welcome, MIT license, folder, shortcuts and install steps, then a finish step offering to open WHDM.
- **Shortcuts:** desktop, and Start Menu under *Fezcode*.
- **Registry:** `HKCU\Software\Fezcode\WHDM` with `InstallDir` and `Version`.
- **Uninstall:** offers to remove `%APPDATA%\fezcode\WHDM` (settings, download list, and the yt-dlp/ffmpeg WHDM installed). Downloaded files are never touched.

`build-installer.ps1`:
1. Publishes.
2. Checks every version location against the published binary, so an installer can never advertise one version and install another.
3. Validates `forge.toml` and builds Setup.
4. Checks that Setup is a GUI-subsystem executable.

Forge is a GUI executable, so the script runs it with `Start-Process -Wait` to get both the wait and the real exit code.

## Release checklist

A release happens only when it is explicitly asked for. Stop at the first failure.

1. **Version.** `.\version.ps1 -Bump patch` (or `-Set x.y.z`), then `.\version.ps1` to confirm.
2. **Installer.** `.\build-installer.ps1`. Install `dist\installer\WHDM-Setup-x.y.z.exe` and try a file download and a video download.
3. **Commit.** Commit the version change. Never commit `dist`.
4. **Push.** `git push origin main`. Check `git remote -v` first, and never force-push.
5. **Tag.** `git tag vx.y.z` on that commit, then `git push origin vx.y.z`.
6. **Release.**

   ```powershell
   gh release create vx.y.z dist\installer\WHDM-Setup-x.y.z.exe `
     --title "WHDM vx.y.z" --notes-file notes.md
   ```

   Notes start with `## What's new`, followed by `### <feature>` sections and an `## Install` section.
7. **Verify.** Check that the Setup asset is listed on the release page.

## WHDM for Firefox

The extension ships through Mozilla's add-on store, not the installer. Bump with `.\version.ps1` (it keeps
the extension's version in step), test it in real Firefox as described in [AGENTS.md](../AGENTS.md), then
run `.\publish-extension.ps1 -ReleaseNotes "..."` with your AMO API keys. Mozilla reviews each version
before it goes out. The store text and screenshots live in [`extension/listing`](../extension/listing).

