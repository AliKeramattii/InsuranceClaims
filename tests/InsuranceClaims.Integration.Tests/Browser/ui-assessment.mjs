import { launchFixture } from './browser-tls.mjs';
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { join } from 'node:path';
import { chromium } from 'playwright';
import { openBrokerAssessment, verifyBrowserSession } from './assessment-navigation.mjs';

const [origin, pin, , mount, output] = process.argv.slice(2);
const root = origin + mount;
const assignmentId = 'c0a80000-0000-4000-8000-000000000001';
const caseId = 'c0a80000-0000-4000-8000-000000000002';
const offerId = 'c0a80000-0000-4000-8000-000000000003';
const evidenceId = 'c0a80000-0000-4000-8000-000000000004';
const evidenceVersionId = 'c0a80000-0000-4000-8000-000000000005';
const outsiderId = 'c0a80000-0000-4000-8000-000000000006';
const assessorAccountId = 'c0a80000-0000-4000-8000-000000000007';
const acceptedAt = '2026-12-18T10:00:00Z';
const expiresAt = '2026-12-19T10:00:00Z';
const facts = {
    accidentKind: 'TwoVehicle', lossKind: 'Both', vehicleModels: ['خودروی نمونه الف', 'خودروی نمونه ب'],
    address: 'نشانی ساختگی پرونده آزمون', accidentOccurredAt: acceptedAt,
};
const evidence = {
    attachmentId: evidenceId, fileName: 'تصویر-آزمایشی.png', mediaType: 'image/png',
    sizeBytes: 120, state: 'Available', createdAt: acceptedAt,
};
const baseOffer = { offerId, caseId, createdAt: acceptedAt, expiresAt, version: 'offer-0' };
const browser = await launchFixture(chromium, origin, pin);

try {
    await mkdir(output, { recursive: true });
    for (const [width, height] of [[360, 800], [390, 844], [768, 1024], [1440, 1024]]) {
        const page = await browser.newPage({ viewport: { width, height }, hasTouch: width < 800 });
        const errors = [];
        page.on('pageerror', error => errors.push(error.message));
        const fixture = await installFixture(page);
        const variant = mount ? 'mounted' : 'root';
        await page.goto(root + '/assessments');
        const offer = page.locator(`[data-offer="${offerId}"]`);
        await offer.waitFor();
        await page.getByText('ارزیابی جانی', {exact:true}).click();
        await page.getByLabel('شناسهٔ پروندهٔ فرستاده‌شده برای شما').fill(caseId);
        await page.getByRole('button', {name:'بررسی وضعیت جانی'}).click();
        await page.getByText(/تا تأیید صلاحیت تخصصی/).waitFor();
        assert.equal(await page.getByRole('button', {name:'ثبت اقدام جانی'}).count(), 0);
        await withinViewport(page);
        await page.screenshot({path:join(output, `bodily-gate-${variant}-${width}x${height}.png`), animations:'disabled'});
        await page.getByText('ارزیابی جانی', {exact:true}).click();
        assert.equal(await offer.getByText(facts.address, { exact: true }).count(), 0);
        await withinViewport(page);
        if (width === 1440)
            await page.screenshot({path: join(output, `dashboard-${variant}-${width}x${height}.png`), animations: 'disabled'});

        const declined = page.locator(`[data-offer="${outsiderId}"]`);
        await declined.getByRole('button', { name: 'رد دعوت', exact: true }).click();
        await declined.getByRole('button', { name: 'تأیید رد دعوت' }).click();
        await declined.waitFor({ state: 'detached' });
        await offer.getByRole('button', { name: 'پذیرش دعوت', exact: true }).click();
        await page.waitForURL(root + '/assessments/' + assignmentId);
        await page.locator('#report-notes').waitFor();
        const panel = page.locator('section[aria-labelledby="assignment-requests"]');
        await panel.getByText('مشاهده و درخواست مدرک').click();
        await panel.locator('select').selectOption(outsiderId);
        await panel.locator('textarea').fill('تصویر آزمایشی خودرو');
        await panel.getByRole('button', {name:'ثبت درخواست مدرک'}).click();
        await panel.getByText('درخواست مدرک ثبت شد.').waitFor();
        await panel.getByText(/بدون پاسخ/).waitFor();
        await withinViewport(page);
        await panel.screenshot({ path: join(output, `request-${variant}-${width}x${height}.png`), animations:'disabled' });
        const diagram = page.locator('[data-zone="front"]');
        const checkbox = page.locator('[data-check-zone="front"]');
        await diagram.focus();
        await page.keyboard.press('Space');
        await page.waitForFunction(() => document.querySelector('[data-check-zone="front"]').checked);
        assert.equal(await diagram.getAttribute('aria-pressed'), 'true');
        await checkbox.uncheck();
        await page.waitForSelector('[data-zone="front"][aria-pressed="false"]');
        const rear = page.locator('[data-zone="rear"]');
        if (width < 800) await rear.tap();
        else await rear.click();
        await page.locator('[data-check-zone="rear"]:checked').waitFor();
        await page.locator('#damage-view').selectOption('rear');
        await page.locator('.damage-detail-view [data-zone="rear"][aria-pressed="true"]').waitFor();
        assert.equal(await page.locator('.damage-detail-view [data-zone="front"]').count(), 0);
        await page.locator('#damage-view').selectOption('top');
        await page.locator('[data-zone="front"]').waitFor();
        await page.getByRole('button', { name: 'افزودن ناحیه‌ها به شرح', exact: true }).click();
        await page.waitForFunction(() => document.querySelector('#report-notes').value.includes('عقب'));

        await page.locator('#report-amount').fill('۱۰۰۰۰۰۰۰۰۰۰۰۰۰۰۱');
        await page.locator('#save-assessment').click();
        await page.getByRole('alert').getByText(/برآورد باید عدد صحیح ریالی/).waitFor();
        await page.locator('#report-amount').fill('۱۲۳۴۵۶۷۸۹۰۱۲۳۴۵');
        await page.getByText('۱۲٬۳۴۵٬۶۷۸٬۹۰۱٬۲۳۴٫۵ تومان', { exact: true }).waitFor();
        await page.getByLabel(evidence.fileName, { exact: true }).check();
        await page.locator('#damage-from-zones').click();
        await page.waitForFunction(() => document.querySelector('.damage-description')?.value.includes('عقب'));
        await page.locator('[data-check-zone="rear"]').uncheck();
        assert.match(await page.locator('.damage-description').inputValue(), /عقب/);
        await page.locator('.damage-description').fill('آسیب سپر عقب');
        await page.locator('.damage-photo').check();
        await page.locator('#save-assessment').click();
        await page.getByText('پیش‌نویس ذخیره شد.', { exact: true }).waitFor();
        await withinViewport(page);
        assert.equal(await rear.evaluate(button => getComputedStyle(button).position), 'absolute');
        await scrollToTop(page);
        await page.screenshot({
            path: join(output, `assessment-${variant}-${width}x${height}.png`),
            animations: 'disabled', fullPage: true,
        });

        await page.getByRole('button', { name: 'ارسال گزارش برای بررسی', exact: true }).click();
        await page.locator('#submit-assessment[open]').getByRole('button', { name: 'تأیید ارسال', exact: true }).click();
        await page.getByText('گزارش برای بررسی کارگزاری ارسال شد.', { exact: true }).waitFor();
        assert.equal(await page.locator('#report-notes').count(), 0);
        assert.equal(await page.getByText(facts.address, { exact: true }).count(), 0);

        await page.goto(root + '/assessments/' + outsiderId);
        await page.getByRole('alert').waitFor();
        assert.equal(await page.locator('#report-notes').count(), 0);
        assert.equal(await page.getByText(facts.address, { exact: true }).count(), 0);

        fixture.role = 'broker';
        await verifyBrowserSession(page, root);
        if (width === 768) {
            fixture.caseBlocked = true;
            await assert.rejects(openBrokerAssessment(page, root, '/cases/' + caseId),
                { code: 'ERR_ASSERTION', actual: 403, expected: 200, message: /^read broker case/ });
            await page.getByRole('alert').waitFor();
            assert.equal(await page.locator('#case-group-review').count(), 0);
            fixture.caseBlocked = false;

            const readStarted = Promise.withResolvers();
            const allowRead = Promise.withResolvers();
            fixture.beforeCase = async () => {
                fixture.beforeCase = null;
                readStarted.resolve();
                await allowRead.promise;
            };
            await Promise.all([
                openBrokerAssessment(page, root, '/cases/' + caseId),
                (async () => {
                    await readStarted.promise;
                    try {
                        assert.equal(await page.locator('#case-group-review').count(), 0);
                    } finally {
                        allowRead.resolve();
                    }
                })(),
            ]);
        } else {
            await openBrokerAssessment(page, root, '/cases/' + caseId);
        }
        await page.getByRole('button', { name: 'درخواست اصلاح', exact: true }).waitFor();
        assert.ok(await page.locator('.record-main .reference').getByText(evidenceVersionId, { exact: true }).isVisible());
        assert.ok(await page.locator('.references').getByText(evidenceVersionId, { exact: true }).isVisible());

        fixture.review = false;
        await page.getByRole('button', { name: 'به‌روزرسانی وضعیت', exact: true }).click();
        await page.waitForFunction(() => !document.querySelector('[aria-labelledby="case-assessment-title"]').matches('[aria-busy="true"]'));
        assert.equal(await page.getByRole('button', { name: 'درخواست اصلاح', exact: true }).count(), 0);
        fixture.review = true;
        await page.getByRole('button', { name: 'به‌روزرسانی وضعیت', exact: true }).click();
        await page.getByRole('button', { name: 'درخواست اصلاح', exact: true }).click();
        await page.locator('#assessment-command-reason').fill('شرح مالی را تکمیل کنید.');
        await page.locator('#assessment-command').getByRole('button', { name: 'ثبت اقدام' }).click();
        await page.getByText('اقدام ارزیابی ثبت شد.', { exact: true }).waitFor();

        fixture.role = 'assessor';
        await page.goto(root + '/assessments/' + assignmentId);
        await page.getByText('دلیل درخواست اصلاح: شرح مالی را تکمیل کنید.', { exact: true }).waitFor();
        // The list of files arrives after the draft: the row of the stored file stays a choice that works.
        const stored = page.locator('#assessment-form').getByLabel(evidence.fileName, { exact: true });
        assert.equal(await stored.locator('xpath=ancestor::label').getAttribute('class'), 'check');
        await stored.uncheck();
        await page.getByText('برای ارسال، ابتدا پیش‌نویس را ذخیره کنید.', { exact: true }).waitFor();
        await stored.check();
        await page.locator('#report-notes').fill('شرح تکمیل شده');
        // Another tab saved first: the text stays, the saved version stands beside it, and nothing is lost without a yes.
        fixture.savedElsewhere = 'شرح ذخیره شده در زبانه دیگر';
        await page.locator('#save-assessment').click();
        const conflict = page.locator('#draft-conflict');
        await conflict.getByText('شرح ذخیره شده در زبانه دیگر').waitFor();
        await page.waitForFunction(() => document.activeElement?.id === 'draft-conflict');
        assert.equal(await page.locator('#report-notes').inputValue(), 'شرح تکمیل شده');
        assert.ok(await page.locator('#save-assessment').isDisabled());
        await withinViewport(page);
        await conflict.screenshot({ path: join(output, `conflict-${variant}-${width}x${height}.png`), animations: 'disabled' });
        const asked = [];
        const answer = accept => page.once('dialog', dialog => {
            asked.push(dialog.type());
            return accept ? dialog.accept() : dialog.dismiss();
        });
        answer(false);
        await conflict.locator('#use-latest').click();
        assert.equal(await page.locator('#report-notes').inputValue(), 'شرح تکمیل شده');
        answer(false);
        await page.getByRole('link', { name: 'داشبورد ارزیاب' }).first().click();
        assert.equal(page.url(), root + '/assessments/' + assignmentId);
        await conflict.locator('#keep-draft').click();
        await conflict.waitFor({ state: 'detached' });
        assert.equal(await page.locator('#report-notes').inputValue(), 'شرح تکمیل شده');
        // Asking for the saved version again, and a yes, is the only way the text goes.
        await page.locator('#reload-assessment').click();
        answer(true);
        await conflict.locator('#use-latest').click();
        await page.waitForFunction(() => document.querySelector('#report-notes').value === 'شرح ذخیره شده در زبانه دیگر');
        assert.deepEqual(asked, ['confirm', 'confirm', 'confirm']);
        await page.locator('#report-notes').fill('شرح تکمیل شده');
        await page.locator('#save-assessment').click();
        await page.getByText('پیش‌نویس ذخیره شد.', { exact: true }).waitFor();
        await page.getByRole('button', { name: 'ارسال گزارش برای بررسی', exact: true }).click();
        await page.locator('#submit-assessment[open]').getByRole('button', { name: 'تأیید ارسال', exact: true }).click();
        await page.getByText('گزارش برای بررسی کارگزاری ارسال شد.', { exact: true }).waitFor();

        fixture.role = 'broker';
        await openBrokerAssessment(page, root, '/cases/' + caseId);
        await page.getByRole('button', { name: 'تأیید نسخه ۲', exact: true }).click();
        await page.locator('#assessment-command').getByRole('button', { name: 'ثبت اقدام' }).click();
        await page.getByRole('button', { name: 'دعوت به ارزیابی مجدد', exact: true }).waitFor();
        await withinViewport(page);
        if (width === 1440) {
            await scrollToTop(page);
            await page.screenshot({path: join(output, `broker-${variant}-${width}x${height}.png`), animations: 'disabled', fullPage: true});
        }
        assert.deepEqual(fixture.commands, ['accept', 'save', 'submit', 'correct', 'save', 'submit', 'approve']);
        assert.deepEqual(errors, [], `Viewport ${width}×${height}`);
        await page.close();
    }
} finally {
    await browser.close();
}

async function scrollToTop(page) {
    await page.evaluate(() => window.scrollTo({ top: 0, behavior: 'instant' }));
    await page.waitForFunction(() => window.scrollY === 0);
}

async function withinViewport(page) {
    await page.evaluate(async () => {
        await document.fonts.ready;
        assertLayout();
        function assertLayout() {
            if (document.documentElement.dir !== 'rtl') throw Error('Expected RTL');
            if (document.documentElement.scrollWidth > document.documentElement.clientWidth)
                throw Error('Assessment content overflows viewport');
        }
    });
}

async function installFixture(page) {
    const fixture = { role: 'assessor', review: true, commands: [] };
    const assignmentPath = '/api/assignments/' + assignmentId;
    let state = null;
    let version = 0;
    const versions = [];
    let lastSaved;
    function assignment(authorizedFacts = true) {
        return {
            assignmentId, caseId, offerId, acceptedAt, acceptedByAccountId: assessorAccountId,
            state, progressState: version === 0 ? 'Assigned' : 'InProgress',
            version: 'assignment-' + version,
            case: authorizedFacts && state === 'Active' ? facts : null,
        };
    }
    function report(authorizedFacts = true) {
        return { assignment: assignment(authorizedFacts), versions };
    }
    await page.route(url => url.origin === origin && url.pathname.startsWith(mount + '/api/'), async route => {
        const request = route.request();
        const target = new URL(request.url());
        const path = target.pathname.slice(mount.length);
        const method = request.method();
        const forbid = () => route.fulfill({ status: 403, json: { code: 'permission_denied' } });
        const missing = () => route.fulfill({ status: 404, json: { code: 'resource_unavailable' } });
        const ok = (json, tag, status = 200) =>
            route.fulfill({ status, json, headers: tag ? { etag: '"' + tag + '"' } : {} });

        if (path === '/api/auth/session') return ok({ authLevel: 'Mfa', organizationName: 'کارگزاری آزمایشی' });
        if (path === '/api/auth/antiforgery') return ok({ headerName: 'X-CSRF-TOKEN', token: 'fixture-csrf' });
        if (path === '/api/cases/' + caseId + '/bodily-assessment/Offer')
            return route.fulfill({status:409,contentType:'application/problem+json',body:JSON.stringify({code:'bodily_assessment_unavailable'})});
        if (path === '/api/cases/registration-options') return ok({"accidentKinds":["TwoVehicle","SingleVehicle","Pedestrian","FixedObject","ThirdPartyProperty"],"lossKinds":["Financial","Bodily","Both"]});
        if (path === '/api/cases' && method === 'GET') return fixture.role === 'broker' ? ok({ items: [] }) : forbid();
        if (path === '/api/members') return forbid();
        if (path === '/api/notifications/unread-count') return ok({ unreadCount: 0 });
        if (path === '/api/insurer/claim-referrals') return forbid();
        if (path === '/api/assessment-offers/mine') {
            const minimal = { accidentKind: facts.accidentKind, lossKind: facts.lossKind, vehicleModels: facts.vehicleModels };
            const open = { ...baseOffer, state: 'Open', case: minimal };
            return ok({ items: state ? [] : fixture.declined ? [open] : [open, { ...open, offerId: outsiderId }] });
        }
        if (path === '/api/assignments/mine') {
            return fixture.role === 'assessor' ? ok({ items: state ? [assignment()] : [] }) : forbid();
        }
        if (path === pathForCase()) {
            if (fixture.caseBlocked) return forbid();
            await fixture.beforeCase?.();
            return fixture.role === 'broker' ? ok({
                caseId, state: 'Open', createdAt: acceptedAt, ...facts, reviewReadiness: 'Ready',
                manualAddress: facts.address, vehicles: facts.vehicleModels.map(vehicleModel => ({ vehicleModel })),
            }, 'case-0') : missing();
        }
        if (path === pathForCase() + '/review') return ok({ caseId, reviewReadiness: 'Ready', permissions: {} }, 'case-0');
        if (path === pathForCase() + '/assessment/status') return fixture.role === 'broker' ? ok({
            Active: { status: 'InProgress', turn: 'Assessor' }, Completed: { status: 'ReportApproved', turn: 'None' },
            Submitted: { status: 'ReportSubmitted', turn: fixture.review ? 'You' : 'Broker' },
        }[state] ?? { status: 'Offered', turn: 'Assessor' }) : missing();
        if (path === pathForCase() + '/claims') return ok({ items: [], permissions: {} });
        if (path === pathForCase() + '/assessment') {
            return fixture.role === 'broker' ? ok({
                offers: [{ ...baseOffer, state: 'Accepted' }], assignments: [report(false)],
                permissions: { manageOffers: true, reviewReports: fixture.review, offerReassessment: true, assignReassessment: true },
            }) : missing();
        }
        if (path === assignmentPath + '/document-requests') {
            if (method === 'GET') return ok({
                recipients: [{ partyId: outsiderId, side: 'InjuredParty', vehiclePosition: 1 }],
                policies: [{ side: 'InjuredParty', coverage: 'ThirdParty' }],
                requests: fixture.requested ? [{ requestId: caseId, createdAt: acceptedAt, state: 'Open',
                    items: [{description: 'تصویر آزمایشی خودرو', responded: false}] }] : [],
            });
            assert.equal(method, 'POST');
            assert.equal(request.headers()['x-csrf-token'], 'fixture-csrf');
            assert.match(request.headers()['idempotency-key'], /^[a-f0-9]{32}$/);
            assert.deepEqual(request.postDataJSON().items, [{recipientPartyId: outsiderId, description: 'تصویر آزمایشی خودرو'}]);
            fixture.requested = true;
            return ok({requestId: caseId}, 'document-1', 201);
        }
        if (path === assignmentPath + '/attachments') return ok({ items: [evidence] });
        if (method === 'GET' && path === assignmentPath + '/report') {
            return fixture.role === 'assessor' && state === 'Active' ? ok(report(), assignment().version) : missing();
        }
        if (method === 'GET' && path.startsWith('/api/assignments/')) return missing();

        const headers = request.headers();
        assert.equal(headers['x-csrf-token'], 'fixture-csrf');
        if (path === `/api/assessment-offers/${outsiderId}/decline` && method === 'POST') {
            assert.equal(headers['if-match'], '"offer-0"');
            assert.match(headers['idempotency-key'], /^[a-f0-9]{32}$/);
            fixture.declined = true;
            return ok({ offerId: outsiderId, declined: true });
        }
        if (path === `/api/assessment-offers/${offerId}/accept` && method === 'POST') {
            assert.match(headers['idempotency-key'], /^[a-f0-9]{32}$/);
            assert.equal(headers['if-match'], undefined);
            state = 'Active';
            fixture.commands.push('accept');
            return ok(assignment(), assignment().version, 201);
        }
        if (fixture.savedElsewhere && path === assignmentPath + '/report' && method === 'PUT') {
            versions.push({ ...versions.at(-1), versionNumber: versions.length + 1, state: 'Draft',
                notes: fixture.savedElsewhere, createdAt: acceptedAt, attachmentVersions: [], correctionReason: null });
            version++;
            fixture.savedElsewhere = null;
            return route.fulfill({ status: 412, contentType: 'application/problem+json', body: JSON.stringify({ code: 'stale_version' }) });
        }
        assert.equal(headers['if-match'], '"' + assignment().version + '"');
        if (path === assignmentPath + '/report' && method === 'PUT') {
            lastSaved = request.postDataJSON();
            assert.equal(lastSaved.estimatedFinancialAmountRials, 123456789012345);
            assert.deepEqual(lastSaved.attachmentIds, [evidenceId]);
            assert.deepEqual(lastSaved.damageItems[0].attachmentIds, [evidenceId]);
            assert.equal(lastSaved.damageItems[0].description, 'آسیب سپر عقب');
            // A draft is saved over itself; anything already sent gets a new version.
            if (versions.at(-1)?.state === 'Draft') versions.pop();
            const versionNumber = versions.length + 1;
            versions.push({ ...lastSaved, versionNumber, state: 'Draft', createdAt: acceptedAt, attachmentVersions: [] });
            version++;
            fixture.commands.push('save');
            return ok(report(), assignment().version);
        }
        if (path === assignmentPath + '/report/submit' && method === 'POST') {
            assert.equal(state, 'Active');
            Object.assign(versions.at(-1), {
                state: 'Submitted', submittedAt: acceptedAt,
                attachmentVersions: [{ documentId: evidenceId, documentVersionId: evidenceVersionId }],
            });
            state = 'Submitted';
            version++;
            fixture.commands.push('submit');
            return ok(report(), assignment().version);
        }
        if (path === assignmentPath + '/report/request-correction' && method === 'POST') {
            assert.equal(fixture.role, 'broker');
            Object.assign(versions.at(-1), { state: 'CorrectionRequested', correctionReason: request.postDataJSON().reason });
            state = 'Active';
            version++;
            fixture.commands.push('correct');
            return ok(report(false), assignment().version);
        }
        if (path === assignmentPath + '/report/versions/2/approve' && method === 'POST') {
            assert.equal(fixture.role, 'broker');
            versions.at(-1).state = 'Approved';
            state = 'Completed';
            version++;
            fixture.commands.push('approve');
            return ok(report(false), assignment().version);
        }
        return missing();
    });
    return fixture;
}

function pathForCase() {
    return '/api/cases/' + caseId;
}
