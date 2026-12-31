import { existsSync } from 'node:fs';
import { chromium } from 'playwright-core';
const edge = ['C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe','C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe'].find((p)=>existsSync(p));
const browser = await chromium.launch({ executablePath: edge, headless: true });
const page = await browser.newPage({ viewport:{width:390,height:844} });
await page.goto('http://localhost:5086/', {waitUntil:'networkidle'});
await page.waitForTimeout(500);
console.log(await page.evaluate(()=>({heroes:document.querySelectorAll('.hero').length, mains:document.querySelectorAll('main').length, height:document.body.scrollHeight, tasks:document.querySelectorAll('.task-card').length, done:document.querySelectorAll('details.card').length})));
await browser.close();
