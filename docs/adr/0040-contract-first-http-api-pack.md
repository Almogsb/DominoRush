# ADR-0040: Contract-first HTTP API pack and stable error registry

Status: accepted, 2026-12-14.

## Context

The client and server share hand-written JavaScript and C# records with no contract file. Error codes
are enum names, the wire format is whatever the domain record serializes to, and nothing fails when a
route is added, renamed or removed. Eight parallel lanes cannot safely change the API surface without
a frozen, verifiable contract.

## Decision

1. `contracts/` is the contract pack:
   - `contracts/http-api.md` - the human contract: global rules, every method and path, intent fields,
     success shape and notes.
   - `contracts/api.openapi.yaml` - OpenAPI 3.1 for the same route set. Version 0.1 is a draft: the
     paths, methods, request schemas and error envelope are typed; deep read models still reference the
     server records and are typed in the PX-03 follow-up.
   - `contracts/error-codes.md` - the stable code registry, status mapping and retryability.
   - `contracts/api-routes.txt` - generated route inventory.
2. `scripts/check-api-contract.ps1` extracts the mapped endpoints from
   `src/DominoRush.Server/Http/*.cs` and fails when the route file, the OpenAPI file or the human
   contract disagree, or when a `GameErrorCode` is missing from the registry. `-Update` regenerates
   only the route inventory.
3. Additive changes stay in `/api/v1`. A breaking change needs `/api/v2`, a generated-client version
   bump and contract tests (CTR-01).
4. The contract freezes at G0. After that, a change is a versioned event reviewed by the contract
   owner; the generated client and contract tests make drift visible in the same PR.

## Consequences

- A new endpoint cannot ship undocumented: the check fails until the contract and OpenAPI file list it.
- Deep response typing is explicitly unfinished in v0.1; the draft status prevents anyone from
  treating it as a generated-client source. PX-03 closes this before the client is generated.
- Bearer authentication stays for tooling and load tests; the game client moves to the BFF cookie
  (PX-06) without changing the route contract.
