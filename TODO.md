# DDD work list

## Done (0.1.0, 2026-11-17)
- Core: WMI inventory, Windows Update / Update Catalog / NVIDIA / BIOS (Dell, HP, Lenovo, board-maker link) sources, merge, HTML/JSON report
- Catalog: throttle detection + backoff, one search at a time, 6-hour disk cache
- PC maker drivers (Dell PCIInfo, HP .cva [Devices], Lenovo _Driver/_PnPID) + "prefer maker's drivers" merge
- CLI `ddd` (incl. `ddd model`), dark Avalonia GUI, 77 unit tests

## Done (0.2.0, 2026-11-17)
- Download all / Install: downloads to %TEMP%\DDD\downloads, SHA-1 (catalog file name) / SHA-256 (Dell, HP, Lenovo) / Authenticode checks,
  .cab extracted and installed with pnputil in one elevated script (restore point first), vendor .exe installers run in turn; BIOS download-only
- ddd-cli scan --download

## Done (0.3.0, unreleased)
- Keep downloads in a folder of your own (GUI ⋯ menu, `--download-to DIR`): `<file>.sha256` next to each
  package, a package that still matches is not downloaded again; folder checked for cmd-safe characters
- winget and Chocolatey tabs (only when installed): installed packages with upgrades and pins, search the
  repository, install / upgrade (winget as the user, Chocolatey with one administrator prompt), `winget show` /
  `choco info` in the details pane; `ddd-cli packages`, `ddd-cli search`
- Pins: pin / block / pin to versions (1.2.*) / unpin from the package tabs (winget; Chocolatey: pin/unpin),
  Pin column, "Include pinned" for Upgrade all (winget explicit targeting, choco --ignore-pinned);
  `ddd-cli upgrade --all|ID... [--include-pinned]`, `ddd-cli pin|unpin`; two-word table headers ("Pin type") read whole

## Next
- AMD Radeon and Intel Arc/UHD drivers straight from the vendors (Intel's catalog entries lag the Intel site)
