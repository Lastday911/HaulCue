# Packaging

Run `pwsh -NoProfile -File scripts/Build-PortablePackage.ps1 -Version 0.1.0-alpha.1`
from the repository with the pinned build tools/dependencies available. The script
builds and tests managed/native code, publishes a fresh self-contained win-x64
directory, adds the own plugin and selected notices/docs, then runs the existing
dependency/package gates. Each run creates a new directory under `out/packages`;
it never updates the running test installation or any ETS2 directory.

`SHA256SUMS.txt` hashes every payload file except itself before signing. The adjacent
ZIP `.sha256` hashes the archive including that manifest. `BUILD-PROVENANCE.json`
records version, commit and dirty state honestly. The ZIP is an unsigned test
artifact, not a release; no signing or upload occurs. Dirty builds
are permitted for local tests but are explicitly marked and are not reproducible
from the commit alone. ZIP timestamps/build-time provenance are not byte-identical
reproducibility claims; native/managed deterministic build gates remain separate.

Never package real recordings, local config, portable.flag, user data or an NVDA
installation. A separately prepared portable NVDA copy and addon are still required.
The package carries the MIT `LICENSE` of HaulCue, `LICENSING.md` and
`THIRD-PARTY-NOTICES.md`.
