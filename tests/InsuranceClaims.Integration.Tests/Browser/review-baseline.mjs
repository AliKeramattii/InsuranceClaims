// Visual and performance baseline against a running Start-VisualReview host. Local synthetic data only.
// Reads staff passwords and the development one-time code from the host's own console log, and never
// prints them. Writes screenshots and JSON results to IC_REVIEW_OUT.
//
//   IC_REVIEW_ORIGIN  https://localhost:7543        IC_REVIEW_LOG   host console log (required)
//   IC_REVIEW_OUT     output folder (required)       IC_REVIEW_TASK  visual | perf | smoke (default visual)
//   IC_REVIEW_MOUNT   /insuranceclaims when mounted  IC_REVIEW_LABEL dataset label written into the results
//   IC_TEST_CHROME    optional Chrome executable     IC_REVIEW_ROLES comma list to limit visual roles
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { mkdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import path from 'node:path';
import { openSection } from './case-sections.mjs';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');
const env = process.env;
const origin = env.IC_REVIEW_ORIGIN ?? 'https://localhost:7543';
const mount = env.IC_REVIEW_MOUNT ?? '';
const app = origin + mount;
const logPath = env.IC_REVIEW_LOG;
const out = env.IC_REVIEW_OUT;
const task = env.IC_REVIEW_TASK ?? 'visual';
assert.ok(logPath && out, 'IC_REVIEW_LOG and IC_REVIEW_OUT are required');
assert.ok(new URL(origin).hostname === 'localhost', 'Only a local review host is measured');
mkdirSync(out, { recursive: true });

const scenario = n => `5ce0a000-0000-4000-8000-${String(n).padStart(12, '0')}`;
const assignment = n => `5ce0a000-0000-4000-8001-${String(n).padStart(12, '0')}`;
const viewports = [[360, 800], [390, 844], [768, 1024], [1440, 1024]];
const log = () => readFileSync(logPath, 'utf8');
const database = /Synthetic LocalDB: (InsuranceClaims_Review_[0-9a-f]{32})/.exec(log())?.[1];

function accounts() {
    const staff = {}, personal = {};
    for (const line of log().split(/\r?\n/)) {
        let m = /^Staff (\S+)@example\.invalid (\S+)$/.exec(line);
        if (m) staff[m[1]] = { login: m[1] + '@example.invalid', password: m[2] };
        m = /^Personal (\w+) (\d{11})$/.exec(line);
        if (m) personal[m[1]] ??= m[2];
    }
    return { staff, personal };
}

async function nextCode(since) {
    for (let i = 0; i < 150; i++) {
        const text = log().slice(since);
        const codes = [...text.matchAll(/One-time code: (\d+)/g)];
        if (codes.length) return codes.at(-1)[1];
        await new Promise(r => setTimeout(r, 100));
    }
    throw new Error('No development one-time code appeared in the host log');
}

const launch = () => chromium.launch({ executablePath: env.IC_TEST_CHROME || undefined, headless: true });

// Counts API requests in flight so a page counts as ready only when its data has arrived.
function track(page) {
    const state = { inflight: 0, last: performance.now(), lastEnd: 0, api: [] };
    const isApi = url => new URL(url).pathname.startsWith(mount + '/api/');
    page.on('request', r => { if (isApi(r.url())) { state.inflight++; state.last = performance.now(); } });
    const done = async (r, failed) => {
        if (!isApi(r.url())) return;
        state.inflight = Math.max(0, state.inflight - 1);
        state.last = performance.now();
        state.lastEnd = performance.now();
        const t = r.timing();
        const response = failed ? null : await r.response().catch(() => null);
        const size = response ? (await response.body().catch(() => null))?.length ?? NaN : NaN;
        state.api.push({
            method: r.method(), path: new URL(r.url()).pathname.slice(mount.length).replace(/[0-9a-f]{8}-[0-9a-f-]{27}/g, ':id'),
            query: new URL(r.url()).search ? '?…' : '', status: response?.status() ?? 0,
            ms: t.responseEnd > 0 ? Math.round(t.responseEnd - t.requestStart) : null, bytes: Number.isFinite(size) ? size : null,
        });
    };
    page.on('requestfinished', r => done(r, false));
    page.on('requestfailed', r => done(r, true));
    return state;
}

async function quiet(page, state, timeout = 20000) {
    const start = performance.now();
    while (performance.now() - start < timeout) {
        if (state.inflight === 0 && performance.now() - state.last > 350) {
            const busy = await page.evaluate(() => !!document.querySelector('.spinner:not([hidden]), [aria-busy="true"]:not(button)')).catch(() => false);
            if (!busy) return Math.round(performance.now() - start);
        }
        await page.waitForTimeout(50);
    }
    return null;
}

async function signIn(page, state, role, staff, personal) {
    // The host allows ten auth requests a minute per address and one code per mobile a minute;
    // a scripted pass over many roles waits that window out instead of failing.
    for (let attempt = 1; ; attempt++) {
        try { return await signInOnce(page, state, role, staff, personal); }
        catch (error) {
            const text = await page.locator('body').innerText().catch(() => '');
            if (attempt >= 3 || !/تعداد تلاش‌ها زیاد است|یک دقیقه صبر کنید/.test(text)) throw error;
            console.log(`rate limited at ${role}; waiting 62 s (attempt ${attempt})`);
            await page.waitForTimeout(62000);
        }
    }
}

async function signInOnce(page, state, role, staff, personal) {
    if (role === 'Owner' || role === 'Representative') {
        await page.goto(app + '/b/test-a/sign-in?personal=true');
        await page.locator('#personal-mobile').waitFor();
        await page.fill('#personal-mobile', personal[role]);
        const mark = statSync(logPath).size;
        await page.locator('form:has(#personal-mobile) button[type=submit]').click();
        await page.locator('#personal-code').waitFor({ timeout: 15000 }).catch(async error => {
            await page.screenshot({ path: path.join(out, 'personal-failure.png') });
            const text = (await page.locator('body').innerText()).replace(/\d{6,}/g, '[n]').slice(0, 400);
            throw new Error('Personal code step did not appear: ' + text, { cause: error });
        });
        await page.fill('#personal-code', await nextCode(mark));
        await page.locator('form:has(#personal-code) button[type=submit]').click();
        // The personal panel replaces the form on the same address.
        await page.locator('#personal-code').waitFor({ state: 'detached', timeout: 20000 });
        await quiet(page, state);
        return;
    } else {
        const account = staff[role];
        assert.ok(account, `No synthetic account for ${role}`);
        await page.goto(app + (role === 'platform' ? '/sign-in?platform=true' : '/sign-in'));
        await page.locator('#login').waitFor().catch(async error => {
            await page.screenshot({ path: path.join(out, `staff-failure-${role}.png`) });
            throw error;
        });
        await page.fill('#login', account.login);
        await page.fill('#password', account.password);
        await page.fill('#captcha', 'dev-captcha-pass');
        const mark = statSync(logPath).size;
        await page.locator('#credentials-form button[type=submit]').click();
        for (let i = 0; i < 200; i++) {
            if (!/\/sign-in/.test(new URL(page.url()).pathname)) break;
            if (await page.locator('#code').isVisible().catch(() => false)) {
                await page.fill('#code', await nextCode(mark));
                await page.locator('#code-form button[type=submit]').click();
                await page.waitForURL(u => !/\/sign-in/.test(u.pathname), { timeout: 20000 });
                break;
            }
            const radio = page.locator('input[name=membership]').first();
            if (await radio.isVisible().catch(() => false) && !(await radio.isChecked())) {
                await radio.check();
                await page.locator('#credentials-form button[type=submit]').click();
            }
            await page.waitForTimeout(100);
        }
    }
    await page.waitForURL(u => !/\/sign-in/.test(u.pathname), { timeout: 20000 });
    await quiet(page, state);
}

// Rendered checks shared by every page: overflow, unnamed controls, small targets, Latin digits, headings.
function audit() {
    const visible = e => { const r = e.getBoundingClientRect(); const s = getComputedStyle(e); return r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none'; };
    const name = e => (e.getAttribute('aria-label') || (e.getAttribute('aria-labelledby') || '').split(' ').map(id => document.getElementById(id)?.textContent ?? '').join('')
        || e.textContent || e.getAttribute('title') || e.querySelector('img')?.alt || (e.id && document.querySelector(`label[for="${e.id}"]`)?.textContent)
        || e.closest('label')?.textContent || '').trim();
    const controls = [...document.querySelectorAll('button, a[href], input:not([type=hidden]), select, textarea, [role=button], [role=tab]')].filter(visible);
    const describe = e => (e.id ? '#' + e.id : e.tagName.toLowerCase() + (e.className && typeof e.className === 'string' ? '.' + e.className.split(' ')[0] : ''));
    const unnamed = controls.filter(e => !name(e));
    const small = controls.filter(e => { if (e.matches('input[type=radio], input[type=checkbox]') && e.closest('label') || e.matches('.visually-hidden')) return false;
        const r = e.getBoundingClientRect(); return (r.height < 24 || r.width < 24) && !e.closest('p, li, td'); });
    const under44 = controls.filter(e => { const r = (e.closest('label') ?? e).getBoundingClientRect(); return r.height < 44 && !e.closest('p, li, td, nav.breadcrumb'); });
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    const latin = [];
    for (let n; (n = walker.nextNode());) {
        if (/[0-9]/.test(n.textContent) && !n.parentElement.closest('[dir=ltr], code, script, style, input, textarea, .ltr') && visible(n.parentElement)) latin.push(n.textContent.trim().slice(0, 30));
    }
    const ids = [...document.querySelectorAll('[id]')].map(e => e.id);
    const tables = [...document.querySelectorAll('table')].filter(visible);
    return {
        title: document.title, h1: [...document.querySelectorAll('h1')].filter(visible).map(h => h.textContent.trim().slice(0, 60)),
        overflowX: document.documentElement.scrollWidth - document.documentElement.clientWidth,
        rtl: getComputedStyle(document.documentElement).direction === 'rtl', controls: controls.length,
        unnamed: unnamed.map(describe).slice(0, 8), unnamedCount: unnamed.length,
        smallTargets: small.map(describe).slice(0, 8), smallCount: small.length, under44Count: under44.length,
        latinDigits: latin.slice(0, 6), latinCount: latin.length,
        imagesWithoutAlt: [...document.images].filter(i => visible(i) && !i.hasAttribute('alt')).length,
        duplicateIds: [...new Set(ids.filter((id, i) => ids.indexOf(id) !== i))].slice(0, 6),
        tables: tables.length, tableCaptionless: tables.filter(t => !t.querySelector('caption') && !t.getAttribute('aria-label') && !t.getAttribute('aria-labelledby')).length,
        height: document.documentElement.scrollHeight,
    };
}

const visualRoutes = {
    anonymous: [['sign-in', '/sign-in'], ['sign-in-platform', '/sign-in?platform=true'], ['sign-in-brand-b', '/b/test-b/sign-in'],
        ['personal-sign-in', '/b/test-a/sign-in?personal=true'], ['not-found', '/not-found']],
    broker: [['home', '/'], ['cases', '/cases'], ['case-S01', `/cases/${scenario(1)}`],
        ['case-S01-claims', `/cases/${scenario(1)}`, '#case-tab-claims'], ['case-S01-finance', `/cases/${scenario(1)}`, '#case-tab-finance'],
        ['case-S08-documents', `/cases/${scenario(8)}`, '#case-tab-documents'], ['case-S09-assessment', `/cases/${scenario(9)}`, '#case-tab-assessment'],
        ['case-S07-history', `/cases/${scenario(7)}`, '#case-tab-history'], ['notifications', '/notifications'], ['reports', '/reports'],
        ['intakes', '/intakes'], ['new-case', '/cases/new']],
    operator: [['review-queue', '/cases/review'], ['review-S16', `/cases/review/${scenario(16)}`], ['case-S16-parties', `/cases/${scenario(16)}`, '#case-tab-parties']],
    assessor: [['assessments', '/assessments'], ['assessment-S06', `/assessments/${assignment(6)}`]],
    claims: [['insurer-referrals', '/insurer/claim-referrals'], ['insurer-intakes', '/insurer/intakes']],
    office: [['members', '/members'], ['administration', '/administration'], ['settings', '/settings']],
    carrier: [['insurer-members', '/insurer/members']],
    platform: [['platform', '/platform'], ['platform-organizations', '/platform/organizations'], ['platform-providers', '/platform/providers']],
    second: [['isolated-S01', `/cases/${scenario(1)}`]],
    Owner: [['personal-home', '/b/test-a/sign-in?personal=true']],
};

async function visualTask() {
    const { staff, personal } = accounts();
    const only = env.IC_REVIEW_ROLES?.split(',');
    const results = [];
    const browser = await launch();
    try {
        for (const [role, routes] of Object.entries(visualRoutes)) {
            if (only && !only.includes(role)) continue;
            const context = await browser.newContext({ viewport: { width: 1440, height: 1024 }, locale: 'fa-IR' });
            const page = await context.newPage();
            const errors = [];
            page.on('console', m => { if (m.type() === 'error') errors.push(m.text().slice(0, 120)); });
            page.on('pageerror', e => errors.push('pageerror: ' + e.message.slice(0, 120)));
            const state = track(page);
            if (role !== 'anonymous') await signIn(page, state, role, staff, personal);
            for (const [slug, route, tab] of routes) {
                for (const [width, height] of viewports) {
                    await page.setViewportSize({ width, height });
                    errors.length = 0;
                    if (role !== 'Owner') await page.goto(app + route);
                    else await page.reload();
                    await page.locator('main, .signin, [role=main]').first().waitFor({ timeout: 20000 }).catch(() => {});
                    let ready = await quiet(page, state);
                    if (tab) { await openSection(page, tab.replace('#case-tab-', '')).catch(() => {}); ready = await quiet(page, state); }
                    const checks = await page.evaluate(audit);
                    const file = path.join(out, role, `${slug}-${width}.png`);
                    mkdirSync(path.dirname(file), { recursive: true });
                    await page.screenshot({ path: file, fullPage: true });
                    results.push({ role, slug, route: route.replace(/[0-9a-f]{8}-[0-9a-f-]{27}/g, ':id'), width, ready, ...checks, consoleErrors: [...errors] });
                    console.log(`${role} ${slug} ${width}: overflow ${checks.overflowX}, unnamed ${checks.unnamedCount}, <24px ${checks.smallCount}, latin ${checks.latinCount}, errors ${errors.length}`);
                }
            }
            await context.close();
            writeFileSync(path.join(out, `visual-${role}.json`), JSON.stringify(results.filter(r => r.role === role), null, 1));
        }
    } finally { await browser.close(); }
}

// ---------- performance ----------
function sqlSnapshot() {
    if (!database) return null;
    const text = execFileSync('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File',
        path.resolve(path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1')), '../../../scripts/Get-ReviewSqlStats.ps1'),
        '-Database', database], { encoding: 'utf8' });
    return new Map(JSON.parse(text || '[]').map(r => [r.hash, r]));
}

function sqlDelta(before, after) {
    if (!before || !after) return null;
    const rows = [];
    for (const [hash, row] of after) {
        const prior = before.get(hash) ?? { executions: 0, elapsedMicroseconds: 0, logicalReads: 0 };
        const n = row.executions - prior.executions;
        if (n > 0) rows.push({ n, ms: (row.elapsedMicroseconds - prior.elapsedMicroseconds) / 1000, reads: row.logicalReads - prior.logicalReads, sample: row.sample });
    }
    rows.sort((a, b) => b.ms - a.ms);
    return { queries: rows.reduce((s, r) => s + r.n, 0), ms: Math.round(rows.reduce((s, r) => s + r.ms, 0) * 10) / 10,
        reads: rows.reduce((s, r) => s + r.reads, 0), top: rows.slice(0, 4).map(r => ({ ...r, ms: Math.round(r.ms * 10) / 10 })) };
}

async function loadMetrics(page) {
    return page.evaluate(() => {
        const nav = performance.getEntriesByType('navigation')[0];
        const fcp = performance.getEntriesByName('first-contentful-paint')[0]?.startTime;
        const resources = performance.getEntriesByType('resource');
        const sum = (list, key) => Math.round(list.reduce((s, r) => s + (r[key] || 0), 0));
        const framework = resources.filter(r => r.name.includes('/_framework/'));
        return {
            ttfb: Math.round(nav.responseStart), domContentLoaded: Math.round(nav.domContentLoadedEventEnd), load: Math.round(nav.loadEventEnd),
            fcp: fcp && Math.round(fcp), documentBytes: nav.transferSize, requests: resources.length + 1,
            transferBytes: sum(resources, 'transferSize') + nav.transferSize, decodedBytes: sum(resources, 'decodedBodySize') + nav.decodedBodySize,
            frameworkRequests: framework.length, frameworkTransfer: sum(framework, 'transferSize'), frameworkDecoded: sum(framework, 'decodedBodySize'),
            cachedResources: resources.filter(r => r.transferSize === 0 && r.decodedBodySize > 0).length,
            largest: [...resources].sort((a, b) => b.decodedBodySize - a.decodedBodySize).slice(0, 6)
                .map(r => ({ name: new URL(r.name).pathname.split('/').pop(), decoded: r.decodedBodySize, transfer: r.transferSize, ms: Math.round(r.duration) })),
        };
    });
}

async function cdpMetrics(page) {
    const session = page.__cdp;
    const { metrics } = await session.send('Performance.getMetrics');
    const m = Object.fromEntries(metrics.map(x => [x.name, x.value]));
    const wasm = await page.evaluate(() => {
        try { return globalThis.getDotnetRuntime?.(0)?.Module?.HEAPU8?.length ?? null; } catch { return null; }
    });
    return { jsHeapUsedMB: +(m.JSHeapUsedSize / 1048576).toFixed(1), jsHeapTotalMB: +(m.JSHeapTotalSize / 1048576).toFixed(1),
        wasmMemoryMB: wasm && +(wasm / 1048576).toFixed(1), domNodes: m.Nodes, layoutCount: m.LayoutCount, recalcStyleCount: m.RecalcStyleCount,
        scriptSeconds: +m.ScriptDuration.toFixed(2), taskSeconds: +m.TaskDuration.toFixed(2) };
}

// Ready = the later of the page heading becoming visible and the last API response, without the idle window.
async function measure(page, state, action, ready = 'main h1') {
    state.api.length = 0;
    state.lastEnd = 0;
    const t = performance.now();
    await action();
    await page.locator(ready).first().waitFor({ timeout: 20000 }).catch(() => {});
    const visible = performance.now();
    await quiet(page, state);
    return { ms: Math.round(Math.max(visible, state.lastEnd) - t), headingMs: Math.round(visible - t) };
}

const median = values => { const v = values.filter(x => x != null).sort((a, b) => a - b); return v.length ? v[Math.floor((v.length - 1) / 2)] : null; };

async function perfTask() {
    const { staff, personal } = accounts();
    const result = { label: env.IC_REVIEW_LABEL ?? 'unlabelled', origin, mount, measuredAt: new Date().toISOString(), database: !!database };
    const browser = await launch();
    result.browser = `Chromium ${browser.version()} (Playwright ${require('playwright/package.json').version}), headless`;
    try {
        // First request after host start (server JIT and disk), then cold: a fresh profile with an empty HTTP cache.
        const first = await browser.newContext({ viewport: { width: 1440, height: 1024 } });
        const firstPage = await first.newPage();
        const f0 = performance.now();
        await firstPage.goto(app + '/sign-in', { waitUntil: 'commit' });
        await firstPage.locator('#login').waitFor();
        result.serverFirstSignIn = { interactiveMs: Math.round(performance.now() - f0), ...(await loadMetrics(firstPage)) };
        delete result.serverFirstSignIn.largest;
        await first.close();
        // Warm: the same profile reloaded.
        const context = await browser.newContext({ viewport: { width: 1440, height: 1024 }, locale: 'fa-IR' });
        await context.addInitScript(() => {
            globalThis.__events = [];
            try { new PerformanceObserver(list => { for (const e of list.getEntries()) globalThis.__events.push({ name: e.name, d: Math.round(e.duration) }); })
                .observe({ type: 'event', durationThreshold: 16, buffered: true }); } catch { }
        });
        const page = await context.newPage();
        const cdp = await context.newCDPSession(page);
        await cdp.send('Performance.enable');
        const encodings = {};
        page.on('response', async r => {
            if (!r.url().includes('/_framework/')) return;
            const e = (await r.headerValue('content-encoding').catch(() => null)) ?? 'none';
            encodings[e] = (encodings[e] ?? 0) + 1;
        });
        const state = track(page);
        const coldStart = performance.now();
        await page.goto(app + '/sign-in', { waitUntil: 'commit' });
        await page.locator('#login').waitFor();
        result.coldSignIn = { interactiveMs: Math.round(performance.now() - coldStart), ...(await loadMetrics(page)), frameworkEncodings: { ...encodings } };
        const warm = [];
        for (let i = 0; i < 3; i++) {
            const t = performance.now();
            await page.reload({ waitUntil: 'commit' });
            await page.locator('#login').waitFor();
            warm.push({ interactiveMs: Math.round(performance.now() - t), ...(await loadMetrics(page)) });
        }
        result.warmSignIn = { interactiveMs: median(warm.map(w => w.interactiveMs)), runs: warm.map(w => w.interactiveMs),
            requests: warm[0].requests, transferBytes: warm[0].transferBytes, cachedResources: warm[0].cachedResources, fcp: median(warm.map(w => w.fcp)) };

        // Sign-in to the first useful dashboard.
        state.api.length = 0;
        let before = sqlSnapshot();
        const t0 = performance.now();
        await signIn(page, state, 'broker', staff, personal);
        const landed = Math.round(state.lastEnd - t0);
        result.signInToDashboard = { ms: landed, apiCalls: state.api.length, apiBytes: state.api.reduce((s, a) => s + (a.bytes ?? 0), 0),
            sql: sqlDelta(before, sqlSnapshot()), calls: state.api.map(a => `${a.method} ${a.path} ${a.status} ${a.ms}ms`) };

        // Route transitions inside the running application, first and repeated visits.
        const routes = [['home', '/'], ['cases', '/cases'], ['case S01', `/cases/${scenario(1)}`], ['review queue', '/cases/review'],
            ['notifications', '/notifications'], ['reports', '/reports'], ['intakes', '/intakes'], ['members', '/members'], ['case S08', `/cases/${scenario(8)}`]];
        result.routes = [];
        for (const [name, route] of routes) {
            const runs = [];
            for (let i = 0; i < 3; i++) {
                await page.evaluate(() => globalThis.Blazor?.navigateTo('/not-found'));
                await quiet(page, state);
                before = i === 0 ? sqlSnapshot() : null;
                const timing = await measure(page, state, () => page.evaluate(p => globalThis.Blazor.navigateTo(p), mount + route));
                runs.push({ ...timing, api: [...state.api], sql: i === 0 ? sqlDelta(before, sqlSnapshot()) : null });
            }
            const first = runs[0];
            result.routes.push({ name, firstMs: first.ms, headingMs: first.headingMs, repeatMs: median(runs.slice(1).map(r => r.ms)), apiCalls: first.api.length,
                apiBytes: first.api.reduce((s, a) => s + (a.bytes ?? 0), 0), slowestApiMs: Math.max(0, ...first.api.map(a => a.ms ?? 0)),
                sql: first.sql, calls: first.api.map(a => `${a.method} ${a.path}${a.query} ${a.status} ${a.ms}ms ${a.bytes ?? '?'}B`) });
            console.log(`route ${name}: ${first.ms} ms first, ${result.routes.at(-1).repeatMs} ms repeat, ${first.api.length} API calls, SQL ${first.sql?.queries} q / ${first.sql?.ms} ms`);
        }

        // Tab interaction responsiveness on the busiest case.
        await page.evaluate(p => globalThis.Blazor.navigateTo(p), mount + `/cases/${scenario(1)}`);
        await quiet(page, state);
        result.tabs = [];
        for (const tab of ['parties', 'policies', 'documents', 'assessment', 'claims', 'finance', 'history', 'accident']) {
            const timing = await measure(page, state, () => openSection(page, tab), `#case-tab-${tab}[aria-pressed=true]`);
            result.tabs.push({ tab, ms: timing.ms, apiCalls: state.api.length, apiBytes: state.api.reduce((s, a) => s + (a.bytes ?? 0), 0),
                slowestApiMs: Math.max(0, ...state.api.map(a => a.ms ?? 0)) });
        }
        const events = await page.evaluate(() => globalThis.__events ?? []);
        result.eventTiming = { count: events.length, maxMs: Math.max(0, ...events.map(e => e.d)), over200: events.filter(e => e.d > 200).length };

        // API timings measured in the browser with the signed-in session: list, filter, page, summary, exports.
        const day = d => new Date(Date.now() + d * 86400000).toISOString().slice(0, 10);
        const probes = [
            ['cases first page (100)', '/api/cases?limit=100'], ['cases page 2', '/api/cases?limit=100&offset=100'],
            ['cases deep page', '/api/cases?limit=100&offset=5000'], ['cases state=Open', '/api/cases?state=Open&limit=100'],
            ['cases date range', `/api/cases?createdFrom=${day(-30)}&createdBefore=${day(1)}&limit=100`],
            ['cases exact id', `/api/cases?reference=${scenario(8)}`], ['cases summary', '/api/cases/summary'],
            ['case detail S01', `/api/cases/${scenario(1)}`], ['case history S01', `/api/cases/${scenario(1)}/history`],
            ['attachments S08', `/api/cases/${scenario(8)}/attachments`], ['financial summary S01', `/api/cases/${scenario(1)}/claims/financial-summary`],
            ['notifications', '/api/notifications?limit=20'], ['unread count', '/api/notifications/unread-count'],
            ['report cases JSON', `/api/reports/cases?from=${day(-30)}&before=${day(1)}&limit=50`],
            ['report cases xlsx', `/api/reports/cases?from=${day(-30)}&before=${day(1)}&format=xlsx`],
            ['report cases pdf', `/api/reports/cases?from=${day(-30)}&before=${day(1)}&format=pdf`],
            ['report payments xlsx', `/api/reports/payments?from=${day(-30)}&before=${day(1)}&format=xlsx`],
        ];
        result.api = [];
        for (const [name, url] of probes) {
            before = sqlSnapshot();
            const runs = await page.evaluate(async ([u, n]) => {
                const out = [];
                for (let i = 0; i < n; i++) {
                    const t = performance.now();
                    const r = await fetch(u, { credentials: 'same-origin' });
                    const b = await r.arrayBuffer();
                    out.push({ ms: Math.round(performance.now() - t), status: r.status, bytes: b.byteLength });
                }
                return out;
            }, [app + url, 5]);
            const sql = sqlDelta(before, sqlSnapshot());
            result.api.push({ name, status: runs[0].status, firstMs: runs[0].ms, medianMs: median(runs.slice(1).map(r => r.ms)),
                maxMs: Math.max(...runs.map(r => r.ms)), bytes: runs[0].bytes, sqlPerCall: sql && { queries: sql.queries / 5, ms: Math.round(sql.ms / 5 * 10) / 10, reads: Math.round(sql.reads / 5) },
                sqlTop: sql?.top?.[0]?.sample?.slice(0, 90) });
            console.log(`api ${name}: ${runs[0].status} ${result.api.at(-1).medianMs} ms median, ${runs[0].bytes} B, SQL ${sql?.queries / 5} q`);
        }

        // Attachment upload through the real form, then image preview on S08.
        await page.evaluate(p => globalThis.Blazor.navigateTo(p), mount + `/cases/${scenario(8)}`);
        await quiet(page, state);
        await openSection(page, 'documents');
        await quiet(page, state);
        const synthetic = path.resolve(path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1')), 'synthetic.png');
        await page.setInputFiles('#file-input', synthetic);
        const uploaded = await measure(page, state, () => page.locator('#upload-form button[type=submit]').click(), '.documents [role=status], .status-notice');
        result.upload = { ...uploaded, calls: state.api.map(a => `${a.method} ${a.path} ${a.status} ${a.ms}ms`) };
        const shown = await measure(page, state, () => page.locator('.documents tr, .documents li, .documents article').filter({ hasText: 'جلو-خودرو' })
            .getByRole('button', { name: 'پیش‌نمایش تصویر' }).first().click(), 'figure.case-photo img');
        const decoded = await page.waitForFunction(() => { const i = document.querySelector('figure.case-photo img'); return i?.complete && i.naturalWidth > 0; },
            null, { timeout: 10000 }).then(() => true).catch(() => false);
        result.preview = { ...shown, decoded, calls: state.api.map(a => `${a.method} ${a.path} ${a.status} ${a.ms}ms ${a.bytes ?? '?'}B`) };
        let t;

        page.__cdp = cdp;
        result.memoryAfterJourney = await cdpMetrics(page);
        await context.close();

        // Mobile cold start on a narrow viewport with a fresh profile.
        const mobile = await browser.newContext({ viewport: { width: 390, height: 844 }, locale: 'fa-IR', isMobile: true, hasTouch: true });
        const phone = await mobile.newPage();
        t = performance.now();
        await phone.goto(app + '/sign-in', { waitUntil: 'commit' });
        await phone.locator('#login').waitFor();
        result.mobileColdSignIn = { interactiveMs: Math.round(performance.now() - t), ...(await loadMetrics(phone)) };
        await mobile.close();
    } finally { await browser.close(); }
    writeFileSync(path.join(out, `perf-${result.label}.json`), JSON.stringify(result, null, 1));
    console.log(`cold sign-in ${result.coldSignIn.interactiveMs} ms, warm ${result.warmSignIn.interactiveMs} ms, sign-in to dashboard ${result.signInToDashboard.ms} ms`);
}

// Signs in as each representative role and checks that its seeded work is reachable, and that tenant B cannot read A.
async function smokeTask() {
    const { staff, personal } = accounts();
    const checks = [
        ['broker', '/api/notifications/unread-count', b => b.unreadCount > 1, 'unread notices'],
        ['broker', `/api/cases/${scenario(1)}/claims/financial-summary`, b => b != null, 'S01 finance'],
        ['broker', `/api/cases/${scenario(8)}/attachments`, b => (b.items ?? b).length >= 4, 'S08 files'],
        ['broker', `/api/cases/${scenario(9)}/assessment`, b => JSON.stringify(b).includes('Submitted'), 'S09 submitted report'],
        ['operator', '/api/cases?reviewReadiness=NotConfirmed&limit=100', b => b.items.length > 0, 'review queue'],
        ['assessor', '/api/assessment-offers/mine', b => (b.items ?? b).length > 0, 'open offers'],
        ['assessor', '/api/notifications/unread-count', b => b.unreadCount > 0, 'assessor notices'],
        ['claims', '/api/insurer/claim-referrals', b => (b.items ?? b).length > 0, 'insurer queue'],
        ['platform', '/api/platform/organizations', b => (b.items ?? b).length >= 5, 'organizations'],
        ['second', `/api/cases/${scenario(1)}`, null, 'tenant isolation (expects 404)'],
        ['Owner', '/b/test-a/api/personal/notifications', b => (b.items ?? []).length > 0, 'personal notices'],
    ];
    const browser = await launch();
    const failures = [];
    try {
        for (const role of [...new Set(checks.map(c => c[0]))]) {
            const context = await browser.newContext();
            const page = await context.newPage();
            const state = track(page);
            await signIn(page, state, role, staff, personal);
            for (const [, url, ok, label] of checks.filter(c => c[0] === role)) {
                const r = await page.evaluate(async u => { const x = await fetch(u); return { status: x.status, body: await x.json().catch(() => null) }; }, app + url);
                const pass = ok ? r.status === 200 && ok(r.body) : r.status === 404;
                if (!pass) failures.push(`${role} ${label}`);
                console.log(`${pass ? 'PASS' : 'FAIL'} ${role.padEnd(9)} ${label} (HTTP ${r.status})`);
            }
            await context.close();
        }
    } finally { await browser.close(); }
    assert.equal(failures.length, 0, 'Failed: ' + failures.join(', '));
}

if (task === 'perf') await perfTask(); else if (task === 'smoke') await smokeTask(); else await visualTask();
