# Apex Engineer v0.3.3

A Windows x64 sim-racing telemetry and setup app for assetto corsa, and more to come.

## Download

[**Download ApexEngineer.exe**](https://github.com/Mrhehe4200/ApexEngineer/releases/latest/download/ApexEngineer.exe)

Download the executable and run it. You do not need to open or compile the source code, or download a separate package.

## Features

- Assetto Corsa shared-memory telemetry sampled at 50 Hz.
- Ten-second throttle, brake, and clutch traces; normalized steering input.
- Track map projected from the loaded AC layout's `ai/fast_lane.ai`, with the live marker placed from AC world coordinates.
- Setup import from AC setup INI files and export to an AC setup folder.
- Setup coaching with local Ollama or an OpenAI-compatible online model.
- Public GitHub updater with SHA-256 verification. No GitHub token required. Main panels use consistent theme-aware borders.

## Scope

Local coaching requires Ollama and an installed model. AC EVO, iRacing, and Le Mans Ultimate telemetry adapters are not implemented in this build. AC shared memory does not expose handbrake input.
