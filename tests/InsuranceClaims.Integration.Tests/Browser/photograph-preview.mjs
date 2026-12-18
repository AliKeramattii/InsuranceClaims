import assert from 'node:assert/strict';

export async function verifyPhotographPreview(page, fileName, contentUrl) {
    const row = page.getByRole('row').filter({
        has: page.getByRole('cell', { name: fileName, exact: true }),
    });
    const button = row.getByRole('button', { name: 'پیش‌نمایش تصویر', exact: true });
    await button.waitFor();
    assert.equal(await page.inputValue('#file-input'), '', 'Upload must reset the file input');

    const [preview] = await Promise.all([
        page.waitForResponse(response => response.url() === contentUrl
            && response.request().method() === 'GET' && response.request().resourceType() === 'image'),
        button.click(),
    ]);
    assert.equal(preview.status(), 200, 'The uploaded photograph must be readable through the private content endpoint');
    assert.equal(preview.headers()['content-type'], 'image/png');
    await page.waitForFunction(({ fileName, contentUrl }) => {
        const image = document.querySelector('.case-photo img');
        return image?.alt === fileName && image.currentSrc === contentUrl && image.complete && image.naturalWidth > 0;
    }, { fileName, contentUrl });
}
