import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';

const require = createRequire(import.meta.url);
const chromium = loadChromium();

if (process.argv[2] === '--check') {
    const probe = await launchChromium();
    try {
        const page = await probe.newPage();
        await page.goto('about:blank');
        console.log(`Playwright ${require('playwright/package.json').version}, Chromium ${probe.version()}, Node.js ${process.version}`);
    } finally {
        await probe.close();
    }
    process.exit(0);
}

const input = createInterface({ input: process.stdin });
const lines = input[Symbol.asyncIterator]();
const fixture = JSON.parse((await lines.next()).value);
const { width, origin, mount = '', login, password, captcha, memberA, memberB, ownCaseB } = fixture;
const app = origin + mount;
const secretValues = [login, password];
const pdf = Buffer.from('%PDF-1.4\n% Synthetic browser attachment\n%%EOF\n');

function loadChromium() {
    try {
        return require('playwright').chromium;
    } catch (error) {
        if (error.code !== 'MODULE_NOT_FOUND') throw error;
        throw new Error('Playwright dependencies are missing or incomplete. From the repository root run: npm.cmd --prefix tests/InsuranceClaims.Integration.Tests ci', { cause: error });
    }
}

async function launchChromium(args = []) {
    const executablePath = process.env.IC_TEST_CHROME || undefined;
    try {
        return await chromium.launch({ executablePath, headless: true, args });
    } catch (error) {
        const advice = executablePath
            ? 'Check that IC_TEST_CHROME is an executable Chrome path accessible to this Windows account.'
            : 'From the repository root run: npm.cmd --prefix tests/InsuranceClaims.Integration.Tests run browser:install under the same Windows account and with the same PLAYWRIGHT_BROWSERS_PATH.';
        throw new Error(`Playwright could not launch Chromium. ${advice} ${error.message}`);
    }
}

async function ask(command) {
    console.log(command);
    const line = await lines.next();
    assert.ok(!line.done, 'Fixture closed before its reply');
    return line.value;
}

function visible(page, selector) {
    return page.locator(selector).first().waitFor({ state: 'visible' });
}

async function withinViewport(page) {
    const result = await page.evaluate(() => ({
        rtl: getComputedStyle(document.documentElement).direction === 'rtl',
        width: document.documentElement.scrollWidth,
        viewport: document.documentElement.clientWidth,
    }));
    assert.ok(result.rtl && result.width <= result.viewport + 1, 'Expected RTL with no page overflow');
}

async function brand(page, letter, surface) {
    const logo = page.locator(surface + ' img[src="' + mount + '/brands/test-' + letter + '.svg"]').first();
    await logo.waitFor({ state: 'attached' });
    const color = letter === 'a' ? '#0B3D4A' : '#3B1F4E';
    assert.match(await page.locator(surface).first().getAttribute('style'), new RegExp(color, 'i'));
}

function response(page, path, method) {
    return page.waitForResponse(item =>
        new URL(item.url()).pathname === mount + path && item.request().method() === method);
}

function assertHttp(result, expectedStatus, operation, expectedCode) {
    const code = typeof result.code === 'string' && /^[a-z][a-z0-9_]{0,63}$/.test(result.code)
        ? result.code : '(unavailable)';
    const message = `Viewport ${width} | ${operation} | HTTP ${result.status} | code ${code}`;
    assert.equal(result.status, expectedStatus, message);
    if (expectedCode !== undefined) assert.equal(code, expectedCode, message);
}

async function expectStatus(pending, expectedStatus, operation) {
    const result = await pending;
    if (result.status() !== expectedStatus) {
        const problem = await result.json().catch(() => null);
        assertHttp({ status: result.status(), code: problem?.code }, expectedStatus, operation);
    }
    return result;
}

async function signIn(page, target, entry) {
    const membership = `membership ${target.toUpperCase()}`;
    await page.goto(app + '/b/test-' + entry + '/sign-in');
    await brand(page, entry, '.signin[data-brand]');
    await withinViewport(page);
    await page.fill('#login', login);
    await page.fill('#password', password);
    await page.fill('#captcha', captcha);
    const selection = response(page, '/api/auth/staff/sign-in', 'POST');
    await page.click('#credentials-form button[type=submit]');
    await expectStatus(selection, 409, `${membership}: POST /api/auth/staff/sign-in (choose membership)`);
    await visible(page, 'input[name=membership]');
    assert.equal(await page.locator('input[name=membership]').count(), 2);
    await page.check('input[value="' + (target === 'a' ? memberA : memberB) + '"]');
    const challenge = response(page, '/api/auth/staff/sign-in', 'POST');
    await page.click('#credentials-form button[type=submit]');
    await expectStatus(challenge, 202, `${membership}: POST /api/auth/staff/sign-in (issue OTP)`);
    await visible(page, '#code');
    await withinViewport(page);
    const code = await ask('otp');
    secretValues.push(code);
    const wrongCode = code === '000000' ? '000001' : '000000';
    await page.fill('#code', wrongCode);
    const rejected = response(page, '/api/auth/staff/otp', 'POST');
    await page.click('#code-form button[type=submit]');
    await expectStatus(rejected, 401, `${membership}: POST /api/auth/staff/otp (reject wrong OTP)`);
    await page.fill('#code', code.replace(/[0-9]/g, digit => '۰۱۲۳۴۵۶۷۸۹'[Number(digit)]));
    const accepted = response(page, '/api/auth/staff/otp', 'POST');
    await page.click('#code-form button[type=submit]');
    await expectStatus(accepted, 204, `${membership}: POST /api/auth/staff/otp (accept correct OTP)`);
    await page.waitForURL(app + '/');
    await visible(page, '#sign-out');
    await visible(page, '.home-results dl');
    await brand(page, target, '.shell[data-brand]');
    await withinViewport(page);
}

async function makeCase(page) {
    await page.goto(app + '/cases/new');
    await visible(page, '#case-form');
    await page.fill('#registrant-mobile', '۰۹۱۲۳۴۵۶۷۸۹');
    await page.fill('#accident-kind', 'SingleVehicle');
    await page.selectOption('#loss-kind', 'Financial');
    await page.fill('#occurred-at', '2026-01-01T10:00');
    await page.fill('#manual-address', 'نشانی ساختگی مرورگر');
    await page.click('#add-vehicle');
    await page.fill('#vehicle-0', 'خودروی نمونه');

    const created = response(page, '/api/cases', 'POST');
    await page.click('#case-form button[type=submit]');
    const draft = await expectStatus(created, 201, 'POST /api/cases (create draft)');
    const { caseId } = await draft.json();
    const uiPath = '/cases/' + caseId;
    const apiPath = '/api' + uiPath;
    await page.waitForURL(app + uiPath);
    await visible(page, '#register');

    await page.fill('#manual-address', 'نشانی ویرایش‌شدهٔ مرورگر');
    const saved = response(page, apiPath + '/accident-facts', 'PUT');
    await page.click('#case-form button[type=submit]');
    const edited = await expectStatus(saved, 200, 'PUT /api/cases/{caseId}/accident-facts');
    assert.equal((await edited.json()).manualAddress, 'نشانی ویرایش‌شدهٔ مرورگر');
    const submitted = response(page, apiPath + '/register', 'POST');
    await page.click('#register');
    const registered = await expectStatus(submitted, 200, 'POST /api/cases/{caseId}/register');
    assert.equal((await registered.json()).state, 'Open');
    await page.waitForFunction(() => document.querySelector('#manual-address')?.disabled);
    console.log('PASS create, edit, register');

    await visible(page, '#docs-empty');
    await page.locator('#file-input').setInputFiles({ name: 'synthetic.pdf', mimeType: 'application/pdf', buffer: pdf });
    const uploaded = response(page, apiPath + '/attachments', 'POST');
    await page.click('#upload-form button');
    await expectStatus(uploaded, 201, 'POST /api/cases/{caseId}/attachments');
    await visible(page, '.documents a[download]');
    assert.equal(await page.inputValue('#file-input'), '');
    const pendingDownload = page.waitForEvent('download');
    const link = page.locator('.documents a[download]').first();
    const content = new URL(await link.getAttribute('href'), app + '/').pathname;
    assert.ok(content.startsWith(mount + '/api/'));
    await link.click();
    const download = await pendingDownload;
    assert.equal(await download.failure(), null);
    assert.equal(download.suggestedFilename(), 'synthetic.pdf');
    assert.deepEqual(await readFile(await download.path()), pdf);
    await withinViewport(page);
    console.log('PASS upload, input reset, matching HTTPS download');
    await page.reload();
    await visible(page, '#case-form');
    await visible(page, '.documents a[download]');
    return { uiPath, apiPath, content: content.slice(mount.length) };
}

async function assertProblem(page, path, status, code, operation, method = 'GET') {
    const result = await page.evaluate(async ({ path, method, mount }) => {
        const headers = {};
        if (method === 'POST') {
            const csrf = await fetch(mount + '/api/auth/antiforgery').then(item => item.json());
            headers[csrf.headerName] = csrf.token;
            headers['Idempotency-Key'] = crypto.randomUUID();
            headers['Content-Type'] = 'application/json';
        }
        const response = await fetch(mount + path, { method, headers, body: method === 'POST' ? '{}' : undefined });
        const problem = await response.json().catch(() => null);
        return { status: response.status, code: problem?.code };
    }, { path, method, mount });
    assertHttp(result, status, operation, code);
}

let browser;
try {
    console.log('Viewport ' + width + ' | mount ' + (mount || '/'));
    browser = await launchChromium(['--ignore-certificate-errors-spki-list=' + fixture.pin]);
    const options = { viewport: { width, height: 900 }, acceptDownloads: true };
    const a = await browser.newContext(options);
    const pageA = await a.newPage();
    await pageA.goto(app + '/cases');
    await pageA.waitForURL(url => url.pathname.endsWith('/sign-in'));
    await assertProblem(pageA, '/api/cases', 401, 'authentication_required', 'GET /api/cases (anonymous)');
    await signIn(pageA, 'a', 'b');
    console.log('PASS membership A, OTP, public and session brand, Home');
    const created = await makeCase(pageA);
    await a.close();

    assert.equal(await ask('advance'), 'advanced');
    const b = await browser.newContext(options);
    const pageB = await b.newPage();
    await signIn(pageB, 'b', 'a');
    console.log('PASS membership B, OTP, public and session brand, Home');
    await assertProblem(pageB, created.apiPath, 404, 'resource_unavailable', 'membership B: GET case belonging to A');
    await assertProblem(pageB, created.content, 404, 'resource_unavailable', 'membership B: GET attachment belonging to A');
    await assertProblem(pageB, '/api/cases', 403, 'permission_denied', 'membership B: POST /api/cases without permission', 'POST');
    await pageB.goto(app + created.uiPath);
    await visible(pageB, '#content .state');
    await pageB.goto(app + '/cases/' + ownCaseB);
    await visible(pageB, '#case-form');
    await withinViewport(pageB);
    await pageB.goto(app + '/not-found');
    await visible(pageB, '#content .state');
    const signedOut = response(pageB, '/api/auth/sign-out', 'POST');
    await pageB.click('#sign-out');
    await expectStatus(signedOut, 204, 'membership B: POST /api/auth/sign-out');
    await pageB.waitForURL(url => url.pathname === mount + '/b/test-b/sign-in');
    await b.close();
    console.log('PASS protected and missing routes, permissions, tenant isolation, responsive RTL and sign-out');
} catch (error) {
    let message = String(error).split('\n').slice(0, 5).join('\n');
    for (const value of secretValues) message = message.replaceAll(value, '[synthetic credential]');
    console.log(`FAIL viewport ${width} | ${message}`);
    process.exitCode = 1;
} finally {
    await browser?.close();
    input.close();
}
