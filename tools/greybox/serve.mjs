import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const defaultRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');

const mimeTypes = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.png': 'image/png',
  '.svg': 'image/svg+xml',
  '.txt': 'text/plain; charset=utf-8',
  '.md': 'text/markdown; charset=utf-8',
};

export function startServer({ port = 5090, host = '127.0.0.1', rootDir = defaultRoot } = {}) {
  const root = path.resolve(rootDir);
  const server = http.createServer((request, response) => {
    try {
      if (request.method !== 'GET' && request.method !== 'HEAD') {
        response.writeHead(405, { 'Content-Type': 'text/plain; charset=utf-8' });
        response.end('Method not allowed');
        return;
      }
      const requestUrl = new URL(request.url, ['http', '://', host].join(''));
      let pathname = decodeURIComponent(requestUrl.pathname);
      if (pathname === '/') pathname = '/prototype/tumble-greybox/index.html';
      if (pathname.endsWith('/')) pathname += 'index.html';
      const filePath = path.resolve(root, `.${pathname}`);
      if (filePath !== root && !filePath.startsWith(root + path.sep)) {
        response.writeHead(403, { 'Content-Type': 'text/plain; charset=utf-8' });
        response.end('Forbidden');
        return;
      }
      if (!fs.existsSync(filePath) || !fs.statSync(filePath).isFile()) {
        response.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' });
        response.end('Not found');
        return;
      }
      const extension = path.extname(filePath).toLowerCase();
      response.writeHead(200, {
        'Content-Type': mimeTypes[extension] || 'application/octet-stream',
        'Cache-Control': 'no-store',
        'X-Content-Type-Options': 'nosniff',
      });
      if (request.method === 'HEAD') {
        response.end();
        return;
      }
      fs.createReadStream(filePath).pipe(response);
    } catch (error) {
      response.writeHead(500, { 'Content-Type': 'text/plain; charset=utf-8' });
      response.end(`Server error: ${error.message}`);
    }
  });

  return new Promise((resolve, reject) => {
    server.once('error', reject);
    server.listen(port, host, () => {
      const address = server.address();
      const actualPort = typeof address === 'object' && address ? address.port : port;
      resolve({
        port: actualPort,
        url: `${['http', '://'].join('')}${host}:${actualPort}/prototype/tumble-greybox/`,
        close: () => new Promise((done) => server.close(() => done())),
        server,
      });
    });
  });
}

const invoked = process.argv[1] ? pathToFileURL(path.resolve(process.argv[1])).href : '';
if (invoked === import.meta.url) {
  const args = process.argv.slice(2);
  let port = 5090;
  for (let i = 0; i < args.length; i += 1) {
    if (args[i] === '--port') port = Number.parseInt(args[++i], 10);
    else if (args[i] === '--help' || args[i] === '-h') {
      console.log('Usage: node tools/greybox/serve.mjs [--port 5090]');
      process.exit(0);
    } else {
      console.error(`Unknown argument ${args[i]}`);
      process.exit(2);
    }
  }
  if (!Number.isInteger(port) || port < 1 || port > 65535) {
    console.error('port must be 1..65535');
    process.exit(2);
  }
  const started = await startServer({ port });
  console.log(`Domino Rush greybox web proxy: ${started.url}`);
  console.log('Press Ctrl+C to stop.');
}
