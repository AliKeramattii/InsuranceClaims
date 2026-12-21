import assert from 'node:assert/strict';
import { chromium } from 'playwright';
import { fixtureArgs, launchFixture, mark, observeRuntime } from './browser-tls.mjs';

const [origin, pin, mount, peer] = process.argv.slice(2);
const root = origin + mount;
assert.throws(() => fixtureArgs(origin, pin + ',' + pin));
assert.throws(() => fixtureArgs('https://example.test:443', pin));
assert.throws(() => fixtureArgs(origin, pin, '*'));
assert.throws(() => fixtureArgs(origin.replace('https:', 'http:'), pin));
const browser = await launchFixture(chromium, origin, pin);
try {
    const context = await browser.newContext({ viewport: { width: 360, height: 800 } });
    const page = await context.newPage();
    const counts = observeRuntime(page);
    const network = await context.newCDPSession(page);
    await network.send('Network.enable');
    let protocol;
    network.on('Network.responseReceived', ({ response }) => {
        if (!protocol && response.url.includes('/_framework/')) {
            protocol = response.protocol;
            mark(protocol === 'h2' ? 'protocol.h2' : protocol === 'http/1.1' ? 'protocol.h1' : 'protocol.other');
        }
    });
    // The assessment fixture opens three isolated contexts before the first case.
    // No account or credentials are used in this cold-start check.
    for (const actor of [context, await browser.newContext(), await browser.newContext()]) {
        const session = actor === context ? page : await actor.newPage();
        assert.equal((await session.goto(root + '/api/auth/session', { waitUntil: 'commit' })).status(), 401);
        mark('session.checked');
    }
    let errors = 0;
    page.on('pageerror', () => errors++);
    try {
        const shell = await page.goto(root + '/cases', { waitUntil: 'commit' });
        assert.equal(shell.status(), 200);
        mark('shell.ok');
        await page.locator('#credentials-form').waitFor({ state: 'visible' });
        assert.equal(page.url(), root + '/sign-in?returnUrl=%2Fcases');
        assert.equal(await page.locator('#blazor-error-ui').isVisible(), false);
        assert.equal(protocol, 'http/1.1');
        assert.ok(counts.received > 0);
        assert.equal(counts.failed, 0);
        assert.equal(errors, 0);
        mark('runtime.ready');
    } finally {
        mark('page.errors=' + errors);
        await network.detach();
    }
    const negative = await context.newPage();
    await assert.rejects(negative.goto(peer + '/api/auth/session'), /net::ERR_CERT_AUTHORITY_INVALID/);
    mark('wrong-key.rejected');
    await context.close();
} finally {
    await browser.close();
}
