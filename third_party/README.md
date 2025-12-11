# Third-party dependency metadata

`dependencies.json` is the authoritative machine-readable pin list for binary
and SDK inputs that do not come from NuGet. The manifest is committed; archives
and extracted payloads are written below the ignored `.third-party` directory.

Acquire one dependency only through `scripts/Acquire-ThirdParty.ps1`. The
script refuses moving URLs, missing or unverified SHA-256 values, hash
mismatches, archive path traversal, unexpected missing entries and an existing
destination. Hash verification always happens before extraction.

The local payload trees are inputs, not HaulCue source projects. They are not
covered by `Directory.Build.props`, the native target's warnings-as-errors
policy or the HaulCue MIT License. SCS material is a build input, the NVDA client is
a separately replaceable runtime library, and RenCloud is not used by HaulCue:
it is pinned as `spike-only` so that the package check can reject its files.

The acquisition policy has a network-free behavior suite:

```powershell
pwsh -NoProfile -File .\tests\scripts\Acquire-ThirdParty.Tests.ps1
```

All runtime/build archives and the RenCloud release/source pair are pinned to
immutable version or commit URLs and locally verified SHA-256 values because
the upstream locations publish no checksums. Reverification is required for
any intentional upstream change. RenCloud acquisition additionally verifies
the extracted DLL hash and the authoritative data-structure source path from
the source ZIP of the commit behind tag `V.1.12.1`. Only the pinned license and
authoritative layout header are extracted from that ZIP. The release has no build
attestation, so this is a fixed assumption rather than a claim of reproducible
binary-build provenance.

RenCloud's MIT text is not present in its release ZIP and is therefore pinned
separately to the exact release commit in the manifest. Package staging
directories or ZIPs must pass `scripts/Test-PackageContents.ps1`; the
gate rejects spike-only path markers and known hashes even when a payload is
renamed.
