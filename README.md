# Weaver

Weaver helps you combine multiple Bambu print jobs into one exportable `.3mf` file.

## What You Can Do

- Load jobs from `.3mf` and standalone `.gcode` files
- Reorder jobs and choose which ones to include
- Select your printer and plate-change routine
- Compile first, then export when you're satisfied
- Track per-job compile progress in the UI
- Use drag-and-drop for faster loading

## Quick Start

### 1. Download Weaver

Download the latest build from the **GitHub Releases** page for this repository.

- Windows: download the `win-x64` release archive
- Linux: download the `linux-x64` release archive
- macOS: download the `osx-*` release archive that matches your CPU

### 2. Run Weaver

Extract the archive, then launch the `Weaver` executable for your platform.

### 3. Optional: run from source using .NET

From the repository root:

```bash
dotnet run --project src/Weaver/Weaver.csproj
```

## Typical Usage

1. Click `Load Files` (or drag files into the app).
2. Pick your `Printer` and `Routine`.
3. Select the jobs to include.
4. Click `Compile`.
5. Review logs/progress.
6. Click `Export 3MF` to save.

## Important Notes

- At least one selected job must come from a `.3mf` file.
  Weaver uses that `.3mf` as the export template.

## Development

Install the .NET 10 SDK and `just`, then run `just` to list the available recipes. Use `just build`, `just test`, and `just lint` for local checks, or `just run` to launch Weaver.

For a local release archive, run `just publish linux-x64` followed by `just package linux-x64`. The archive is written to `dist/`.

GitHub Actions builds and tests on Linux, macOS, and Windows. To release a version, add its section to `CHANGELOG.md` with a heading such as `## [0.1.0]` and push the matching `v0.1.0` tag. The release workflow packages self-contained builds for Linux, macOS, and Windows and attaches checksums.

## Supported Hardware

### Printers

- Bambu Lab A1
- Bambu Lab A1 Mini

### Plate-Change Routines (currently bundled)

- A1 Mini - SwapMod
- A1 Mini - AutoPlateChanger
- A1 Mini - Modified APC (Default)

## Troubleshooting

### "Compile" is disabled

- Ensure at least one job is selected.
- Ensure at least one selected job was loaded from a `.3mf` file.

### "Export 3MF" is disabled

- Run `Compile` first.
- If you changed jobs/settings after compile, compile again.

### I see motion-bound warnings

Weaver validates against each printer's real movement envelope. Review the warning details in Activity Log. If you believe this to be in error, make a Github issue.
