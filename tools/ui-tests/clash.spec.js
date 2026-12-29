const { test, expect } = require('@playwright/test');

test('Clash shows selected groups, TUN and mode, then clears offline data', async ({ page }) => {
  await page.addInitScript(() => {
    if (location.pathname.startsWith('/settings')) return;
    window.clash = { online: true, tun: true, mode: 'rule',
      groups: [{ name: 'A', now: 'One' }, { name: 'B', now: 'Two' }, { name: 'C', now: 'Three' }] };
    let real = window.fetch.bind(window);
    const mine = (url, init) => /\/api\/clash(\?|$)/.test(String(url?.url || url))
      ? Promise.resolve(Response.json(window.clash)) : real(url, init);
    Object.defineProperty(window, 'fetch', { configurable: true, get: () => mine, set: f => { real = f; } });
  });
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, display: { language: 'en' }, rules: [], shortcuts: [],
      pages: [{ id: 'one', title: 'One', widgets: [{ id: 'cv', type: 'clash', x: 0, y: 0,
        w: 6, h: 1, options: { group1: 'C', group3: '-' } }] }],
    }));
  });
  await page.goto('/panel/');
  const box = page.locator('.w-clash');
  await expect(box.locator('.cv-row b')).toHaveText(['Three', 'One']);
  await expect(box.getByRole('img', { name: 'TUN ON' })).toBeVisible();
  for (const [width, height, label] of [[600, 100, 'Rule'], [400, 100, 'RULE'], [400, 200, 'Rule']]) {
    await box.evaluate((e, [w, h]) => { e.style.width = w + 'px'; e.style.height = h + 'px'; }, [width, height]);
    await expect(box.locator('.cv-head span:visible')).toHaveText(label);
    await expect(box.locator('.cv-brand')).toBeVisible({ visible: height === 200 });
  }
  await page.evaluate(() => { window.clash = { online: false }; });
  await expect(box.locator('.empty')).toBeVisible({ timeout: 7000 });
  await expect(box.locator('.cv-row')).toHaveCount(0);
  await page.goto('/settings/');
  await page.waitForFunction(() => cfg && cfg.pages);
  await page.evaluate(() => {
    const real = window.fetch;
    window.fetch = (url, init) => url === '/api/clash'
      ? Promise.resolve(Response.json({ online: true, groups: [{ name: 'C' }] })) : real(url, init);
    const p = curPage();
    p.widgets.push({ id: 'cv2', type: 'clash', x: 0, y: 1, w: 4, h: 2, options: {} });
    selWidget = p.widgets.length - 1;
    renderInspector();
  });
  await expect(page.locator('#inspector select').filter({ has: page.locator('option[value="C"]') })).toHaveCount(3);
});
