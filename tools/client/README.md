# Generated API client (WP1.2)

`domino-client.js` is generated from the frozen OpenAPI contract. Do not edit it by hand; edit the contract and
regenerate.

```powershell
node tools\client\generate-client.mjs           # write the client and manifest
node tools\client\generate-client.mjs --check   # fail when either is stale
```

The generator reads `contracts/api.openapi.yaml` and `contracts/api-routes.txt`, fails when the route sets or the
operation ids disagree, and writes:

- `tools/client/generated/domino-client.js` - dependency-free ESM, one method per `operationId`, plus
  `DominoApiError` for the structured error envelope. Mutations send the caller's intent unchanged; pass
  `idempotencyKey` and `expectedRevision` when the route needs them.
- `tools/client/generated/client-manifest.json` - the sorted `{ method, path, operationId }` route set used by
  `CTR-10`.

`CTR-10` parses the manifest, the route list and the generated file, so a hand-edited route or a contract change
without regeneration fails the suite.

## Why the web client does not import it

Decision D6 freezes the web client at v1.3 as the lab and marketing demo. The generated client is the seam for the
Domino Rush 2.0 Unity 6 client and for parity fixtures: both can call the same contract without a hand-written
route table. The web client keeps its existing modules until the 2.0 client replaces it.

## Versioning

`contracts/api.openapi.yaml` is **1.0.0** and frozen. The 2.0 routes (`/run/stoke`, blueprints, tower, codex,
commerce) are added additively in a later OpenAPI minor, then regenerated here; removing or changing a v1 route is
not allowed.
