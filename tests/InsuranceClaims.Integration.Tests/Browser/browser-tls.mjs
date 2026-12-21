import assert from 'node:assert/strict';
import { appendFileSync } from 'node:fs';
import { basename, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const timeline = process.env.IC_BROWSER_TIMELINE;

export function mark(event) {
    if (!timeline) return;
    assert.equal(dirname(timeline), fileURLToPath(new URL('../browser-tls', import.meta.url)));
    assert.match(basename(timeline), /^\d{8}-\d{6}-\d{3}-[a-f0-9]{32}\.log$/);
    assert.match(event, /^[a-z0-9.=-]{1,96}$/);
    appendFileSync(timeline, Date.now() + ' ' + event + '\n');
}

// Only the public key of this loopback fixture. Never accept a list, a wildcard or an arbitrary resolver rule.
export function fixtureArgs(origin, pin, domain) {
    const endpoint = new URL(origin);
    assert.ok(endpoint.origin === origin && endpoint.protocol === 'https:' && endpoint.hostname === '127.0.0.1' && endpoint.port);
    assert.ok(typeof pin === 'string' && /^[A-Za-z0-9+/]{43}=$/.test(pin) && Buffer.from(pin, 'base64').toString('base64') === pin);
    const args = ['--no-proxy-server', '--ignore-certificate-errors-spki-list=' + pin];
    if (domain !== undefined) {
        assert.equal(domain, 'broker-a.claims.example.test');
        args.push('--host-resolver-rules=MAP ' + domain + ' 127.0.0.1');
    }
    return args;
}

export async function launchFixture(chromium, origin, pin, domain) {
    mark('chrome.start');
    const browser = await chromium.launch({
        executablePath: process.env.IC_TEST_CHROME || undefined,
        headless: true, args: fixtureArgs(origin, pin, domain),
    });
    mark('chrome.ready');
    browser.once('disconnected', () => mark('chrome.disconnected'));
    return browser;
}

export function observeRuntime(page) {
    const counts = { received: 0, failed: 0, verifierChanges: 0 };
    mark('page.created');
    const runtime = request => new URL(request.url()).pathname.includes('/_framework/');
    page.once('close', () => mark('page.closed'));
    page.on('request', request => {
        if (request.isNavigationRequest()) mark('navigation');
    });
    page.on('response', response => {
        if (response.request().isNavigationRequest()) mark('document.status=' + response.status());
        if (runtime(response.request()) && ++counts.received === 1) mark('runtime.first-response');
    });
    page.on('requestfailed', request => {
        if (!runtime(request)) return;
        if (++counts.failed === 1) mark('runtime.first-failure');
        if (request.failure()?.errorText === 'net::ERR_CERT_VERIFIER_CHANGED' &&
            ++counts.verifierChanges === 1) mark('runtime.verifier-changed');
    });
    page.once('close', () => mark('runtime.received=' + counts.received + '.failed=' + counts.failed + '.changed=' + counts.verifierChanges));
    return counts;
}
