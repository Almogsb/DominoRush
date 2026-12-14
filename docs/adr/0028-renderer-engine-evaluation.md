# ADR-0028: Renderer engine evaluation

Status: accepted, 2026-12-09.

## Decision

The Canvas 2D renderer stays the production renderer for v1. No engine is adopted now: an engine adds
a license/export-template decision, a large asset pipeline and a second presentation adapter, while the
current renderer already meets the visual, accessibility and performance budgets.

If a later product decision requests real 3D, PBR, shadows, GPU particles or a native mobile build, the
candidate engine and its exact version must first be recorded as a dependency with a license review.
The Canvas renderer contract (`js/render/contract.js`) and the deterministic director stay the seam; an
engine adapter must pass the same presentation specs and never change game state.

## Consequences

- `docs/VISUAL_ARCHITECTURE.md` remains authoritative.
- Engine-only work is tracked by #20 and is not a v1 gap.
- A migration would need a written spec, asset provenance, export templates and mobile/store accounts.
