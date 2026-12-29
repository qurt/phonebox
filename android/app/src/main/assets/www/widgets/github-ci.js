import { LOCALE, ago, api, h, idle, nightOn, t, toast } from '../main.js';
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
    const jobs = o.mode === 'jobs', overview = !jobs && o.mode !== 'activity';
    const labels = ru ? {
      success: 'Успех', failure: 'Ошибка', in_progress: 'В работе', queued: 'В очереди',
      waiting: 'Ожидание', cancelled: 'Отменено', skipped: 'Пропущено', timed_out: 'Тайм-аут',
      pending: 'Ожидание', action_required: 'Нужно действие', startup_failure: 'Ошибка запуска',
    } : {};
    let feed, offline = false;
    const notice = h('span', 'w-sum');
    const list = h('div', 's-list s-rows');
    box.append(h('div', 'w-head', h('span', 's-label', 'GitHub CI'), notice), list);

    function render() {
      const runs = feed?.runs || [];
      const seen = new Set();
      const rows = !overview ? (jobs ? feed?.jobs || [] : runs).slice(0, 10) : runs.filter(r => {
        const key = r.repo + '/' + r.workflow;
        if (seen.has(key)) return false;
        seen.add(key);
        return true;
      }).sort((a, b) => rank(a.state) - rank(b.state));
      let message = '';
      if (offline || feed?.state === 'failed') message = t('w.unavailable');
      else if (feed?.state === 'signedOut') message = ru ? 'На ПК выполните gh auth login' : 'Run gh auth login on the PC';
      else if (!feed || feed.state === 'loading' || (jobs && !feed.jobs)) message = t('w.loading');
      else if (feed.unreadable) message = (ru ? 'Недоступно репозиториев: ' : 'Unavailable repos: ') + feed.unreadable;
      else if (jobs && feed.unreadableJobs) message = ru ? 'Часть заданий недоступна' : 'Some jobs unavailable';
      notice.textContent = rows.length ? message : '';
      if (!rows.length) {
        list.replaceChildren(h('div', 'empty', message || (ru ? 'Нет записей' : 'No entries')));
        return;
      }
      const scroll = list.scrollTop;
      list.replaceChildren(...rows.map(r => {
        const status = labels[r.state] || r.state.replace(/_/g, ' ');
        const detail = [overview ? r.name : r.repo, r.branch, !overview && r.number && '#' + r.number].filter(Boolean).join(' · ');
        const row = h('a', 'sess ' + ['waiting', 'busy', 'unknown', 'completed'][rank(r.state)],
          h('span', 'st'), h('span', 'sess-main',
            h('span', 'nm', overview ? r.repo : r.name),
            h('span', 'sess-meta', h('span', 'ci-detail', detail), ' · ' + status)),
          h('span', 'ds', ago(r.created)));
        row.href = 'https://github.com/' + r.repo + '/actions/runs/' + r.id + (r.jobId ? '/job/' + r.jobId : '');
        row.target = '_blank';
        row.rel = 'noopener noreferrer';
        return row;
      }));
      list.scrollTop = scroll;
    }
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
    return { update() { if (!idle() && !nightOn) tick(); } };
  },
};
