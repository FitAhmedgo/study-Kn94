const $ = (s) => document.querySelector(s);
// textContent بس، عشان مفيش XSS
$('form').addEventListener('submit', async (e) => {
  e.preventDefault();
  const body = new FormData(e.target);
  const say = (t) => { $('#status').textContent = t; };
  $('button').disabled = true;
  $('#links').hidden = true;
  say('برفع الملف');
  try {
    const res = await fetch('/api/jobs', { method: 'POST', body });
    const { id, error } = await res.json();
    if (!res.ok) return say(error);
    let misses = 0;
    while (true) {
      await new Promise((r) => setTimeout(r, 3000));
      let s;
      try { s = await (await fetch(`/api/jobs/${id}`)).json(); misses = 0; }
      catch (err) { if (++misses > 10) throw err; continue; }
      if (s.status === 'working') { say(`${s.progress}. سيب الصفحة مفتوحة.`); continue; }
      if (s.status !== 'done') return say(s.error);
      for (const d of ['a', 'b']) $(`#${d}`).href = `/api/jobs/${id}?design=${d}`;
      $('#links').hidden = false;
      return say('الملف جاهز.');
    }
  } catch { say('الاتصال اتقطع. جرّب تاني.'); }
  finally { $('button').disabled = false; }
});
