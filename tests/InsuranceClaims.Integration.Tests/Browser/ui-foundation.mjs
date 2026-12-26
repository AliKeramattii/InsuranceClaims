import { launchFixture } from './browser-tls.mjs';
import assert from 'node:assert/strict';
import { mkdir, readFile } from 'node:fs/promises';
import { join } from 'node:path';
import { chromium } from 'playwright';
import { observeJourney } from './journey-observation.mjs';
import { verifyPhotographPreview } from './photograph-preview.mjs';
import { openSection } from './case-sections.mjs';

const [origin, pin, domain, mount, output] = process.argv.slice(2);
const shared = new URL(origin);
const dedicated = new URL(origin);
dedicated.hostname = domain;
const browser = await launchFixture(chromium, origin, pin, domain);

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
            const anonymousSession = response.status() === 401 && url.pathname.endsWith('/api/auth/session');
            const expectedDisabledMap = response.status() === 503 && response.request().method() === 'POST'
                && url.pathname === mount + '/api/cases/aecdee1a-58ef-4139-99ad-03697b97a1cd/location/map';
            const unavailableWorkspaceNav = response.status() === 403 && url.search === '?limit=1'
                && ['/api/assignments/mine', '/api/insurer/claim-referrals'].some(path => url.pathname === mount + path);
            const scriptedRefusal = response.status() === 400 && url.pathname === mount + '/api/auth/staff/sign-in';
            if (!url.pathname.startsWith(mount + '/') || ![shared.origin, dedicated.origin].includes(url.origin)
                || (response.status() >= 400 && !anonymousSession && !unavailableWorkspaceNav && !expectedDisabledMap && !scriptedRefusal)) {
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
        await verifyCaptcha(page, width, height);
        assert.deepEqual(failures, [], `Security question at ${width}x${height}`);
        await verifyAnotherCode(page, width, height);
        assert.deepEqual(failures, [], `Another code at ${width}x${height}`);
        await verifyPlatformPresentation(page, width, height);
        assert.deepEqual(failures, [], `Platform presentation at ${width}x${height}`);
        await verifyCasePresentation(page, width, height);
        assert.deepEqual(failures, [], `Case presentation at ${width}x${height}`);
        await page.close();
    }
    // Start Chrome with the real, unintercepted runtime journey. Install request interception
    // for the redirect diagnostic only in its own fresh context, after that startup has completed.
    await verifyInteractiveRedirectBeforeLoad();
    console.log(`PASS ${mount || '/'} on Chromium ${browser.version()} at 360×800, 390×844, 768×1024 and 1440×1024`);
} finally {
    await browser.close();
}

/** The built-in question from the real endpoint. Only the refusal of the sign-in is scripted: this host has no database. */
async function verifyCaptcha(page, width, height) {
    const root = shared.origin + mount;
    // The whole address: the page being left, on the brokerage's own domain, may still be getting its question.
    // Its body is gone with that page, so only the answer to this page may be read.
    const asked = () => page.waitForResponse(r => r.url() === root + '/api/auth/staff/captcha');
    const label = page.locator('label[for=captcha]'), field = page.locator('#captcha');
    const question = /^حاصل جمع [۱-۹] و [۱-۹] چند است؟$/;
    const sent = [];
    const path = '**/api/auth/staff/sign-in';
    await page.route(path, route => { sent.push(route.request().postDataJSON().captchaResponse);
        return route.fulfill({ status: 400, contentType: 'application/problem+json', body: JSON.stringify({ code: 'captcha_rejected' }) }); });
    const [answer] = await Promise.all([asked(), page.goto(root + '/sign-in')]);
    const first = await answer.json();
    assert.deepEqual(Object.keys(first).sort(), ['challengeId', 'expiresAt', 'question']);
    await page.locator('#captcha:not([readonly])').waitFor();
    assert.match(first.question, question);
    assert.equal(await label.textContent(), first.question);
    assert.equal(await label.evaluate(el => getComputedStyle(el).direction), 'rtl');
    await label.click();
    assert.equal(await field.evaluate(el => el === document.activeElement), true);
    assert.equal(await field.evaluate(el => getComputedStyle(el).outlineStyle), 'solid');
    assert.ok((await field.boundingBox()).height >= 44);
    const plain = await page.evaluate(() => document.documentElement.outerHTML);
    assert.ok(!plain.includes(first.challengeId), 'The reference is kept out of the page');

    await page.fill('#login', 'synthetic@example.invalid');
    await page.fill('#password', 'Synthetic-only-1');
    await page.keyboard.press('Tab');
    await field.focus();
    await page.keyboard.type('۱۲');
    for (const scheme of ['light', 'dark']) {
        await page.emulateMedia({ colorScheme: scheme });
        assert.ok(await contrast(label) >= 4.5, `${scheme} question`);
        assert.ok(await contrast(page.locator('#captcha-help')) >= 4.5, `${scheme} hint`);
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth));
        await page.locator('#captcha-help').scrollIntoViewIfNeeded();
        await page.screenshot({ path: join(output, `captcha-${scheme}-${mount ? 'mounted' : 'root'}-${width}x${height}.png`), animations: 'disabled' });
    }
    await page.emulateMedia({ colorScheme: null });
    const [renewed] = await Promise.all([asked(), page.keyboard.press('Enter')]);
    const second = await renewed.json();
    await page.locator('#captcha:not([readonly])').waitFor();
    assert.deepEqual(sent, [first.challengeId + '.۱۲']);
    assert.notEqual(second.challengeId, first.challengeId);
    assert.equal(await label.textContent(), second.question);
    assert.equal(await field.inputValue(), '');
    assert.equal(await page.locator('#password').inputValue(), 'Synthetic-only-1');
    await page.locator('[role=alert]').getByText('بررسی امنیتی').waitFor();
    await page.unroute(path);
}

/** The contrast of a text with the nearest background painted behind it. */
function contrast(locator) {
    return locator.evaluate(element => {
        const canvas = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
        const light = colour => {
            canvas.clearRect(0, 0, 1, 1); canvas.fillStyle = colour; canvas.fillRect(0, 0, 1, 1);
            const [r, g, b] = [...canvas.getImageData(0, 0, 1, 1).data].map(x => x / 255).map(x => x <= 0.04045 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4);
            return 0.2126 * r + 0.7152 * g + 0.0722 * b;
        };
        let behind = element;
        while (behind.parentElement && /^(rgba\(0, 0, 0, 0\)|transparent)$/.test(getComputedStyle(behind).backgroundColor)) behind = behind.parentElement;
        const [a, b] = [light(getComputedStyle(element).color), light(getComputedStyle(behind).backgroundColor)].sort((x, y) => y - x);
        return (a + 0.05) / (b + 0.05);
    });
}

/** The code step in a real browser: which phone, the wait, another code. The limits themselves are verified on the server. */
async function verifyAnotherCode(page, width, height) {
    const root = shared.origin + mount;
    const sent = seconds => ({ status: 202, json: { expiresAt: '2030-01-01T00:05:00Z', maskedPhone: '0912***4567',
        resendAt: new Date(Date.parse('2030-01-01T00:00:00Z') + seconds * 1000).toISOString() } });
    const paths = ['sign-in', 'resend'].map(name => `**/api/auth/staff/${name}`);
    const asked = [];
    await page.route(paths[0], route => route.fulfill(sent(2)));
    await page.route(paths[1], route => { asked.push(route.request()); return route.fulfill(sent(60)); });
    await page.goto(root + '/sign-in');
    await page.fill('#login', 'synthetic@example.invalid');
    await page.fill('#password', 'Synthetic-only-1');
    await page.fill('#captcha', 'synthetic');
    await page.locator('#credentials-form button[type=submit]').click();
    await page.locator('#code').waitFor();
    // Inside its own left-to-right run; loose in the sentence the number would be read backwards.
    assert.equal(await page.locator('#code-intro bdi[dir=ltr]').textContent(), '۰۹۱۲***۴۵۶۷');
    assert.match(await page.locator('[role=timer]').textContent(), /^۰:۰[۱۲]$/);
    assert.equal(await page.locator('#resend-code').count(), 0);

    await page.locator('#resend-code').click(); // Waits for the button, which comes with the end of the count.
    await page.locator('.signin-resent').waitFor();
    assert.equal(asked.length, 1);
    assert.equal(asked[0].postData(), null);
    assert.ok(asked[0].headers()['x-csrf-token']);
    assert.match(await page.locator('[role=timer]').textContent(), /^(۱:۰۰|۰:۵۹)$/);
    assert.equal(await page.locator('#code').evaluate(el => el === document.activeElement), true);
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth));
    await page.screenshot({ path: join(output, `another-code-${mount ? 'mounted' : 'root'}-${width}x${height}.png`), animations: 'disabled' });
    for (const path of paths) await page.unroute(path);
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
        ['/api/platform/providers', { items: [{ service: 'PrivateStorage', configured: false, development: false }] }],
        ['/api/cases?limit=1', { items: [] }],
        ['/api/members?pageSize=1', { items: [] }],
        ['/api/notifications/unread-count', { unreadCount: 0 }],
        [`/api/platform/feature-flags/${scope}`, { registryVersion: 1, items }],
        [`/api/platform/feature-flags/${scope}/${feature}`, items.find(item => item.feature === feature)],
    ];
    await page.route(url => url.href === root + '/api/assignments/mine?limit=1',
        route => route.fulfill({ status: 403, json: { code: 'permission_denied' } }));
    await page.route(url => url.href === root + '/api/insurer/claim-referrals?limit=1',
        route => route.fulfill({ status: 403, json: { code: 'permission_denied' } }));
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
    await page.goto(root + '/platform/providers');
    await page.getByText('ذخیره‌سازی خصوصی', { exact: true }).waitFor();
    assert.equal(await page.locator('.admin-table tbody tr').count(), 1);
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth));
}

async function verifyCasePresentation(page, width, height) {
    // Test responses let the real UI exercise layout and the ordering of upload and refresh.
    const root = shared.origin + mount;
    const caseId = 'c1379593-c49b-4144-9092-308a9d8bd00d';
    const otherId = 'aecdee1a-58ef-4139-99ad-03697b97a1cd';
    const attachmentId = 'f7d1c416-b515-4340-889d-ee5f54022433';
    const pdfId = '6b2ed21c-ae2c-44e1-a983-2d923bec91dd';
    const item = {
        caseId, state: 'Open', reviewReadiness: 'NotConfirmed', createdAt: '2026-12-10T09:30:00Z',
        accidentOccurredAt: '2026-12-10T08:30:00Z', accidentKind: 'TwoVehicle', lossKind: 'Financial',
        manualAddress: 'نشانی آزمایشی، میدان نمونه، خیابان نمونه',
        vehicles: [{ vehicleModel: 'خودروی نمونهٔ اول' }, { vehicleModel: 'خودروی نمونهٔ دوم' }],
    };
    const casePath = '/api/cases/' + caseId;
    const content = casePath + '/attachments/' + attachmentId + '/content';
    const pdfContent = casePath + '/attachments/' + pdfId + '/content';
    const previewImage = await readFile(new URL('./synthetic.png', import.meta.url));
    const fileName = 'synthetic.png';
    const photograph = { attachmentId, mediaType: 'image/png', state: 'Available', fileName,
        sizeBytes: previewImage.length, createdAt: item.createdAt };
    const pdfAttachment = { attachmentId: pdfId, mediaType: 'application/pdf', state: 'Available',
        fileName: 'synthetic.pdf', createdAt: item.createdAt };
    const refresh = Promise.withResolvers();
    let uploaded = false;
    const next = new Map([
        ['/api/cases/registration-options', {"accidentKinds":["TwoVehicle","SingleVehicle","Pedestrian","FixedObject","ThirdPartyProperty"],"lossKinds":["Financial","Bodily","Both"]}],
        [casePath, item],
        ['/api/cases/' + otherId, { ...item, state: 'Draft', caseId: otherId, accidentKind: 'SingleVehicle' }],
        [casePath + '/parties', { parties: [] }],
        [casePath + '/insurance-policies', { policies: [{ side: 'InjuredParty', coverage: 'ThirdParty', insurerName: 'بیمه‌گر آزمایشی' }] }],
        [casePath + '/review', { caseId, reviewReadiness: 'NotConfirmed',
            permissions: { updateDetails: true, confirmReview: true, resolveDuplicate: true, manageDocumentRequests: true } }],
        [casePath + '/duplicate-candidates', { items: [{ ...item, caseId: otherId, matchedOn: ['AccidentTime'] }] }],
        [casePath + '/document-requests', { items: [] }],
    ]);

    await page.route(root + '/api/auth/antiforgery', route => route.fulfill({
        json: { headerName: 'X-CSRF-TOKEN', token: 'browser-fixture-csrf' },
    }));
    await page.route(url => url.href === root + '/api/cases?limit=15', route => {
        assert.equal(route.request().method(), 'GET');
        return route.fulfill({ json: { items: [item, { ...item, caseId: otherId, state: 'Draft',
            reviewReadiness: 'NotConfirmed', accidentKind: 'SingleVehicle' }] } });
    });
    await page.route(url => url.href.startsWith(root + '/api/cases/'), route => {
        const method = route.request().method();
        const path = route.request().url().slice(root.length);
        if (path === '/api/cases/' + otherId + '/location/map') {
            assert.equal(method, 'POST');
            assert.equal(route.request().headers()['x-csrf-token'], 'browser-fixture-csrf');
            return route.fulfill({ status: 503, json: { code: 'address_lookup_not_configured' } });
        }
        if (path === casePath + '/attachments' && method === 'POST') {
            assert.equal(route.request().headers()['x-csrf-token'], 'browser-fixture-csrf');
            assert.equal(route.request().headers()['content-type'], 'image/png');
            assert.deepEqual(route.request().postDataBuffer(), previewImage);
            uploaded = true;
            return route.fulfill({ status: 201, json: photograph });
        }
        assert.equal(method, 'GET');
        if (path === casePath + '/attachments?offset=15&limit=15') {
            return route.fulfill({ json: { items: [{ ...pdfAttachment, attachmentId: otherId, fileName: 'older.pdf' }], total: 16 } });
        }
        if (path === casePath + '/attachments?offset=0&limit=15') {
            if (!uploaded) return route.fulfill({ json: { items: [pdfAttachment], nextOffset: 15, total: 16 } });
            return refresh.promise.then(() => route.fulfill({ json: { items: [photograph, pdfAttachment] } }));
        }
        if (path === content) {
            return route.fulfill({ contentType: 'image/png', headers: { 'content-disposition': 'attachment; filename=synthetic.png' },
                body: previewImage });
        }
        if (path === pdfContent) {
            return route.fulfill({ contentType: 'application/pdf', body: '%PDF-1.4\n%%EOF\n' });
        }
        assert.ok(next.has(path), path);
        return route.fulfill({ json: next.get(path), headers: { etag: '"2"' } });
    });

    async function capture(screen) {
        assert.ok(await page.evaluate(async () => {
            await document.fonts.ready;
            window.scrollTo(0, 0);
            return document.documentElement.dir === 'rtl'
                && document.documentElement.scrollWidth <= document.documentElement.clientWidth;
        }), `${screen} overflow at ${width}×${height}`);
        await page.screenshot({ path: join(output, `case-${screen}-${mount ? 'mounted' : 'root'}-${width}x${height}.png`),
            animations: 'disabled', fullPage: true });
    }

    await page.goto(root + '/cases');
    await page.locator('.case-list-table tbody tr').nth(1).waitFor();
    assert.equal(await page.locator('#case-reference').evaluate(el => getComputedStyle(el).direction), 'ltr');
    await capture('list');

    await page.goto(root + '/cases/new');
    await page.locator('#case-form').waitFor();
    assert.equal(await page.locator('#manual-address').isEnabled(), true);
    await capture('register');

    await page.goto(root + '/cases/' + otherId);
    await page.locator('#manual-address').fill('نشانی دستی آزمایشی');
    await page.getByRole('button', { name: 'انتخاب محل روی نقشهٔ نشان' }).click();
    await page.getByText('نقشه در دسترس نیست. نشانی را دستی وارد کنید.').waitFor();
    assert.equal(await page.locator('#manual-address').inputValue(), 'نشانی دستی آزمایشی');
    assert.equal(await page.locator('iframe').count(), 0);
    await capture('manual-fallback');
    await page.locator('#manual-address').fill(item.manualAddress);

    await page.goto(root + '/cases/' + caseId);
    await openSection(page, 'documents');
    await page.getByRole('button', { name: 'پیش‌نمایش PDF' }).click();
    const pdfLink = page.getByRole('link', { name: 'باز کردن PDF در تب جدید' });
    await pdfLink.waitFor();
    assert.match(await pdfLink.getAttribute('href'), /^blob:/);
    await page.getByRole('button', { name: 'بستن پیش‌نمایش PDF' }).click();
    await page.locator('#docs-next').click();
    await page.getByText('older.pdf', { exact: true }).waitFor();
    await page.locator('.documents .pager-position').getByText('صفحهٔ ۲ از ۲').waitFor();
    assert.ok(await page.locator('#docs-next').isDisabled());
    await capture('documents-second-page');
    const attachmentsUrl = root + casePath + '/attachments';
    await page.locator('#file-input').setInputFiles({ name: fileName, mimeType: 'image/png', buffer: previewImage });
    const refreshRequested = page.waitForRequest(request => request.url() === attachmentsUrl + '?offset=0&limit=15' && request.method() === 'GET');
    const [stored] = await Promise.all([
        page.waitForResponse(response => response.url() === attachmentsUrl && response.request().method() === 'POST'),
        page.locator('#upload-form button').click(),
    ]);
    assert.equal(stored.status(), 201);
    await refreshRequested;
    // Start the preview interaction while the refreshed list is still in flight.
    const preview = verifyPhotographPreview(page, fileName, root + content);
    refresh.resolve();
    await preview;
    assert.ok(await page.locator('.case-file-table').evaluate(el => el.scrollWidth <= el.clientWidth),
        `Documents overflow at ${width}×${height}`);
    await capture('documents');

    await openSection(page, 'review');
    await page.locator('#confirm-review-form').waitFor();
    await page.locator('#review-duplicate-form').waitFor();
    await page.getByRole('button', { name: 'مقایسه', exact: true }).click();
    await page.locator('.case-comparison section').nth(1).waitFor();
    await capture('review');
}

async function verifyInteractiveRedirectBeforeLoad() {
    const width = 1280;
    const context = await browser.newContext({ viewport: { width, height: 900 } });
    const page = await context.newPage();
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
        // One pinned HTTPS request isolates session transport from the first concurrent WASM requests.
        // Keep it off the observed page so it cannot satisfy the app's own 401 assertion below.
        const sessionUrl = shared.origin + mount + '/api/auth/session';
        journey.at('load probe: anonymous HTTPS session', sessionUrl);
        const transport = await context.newPage();
        try {
            const response = await transport.goto(sessionUrl, { waitUntil: 'load' });
            assert.equal(response?.url(), sessionUrl);
            assert.equal(response.status(), 401);
        } finally {
            await transport.close();
        }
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
        await context.close();
    }
}
