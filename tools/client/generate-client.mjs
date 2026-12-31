#!/usr/bin/env node
// WP1.2 (CTR-10): generate the Domino Rush API client from the frozen OpenAPI contract.
//
//   node tools/client/generate-client.mjs          Write tools/client/generated/*.
//   node tools/client/generate-client.mjs --check  Regenerate in memory and exit 1 on drift.
//
// Inputs (read-only):
//   contracts/api.openapi.yaml  OpenAPI 3.1.0, parsed with a small indent-aware line parser.
//   contracts/api-routes.txt    "METHOD /path" per line; lines starting with # are comments.
//
// Outputs:
//   tools/client/generated/domino-client.js        Dependency-free ESM client.
//   tools/client/generated/client-manifest.json    Route table sorted by path then method.
//
// No dependencies. The client never contains a scheme URL; the caller supplies the base URL.

import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const toolDirectory = dirname(fileURLToPath(import.meta.url));
const repositoryRoot = join(toolDirectory, "..", "..");

const CONTRACT_FILE = "contracts/api.openapi.yaml";
const ROUTES_FILE = "contracts/api-routes.txt";
const CLIENT_FILE = "tools/client/generated/domino-client.js";
const MANIFEST_FILE = "tools/client/generated/client-manifest.json";

const HTTP_METHODS = ["get", "post", "put", "delete", "patch"];
const OPERATION_ID_PATTERN = /^[A-Za-z_$][A-Za-z0-9_$]*$/;

class ContractError extends Error {}

function read(relativePath) {
  const absolutePath = join(repositoryRoot, relativePath);
  if (!existsSync(absolutePath)) {
    throw new ContractError(`${relativePath} is missing.`);
  }
  const text = readFileSync(absolutePath, "utf8");
  // The contract files may start with a UTF-8 BOM; it is not part of the first key.
  return text.charCodeAt(0) === 0xfeff ? text.slice(1) : text;
}

// --- contracts/api.openapi.yaml --------------------------------------------
// The contract uses plain indentation: "paths:" -> 2-space "/path:" -> 4-space
// "get|post|put|delete:" -> 6-space "operationId:". Parsing exactly that is
// deterministic and needs no YAML library.
function parseOpenApi(text) {
  const paths = new Map();
  let openapiVersion = null;
  let currentPath = null;
  let currentOperation = null;

  const closeOperation = () => {
    if (currentOperation === null) {
      return;
    }
    if (!currentOperation.operationId) {
      throw new ContractError(
        `${CONTRACT_FILE}: ${currentOperation.method.toUpperCase()} ${currentOperation.path} has no operationId.`,
      );
    }
    paths.get(currentOperation.path).set(currentOperation.method, currentOperation);
    currentOperation = null;
  };

  for (const line of text.split(/\r?\n/)) {
    if (openapiVersion === null) {
      const version = /^openapi:\s*(\S+)\s*$/.exec(line);
      if (version) {
        openapiVersion = version[1];
        continue;
      }
    }

    const pathMatch = /^ {2}(\/\S*):\s*$/.exec(line);
    if (pathMatch) {
      closeOperation();
      currentPath = pathMatch[1];
      if (paths.has(currentPath)) {
        throw new ContractError(`${CONTRACT_FILE}: ${currentPath} is declared twice.`);
      }
      paths.set(currentPath, new Map());
      continue;
    }

    const methodMatch = /^ {4}([a-z]+):\s*$/.exec(line);
    if (currentPath !== null && methodMatch && HTTP_METHODS.includes(methodMatch[1])) {
      closeOperation();
      const method = methodMatch[1];
      if (paths.get(currentPath).has(method)) {
        throw new ContractError(`${CONTRACT_FILE}: ${method.toUpperCase()} ${currentPath} is declared twice.`);
      }
      currentOperation = { path: currentPath, method, operationId: "", summary: "" };
      continue;
    }

    if (currentOperation !== null) {
      const operationId = /^ {6}operationId:\s*(\S+)\s*$/.exec(line);
      if (operationId) {
        currentOperation.operationId = operationId[1];
        continue;
      }
      const summary = /^ {6}summary:\s*(.+?)\s*$/.exec(line);
      if (summary) {
        currentOperation.summary = summary[1];
      }
    }
  }

  closeOperation();

  if (openapiVersion === null) {
    throw new ContractError(`${CONTRACT_FILE}: the "openapi:" version line was not found.`);
  }

  const operations = [];
  for (const [path, methods] of paths) {
    for (const [method, operation] of methods) {
      if (!OPERATION_ID_PATTERN.test(operation.operationId)) {
        throw new ContractError(
          `${CONTRACT_FILE}: ${method.toUpperCase()} ${path} has an invalid operationId "${operation.operationId}".`,
        );
      }
      operations.push({ method: method.toUpperCase(), path, operationId: operation.operationId, summary: operation.summary });
    }
  }

  const seen = new Map();
  for (const operation of operations) {
    const previous = seen.get(operation.operationId);
    if (previous) {
      throw new ContractError(
        `${CONTRACT_FILE}: operationId "${operation.operationId}" is used by both ${previous} and ${operation.method} ${operation.path}.`,
      );
    }
    seen.set(operation.operationId, `${operation.method} ${operation.path}`);
  }

  if (operations.length === 0) {
    throw new ContractError(`${CONTRACT_FILE}: no operations were found; the parser is stale.`);
  }

  return { openapiVersion, operations };
}

// --- contracts/api-routes.txt ---------------------------------------------
function parseRoutes(text) {
  const routes = [];
  for (const raw of text.split(/\r?\n/)) {
    const line = raw.trim();
    if (line.length === 0 || line.startsWith("#")) {
      continue;
    }
    const match = /^([A-Za-z]+)\s+(\/\S*)$/.exec(line);
    if (!match) {
      throw new ContractError(`${ROUTES_FILE}: cannot parse "${line}".`);
    }
    routes.push({ method: match[1].toUpperCase(), path: match[2] });
  }

  if (routes.length === 0) {
    throw new ContractError(`${ROUTES_FILE}: no routes were found.`);
  }

  const seen = new Set();
  for (const route of routes) {
    const key = `${route.method} ${route.path}`;
    if (seen.has(key)) {
      throw new ContractError(`${ROUTES_FILE}: ${key} is declared twice.`);
    }
    seen.add(key);
  }

  return routes;
}

// --- route parity ----------------------------------------------------------
function compareRoutes(operations, routes) {
  const contractKeys = new Set(operations.map((operation) => `${operation.method} ${operation.path}`));
  const routeKeys = new Set(routes.map((route) => `${route.method} ${route.path}`));

  const missing = [...routeKeys].filter((key) => !contractKeys.has(key)).sort();
  const extra = [...contractKeys].filter((key) => !routeKeys.has(key)).sort();

  if (missing.length > 0 || extra.length > 0) {
    const problems = [
      ...missing.map((key) => `  ${ROUTES_FILE} declares ${key}, which ${CONTRACT_FILE} does not.`),
      ...extra.map((key) => `  ${CONTRACT_FILE} declares ${key}, which ${ROUTES_FILE} does not.`),
    ];
    throw new ContractError(`the route sets disagree:\n${problems.join("\n")}`);
  }

  return sortOperations(operations);
}

function sortOperations(operations) {
  return operations.slice().sort((left, right) => {
    if (left.path !== right.path) {
      return left.path < right.path ? -1 : 1;
    }
    if (left.method !== right.method) {
      return left.method < right.method ? -1 : 1;
    }
    return left.operationId < right.operationId ? -1 : 1;
  });
}

// --- generated client ------------------------------------------------------
function buildClientSource(openapiVersion, operations) {
  const operationsBlock = operations
    .map((operation) => `  { method: ${quote(operation.method)}, path: ${quote(operation.path)}, operationId: ${quote(operation.operationId)} },`)
    .join("\n");

  const methodsBlock = operations
    .map((operation) => {
      const summary = operation.summary ? `\n   * ${operation.summary}` : "";
      return [
        "  /**",
        `   * ${operation.method} ${operation.path}${summary}`,
        "   */",
        `  ${operation.operationId}({ pathParams, query, body, idempotencyKey, expectedRevision, headers } = {}) {`,
        `    return this.request(${quote(operation.method)}, ${quote(operation.path)}, { pathParams, query, body, idempotencyKey, expectedRevision, headers });`,
        "  }",
      ].join("\n");
    })
    .join("\n\n");

  return `// Generated by tools/client/generate-client.mjs from ${CONTRACT_FILE}; do not edit by hand.
// OpenAPI ${openapiVersion}. Every operationId below is one method on DominoClient.
// Dependency-free ESM: no imports and no scheme URL; the caller supplies the base URL.
// Mutations send the caller's intent object unchanged, plus expectedRevision and Idempotency-Key
// when supplied. Errors surface as DominoApiError built from the structured ErrorEnvelope.

export const OPERATIONS = Object.freeze([
${operationsBlock}
]);

export class DominoApiError extends Error {
  constructor({ status, code, message, correlationId = null, details = null }) {
    super(message);
    this.name = "DominoApiError";
    this.status = status;
    this.code = code;
    this.correlationId = correlationId;
    this.details = details;
  }

  static fromResponse(status, body) {
    const envelope = body && typeof body === "object" ? body.error : undefined;
    const error = envelope && typeof envelope === "object" ? envelope : {};
    return new DominoApiError({
      status,
      code: typeof error.code === "string" ? error.code : "unknown_error",
      message: typeof error.message === "string" ? error.message : "HTTP " + status,
      correlationId: typeof error.correlationId === "string" ? error.correlationId : null,
      details: error.details === undefined ? null : error.details,
    });
  }
}

export class DominoClient {
  static operations = OPERATIONS;

  constructor({ baseUrl, fetchImpl = fetch, headers = {} } = {}) {
    if (typeof baseUrl !== "string" || baseUrl.length === 0) {
      throw new TypeError("DominoClient needs a baseUrl, for example the loopback URL the server prints at start.");
    }
    this.baseUrl = baseUrl.replace(/\\/+$/, "");
    this.fetchImpl = fetchImpl;
    this.headers = { ...headers };
  }

  async request(method, pathTemplate, { pathParams, query, body, idempotencyKey, expectedRevision, headers } = {}) {
    const target = this.baseUrl + fillPath(pathTemplate, pathParams) + toQueryString(query);
    const requestHeaders = { Accept: "application/json", ...this.headers, ...headers };
    const payload = withExpectedRevision(body, expectedRevision);
    if (payload !== undefined) {
      requestHeaders["Content-Type"] = "application/json";
    }
    if (idempotencyKey !== undefined && idempotencyKey !== null) {
      requestHeaders["Idempotency-Key"] = String(idempotencyKey);
    }

    const response = await this.fetchImpl(target, {
      method,
      headers: requestHeaders,
      body: payload === undefined ? undefined : JSON.stringify(payload),
      credentials: "same-origin",
    });

    if (!response.ok) {
      throw DominoApiError.fromResponse(response.status, await readBody(response));
    }
    if (response.status === 204) {
      return undefined;
    }

    const contentType = contentTypes(response);
    if (contentType.includes("application/json")) {
      return response.json();
    }
    return response.text();
  }

${methodsBlock}
}

function fillPath(pathTemplate, pathParams) {
  return pathTemplate.replace(/\\{([^{}]+)\\}/g, (placeholder, name) => {
    const value = pathParams === undefined ? undefined : pathParams[name];
    if (value === undefined || value === null) {
      throw new TypeError("Missing path parameter: " + name);
    }
    return encodeURIComponent(String(value));
  });
}

function toQueryString(query) {
  if (query === undefined || query === null) {
    return "";
  }
  const pairs = [];
  for (const [key, value] of Object.entries(query)) {
    if (value === undefined || value === null) {
      continue;
    }
    if (Array.isArray(value)) {
      for (const item of value) {
        if (item !== undefined && item !== null) {
          pairs.push([key, item]);
        }
      }
      continue;
    }
    pairs.push([key, value]);
  }
  if (pairs.length === 0) {
    return "";
  }
  return "?" + pairs.map(([key, value]) => encodeURIComponent(key) + "=" + encodeURIComponent(String(value))).join("&");
}

// The body is exactly the caller's intent object; expectedRevision is the only field added.
function withExpectedRevision(body, expectedRevision) {
  if (expectedRevision === undefined) {
    return body;
  }
  return { ...(body === undefined || body === null ? {} : body), expectedRevision };
}

function contentTypes(response) {
  if (response.headers === undefined || typeof response.headers.get !== "function") {
    return "";
  }
  return response.headers.get("content-type") ?? "";
}

async function readBody(response) {
  try {
    return await response.json();
  } catch {
    return null;
  }
}
`;
}

function quote(value) {
  return JSON.stringify(value);
}

function buildManifest(openapiVersion, operations) {
  return (
    JSON.stringify(
      {
        generatedFrom: CONTRACT_FILE,
        openapiVersion,
        routes: operations.map(({ method, path, operationId }) => ({ method, path, operationId })),
      },
      null,
      2,
    ) + "\n"
  );
}

// --- outputs ---------------------------------------------------------------
function generate() {
  const openapi = parseOpenApi(read(CONTRACT_FILE));
  const routes = parseRoutes(read(ROUTES_FILE));
  const operations = compareRoutes(openapi.operations, routes);

  return new Map([
    [CLIENT_FILE, buildClientSource(openapi.openapiVersion, operations)],
    [MANIFEST_FILE, buildManifest(openapi.openapiVersion, operations)],
  ]);
}

function normalize(text) {
  return text.replace(/\r\n/g, "\n").trimEnd();
}

function run() {
  const check = process.argv.slice(2).includes("--check");
  let outputs;
  try {
    outputs = generate();
  } catch (error) {
    if (error instanceof ContractError) {
      console.error(`generate-client: ${error.message}`);
      return 1;
    }
    throw error;
  }

  if (check) {
    const drift = [];
    for (const [relativePath, expected] of outputs) {
      const absolutePath = join(repositoryRoot, relativePath);
      if (!existsSync(absolutePath)) {
        drift.push(`DRIFT  ${relativePath} is missing; run node tools/client/generate-client.mjs.`);
        continue;
      }
      if (normalize(readFileSync(absolutePath, "utf8")) !== normalize(expected)) {
        drift.push(`DRIFT  ${relativePath} is stale; run node tools/client/generate-client.mjs.`);
      }
    }

    if (drift.length > 0) {
      for (const line of drift) {
        console.log(line);
      }
      return 1;
    }

    const routeCount = outputs.get(MANIFEST_FILE).match(/"operationId"/g).length;
    console.log(`Generated client is current: ${routeCount} routes, ${routeCount} operationIds.`);
    return 0;
  }

  for (const [relativePath, content] of outputs) {
    const absolutePath = join(repositoryRoot, relativePath);
    mkdirSync(dirname(absolutePath), { recursive: true });
    writeFileSync(absolutePath, content, "utf8");
    console.log(`Wrote ${relativePath}.`);
  }
  console.log(`Generated ${outputs.get(MANIFEST_FILE).match(/"operationId"/g).length} operations from ${CONTRACT_FILE}.`);
  return 0;
}

process.exit(run());
