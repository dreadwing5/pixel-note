// A clickable sketch of Pixel Note. Nothing is saved and nothing leaves this page: a reload brings the sample back.
const STRIP_STAYS_MS = 4000, DRAG_FROM = 4, ERASER = 9, PAGE_WIDTH = 794, PAGE_HEIGHT = 1000;
const TOOLS = [['select', 'Select and move', 'v'], ['pan', 'Move the page', 'm'], ['draw', 'Draw', 'd'], ['highlight', 'Highlight', 'h'], ['text', 'Type', 't'], ['erase', 'Erase', 'e'], ['area', 'Mark an area', 'a']];
const COLOURS = { draw: [BLUE, BLACK, RED, GREEN, '#d98a1f'], highlight: ['#f5b400', '#58c26b', '#f58ca0'], text: [BLUE, BLACK, RED, GREEN] };

const $ = id => document.getElementById(id);
const safe = text => String(text).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]);
const icon = name => `<svg class="i" aria-hidden="true"><use href="#i-${name}"/></svg>`;
const button = (act, name, tip, more = '', kind = 'icon') => `<button type="button" class="${kind}" data-act="${act}" title="${tip}" aria-label="${tip}" ${more}>${icon(name)}</button>`;

const now = {
  view: 'shelf', page: PAGES[0], tool: 'select', panel: 'contents', open: true, filter: 'All',
  colour: { draw: BLUE, highlight: '#f5b400', text: BLUE }, width: 2.1, hideStrip: true, helper: 'A model on this PC or your laptop',
  finding: false, words: '', hits: [], at: -1, list: true, answer: null,
};
const past = new Map(PAGES.map(page => [page, { done: [], undone: [] }]));

/* ---- What is found ---- */

/** Everything typed on a page, in the order it is drawn, so that a hit can be matched with its place. */
const typed = page => [
  { kind: 'Title', words: page.title }, ...page.text.map(t => ({ kind: 'Typed', words: t.words })),
  ...(page.table?.rows.flat() ?? []).map(words => ({ kind: 'Table', words })), ...(page.todo?.items ?? []).map(([words]) => ({ kind: 'To do', words })),
  ...(page.picture ? [{ kind: 'In a picture', words: page.picture.words }] : []),
];

function isOneLetterOff(a, b) {
  if (a === b || Math.abs(a.length - b.length) > 1) return false;
  let start = 0, end = 0;
  while (a[start] && a[start] === b[start]) start++;
  while (end < Math.min(a.length, b.length) - start && a.at(-1 - end) === b.at(-1 - end)) end++;
  return Math.max(a.length, b.length) - start - end === 1;
}

const around = boxes => [Math.min(...boxes.map(b => b[0])), Math.min(...boxes.map(b => b[1])), Math.max(...boxes.map(b => b[2])), Math.max(...boxes.map(b => b[3]))];

function find(words) {
  const wanted = words.trim().toLowerCase(), sure = [], maybe = [];
  if (wanted.length < 2) return [];
  for (const page of PAGES) {
    page.lines.forEach((_, line) => {
      const row = page.words.filter(w => w.line === line), text = row.map(w => w.text.toLowerCase()).join(' ');
      for (let i = text.indexOf(wanted); i >= 0; i = text.indexOf(wanted, i + wanted.length)) {
        let from = 0;
        const own = row.filter(w => { const starts = from; from += w.text.length + 1; return starts < i + wanted.length && starts + w.text.length > i; });
        sure.push({ page, kind: 'Handwriting', box: around(own.map(w => w.box)), line });
      }
      if (wanted.length > 3)
        row.filter(w => isOneLetterOff(w.text.toLowerCase().replace(/[^a-z0-9]/g, ''), wanted) && !w.text.toLowerCase().includes(wanted))
          .forEach(w => maybe.push({ page, kind: 'Maybe', box: w.box, line }));
    });
    let nth = 0;
    for (const part of typed(page))
      for (let i = part.words.toLowerCase().indexOf(wanted); i >= 0; i = part.words.toLowerCase().indexOf(wanted, i + wanted.length))
        sure.push({ page, kind: part.kind, words: part.words, from: i, nth: nth++ });
  }
  return [...sure, ...maybe];
}

function lit(words) {
  const wanted = now.finding ? now.words.trim().toLowerCase() : '';
  if (wanted.length < 2) return safe(words);
  let out = '', from = 0;
  for (let i; (i = words.toLowerCase().indexOf(wanted, from)) >= 0; from = i + wanted.length)
    out += safe(words.slice(from, i)) + `<mark>${safe(words.slice(i, i + wanted.length))}</mark>`;
  return out + safe(words.slice(from));
}

/* ---- Drawing the window ---- */

function drawRail() {
  const panel = (name, tip) => button(`panel:${name}`, name, tip, `aria-pressed="${now.view === 'page' && now.panel === name && now.open}"`, `icon ${now.view !== 'page' || now.panel !== name ? '' : now.open ? 'on' : 'closed'}`);
  $('rail').innerHTML = button('shelf', 'shelf', 'Notebooks', '', `icon ${now.view === 'shelf' ? 'on' : ''}`) + button('find', 'find', 'Find or ask (Ctrl+F)', '', `icon ${now.finding ? 'on' : ''}`)
    + panel('contents', 'Pages') + panel('check', 'To do') + '<span class="gap"></span>' + button('settings', 'settings', 'Settings') + button('theme', document.documentElement.dataset.theme === 'dusk' ? 'sun' : 'moon', 'Change the theme');
}

function drawPanel() {
  $('panel').hidden = now.view !== 'page' || !now.open;
  if ($('panel').hidden) return;
  const book = now.page.book;
  $('panel').innerHTML = now.panel === 'contents'
    ? `<h2>${safe(book.name)}</h2>` + book.sections.map(s => `<h3>${safe(s.name)}</h3>` + s.pages.map(p => `<button class="row ${p === now.page ? 'here' : ''}" data-act="page:${p.id}">${safe(p.title)}</button>`).join('')).join('')
    : '<h2>To do</h2>' + PAGES.filter(p => p.todo).map(p => `<h3>${safe(p.title)}</h3>` + p.todo.items.map(([words, done], i) => `<label><input type="checkbox" data-todo="${p.id}:${i}" ${done ? 'checked' : ''}><span class="${done ? 'quiet' : ''}">${safe(words)}</span></label>`).join('')).join('');
}

function drawBar() {
  const at = PAGES.indexOf(now.page), sample = '<span class="sample">Prototype with sample notes</span>';
  $('bar').innerHTML = now.view !== 'page' ? `<div></div><div class="end">${sample}</div>`
    : `<div>${button('step:-1', 'prev', 'Page before', at ? '' : 'disabled')}${button('step:1', 'next', 'Next page', at < PAGES.length - 1 ? '' : 'disabled')}<span class="where quiet small">${safe(now.page.book.name)} / ${safe(now.page.section.name)}</span></div>
       <div class="tools" role="toolbar" aria-label="Tools">${TOOLS.map(([name, tip, key]) => button(`tool:${name}`, name, `${tip} (${key.toUpperCase()})`, `aria-pressed="${now.tool === name}"`, `icon ${now.tool === name ? 'on' : ''}`)).join('')}</div><div class="end">${sample}</div>`;
}

let stripTimer;
function drawStrip(show = !$('strip').hidden) {
  const { done, undone } = past.get(now.page), has = now.view === 'page' && ['draw', 'highlight', 'text', 'erase'].includes(now.tool);
  $('strip').hidden = !has || !show || now.finding;
  $('strip').innerHTML = (COLOURS[now.tool] ?? []).map(c => `<button class="icon ${now.colour[now.tool] === c ? 'on' : ''}" data-act="colour:${c}" title="Colour" aria-label="Colour ${c}"><span class="dot" style="background:${c}"></span></button>`).join('')
    + (now.tool === 'draw' ? [1.4, 2.1, 3.6].map(w => `<button class="icon ${now.width === w ? 'on' : ''}" data-act="width:${w}" title="Pen width" aria-label="Pen width ${w}"><span class="size" style="height:${w * 1.6}px"></span></button>`).join('') : '')
    + button('undo', 'undo', 'Undo (Ctrl+Z)', done.length ? '' : 'disabled') + button('redo', 'redo', 'Redo (Ctrl+Shift+Z)', undone.length ? '' : 'disabled');
  clearTimeout(stripTimer);
  if (!$('strip').hidden && now.hideStrip) stripTimer = setTimeout(() => ($('strip').hidden = true), STRIP_STAYS_MS);
}

function drawDesk() {
  $('desk').className = `desk ${now.view === 'page' ? '' : 'plain'}`;
  ({ shelf: drawShelf, page: drawPage, report: drawReport })[now.view]();
}

function drawShelf() {
  const theme = document.documentElement.dataset.theme;
  $('desk').innerHTML = `<div class="wrap">
    <picture><source srcset="art/${theme}.png" media="(prefers-reduced-motion: reduce)"><img class="banner" src="art/${theme}.gif" alt="A pixel cat at work with a laptop"></picture>
    <button class="bigfind" data-act="find" id="bigfind">${icon('find')}<span>Search your handwriting, or ask</span><kbd>Ctrl+F</kbd></button>
    <div class="shelf">${NOTEBOOKS.map(b => { const pages = b.sections.flatMap(s => s.pages).length; return `<button class="cover" data-act="page:${b.sections[0].pages[0].id}"><span class="art" style="--c:${b.colour}"><canvas></canvas></span><b>${safe(b.name)}</b><span class="quiet small">${pages} page${pages > 1 ? 's' : ''}</span></button>`; }).join('')}
      <button class="cover" data-act="import"><span class="art add">${icon('folder')}</span><b>Bring over OneNote</b><span class="quiet small">With a report</span></button></div></div>`;
  document.querySelectorAll('.art canvas').forEach((canvas, i) => fit(canvas, 82, 34, on => ink(on, write(NOTEBOOKS[i].name, 2, 23, 9.5, i + 40, BLACK, 1.8).strokes)));
}

function fit(canvas, width, height, paint) {
  const sharp = Math.max(1, devicePixelRatio);
  [canvas.width, canvas.height] = [width * sharp, height * sharp];
  Object.assign(canvas.style, { width: `${width}px`, height: `${height}px` });
  const on = canvas.getContext('2d');
  on.scale(sharp, sharp);
  paint(on);
}

function drawPage() {
  const p = now.page, place = (at, more = '') => `style="left:${at.x}px;top:${at.y}px;${more}"`;
  const title = lit(p.title), texts = p.text.map((t, i) => `<div class="words ${t.hand ? 'hand' : ''}" data-text="${i}" ${place(t, t.w ? `width:${t.w}px` : `max-width:${PAGE_WIDTH - t.x}px;color:${t.colour ?? 'inherit'}`)}>${lit(t.words)}</div>`).join('');
  $('desk').innerHTML = `<div class="page ${now.tool}" id="paper"><h1>${title}</h1><span class="date">${p.date}</span>${texts}
    ${p.table ? `<table ${place(p.table)}>${p.table.rows.map((r, i) => `<tr>${r.map(c => (i ? `<td>${lit(c)}</td>` : `<th>${lit(c)}</th>`)).join('')}</tr>`).join('')}</table>` : ''}
    ${p.todo ? `<div class="todo" ${place(p.todo)}>${p.todo.items.map(([w, done], i) => `<label><input type="checkbox" data-todo="${p.id}:${i}" ${done ? 'checked' : ''}><span class="${done ? 'done' : ''}">${lit(w)}</span></label>`).join('')}</div>` : ''}
    ${p.picture ? `<div class="board" ${place(p.picture)}>${lit(p.picture.words)}<small>High 06:12</small><small>Low &nbsp;12:24</small></div>` : ''}<canvas id="ink"></canvas></div>`;
  drawInk();
  drawHits();
}

const drawInk = extra => fit($('ink'), PAGE_WIDTH, PAGE_HEIGHT, on => ink(on, extra ? [...now.page.strokes, extra] : now.page.strokes));

function drawHits() {
  document.querySelectorAll('.hit').forEach(e => e.remove());
  if (!now.finding) return;
  const current = now.hits[now.at];
  document.querySelectorAll('#paper mark').forEach((mark, i) => mark.classList.toggle('now', current?.page === now.page && current.nth === i));
  for (const hit of now.hits.filter(h => h.page === now.page && h.box)) {
    const [x0, y0, x1, y1] = hit.box;
    $('paper').insertAdjacentHTML('beforeend', `<div class="hit ${hit === current ? 'now' : ''}" style="left:${x0}px;top:${y0}px;width:${x1 - x0}px;height:${y1 - y0}px"></div>`);
  }
}

function drawReport() {
  const count = state => REPORT.filter(r => r[5] === state).length, shown = REPORT.filter(r => now.filter === 'All' || r[5] === now.filter);
  $('desk').innerHTML = `<div class="wrap"><h1>What came over</h1><p class="quiet">Every stroke, text and picture was counted in the OneNote files, and again in the saved pages. ${count('Complete')} of ${REPORT.length} pages match completely. The originals are kept.</p>
    <div class="filters">${['All', 'Complete', 'Partly', 'Not readable'].map(f => `<button data-act="filter:${f}" class="${f === now.filter ? 'on' : ''}">${f} ${f === 'All' ? REPORT.length : count(f)}</button>`).join('')}</div>
    <table class="report"><tr><th>Page</th><th class="n">Strokes in OneNote</th><th class="n">Saved</th><th class="n">Other parts</th><th>Result</th></tr>
    ${shown.map(([book, page, had, got, parts, state, why]) => `<tr class="${why ? 'has' : ''}"><td>${safe(page)} <span class="quiet small">${safe(book)}</span></td><td class="n">${had ?? '?'}</td><td class="n">${got ?? 0}</td><td class="n">${parts ?? '?'}</td><td class="state ${why ? 'bad' : ''}">${state}</td></tr>${why ? `<tr class="why"><td colspan="5">${safe(why)}</td></tr>` : ''}`).join('')}</table>
    <p><button class="solid" data-act="shelf">${icon('shelf')}Open the notebooks</button></p></div>`;
}

function draw() { drawRail(); drawPanel(); drawBar(); drawStrip(); drawDesk(); }

/* ---- Finding and asking ---- */

function drawFinder() {
  $('finder').hidden = !now.finding;
  if (!now.finding) return;
  const some = now.hits.length, went = now.at >= 0;
  $('finder').innerHTML = `<form><input id="words" aria-label="Find in your notes, or ask" placeholder="Find in your notes, or ask" autocomplete="off" value="${safe(now.words)}"><span id="found"></span>${button('ask', 'ask', 'Ask about your notes')}${button('close', 'close', 'Close (Esc)')}</form><div class="below" id="below"></div>`;
  $('found').outerHTML = `<span id="found" style="display:flex;align-items:center">${now.words.trim().length < 2 ? '' : `<button type="button" class="count" data-act="list">${went ? `${now.at + 1} of ` : ''}${some}</button>${!some ? '' : went ? button('hit:-1', 'prev', 'The one before') + button('hit:1', 'next', 'Next one') : `<button class="solid">${icon('find')}Find</button>`}`}</span>`;
  drawBelow();
}

function drawBelow() {
  const below = $('below');
  below.hidden = !(now.answer || (now.list && now.words.trim().length > 1));
  if (below.hidden) return;
  if (now.answer) {
    const { ask, say, from } = now.answer;
    below.innerHTML = `<div class="quoted">${safe(ask)}</div><p>${safe(say)}</p>${from
      ? `<p>${from.map(id => `<button class="link" data-act="page:${id}">${safe(PAGES.find(p => p.id === id).title)}</button>`).join(', ')}</p><p class="quiet small">A written example. In the app, your chosen AI answers and gets only the pages that fit the question.</p>`
      : ANSWERS.map((a, i) => `<p><button class="link" data-act="sample:${i}">${safe(a.ask)}</button></p>`).join('')}`;
    return;
  }
  if (!now.hits.length) { below.innerHTML = '<span class="quiet">Nothing found. Try fewer letters.</span>'; return; }
  const row = (hit, i) => `<button class="crop ${i === now.at ? 'now' : ''}" data-act="go:${i}">${hit.box ? `<canvas data-hit="${i}"></canvas>` : `<span class="typed">${snippet(hit)}</span>`}<span class="kind">${hit.kind === 'Maybe' ? 'Handwriting' : hit.kind}</span></button>`;
  const all = now.hits.map((hit, i) => [hit, i]), sure = all.filter(([h]) => h.kind !== 'Maybe'), maybe = all.filter(([h]) => h.kind === 'Maybe');
  below.innerHTML = PAGES.filter(p => sure.some(([h]) => h.page === p)).map(p => `<div class="found"><div><span class="serif">${safe(p.title)}</span><span class="quiet small">${safe(p.book.name)} / ${safe(p.section.name)}</span></div>${sure.filter(([h]) => h.page === p).map(([h, i]) => row(h, i)).join('')}</div>`).join('')
    + (maybe.length ? `<div class="maybe">Not sure about these. Is it what you wrote?</div>${maybe.map(([h, i]) => row(h, i)).join('')}` : '');
  below.querySelectorAll('canvas').forEach(canvas => crop(canvas, now.hits[canvas.dataset.hit]));
}

function snippet({ words, from }) {
  const size = now.words.trim().length, start = Math.max(0, from - 18), end = Math.min(words.length, from + size + 22);
  return `${start ? '…' : ''}${safe(words.slice(start, from))}<mark>${safe(words.slice(from, from + size))}</mark>${safe(words.slice(from + size, end))}${end < words.length ? '…' : ''}`;
}

/** The ink itself is shown, not what was read, so that you see at once whether it is right. */
function crop(canvas, { page, box, line }) {
  const [x0, y0, x1, y1] = box, scale = 0.72, width = Math.min(400, $('below').clientWidth - 120), height = 42, left = Math.min(...page.words.filter(w => w.line === line && w.box[0] >= x0 - 170).map(w => w.box[0])) - 6;
  fit(canvas, width, height, on => {
    on.scale(scale, scale);
    on.translate(-left, height / scale / 2 - (y0 + y1) / 2);
    on.fillStyle = '#ffe45c'; on.fillRect(x0, y0, x1 - x0, y1 - y0);
    ink(on, page.words.filter(w => w.line === line && w.box[0] >= left).flatMap(w => w.strokes));
  });
}

/** Over a page the bar sits at the top. On the shelf it covers the big search field. */
function dockFinder() { Object.assign($('finder').style, { top: '60px', width: '' }); }

function openFinder() {
  now.finding = true;
  $('strip').hidden = true;
  const field = now.view === 'shelf' && $('bigfind')?.getBoundingClientRect();
  $('finder').style.top = field ? `${Math.max(8, field.top)}px` : '60px';
  $('finder').style.width = field ? `${field.width}px` : '';
  if (!now.answer) now.list = true;
  refreshFind();
  $('words').focus();
  $('words').select();
}

function closeFinder() {
  Object.assign(now, { finding: false, answer: null, at: -1 });
  drawFinder(); drawRail();
  if (now.view === 'page') drawPage();
}

/** Typing never moves the page. Only the button, Enter or a click on a result does. */
function refreshFind() {
  Object.assign(now, { hits: find(now.words), at: -1 });
  drawFinder(); drawRail();
  if (now.view === 'page') drawPage();
}

function go(at) {
  if (!now.hits.length) return;
  now.at = (at + now.hits.length) % now.hits.length;
  now.list = false;
  const hit = now.hits[now.at];
  Object.assign(now, { view: 'page', page: hit.page });
  dockFinder();
  draw(); drawFinder();
  document.querySelector('#paper .now')?.scrollIntoView({ block: 'center', inline: 'nearest' });
}

function goOn(step) {
  const here = now.hits.findIndex(h => h.page === now.page);
  go(now.at >= 0 ? now.at + step : now.view === 'page' && here >= 0 ? here : 0);
}

function ask() {
  const words = now.words.trim();
  now.answer = ANSWERS.find(a => a.ask.toLowerCase() === words.toLowerCase()) ?? { ask: words || 'What can I ask?', say: 'This prototype has no AI in it. It only knows these two questions:' };
  drawFinder();
}

/* ---- Changing a page ---- */

const copy = page => ({ strokes: [...page.strokes], words: [...page.words], text: structuredClone(page.text) });

function change(what) {
  const { done, undone } = past.get(now.page);
  done.push(copy(now.page));
  undone.length = 0;
  what(now.page);
  now.page.words = now.page.words.filter(w => w.strokes.every(s => now.page.strokes.includes(s)));
  drawStrip(true); drawPage();
}

function undo(from, to) {
  const steps = past.get(now.page);
  if (!steps[from].length) return;
  steps[to].push(copy(now.page));
  Object.assign(now.page, steps[from].pop());
  drawStrip(true); drawPage();
}

function type(at, box) {
  const element = document.querySelector(`[data-text="${at}"]`), before = box.words;
  element.contentEditable = 'plaintext-only';
  element.textContent = before;
  element.classList.add('typing');
  element.focus();
  getSelection().selectAllChildren(element);
  getSelection().collapseToEnd();
  element.onblur = () => {
    const words = element.innerText.trim();
    element.onblur = null;
    if (words === before) { if (!words) now.page.text.splice(at, 1); drawPage(); return; }
    if (!before) now.page.text.splice(at, 1);
    change(page => {
      if (!before) page.text.push({ ...box, words });
      else if (words) page.text[at] = { ...box, words };
      else page.text.splice(at, 1);
    });
  };
}

function markArea(box) {
  const [x0, y0, x1, y1] = box, inside = now.page.words.filter(w => w.box[0] < x1 && w.box[2] > x0 && w.box[1] < y1 && w.box[3] > y0);
  now.read = inside.map(w => w.text).join(' ');
  $('paper').insertAdjacentHTML('beforeend', `<div class="menu float" style="left:${Math.min(x0, PAGE_WIDTH - 260)}px;top:${Math.min(y1 + 8, PAGE_HEIGHT - 100)}px"><button data-act="copy">${icon('copy')}Copy handwriting as text</button><button data-act="askarea">${icon('ask')}Ask about this</button></div>`);
}

$('desk').addEventListener('pointerdown', down => {
  if (now.view !== 'page' || down.button || down.target.closest('.menu, input, label, .typing')) return;
  // NOTE: finishing the typed text draws the page anew, so what lies under the pointer is looked up after that.
  document.activeElement?.blur?.();
  const paper = $('paper'), target = document.elementFromPoint(down.clientX, down.clientY);
  paper.querySelectorAll('.menu, .box').forEach(e => e.remove());
  const at = e => { const r = paper.getBoundingClientRect(); return [e.clientX - r.left, e.clientY - r.top, e.pressure || 0.5]; };
  const start = at(down), text = ['select', 'text'].includes(now.tool) && target?.closest('.words'), points = [start], scrolled = $('desk').scrollTop;
  const stroke = { colour: now.colour[now.tool], width: now.tool === 'highlight' ? 20 : now.width, marker: now.tool === 'highlight', points }, gone = new Set(), isDrawing = ['draw', 'highlight'].includes(now.tool);
  let moved = false, box;
  if (now.tool !== 'text' || text) down.preventDefault();
  if (!text && !paper.contains(target)) return;
  $('desk').setPointerCapture(down.pointerId);

  const move = e => {
    const here = at(e), [dx, dy] = [here[0] - start[0], here[1] - start[1]];
    moved ||= Math.hypot(dx, dy) > DRAG_FROM;
    if (text && moved) text.style.translate = `${dx}px ${dy}px`;
    else if (isDrawing) { points.push(...(e.getCoalescedEvents?.().map(at) ?? [here])); drawInk(stroke); }
    else if (now.tool === 'erase') {
      now.page.strokes.filter(s => s.points.some(p => Math.hypot(p[0] - here[0], p[1] - here[1]) < ERASER + s.width / 2)).forEach(s => gone.add(s));
      fit($('ink'), PAGE_WIDTH, PAGE_HEIGHT, on => ink(on, now.page.strokes.filter(s => !gone.has(s))));
    } else if (now.tool === 'pan') $('desk').scrollTop = scrolled - (e.clientY - down.clientY);
    else if (now.tool === 'area' && moved) {
      box = [Math.min(start[0], here[0]), Math.min(start[1], here[1]), Math.max(start[0], here[0]), Math.max(start[1], here[1])];
      paper.querySelector('.box')?.remove();
      paper.insertAdjacentHTML('beforeend', `<div class="box" style="left:${box[0]}px;top:${box[1]}px;width:${box[2] - box[0]}px;height:${box[3] - box[1]}px"></div>`);
    }
  };
  const up = e => {
    $('desk').removeEventListener('pointermove', move);
    const here = at(e), index = text && Number(text.dataset.text);
    if (text && moved) change(page => {
      const t = page.text[index];
      page.text[index] = { ...t, x: Math.max(0, Math.min(PAGE_WIDTH - text.offsetWidth, t.x + here[0] - start[0])), y: Math.max(0, Math.min(PAGE_HEIGHT - text.offsetHeight, t.y + here[1] - start[1])) };
    });
    else if (text) type(index, now.page.text[index]);
    else if (isDrawing) change(page => page.strokes.push(stroke));
    else if (gone.size) change(page => (page.strokes = page.strokes.filter(s => !gone.has(s))));
    else if (now.tool === 'text') {
      now.page.text.push({ x: start[0] - 4, y: start[1] - 16, words: '', hand: true, colour: now.colour.text });
      drawPage();
      type(now.page.text.length - 1, now.page.text.at(-1));
    } else if (box) markArea(box);
  };
  if (now.tool === 'erase') move(down);
  $('desk').addEventListener('pointermove', move);
  $('desk').addEventListener('pointerup', up, { once: true });
});

/* ---- Dialogs ---- */

const dialog = html => { $('dialog').innerHTML = html; if (!$('dialog').open) $('dialog').showModal(); };
const head = title => `<div class="head"><h2>${title}</h2>${button('done', 'close', 'Close')}</div>`;

const settings = () => dialog(`${head('Settings')}<h3>Reading your handwriting</h3><p class="quiet small">Happens on this PC. What OneNote had already read is brought over too.</p>
  <h3>Who answers your questions</h3>${['A model on this PC or your laptop', 'Claude Code', 'Codex', 'Antigravity'].map((n, i) => `<label><input type="radio" name="helper" value="${n}" ${n === now.helper ? 'checked' : ''}>${n}</label>`).join('')}<p class="quiet small">The last three send the pages that fit your question to that company.</p>
  <h3>Your notes</h3><p class="small">~/Notes <span class="quiet">Plain files, one folder for each page. No account.</span></p>
  <h3>Drawing and typing</h3><label><input type="checkbox" id="hide" ${now.hideStrip ? 'checked' : ''}>Hide colours and sizes when not in use</label>`);

const bringOver = () => dialog(`${head('Bring over OneNote')}<p>Choose the ZIP, <b>.onepkg</b> or <b>.one</b> files that you exported. Handwriting comes over as real pen strokes.</p>
  <p class="quiet small">The files are only read, never changed, and a copy is kept with your notes. You do not sign in to anything.</p><button class="solid" data-act="run">${icon('folder')}Use the sample export</button>`);

function run() {
  const strokes = REPORT.reduce((sum, r) => sum + (r[2] ?? 0), 0);
  let page = 0;
  const step = () => {
    if (!$('dialog').open) return;
    if (page === REPORT.length) { $('dialog').close(); Object.assign(now, { view: 'report', filter: 'All' }); draw(); return; }
    const so = REPORT.slice(0, ++page).reduce((sum, r) => sum + (r[3] ?? 0), 0);
    dialog(`${head('Bringing over')}<p>${safe(REPORT[page - 1][0])}: ${safe(REPORT[page - 1][1])}</p><progress value="${page}" max="${REPORT.length}"></progress><p class="quiet small">${so} of ${strokes} strokes saved and checked</p>`);
    setTimeout(step, 450);
  };
  step();
}

let toastTimer;
function tell(words) {
  $('toast').textContent = words;
  $('toast').hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => ($('toast').hidden = true), 4000);
}

/* ---- What the buttons do ---- */

const ACTS = {
  shelf: () => { closeFinder(); now.view = 'shelf'; draw(); },
  find: () => (now.finding ? closeFinder() : openFinder()),
  close: closeFinder,
  panel: name => { if (now.view !== 'page') { Object.assign(now, { view: 'page', panel: name, open: true }); } else { now.open = now.panel !== name || !now.open; now.panel = name; } draw(); },
  page: id => { Object.assign(now, { view: 'page', page: PAGES.find(p => p.id === id) }); dockFinder(); draw(); $('desk').scrollTop = 0; },
  step: by => ACTS.page(PAGES[PAGES.indexOf(now.page) + Number(by)].id),
  theme: () => { const root = document.documentElement; root.dataset.theme = root.dataset.theme === 'dusk' ? 'lofi' : 'dusk'; draw(); },
  tool: name => { now.tool = name; drawBar(); drawStrip(true); drawPage(); },
  colour: c => { now.colour[now.tool] = c; drawStrip(true); },
  width: w => { now.width = Number(w); drawStrip(true); },
  undo: () => undo('done', 'undone'), redo: () => undo('undone', 'done'),
  hit: by => goOn(Number(by)), go: at => go(Number(at)), list: () => { now.answer = null; now.list = !now.list; drawFinder(); },
  ask, sample: i => { now.answer = ANSWERS[i]; now.words = ANSWERS[i].ask; drawFinder(); },
  copy: () => { tell(now.read ? `Read as: ${now.read}` : 'There is no handwriting in this area.'); if (now.read) navigator.clipboard?.writeText(now.read).catch(() => {}); drawPage(); },
  askarea: () => { now.words = ''; now.answer = { ask: now.read || 'This area', say: 'This prototype has no AI in it. It only knows these two questions:' }; openFinder(); },
  settings, import: bringOver, run, done: () => $('dialog').close(), filter: name => { now.filter = name; drawReport(); },
};

document.addEventListener('click', e => {
  const act = e.target.closest('[data-act]')?.dataset.act;
  if (!act) return;
  const cut = act.indexOf(':');
  cut < 0 ? ACTS[act]() : ACTS[act.slice(0, cut)](act.slice(cut + 1));
});
document.addEventListener('change', e => {
  const { todo } = e.target.dataset;
  if (todo) { const [id, i] = todo.split(':'); PAGES.find(p => p.id === id).todo.items[i][1] = e.target.checked; drawPanel(); if (now.view === 'page') drawPage(); }
  if (e.target.name === 'helper') now.helper = e.target.value;
  if (e.target.id === 'hide') { now.hideStrip = e.target.checked; drawStrip(true); }
});
$('finder').addEventListener('input', e => {
  const caret = e.target.selectionStart;
  Object.assign(now, { words: e.target.value, answer: null, list: true });
  refreshFind();
  $('words').focus();
  $('words').setSelectionRange(caret, caret);
});
$('finder').addEventListener('submit', e => { e.preventDefault(); now.words.trim().endsWith('?') ? ask() : goOn(1); });
document.addEventListener('keydown', e => {
  const typing = e.target.matches('input, [contenteditable]'), key = e.key.toLowerCase();
  if (e.ctrlKey && key === 'f') { e.preventDefault(); openFinder(); }
  else if (e.ctrlKey && key === 'z' && !typing && now.view === 'page') { e.preventDefault(); e.shiftKey ? ACTS.redo() : ACTS.undo(); }
  else if (key === 'escape' && !$('dialog').open) { if (e.target.matches('.typing')) e.target.blur(); else if (now.finding) closeFinder(); else if (now.view === 'page') ACTS.tool('select'); }
  else if (!typing && !e.ctrlKey && !e.altKey && !e.metaKey && now.view === 'page') { const tool = TOOLS.find(t => t[2] === key); if (tool) ACTS.tool(tool[0]); }
});

draw();
