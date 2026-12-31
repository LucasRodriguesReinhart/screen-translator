// Desenha as paginas de exemplo do site: um quadrinho, um livro, uma noticia e uma lista de posts, em ingles.
// Tudo inventado e desenhado aqui. Depois elas passam pelo app de verdade (ver site/LEIA.md) e o resultado vai para site/img.
import { chromium } from 'playwright';
import { mkdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const INK = '#06133F';
const rnd = seed => () => (seed = (seed * 16807) % 2147483647) / 2147483647;
const n = v => +v.toFixed(1);

const DEFS = `
<linearGradient id="ceu" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#051548"/><stop offset=".45" stop-color="#0B3AA8"/><stop offset=".8" stop-color="#2C7BF2"/><stop offset="1" stop-color="#8CC0FF"/></linearGradient>
<linearGradient id="mar" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#1E62DB"/><stop offset=".4" stop-color="#0B3692"/><stop offset="1" stop-color="#04113C"/></linearGradient>
<linearGradient id="torre" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#FFFFFF"/><stop offset=".55" stop-color="#DCE9FF"/><stop offset="1" stop-color="#7FA8F0"/></linearGradient>
<linearGradient id="faixa" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#2F7DF6"/><stop offset=".55" stop-color="#0F54D6"/><stop offset="1" stop-color="#07328F"/></linearGradient>
<linearGradient id="rocha" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#12388F"/><stop offset="1" stop-color="#040E33"/></linearGradient>
<radialGradient id="brilho"><stop offset="0" stop-color="#FFF6DD"/><stop offset=".18" stop-color="#FFD27A"/><stop offset=".45" stop-color="#FF9A2E" stop-opacity=".65"/><stop offset="1" stop-color="#FF7A0F" stop-opacity="0"/></radialGradient>
<radialGradient id="pupila"><stop offset="0" stop-color="#7FB6FF"/><stop offset=".55" stop-color="#1F66E5"/><stop offset="1" stop-color="#07206B"/></radialGradient>
<linearGradient id="feixeD" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#FFE0A0" stop-opacity=".98"/><stop offset=".3" stop-color="#FFB347" stop-opacity=".78"/><stop offset="1" stop-color="#FF8A1F" stop-opacity=".22"/></linearGradient>
<linearGradient id="feixeE" x1="1" y1="0" x2="0" y2="0"><stop offset="0" stop-color="#FFE0A0" stop-opacity=".95"/><stop offset="1" stop-color="#FF8A1F" stop-opacity=".12"/></linearGradient>
<linearGradient id="nuvem" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#5E9DF8"/><stop offset="1" stop-color="#1650C4"/></linearGradient>
<linearGradient id="nuvemL" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#FFC670"/><stop offset=".6" stop-color="#C98A78"/><stop offset="1" stop-color="#2A62CF"/></linearGradient>
<pattern id="ponto" width="14" height="14" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><circle cx="7" cy="7" r="3.1" fill="#fff"/></pattern>
<linearGradient id="some" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#fff" stop-opacity="0"/><stop offset="1" stop-color="#fff"/></linearGradient>
<linearGradient id="someC" x1="0" y1="1" x2="0" y2="0"><stop offset="0" stop-color="#fff" stop-opacity="0"/><stop offset="1" stop-color="#fff"/></linearGradient>`;

let id = 0;
/** Uma forma com a borda acesa do lado da luz. */
const rim = (d, base, light, dx = 9, dy = 4, stroke = 6) => {
  const c = 'r' + ++id;
  return `<clipPath id="${c}"><path d="${d}"/></clipPath><g clip-path="url(#${c})"><path d="${d}" fill="${light}"/><path d="${d}" fill="${base}" transform="translate(${dx} ${dy})"/></g><path d="${d}" fill="none" stroke="${INK}" stroke-width="${stroke}" stroke-linejoin="round" stroke-linecap="round"/>`;
};

const stars = (w, h, count, seed) => { const r = rnd(seed); return Array.from({ length: count }, () => `<circle cx="${n(r() * w)}" cy="${n(r() ** 1.6 * h)}" r="${n(1 + r() * 2.6)}" fill="#fff" opacity="${n(.35 + r() * .6)}"/>`).join(''); };

/** Fileiras de ondas em bico, cada vez maiores e mais escuras perto de quem ve. */
function sea(x, y, w, h, seed, rows = 9) {
  const r = rnd(seed); let out = `<rect x="${x}" y="${y}" width="${w}" height="${h}" fill="url(#mar)"/>`;
  for (let i = 0; i < rows; i++) {
    const t = i / (rows - 1), cy = y + 10 + t ** 1.5 * h * .92, len = 50 + t * 190, amp = 7 + t * 34;
    let px = x - r() * len, d = `M${n(px)},${n(cy)}`; const crest = [];
    while (px < x + w + len) { const l = len * (.75 + r() * .5); d += ` q${n(l * .5)},${n(amp)} ${n(l)},0`; crest.push(px); px += l; }
    out += `<path d="${d} V${y + h} H${x - len} Z" fill="${['#2C74E8', '#1F62D8', '#184FBE', '#123F9F', '#0D3183', '#09256A', '#071C55', '#051544', '#040F36'][Math.round(t * 8)]}" opacity=".93"/>`;
    out += `<path d="${d}" fill="none" stroke="#DCEBFF" stroke-width="${n(1.5 + t * 4)}" opacity="${n(.45 + t * .35)}" stroke-linejoin="round"/>`;
    if (t > .3) out += crest.filter(() => r() > .55).map(c => `<path d="M${n(c - amp)},${n(cy + amp * .7)} q${n(amp)},${n(-amp * .5)} ${n(amp * 2)},0" fill="none" stroke="#9CC6FF" stroke-width="${n(1 + t * 3)}" stroke-linecap="round" opacity=".6"/>`).join('');
  }
  return out;
}

const cloud = (x, y, s, fill = 'url(#nuvem)', o = 1) => `<g transform="translate(${x} ${y}) scale(${s})" opacity="${o}"><path d="M-170,40 C-215,40 -222,-8 -178,-16 C-182,-62 -118,-78 -96,-46 C-76,-104 14,-108 34,-54 C66,-88 132,-68 128,-20 C176,-22 190,40 142,40 Z" fill="${fill}"/><path d="M-150,40 C-130,14 -92,12 -70,28 C-48,-2 6,-4 26,24 C52,4 98,10 112,40 Z" fill="#0C3EA8" opacity=".35"/></g>`;

/** O farol. (x, y) e o meio da base; a luz fica 590 acima, vezes s. */
function lighthouse(x, y, s) {
  const c = 'f' + ++id;
  const tower = 'M-84,0 L-52,-470 H52 L84,0 Z';
  return `<g transform="translate(${x} ${y}) scale(${s})">
<clipPath id="${c}"><path d="${tower}"/></clipPath>
<g clip-path="url(#${c})"><rect x="-90" y="-480" width="180" height="490" fill="url(#torre)"/>
<path d="M-90,-395 L90,-430 V-335 L-90,-300 Z M-90,-215 L90,-250 V-150 L-90,-115 Z M-90,-30 L90,-65 V20 H-90 Z" fill="url(#faixa)"/>
<path d="M30,-480 H90 V10 H52 Z" fill="#04103A" opacity=".28"/><path d="M-60,-480 L-88,10 H-76 L-48,-480 Z" fill="#fff" opacity=".7"/></g>
<path d="${tower}" fill="none" stroke="${INK}" stroke-width="7" stroke-linejoin="round"/>
<path d="M-15,-268 a15,15 0 0 1 30,0 V-232 H-15 Z M-15,-78 a15,15 0 0 1 30,0 V-42 H-15 Z" fill="#FFB347" stroke="${INK}" stroke-width="6"/>
<path d="M-78,-470 H78 L66,-446 H-66 Z" fill="#0F54D6" stroke="${INK}" stroke-width="7" stroke-linejoin="round"/>
<path d="M-74,-470 V-512 M-37,-470 V-512 M0,-470 V-512 M37,-470 V-512 M74,-470 V-512 M-78,-512 H78" stroke="${INK}" stroke-width="6" stroke-linecap="round"/>
<rect x="-40" y="-566" width="80" height="96" fill="#FFF1C9" stroke="${INK}" stroke-width="7"/><path d="M-14,-566 V-470 M14,-566 V-470" stroke="${INK}" stroke-width="4"/>
<path d="M-54,-564 C-46,-606 -22,-624 0,-628 C22,-624 46,-606 54,-564 Z" fill="url(#faixa)" stroke="${INK}" stroke-width="7" stroke-linejoin="round"/>
<path d="M0,-628 V-662" stroke="${INK}" stroke-width="7" stroke-linecap="round"/><circle cx="0" cy="-664" r="9" fill="#FF8A1F" stroke="${INK}" stroke-width="5"/></g>`;
}

/** A menina, de costas, apontando. Os pes ficam em (x, y). */
const girl = (x, y, s, point = true) => `<g transform="translate(${x} ${y}) scale(${s})">
${rim('M-34,-70 L-32,0 H-4 L-4,-70 Z M6,-70 L8,0 H36 L34,-70 Z', '#0B2A78', '#FF9A2E', 6, 0)}
<path d="M-40,2 h40 v-22 h-34 z M4,2 h40 l-4,-22 h-36 z" fill="#06133F"/>
${rim('M8,-252 C70,-318 118,-236 196,-292 C226,-312 256,-292 292,-318 L282,-262 C250,-242 222,-262 196,-238 C130,-186 78,-262 14,-226 Z', '#FF7A0F', '#FFD27A', 0, 8)}
${rim('M-46,-250 C-72,-180 -92,-120 -104,-62 C-50,-48 52,-48 100,-62 C90,-124 72,-190 48,-250 C20,-268 -20,-268 -46,-250 Z', '#EAF2FF', '#FFC670', 12, 3)}
<path d="M2,-240 C6,-180 6,-110 2,-54" stroke="#8FB4F2" stroke-width="5" fill="none"/><path d="M52,-226 C66,-170 80,-120 90,-66 C70,-58 54,-56 40,-56 C54,-110 58,-170 52,-226 Z" fill="#8FB4F2" opacity=".55"/>
${point ? rim('M-50,-246 C-84,-262 -128,-296 -170,-338 L-150,-362 C-112,-326 -66,-300 -24,-250 Z', '#EAF2FF', '#FFC670', 4, 10) + `<path d="M-168,-340 C-182,-344 -196,-364 -206,-384 C-200,-390 -194,-386 -184,-374 C-184,-384 -174,-384 -170,-376 C-162,-372 -152,-366 -150,-360 Z" fill="#F7CBA6" stroke="${INK}" stroke-width="5" stroke-linejoin="round"/>` : ''}
${rim('M-48,-262 C-30,-288 30,-288 48,-262 C40,-236 -40,-236 -48,-262 Z', '#FF7A0F', '#FFD27A', 3, 8)}
${rim('M-56,-322 C-64,-392 44,-404 58,-338 C64,-312 98,-306 128,-330 C116,-284 78,-262 44,-264 C10,-258 -46,-262 -56,-322 Z', '#0E2C80', '#FFB347', 9, 5)}
<path d="M-30,-350 C-10,-376 26,-374 38,-346 M-36,-318 C-30,-296 -10,-284 12,-284 M52,-312 C66,-296 88,-296 104,-306" stroke="#3C7BEA" stroke-width="5" fill="none" stroke-linecap="round"/></g>`;

/** O velho faroleiro, de costas, com a bengala. */
const keeper = (x, y, s) => `<g transform="translate(${x} ${y}) scale(${s})">
<path d="M108,-172 L124,0" stroke="${INK}" stroke-width="17" stroke-linecap="round"/><path d="M108,-172 L124,0" stroke="#C98A4B" stroke-width="8" stroke-linecap="round"/>
<path d="M-48,2 h46 v-26 h-38 z M8,2 h46 l-6,-26 h-40 z" fill="#06133F"/>
${rim('M-66,-296 C-96,-200 -104,-110 -104,-30 C-50,-14 50,-14 104,-30 C104,-110 98,-204 68,-296 C28,-318 -28,-318 -66,-296 Z', '#123C9E', '#FFA53E', 11, 2)}
<path d="M0,-290 V-24 M-70,-150 C-30,-140 34,-140 74,-150" stroke="#081F5F" stroke-width="6" fill="none"/>
${rim('M62,-288 C98,-270 116,-220 118,-176 L92,-166 C86,-204 74,-232 48,-250 Z', '#123C9E', '#2F7DF6', 6, 4)}
<circle cx="106" cy="-170" r="17" fill="#F7CBA6" stroke="${INK}" stroke-width="5"/>
${rim('M-50,-300 C-36,-330 36,-330 50,-300 C36,-280 -36,-280 -50,-300 Z', '#0B2A78', '#FFB347', 4, 6)}
${rim('M-48,-346 C-50,-302 50,-302 48,-346 Z', '#E8EEF9', '#FFD9A0', 9, 0)}
${rim('M-58,-350 C-66,-404 -30,-424 0,-424 C34,-424 66,-402 58,-350 C24,-338 -24,-338 -58,-350 Z', '#0F54D6', '#FFB347', 9, 6)}
<path d="M-58,-352 C-24,-338 24,-338 58,-352" stroke="${INK}" stroke-width="16" fill="none"/><path d="M-56,-353 C-24,-341 24,-341 56,-353" stroke="#FFB347" stroke-width="6" fill="none"/></g>`;

const ship = (x, y, s) => `<g transform="translate(${x} ${y}) rotate(-6) scale(${s})" stroke="${INK}" stroke-width="6" stroke-linejoin="round"><path d="M0,-62 V-170" stroke-width="7"/><path d="M8,-164 C62,-140 78,-100 76,-74 H8 Z" fill="#fff"/><path d="M-8,-150 C-44,-126 -58,-98 -58,-76 H-8 Z" fill="#CFE0FF"/><path d="M-104,-54 H112 L78,4 H-72 Z" fill="#FF8A1F"/><path d="M-94,-36 H101 L96,-26 H-88 Z" fill="#fff" stroke="none"/></g>`;

/** Um balao com o texto dentro. A cauda aponta para tail. */
function balloon(cx, cy, rx, ry, text, size, tail, o = {}) {
  const lines = text.split('\n'), lh = size * 1.14, a = Math.atan2(tail[1] - cy, tail[0] - cx), side = .2;
  const p = q => [n(cx + rx * .97 * Math.cos(q)), n(cy + ry * .97 * Math.sin(q))];
  const [ax, ay] = p(a - side), [bx, by] = p(a + side), mx = (cx + rx * Math.cos(a) * 1.15), my = (cy + ry * Math.sin(a) * 1.15);
  let body, tip = '';
  if (o.spike) {
    const r = rnd(o.spike), q = []; const c = 22;
    for (let i = 0; i < c * 2; i++) { const g = Math.PI * i / c - 1.2, k = (i % 2 ? 1.42 : 1.04) * (.94 + r() * .14); q.push(n(cx + rx * k * Math.cos(g)) + ',' + n(cy + ry * k * Math.sin(g))); }
    body = `<polygon points="${q.join(' ')}" fill="#fff" stroke="${INK}" stroke-width="8" stroke-linejoin="round"/>`;
  } else {
    body = `<path d="M${ax},${ay} Q${n(mx)},${n(my)} ${tail[0]},${tail[1]} Q${n(mx + 8)},${n(my + 6)} ${bx},${by} Z" fill="#fff" stroke="${INK}" stroke-width="7" stroke-linejoin="round"/><ellipse cx="${cx}" cy="${cy}" rx="${rx}" ry="${ry}" fill="#fff" stroke="${INK}" stroke-width="7"/>`;
    tip = `<path d="M${ax},${ay} Q${n(mx)},${n(my)} ${tail[0]},${tail[1]} Q${n(mx + 8)},${n(my + 6)} ${bx},${by} Z" fill="#fff"/>`;
  }
  return body + tip + lines.map((l, i) => `<text x="${cx}" y="${n(cy + (i - (lines.length - 1) / 2) * lh + size * .35)}" font-family="${o.font || 'Neue'}" font-size="${size}" text-anchor="middle" fill="${o.fill || '#000'}">${l}</text>`).join('');
}
const caption = (x, y, w, h, text, size) => { const l = text.split('\n'); return `<rect x="${x}" y="${y}" width="${w}" height="${h}" fill="#FFF3DC" stroke="${INK}" stroke-width="7"/>` + l.map((t, i) => `<text x="${x + 30}" y="${n(y + h / 2 + (i - (l.length - 1) / 2) * size * 1.2 + size * .35)}" font-family="Neue" font-size="${size}" fill="#14204A">${t}</text>`).join(''); };

const svg = (w, h, body) => `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}"><defs>${DEFS}</defs>${body}</svg>`;
const burst = (cx, cy, r0, r1, count, seed, fill, o) => { const r = rnd(seed); return `<g opacity="${o}">` + Array.from({ length: count }, (_, i) => { const a = (i + r() * .8) / count * Math.PI * 2, w = .008 + r() * .03, s = r0 * (.85 + r() * .7); return `<path d="M${n(cx + s * Math.cos(a))},${n(cy + s * Math.sin(a))} L${n(cx + r1 * Math.cos(a - w))},${n(cy + r1 * Math.sin(a - w))} L${n(cx + r1 * Math.cos(a + w))},${n(cy + r1 * Math.sin(a + w))} Z" fill="${fill}"/>`; }).join('') + '</g>'; };

/** Pagina aberta, deitada: a tela do computador. */
function splash() {
  const lx = 470, ly = 842, s = .98, bx = lx, by = ly - 518 * s;
  return svg(1920, 1200, `<rect width="1920" height="1200" fill="url(#ceu)"/>${stars(1920, 620, 120, 11)}
${cloud(1500, 640, 1.9, 'url(#nuvem)', .75)}${cloud(980, 700, 1.4, 'url(#nuvem)', .7)}${cloud(120, 640, 1.5, 'url(#nuvem)', .8)}
<mask id="m1"><rect width="1920" height="800" fill="url(#some)"/></mask><rect width="1920" height="800" fill="url(#ponto)" mask="url(#m1)" opacity=".13"/>
<path d="M${bx + 34},${by - 30} L1920,-10 V470 L${bx + 34},${by + 34} Z" fill="url(#feixeD)"/><path d="M${bx - 34},${by - 28} L0,190 V470 L${bx - 34},${by + 30} Z" fill="url(#feixeE)"/>
${cloud(1330, 452, 1.15, 'url(#nuvemL)', .95)}${cloud(1790, 520, 1.5, 'url(#nuvemL)', .9)}
${sea(0, 780, 1920, 420, 5)}
<g opacity=".85">${[0, 1, 2, 3, 4, 5, 6].map(i => `<path d="M${1120 - i * 16},${806 + i * 26} h${230 + i * 34}" stroke="#FFB347" stroke-width="${5 + i}" stroke-linecap="round" stroke-dasharray="${60 + i * 12} ${26 + i * 9} ${24} ${30}" opacity="${n(.95 - i * .1)}"/>`).join('')}</g>
${ship(1236, 838, .62)}
<path d="M0,770 C90,742 150,800 236,790 C300,784 330,832 400,828 L560,836 C640,838 668,880 720,900 C770,920 764,980 822,1008 C872,1032 852,1092 912,1122 L960,1200 H0 Z" fill="url(#rocha)" stroke="${INK}" stroke-width="7"/>
<path d="M0,770 C90,742 150,800 236,790 C300,784 330,832 400,828 L560,836 C640,838 668,880 720,900 L640,912 C560,880 470,900 392,888 C300,880 260,846 180,850 C110,850 60,826 0,836 Z" fill="#2F74E6"/>
<path d="M392,888 L352,1010 L420,1200 M640,912 L600,1040 L690,1200 M180,850 L130,980 L170,1200" stroke="#061645" stroke-width="7" fill="none" opacity=".7"/>
<path d="M352,1010 L250,1200 H420 Z M600,1040 L520,1200 H690 Z" fill="#1A4BB0" opacity=".45"/>
<circle cx="${bx}" cy="${by}" r="330" fill="url(#brilho)"/>${lighthouse(lx, ly, s)}<circle cx="${bx}" cy="${by}" r="150" fill="url(#brilho)"/>
<path d="M1130,1200 C1160,1150 1220,1160 1262,1112 C1300,1070 1380,1096 1430,1076 C1540,1048 1650,1078 1740,1060 C1820,1046 1870,1066 1920,1050 V1200 Z" fill="#05123F" stroke="${INK}" stroke-width="7"/>
<path d="M1262,1112 C1300,1070 1380,1096 1430,1076 C1540,1048 1650,1078 1740,1060 C1820,1046 1870,1066 1920,1050 V1080 C1840,1090 1780,1084 1720,1094 C1620,1110 1520,1086 1440,1108 C1380,1124 1310,1104 1262,1132 Z" fill="#FF9A2E" opacity=".8"/>
${girl(1450, 1094, 1.06)}${keeper(1716, 1086, 1.0)}
${caption(56, 54, 610, 104, 'That night, the old lighthouse\nwoke up on its own.', 37)}
${balloon(1034, 194, 262, 134, 'LOOK! THE LIGHT\nIS BACK!', 56, [1236, 392])}
${balloon(1600, 270, 272, 152, 'NO ONE HAS\nLIVED THERE FOR\nTHIRTY YEARS.', 48, [1700, 520])}
${balloon(1000, 570, 250, 134, 'THEN WHO TURNED\nON THE LIGHT?', 46, [1290, 706])}`);
}

/** Pagina em pe, como um manhwa: a tela do celular. */
function strip() {
  const cx = 540, cy = 560;
  const A = `<clipPath id="pa"><rect x="0" y="150" width="1080" height="800"/></clipPath><g clip-path="url(#pa)"><rect y="150" width="1080" height="800" fill="#0A2C86"/>
<path d="M0,150 H1080 V950 H0 Z" fill="url(#ceu)"/>${stars(1080, 900, 60, 23)}
${burst(cx, cy, 250, 1100, 34, 9, '#FFB347', .5)}<circle cx="${cx}" cy="${cy}" r="640" fill="url(#brilho)"/>
<path d="M0,150 H64 V950 H0 Z M1016,150 H1080 V950 H1016 Z M330,150 h26 V830 h-26 Z M724,150 h26 V830 h-26 Z" fill="${INK}"/>
${[250, 214, 178, 142, 106].map((r, i) => `<ellipse cx="${cx}" cy="${cy}" rx="${r * .86}" ry="${r}" fill="${['#FF8A1F', '#FFA53E', '#FFC05E', '#FFDA94', '#FFF0CC'][i]}" stroke="${INK}" stroke-width="7"/>`).join('')}
<circle cx="${cx}" cy="${cy}" r="58" fill="#fff"/><path d="M${cx - 214},${cy} h112 M${cx + 102},${cy} h112" stroke="${INK}" stroke-width="6"/>
<path d="M280,828 H800 L850,950 H230 Z" fill="#0F54D6" stroke="${INK}" stroke-width="8"/><path d="M300,790 H780 V830 H300 Z" fill="#CFE0FF" stroke="${INK}" stroke-width="8"/>
<path d="M280,828 H440 L410,950 H230 Z" fill="#3C8DFF"/>
</g>`;
  const e = 1235;
  const B = `<clipPath id="pb"><rect x="0" y="984" width="1080" height="500"/></clipPath><g clip-path="url(#pb)"><rect y="984" width="1080" height="500" fill="#F2BE98"/>
<path d="M0,984 H1080 V1090 C760,1030 330,1040 0,1130 Z" fill="#D9927A" opacity=".55"/><path d="M700,984 H1080 V1484 H820 C900,1330 880,1130 700,984 Z" fill="#5C6FC0" opacity=".5"/>
<path d="M190,1262 C290,1120 460,1062 610,1082 C760,1102 850,1180 906,1282 C800,1372 640,1404 500,1392 C360,1380 260,1330 190,1262 Z" fill="#fff"/>
<clipPath id="olho"><path d="M190,1262 C290,1120 460,1062 610,1082 C760,1102 850,1180 906,1282 C800,1372 640,1404 500,1392 C360,1380 260,1330 190,1262 Z"/></clipPath>
<g clip-path="url(#olho)"><path d="M150,1040 H930 V1180 C760,1090 420,1080 190,1290 Z" fill="#9DB4E8" opacity=".6"/><circle cx="556" cy="${e}" r="156" fill="url(#pupila)" stroke="${INK}" stroke-width="12"/><circle cx="556" cy="${e}" r="70" fill="#04103A"/>
<clipPath id="iris"><circle cx="556" cy="${e}" r="150"/></clipPath><path clip-path="url(#iris)" d="M556,1128 L720,1070 V1216 L556,1160 Z M556,1128 L390,1086 V1196 L556,1160 Z" fill="#FFB347" opacity=".95"/><path d="M536,1156 L528,1300 H584 L576,1156 Z" fill="#FFE9C2"/><path d="M533,1196 L580,1188 V1216 L531,1224 Z M530,1252 L582,1244 V1272 L529,1280 Z" fill="#FF8A1F"/><circle cx="556" cy="1144" r="24" fill="#FFF6DD"/>
<circle cx="632" cy="1300" r="22" fill="#fff" opacity=".9"/></g>
<path d="M176,1276 C280,1110 450,1046 612,1066 C772,1086 866,1166 926,1290 C850,1196 760,1130 606,1114 C450,1098 300,1150 176,1276 Z" fill="${INK}"/>
<path d="M880,1214 C920,1202 950,1180 976,1150 M846,1172 C880,1154 902,1130 920,1096 M900,1252 C944,1250 976,1238 1004,1216" stroke="${INK}" stroke-width="13" stroke-linecap="round" fill="none"/>
<path d="M260,1344 C360,1410 600,1440 800,1386" stroke="#8C4A45" stroke-width="8" fill="none" stroke-linecap="round"/>
<path d="M150,1080 C320,990 560,960 800,1010 L812,1036 C560,1000 330,1026 160,1104 Z" fill="${INK}"/>
<path d="M0,984 H150 C90,1090 60,1200 78,1330 C40,1260 10,1200 0,1180 Z M930,984 H1080 V1420 C1070,1300 1040,1130 930,984 Z" fill="#0E2C80" stroke="${INK}" stroke-width="7"/><path d="M60,984 C30,1060 20,1120 26,1180 M1010,984 C1050,1070 1064,1160 1066,1260" stroke="#3C7BEA" stroke-width="7" fill="none"/>
</g>`;
  const hx = 290, hy = 1866;
  const C = `<clipPath id="pc"><rect x="0" y="1518" width="1080" height="822"/></clipPath><g clip-path="url(#pc)"><g transform="translate(0 1518)"><rect width="1080" height="500" fill="url(#ceu)"/>${stars(1080, 320, 50, 31)}</g>
${cloud(860, 1900, 1.5, 'url(#nuvem)', .8)}${cloud(120, 1930, 1.2, 'url(#nuvem)', .8)}
<path d="M${hx},${hy - 22} L1080,1610 V2080 L${hx},${hy + 24} Z" fill="url(#feixeD)"/>
${sea(0, 1970, 1080, 370, 17, 7)}
<g opacity=".9">${[0, 1, 2, 3, 4, 5].map(i => `<path d="M${640 - i * 20},${2010 + i * 34} h${260 + i * 40}" stroke="#FFB347" stroke-width="${7 + i * 1.5}" stroke-linecap="round" stroke-dasharray="${70 + i * 14} ${30 + i * 9} 28 34" opacity="${n(.95 - i * .11)}"/>`).join('')}</g>
${ship(800, 2160, 1.3)}
<path d="M0,2110 C90,2096 150,2126 220,2130 C330,2126 400,2156 430,2200 C450,2240 520,2280 540,2340 H0 Z" fill="url(#rocha)" stroke="${INK}" stroke-width="7"/><path d="M0,2110 C90,2096 150,2126 220,2130 C330,2126 400,2156 430,2200 C340,2172 260,2182 180,2172 C110,2168 50,2154 0,2160 Z" fill="#2F74E6"/>
<circle cx="${hx}" cy="${hy}" r="240" fill="url(#brilho)"/>${lighthouse(hx, 2150, .55)}<circle cx="${hx}" cy="${hy}" r="110" fill="url(#brilho)"/></g>`;
  return svg(1080, 2340, `<rect width="1080" height="2340" fill="#fff"/><rect width="1080" height="150" fill="#fff"/>
<text x="540" y="116" font-family="Inter" font-weight="600" font-size="38" text-anchor="middle" fill="#0B0B0F">Chapter 12: The Lighthouse</text>
${A}${B}${C}<path d="M0,150 H1080 M0,950 H1080 M0,984 H1080 M0,1484 H1080 M0,1518 H1080" stroke="${INK}" stroke-width="8"/>
${balloon(300, 296, 238, 112, "IT'S TURNING\nBY ITSELF...", 58, [470, 470])}
${balloon(812, 850, 236, 114, 'NO ONE\nIS UP HERE.', 52, [1010, 1010])}
${balloon(296, 1652, 236, 118, "WAIT, THERE'S\nA SHIP!", 54, [470, 1512])}
${balloon(770, 1764, 200, 104, 'WATCH OUT!', 72, [0, 0], { spike: 41, font: 'Bangers', fill: '#0A4FD8' })}`);
}

const page = (css, body) => `<style>${css}</style>${body}`;

const book = () => page(`body{background:#E9E2D2}main{width:1160px;margin:0 auto;height:1000px;background:#FBF6EA;padding:92px 130px;box-shadow:0 0 60px #0002}h1{font:700 54px/1.2 Livro;color:#2A2118;margin:0 0 36px}p{font:400 31px/1.6 Livro;color:#3A3026;margin:0 0 26px}`,
  `<main><h1>Chapter One</h1><p>Clara was twelve years old when she lit the lamp for the first time. Her father was sick, and someone had to do it.</p><p>“Are you afraid?” he asked. “Only of the stairs,” she answered, and he laughed.</p><p>That night, the sea was so quiet that she could hear her own heart. The storm had passed, but nobody in the village was asleep.</p><p>Then, far away, a small light blinked three times. Someone was answering.</p></main>`);

const news = () => page(`body{background:#fff}header{height:84px;border-bottom:1px solid #ddd;display:flex;align-items:center;justify-content:center;font:700 34px Merri;color:#111}main{display:grid;grid-template-columns:690px 1fr;gap:64px;padding:58px 84px 0}h5{font:800 22px Frank;color:#0A5BD8;margin:0 0 18px}h1{font:700 55px/1.2 Merri;color:#111;margin:0 0 26px}h2{font:400 27px/1.5 Frank;color:#444;margin:0 0 26px}small{font:600 19px Frank;color:#666}figure{margin:0}figure div{width:678px;height:640px;border-radius:6px;overflow:hidden}figcaption{font:400 19px/1.4 Frank;color:#555;margin-top:16px}p{font:400 25px/1.6 Merri;color:#222;margin:30px 0 0}`,
  `<header>Harbor</header><main><section><h5>Culture</h5><h1>The Lighthouse That Became a Library</h1><h2>Sailors have been leaving books at the door for forty years. Now there are more than nine thousand.</h2><small>5 min read</small><p>The first one arrived in a wooden box, with no name and no address. That same night, the keeper read it aloud to the children of the village.</p><p>“We never lock the door,” says Helen, who takes care of the place.</p></section><figure><div>${splashCrop()}</div><figcaption>The old tower still guides ships home every night.</figcaption></figure></main>`);
function splashCrop() {
  const lx = 330, ly = 520, bx = lx, by = ly - 518 * .62;
  return svg(678, 640, `<rect width="678" height="640" fill="url(#ceu)"/>${stars(678, 300, 40, 71)}${cloud(560, 330, .8, 'url(#nuvem)', .8)}${cloud(90, 350, .8, 'url(#nuvem)', .8)}<path d="M${bx},${by - 18} L678,20 V260 L${bx},${by + 20} Z" fill="url(#feixeD)"/><path d="M${bx},${by - 18} L0,70 V230 L${bx},${by + 20} Z" fill="url(#feixeE)"/>${sea(0, 450, 678, 190, 9, 6)}<g transform="translate(0 50)"><path d="M90,590 C150,480 220,470 300,462 C400,458 480,480 580,590 Z" fill="url(#rocha)" stroke="${INK}" stroke-width="5"/><path d="M150,512 C200,476 240,470 300,462 C400,458 440,474 490,508 C420,486 330,486 260,492 C220,496 190,504 150,520 Z" fill="#2F74E6"/></g><circle cx="${bx}" cy="${by}" r="190" fill="url(#brilho)"/>${lighthouse(lx, ly, .62)}<circle cx="${bx}" cy="${by}" r="80" fill="url(#brilho)"/>`);
}

const posts = () => {
  const list = [
    ['Books', '3 h', '10 books everyone should read before turning 30', 'Number four completely changed the way I see my own family.', '#FF8A1F'],
    ['Manhwa', '5 h', 'Season 2 release date confirmed', 'The author posted the first page this morning.', '#0A66F0'],
    ['Travel', '8 h', 'I slept in a lighthouse for a week', 'No phone, no neighbors, and a lot of stairs.', '#12A5C8'],
    ['Cooking', '9 h', 'Homemade ramen from scratch', 'It took me two days, but the broth was worth it.', '#E5483B'],
  ];
  return page(`body{background:#F1F3F6}main{width:1120px;margin:0 auto;padding:36px 0}article{background:#fff;border-radius:18px;padding:30px 38px;margin:0 0 22px;display:grid;grid-template-columns:1fr;gap:12px;min-height:204px}div{display:flex;gap:14px;align-items:center;font:600 21px Inter;color:#3a3f47}i{width:38px;height:38px;border-radius:50%}span{color:#7a808a;font-weight:400}h1{font:700 34px/1.25 Inter;color:#111418;margin:4px 0 0}p{font:400 25px/1.45 Inter;color:#414750;margin:0}`,
    `<main>${list.map(([w, t, h, p, c]) => `<article><div><i style="background:${c}"></i>${w}<span>${t}</span></div><h1>${h}</h1><p>${p}</p></article>`).join('')}</main>`);
};

const recipe = () => page(`body{background:#FFF7EA}main{display:grid;grid-template-columns:720px 1fr;height:1000px}section{padding:92px 90px 0 80px}h5{font:700 24px Inter;color:#C24E00;margin:0 0 16px}h1{font:700 62px/1.16 Merri;color:#2A1503;margin:0 0 20px}small{font:500 25px Inter;color:#7A5B40}h2{font:700 32px Merri;color:#2A1503;margin:46px 0 18px}ul{margin:0;padding:0;list-style:none}li{font:400 28px/1.3 Inter;color:#3B2614;padding:13px 0;border-bottom:2px solid #F0DFC6}p{font:400 28px/1.5 Inter;color:#3B2614;margin:0}`,
  `<main><div>${cake()}</div><section><h5>Recipes</h5><h1>My Grandmother’s Favorite Cake</h1><small>Ready in 50 minutes</small><h2>Ingredients</h2><ul><li>3 eggs</li><li>2 cups of sugar</li><li>1 cup of orange juice</li></ul><h2>Instructions</h2><p>Mix everything in a bowl. Bake for 40 minutes.</p></section></main>`);
function cake() {
  const slice = (x, y, r, k = 1) => `<g transform="translate(${x} ${y}) scale(1 ${k})"><circle r="${r}" fill="#FF8A1F" stroke="${INK}" stroke-width="7"/><circle r="${r * .84}" fill="#FFE3B0"/>${Array.from({ length: 8 }, (_, i) => `<path transform="rotate(${i * 45})" d="M0,${n(-r * .1)} L${n(-r * .26)},${n(-r * .66)} Q0,${n(-r * .86)} ${n(r * .26)},${n(-r * .66)} Z" fill="#FFA53E" stroke="#FF8A1F" stroke-width="3" stroke-linejoin="round"/>`).join('')}</g>`;
  const orange = (x, y, r) => `<g transform="translate(${x} ${y})"><circle r="${r}" fill="#FF8A1F"/><path d="M${n(-r * .7)},${n(r * .5)} A${r},${r} 0 0 0 ${r},0 A${n(r * 1.2)},${n(r * 1.2)} 0 0 1 ${n(-r * .7)},${n(r * .5)} Z" fill="#E05F00"/><circle r="${r}" fill="none" stroke="${INK}" stroke-width="7"/><path d="M${n(-r * .55)},${n(-r * .4)} Q${n(-r * .3)},${n(-r * .72)} ${n(r * .02)},${n(-r * .7)}" stroke="#FFD27A" stroke-width="10" fill="none" stroke-linecap="round"/><path d="M0,${n(-r * .9)} C10,${n(-r * 1.4)} 60,${n(-r * 1.6)} 108,${n(-r * 1.45)} C96,${n(-r * 1.05)} 50,${n(-r * .85)} 0,${n(-r * .9)} Z" fill="#2F7DF6" stroke="${INK}" stroke-width="7" stroke-linejoin="round"/></g>`;
  return svg(720, 1000, `<rect width="720" height="1000" fill="#0A4FD8"/><circle cx="360" cy="430" r="330" fill="#2F7DF6"/><mask id="mb"><rect width="720" height="720" fill="url(#someC)"/></mask><rect width="720" height="720" fill="url(#ponto)" mask="url(#mb)" opacity=".2"/>
<path d="M0,770 H720 V1000 H0 Z" fill="#FFF3DC" stroke="${INK}" stroke-width="7"/><path d="M0,770 H720 V806 H0 Z" fill="#FFD9A0"/>
<path d="M326,640 H394 L410,822 H310 Z" fill="#DCE9FF" stroke="${INK}" stroke-width="7" stroke-linejoin="round"/><path d="M366,640 H394 L410,822 H372 Z" fill="#7FA8F0" opacity=".6"/><ellipse cx="360" cy="828" rx="136" ry="26" fill="#fff" stroke="${INK}" stroke-width="7"/>
<ellipse cx="360" cy="632" rx="290" ry="42" fill="#fff" stroke="${INK}" stroke-width="7"/><path d="M84,640 C140,682 580,682 636,640 C620,676 480,690 360,690 C240,690 100,676 84,640 Z" fill="#9DBDF6" stroke="${INK}" stroke-width="7" stroke-linejoin="round"/>
<path d="M146,408 C146,360 574,360 574,408 V596 C574,646 146,646 146,596 Z" fill="#F2A64B" stroke="${INK}" stroke-width="8"/><path d="M470,378 C540,384 574,394 574,408 V596 C574,622 530,636 470,642 Z" fill="#C9702A" opacity=".55"/><path d="M146,506 C200,540 520,540 574,506" stroke="#FFF3DC" stroke-width="20" fill="none"/>
<path d="M140,402 C140,346 580,346 580,402 C580,430 566,436 560,470 C556,500 520,500 518,468 C516,440 480,446 478,476 C476,530 430,530 430,480 C430,448 392,448 390,470 C388,498 350,496 350,468 C350,444 312,444 310,484 C308,546 256,540 258,486 C258,452 222,450 220,474 C216,504 178,498 176,466 C172,436 140,430 140,402 Z" fill="#fff" stroke="${INK}" stroke-width="8" stroke-linejoin="round"/><ellipse cx="360" cy="398" rx="192" ry="26" fill="#DCE9FF"/>
${slice(268, 340, 78)}${slice(452, 340, 78)}${slice(360, 312, 90)}
${orange(128, 850, 84)}${slice(566, 872, 94)}`);
}

const faces = [['Neue', 'comic-neue-latin-700-normal'], ['Bangers', 'bangers-latin-400-normal'], ['Livro', 'noto-serif-latin-400-normal', 400], ['Livro', 'noto-serif-latin-700-normal', 700], ['Merri', 'merriweather-latin-400-normal', 400], ['Merri', 'merriweather-latin-700-normal', 700], ['Frank', 'libre-franklin-latin-400-normal', 400], ['Frank', 'libre-franklin-latin-600-normal', 600], ['Frank', 'libre-franklin-latin-800-normal', 800], ['Inter', 'inter-latin-wght-normal', '100 900']]
  .map(([f, file, w]) => `@font-face{font-family:${f};src:url(http://fontes.local/${file}.woff2);${w ? `font-weight:${w}` : ''}}`).join('');

const out = resolve(process.argv[2] || 'saida'), only = process.argv[3];
mkdirSync(out, { recursive: true });
const browser = await chromium.launch();
for (const [name, w, h, make] of [['quadrinho-pc', 1920, 1200, splash], ['quadrinho-celular', 1080, 2340, strip], ['livro', 1600, 1000, book], ['noticia', 1600, 1000, news], ['posts', 1600, 1000, posts], ['receita', 1600, 1000, recipe]]) {
  if (only && !name.includes(only)) continue;
  const p = await browser.newPage({ viewport: { width: w, height: h } });
  await p.route('http://fontes.local/**', r => r.fulfill({ path: resolve(here, 'fontes', r.request().url().split('/').pop()), headers: { 'access-control-allow-origin': '*' } }));
  await p.setContent(`<!DOCTYPE html><meta charset="utf-8"><style>${faces}*{box-sizing:border-box}body{margin:0;width:${w}px;height:${h}px;overflow:hidden}svg{display:block}</style>${make()}`);
  await p.evaluate(() => document.fonts.ready);
  await p.screenshot({ path: `${out}/${name}.png` });
  await p.close();
}
await browser.close();
