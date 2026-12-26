// Every page of the interface, per role, against a running Start-VisualReview host. Synthetic data only.
// Two tasks, so that the slow part is done once per host:
//   IC_REFRESH_TASK=signin    signs every role in, one after another (the host allows ten requests a minute)
//   IC_REFRESH_TASK=capture   opens the pages with those sessions, several at a time
//
//   IC_REVIEW_LOG    host console log (required for signin)   IC_REFRESH_STATE  folder for the session files (required)
//   IC_REVIEW_OUT    output folder (required for capture)     IC_REFRESH_ROLES  comma list of roles
//   IC_REFRESH_GROUPS comma list of groups                    IC_REFRESH_THEMES light,dark (default light)
//   IC_REFRESH_WIDTHS 390,1440 (default)                      IC_REVIEW_ORIGIN  https://localhost:7543
// Passwords and codes are read from the host log and never printed. The state folder holds sessions of the
// synthetic host: keep it outside the repository.
import assert from 'node:assert/strict';
import { existsSync, mkdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import path from 'node:path';
import { openSection } from './case-sections.mjs';

const { chromium } = createRequire(import.meta.url)('playwright');
const env = process.env;
const app = env.IC_REVIEW_ORIGIN ?? 'https://localhost:7543';
assert.equal(new URL(app).hostname, 'localhost', 'Only a local review host is opened');
const states = env.IC_REFRESH_STATE;
assert.ok(states, 'IC_REFRESH_STATE is required');
const list = (value, fallback) => (value ?? fallback)?.split(',').map(x => x.trim()).filter(Boolean);
const c = n => `/cases/5ce0a000-0000-4000-8000-${String(n).padStart(12, '0')}`;
const a = n => `/assessments/5ce0a000-0000-4000-8001-${String(n).padStart(12, '0')}`;
const tab = name => page => openSection(page, name);
const press = name => page => page.getByRole('button', { name }).first().click();
const personal = '/b/test-a/sign-in?personal=true';
const nothing = '00000000-0000-4000-8000-000000000000';

/** [group, slug, address, step after loading]. A step may follow a link to a record whose id is not fixed. */
const follow = (...selectors) => async page => {
    for (const selector of selectors) {
        const link = page.locator(selector).first();
        await link.waitFor({ timeout: 8000 });
        await page.goto(new URL(await link.getAttribute('href'), app + '/').href);
        await settled(page);
    }
};
const dialog = id => async page => { await page.locator(`[data-open-dialog="${id}"]`).first().click(); };
const answer = (pattern, status, body) => async page => {
    await page.route(pattern, route => route.fulfill({ status, contentType: status < 400 ? 'application/json' : 'application/problem+json', body: JSON.stringify(body) }));
};
const problem = (status, code) => ({ type: 'about:blank', status, code, traceId: 'synthetic-trace-0001' });

/** A brokerage where nothing asks for anyone: the given cases, empty reports and a read inbox. */
const quiet = summary => async page => {
    await answer('**/api/reports/*', 200, { generatedAt: '2026-12-25T00:00:00Z', counts: [], validAmountRials: null, items: [], nextOffset: null })(page);
    await answer('**/api/cases/summary*', 200, summary)(page);
    await answer('**/api/cases/summary?*', 200, { total: 0, byState: [] })(page);
    await answer('**/api/notifications/unread-count', 200, { unreadCount: 0 })(page);
};

/** Pictures carry no name of a person, not even an invented one: a party is shown by its place in the case. Runs in the page. */
function nameless() {
    const send = window.fetch;
    window.fetch = async (input, init) => {
        const answer = await send(input, init);
        if (!answer.ok || !/\/api\/cases\/[^/]+\/parties$/.test(new URL(answer.url).pathname)) return answer;
        const body = await answer.json();
        body.parties?.forEach((party, index) => { if (party.fullName) party.fullName = 'طرف ساختگی ' + '۱۲۳۴۵۶۷۸۹'[index]; });
        return new Response(JSON.stringify(body), { status: answer.status, headers: answer.headers });
    };
}

/** A draft whose save and registration are answered here, so that no picture changes the synthetic case. */
const draft = (saved, registered) => async page => {
    const kept = (suffix, change) => page.route(`**/api/cases/*/${suffix}`, async route => {
        // Read by the page, which trusts the host's certificate; Node does not.
        const now = await page.evaluate(async url => { const got = await fetch(url); return { etag: got.headers.get('etag'), item: await got.json() }; },
            route.request().url().replace(`/${suffix}`, ''));
        await route.fulfill({ headers: { etag: now.etag }, json: { ...now.item, ...change } });
    });
    if (saved) await answer('**/api/cases/*/accident-facts', saved.status, saved)(page); else await kept('accident-facts', {});
    if (registered) await answer('**/api/cases/*/register', registered.status, registered)(page); else await kept('register', { state: 'Open', reviewReadiness: 'NotConfirmed' });
};
/** Presses the button and waits for what the page says back. */
const said = button => async page => {
    await page.locator(button).click();
    await page.locator('.saved-notice, #reload-latest, #case-form-errors').first().waitFor();
};
const register = said('#register'), save = said('#case-form button[type=submit]');

const staffSignIn = '**/api/auth/staff/sign-in', staffResend = '**/api/auth/staff/resend';
/** A code that lives five minutes; another may follow after so many seconds, or none may. */
const sent = (seconds, more) => ({ expiresAt: '2030-01-01T00:05:00Z', maskedPhone: '0912***4567',
    ...seconds !== null && { resendAt: new Date(Date.parse('2030-01-01T00:00:00Z') + seconds * 1000).toISOString() }, ...more });
const both = (...steps) => async page => { for (const step of steps) await step(page); };
/** Sends made-up credentials; the answer is always one of the scripted ones below, so no account is touched. */
const credentials = async page => {
    await page.fill('#login', 'synthetic@example.invalid'); await page.fill('#password', 'Synthetic-only-1'); await page.fill('#captcha', 'synthetic');
    await page.locator('#credentials-form button[type=submit]').click();
    await page.locator('#code, input[name=membership], [role=alert]').first().waitFor();
};

export const pages = {
    anonymous: [
        ['signin', 'sign-in', '/sign-in'], ['signin', 'sign-in-platform', '/sign-in?platform=true'],
        ['signin', 'sign-in-brand-a', '/b/test-a/sign-in'], ['signin', 'sign-in-brand-b', '/b/test-b/sign-in'],
        ['signin', 'sign-in-errors', '/sign-in', page => page.locator('#credentials-form button[type=submit]').click()],
        ['signin', 'sign-in-refused', '/sign-in', credentials, answer(staffSignIn, 401, problem(401, 'invalid_credentials'))],
        ['signin', 'sign-in-membership', '/sign-in', credentials, answer(staffSignIn, 409, { ...problem(409, 'membership_selection_required'),
            memberships: [1, 2, 3].map(n => ({ membershipId: nothing.replace(/.$/, n), organizationName: `سازمان ساختگی ${'۰۱۲۳'[n]}` })) })],
        ['signin', 'sign-in-code', '/sign-in', async page => { await credentials(page); await page.fill('#code', '123'); }, answer(staffSignIn, 202, sent(60))],
        ['signin', 'sign-in-code-ready', '/sign-in', credentials, answer(staffSignIn, 202, sent(0))],
        ['signin', 'sign-in-code-again', '/sign-in', async page => { await credentials(page); await page.locator('#resend-code').click(); await page.locator('.signin-resent').waitFor(); },
            both(answer(staffSignIn, 202, sent(0)), answer(staffResend, 202, sent(60)))],
        ['signin', 'sign-in-code-last', '/sign-in', credentials, answer(staffSignIn, 202, sent(null))],
        ['signin', 'sign-in-code-password', '/sign-in', async page => { await credentials(page); await page.locator('#resend-code').click(); await page.locator('#credentials-form').waitFor(); },
            both(answer(staffSignIn, 202, sent(0)), answer(staffResend, 401, problem(401, 'password_required')))],
        ['signin', 'sign-in-new-password', '/sign-in', async page => { await credentials(page); await page.fill('#new-password', 'Synthetic-chosen-1'); },
            answer(staffSignIn, 202, sent(60, { passwordChangeRequired: true }))],
        ['signin', 'personal-sign-in', personal], ['signin', 'personal-without-brokerage', '/sign-in?personal=true'],
        ['signin', 'personal-code', personal, async page => {
            await page.fill('#personal-mobile', '09000000000'); await page.locator('form:has(#personal-mobile) button[type=submit]').click(); await page.locator('#personal-code').waitFor(); },
            answer('**/api/auth/personal/*', 202, { ...sent(60), maskedPhone: undefined })],
        // What the page shows until the application has started: the start script never arrives.
        ['shell', 'boot-sign-in', '/sign-in', null, page => page.route('**/blazor.web*.js', () => {}), { hold: '.boot .skeleton' }],
        ['shell', 'boot-page', '/cases', null, page => page.route('**/blazor.web*.js', () => {}), { hold: '.boot .skeleton' }],
        ['public', 'not-found', '/not-found'], ['public', 'unknown-address-typed', '/no-such-page'], ['public', 'runtime-check', '/setup/runtime'],
    ],
    broker: [
        ['home', 'home', '/'], ['shell', 'dialog-drawer', '/', async page => { if (page.viewportSize().width < 1024) await page.locator('.menu-button').click(); }],
        ['shell', 'fatal-error', '/', page => page.evaluate(() => { document.getElementById('blazor-error-ui').style.display = 'block'; })],
        ['cases', 'cases', '/cases'], ['cases', 'cases-second-page', '/cases?state=Open', async page => { if (await page.locator('#case-next').count()) await page.locator('#case-next').click(); }], ['cases', 'review-queue', '/cases/review'],
        ['caseform', 'case-new', '/cases/new'], ['caseform', 'case-new-errors', '/cases/new', async page => {
            await page.fill('#registrant-mobile', '12'); await save(page); }],
        ['caseform', 'case-new-filled', '/cases/new', async page => {
            await page.check('#accident-kind input[value=TwoVehicle]'); await page.check('#loss-kind input[value=Both]');
            await page.fill('#occurred-at', '۱۴۰۵/۰۹/۲۸ ۱۷:۴۰'); await page.fill('#manual-address', 'تهران، خیابان آزمایشی، تقاطع نمونه');
            await page.fill('#vehicle-0', 'تارا'); }],
        ['caseform', 'case-new-without-options', '/cases/new', null, answer('**/api/cases/registration-options', 503, problem(503, 'dependency_unavailable'))],
        ['caseform', 'case-S01-accident', c(1)], ['cases', 'case-S01-parties', c(1), tab('parties')], ['cases', 'case-S01-policies', c(1), tab('policies')],
        ['documents', 'case-S08-documents', c(8), tab('documents')], ['review', 'case-S01-review', c(1), tab('review')],
        ['assessments', 'case-S09-assessment', c(9), tab('assessment')], ['assessments', 'case-S05-assessment', c(5), tab('assessment')],
        ['claims', 'case-S01-claims', c(1), tab('claims')], ['claims', 'case-S01-claim-detail', c(1), async page => {
            await tab('claims')(page); await settled(page); await page.locator('.claim-list button').first().click(); }],
        ['claims', 'case-S01-finance', c(1), tab('finance')], ['claims', 'case-S03-finance', c(3), tab('finance')],
        ['review', 'case-S08-review-comparison', c(8), async page => { await tab('review')(page); await settled(page); await press('مقایسه')(page); },
            answer('**/duplicate-candidates', 200, { items: [{ caseId: c(13).slice(7), state: 'Duplicate', createdAt: '2026-12-20T08:00:00Z', accidentOccurredAt: '2026-12-20T06:00:00Z', matchedOn: ['VehicleModel', 'AccidentTime'] }] })],
        ['review', 'case-S08-review-request', c(8), async page => { await tab('requests')(page); await settled(page); await press(/جزئیات درخواست/)(page); }],
        ['assessments', 'case-S09-assessment-correction', c(9), async page => { await tab('assessment')(page); await settled(page); await press('درخواست اصلاح')(page); }],
        ['claims', 'dialog-payment-report', c(1), async page => {
            await tab('claims')(page); await settled(page); await page.locator('.claim-list button').first().click(); await settled(page);
            await page.locator('.claim-workspace [data-open-dialog^=financial-action]').first().click(); }],
        ['claims', 'dialog-case-reopen', c(3), async page => { await tab('finance')(page); await settled(page); await press('بازگشایی پرونده')(page); }],
        ['cases', 'case-S07-history', c(7), tab('history')], ['cases', 'case-missing', `/cases/${nothing}`],
        ['notifications', 'notifications', '/notifications'], ['reports', 'reports', '/reports'], ['reports', 'reports-payments', '/reports?view=payments'],
        ['intakes', 'intakes', '/intakes'], ['intakes', 'intake-decision', '/intakes', press('بررسی و تصمیم')], ['account', 'account', '/account'],
        ['account', 'account-confirm', '/account', press('خروج از همهٔ نشست‌ها')],
        ['admin', 'administration', '/administration'], ['admin', 'administration-unknown', '/administration/unknown'],
        // Typed into the browser the server answers, inside the application the router does: the same page.
        ['public', 'unknown-address-typed', '/no-such-page'],
        ['public', 'unknown-address', '/', page => page.evaluate(() => globalThis.Blazor.navigateTo('no-such-page'))],
        ['states', 'cases-empty', '/cases', null, answer('**/api/cases?*', 200, { items: [] })],
        ['states', 'cases-error', '/cases', null, answer('**/api/cases?*', 500, problem(500, 'unexpected'))],
        ['states', 'cases-denied', '/cases', null, answer('**/api/cases?*', 403, problem(403, 'access_denied'))],
        ['states', 'cases-loading', '/cases', null, page => page.route('**/api/cases?*', () => {}), { hold: 'main .skeleton' }],
        ['states', 'home-error', '/', null, answer('**/api/cases/summary*', 500, problem(500, 'unexpected'))],
        ['home', 'home-first-day', '/', null, quiet({ total: 0, byState: [] })],
        ['home', 'home-nothing-waits', '/', null, quiet({ total: 12, byState: [{ state: 'Open', count: 9 }, { state: 'Closed', count: 3 }] })],
        ['home', 'home-loading', '/', null, async page => { for (const x of ['reports/*', 'cases/summary*']) await page.route(`**/api/${x}`, () => {}); }, { hold: 'main .waiting .skeleton' }],
        ['home', 'home-partly-read', '/', null, answer('**/api/reports/payments*', 503, problem(503, 'dependency_unavailable'))],
        ['home', 'cases-from-chart', '/', page => page.locator('.state-chart a[data-state=Open]').click()],
        ['home', 'report-from-waiting', '/', page => page.locator('.waiting-lead').click()],
    ],
    operator: [
        ['home', 'home', '/'],
        ['caseform', 'case-S02-draft', c(2)], ['review', 'review-S16', `/cases/review${c(16).slice(6)}`], ['review', 'review-S04', `/cases/review${c(4).slice(6)}`],
        ['cases', 'case-S16-parties', c(16), tab('parties')], ['cases', 'case-S16-policies', c(16), tab('policies')],
        ['cases', 'case-S16-parties-edit', c(16), async page => { await tab('parties')(page); await settled(page); await press('ویرایش طرفین')(page); }],
        ['cases', 'case-S16-policies-edit', c(16), async page => { await tab('policies')(page); await settled(page); await press('ویرایش بیمه‌نامه‌ها')(page); }],
        ['documents', 'case-S02-documents', c(2), tab('documents')],
        ['caseform', 'case-S16-accident', c(16)], ['caseform', 'case-S16-correction', c(16), page => page.locator('#case-correct-facts').click()],
        ['caseform', 'case-S02-saved', c(2), async page => { await page.fill('#manual-address', 'نشانی آزمایشی'); await save(page); }, draft()],
        ['caseform', 'case-S02-unsaved', c(2), page => page.fill('#registrant-mobile', '09000000000')],
        ['caseform', 'case-S02-refused', c(2), register, draft(null, { ...problem(400, 'invalid_request'), errors: { registrantMobile: ['x'] } })],
        ['caseform', 'case-S02-stale', c(2), save, draft(problem(412, 'stale_version'))],
        ['caseform', 'case-S02-stale-reloaded', c(2), async page => {
            await page.fill('#manual-address', 'نشانی نوشته‌شده'); await save(page); await page.locator('#reload-latest').click(); }, draft(problem(412, 'stale_version'))],
        ['caseform', 'case-S02-registered', c(2), register, draft()],
    ],
    assessor: [
        ['home', 'home', '/'], ['assessments', 'assessments', '/assessments'], ['assessments', 'assessment-S06', a(6)], ['assessments', 'assessment-S09', a(9)], ['assessments', 'assessment-S17-draft', a(17)],
        ['assessments', 'dialog-submit-assessment', a(17), dialog('submit-assessment')],
    ],
    claims: [
        ['home', 'home', '/'], ['claims', 'insurer-referrals', '/insurer/claim-referrals'],
        ['claims', 'insurer-referral-detail', '/insurer/claim-referrals', follow('main a[href*="insurer/claim-referrals/"]')],
        ['intakes', 'insurer-intakes', '/insurer/intakes'],
    ],
    office: [
        ['home', 'home', '/'], ['members', 'members', '/members'], ['members', 'member-detail', '/members', follow('main a[href*="members/"]')],
        ['members', 'member-add', '/members', page => page.locator('#open-add-member').click()],
        ['members', 'member-create', '/members', page => page.locator('#open-create-account').click()],
        ['members', 'member-reset', '/members', async page => { await follow('main a[href*="members/"]')(page); await page.locator('#reset-member-password').click(); }],
        ['members', 'member-deactivate', '/members', async page => { await follow('main a[href*="members/"]')(page); await page.locator('#deactivate-member').click(); }],
        ['admin', 'administration', '/administration'], ['admin', 'settings-brand', '/settings'], ['admin', 'catalogs', '/administration/catalogs'],
        ['admin', 'domains', '/administration/domains'], ['admin', 'brokerage-delegations', '/administration/brokerage-delegations'],
        ['admin', 'brokerage-relationships', '/administration/brokerage-relationships'],
    ],
    carrier: [
        ['home', 'home', '/'], ['members', 'insurer-members', '/insurer/members'],
        ['members', 'insurer-member-detail', '/insurer/members', follow('main a[href*="insurer/members/"]')],
        ['admin', 'administration', '/administration'], ['admin', 'insurer-delegations', '/administration/insurer-delegations'],
        ['admin', 'insurer-relationships', '/administration/insurer-relationships'],
    ],
    platform: [
        ['home', 'home', '/'], ['admin', 'administration', '/administration'], ['admin', 'central-catalogs', '/administration/central-catalogs'],
        ['platform', 'platform', '/platform'], ['platform', 'organization', '/platform', follow('main a[href*="platform/organizations/"]')],
        ['platform', 'organization-create', '/platform', press('ایجاد سازمان')],
        ['platform', 'organization-suspend', '/platform', async page => { await follow('main a[href*="platform/organizations/"]')(page); await press('تعلیق سازمان')(page); }],
        ['platform', 'organization-memberships', '/platform', follow('main a[href*="platform/organizations/"]', 'main a[href$="/memberships"]')],
        ['platform', 'organization-history', '/platform', follow('main a[href*="platform/organizations/"]', 'main a[href$="/access-history"]')],
        ['platform', 'organization-delegations', '/platform', follow('main a[href*="platform/organizations/"]', 'main a[href$="/delegations"]')],
        ['platform', 'organization-subscription', '/platform', async page => { await brokerage(page, 'subscription'); }],
        ['platform', 'organization-brand', '/platform', async page => { await brokerage(page, 'brand'); }],
        ['platform', 'membership-grants', '/platform', follow('main a[href*="platform/organizations/"]', 'main a[href$="/memberships"]', 'main a[href*="/membership-grants/"]')],
        ['platform', 'role-permissions', '/platform', follow('main a[href*="platform/organizations/"]', 'main a[href$="/memberships"]', 'main a[href*="/membership-grants/"]', 'main a[href*="/permissions/"]')],
        ['platform', 'accounts', '/platform/accounts'], ['platform', 'account-memberships', '/platform/accounts', follow('main a[href*="platform/accounts/"]')],
        ['platform', 'role-grants', '/platform/role-grants'], ['platform', 'role-grant', '/platform/role-grants', follow('main a[href*="platform/role-grants/"]')],
        ['platform', 'relationships', '/platform/relationships'], ['platform', 'relationship-history', '/platform/relationships', follow('main a[href*="platform/relationships/"]')],
        ['platform', 'providers', '/platform/providers'], ['platform', 'features', '/platform/features'],
        ['platform', 'feature', `/platform/features/00000000-0000-0000-0000-000000000000/SmsNotifications`],
        ['platform', 'feature-history', `/platform/feature-history/00000000-0000-0000-0000-000000000000/SmsNotifications`],
        ['platform', 'platform-unknown', '/platform/unknown'],
    ],
    Owner: [
        ['personal', 'personal-cases', personal], ['personal', 'personal-tracking', personal, press(/پیگیری/)],
        ['personal', 'personal-request', personal, async page => { await press(/پیگیری/)(page); await settled(page); await page.locator('[data-request]').first().click(); }],
        ['personal', 'personal-notifications', personal, press(/اعلان‌ها/)], ['personal', 'personal-registration', personal, press('ثبت حادثه')],
    ],
    Representative: [['personal', 'personal-representation', personal, press('نمایندگی قانونی')]],
};

/** The organization list mixes brokerages and insurers; only a brokerage has these two pages. */
async function brokerage(page, last) {
    const links = await page.locator('main a[href*="platform/organizations/"]').evaluateAll(all => all.map(x => x.getAttribute('href')));
    for (const href of links.slice(0, 6)) {
        await page.goto(new URL(href, app + '/').href);
        await settled(page);
        const link = page.locator(`main a[href$="/${last}"]`).first();
        if (await link.count()) {
            await page.goto(new URL(await link.getAttribute('href'), app + '/').href);
            return;
        }
    }
    throw new Error('No brokerage in the list');
}

const tracked = new WeakMap();
function track(page) {
    const state = { inflight: 0, last: Date.now() };
    const api = r => new URL(r.url()).pathname.includes('/api/'); // Personal calls are under /b/{key}/api/.
    page.on('request', r => { if (api(r)) { state.inflight++; state.last = Date.now(); } });
    for (const event of ['requestfinished', 'requestfailed']) page.on(event, r => { if (api(r)) { state.inflight--; state.last = Date.now(); } });
    tracked.set(page, state);
}

async function settled(page, timeout = 15000) {
    const state = tracked.get(page), start = Date.now();
    await page.locator('.shell main, .signin, .plain main').first().waitFor({ timeout });
    while (Date.now() - start < timeout) {
        if (state.inflight <= 0 && Date.now() - state.last > 300 && !await page.locator('main .skeleton:visible').count()) return true;
        await page.waitForTimeout(50);
    }
    return false;
}

// ---------- signin ----------
async function signIn() {
    const log = () => readFileSync(env.IC_REVIEW_LOG, 'utf8');
    const staff = {}, mobiles = {};
    for (const line of log().split(/\r?\n/)) {
        let m = /^Staff (\S+)@example\.invalid (\S+)$/.exec(line);
        if (m) staff[m[1]] = m[2];
        m = /^Personal (\w+) (\d{11})$/.exec(line);
        if (m) mobiles[m[1]] ??= m[2];
    }
    const code = async mark => {
        for (let i = 0; i < 150; i++) {
            const found = [...readFileSync(env.IC_REVIEW_LOG).subarray(mark).toString('utf8').matchAll(/One-time code: (\d+)/g)];
            if (found.length) return found.at(-1)[1];
            await new Promise(r => setTimeout(r, 100));
        }
        throw new Error('No development code in the host log');
    };
    mkdirSync(states, { recursive: true });
    const browser = await chromium.launch();
    let sent = [];
    const budget = async needed => {
        for (;;) {
            sent = sent.filter(x => Date.now() - x < 61000);
            if (sent.length + needed <= 10) return;
            await new Promise(r => setTimeout(r, 500));
        }
    };
    try {
        for (const role of list(env.IC_REFRESH_ROLES, Object.keys(pages).join(',')).filter(x => x !== 'anonymous')) {
            await budget(3);
            const context = await browser.newContext({ locale: 'fa-IR' });
            const page = await context.newPage();
            page.on('request', r => { if (r.method() === 'POST' && /\/api\/auth\//.test(r.url())) sent.push(Date.now()); });
            const mark = () => statSync(env.IC_REVIEW_LOG).size;
            if (mobiles[role]) {
                await page.goto(app + personal);
                await page.fill('#personal-mobile', mobiles[role]);
                const at = mark();
                await page.locator('form:has(#personal-mobile) button[type=submit]').click();
                await page.locator('#personal-code').waitFor();
                await page.fill('#personal-code', await code(at));
                await page.locator('form:has(#personal-code) button[type=submit]').click();
                await page.locator('.personal').waitFor();
            } else {
                await page.goto(app + (role === 'platform' ? '/sign-in?platform=true' : '/sign-in'));
                await page.fill('#login', `${role}@example.invalid`);
                await page.fill('#password', staff[role]);
                await page.fill('#captcha', 'dev-captcha-pass');
                const at = mark();
                await page.locator('#credentials-form button[type=submit]').click();
                const first = page.locator('#code, .shell, input[name=membership]').first();
                await first.waitFor();
                if (await page.locator('input[name=membership]').count()) {
                    await page.locator('input[name=membership]').first().check();
                    await page.locator('#credentials-form button[type=submit]').click();
                    await page.locator('#code, .shell').first().waitFor();
                }
                if (await page.locator('#code').count()) {
                    await page.fill('#code', await code(at));
                    await page.locator('#code-form button[type=submit]').click();
                }
                await page.locator('.shell').waitFor();
            }
            await context.storageState({ path: path.join(states, `${role}.json`) });
            await context.close();
            console.log(`signed in: ${role}`);
        }
    } finally { await browser.close(); }
}

// ---------- capture ----------
/** Checks of what is drawn: sideways scroll, names, sizes, headings and the contrast of every visible text. */
function audit() {
    const shown = e => { const r = e.getBoundingClientRect(), s = getComputedStyle(e); return r.width > 1 && r.height > 1 && s.visibility !== 'hidden' && s.display !== 'none' && +s.opacity > .1; };
    const controls = [...document.querySelectorAll('button, a[href], input:not([type=hidden]), select, textarea')].filter(shown);
    const name = e => (e.getAttribute('aria-label') || e.textContent || e.labels?.[0]?.textContent || e.getAttribute('title') || '').trim();
    const canvas = new OffscreenCanvas(1, 1).getContext('2d', { willReadFrequently: true });
    const rgba = value => { canvas.clearRect(0, 0, 1, 1); canvas.fillStyle = value; canvas.fillRect(0, 0, 1, 1); const d = canvas.getImageData(0, 0, 1, 1).data; return [d[0], d[1], d[2], d[3] / 255]; };
    const over = (top, under) => top.slice(0, 3).map((x, i) => x * top[3] + under[i] * (1 - top[3]));
    const light = x => { const v = x.map(y => { y /= 255; return y <= .04045 ? y / 12.92 : ((y + .055) / 1.055) ** 2.4; }); return .2126 * v[0] + .7152 * v[1] + .0722 * v[2]; };
    const behind = e => { const layers = []; for (let x = e; x; x = x.parentElement) { const s = getComputedStyle(x); const b = rgba(s.backgroundColor); if (b[3] > 0) layers.push(b); if (b[3] === 1) break; } return layers.reverse().reduce((under, top) => over(top, under), [255, 255, 255]); };
    const poor = new Map();
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
    for (let n; (n = walker.nextNode());) {
        const e = n.parentElement;
        if (!n.textContent.trim() || !shown(e) || e.closest('.visually-hidden, :disabled, [aria-disabled=true], svg, option, script, style, .boot')) continue;
        const s = getComputedStyle(e), under = behind(e), text = over(rgba(s.color), under);
        const [hi, lo] = [light(text), light(under)].sort((x, y) => y - x);
        const ratio = (hi + .05) / (lo + .05), large = parseFloat(s.fontSize) >= 24 || parseFloat(s.fontSize) >= 18.66 && +s.fontWeight >= 700;
        if (ratio < (large ? 3 : 4.5)) poor.set(`${e.tagName.toLowerCase()}.${e.className} ${ratio.toFixed(2)}`, n.textContent.trim().slice(0, 24));
    }
    // A road is drawn beside words, never through them.
    const crossed = new Set();
    for (const [road, words] of [['.signin-brand .case-route-edge', '.signin-brand > .brand, .signin-headline'], ['.waiting-road .case-route-edge', '.waiting-lead-text > *']]) {
        const path = document.querySelector(road);
        if (!path || !shown(path)) continue;
        const place = path.getScreenCTM(), length = path.getTotalLength(), half = parseFloat(getComputedStyle(path).strokeWidth) / 2 * Math.max(place.a, place.d);
        const boxes = [...document.querySelectorAll(words)].filter(shown).flatMap(e => { const range = document.createRange(); range.selectNodeContents(e); return [...range.getClientRects()].map(box => [e.className, box]); });
        for (let at = 0; at <= length; at += 4) {
            const p = path.getPointAtLength(at).matrixTransform(place);
            for (const [name, box] of boxes) if (Math.hypot(Math.max(box.left - p.x, 0, p.x - box.right), Math.max(box.top - p.y, 0, p.y - box.bottom)) < half) crossed.add(name);
        }
    }
    const ids = [...document.querySelectorAll('[id]')].map(e => e.id);
    return {
        h1: [...document.querySelectorAll('h1')].filter(shown).map(x => x.textContent.trim()), overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
        unnamed: controls.filter(e => !name(e)).map(e => e.outerHTML.slice(0, 80)),
        small: controls.filter(e => { const r = (e.closest('label') ?? e).getBoundingClientRect(); return (r.height < 24 || r.width < 24) && !e.closest('p, li, td, dd'); }).map(e => e.outerHTML.slice(0, 80)),
        crashed: shown(document.getElementById('blazor-error-ui') ?? document.head),
        crossed: [...crossed], contrast: [...poor].slice(0, 12), duplicates: [...new Set(ids.filter((x, i) => ids.indexOf(x) !== i))],
    };
}

async function capture() {
    const out = env.IC_REVIEW_OUT;
    assert.ok(out, 'IC_REVIEW_OUT is required');
    const roles = list(env.IC_REFRESH_ROLES, Object.keys(pages).join(','));
    const groups = list(env.IC_REFRESH_GROUPS), only = list(env.IC_REFRESH_PAGES);
    const themes = list(env.IC_REFRESH_THEMES, 'light'), widths = list(env.IC_REFRESH_WIDTHS, '390,1440').map(Number);
    const work = [];
    for (const role of roles) for (const theme of themes) for (const width of widths)
        for (const [group, slug, address, step, before, options] of pages[role])
            if ((!groups || groups.includes(group)) && (!only || only.includes(slug))) work.push({ role, theme, width, group, slug, address, step, before, ...options });
    const results = [];
    const browser = await chromium.launch();
    const worker = async () => {
        for (let job; (job = work.shift());) {
            const { role, theme, width, group, slug, address, step, before, hold } = job;
            const file = path.join(states, `${role}.json`);
            const context = await browser.newContext({ viewport: { width, height: width < 768 ? 844 : 1000 }, locale: 'fa-IR',
                storageState: role !== 'anonymous' && existsSync(file) ? file : undefined, reducedMotion: 'reduce' });
            await context.addInitScript(value => { try { localStorage.setItem('ic-theme', value); } catch { } }, theme);
            await context.addInitScript(nameless);
            const page = await context.newPage();
            page.setDefaultTimeout(12000);
            const errors = [];
            page.on('pageerror', e => errors.push(e.message.slice(0, 160)));
            page.on('console', m => { if (m.type() === 'error' && /Content Security|Refused/i.test(m.text())) errors.push(m.text().slice(0, 160)); });
            track(page);
            const result = { role, group, slug, theme, width };
            try {
                await before?.(page);
                await page.goto(app + address, { waitUntil: hold ? 'commit' : 'load' });
                if (hold) { await page.locator(hold + ':visible').first().waitFor(); await page.waitForTimeout(500); }
                else await settled(page);
                if (step) { await step(page); await settled(page); }
                // Colours are read when they have stopped changing; what never stops is left out.
                await page.evaluate(() => Promise.all(document.getAnimations().filter(x => x.effect.getComputedTiming().iterations !== Infinity).map(x => x.finished.catch(() => { }))));
                Object.assign(result, await page.evaluate(audit), { path: new URL(page.url()).pathname });
                const target = path.join(out, role, `${slug}-${width}${theme === 'dark' ? '-dark' : ''}.png`);
                mkdirSync(path.dirname(target), { recursive: true });
                if (!slug.startsWith('dialog-')) await page.evaluate(() => scrollTo(0, 0)); // A step may have scrolled; the bars that stick belong at the top.
                await page.screenshot({ path: target, fullPage: !slug.startsWith('dialog-') });
            } catch (error) { result.failed = error.message.split('\n')[0].slice(0, 200); }
            result.errors = errors;
            results.push(result);
            await context.close();
        }
    };
    try { await Promise.all(Array.from({ length: Number(env.IC_REFRESH_WORKERS ?? 6) }, worker)); }
    finally { await browser.close(); }
    results.sort((x, y) => (x.role + x.slug + x.width + x.theme).localeCompare(y.role + y.slug + y.width + y.theme));
    mkdirSync(out, { recursive: true });
    writeFileSync(path.join(out, env.IC_REFRESH_RESULT ?? 'results.json'), JSON.stringify(results, null, 1));
    let bad = 0;
    for (const r of results) {
        const notes = [r.failed && `FAILED ${r.failed}`, r.overflow > 0 && `overflow ${r.overflow}`, r.h1?.length !== 1 && !r.failed && `h1 ${r.h1?.length}`,
            r.crashed && r.slug !== 'fatal-error' && 'the application stopped',
            r.crossed?.length && `road over ${r.crossed}`,
            r.unnamed?.length && `unnamed ${r.unnamed[0]}`, r.small?.length && `small ${r.small.length} ${r.small[0]}`, r.contrast?.length && `contrast ${JSON.stringify(r.contrast.slice(0, 3))}`,
            r.duplicates?.length && `duplicate ${r.duplicates}`, r.errors.length && `errors ${r.errors[0]}`].filter(Boolean);
        if (notes.length) { bad++; console.log(`${r.role}/${r.slug} ${r.width} ${r.theme}: ${notes.join(' | ')}`); }
    }
    console.log(`${results.length} views, ${bad} with notes`);
}

await (env.IC_REFRESH_TASK === 'signin' ? signIn() : capture());
