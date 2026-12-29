const { test, expect } = require('@playwright/test');

test('CI defaults to latest per repository and workflow, with recent runs in Activity', async ({ page }) => {
  await page.goto('/panel/');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { language: 'en' },
      pages: [{ id: 'one', title: 'One', widgets: [
        { id: 'ci', type: 'github-ci', x: 0, y: 0, w: 6, h: 6, options: {} },
      ] }],
    }));
  });
  await page.reload();
  const states = page.locator('.ci-state');
  await expect(states).toHaveText(['✕ failure', '◷ in progress', '✓ success']);
  await page.locator('.ci-tabs button').last().click();
  await expect(states).toHaveText(['✓ success', '✕ failure', '◷ in progress', '– cancelled']);
  await page.locator('.ci-filter').fill('web');
  await expect(states).toHaveText(['◷ in progress']);
  await expect(page.locator('.ci-row')).toHaveAttribute('href', 'https://github.com/demo/web/actions/runs/98');
});
