import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { join } from 'node:path';
import { randomUUID } from 'node:crypto';
import { chromium } from 'playwright';
import { expectResponse, verifyBrowserSession } from './assessment-navigation.mjs';

const [origin, pin, , mount, output] = process.argv.slice(2);
const root = origin + mount;
const browser = await chromium.launch({
    executablePath: process.env.IC_TEST_CHROME || undefined,
    args: ['--no-proxy-server', `--ignore-certificate-errors-spki-list=${pin}`],
});
const now = '2026-12-19T10:00:00Z';

try {
    await mkdir(output, { recursive: true });
    for (const [width, height] of [[360, 800], [390, 844], [768, 1024], [1440, 1024]]) {
        const fixture = makeFixture();
        const errors = [];
        const viewport = { width, height };
        const variant = mount ? 'mounted' : 'root';
        const office = await actor(fixture, 'broker', viewport, errors);
        const carrier = await actor(fixture, 'insurer', viewport, errors);
        const foreign = await actor(fixture, 'otherInsurer', viewport, errors);

        const casePath = '/cases/' + fixture.caseId;
        await Promise.all([
            expectResponse(office, root, '/api' + casePath, 'GET', 200),
            office.goto(root + casePath),
        ]);
        await office.locator('#case-tab-claims').click();
        const collection = '/api' + casePath + '/claims';
        const created = await clickFor(office, collection, 'POST', 201, '#create-claim');
        const { requestId } = await created.json();
        const claimPath = collection + '/' + requestId;
        const workspace = office.locator('.claim-workspace');
        await workspace.locator('#claim-edit-details').click();
        await office.locator('#claim-kind').selectOption('Financial');
        await office.locator('#claim-approved-report').selectOption(fixture.assignmentId + ':2');
        assert.equal(await office.locator('#claim-approved-report option').count(), 2);
        await office.locator('#claim-recipient').selectOption(fixture.partyId);
        await clickFor(office, claimPath, 'PUT', 200, '#save-claim');

        await workspace.locator('#claim-edit-slot').click();
        await office.locator('#claim-policy-slot').selectOption('InjuredParty:ThirdParty');
        fixture.stale = true;
        await clickFor(office, claimPath + '/policy-slot', 'PUT', 412, '#save-claim');
        await workspace.getByRole('alert').getByText(/نسخه تغییر کرده است/).waitFor();
        assert.equal(await workspace.locator('#claim-edit-slot').count(), 0);
        await workspace.getByRole('button', { name: 'بازخوانی درخواست', exact: true }).click();
        await workspace.locator('#claim-edit-slot').click();
        await office.locator('#claim-policy-slot').selectOption('InjuredParty:ThirdParty');
        await clickFor(office, claimPath + '/policy-slot', 'PUT', 200, '#save-claim');

        await workspace.locator('#claim-edit-destination').click();
        await office.locator('#claim-insurer').selectOption(fixture.insurerId);
        assert.equal(await office.locator('#claim-insurer option').count(), 2);
        await clickFor(office, claimPath + '/referral-destination', 'PUT', 200, '#save-claim');
        await workspace.locator('#claim-edit-items').click();
        await workspace.getByRole('button', { name: 'افزودن قلم', exact: true }).click();
        await workspace.getByLabel('شرح قلم').fill('تعمیر قطعه در پروندهٔ ساختگی');
        await workspace.getByLabel('طرف مرتبط').selectOption(fixture.partyId);
        await clickFor(office, claimPath + '/items', 'PUT', 200, '#save-claim');
        await office.locator('#claim-blockers').getByText(/شاهد مصوب پوشش/).waitFor();
        assert.equal(await office.locator('[data-open-dialog="send-claim"]').count(), 0);
        await capture(office, `broker-${variant}-${width}x${height}`);

        const second = await clickFor(office, collection, 'POST', 201, '#create-claim');
        const secondId = (await second.json()).requestId;
        assert.notEqual(secondId, requestId);
        await office.locator(`[data-claim="${secondId}"][aria-pressed="true"]`).waitFor();
        await office.locator(`[data-claim="${requestId}"]`).click();

        // The controlled API advertises readiness independently of selecting a slot or insurer.
        // Production still requires the approved evidence providers.
        fixture.ready = true;
        await workspace.getByRole('button', { name: 'بازخوانی درخواست', exact: true }).click();
        await submit(office, claimPath);

        await carrier.goto(root + '/insurer/claim-referrals');
        await carrier.locator(`tr[data-referral="${fixture.referralIds[0]}"] a`).waitFor();
        if (width === 1440) await capture(carrier, `queue-${variant}-${width}x${height}`);
        await carrier.locator('#referral-search').fill(fixture.referralIds[0]);
        await carrier.locator('#referral-state').selectOption('Submitted');
        await carrier.locator(`tr[data-referral="${fixture.referralIds[0]}"] a`).click();
        const referralPath = '/api/insurer/claim-referrals/' + fixture.referralIds[0];
        await clickFor(carrier, referralPath + '/review', 'POST', 200, '#start-referral-review');
        await carrier.locator('#referral-outcome').selectOption('RequiresCorrection');
        await carrier.locator('#referral-reason').fill('شرح قلم تکمیل شود.');
        await clickFor(carrier, referralPath + '/response', 'POST', 200, '#referral-response button[type="submit"]');
        await carrier.getByText('شرح قلم تکمیل شود.', { exact: true }).waitFor();
        await capture(carrier, `insurer-${variant}-${width}x${height}`);

        await Promise.all([
            expectResponse(foreign, root, referralPath, 'GET', 404),
            foreign.goto(root + referralPath.slice(4)),
        ]);
        await foreign.getByRole('alert').waitFor();
        assert.equal(await foreign.locator('#insurer-referral-heading').count(), 0);
        const deniedDocument = await foreign.evaluate(
            async path => (await fetch(path)).status,
            root + '/api' + casePath + '/attachments/' + fixture.fileId + '/content');
        assert.equal(deniedDocument, 404);

        await workspace.getByRole('button', { name: 'بازخوانی درخواست', exact: true }).click();
        await workspace.getByRole('button', { name: 'ایجاد نسخهٔ اصلاحی', exact: true }).click();
        await workspace.locator('#claim-change-reason').fill('اصلاح شرح');
        await clickFor(office, claimPath + '/revise', 'POST', 200, '#save-claim');
        assert.equal(await workspace.locator('#claim-edit-destination').count(), 0);
        await submit(office, claimPath);
        const revised = '/api/insurer/claim-referrals/' + fixture.referralIds[1];
        await Promise.all([expectResponse(carrier, root, revised, 'GET', 200), carrier.goto(root + revised.slice(4))]);
        await clickFor(carrier, revised + '/review', 'POST', 200, '#start-referral-review');
        await carrier.locator('#referral-outcome').selectOption('Accepted');
        await clickFor(carrier, revised + '/response', 'POST', 200, '#referral-response button[type="submit"]');
        await carrier.getByText('پذیرفته‌شده', { exact: true }).first().waitFor();
        await carrier.locator('#referral-amount').fill('۹۰۰۷۱۹۹۲۵۴۷۴۰۹۹۳');
        await carrier.locator('#referral-evidence').fill(fixture.fileId);
        await carrier.locator('#referral-evidence-version').fill(fixture.fileVersion);
        await carrier.getByRole('button', { name: 'آماده‌سازی احراز دوباره' }).click();
        await carrier.getByLabel('پاسخ بررسی امنیتی برای احراز دوباره').fill('fe05-captcha');
        await Promise.all([
            expectResponse(carrier, root, '/api/auth/fresh-action', 'POST', 202),
            carrier.getByRole('button', { name: 'دریافت کد اقدام' }).click(),
        ]);
        await carrier.getByLabel('کد شش‌رقمی این اقدام').fill('۱۲۳۴۵۶');
        await Promise.all([
            expectResponse(carrier, root, revised + '/approved-amount', 'POST', 200),
            carrier.getByRole('button', { name: 'تأیید مبلغ مصوب' }).click(),
        ]);
        await carrier.getByText('۹۰۰٬۷۱۹٬۹۲۵٬۴۷۴٬۰۹۹٫۳ تومان', { exact: true }).waitFor();
        assert.ok(fixture.claims.has(secondId));
        assert.deepEqual(errors, [], `Viewport ${width}×${height}`);

        await Promise.all([office.context().close(), carrier.context().close(), foreign.context().close()]);

        async function capture(page, name) {
            assert.ok(await page.evaluate(async () => {
                await document.fonts.ready;
                return document.documentElement.dir === 'rtl'
                    && document.documentElement.scrollWidth <= document.documentElement.clientWidth;
            }), name);
            await page.evaluate(() => window.scrollTo({top: 0, behavior: 'instant'}));
            await page.screenshot({path: join(output, name + '.png'), animations: 'disabled', fullPage: true});
        }
    }
} finally {
    await browser.close();
}

async function submit(page, claimPath) {
    await page.locator('[data-open-dialog="send-claim"]').click();
    await clickFor(page, claimPath + '/submit', 'POST', 200, '#send-claim[open] button.button:not(.icon-button)');
    await page.locator('.claim-workspace').getByText('ارجاع‌شده', { exact: true }).waitFor();
}

async function clickFor(page, path, method, status, selector) {
    const [answer] = await Promise.all([
        expectResponse(page, root, path, method, status, null, method + ' ' + path.replace(/[0-9a-f-]{36}/g, ':id')),
        page.locator(selector).click(),
    ]);
    return answer;
}

function makeFixture() {
    return {
        caseId: randomUUID(), insurerId: randomUUID(), assignmentId: randomUUID(), partyId: randomUUID(),
        fileId: randomUUID(), fileVersion: randomUUID(),
        referralIds: [randomUUID(), randomUUID()], claims: new Map(), referrals: new Map(), ready: false, stale: false,
    };
}

async function actor(fixture, role, viewport, errors) {
    const context = await browser.newContext({ viewport });
    const page = await context.newPage();
    page.on('pageerror', () => errors.push(role));
    const casePath = '/api/cases/' + fixture.caseId;
    const queuePath = '/api/insurer/claim-referrals';
    const collection = casePath + '/claims';
    const auth = { authLevel: 'Mfa', organizationName: role === 'broker' ? 'کارگزاری ساختگی' : 'بیمه‌گر ساختگی' };
    const grant = { manage: true, submit: true, revise: true, replace: true, readFinance: true };
    const unavailable = { code: 'resource_unavailable' };
    const approvedReport = { versionNumber: 2, state: 'Approved', estimatedFinancialAmountRials: 120001,
        attachmentIds: [], attachmentVersions: [], createdAt: now, notes: 'برآورد ساختگی تأییدشده' };
    const insurer = { organizationId: fixture.insurerId, displayName: 'بیمه‌گر دارای رابطهٔ فعال' };

    await page.route(url => url.origin === origin && url.pathname.startsWith(mount + '/api/'), async route => {
        const request = route.request();
        const url = new URL(request.url());
        const path = url.pathname.slice(mount.length);
        const method = request.method();
        const ok = (json, tag, status = 200) =>
            route.fulfill({ json, status, headers: tag ? { etag: '"' + tag + '"' } : {} });
        const deny = () => ok({ code: 'permission_denied' }, null, 403);
        const missing = () => ok(unavailable, null, 404);
        if (path === '/api/auth/session') return ok(auth);
        if (path === '/api/auth/antiforgery') return ok({ headerName: 'X-CSRF-TOKEN', token: 'fe05-fixture' });
        if (path === '/api/auth/fresh-action') {
            assert.equal(role, 'insurer');
            assert.equal(request.headers()['x-csrf-token'], 'fe05-fixture');
            const action = request.postDataJSON();
            const referral = fixture.referrals.get(fixture.referralIds[1]);
            assert.equal(action.operation, 'ClaimFinance.ApproveInitialAmount');
            assert.equal(action.referralId, referral.id);
            assert.equal(action.version, '"referral-' + referral.counter + '"');
            referral.fresh = true;
            return ok({ expiresAt: new Date(Date.now() + 60_000).toISOString() }, null, 202);
        }
        if (path === '/api/cases') return role === 'broker' ? ok({ items: [] }) : deny();
        if (path === '/api/members' || path === '/api/assignments/mine') return deny();
        if (path === queuePath) {
            if (role !== 'insurer') return deny();
            const all = [...fixture.referrals.values()].reverse();
            const limit = Number(url.searchParams.get('limit') ?? 12);
            const offset = Number(url.searchParams.get('offset') ?? 0);
            return ok({ items: all.slice(offset, offset + limit).map(row), nextOffset: null });
        }
        if (path.startsWith(queuePath + '/')) {
            if (role !== 'insurer') return missing();
            const [id, action] = path.slice(queuePath.length + 1).split('/');
            const referral = fixture.referrals.get(id);
            if (!referral) return missing();
            const tag = 'referral-' + referral.counter;
            const permissions = { startReview: referral.state === 'Submitted', respond: referral.state === 'UnderReview',
                approveInitialAmount: referral.state === 'Accepted' && !referral.approved, amountEvidenceConfigured: true };
            const basis = { claimKind: 'Financial', policySlot: { side: 'InjuredParty', coverage: 'ThirdParty' },
                assessmentAssignmentId: fixture.assignmentId, assessmentReportVersion: 2 };
            if (method === 'GET') return ok({ ...row(referral), permissions, history: referral.history,
                approvedAmountRials: referral.approved, basis }, tag);
            assert.equal(request.headers()['x-csrf-token'], 'fe05-fixture');
            assert.equal(request.headers()['if-match'], '"' + tag + '"');
            assert.equal(request.postDataJSON().claimVersionNumber, referral.version);
            const claim = fixture.claims.get(referral.requestId);
            if (action === 'approved-amount') {
                assert.equal(referral.state, 'Accepted');
                assert.ok(referral.fresh);
                assert.equal(request.headers()['x-fresh-mfa-code'], '123456');
                const approval = request.postDataJSON();
                assert.equal(approval.amountRials, '9007199254740993');
                assert.equal(approval.evidenceDocumentId, fixture.fileId);
                assert.equal(approval.evidenceVersionId, fixture.fileVersion);
                referral.approved = approval.amountRials;
                referral.counter++;
                return ok({ amountRials: approval.amountRials }, 'referral-' + referral.counter);
            }
            if (action === 'review') {
                assert.equal(referral.state, 'Submitted');
                referral.state = 'UnderReview';
                referral.history.push({ outcome: 'UnderReview', occurredAt: now });
            } else {
                assert.equal(action, 'response');
                assert.equal(referral.state, 'UnderReview');
                const { outcome, reason } = request.postDataJSON();
                assert.ok(outcome === 'Accepted' || reason === 'شرح قلم تکمیل شود.');
                referral.state = outcome;
                referral.history.push({ outcome, reason, occurredAt: now });
                claim.responses.set(referral.version, { claimVersionNumber: referral.version, outcome, reason, occurredAt: now });
            }
            claim.state = referral.state;
            claim.counter++;
            referral.counter++;
            return ok(row(referral), 'referral-' + referral.counter);
        }
        if (role !== 'broker' || !path.startsWith(casePath)) return missing();
        if (path === casePath) return ok({ caseId: fixture.caseId, state: 'Open', reviewReadiness: 'Ready',
            createdAt: now, accidentKind: 'SingleVehicle', lossKind: 'Financial', vehicles: [] }, 'case');
        if (path === casePath + '/assessment') return ok({ offers: [], assignments: [{
            assignment: { assignmentId: fixture.assignmentId }, versions: [{ ...approvedReport, versionNumber: 1, state: 'CorrectionRequested' }, approvedReport],
        }] });
        if (path === casePath + '/parties') return ok({ parties: [{ partyId: fixture.partyId, fullName: 'گیرنده ساختگی', roles: [] }] }, 'parties');
        if (path === casePath + '/insurance-policies') return ok({ policies: [{ side: 'InjuredParty', coverage: 'ThirdParty', insurerName: 'بیمه‌گر نمونه' }] }, 'policies');
        if (method !== 'GET') assert.equal(request.headers()['x-csrf-token'], 'fe05-fixture');
        if (path === collection) {
            if (method === 'GET') return ok({ items: [...fixture.claims.values()].map(view), permissions: grant });
            assert.match(request.headers()['idempotency-key'], /^[a-f0-9]{32}$/);
            const claim = { caseId: fixture.caseId, requestId: randomUUID(), state: 'Draft', versionNumber: 1,
                createdAt: now, updatedAt: now, counter: 1, items: [], responses: new Map() };
            fixture.claims.set(claim.requestId, claim);
            return ok(view(claim), 'claim-1', 201);
        }
        const [requestId, action, version] = path.slice(collection.length + 1).split('/');
        const claim = fixture.claims.get(requestId);
        if (!claim) return missing();
        const tag = 'claim-' + claim.counter;
        if (method === 'GET') {
            if (!action) return ok(view(claim), tag);
            if (action === 'items') return ok({ items: claim.items }, tag);
            if (action === 'referral-destination') return ok({ insurerOrganizationId: claim.insurerOrganizationId, availableInsurers: [insurer] }, tag);
            if (action === 'submission-readiness') return ok({ blockers: fixture.ready && claim.items.length && claim.policySlot
                ? [] : ['coverage_evidence_unavailable', 'eligible_claim_items_unavailable'] }, tag);
            if (action === 'financial-summary') return ok({ approvedAmountRials: null, paidAmountRials: '0' });
            if (action === 'responses') return claim.responses.has(Number(version)) ? ok(claim.responses.get(Number(version))) : missing();
            if (action === 'history') return ok({ items: [], nextOffset: null });
            return missing();
        }

        assert.equal(request.headers()['if-match'], '"' + tag + '"');
        if (fixture.stale) {
            fixture.stale = false;
            claim.counter++;
            return ok({ code: 'stale_version' }, null, 412);
        }
        const body = request.postDataJSON();
        switch (action) {
            case undefined:
                assert.equal(body.assessmentAssignmentId, fixture.assignmentId);
                assert.equal(body.assessmentReportVersion, 2);
                Object.assign(claim, body);
                break;
            case 'policy-slot':
                assert.deepEqual(body.policySlot, { side: 'InjuredParty', coverage: 'ThirdParty' });
                Object.assign(claim, body);
                break;
            case 'referral-destination':
                assert.equal(body.insurerOrganizationId, fixture.insurerId);
                Object.assign(claim, body);
                break;
            case 'items':
                claim.items = body.items.map(item => ({ ...item, itemId: item.itemId ?? randomUUID() }));
                break;
            case 'submit':
                assert.ok(fixture.ready && claim.policySlot && claim.items.length);
                assert.equal(claim.insurerOrganizationId, fixture.insurerId);
                assert.equal(claim.assessmentReportVersion, 2);
                claim.state = 'Submitted';
                fixture.referrals.set(fixture.referralIds[claim.versionNumber - 1], {
                    id: fixture.referralIds[claim.versionNumber - 1], requestId, version: claim.versionNumber,
                    state: 'Submitted', history: [], counter: 1,
                });
                break;
            case 'revise':
                assert.equal(claim.state, 'RequiresCorrection');
                assert.ok(body.reason);
                claim.state = 'Revising';
                claim.versionNumber++;
                claim.revisionReason = body.reason;
                break;
            default:
                return missing();
        }
        claim.counter++;
        return ok(action === 'items' ? { items: claim.items } : view(claim), 'claim-' + claim.counter);
    });

    await verifyBrowserSession(page, root);
    return page;
}

function row(referral) {
    return { referralId: referral.id, claimVersionNumber: referral.version, state: referral.state, submittedAt: now };
}

function view({ counter, items, responses, ...claim }) {
    return claim;
}
