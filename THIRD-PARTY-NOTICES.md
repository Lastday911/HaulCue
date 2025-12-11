# Third-party notices

This inventory is technical compliance preparation, not legal advice. Exact
original license texts are stored separately under `LICENSES` only after they
have been taken from a verified upstream release or authoritative license
source without editorial changes.

## SCS Telemetry SDK

- Version: 1.14
- Source: <https://download.eurotrucksimulator2.com/scs_sdk_1_14.zip>
- SHA-256: `C6C1F7376B7324994D9F9C567F3C4141FBBF305B6BF803BC4CFEEF2437B2023A` (locally verified; upstream publishes no checksum)
- Copyright: SCS SDK — Copyright (C) 2016 SCS Software
- License: MIT terms in upstream `sdk_license.txt`
- Use: build input for the native x64 plugin
- Modification: no vendored modification is authorized by this pin
- Distribution: preserve the original copyright and permission notice for any
  included copy or substantial portion; SCS material keeps its own SCS
  copyright notice and is not relicensed by the HaulCue MIT License

## NVDA Controller Client

- Version: 2026.2, x64
- Release tag: `release-2026.2`
- Revision: `f62c980589d1ac30babf68ad48177e9ad29a2e84`
- Source: <https://download.nvaccess.org/releases/2026.2/nvda_2026.2_controllerClient.zip>
- SHA-256: `510736F021AEFA33378076FA342A4524B586BC1C6B096DB9479AF42B28AAC649` (locally verified; upstream publishes no checksum)
- Corresponding source archive: <https://github.com/nvaccess/nvda/archive/f62c980589d1ac30babf68ad48177e9ad29a2e84.tar.gz>
- Corresponding source SHA-256: `847186D1E3E62AA3C93173C6BF848F67F5376D668FE05FC31F4D2DAD1AF3E9BE` (locally verified; upstream publishes no checksum)
- License: GNU LGPL 2.1
- Use: separate, dynamically replaceable `nvdaControllerClient.dll`
- Modification: intended to remain unmodified
- Distribution: ship a prominent notice, exact license and copyright text,
  exact version and the corresponding source access required by LGPL 2.1

## RenCloud scs-sdk-plugin

- Version: V.1.12.1
- Revision: `d7216cb16c178be34feb04d9d6f67dd8e71ab8de`
- Source: <https://github.com/RenCloud/scs-sdk-plugin/releases/download/V.1.12.1/release_v_1_12_1.zip>
- SHA-256: `3679EC81407DE0EBFB45241E496E2AD31E30A6E409EF0246FC86195BFEE9C9A5` (locally verified; upstream publishes no checksum)
- Copyright: Copyright (c) 2014 Hans
- License: MIT
- Use: not used by HaulCue. An earlier feasibility test used it; it stays pinned
  so that `scripts/Test-PackageContents.ps1` can recognize and reject its files
- Distribution: never include RenCloud code or binaries in HaulCue packages
- License source: <https://github.com/RenCloud/scs-sdk-plugin/blob/d7216cb16c178be34feb04d9d6f67dd8e71ab8de/LICENSE> (the release ZIP does not contain `LICENSE`)

## Phosphor Icons

- Version: v2.0.8
- Revision: `d42782b2abe747d904b971ccab48b182a1455f86`
- Source: <https://github.com/phosphor-icons/core/tree/d42782b2abe747d904b971ccab48b182a1455f86/assets>
- Copyright: Copyright (c) 2023 Phosphor Icons
- License: MIT
- Use: selected SVG icons in the main window, embedded in `HaulCue.dll`
- Modification: none; the files in `src/HaulCue.App/Ui/Icons` are copied
  byte-for-byte from the `regular`, `bold` and `fill` folders
- Distribution: ship `LICENSES/Phosphor-Icons-MIT.txt`
- License source: <https://github.com/phosphor-icons/core/blob/d42782b2abe747d904b971ccab48b182a1455f86/LICENSE>

The machine-readable status, exact local destination and release policy for the
downloaded inputs are defined in `third_party/dependencies.json`. The Phosphor
icons are not listed there because they are committed with the source code.
