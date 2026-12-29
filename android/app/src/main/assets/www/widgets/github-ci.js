import { LOCALE, ago, api, h, t, toast } from '../main.js';
import { W } from '../registry.js';
import { every } from './helpers.js';

function rank(state) {
  if (['failure', 'timed_out', 'action_required', 'startup_failure'].includes(state)) return 0;
  if (['in_progress', 'waiting', 'pending', 'queued', 'requested'].includes(state)) return 1;
  return state === 'success' ? 3 : 2;
}

W['github-ci'] = {
  needs: ['tick'],
  create(box, { o }) {
    const ru = LOCALE.startsWith('ru');
    let activity = o.mode === 'activity', feed, offline = false;
    const overview = h('button', '', 'Overview'), history = h('button', '', 'Activity');
    const filter = h('input', 'ci-filter');
    filter.placeholder = ru ? 'Репозиторий или ветка' : 'Repository or branch';
    filter.setAttribute('aria-label', filter.placeholder);
    const summary = h('div', 'ci-summary'), list = h('div', 'ci-list');
    box.append(h('div', 'w-title', 'GitHub CI'), h('div', 'ci-tabs', overview, history), filter, summary, list);

    function render() {
      overview.setAttribute('aria-pressed', String(!activity));
      history.setAttribute('aria-pressed', String(activity));
      const query = filter.value.trim().toLowerCase();
      const runs = feed?.runs || [];
      const seen = new Set();
      const visible = activity ? runs.slice(0, 100) : runs.filter(r => {
        const key = r.repo + '/' + r.workflow;
        if (seen.has(key)) return false;
        seen.add(key);
        return true;
      }).sort((a, b) => rank(a.state) - rank(b.state));
      const rows = visible.filter(r => (r.repo + ' ' + r.branch).toLowerCase().includes(query));
      const counts = [0, 0, 0, 0];
      for (const r of rows) counts[rank(r.state)]++;
      let message = '';
      if (offline || feed?.state === 'failed') message = t('w.unavailable');
      else if (feed?.state === 'signedOut') message = ru ? 'На ПК выполните gh auth login' : 'Run gh auth login on the PC';
      else if (feed?.state === 'loading' || !feed) message = t('w.loading');
      else if (feed.unreadable) message = (ru ? 'Недоступно репозиториев: ' : 'Unavailable repos: ') + feed.unreadable;
      summary.textContent = message || (rows.length ? '✓ ' + counts[3] + '     ✕ ' + counts[0] + '     ◷ ' + counts[1] + '     – ' + counts[2] : ru ? 'Нет запусков' : 'No runs');
      const scroll = list.scrollTop;
      list.replaceChildren(...rows.map(r => {
        const status = h('span', 'ci-state', ['✕ ', '◷ ', '– ', '✓ '][rank(r.state)] + r.state.replace(/_/g, ' '));
        status.dataset.rank = rank(r.state);
        const row = h('a', 'ci-row', h('div', 'gs-head', h('strong', 'gs-name', r.repo), status),
          h('div', 'gs-head', h('span', 'gs-name', [r.name, r.branch].filter(Boolean).join(' · ')), ago(r.created)));
        row.href = 'https://github.com/' + r.repo + '/actions/runs/' + r.id;
        row.target = '_blank';
        row.rel = 'noopener noreferrer';
        return row;
      }));
      list.scrollTop = scroll;
    }
    overview.onclick = () => { activity = false; list.scrollTop = 0; render(); };
    history.onclick = () => { activity = true; list.scrollTop = 0; render(); };
    filter.oninput = () => { list.scrollTop = 0; render(); };
    const tick = every(15000, async () => {
      try {
        const next = await api('/github-ci', 'GET', 8000);
        if (feed?.state === 'ok' && next.state === 'ok') {
          const previous = new Map(feed.runs.map(r => [r.id, r.state]));
          const failed = next.runs.find(r => rank(r.state) === 0 && previous.get(r.id) !== r.state &&
            (previous.has(r.id) || r.created > (feed.runs[0]?.created || 0)));
          if (failed) toast(failed.repo + ' · ' + failed.name, 'error', 'GitHub CI');
        }
        feed = next;
        offline = false;
      } catch { offline = true; }
      render();
    });
    render();
    return { update: tick };
  },
};
