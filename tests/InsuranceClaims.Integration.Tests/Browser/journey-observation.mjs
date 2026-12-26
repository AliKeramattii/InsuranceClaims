const knownPaths = new Set([
    '/', '/sign-in', '/not-found', '/setup/runtime', '/cases', '/cases/new', '/cases/review', '/cases/:id',
    '/b/test-a/sign-in', '/b/test-b/sign-in', '/brands/test-a.svg', '/brands/test-b.svg',
    '/api/auth/session', '/api/auth/antiforgery', '/api/auth/staff/sign-in', '/api/auth/staff/otp', '/api/auth/sign-out',
    '/api/cases', '/api/cases/summary', '/api/members', '/api/cases/:id', '/api/cases/:id/accident-facts',
    '/api/cases/:id/register', '/api/cases/:id/attachments', '/api/cases/:id/attachments/:id/content',
    '/assessments', '/assessments/:id', '/api/cases/:id/assessment', '/api/cases/:id/assessment/status', '/api/cases/:id/assessment-offers',
    '/api/assessment-offers/mine', '/api/assessment-offers/:id/accept', '/api/assignments/mine',
    '/api/assignments/:id/attachments', '/api/assignments/:id/report', '/api/assignments/:id/report/submit',
    '/api/assignments/:id/report/request-correction', '/api/assignments/:id/report/versions/2/approve',
]);
const identifier = /\b[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\b/gi;

function safeUrl(value, origin, mount) {
    if (!value || value === 'about:blank') return value ?? null;
    if (!URL.canParse(value)) return '[unrecognized URL]';
    const url = new URL(value);
    if (url.origin !== origin) return '[other origin]';

    const mounted = Boolean(mount && (url.pathname === mount || url.pathname.startsWith(mount + '/')));
    const prefix = mounted ? mount : '';
    const path = url.pathname.slice(prefix.length).replace(identifier, ':id');
    if (path.startsWith('/_framework/')) return origin + prefix + '/_framework/[runtime asset]';
    if (path.startsWith('/fonts/')) return origin + prefix + '/fonts/[font]';
    if (!knownPaths.has(path) && !(mounted && path === '')) return origin + prefix + '/[unrecognized path]';

    const query = url.searchParams.get('returnUrl') === '/cases' ? '?returnUrl=%2Fcases'
        : url.search ? '?[query omitted]' : '';
    return origin + prefix + path + query;
}

function category(message) {
    if (/content security policy|violates.*directive/i.test(message)) return 'content-security-policy';
    if (/failed to load resource|failed to fetch|net::err_/i.test(message)) return 'resource-or-network';
    if (/unhandled exception rendering component|microsoft\.aspnetcore\.components\.webassembly\.rendering/i.test(message)) {
        return 'blazor-rendering';
    }
    if (/webassembly|wasm|dotnet|blazor/i.test(message)) return 'blazor-or-webassembly';
    return 'other';
}

function append(events, entry, limit) {
    events.push(entry);
    if (events.length > limit) events.shift();
}

function methodOf(request) {
    const method = request.method();
    return ['GET', 'HEAD', 'POST', 'PUT', 'PATCH', 'DELETE', 'OPTIONS'].includes(method) ? method : '[other method]';
}

// Browser messages, request bodies, headers and query values can carry credentials.
// Keep only known routes and diagnostic categories. Attach before the first navigation.
export function observeJourney({ origin, mount, width, height }) {
    let page;
    let step = 'launch Chromium';
    let expectedUrl;
    let lastHttpCheck;
    let navigation = [];
    let http = [];
    let errors = [];
    let runtime;
    const started = performance.now();
    const describe = value => safeUrl(value, origin, mount);

    return {
        attach(current) {
            page = current;
            navigation = [];
            http = [];
            errors = [];
            runtime = { received: 0, failed: 0, verifierChanges: 0 };
            lastHttpCheck = undefined;
            const noteNavigation = (event, url) => {
                if (page === current) append(navigation, { event, url: describe(url) }, 12);
            };
            current.on('framenavigated', frame => {
                if (frame === current.mainFrame()) noteNavigation('url', frame.url());
            });
            current.on('domcontentloaded', () => noteNavigation('domcontentloaded', current.url()));
            current.on('load', () => noteNavigation('load', current.url()));
            current.on('response', response => {
                if (page !== current) return;
                const url = describe(response.url());
                if (url.endsWith('/_framework/[runtime asset]')) runtime.received++;
                if (response.status() >= 400 || response.request().resourceType() === 'document' || url.includes('/api/auth/')
                    || url.includes('/api/cases/:id') || url.includes('/api/assignment') || url.includes('/api/assessment-offers')) {
                    append(http, { method: methodOf(response.request()), url, status: response.status() }, 20);
                }
            });
            current.on('requestfailed', request => {
                if (page !== current) return;
                const text = request.failure()?.errorText;
                if (describe(request.url()).endsWith('/_framework/[runtime asset]')) runtime.failed++;
                if (text === 'net::ERR_CERT_VERIFIER_CHANGED') {
                    runtime.verifierChanges++;
                    runtime.firstChangeMs ??= Math.round(performance.now() - started);
                }
                const reason = /^net::ERR_[A-Z0-9_]{1,48}$/.test(text ?? '') ? text : 'request-failed';
                append(http, { method: methodOf(request), url: describe(request.url()), reason }, 20);
            });
            current.on('console', message => {
                if (page === current && message.type() === 'error') {
                    append(errors, { kind: 'console.error', category: category(message.text()),
                        url: describe(message.location().url) }, 8);
                }
            });
            current.on('pageerror', error => {
                if (page === current) append(errors, { kind: 'pageerror', category: category(error.message) }, 8);
            });
        },
        at(name, url = page?.url()) {
            step = name;
            expectedUrl = url;
        },
        checkHttp(check) {
            lastHttpCheck = check;
        },
        waitForURL(url) {
            expectedUrl = url;
            // The caller checks the interactive destination separately.
            return page.waitForURL(url, { waitUntil: 'commit' });
        },
        failure(error) {
            const location = /\b(ui-real|ui-assessment-sql|assessment-navigation)\.mjs:(\d+:\d+)\b/.exec(error.stack ?? '');
            const type = ['TimeoutError', 'AssertionError', 'TypeError'].includes(error.name) ? error.name : 'Error';
            return {
                step, width, height, mount: mount || '/', type, location: location?.slice(2).join(':'),
                expectedUrl: describe(expectedUrl), actualUrl: describe(page?.url()),
                urlMatches: expectedUrl === page?.url(),
                lastHttpCheck, navigation, http, errors, runtime,
            };
        },
    };
}
