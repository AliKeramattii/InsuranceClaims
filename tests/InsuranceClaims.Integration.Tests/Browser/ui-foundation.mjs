import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { join } from 'node:path';
import { chromium } from 'playwright';
import { observeJourney } from './journey-observation.mjs';

const [origin, pin, domain, mount, output] = process.argv.slice(2);
const shared = new URL(origin);
const dedicated = new URL(origin);
dedicated.hostname = domain;
const browser = await chromium.launch({
    executablePath: process.env.IC_TEST_CHROME || undefined,
    args: [
        '--no-proxy-server',
        `--host-resolver-rules=MAP ${domain} 127.0.0.1`,
        `--ignore-certificate-errors-spki-list=${pin}`,
    ],
});

try {
    await mkdir(output, { recursive: true });
    await verifyInteractiveRedirectBeforeLoad();
    for (const [width, height] of [[360, 800], [390, 844], [768, 1024], [1440, 1024]]) {
        const page = await browser.newPage({ viewport: { width, height } });
        const failures = [];
        page.on('pageerror', error => failures.push(error.message));
        page.on('requestfailed', request => {
            if (request.failure()?.errorText !== 'net::ERR_ABORTED') failures.push(request.url());
        });
        page.on('response', response => {
            const url = new URL(response.url());
            if (!url.pathname.startsWith(mount + '/') || ![shared.origin, dedicated.origin].includes(url.origin)
                || (response.status() >= 400 && !(response.status() === 401 && url.pathname.endsWith('/api/auth/session')))) {
                failures.push(`${response.status()} ${url}`);
            }
        });

        const runtime = await page.goto(shared.origin + mount + '/setup/runtime');
        assert.equal(runtime.status(), 200);
        await page.locator('#wasm-check-button').click();
        await page.waitForSelector('#wasm-check-result[data-runtime="browser-wasm"]');
        await page.reload();
        await page.locator('#wasm-check-button').click();
        await page.waitForSelector('#wasm-check-result[data-runtime="browser-wasm"]');

        const session = page.waitForResponse(response => new URL(response.url()).pathname === mount + '/api/auth/session');
        await page.goto(shared.origin + mount + '/cases/review');
        await page.waitForURL(url => url.pathname === mount + '/sign-in');
        assert.equal((await session).status(), 401);
        assert.equal(new URL(page.url()).searchParams.get('returnUrl'), '/cases/review');

        await page.goto(shared.origin + mount + '/b/test-a/sign-in');
        await page.waitForSelector('#credentials-form');
        assert.match(await page.locator('.signin').getAttribute('style'), /--brand-primary:#0B3D4A/i);
        await page.locator('#login').focus();
        await page.keyboard.press('Tab');
        assert.equal(await page.locator('#password').evaluate(el => el === document.activeElement), true);
        assert.equal(await page.locator('#password').evaluate(el => getComputedStyle(el).outlineStyle), 'solid');
        assert.equal(await page.locator('#login').evaluate(el => getComputedStyle(el).direction), 'ltr');
        await page.evaluate(async () => {
            await document.fonts.ready;
            if (document.documentElement.dir !== 'rtl') throw Error('Expected RTL');
            if (document.documentElement.scrollWidth > document.documentElement.clientWidth) throw Error('Page overflow');
        });
        await page.waitForFunction(() => document.querySelector('.brand-logo')?.naturalWidth > 0);
        await page.screenshot({ path: join(output, `${mount ? 'mounted' : 'root'}-${width}x${height}.png`), animations: 'disabled' });

        await page.goto(shared.origin + mount + '/b/test-a/sign-in?personal=true');
        await page.waitForSelector('#personal-mobile');
        assert.equal(await page.locator('#personal-mobile').evaluate(el => getComputedStyle(el).direction), 'ltr');
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth));
        await page.screenshot({ path: join(output, `personal-${mount ? 'mounted' : 'root'}-${width}x${height}.png`), animations: 'disabled' });

        await page.goto(dedicated.origin + mount + '/cases/review');
        await page.waitForURL(url => url.origin === dedicated.origin && url.pathname === mount + '/sign-in');
        await page.waitForSelector('#credentials-form');
        await page.waitForFunction(() => document.querySelector('.brand-logo')?.naturalWidth > 0);
        assert.match(await page.locator('.signin').getAttribute('style'), /--brand-primary:#0B3D4A/i);
        assert.deepEqual(failures, [], `Viewport ${width}×${height}`);
        await verifyPlatformPresentation(page, width, height);
        assert.deepEqual(failures, [], `Platform presentation at ${width}x${height}`);
        await page.close();
    }
    console.log(`PASS ${mount || '/'} on Chromium ${browser.version()} at 360×800, 390×844, 768×1024 and 1440×1024`);
} finally {
    await browser.close();
}

async function verifyPlatformPresentation(page, width, height) {
    // Supply read-only samples for layout checks. Server authorization is verified separately.
    const root = shared.origin + mount;
    const scope = '00000000-0000-0000-0000-000000000000';
    const section = `/platform/features/${scope}`;
    const feature = 'ExcelReportExport';
    const items = ['InteractiveNeshanMap', 'SmsNotifications', feature, 'PdfReportExport', 'AdvancedDashboards']
        .map(feature => ({ feature, configured: false, effective: false, ready: false, revision: 0 }));
    const answers = [
        ['/api/auth/session', { authLevel: 'Mfa', organizationName: null, brand: null }],
        ['/api/cases?limit=1', { items: [] }],
        ['/api/members?pageSize=1', { items: [] }],
        [`/api/platform/feature-flags/${scope}`, { registryVersion: 1, items }],
        [`/api/platform/feature-flags/${scope}/${feature}`, items.find(item => item.feature === feature)],
    ];
    for (const [path, json] of answers) {
        await page.route(url => url.href === root + path, route => {
            assert.equal(route.request().method(), 'GET');
            return route.fulfill({ json, headers: { etag: '"0"' } });
        });
    }

    await page.goto(root + section);
    const rows = page.locator('.admin-table tbody tr');
    await rows.nth(4).waitFor();
    assert.equal(await rows.count(), 5);
    assert.ok(await page.evaluate(async () => {
        await document.fonts.ready;
        return document.documentElement.dir === 'rtl'
            && document.documentElement.scrollWidth <= document.documentElement.clientWidth;
    }));
    await page.screenshot({ path: join(output, `features-${mount ? 'mounted' : 'root'}-${width}x${height}.png`), animations: 'disabled' });
    await rows.nth(2).getByRole('link').click();
    await page.waitForURL(url => url.pathname === mount + section + '/' + feature, { waitUntil: 'commit' });
    await page.getByRole('button', { name: 'ثبت تنظیم قابلیت' }).click();
    await page.locator('option[value="off"]').waitFor({ state: 'attached' });
    assert.equal(await page.locator('option[value="on"]').count(), 0);
}

async function verifyInteractiveRedirectBeforeLoad() {
    const width = 1280;
    const page = await browser.newPage({ viewport: { width, height: 900 } });
    const journey = observeJourney({ origin: shared.origin, mount, width });
    journey.attach(page);
    const image = shared.origin + mount + '/load-probe.svg';
    const signIn = shared.origin + mount + '/sign-in?returnUrl=%2Fcases';
    let releaseImage;
    const gate = new Promise(resolve => { releaseImage = resolve; });
    await page.route(image, async route => {
        await gate;
        await route.fulfill({ contentType: 'image/svg+xml',
            body: '<svg xmlns="http://www.w3.org/2000/svg" width="1" height="1" />' });
    });
    await page.addInitScript(src => {
        document.addEventListener('DOMContentLoaded', () => {
            const image = document.createElement('img');
            image.src = src;
            image.hidden = true;
            document.body.append(image);
        }, { once: true });
    }, image);

    try {
        journey.at('load probe: open protected cases', shared.origin + mount + '/cases');
        const document = await page.goto(shared.origin + mount + '/cases', { waitUntil: 'commit' });
        assert.equal(document.status(), 200);
        journey.at('load probe: redirect and render sign-in', signIn);
        await journey.waitForURL(signIn);
        await page.locator('#credentials-form').waitFor({ state: 'visible' });
        assert.equal(await page.evaluate(() => window.document.readyState), 'interactive');

        // The diagnostic path must record the category without copying browser message text.
        const sample = 'synthetic-private-value';
        const consoleEvent = page.waitForEvent('console', message =>
            message.type() === 'error' && message.text().includes(sample));
        await page.evaluate(value => console.error('Failed to fetch ' + value), sample);
        await consoleEvent;
        const report = journey.failure(new Error(sample));
        assert.equal(report.expectedUrl, signIn);
        assert.equal(report.actualUrl, signIn);
        assert.ok(report.http.some(entry => entry.status === 401 && entry.url.endsWith('/api/auth/session')));
        assert.ok(report.errors.some(entry => entry.kind === 'console.error' && entry.category === 'resource-or-network'));
        assert.ok(!JSON.stringify(report).includes(sample));
    } catch (error) {
        throw new Error(JSON.stringify(journey.failure(error)), { cause: error });
    } finally {
        releaseImage();
        await page.unrouteAll({ behavior: 'wait' });
        await page.close();
    }
}
