import assert from 'node:assert/strict';

// Establish the pinned HTTPS connection with a single request before loading the WASM resources.
export async function verifyBrowserSession(page, root) {
    const answer = await page.goto(root + '/api/auth/session', { waitUntil: 'commit' });
    assert.equal(answer?.status(), 200, 'initialize browser session over HTTPS');
    assert.equal((await answer.json()).authLevel === 'Mfa', true, 'test actor has an MFA session');
}

export async function expectResponse(page, root, path, method, status, journey, operation = method) {
    const answer = await page.waitForResponse(item =>
        item.url() === root + path && item.request().method() === method);
    journey?.checkHttp({ operation, method, status: answer.status(), expectedStatus: status });
    assert.equal(answer.status(), status, operation);
    return answer;
}

// A tab can only render after the interactive app has authorized the session and loaded the case.
export async function openBrokerAssessment(page, root, casePath, journey) {
    const destination = root + casePath;
    journey?.at('initialize broker session and load case', destination);
    const [session, caseResult, document] = await Promise.all([
        expectResponse(page, root, '/api/auth/session', 'GET', 200, journey, 'read broker session'),
        expectResponse(page, root, '/api' + casePath, 'GET', 200, journey, 'read broker case'),
        page.goto(destination, { waitUntil: 'commit' }),
    ]);
    assert.equal(document?.status(), 200, 'open case document');
    assert.equal(page.url() === destination, true, 'stay on case route');
    assert.equal((await session.json()).authLevel === 'Mfa', true, 'broker session has MFA');
    const item = await caseResult.json();
    assert.equal(item.state === 'Open' && item.reviewReadiness === 'Ready', true, 'case is open and reviewed');

    journey?.at('open assessment tab and read permitted operations', destination);
    const tab = page.locator('.route-tabs #case-tab-assessment');
    await tab.waitFor({ state: 'visible' });
    const [assessment] = await Promise.all([
        expectResponse(page, root, '/api' + casePath + '/assessment', 'GET', 200, journey, 'read assessment'),
        tab.click(),
    ]);
    await page.locator('#case-tab-assessment[aria-pressed="true"]').waitFor({ state: 'visible' });
    return assessment.json();
}

export async function assessmentReadiness(page) {
    return page?.evaluate(() => {
        const visible = selector => {
            const element = document.querySelector(selector);
            return Boolean(element?.getClientRects().length && getComputedStyle(element).visibility === 'visible');
        };
        return {
            serverShell: visible('.boot'),
            appLoading: visible('[data-app-loading="true"]'),
            signIn: visible('#credentials-form') || visible('#code-form'),
            alert: visible('[role="alert"]:not(#blazor-error-ui)'),
            fatalError: visible('#blazor-error-ui'),
            caseBanner: visible('.case-banner'),
            assessmentTab: visible('#case-tab-assessment'),
            assessmentSelected: document.querySelector('#case-tab-assessment')?.getAttribute('aria-pressed') === 'true',
            assessmentBusy: document.querySelector('[aria-labelledby="case-assessment-title"]')?.getAttribute('aria-busy') === 'true',
        };
    }).catch(() => null);
}
