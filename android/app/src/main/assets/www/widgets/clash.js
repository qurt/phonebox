import { LOCALE, api, curPage, h, pages, t } from '../main.js';
import { W } from '../registry.js';
import { every } from './helpers.js';

function selection(groups, options) {
  const slots = [options.group1, options.group2, options.group3];
  const free = groups.filter(g => !slots.includes(g.name));
  return slots.map(name => name === '-' ? null : name
    ? groups.find(g => g.name === name) || { name, now: '—' }
    : free.shift()).filter(Boolean);
}

function shield(on) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
  svg.setAttribute('viewBox', '0 0 32 32');
  svg.setAttribute('role', 'img');
  svg.setAttribute('aria-label', on ? 'TUN ON' : 'TUN OFF');
  const path = document.createElementNS(svg.namespaceURI, 'path');
  path.setAttribute('d', 'M16 3 28 7v8c0 7-5 11-12 14-7-3-12-7-12-14V7Z ' +
    (on ? 'M10 15l4 4 8-8' : 'M11 16h10'));
  svg.append(path);
  return svg;
}

W.clash = {
  icon: '🛡️', needs: ['tick'],
  create(box, { o, page }) {
    let last, disposed = false;
    box.replaceChildren(h('div', 'empty', t('w.loading')));
    const update = every(2500, async () => {
      if (disposed || document.hidden || !box.clientWidth || pages[curPage] !== page ||
          document.body.classList.contains('night') || box.closest('.stack-item:not(.active)')) return;
      const data = await api('/clash', 'GET', 2400).catch(() => null);
      const key = JSON.stringify(data);
      if (disposed || key === last) return;
      last = key;
      if (!data?.online) {
        box.replaceChildren(h('div', 'empty', 'Clash · ' + t('w.unavailable')));
        return;
      }
      const mode = data.mode === 'rule' && LOCALE.startsWith('ru') ? 'По правилам' :
        data.mode.charAt(0).toUpperCase() + data.mode.slice(1);
      const header = h('div', 'cv-head', shield(data.tun), h('b', 'cv-brand', 'Clash'),
        h('span', 'cv-long', mode), h('span', 'cv-short', data.mode.toUpperCase()));
      const rows = selection(data.groups, o).map(g => h('div', 'cv-row',
        h('span', null, g.name), h('b', null, g.now || '—')));
      const panel = h('div', 'cv-panel', header, rows.length ? h('div', 'cv-rows', rows) : null);
      panel.dataset.mode = data.mode;
      box.replaceChildren(panel);
    });
    return { update, destroy() { disposed = true; } };
  },
};
