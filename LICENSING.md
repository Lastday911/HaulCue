# Licensing scope

HaulCue is open source. Its original application, plugin and add-on code is
published under the MIT License; the exact text is in the root `LICENSE`.
Anyone may use, copy, change and redistribute it, including commercially, as
long as the copyright and permission notice stay with every copy or
substantial portion.

## What the MIT License covers

The MIT License covers original project material in `src`, `native`,
`protocol`, `tests`, `packaging`, `scripts`, `nvda` and the project
documentation, except where a file or folder carries a more specific notice.
It does not relicense third-party material.

The separate `nvda/haulcueDrivingKeys` add-on is covered by the same MIT
License. MIT is compatible with the GPL that NVDA itself is under, so the
add-on can be passed on together with NVDA. The add-on package carries its own
copy of the license text.

## Third-party material under its own terms

- SCS Telemetry SDK 1.14: SCS copyright and MIT terms; build input only.
- NVDA Controller Client 2026.2 x64: LGPL 2.1; separate, dynamically
  replaceable runtime library with corresponding license and source access.
- RenCloud scs-sdk-plugin V.1.12.1: upstream MIT terms; not used by HaulCue.
  It is pinned only so that the package check can recognize and reject it.
- NuGet packages: their respective upstream licenses and exact locked package
  versions.

Verified archives and extracted payloads live only in ignored `.third-party`
paths. Their separation from the repository does not remove attribution,
license-copy, source-access or redistribution duties. See
`THIRD-PARTY-NOTICES.md`, `LICENSES/README.md` and
`third_party/dependencies.json`.

## Contributions

Contributions are accepted under the MIT License of this repository: whoever
opens a pull request agrees that the contribution is published under the same
terms and confirms the right to submit it. No separate contributor agreement
is required. See `CONTRIBUTING.md`.

## Distribution

Every source or binary distribution must include `LICENSE`, this file and the
third-party notices and license texts of every third-party component it
contains. The portable package build copies `LICENSE` and this file into the
package; the NVDA add-on package carries its own `LICENSE.txt`.

The MIT License grants no right to use the names or trademarks of SCS
Software, NV Access or other third parties.
