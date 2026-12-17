import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { join } from 'node:path';
import { chromium } from 'playwright';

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

        await page.goto(dedicated.origin + mount + '/cases/review');
        await page.waitForURL(url => url.origin === dedicated.origin && url.pathname === mount + '/sign-in');
        await page.waitForSelector('#credentials-form');
        await page.waitForFunction(() => document.querySelector('.brand-logo')?.naturalWidth > 0);
        assert.match(await page.locator('.signin').getAttribute('style'), /--brand-primary:#0B3D4A/i);
        assert.deepEqual(failures, [], `Viewport ${width}×${height}`);
        await page.close();
    }
    console.log(`PASS ${mount || '/'} on Chromium ${browser.version()} at 360×800, 390×844, 768×1024 and 1440×1024`);
} finally {
    await browser.close();
}
