import { launchFixture, mark, observeRuntime } from './browser-tls.mjs';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';
import { observeJourney } from './journey-observation.mjs';
import { verifyPhotographPreview } from './photograph-preview.mjs';
import { openSection } from './case-sections.mjs';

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
const { width, origin, mount = '', login, password, memberA, memberB, ownCaseB } = fixture;
const app = origin + mount;
const journey = observeJourney({ origin, mount, width });
const pdf = Buffer.from('%PDF-1.4\n% Synthetic browser attachment\n%%EOF\n');

function loadChromium() {
    try {
        return require('playwright').chromium;
    } catch (error) {
        if (error.code !== 'MODULE_NOT_FOUND') throw error;
        throw new Error('Playwright dependencies are missing or incomplete. From the repository root run: npm.cmd --prefix tests/InsuranceClaims.Integration.Tests ci', { cause: error });
    }
}

async function launchChromium() {
    const executablePath = process.env.IC_TEST_CHROME || undefined;
    try {
        return await chromium.launch({ executablePath, headless: true });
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
    return page.waitForResponse(item => {
        const url = new URL(item.url());
        return url.origin === origin && url.pathname === mount + path && item.request().method() === method;
    });
}

function assertHttp(result, expectedStatus, operation, expectedCode) {
    const code = ['authentication_required', 'permission_denied', 'access_denied', 'resource_unavailable',
        'csrf_required', 'csrf_rejected', 'otp_rejected', 'rate_limited', 'dependency_unavailable',
        'deployment_path_unavailable', 'tenant_host_unavailable', 'unexpected_failure'].includes(result.code)
        ? result.code : '(unavailable)';
    const message = `Viewport ${width} | ${operation} | HTTP ${result.status} | code ${code}`;
    journey.checkHttp({ operation, status: result.status, expectedStatus, code, expectedCode });
    assert.equal(result.status, expectedStatus, message);
    if (expectedCode !== undefined) assert.equal(result.code, expectedCode, message);
}

async function expectStatus(pending, expectedStatus, operation) {
    const result = await pending;
    const problem = result.status() !== expectedStatus ? await result.json().catch(() => null) : null;
    assertHttp({ status: result.status(), code: problem?.code }, expectedStatus, operation);
    return result;
}

/** Reads the built-in question as a person would. Each answer is good once, so every submission needs this. */
async function solve(page) {
    await page.locator('#captcha:not([readonly])').waitFor();
    const [, first, second] = /^حاصل جمع ([۱-۹]) و ([۱-۹]) چند است؟$/.exec(await page.locator('label[for=captcha]').textContent());
    const sum = '۰۱۲۳۴۵۶۷۸۹'.indexOf(first) + '۰۱۲۳۴۵۶۷۸۹'.indexOf(second);
    await page.fill('#captcha', String(sum).replace(/[0-9]/g, digit => '۰۱۲۳۴۵۶۷۸۹'[digit]));
}

async function signIn(page, target, entry) {
    const membership = `membership ${target.toUpperCase()}`;
    const entryUrl = app + '/b/test-' + entry + '/sign-in';
    journey.at(membership + ': render branded sign-in', entryUrl);
    await page.goto(entryUrl, { waitUntil: 'commit' });
    await visible(page, '#credentials-form');
    await brand(page, entry, '.signin[data-brand]');
    await withinViewport(page);
    await page.fill('#login', login);
    await page.fill('#password', password);
    await solve(page);
    journey.at(membership + ': submit credentials and list memberships');
    await Promise.all([
        expectStatus(response(page, '/api/auth/staff/sign-in', 'POST'), 409, `${membership}: choose membership`),
        page.locator('#credentials-form button[type=submit]').click(),
    ]);
    await visible(page, 'input[name=membership]');
    assert.equal(await page.locator('input[name=membership]').count(), 2);
    await page.check('input[value="' + (target === 'a' ? memberA : memberB) + '"]');
    await solve(page);
    journey.at(membership + ': request OTP');
    await Promise.all([
        expectStatus(response(page, '/api/auth/staff/sign-in', 'POST'), 202, `${membership}: issue OTP`),
        page.locator('#credentials-form button[type=submit]').click(),
    ]);
    await visible(page, '#code');
    await withinViewport(page);
    const code = await ask('otp');
    const wrongCode = code === '000000' ? '000001' : '000000';
    await page.fill('#code', wrongCode);
    journey.at(membership + ': reject wrong OTP');
    await Promise.all([
        expectStatus(response(page, '/api/auth/staff/otp', 'POST'), 401, `${membership}: reject wrong OTP`),
        page.locator('#code-form button[type=submit]').click(),
    ]);
    await page.fill('#code', code.replace(/[0-9]/g, digit => '۰۱۲۳۴۵۶۷۸۹'[Number(digit)]));
    journey.at(membership + ': accept correct OTP and confirm session', app + '/');
    await Promise.all([
        expectStatus(response(page, '/api/auth/staff/otp', 'POST'), 204, `${membership}: accept correct OTP`),
        page.locator('#code-form button[type=submit]').click(),
    ]);
    journey.at(membership + ': redirect to Home after OTP', app + '/');
    await journey.waitForURL(app + '/');
    journey.at(membership + ': render authenticated Home', app + '/');
    await visible(page, '#sign-out');
    await visible(page, '.home-results :is(.state-chart a, .first-case)');
    await brand(page, target, '.shell[data-brand]');
    await withinViewport(page);
}

async function makeCase(page) {
    journey.at('membership A: render and fill new case', app + '/cases/new');
    await page.goto(app + '/cases/new');
    await visible(page, '#case-form');
    await page.fill('#registrant-mobile', '۰۹۱۲۳۴۵۶۷۸۹');
    await page.check('#accident-kind input[value=SingleVehicle]');
    await page.check('#loss-kind input[value=Financial]');
    await page.fill('#occurred-at', '۱۴۰۴/۱۰/۱۱ ۱۰:۰۰');
    assert.equal(await page.inputValue('#occurred-time'), '۱۰:۰۰', 'A pasted moment must fill both fields');
    await page.fill('#manual-address', 'نشانی ساختگی مرورگر');
    await page.fill('#vehicle-0', 'خودروی نمونه');
    assert.equal(await page.locator('.ready-item[data-done=false]').count(), 0, 'Everything registration needs is there');

    journey.at('membership A: submit new case draft');
    const [draft] = await Promise.all([
        expectStatus(response(page, '/api/cases', 'POST'), 201, 'POST /api/cases (create draft)'),
        page.locator('#case-form button[type=submit]').click(),
    ]);
    const { caseId } = await draft.json();
    const uiPath = '/cases/' + caseId;
    const apiPath = '/api' + uiPath;
    journey.at('membership A: navigate to newly created draft', app + uiPath);
    await journey.waitForURL(app + uiPath);
    journey.at('membership A: render and edit draft', app + uiPath);
    await visible(page, '#register');

    await page.fill('#manual-address', 'نشانی ویرایش‌شدهٔ مرورگر');
    const [edited] = await Promise.all([
        expectStatus(response(page, apiPath + '/accident-facts', 'PUT'), 200, 'PUT /api/cases/{caseId}/accident-facts'),
        page.locator('#case-form button[type=submit]').click(),
    ]);
    assert.equal((await edited.json()).manualAddress, 'نشانی ویرایش‌شدهٔ مرورگر');
    journey.at('membership A: register draft');
    const [registered] = await Promise.all([
        expectStatus(response(page, apiPath + '/register', 'POST'), 200, 'POST /api/cases/{caseId}/register'),
        page.locator('#register').click(),
    ]);
    assert.equal((await registered.json()).state, 'Open');
    await visible(page, '#case-facts');
    assert.equal(await page.locator('#case-form').count(), 0, 'A registered case is read, not edited');
    assert.ok(await page.evaluate(() => document.activeElement?.matches('.saved-notice')), 'The keyboard goes to what happened');
    console.log('PASS create, edit, register');

    journey.at('membership A: upload attachment');
    await openSection(page, 'documents');
    await visible(page, '#docs-empty');
    await page.locator('#file-input').setInputFiles({ name: 'synthetic.pdf', mimeType: 'application/pdf', buffer: pdf });
    await Promise.all([
        expectStatus(response(page, apiPath + '/attachments', 'POST'), 201, 'POST /api/cases/{caseId}/attachments'),
        page.locator('#upload-form button').click(),
    ]);
    await visible(page, '.documents a[download]');
    assert.equal(await page.inputValue('#file-input'), '');
    journey.at('membership A: download attachment');
    const link = page.locator('.documents a[download]').first();
    const content = new URL(await link.getAttribute('href'), app + '/').pathname;
    assert.ok(content.startsWith(mount + '/api/'));
    const [download] = await Promise.all([page.waitForEvent('download'), link.click()]);
    assert.equal(await download.failure(), null);
    assert.equal(download.suggestedFilename(), 'synthetic.pdf');
    assert.deepEqual(await readFile(await download.path()), pdf);
    await page.getByRole('button', { name: 'پیش‌نمایش PDF' }).click();
    const pdfPreview = page.getByRole('link', { name: 'باز کردن PDF در تب جدید' });
    await pdfPreview.waitFor();
    assert.match(await pdfPreview.getAttribute('href'), /^blob:/);
    await page.getByRole('button', { name: 'بستن پیش‌نمایش PDF' }).click();
    journey.at('membership A: upload and preview a synthetic photograph');
    const fileName = 'synthetic.png';
    const png = await readFile(new URL('./synthetic.png', import.meta.url));
    await page.locator('#file-input').setInputFiles({ name: fileName, mimeType: 'image/png', buffer: png });
    const [photograph] = await Promise.all([
        expectStatus(response(page, apiPath + '/attachments', 'POST'), 201, 'POST photograph'),
        page.locator('#upload-form button').click(),
    ]);
    const { attachmentId, state, mediaType } = await photograph.json();
    assert.match(attachmentId, /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i);
    assert.equal(state, 'Available', 'The development scanner must release the synthetic photograph');
    assert.equal(mediaType, 'image/png');
    await verifyPhotographPreview(page, fileName, app + apiPath + '/attachments/' + attachmentId + '/content');
    await withinViewport(page);
    console.log('PASS upload, input reset, matching HTTPS download');
    journey.at('membership A: refresh registered case', app + uiPath);
    await page.reload();
    await visible(page, '#case-facts');
    await openSection(page, 'documents');
    await visible(page, '.documents a[download]');
    journey.at('membership A: read registration history and find this case by reference');
    await openSection(page, 'history');
    await visible(page, '.case-history li');
    await page.goto(app + '/cases');
    // On a phone the filters are folded behind their button. isVisible does not wait for the page to render.
    await visible(page, '.case-filters');
    if (await page.locator('.filters-toggle').isVisible()) await page.locator('.filters-toggle').click();
    await page.fill('#case-reference', caseId);
    await page.locator('.case-filters button[type=submit]').click();
    await visible(page, `.case-list-table a[href="cases/${caseId}"]`);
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
    browser = await launchFixture(chromium, origin, fixture.pin);
    console.log('Chromium ' + browser.version() + ' | Node ' + process.version);
    const options = { viewport: { width, height: 900 }, acceptDownloads: true };
    const a = await browser.newContext(options);
    const pageA = await a.newPage();
    const startupA = observeRuntime(pageA);
    journey.attach(pageA);
    journey.at('anonymous: open protected cases', app + '/cases');
    await pageA.goto(app + '/cases', { waitUntil: 'commit' });
    const anonymousSignIn = app + '/sign-in?returnUrl=%2Fcases';
    journey.at('anonymous: redirect to sign-in', anonymousSignIn);
    await journey.waitForURL(anonymousSignIn);
    journey.at('anonymous: render sign-in and verify API refusal', anonymousSignIn);
    await visible(pageA, '#credentials-form');
    mark('runtime.ready');
    await assertProblem(pageA, '/api/cases', 401, 'authentication_required', 'GET /api/cases (anonymous)');
    await signIn(pageA, 'a', 'b');
    console.log('PASS membership A, OTP, public and session brand, Home');
    const created = await makeCase(pageA);
    journey.at('membership A: close browser context');
    assert.equal(startupA.failed, 0);
    await a.close();

    journey.at('fixture: advance OTP clock');
    assert.equal(await ask('advance'), 'advanced');
    const b = await browser.newContext(options);
    const pageB = await b.newPage();
    const startupB = observeRuntime(pageB);
    journey.attach(pageB);
    await signIn(pageB, 'b', 'a');
    console.log('PASS membership B, OTP, public and session brand, Home');
    journey.at('membership B: verify Tenant isolation and write permission');
    await assertProblem(pageB, created.apiPath, 404, 'resource_unavailable', 'membership B: GET case belonging to A');
    await assertProblem(pageB, created.content, 404, 'resource_unavailable', 'membership B: GET attachment belonging to A');
    await assertProblem(pageB, '/api/cases', 403, 'permission_denied', 'membership B: POST /api/cases without permission', 'POST');
    journey.at('membership B: open case belonging to A', app + created.uiPath);
    await pageB.goto(app + created.uiPath);
    await visible(pageB, '#content .state');
    journey.at('membership B: open own case', app + '/cases/' + ownCaseB);
    await pageB.goto(app + '/cases/' + ownCaseB);
    await visible(pageB, '#case-form');
    await withinViewport(pageB);
    journey.at('membership B: open missing route', app + '/not-found');
    await pageB.goto(app + '/not-found');
    await visible(pageB, '#content .page-state h1');
    // An address nobody has, typed by someone who is signed in: the same page, and the answer says 404.
    journey.at('membership B: open unknown address', app + '/no-such-page');
    assert.equal((await pageB.goto(app + '/no-such-page')).status(), 404);
    await visible(pageB, '#content .page-state h1');
    await visible(pageB, '#sign-out');
    const brandedSignIn = app + '/b/test-b/sign-in';
    journey.at('membership B: submit sign-out', brandedSignIn);
    await Promise.all([
        expectStatus(response(pageB, '/api/auth/sign-out', 'POST'), 204, 'membership B: POST /api/auth/sign-out'),
        pageB.locator('#sign-out').click(),
    ]);
    journey.at('membership B: redirect to branded sign-in after sign-out', brandedSignIn);
    await journey.waitForURL(brandedSignIn);
    journey.at('membership B: render branded sign-in after sign-out', brandedSignIn);
    await visible(pageB, '#credentials-form');
    assert.equal(startupB.failed, 0);
    await b.close();
    console.log('PASS protected and missing routes, permissions, tenant isolation, responsive RTL and sign-out');
} catch (error) {
    console.log('JOURNEY_FAILURE ' + JSON.stringify(journey.failure(error)));
    process.exitCode = 1;
} finally {
    await browser?.close();
    input.close();
}
