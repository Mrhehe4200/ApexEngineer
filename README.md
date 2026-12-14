# Apex Engineer v0.3.1

A Windows x64 sim-racing telemetry and setup workspace.

## Features

- Assetto Corsa shared-memory telemetry sampled at 50 Hz.
- Throttle , break and clutch live telemetry shown via line graph.
- Track map projected from the loaded AC layout's `ai/fast_lane.ai`, with the live marker placed from AC world coordinates.
- Setup import from AC setup INI files and export to an AC setup folder.
- Setup coaching with local Ollama or an OpenAI-compatible online model.
- Private GitHub release updater. The app checks the private `latest.json` feed, validates the update SHA-256, and installs the release asset.

## Private release updater

The repository is private, so GitHub does not allow anonymous update downloads. In the app's **Updater** tab, add a fine-grained GitHub token limited to this repository with **Contents: Read-only** permission, then select **Save Private Repo Access**. The token is protected using Windows DPAPI and stays on your PC; it is never included in the executable or repository. The updater sends it only to `api.github.com`.

The default feed is `https://api.github.com/repos/Mrhehe4200/ApexEngineer/contents/latest.json`. Publish a GitHub Release with `ApexEngineer.exe` as an asset, then update `latest.json` to the new version, asset API URL, SHA-256, and release notes. Each later build must use a greater semantic version than the installed build.

## Manifest format

```json
{
  "version": "0.3.2",
  "downloadUrl": "https://api.github.com/repos/Mrhehe4200/ApexEngineer/releases/assets/ASSET_ID",
  "sha256": "64 hexadecimal characters",
  "releaseNotes": "Release notes"
}
```

The release asset URL uses GitHub's private release asset API. The updater supplies the saved read-only token and verifies the SHA-256 hash before installation.

## Build

```powershell
dotnet publish .\ApexEngineer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ..\ApexEngineer-v0.3.1
```

## Scope

Local coaching requires Ollama and an installed model. AC EVO, iRacing, and Le Mans Ultimate telemetry adapters are not implemented in this build. AC shared memory does not expose handbrake input.
