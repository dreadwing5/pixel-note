// Made-up sample notes. Ink is written by hand.js, so every word has real strokes that can be found and shown.
const BLUE = '#1b3a8a', RED = '#c0392b', GREEN = '#2e7d4f', BLACK = '#242329';

const circle = (x, y, r) => Array.from({ length: 13 }, (_, i) => [x + r * Math.cos(i / 12 * 6.4), y + r * Math.sin(i / 12 * 6.4)]);
const marker = words => { const [x0, y0, , y1] = words[0].box, [, , x1] = words.at(-1).box, y = (y0 + y1) / 2; return { colour: '#f5b400', width: 24, marker: true, points: [[x0, y, 0.5], [(x0 + x1) / 2, y - 1, 0.5], [x1, y + 1, 0.5]] }; };

const NOTEBOOKS = [
  { id: 'harbour', name: 'Harbour', colour: '#3f6f8f', sections: [
    { name: 'Tides', pages: [
      { id: 'spring', title: 'Spring tides', date: '2 December 2026',
        ink: [['Sun, Earth and Moon in one line', 64, 172], ['= a high spring tide', 64, 214], ['Sun', 116, 400, 12], ['Earth', 372, 400, 12], ['Moon', 560, 400, 12],
          ['both pull the same way!', 270, 284, 12, RED], ['Neap tide: 7 days later, half moon', 64, 610], ['the smallest tide of the month', 64, 652]],
        drawn: [sketch(circle(140, 330, 42), 3, '#d98a1f'), sketch(circle(394, 330, 30), 4, GREEN), sketch(circle(580, 330, 15), 5, BLACK), sketch([[192, 330], [270, 329], [354, 331]], 6),
          sketch([[340, 322], [354, 331], [341, 340]], 7), sketch([[430, 331], [500, 330], [556, 330]], 8), sketch([[543, 322], [556, 330], [544, 338]], 9)], marked: [1, 3, 5],
        text: [{ x: 64, y: 466, w: 600, words: 'Spring tides come twice a month, at new moon and at full moon. The name has nothing to do with the season: the water springs up.' }] },
      { id: 'table', title: 'Reading a tide table', date: '5 December 2026',
        ink: [['High water first, then low', 64, 172], ['Heights are above the chart!', 64, 430, 15, RED], ['no tide table = no trip', 64, 484]],
        drawn: [sketch([[60, 440], [200, 443], [352, 439]], 12, RED)],
        table: { x: 64, y: 210, rows: [['Day', 'High', 'Low', 'Height'], ['Monday', '06:12', '12:24', '4.1 m'], ['Tuesday', '06:58', '13:09', '4.6 m'], ['Wednesday', '07:41', '13:52', '4.9 m']] },
        text: [{ x: 64, y: 530, w: 560, words: 'The third column is the one to watch. Leave two hours before low water.' }] },
    ] },
    { name: 'Trips', pages: [
      { id: 'plan', title: 'Harbour plan', date: '11 December 2026',
        ink: [['slipway', 112, 262, 12], ['gate', 322, 330, 12], ['closes when the tide is out', 392, 300, 12, RED], ['sea', 560, 214, 14], ['Park here', 90, 400, 12, GREEN]],
        drawn: [sketch([[80, 200], [84, 290], [170, 344], [300, 348]], 21, BLACK), sketch([[356, 350], [470, 352], [640, 340]], 22, BLACK), sketch([[300, 348], [328, 372], [356, 350]], 23, RED),
          sketch([[520, 236], [540, 228], [560, 236], [580, 228], [600, 236]], 24), sketch([[500, 256], [520, 248], [540, 256], [560, 248]], 25), sketch([[214, 266], [240, 290], [258, 322]], 26)],
        picture: { x: 470, y: 440, words: 'TIDE TIMES' },
        todo: { x: 64, y: 450, items: [['Ask when the tide gate opens', false], ['Pack the small anchor', true], ['Charge the radio', false]] } },
    ] },
  ] },
  { id: 'bread', name: 'Bread', colour: '#b4732f', sections: [
    { name: 'Dough', pages: [
      { id: 'sour', title: 'Sourdough', date: '14 November 2026',
        ink: [['Feed it at 8, use it at 12', 64, 172], ['500 flour + 350 water + 10 salt', 64, 224], ['fold 4 times, then let it rest', 64, 276], ['too wet? less water, not more flour', 64, 344, 14, RED]],
        drawn: [], marked: [1, 0, 2], text: [{ x: 64, y: 390, w: 560, words: 'It is ready when it has doubled and a small piece floats in water.' }] },
      { id: 'oven', title: 'Oven times', date: '15 November 2026',
        ink: [['steam for the first 20 minutes', 64, 380]], drawn: [],
        table: { x: 64, y: 160, rows: [['Bread', 'Heat', 'Minutes'], ['Loaf', '240', '45'], ['Rolls', '220', '18'], ['Flat bread', '250', '6']] },
        todo: { x: 64, y: 430, items: [['Buy a baking stone', false]] } },
    ] },
  ] },
  { id: 'cat', name: 'Cat', colour: '#7a5a94', sections: [
    { name: 'Observations', pages: [
      { id: 'rules', title: 'House rules', date: '20 December 2026',
        ink: [['1. The keyboard is a bed', 64, 172], ['2. A tidy desk is a bed too', 64, 224], ['3. Dinner is at 5, not at 6', 64, 276]],
        drawn: [sketch([[470, 250], [476, 196], [500, 222], [530, 222], [554, 196], [560, 250], [540, 282], [490, 282], [470, 250]], 31, BLACK), sketch([[494, 244], [496, 250]], 32, BLACK, 4), sketch([[534, 244], [536, 250]], 33, BLACK, 4), sketch([[508, 264], [515, 268], [522, 264]], 34, RED)],
        text: [{ x: 64, y: 330, w: 520, words: 'Written down after a long discussion. The cat did not sign.' }] },
    ] },
  ] },
];

const PAGES = NOTEBOOKS.flatMap((book, b) => book.sections.flatMap(section => section.pages.map(page => Object.assign(page, { book, section }))));
PAGES.forEach((page, p) => {
  page.lines = page.ink.map(([text, x, y, size = 15, colour = BLUE], i) => write(text, x, y, size, p * 20 + i + 3, colour));
  page.words = page.lines.flatMap((line, at) => line.words.map(word => ({ ...word, line: at })));
  const [line, from, to] = page.marked ?? [];
  page.strokes = [...(page.marked ? [marker(page.lines[line].words.slice(from, to))] : []), ...page.drawn, ...page.lines.flatMap(line => line.strokes)];
  page.text ??= [];
});

/** The report of an import, as the design asks for it: what was in the file against what was read back from disk. */
const REPORT = [
  ['Harbour', 'Spring tides', 412, 412, 2, 'Complete'],
  ['Harbour', 'Reading a tide table', 188, 188, 3, 'Complete'],
  ['Harbour', 'Harbour plan', 167, 167, 3, 'Complete'],
  ['Bread', 'Sourdough', 305, 305, 2, 'Complete'],
  ['Bread', 'Oven times', 96, 94, 3, 'Partly', '2 strokes of a kind that is not known yet. The original page is kept in the import folder.'],
  ['Cat', 'House rules', 241, 241, 2, 'Complete'],
  ['Cat', 'Vet', null, null, null, 'Not readable', 'This section is locked with a password. Unlock it in OneNote, remove the password and export it again.'],
];

const ANSWERS = [
  { ask: 'When is a spring tide?', say: 'Twice a month, at new moon and at full moon. Sun, Earth and Moon are then in one line and pull the same way. Seven days later comes the smallest one, the neap tide.', from: ['spring'] },
  { ask: 'What must I still do before the trip?', say: 'Two things are open: ask when the tide gate opens, and charge the radio. You also wrote in red that the gate closes when the tide is out.', from: ['plan', 'table'] },
];
