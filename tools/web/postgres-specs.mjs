// PX-28: run the Postgres-backed specs against a throwaway embedded PostgreSQL 16 cluster.
// Dev-only. Invoked by scripts\check-postgres.ps1.
import { spawn } from 'node:child_process';
import { createServer } from 'node:net';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import EmbeddedPostgres from 'embedded-postgres';

const repo = process.cwd();
const dotnet = process.env.DOMINORUSH_DOTNET || 'dotnet';
const filters = process.argv.slice(2).length > 0 ? process.argv.slice(2) : ['REPO', 'DBR', 'LOAD-01'];

const freePort = () => new Promise((resolve, reject) => {
  const server = createServer();
  server.once('error', reject);
  server.listen(0, '127.0.0.1', () => {
    const port = server.address().port;
    server.close(() => resolve(port));
  });
});

const port = await freePort();
const databaseDir = await mkdtemp(join(tmpdir(), 'domino-pg-'));
const pg = new EmbeddedPostgres({
  databaseDir,
  port,
  user: 'postgres',
  password: 'postgres',
  persistent: false,
  autoRehydrateSymlinks: true,
  initdbFlags: ['--locale=C', '--encoding=UTF8'],
  onLog: () => {},
  onError: (message) => console.error(String(message)),
});

let exitCode = 1;
try {
  console.log(`=== embedded PostgreSQL 16 on 127.0.0.1:${port} (data ${databaseDir})`);
  await pg.initialise();
  await pg.start();
  await pg.createDatabase('dominorush_test');

  const connection = `Host=127.0.0.1;Port=${port};Username=postgres;Password=postgres;Database=dominorush_test`;
  console.log(`=== Postgres-backed specs: ${filters.join(', ')}`);
  exitCode = 0;
  for (const filter of filters) {
    console.log(`--- filter ${filter}`);
    exitCode = await new Promise((resolve, reject) => {
      const child = spawn(
        dotnet,
        ['tests/DominoRush.SpecRunner/bin/Release/net10.0/DominoRush.SpecRunner.dll', '--repo', repo, '--filter', filter],
        { stdio: 'inherit', env: { ...process.env, DOMINORUSH_POSTGRES: connection } },
      );
      child.once('error', reject);
      child.once('exit', (code) => resolve(code ?? 1));
    });
    if (exitCode !== 0) break;
  }
} catch (error) {
  console.error('FAIL  Embedded PostgreSQL or the specs failed:', error);
  exitCode = 1;
} finally {
  try { await pg.stop(); } catch { /* stop is best-effort */ }
  try { await rm(databaseDir, { recursive: true, force: true }); } catch { /* temp dir */ }
}

process.exitCode = exitCode;
