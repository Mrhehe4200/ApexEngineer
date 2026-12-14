# Apex Engineer v0.3.2

A Windows x64 sim-racing telemetry and setup workspace.

## Features

- Assetto Corsa shared-memory telemetry sampled at 50 Hz.
- Ten-second throttle, brake, and clutch traces; normalized steering input.
- Track map projected from the loaded AC layout's `ai/fast_lane.ai`, with the live marker placed from AC world coordinates.
- Setup import from AC setup INI files and export to an AC setup folder.
- Setup coaching with local Ollama or an OpenAI-compatible online model.
- Public GitHub release updater. The app reads `latest.json`, verifies the update SHA-256, and installs the release executable without requiring a token.

## Public updater

The public feed is `https://raw.githubusercontent.com/Mrhehe4200/ApexEngineer/main/latest.json`. Publish a GitHub Release with an `ApexEngineer.exe` asset, then update `latest.json` to point to the public release download URL. Each later build must use a greater semantic version than the installed build.

`latest.json` format:

```json
{
  "version": "0.3.3",
  "downloadUrl": "https://github.com/Mrhehe4200/ApexEngineer/releases/download/v0.3.3/ApexEngineer.exe",
  "sha256": "64 hexadecimal characters",
  "releaseNotes": "Release notes"
}
```

The updater accepts HTTPS URLs and checks the downloaded file against the SHA-256 value before running it.

## Build

```powershell
dotnet publish .\ApexEngineer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ..\ApexEngineer-v0.3.2
```

## Scope

Local coaching requires Ollama and an installed model. AC EVO, iRacing, and Le Mans Ultimate telemetry adapters are not implemented in this build. AC shared memory does not expose handbrake input.

