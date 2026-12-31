# 0047 - 3D Tower and 3D Rocco with a bundled Three.js WebGL2 engine

Status: Accepted (2026-12-21)

## Context

The first 3D owner tower and Rocco mascot were Canvas 2D drawings. The gallery needs the Tower and the mascot to feel
like the same bright toy world as the line scene: glossy vinyl materials, cyan sky, green toy island, gold/cream stone,
soft shadows and real depth. The client is offline-first with a self-only CSP, so no CDN or runtime network fetch is
allowed.

## Decision

1. **Engine:** Three.js r160 (MIT) is vendored at `wwwroot/visual/vendor/three.module.min.js` with
   `three.LICENSE.txt`, listed in `THIRD_PARTY_NOTICES.md` and in the service-worker shell. The minified build was taken
   from the official npm tarball; one console-warning URL was replaced with plain text so the runtime URL scan stays
   clean.
2. **Shared helper (`js/line/gfx3d.js`):** WebGL2 capability probe, ACES-tone-mapped `WebGLRenderer`, generated
   equirectangular sky/environment + PMREM, PBR material helper, rounded-box/shield/star geometry, blob shadow and glow
   textures, and deep disposal. No game state, API, clock or storage is read here.
3. **Tower (`tower-scene.js`):** a procedural Three.js 3D diorama driven only by the committed `TowerView`:
   - floating toy island with a checkerboard domino plaza, domino stepping-stone path, trees, flowers, chest, coins and
     lanterns; clouds, floating distant islands, sparkle dust and a sun glow;
   - five stacked tiers (Base, Gallery, Pillar, Crown, Summit) whose height, width, windows, banners, crenellations,
     balcony, turrets, gold bands, gem medallions and shields scale with each zone's level; a glass lantern dome,
     rotating crystal, flag and halo finish the Summit;
   - PBR clearcoat materials + directional sun shadows; raycast clicking selects a zone, horizontal drag orbits the
     camera, idle orbit/parallax and animated banners/tail/crystal keep the scene alive;
   - upgrade/repair/collect trigger a golden selection ring/pointer, particle bursts and tier bounce.
4. **Rocco (`rocco.js`):** a transparent-canvas 3D raccoon with big glossy eyes, blue-grey fur, cream muzzle/belly,
   mask stripe, pink nose/cheeks/ears, chunky striped tail, satchel, and five named outfits (`outfit-explorer`,
   `outfit-pirate`, `outfit-chef`, `outfit-builder`, `outfit-astro`). He blinks, waves, twitches ears, follows the
   pointer with his head and bobs; each outfit is a named Three.js group toggled without recreating the renderer.
5. **Fallbacks:** `tower-scene-2d.js` (the previous Canvas 2D tower) and the compact vector Rocco in `rocco.js` take over
   when WebGL2 is unavailable or initialization fails. `prefers-reduced-motion` renders static poses with no idle loop.
   Rocco's canvas is transparent and pauses when off-screen or the tab is hidden.
6. **Tests/build:** `LIN-23` guards the vendored engine, license notice, shell precache, PBR/PMREM usage, shadows and both
   fallbacks. `check-web` stays clean: the vendor file lives under `/visual/` (not linted as app source), while the
   scene modules are linted.

## Consequences

- The Tower is a real 3D diorama matching the main line palette and toy material language, and Rocco is a 3D mascot in
  the same world; both degrade gracefully on software/old GPUs.
- Page open/close disposes renderers and calls `forceContextLoss()` so repeated Tower visits never exhaust WebGL
  contexts.
- No runtime request leaves the origin; the bundle adds ~670 KB of cached static JS (precached in the PWA shell).
