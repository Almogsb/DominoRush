// PX-28: run the Postgres-backed specs against a throwaway embedded PostgreSQL 16 cluster.
// Dev-only. Invoked by scripts\check-postgres.ps1.
import { spawn, spawnSync } from 'node:child_process';
import { createServer } from 'node:net';
import { mkdtemp, readFile, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import EmbeddedPostgres from 'embedded-postgres';
import { pg_ctl } from '@embedded-postgres/windows-x64';

process.exitCode = 1; // the library's exit hook ends the process early on a hang; that must never read as a pass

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

// pg_ctl drops administrator rights first; postgres.exe alone refuses to run on an elevated CI runner.
const logFile = `${databaseDir}.log`;
const control = (...args) => spawnSync(pg_ctl, [...args, '-D', databaseDir, '-w'], { stdio: 'ignore' }).status === 0;

let exitCode = 1;
try {
  console.log(`=== embedded PostgreSQL 16 on 127.0.0.1:${port} (data ${databaseDir})`);
  await pg.initialise();
  if (!control('start', '-l', logFile, '-o', `-p ${port}`)) {
    throw new Error(`PostgreSQL did not start: ${await readFile(logFile, 'utf8').catch(() => 'no server log')}`);
  }
  const client = pg.getPgClient('postgres', '127.0.0.1');
  await client.connect();
  await client.query('CREATE DATABASE dominorush_test');
  await client.end();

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
  control('stop', '-m', 'immediate');
  for (const path of [databaseDir, logFile]) {
    try { await rm(path, { recursive: true, force: true }); } catch { /* temp dir */ }
  }
}

process.exitCode = exitCode;
