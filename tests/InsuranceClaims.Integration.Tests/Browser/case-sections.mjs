// The tab that holds each section of a case. A section keeps its own #case-tab-<key> button inside the open tab.
const groups = {
    accident: 'accident', parties: 'accident', policies: 'accident', documents: 'documents', requests: 'documents',
    review: 'review', assessment: 'review', claims: 'claims', finance: 'claims',
};

export async function openSection(page, key) {
    const tab = page.locator('#case-tab-' + key);
    await page.locator('.route-tabs').waitFor({ state: 'visible' });
    if (groups[key]) await page.locator('#case-group-' + groups[key]).click();
    await tab.click();
    await page.locator(`#case-tab-${key}[aria-pressed="true"]`).waitFor({ state: 'visible' });
    return tab;
}
