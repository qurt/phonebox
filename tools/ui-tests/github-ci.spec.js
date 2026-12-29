const { test, expect } = require('@playwright/test');

async function open(page, mode) {
  await page.goto('/panel/');
  await page.evaluate((mode) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { language: 'en' },
      pages: [{ id: 'one', title: 'One', widgets: [
        { id: 'ci', type: 'github-ci', x: 0, y: 0, w: 6, h: 6, options: { mode } },
      ] }],
    }));
  }, mode);
  await page.reload();
  const box = page.locator('.w-github-ci');
  await expect(box.locator('.w-head')).toHaveText('GitHub CI');
  await expect(box.locator('button,input')).toHaveCount(0);
  return box.locator('.s-rows .sess');
}

test('Overview defaults to one row per workflow, failures first', async ({ page }) => {
  const rows = await open(page);
  await expect(rows.locator('.nm')).toHaveText(['demo/api', 'demo/web', 'demo/api']);
  await expect(rows.locator('.sess-meta')).toHaveText(['Deploy · main · failure', 'Build · main · in progress', 'Build · main · success']);
});

for (const mode of ['activity', 'jobs']) {
  test(mode + ' shows ten entries with direct links', async ({ page }) => {
    const rows = await open(page, mode);
    await expect(rows).toHaveCount(10);
    await expect(rows.first().locator('.nm')).toHaveText(mode === 'jobs' ? 'android' : 'Build');
    await expect(rows.first().locator('.sess-meta')).toHaveText('demo/api · main · #42 · success');
    await expect(rows.first()).toHaveAttribute('href', 'https://github.com/demo/api/actions/runs/100' + (mode === 'jobs' ? '/job/1000' : ''));
  });
}
