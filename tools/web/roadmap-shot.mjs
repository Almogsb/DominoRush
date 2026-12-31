import { existsSync } from 'node:fs';
import { chromium } from 'playwright-core';
const edge = ['C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe','C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe'].find((p)=>existsSync(p));
const browser = await chromium.launch({ executablePath: edge, headless: true });
const page = await browser.newPage({ viewport: { width: 390, height: 844 }, deviceScaleFactor: 2 });
const errors=[]; page.on('pageerror', e=>errors.push(String(e))); page.on('console', m=>{ if(m.type()==='error') errors.push(m.text()); });
await page.goto('http://localhost:5086/', { waitUntil:'networkidle', timeout:30000 });
await page.waitForTimeout(1200);
const info = await page.evaluate(() => ({
  phase: document.getElementById('phase')?.textContent,
  head: document.getElementById('headline')?.textContent,
  percent: document.getElementById('readiness-percent')?.textContent,
  tasks: document.querySelectorAll('#task-list .task-card').length,
  phases: document.querySelectorAll('#phase-list li').length,
  plans: document.querySelectorAll('#plan-list .plan-row').length,
  blockers: document.querySelectorAll('#blocker-list li').length,
  busy: document.getElementById('main')?.getAttribute('aria-busy'),
  stale: !document.getElementById('stale-banner')?.hidden,
}));
await page.screenshot({ path:'C:\\Users\\almog\\AppData\\Local\\Temp\\kilo\\roadmap-mobile.png', fullPage:true });
const desktop = await browser.newPage({ viewport:{ width:1440, height:1000 }, deviceScaleFactor:1 });
desktop.on('pageerror', e=>errors.push(String(e)));
await desktop.goto('http://localhost:5086/', { waitUntil:'networkidle', timeout:30000 });
await desktop.waitForTimeout(800);
await desktop.screenshot({ path:'C:\\Users\\almog\\AppData\\Local\\Temp\\kilo\\roadmap-desktop.png', fullPage:true });
console.log(JSON.stringify({ info, errors }, null, 2));
await browser.close();
