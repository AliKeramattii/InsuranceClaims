import { launchFixture, mark, observeRuntime } from './browser-tls.mjs';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';
import { chromium } from 'playwright';
import { assessmentReadiness, expectResponse, openBrokerAssessment, verifyBrowserSession } from './assessment-navigation.mjs';
import { observeJourney } from './journey-observation.mjs';

const input = createInterface({ input: process.stdin });
const { origin, pin, mount, width, height, caseId, broker, assessor, foreign } =
    JSON.parse((await input[Symbol.asyncIterator]().next()).value);
input.close();
const root = origin + mount;
const casePath = '/cases/' + caseId;
const journey = observeJourney({ origin, mount, width, height });
let browser;
let activePage;
let pageErrorCount = 0;
const startups = [];

try {
    browser = await launchFixture(chromium, origin, pin);
    journey.at('prepare authenticated browser contexts');
    const office = await signedIn(broker);
    const field = await signedIn(assessor);
    const other = await signedIn(foreign);
    at(office, 'open broker assessment', root + casePath);
    const assessment = await openBrokerAssessment(office, root, casePath, journey);
    mark('runtime.ready');
    assert.equal(assessment.permissions?.manageOffers === true && assessment.permissions?.reviewReports === true,
        true, 'broker has current assessment offer and review permissions');
    await renderWithoutOverflow(office);
    journey.at('offer the reviewed case');
    await office.locator('#create-assessment-offer').click();
    const [offer] = await Promise.all([
        response(office, '/api' + casePath + '/assessment-offers', 'POST', 201),
        office.locator('#assessment-command').getByRole('button', { name: 'ثبت اقدام' }).click(),
    ]);
    const { offerId } = await offer.json();
    await office.getByText('اقدام ارزیابی ثبت شد.', { exact: true }).waitFor();

    at(field, 'open assessor queue and accept offer', root + '/assessments');
    await field.goto(root + '/assessments');
    const card = field.locator(`[data-offer="${offerId}"]`);
    const [acceptance] = await Promise.all([
        response(field, `/api/assessment-offers/${offerId}/accept`, 'POST', 201),
        card.getByRole('button', { name: 'پذیرش دعوت', exact: true }).click(),
    ]);
    const { assignmentId } = await acceptance.json();
    const reportPath = `/api/assignments/${assignmentId}/report`;
    const filesPath = `/api/assignments/${assignmentId}/attachments`;
    journey.at('open accepted assignment and upload evidence', root + '/assessments/' + assignmentId);
    await journey.waitForURL(root + '/assessments/' + assignmentId);

    await field.locator('#file-input').setInputFiles({
        name: 'fe-04-synthetic.png', mimeType: 'image/png',
        buffer: await readFile(new URL('./synthetic.png', import.meta.url)),
    });
    const [uploaded] = await Promise.all([
        response(field, filesPath, 'POST', 201),
        field.locator('#upload-form button[type=submit]').click(),
    ]);
    const { attachmentId } = await uploaded.json();
    await field.getByLabel('fe-04-synthetic.png', { exact: true }).check();
    await renderWithoutOverflow(field);
    await saveAndSubmit(field, reportPath, 'نسخه اول');

    at(office, 'request correction on submitted version', root + casePath);
    await office.getByRole('button', { name: 'به‌روزرسانی وضعیت', exact: true }).click();
    await office.getByRole('button', { name: 'درخواست اصلاح', exact: true }).click();
    await office.locator('#assessment-command-reason').fill('شرح گزارش تکمیل شود.');
    const [correction] = await Promise.all([
        response(office, reportPath + '/request-correction', 'POST', 200),
        office.locator('#assessment-command').getByRole('button', { name: 'ثبت اقدام' }).click(),
    ]);
    const revision = (await correction.json()).versions.find(version => version.versionNumber === 1);
    const pinned = revision.attachmentVersions[0];
    assert.equal(pinned.documentId, attachmentId);
    assert.ok(pinned.documentVersionId);

    at(field, 'reopen assignment for correction', root + '/assessments/' + assignmentId);
    await field.goto(root + '/assessments/' + assignmentId);
    await field.getByText('دلیل درخواست اصلاح: شرح گزارش تکمیل شود.', { exact: true }).waitFor();
    await saveAndSubmit(field, reportPath, 'نسخه اصلاحی');

    at(office, 'approve second version and verify pinned evidence', root + casePath);
    await office.getByRole('button', { name: 'به‌روزرسانی وضعیت', exact: true }).click();
    await office.getByRole('button', { name: 'تأیید نسخه ۲', exact: true }).click();
    const [approval] = await Promise.all([
        response(office, reportPath + '/versions/2/approve', 'POST', 200),
        office.locator('#assessment-command').getByRole('button', { name: 'ثبت اقدام' }).click(),
    ]);
    const versions = (await approval.json()).versions;
    assert.equal(versions.find(version => version.versionNumber === 2).state, 'Approved');
    assert.deepEqual(versions.find(version => version.versionNumber === 1).attachmentVersions, [pinned]);
    await renderWithoutOverflow(office);

    at(other, 'verify foreign tenant cannot see the case', root + casePath);
    await Promise.all([
        response(other, '/api' + casePath, 'GET', 404),
        other.goto(root + casePath),
    ]);
    assert.equal(await other.locator('#case-group-review').count(), 0);
    at(field, 'verify assessor loses access after approval', root + '/assessments/' + assignmentId);
    await Promise.all([
        response(field, reportPath, 'GET', 404),
        field.goto(root + '/assessments/' + assignmentId),
    ]);
    await field.getByRole('alert').waitFor();
    assert.equal(await field.locator('#report-notes').count(), 0);
    assert.equal(pageErrorCount, 0);
    for (const counts of startups) assert.equal(counts.failed, 0);
} catch (error) {
    const diagnostics = journey.failure(error);
    diagnostics.readiness = await assessmentReadiness(activePage);
    diagnostics.pageErrorCount = pageErrorCount;
    console.error(JSON.stringify(diagnostics));
    process.exitCode = 1;
} finally {
    await browser?.close();
}

async function signedIn(cookies) {
    assert.equal(cookies.length, 1, 'Expected one product session cookie for the test actor');
    const context = await browser.newContext({ viewport: { width, height } });
    await context.addCookies(cookies.map(cookie => ({ ...cookie, url: origin, secure: true, httpOnly: true })));
    const page = await context.newPage();
    startups.push(observeRuntime(page));
    page.on('pageerror', () => pageErrorCount++);
    at(page, 'initialize the browser session over pinned HTTPS', root + '/api/auth/session');
    await verifyBrowserSession(page, root);
    mark('session.checked');
    return page;
}

function at(page, step, url) {
    if (page !== activePage) {
        activePage = page;
        journey.attach(page);
    }
    journey.at(step, url);
}

function response(page, path, method, status) {
    return expectResponse(page, root, path, method, status, journey);
}

async function saveAndSubmit(page, path, notes) {
    journey.at('save draft and verify exact financial estimate');
    await page.locator('#report-amount').fill('۱۲۳۴۵۱');
    await page.locator('#report-notes').fill(notes);
    const [saved] = await Promise.all([
        response(page, path, 'PUT', 200),
        page.locator('#save-assessment').click(),
    ]);
    const body = await saved.json();
    assert.equal(body.versions.find(version => version.state === 'Draft').estimatedFinancialAmountRials, 123451);
    journey.at('submit the displayed draft version');
    await page.getByRole('button', { name: 'ارسال گزارش برای بررسی', exact: true }).click();
    await Promise.all([
        response(page, path + '/submit', 'POST', 200),
        page.locator('#submit-assessment[open]').getByRole('button', { name: 'تأیید ارسال', exact: true }).click(),
    ]);
    await page.getByText('گزارش برای بررسی کارگزاری ارسال شد.', { exact: true }).waitFor();
}

async function renderWithoutOverflow(page) {
    assert.ok(await page.evaluate(async () => {
        await document.fonts.ready;
        return document.documentElement.dir === 'rtl'
            && document.documentElement.scrollWidth <= document.documentElement.clientWidth;
    }));
}
