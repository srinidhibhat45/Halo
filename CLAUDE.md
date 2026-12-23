# Halo: context for Claude

Free, open-source ring of actions around the pointer. Three native apps, one behaviour and config format.
This file is in a public repo: no personal data here.

## Where things are
- `README.md` (users, building, publishing), `docs/SPEC.md` (behaviour), `VERSION` (shared version).
- `macos/` Swift. `windows/` .NET 10 WPF, see `windows/ARCHITECTURE.md`. `linux/` Avalonia, shares `windows/src/Halo.Core`.
- `windows/store/README.md`: Microsoft Store edition and how to submit it. `PRIVACY.md`: must stay true when features change.

## Commands
- Windows: `dotnet test windows/tests/Halo.Core.Tests`, `dotnet build windows/Halo.Windows.sln` (warnings are errors), `windows/build/pack.ps1 -Version x.y.z`.
- Store: `windows/build/pack-store.ps1 -Version x.y.z [-Test]`; `test-store.ps1` only on a throwaway machine (needs admin, trusts a test certificate).
- Linux: `dotnet test linux/tests/Halo.Linux.Tests`, `linux/build/package.sh`. Mac: `make test`, `make install`.
- The owner's PC has no .NET SDK installed; use a temporary one, or CI.

## Decisions
- Releases: the owner decides; `gh release create`, then workflows attach every platform's files.
- Commits use the GitHub noreply address, never a personal email.
- Store edition = same code with `-p:HaloStore=true` (`#if STORE`, `Platform/Store/`). The normal edition must not change because of it.
- The Store edition has its own name, because Microsoft owns "Halo" for games. It is FlickRing (owner, 2026-12-23; "Orbit Ring" clashes with a Mac app): `displayName` in `windows/store/store.json`; user-visible text uses `Host.AppName`, never a literal "Halo".
- An app package's own registry and %APPDATA% writes are private to it: write shared settings through a program outside the package (see Dark Mode in `SystemActions.cs`).
- Mac App Store: not planned (its rules forbid controlling other apps). Notarisation (99 USD a year) only if Mac demand justifies it. Snap Store is the next candidate.
- `.ps1` files stay ASCII and must run in Windows PowerShell 5.1.
