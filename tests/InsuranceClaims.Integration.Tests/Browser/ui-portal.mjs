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
            const destination = { relationshipId: randomUUID(), proposalVersionId: randomUUID(), brokerageName: 'کارگزاری آزمایشی' };
            const handoff = { intakeId: randomUUID(), state: 'Pending', submittedAt: now, relationshipId: destination.relationshipId,
                registeredCaseId: null, insurerName: 'بیمه‌گر آزمایشی', version: 'v1', accidentKind: 'SingleVehicle', lossKind: 'Financial', accidentOccurredAt: now };
            let sent = false;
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
                    if (path === api + '/personal/representations') {
                        const id = req.headers()['idempotency-key'];
                        assert.match(id, /^[a-f0-9]{32}$/);
                        assert.deepEqual(Object.keys(req.postDataJSON()).sort(), ['evidenceId', 'evidenceVersionId']);
                        return send({requestId: id.replace(/(.{8})(.{4})(.{4})(.{4})(.{12})/, '$1-$2-$3-$4-$5')}, 201);
                    }
                    if (path.startsWith(api + '/personal/representations/'))
                        return send({state:'Pending', status:null, effectiveFrom:null, expiresAt:null});
                    if (path === api + '/personal/registrations/options') return send({"accidentKinds":["TwoVehicle","SingleVehicle","Pedestrian","FixedObject","ThirdPartyProperty"],"lossKinds":["Financial","Bodily","Both"]});
                    if (path === api + '/personal/registrations') {
                        assert.equal(req.method(), 'POST');
                        assert.match(req.headers()['idempotency-key'], /^[a-f0-9]{32}$/);
                        const input = req.postDataJSON();
                        assert.equal(input.side, 'InjuredParty');
                        assert.equal(input.role, 'Driver');
                        assert.equal(input.facts.vehicles.length, 1);
                        assert.ok(!input.tenantId && !input.organizationId && !input.relationshipId && !input.facts.registrantMobile);
                        return route.fulfill({status: 409, contentType: 'application/problem+json',
                            body: JSON.stringify({code: 'registration_evidence_unavailable', status: 409})});
                    }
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
                    if (path === '/api/organization/catalogs/AccidentKind') {
                        const save = req.method() === 'PUT';
                        if (save) {
                            assert.equal(req.headers()['if-match'], '"v1"');
                            assert.equal(req.postDataJSON().publication, 1);
                            assert.deepEqual(req.postDataJSON().codes, ['SingleVehicle']);
                        }
                        const selected = save ? ['SingleVehicle'] : ['SingleVehicle', 'TwoVehicle'];
                        return send({ publication: 1, selected, allowed: ['SingleVehicle', 'TwoVehicle'],
                            history: [{ revision: save ? 2 : 1, publication: 1, effectiveFrom: now, codes: selected }] },
                            200, { etag: save ? '"v2"' : '"v1"' });
                    }
                    if (path === '/api/insurer/intakes/options') {
                        assert.equal(url.searchParams.get('relationshipId'), destination.relationshipId);
                        assert.equal(url.searchParams.get('proposalVersionId'), destination.proposalVersionId);
                        return send({ accidentKinds: ['TwoVehicle','SingleVehicle','Pedestrian','FixedObject','ThirdPartyProperty'],
                            lossKinds: ['Financial','Bodily','Both'] });
                    }
                    if (path === '/api/insurer/intakes/destinations') return send({ items: [destination] });
                    if (path === '/api/insurer/intakes' && req.method() === 'POST') {
                        const input = req.postDataJSON();
                        assert.equal(input.relationshipId, destination.relationshipId);
                        assert.equal(input.proposalVersionId, destination.proposalVersionId);
                        assert.equal(input.facts.vehicles.length, 1);
                        assert.ok(!input.tenantId && !input.side && !input.role);
                        assert.match(req.headers()['idempotency-key'], /^[a-f0-9]{32}$/);
                        sent = true;
                        return send(handoff, 201);
                    }
                    if (path === '/api/intakes/' + handoff.intakeId + '/decision') {
                        assert.equal(req.headers()['if-match'], '"v1"');
                        assert.deepEqual(req.postDataJSON(), { outcome: 'Accepted', reason: 'آزمایشی' });
                        handoff.state = 'Accepted';
                        handoff.registeredCaseId = caseId;
                        handoff.version = 'v2';
                        return send(handoff);
                    }
                    if (path === '/api/intakes' || path === '/api/insurer/intakes')
                        return send({ items: sent && !url.searchParams.has('probe') ? [handoff] : [] });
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
                await page.getByLabel('سمت مستقیم شما در حادثه').selectOption('Driver');
                await page.getByRole('button', { name: 'ثبت نهایی' }).click();
                await page.getByText(/تأیید معتبر هویت و سمت/).waitFor();
                assert.equal(await page.getByText(/شناسهٔ رسید/).count(), 0);
                await capture('registration-gate');
                await page.getByRole('button', {name:'نمایندگی قانونی'}).click();
                await page.getByLabel('شناسهٔ مدرک', {exact:true}).fill(randomUUID());
                await page.getByLabel('شناسهٔ نسخهٔ مدرک').fill(randomUUID());
                await page.getByRole('button', {name:'ثبت درخواست پیگیری'}).click();
                await page.getByText(/رسید درخواست را نگه دارید/).waitFor();
                await page.getByRole('button', {name:'بررسی وضعیت نمایندگی'}).click();
                await page.getByText('در انتظار بررسی', {exact:true}).waitFor();
                assert.equal(await page.getByText(/وضعیت پرونده ·/).count(), 0);
                await capture('representation');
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
                await page.goto(root + '/administration/catalogs');
                await page.locator('fieldset input[type=checkbox]').nth(1).uncheck();
                await page.getByRole('button', { name: 'ثبت انتخاب' }).click();
                await page.getByText('نسخه ثبت شد.').waitFor();
                await capture('catalog');
                await page.goto(root + '/insurer/intakes');
                await page.getByLabel(/کارگزاری دارای رابطه/).selectOption(destination.relationshipId);
                const form = page.locator('.portal-card form');
                await form.getByLabel(/موبایل ثبت/).fill('09000000000');
                await form.getByLabel('نوع خسارت').selectOption('Financial');
                await form.getByLabel('نوع حادثه').selectOption('SingleVehicle');
                await form.getByLabel(/تاریخ و ساعت/).fill('۱۴۰۴/۱۰/۱۱ ۱۰:۰۰');
                await form.getByLabel('مدل خودرو').fill('خودروی آزمایشی');
                await form.getByLabel('نشانی محل حادثه').fill('نشانی آزمایشی');
                await form.locator('button[type=submit]').click();
                await page.getByRole('button', { name: 'ثبت نهایی' }).click();
                await page.locator('article').filter({ hasText: handoff.intakeId }).waitFor();
                await capture('sent');
                await page.goto(root + '/intakes');
                await page.getByRole('button', { name: 'بررسی و تصمیم' }).click();
                await page.locator('article select').selectOption('Accepted');
                await page.getByLabel('دلیل و مرجع بررسی').fill('آزمایشی');
                await capture('decision');
                await page.getByRole('button', { name: 'ثبت تصمیم' }).click();
                await page.getByText(/رسید پذیرش/).waitFor();
                assert.equal(handoff.state, 'Accepted');
                handoff.decisions = [{ outcome: 'DestinationReview', recordedAt: now }, { outcome: 'Accepted', recordedAt: now }];
                await page.goto(root + '/insurer/intakes');
                const receipt = page.locator('article').filter({ hasText: handoff.intakeId });
                await receipt.getByText(/رسید پذیرش/).waitFor();
                await receipt.getByText(/بررسی مقصد/).waitFor();
                await capture('receipt');
            }
            assert.deepEqual(errors, []);
            await page.close();
        }
    }
} finally {
    await browser.close();
}
