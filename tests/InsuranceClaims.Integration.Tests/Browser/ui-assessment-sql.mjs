import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { createInterface } from 'node:readline';
import { chromium } from 'playwright';

const input = createInterface({ input: process.stdin });
const { origin, pin, mount, width, height, caseId, broker, assessor, foreign } =
    JSON.parse((await input[Symbol.asyncIterator]().next()).value);
input.close();
const root = origin + mount;
const casePath = '/cases/' + caseId;
const browser = await chromium.launch({
    executablePath: process.env.IC_TEST_CHROME || undefined,
    args: ['--no-proxy-server', `--ignore-certificate-errors-spki-list=${pin}`],
});
const pageErrors = [];

try {
    const office = await signedIn(broker);
    const field = await signedIn(assessor);
    const other = await signedIn(foreign);
    await openBrokerTab(office);
    await office.locator('#create-assessment-offer').click();
    const [offer] = await Promise.all([
        response(office, '/api' + casePath + '/assessment-offers', 'POST', 201),
        office.locator('#assessment-command').getByRole('button', { name: 'ثبت اقدام' }).click(),
    ]);
    const { offerId } = await offer.json();
    await office.getByText('اقدام ارزیابی ثبت شد.', { exact: true }).waitFor();

    await field.goto(root + '/assessments');
    const card = field.locator(`[data-offer="${offerId}"]`);
    const [acceptance] = await Promise.all([
        response(field, `/api/assessment-offers/${offerId}/accept`, 'POST', 201),
        card.getByRole('button', { name: 'پذیرش عرضه', exact: true }).click(),
    ]);
    const { assignmentId } = await acceptance.json();
    const reportPath = `/api/assignments/${assignmentId}/report`;
    const filesPath = `/api/assignments/${assignmentId}/attachments`;
    await field.waitForURL(root + '/assessments/' + assignmentId);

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

    await office.getByRole('button', { name: 'بازخوانی وضعیت', exact: true }).click();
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

    await field.goto(root + '/assessments/' + assignmentId);
    await field.getByText('دلیل درخواست اصلاح: شرح گزارش تکمیل شود.', { exact: true }).waitFor();
    await saveAndSubmit(field, reportPath, 'نسخه اصلاحی');

    await office.getByRole('button', { name: 'بازخوانی وضعیت', exact: true }).click();
    await office.getByRole('button', { name: 'تأیید نسخه ۲', exact: true }).click();
    const [approval] = await Promise.all([
        response(office, reportPath + '/versions/2/approve', 'POST', 200),
        office.locator('#assessment-command').getByRole('button', { name: 'ثبت اقدام' }).click(),
    ]);
    const versions = (await approval.json()).versions;
    assert.equal(versions.find(version => version.versionNumber === 2).state, 'Approved');
    assert.deepEqual(versions.find(version => version.versionNumber === 1).attachmentVersions, [pinned]);
    await renderWithoutOverflow(office);

    await Promise.all([
        response(other, '/api' + casePath, 'GET', 404),
        other.goto(root + casePath),
    ]);
    assert.equal(await other.locator('#case-tab-assessment').count(), 0);
    await Promise.all([
        response(field, reportPath, 'GET', 404),
        field.goto(root + '/assessments/' + assignmentId),
    ]);
    await field.getByRole('alert').waitFor();
    assert.equal(await field.locator('#report-notes').count(), 0);
    assert.deepEqual(pageErrors, []);
} finally {
    await browser.close();
}

async function signedIn(cookies) {
    assert.equal(cookies.length, 1, 'Expected one product session cookie for the test actor');
    const context = await browser.newContext({ viewport: { width, height } });
    await context.addCookies(cookies.map(cookie => ({ ...cookie, url: origin, secure: true, httpOnly: true })));
    const page = await context.newPage();
    page.on('pageerror', error => pageErrors.push(error.message));
    return page;
}

async function openBrokerTab(page) {
    await page.goto(root + casePath);
    await page.locator('#case-tab-assessment').click();
}

async function response(page, path, method, status) {
    const answer = await page.waitForResponse(item =>
        item.url() === root + path && item.request().method() === method);
    assert.equal(answer.status(), status, method + ' ' + path);
    return answer;
}

async function saveAndSubmit(page, path, notes) {
    await page.locator('#report-amount').fill('۱۲۳۴۵۱');
    await page.locator('#report-notes').fill(notes);
    const [saved] = await Promise.all([
        response(page, path, 'PUT', 200),
        page.locator('#save-assessment').click(),
    ]);
    const body = await saved.json();
    assert.equal(body.versions.find(version => version.state === 'Draft').estimatedFinancialAmountRials, 123451);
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
