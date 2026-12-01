// Handlers are attached here because the Content-Security-Policy blocks inline scripts.
document.addEventListener('change', e => { if (e.target.matches('[data-autosubmit]')) e.target.form.submit(); });
// Colour theme toggle (initial theme is set by theme.js in <head>).
document.addEventListener('click', e => {
  if (!e.target.closest('[data-theme-toggle]')) return;
  const next = document.documentElement.getAttribute('data-bs-theme') === 'dark' ? 'light' : 'dark';
  document.documentElement.setAttribute('data-bs-theme', next);
  try { localStorage.setItem('fe-theme', next); } catch (err) { /* storage blocked */ }
});
document.addEventListener('click', e => {
  if (e.target.closest('[data-print]')) window.print();
  const add = e.target.closest('[data-add-row]');
  if (add) {
    const template = document.getElementById(add.dataset.addRow);
    const body = document.getElementById(add.dataset.target);
    const index = body.children.length;
    const fragment = template.content.cloneNode(true);
    fragment.querySelectorAll('[name]').forEach(el => el.name = el.name.replace('__i__', index));
    body.appendChild(fragment);
  }
});
// Stops a double click from submitting twice; the server also checks a request key.
document.addEventListener('submit', e => {
  const form = e.target;
  if (form.dataset.confirm && !window.confirm(form.dataset.confirm)) { e.preventDefault(); return; }
  if (form.method === 'post') setTimeout(() => form.querySelectorAll('button').forEach(b => b.disabled = true), 0);
});
