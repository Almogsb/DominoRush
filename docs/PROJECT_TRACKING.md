# Project tracking

How progress is recorded and reviewed. The short current snapshot is `STATUS.md`; the staged plan
is `docs/ROADMAP.md`; the historical execution record is `TASKS.md`.

## Repository and branches

- Repository: `github.com/Almogsb/DominoRush` (private).
- Default branch: `main`. Nothing merges to `main` without a passing verification run.
- Work branches: `feat/<short-name>`, `fix/<short-name>`, `docs/<short-name>`, `chore/<short-name>`.
- Commit messages use Conventional Commits, for example `feat(battle): ...`, `fix(audit): ...`,
  `docs(roadmap): ...`.

## Milestones

| Milestone | Purpose |
|---|---|
| M1 - Baseline and verification | Repository baseline, approved build environment, CI |
| M2 - Hardening and release candidate | Close Phase 5 evidence gaps, package an RC |
| M3 - Shared pilot enablement | Database, identity, DNS/TLS, host, service and signing |
| M4 - Gameplay and content | Balance decisions and the deferred feature backlog |
| M5 - Public production readiness | Legal, privacy and public hosting |

## Labels

| Label | Meaning |
|---|---|
| `area:build`, `area:ci`, `area:compliance`, `area:security`, `area:gameplay`, `area:content`, `area:operations` | What the issue touches |
| `priority:P0` | Blocks all verification |
| `priority:P1` | Next milestone |
| `priority:P2` | Later |
| `status:blocked` | Waiting on a credential, a host or another external input (no approval gate) |
| `status:ready` | Ready to pick up; no external blocker |
| `status:needs-decision` | Needs a product-owner decision |
| `status:out-of-scope` | No longer used after the 2026-12-09 open-world policy; kept for history |
| `balance` | A question from `docs/BALANCING_TODO.md` |

## Issue lifecycle

1. The issue states the outcome and the acceptance criteria. For a balance question it names the
   default and the config key. For a deployment item it names the host, credential or service.
2. Work happens on a branch. Code changes include the spec that proves them.
3. The pull request links the issue (`Closes #N`) and lists the verification that ran.
4. A failing spec, dependency inventory or URL scan blocks the merge.
5. When merged, the issue is closed and `STATUS.md` is updated if the state changed.

## Verification

Run from the repository root, in this order:

```powershell
# 1. Environment and inventory (no network)
powershell -ExecutionPolicy Bypass -File scripts\approval-inventory.ps1
powershell -ExecutionPolicy Bypass -File scripts\scan-urls.ps1
powershell -ExecutionPolicy Bypass -File scripts\security-scan.ps1   # inventory + URL scan + NuGet vulnerabilities

# 2. Offline build and full spec suite
. .\scripts\offline-env.ps1
dotnet build DominoRush.slnx -c Release --disable-build-servers
dotnet tests\DominoRush.SpecRunner\bin\Release\net10.0\DominoRush.SpecRunner.dll
```

Expected: dependency inventory 4/4 static and 5/5 after build, URL scan 0 violations, 352/352 specs.
The full wrapper is `scripts\offline-check.ps1`; CI runs it on every push (`.github/workflows/verify.yml`).
`LOAD-01` keeps its correctness checks strict everywhere; its latency ceiling is 2 s locally and
`DOMINORUSH_LOAD_P95_MS=15000` on a shared CI runner, because the runner is slower than a developer
machine. One of three attempts must stay under it, so a pause of a busy disk does not fail the run.
The spec runner also starts the installed Edge headless for `VIS-03`, so the machine needs
Microsoft Edge and no network; set `DOMINORUSH_EDGE` to override the path.

## Gate, health and preview review

No gate passes on a document alone. A gate uses `docs/dashboard/GATE_TEMPLATE.md` and needs a written
standard, an automated check, a dashboard or drill, and a named owner. The Project Health Score
(`docs/dashboard/HEALTH_SCORE.md`, state in `docs/dashboard/project-state.json`) is refreshed with
`scripts\sync-dashboard.ps1`. Every gate also attaches a preview artifact: a live URL or a dated
`preview-shots.ps1` set with its manifest, reviewed by a named person. Gate phases and exit criteria
are in `docs/GA_ROADMAP.md`; bundles live in `docs/parallel/gates/`.

## Releases

- Push a tag `v<version>` (for example `v0.7.0`) to build and publish a GitHub release with the
  package zip and its manifest. The release notes record the manifest SHA-256.
- Or run the `release` workflow manually with a version; it builds, uploads the package as a
  workflow artifact and does not create a release.
- Install with `scripts\install-release.ps1 -ExpectedManifestSha256 <sha>` to pin the package.

## Status updates

- `STATUS.md` is the current snapshot: date, verified evidence, open blockers grouped by milestone,
  and the next actions. Update it when a milestone starts or a blocker clears.
- Do not rewrite `TASKS.md` history. Tick a box only when its evidence exists.
- Issue comments carry decisions and evidence links; the roadmap stays a plan.








