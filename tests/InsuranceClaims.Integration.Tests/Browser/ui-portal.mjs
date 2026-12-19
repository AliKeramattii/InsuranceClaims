import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { mkdir } from 'node:fs/promises';
import { join } from 'node:path';
import { chromium } from 'playwright';

const [origin, pin, domain, mount, output] = process.argv.slice(2);
const browser = await chromium.launch({
    executablePath: process.env.IC_TEST_CHROME || undefined,
    args: ['--no-proxy-server', '--host-resolver-rules=MAP ' + domain + ' 127.0.0.1',
        '--ignore-certificate-errors-spki-list=' + pin],
});
const now = '2026-12-19T10:00:00Z';
try {
    await mkdir(output, { recursive: true });
    for (const [width, height] of [[360, 800], [390, 844], [768, 1024], [1440, 1024]]) {
        for (const personal of [true, false]) {
            const page = await browser.newPage({ viewport: { width, height } });
            page.setDefaultTimeout(12000);
            const errors = [];
            page.on('pageerror', e => errors.push(e.message));
            const dedicated = personal && (width === 390 || width === 1440);
            const host = new URL(origin);
            if (dedicated) host.hostname = domain;
            const root = host.origin + mount;
            const prefix = personal && !dedicated ? '/b/test-a' : '';
            const api = prefix + '/api';
            const csrf = randomUUID();
            const caseId = randomUUID(), requestId = randomUUID(), itemId = randomUUID();
            const notice = randomUUID(), payment = randomUUID();
            const tracking = { caseId, status: 'InProgress', parties: [{ partyId: randomUUID(), side: 'InjuredParty', roles: ['Driver'] }] };
            const request = { requestId, state: 'Open', createdAt: now };
            let otp = false, revoked = false, uploaded = false, read = false, filtered = false;
            const cases = api + '/personal/cases';
            const requests = cases + '/' + caseId + '/document-requests';
            const item = requests + '/' + requestId;
            const inbox = api + (personal ? '/personal' : '') + '/notifications';

            await page.route(url => url.pathname.includes('/api/'), async route => {
                const req = route.request();
                const url = new URL(req.url());
                const path = url.pathname.slice(mount.length);
                const send = (json, status = 200, headers) => route.fulfill({ json, status, headers });
                const empty = () => route.fulfill({ status: 204 });
                if (url.origin !== host.origin || !url.pathname.startsWith(mount + '/')) errors.push('outside mount');
                if (req.method() !== 'GET' && req.headers()['x-csrf-token'] !== csrf) errors.push('csrf');
                if (path === api + '/auth/session') {
                    if (personal && !otp) return send({ code: 'authentication_required' }, 401);
                    return send({ authLevel: personal ? 'Otp' : 'Mfa', organizationName: personal ? null : 'کارگزاری آزمایشی', brand: null });
                }
                if (personal && path === '/api/auth/session') return send({ code: 'authentication_required' }, 401);
                if (path === api + '/auth/antiforgery') return send({ headerName: 'X-CSRF-TOKEN', token: csrf });
                if (personal && path === api + '/auth/personal/sign-in') return route.fulfill({ status: 202 });
                if (personal && path === api + '/auth/personal/otp') { otp = true; return empty(); }
                if (personal && !otp) errors.push('data before OTP');
                if (path === inbox + '/unread-count') return send({ unreadCount: read ? 0 : 1 });
                if (path === inbox) return send({ items: [{ notificationId: notice, createdAt: now, readAt: read ? now : null,
                    preview: 'UNTRUSTED', destination: '/cases/' + randomUUID() }], offset: 0, limit: 10, total: 1 });
                if (path === inbox + '/' + notice + '/read') { read = true; return empty(); }
                if (personal) {
                    if (path === cases) return send({ items: [tracking], nextOffset: null });
                    if (path === cases + '/' + caseId) return revoked ? send({ code: 'resource_unavailable' }, 404) : send(tracking);
                    if (path === requests) return send({ items: [request], nextOffset: null });
                    if (path === item) return send({ ...request, items: [{ itemId, description: 'تصویر محل حادثه',
                        category: null, isRequired: true, responseState: uploaded ? 'Quarantined' : 'AwaitingResponse',
                        submittedAt: uploaded ? now : null }] }, 200, { etag: uploaded ? '"v2"' : '"v1"' });
                    if (path === item + '/items/' + itemId + '/responses') {
                        if (req.headers()['if-match'] !== '"v1"' || req.headers()['content-type'] !== 'image/png' ||
                            !req.headers()['content-disposition']?.includes('synthetic.png') || !req.postDataBuffer()?.length)
                            errors.push('upload headers or body');
                        uploaded = true;
                        return send({ itemId, responseState: 'Quarantined', submittedAt: now }, 201);
                    }
                    errors.push('unexpected personal request ' + path);
                } else {
                    if (path === '/api/cases/summary') return send({ total: 3, byState: [{ state: 'Open', count: 3 }] });
                    if (path === '/api/cases') return send({ items: [] });
                    if (path === '/api/reports/payments') {
                        filtered ||= url.searchParams.get('state') === 'Valid' && url.searchParams.get('from') === '2026-03-21';
                        return send({ generatedAt: now, counts: [{ state: 'Valid', count: 1 }], validAmountRials: '12345678901234567',
                            items: [{ id: payment, state: 'Valid', recordedAt: now, paymentDate: '2026-12-18',
                                amountRials: '12345678901234567', ownerTenantId: null }], nextOffset: null });
                    }
                }
                return send({ code: 'permission_denied' }, 403);
            });

            async function capture(name) {
                await page.evaluate(() => document.fonts.ready);
                assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth), name + width);
                await page.screenshot({ path: join(output, name + '-' + (mount ? 'mounted' : 'root') + '-' + width + 'x' + height + '.png'),
                    fullPage: true, animations: 'disabled' });
            }

            if (personal) {
                await page.goto(root + prefix + '/sign-in?personal=true');
                await page.locator('#personal-mobile').fill('۰۹۱۲۳۴۵۶۷۸۹');
                await page.locator('form button[type=submit]').click();
                await page.locator('#personal-code').fill('۱۲۳۴۵۶');
                await page.locator('form button[type=submit]').click();
                const card = page.locator('[data-tracking="' + caseId + '"]');
                await card.waitFor();
                if (dedicated) {
                    await page.goto(root + '/');
                    await card.waitFor();
                    assert.equal(await page.locator('.shell').count(), 0);
                }
                await capture('personal');
                await card.click();
                await page.locator('[data-request="' + requestId + '"]').click();
                const upload = page.locator('[data-item="' + itemId + '"]');
                await upload.locator('input[type=file]').setInputFiles(join(import.meta.dirname, 'synthetic.png'));
                await upload.getByRole('button', { name: 'ارسال مدرک' }).click();
                await upload.getByText('در قرنطینه', { exact: true }).waitFor();
                await capture('response');
                await page.getByRole('button', { name: /اعلان‌ها/ }).click();
                const article = page.locator('[data-notice="' + notice + '"]');
                await article.waitFor();
                assert.equal(await article.locator('a').count(), 0);
                assert.doesNotMatch(await article.innerText(), /UNTRUSTED/);
                await article.locator('button').click();
                await page.locator('[data-unread=no]').waitFor();
                await capture('inbox');
                await page.getByRole('button', { name: 'پرونده‌های من' }).click();
                revoked = true;
                await card.click();
                await page.getByRole('button', { name: 'بازخوانی فهرست' }).waitFor();
                assert.doesNotMatch(await page.locator('.personal').innerText(), new RegExp(caseId));
                await page.getByRole('button', { name: 'ثبت حادثه' }).click();
                await page.locator('.personal form').waitFor();
                await capture('preparation');
                const local = page.locator('.personal form');
                await local.getByLabel('نقش شما').selectOption({ label: 'زیان‌دیده' });
                await local.getByLabel('نوع خسارت').selectOption('Both');
                await local.getByLabel('نوع حادثه').selectOption('SingleVehicle');
                await local.getByLabel(/تاریخ و ساعت/).fill('۱۴۰۴/۱۰/۱۱ ۱۰:۰۰');
                await local.getByLabel('مدل خودرو').fill('خودروی آزمایشی');
                await local.getByLabel('نشانی محل حادثه').fill('نشانی آزمایشی');
                await local.locator('button[type=submit]').click();
                await page.getByText(/کد پیگیری صادر نشده/).waitFor();
                assert.ok(await page.getByRole('button', { name: /ثبت نهایی/ }).isDisabled());
            } else {
                await page.goto(root + '/');
                const metric = page.locator('.metric[href="reports?view=payments"]');
                await metric.waitFor();
                assert.equal(await page.locator('.metric').count(), 1);
                await capture('dashboard');
                await metric.click();
                await page.locator('#report-state').selectOption('Valid');
                await page.locator('#report-from').fill('۱۴۰۵/۰۱/۰۱');
                await Promise.all([
                    page.waitForResponse(r => r.url().includes('state=Valid')),
                    page.locator('#report-filters button[type=submit]').click(),
                ]);
                await page.locator('[data-record="' + payment + '"]').waitFor();
                assert.ok(filtered);
                assert.equal(await page.locator('[data-report]').count(), 1);
                assert.match(await page.locator('.portal-table').innerText(), /۱۲٬۳۴۵٬۶۷۸٬۹۰۱٬۲۳۴٬۵۶۷/);
                assert.equal(await page.locator('[download]').count(), 0);
                await capture('report');
            }
            assert.deepEqual(errors, []);
            await page.close();
        }
    }
} finally {
    await browser.close();
}
