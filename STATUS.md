# Status

**2026-12-09** - open-world policy, pinned SDK restored, full verification green, CI added.

## Verified now

| Check | Result |
|---|---|
| .NET SDK (`global.json` pin) | **10.0.403** installed and used |
| Release build (`dotnet build DominoRush.slnx -c Release`) | succeeded, 0 warnings, 0 errors |
| Spec suite (`DominoRush.SpecRunner`) | **214 / 214 passed** |
| Dependency/hygiene inventory | **4/4** static, **5/5** after build |
| Runtime URL/CDN/font scan | 286 text files, 0 violations |
| Full wrapper (`scripts\offline-check.ps1`) | **5 of 5 stages passed** |
| History | `main` on `github.com/Almogsb/DominoRush`, private |

## Policy

The internal approval gate was withdrawn by the product owner on 2026-12-09. Public packages,
services and tools are allowed under their own licenses. Review the license of a new dependency and
record it in `THIRD_PARTY_NOTICES.md`; never commit secrets, player data or backups. The old
`APPROVED` / `PENDING` rows in `LICENSE_AND_APPROVALS.md` are historical.

## Next work

The roadmap is `docs/ROADMAP.md`; the issue board is the source of truth.

1. **M3 - deployment:** database adapter (#8), identity provider (#9), DNS/TLS (#10), host (#11),
   unattended service (#12), signed packages (#13).
2. **M4 - product:** balance decision B-13 (#14), balance pass (#15), groups/social (#16),
   Splitter (#17), events (#18), engine-only rendering (#20).
3. **M2 - hardening:** protection at rest (#6), SAST/SCA (#7).

CI (`.github/workflows/verify.yml`) runs the same verification on every push and pull request.
