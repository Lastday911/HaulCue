# Shared protocol fixtures

The `.bin` files and `manifest.txt` are the single byte-level fixture set used
by both the managed and native protocol tests. The manifest pins protocol
major/minor and a SHA-256 digest for every frame.

Regeneration is intentionally gated by an explicit protocol decision:

```powershell
pwsh -File ./tests/fixtures/protocol/generate-fixtures.ps1 `
  -ProtocolVersionDecision 1.0
```

Before changing any fixture, decide whether the change is compatible with
protocol 1.0. An incompatible meaning, offset, scalar type, or reused bit
requires a new major version. An additive field, bit, or event type requires a
new minor version. Update the normative protocol specification, constants,
generator decision, and manifest together.

The generator refuses non-little-endian hosts and a decision that differs from
the existing fixture manifest. Tests reject a manifest whose version differs
from the C++/C# protocol constants; managed tests also verify every SHA-256
digest.
