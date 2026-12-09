# ADR-0021: Cap a huge TOPPLE presentation at 2.8 seconds

Status: accepted, 2026-12-09.

## Context

The server timeline is a committed, deterministic record. It advances at a minimum of 8 ms per
stone and then adds fall, reward, stage and summary time. That is fine for a normal sequence, but a
500-stone or 2,000-stone TOPPLE kept the player watching for many seconds. The product owner asked
for a total of roughly 2-3 seconds regardless of the stone count.

The committed run must not change: replay, the audit ledger and the outcome hash depend on the
server timeline. Only the presentation may compress.

## Decision

- `buildToppleScript` keeps building the complete script from the run (every stone, reward, combo,
  reaction, stage and Legacy drop).
- If the finished script is longer than **2,800 ms in Normal** (or **1,120 ms in Fast**, which keeps
  the 40% mode ratio), every cue time, fall time, fall duration and cue duration is scaled by the
  same factor. Order and shared times are preserved, so combo grants still land with their banner
  and the finale still follows every fall.
- Skip is unchanged: zero duration, no cues.
- The scene and camera still run their normal wave; the camera reveal and effects compress with the
  rest. The renderer already draws only visible stones, so a long row remains bounded.
- A completed TOPPLE restores the adaptive quality ceiling (see ADR-0020 follow-up), so the
  compressed sequence cannot leave the canvas soft.

## Consequences

- 500 stones: Normal at most 2.8 s; Fast at most 1.12 s.
- 2,000 stones (the v7 technical cap): the same 2.8 s / 1.12 s.
- The server `AnimationTimeline` in the run is unchanged; a replay and its audit stay identical.
- `JS-TIME-02` checks the cap and ordering on a synthetic 2,000-stone run; `JS-DIR-04` keeps the
  500-stone budget test.
