(() => {
  const root = document.getElementById('billing');
  const $ = id => document.getElementById(id);
  const token = root.querySelector('input[name="__RequestVerificationToken"]').value;
  const held = root.dataset.held ? JSON.parse(root.dataset.held) : null;
  const lines = [];
  let farmerId = null;

  // Money is worked in whole paise so the screen total matches the server exactly.
  const linePaise = l => Math.floor((Math.round(l.quantity * 1000) * Math.round(l.unitPrice * 100) + 500) / 1000) - Math.round((l.discount || 0) * 100);
  const totalPaise = () => lines.reduce((sum, l) => sum + linePaise(l), 0);
  const paidPaise = () => [...document.querySelectorAll('.pay')].reduce((s, i) => s + Math.round((+i.value || 0) * 100), 0);
  const money = p => (p / 100).toLocaleString('en-IN', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

  function el(tag, attrs = {}, ...children) {
    const node = document.createElement(tag);
    for (const [k, v] of Object.entries(attrs)) k.startsWith('on') ? node.addEventListener(k.slice(2), v) : node.setAttribute(k, v);
    node.append(...children);   // strings are added as text, never as HTML
    return node;
  }
  function showError(message) {
    $('billError').textContent = message || '';
    $('billError').classList.toggle('d-none', !message);
  }
  async function getJson(url) {
    const response = await fetch(url, { headers: { Accept: 'application/json' } });
    const type = response.headers.get('content-type') || '';
    if (!type.includes('json')) throw new Error('Your session may have ended. Reload and sign in.');
    const data = await response.json();
    if (!response.ok) throw new Error(data.error || 'Request failed.');
    return data;
  }
  async function send(url, body) {
    const response = await fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json', RequestVerificationToken: token }, body: JSON.stringify(body) });
    const type = response.headers.get('content-type') || '';
    if (!type.includes('json')) throw new Error('No clear reply from the server. Check "Bills and returns" before trying again.');
    const data = await response.json();
    if (!response.ok) throw new Error(data.error || 'Request failed.');
    return data;
  }

  function search(inputId, resultsId, minimum, url, label, choose) {
    const input = $(inputId), results = $(resultsId);
    let latest = [], sequence = 0;
    async function run() {
      const q = input.value.trim(), mine = ++sequence;
      if (q.length < minimum) { latest = []; results.replaceChildren(); return false; }
      const found = await getJson(url + encodeURIComponent(q));
      if (mine !== sequence) return false;
      latest = found;
      results.replaceChildren(...found.map(item => el('button', { type: 'button', class: 'list-group-item list-group-item-action', onclick: () => pick(item) }, label(item))));
      return true;
    }
    async function pick(item) {
      sequence++; latest = []; results.replaceChildren(); input.value = '';
      try { showError(); await choose(item); } catch (e) { showError(e.message); }
    }
    let timer;
    input.addEventListener('input', () => { latest = []; clearTimeout(timer); timer = setTimeout(() => run().catch(e => showError(e.message)), 200); });
    input.addEventListener('keydown', async e => {
      if (e.key !== 'Enter') return;
      e.preventDefault(); clearTimeout(timer);
      // A barcode scanner types fast and presses Enter before the delayed search has run.
      try { if (latest.length === 0) await run(); if (latest.length) await pick(latest[0]); } catch (err) { showError(err.message); }
    });
  }

  async function addProduct(productId, saved) {
    const info = await getJson('/api/lookup/sell/' + productId);
    if (!info.batches.length) throw new Error(info.name + ': no sellable stock.');
    const batch = saved ? info.batches.find(b => b.batchId === saved.batchId && b.godownId === saved.godownId) : info.batches[0];
    if (!batch) throw new Error(info.name + ': the held batch is no longer sellable.');
    const unit = saved ? (info.units.find(u => u.name === saved.unitName) || info.units[0]) : info.units[0];
    const line = { info, batch, unit, quantity: saved ? saved.quantity : 1, unitPrice: 0, discount: saved ? saved.discount : 0 };
    line.unitPrice = saved ? saved.unitPrice : unitPrice(batch, unit);
    lines.push(line);
    render();
  }
  const unitPrice = (batch, unit) => Math.floor(Math.round(batch.price * 100) / unit.perBase + 1e-9) / 100;

  function render() {
    $('lines').replaceChildren(...lines.map((line, index) => {
      const amount = el('td', { class: 'num' }, money(linePaise(line)));
      const field = (key, step) => {
        const input = el('input', { type: 'number', min: '0', step, class: 'form-control qty', value: line[key], 'aria-label': key });
        input.addEventListener('input', () => { line[key] = +input.value || 0; amount.textContent = money(linePaise(line)); totals(); });
        input.addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); $('productSearch').focus(); } });
        return input;
      };
      const select = (items, selected, text, onPick) => {
        const s = el('select', { class: 'form-select' }, ...items.map((item, i) => el('option', { value: i }, text(item))));
        s.value = items.indexOf(selected);
        s.addEventListener('change', () => { onPick(items[+s.value]); line.unitPrice = unitPrice(line.batch, line.unit); render(); });
        return s;
      };
      const batches = select(line.info.batches, line.batch, b => `${b.batchNo}${b.expiry ? ' exp ' + b.expiry : ''} (${b.available})`, b => line.batch = b);
      const units = select(line.info.units, line.unit, u => u.name, u => line.unit = u);
      const name = el('td', {}, line.info.name, ...(line.info.subsidised ? [el('span', { class: 'badge text-bg-info ms-1' }, 'Subsidised')] : []));
      return el('tr', {}, name, el('td', {}, batches), el('td', {}, units), el('td', {}, field('quantity', '0.001')),
        el('td', {}, field('unitPrice', '0.01')), el('td', {}, field('discount', '0.01')), amount,
        el('td', {}, el('button', { type: 'button', class: 'btn btn-sm btn-outline-danger', onclick: () => { lines.splice(index, 1); render(); } }, 'Remove')));
    }));
    $('posCard').classList.toggle('d-none', !lines.some(l => l.info.subsidised));
    totals();
  }
  function totals() {
    $('total').textContent = money(totalPaise());
    const left = totalPaise() - paidPaise();
    $('balance').textContent = left === 0 ? 'Payments match the total.' : (left > 0 ? 'Still to pay: ' : 'Paid too much: ') + money(Math.abs(left));
  }

  async function chooseFarmer(id) {
    const f = await getJson('/api/lookup/farmers/' + id);
    farmerId = f.id;
    $('buyerName').value = f.name; $('buyerName').disabled = true; $('buyerMobile').disabled = true;
    $('farmerInfo').replaceChildren(el('strong', {}, `${f.name}, ${f.village}`),
      el('div', {}, `Balance ${money(Math.round(f.balance * 100))} / limit ${money(Math.round(f.creditLimit * 100))}`),
      ...(f.overdue > 0 ? [el('div', { class: 'text-danger' }, `Overdue ${money(Math.round(f.overdue * 100))}`)] : []),
      el('button', { type: 'button', class: 'btn btn-sm btn-link p-0', onclick: () => { farmerId = null; $('farmerInfo').textContent = 'Walk-in customer'; $('buyerName').value = ''; $('buyerName').disabled = false; $('buyerMobile').disabled = false; $('bookings').replaceChildren(); } }, 'Clear farmer'));
    $('bookings').replaceChildren(...f.bookings.map(b => el('option', { value: b.bookingRef }, 'expires ' + b.expires)));
  }

  function request() {
    const subsidised = lines.some(l => l.info.subsidised);
    const value = id => ($(id) && $(id).value.trim()) || null;
    return {
      shopId: +root.dataset.shop, idempotencyKey: root.dataset.key, farmerId,
      buyerName: $('buyerName').value.trim(), buyerMobile: value('buyerMobile'),
      lines: lines.map(l => ({ productId: l.info.id, batchId: l.batch.batchId, godownId: l.batch.godownId, unitName: l.unit.name, quantity: l.quantity, unitPrice: l.unitPrice, discount: l.discount || 0 })),
      payments: [...document.querySelectorAll('.pay')].filter(i => +i.value > 0).map(i => ({ mode: +i.dataset.mode, amount: +i.value, reference: ['2', '3', '4'].includes(i.dataset.mode) ? value('payRef') : null })),
      posReference: subsidised ? value('posReference') : null, posTransactionDate: subsidised ? value('posDate') : null,
      bookingRef: subsidised ? value('bookingRef') : null, dueDate: value('dueDate'), invoiceDate: value('invoiceDate'),
      overrideReason: value('overrideReason'), approvalId: root.dataset.approval ? +root.dataset.approval : null,
      heldBillId: held ? held.heldBillId : null
    };
  }

  let busy = false;
  async function guarded(action) {
    if (busy) return;
    busy = true; $('postBill').disabled = $('holdBill').disabled = true; showError();
    try { await action(); }
    catch (e) { showError(e.message); busy = false; $('postBill').disabled = $('holdBill').disabled = false; }
  }
  // The same request key is sent on every retry, so a repeated submit cannot create a second bill.
  const post = () => guarded(async () => { const r = await send('/Sales/Post', request()); location.href = '/Sales/Details/' + r.id; });
  const hold = () => guarded(async () => {
    const type = $('approvalType').value;
    await send('/Sales/Hold', { bill: request(), label: $('holdLabel').value, approvalType: type ? +type : null, reason: $('approvalReason').value });
    location.href = '/Sales/New';
  });

  search('productSearch', 'productResults', 1, '/api/lookup/products?q=', p => `${p.name} (${p.code})`, async p => { await addProduct(p.id); $('productSearch').focus(); });
  search('farmerSearch', 'farmerResults', 2, '/api/lookup/farmers?q=', f => `${f.name}, ${f.village} - ${f.mobile}`, f => chooseFarmer(f.id));
  document.querySelectorAll('.pay').forEach(i => i.addEventListener('input', totals));
  document.querySelectorAll('.fill').forEach(b => b.addEventListener('click', () => {
    const input = document.querySelector(`.pay[data-mode="${b.dataset.mode}"]`);
    const left = totalPaise() - paidPaise() + Math.round((+input.value || 0) * 100);
    input.value = left > 0 ? (left / 100).toFixed(2) : '';
    totals();
  }));
  $('postBill').addEventListener('click', post);
  $('holdBill').addEventListener('click', hold);
  document.addEventListener('keydown', e => {
    const action = { F2: () => $('productSearch').focus(), F4: () => $('farmerSearch').focus(), F8: hold, F9: post }[e.key];
    if (action) { e.preventDefault(); action(); }
  });

  if (held) (async () => {
    try {
      if (held.farmerId) await chooseFarmer(held.farmerId); else $('buyerName').value = held.buyerName || '';
      for (const saved of held.lines) await addProduct(saved.productId, saved);
      for (const p of held.payments) { const i = document.querySelector(`.pay[data-mode="${p.mode}"]`); i.value = p.amount; if (p.reference) $('payRef').value = p.reference; }
      for (const [id, v] of [['buyerMobile', held.buyerMobile], ['posReference', held.posReference], ['posDate', held.posTransactionDate], ['bookingRef', held.bookingRef], ['dueDate', held.dueDate], ['invoiceDate', held.invoiceDate]]) if (v) $(id).value = v;
      totals();
    } catch (e) { showError(e.message); }
  })();
  totals();
})();
