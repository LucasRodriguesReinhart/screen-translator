// Monta as paginas de exemplo do site, em ingles: um quadrinho no computador e outro no celular, um livro, uma noticia, posts e uma receita.
// As ilustracoes e as fotos de artes/ foram geradas por inteligencia artificial para este site; os textos e os baloes sao postos aqui.
// Depois cada pagina passa pelo aplicativo de verdade (ver site/LEIA.md) e o resultado vai para site/img.
// Uso: node site/ferramentas/arte.mjs [PASTA] [parte do nome]
import { chromium } from 'playwright';
import { mkdirSync, readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const INK = '#0A0D18';
const art = name => `data:image/webp;base64,${readFileSync(resolve(here, 'artes', name + '.webp')).toString('base64')}`;
const n = v => +v.toFixed(1);

/** Um quadro: a parte da ilustracao que aparece em (x, y, w, h). focus diz que ponto da imagem fica no centro, de 0 a 100. */
const panel = (name, x, y, w, h, focus = '50% 50%', zoom = 1) => `<div class="quadro" style="left:${x}px;top:${y}px;width:${w}px;height:${h}px"><img src="${art(name)}" style="object-position:${focus};transform:scale(${zoom});transform-origin:${focus}"></div>`;

/** Um balao com o texto dentro. A cauda sai da borda e aponta para tail. */
function balloon(cx, cy, rx, ry, text, size, tail, o = {}) {
  const lines = text.split('\n'), lh = size * 1.16;
  let shape;
  if (o.shout) {
    // Grito: pontas longas e curtas alternadas, com o miolo folgado para o texto.
    const c = 18, long = [1.5, 1.32, 1.42, 1.28, 1.56, 1.34], points = [];
    for (let i = 0; i < c * 2; i++) { const a = Math.PI * i / c - 1.3, k = i % 2 ? long[(i >> 1) % 6] : 1.08; points.push(`${n(cx + rx * k * Math.cos(a))},${n(cy + ry * k * Math.sin(a))}`); }
    shape = `<polygon points="${points.join(' ')}"/>`;
  } else {
    // Superelipse: mais cheia que a elipse, como nos webtoons, e o texto respira.
    const at = a => { const c = Math.cos(a), s = Math.sin(a), e = 2 / 2.35; return [cx + rx * Math.sign(c) * Math.abs(c) ** e, cy + ry * Math.sign(s) * Math.abs(s) ** e]; };
    const aim = Math.atan2((tail[1] - cy) / ry, (tail[0] - cx) / rx), half = o.tail || .13, points = [];
    for (let i = 0; i <= 120; i++) points.push(at(aim + half + (Math.PI * 2 - half * 2) * i / 120));
    const [ax, ay] = points[120], [bx, by] = points[0], bend = o.bend ?? 14, mx = (ax + bx) / 2, my = (ay + by) / 2, d = Math.hypot(tail[0] - mx, tail[1] - my), nx = -(tail[1] - my) / d * bend, ny = (tail[0] - mx) / d * bend;
    shape = `<path d="M${points.map(p => p.map(n).join(',')).join(' L')} Q${n((ax + tail[0]) / 2 + nx)},${n((ay + tail[1]) / 2 + ny)} ${tail[0]},${tail[1]} Q${n((bx + tail[0]) / 2 + nx)},${n((by + tail[1]) / 2 + ny)} ${n(bx)},${n(by)} Z"/>`;
  }
  return `<g fill="#fff" stroke="${INK}" stroke-width="${o.line || 4.5}" stroke-linejoin="round">${shape}</g>` + lines.map((l, i) => `<text x="${cx}" y="${n(cy + (i - (lines.length - 1) / 2) * lh + size * .35)}" font-family="${o.font || 'Neue'}" font-size="${size}" text-anchor="middle" fill="${o.fill || INK}">${l}</text>`).join('');
}
const over = (w, h, body) => `<svg width="${w}" height="${h}" viewBox="0 0 ${w} ${h}">${body}</svg>`;
const page = (css, body) => `<style>${css}</style>${body}`;
const COMIC = '.quadro{position:absolute;overflow:hidden}.quadro img{width:100%;height:100%;object-fit:cover;display:block}svg{position:absolute;inset:0}';

/** Deitada, em quadros: a tela do computador. O primeiro quadro de baixo e estreito porque o celular do site fica na frente dele. */
const spread = () => page('body{background:#fff}' + COMIC, panel('farol', 20, 20, 1880, 660, '50% 25%')
  + panel('lente', 20, 700, 310, 480, '39% 30%', 1.25) + panel('avo', 350, 700, 765, 480, '60% 84%') + panel('menina', 1135, 700, 765, 480, '60% 78%')
  + over(1920, 1200,
    balloon(1488, 136, 244, 98, 'LOOK! THE LIGHT\nIS BACK!', 50, [1362, 404], { bend: 18 })
    + balloon(546, 712, 226, 122, 'NO ONE HAS\nLIVED THERE FOR\nTHIRTY YEARS.', 42, [636, 902], { bend: 10 })
    + balloon(1356, 708, 232, 108, 'THEN WHO TURNED\nON THE LIGHT?', 43, [1488, 872], { bend: -10 })));

/** Em pe, como um manhwa: a tela do celular. */
const strip = () => page('body{background:#fff}h1{margin:0;position:absolute;top:74px;left:0;width:1080px;text-align:center;font:600 37px Inter;color:#0B0B0F}' + COMIC,
  '<h1>Chapter 12: The Lighthouse</h1>' + panel('lente', 0, 150, 1080, 800, '52% 40%') + panel('olhos', 0, 970, 1080, 480, '50% 45%', 1.04) + panel('navio', 0, 1470, 1080, 870, '50% 70%')
  + over(1080, 2340,
    balloon(286, 296, 236, 112, "IT'S TURNING\nBY ITSELF...", 56, [610, 540], { bend: -18 })
    + balloon(368, 826, 236, 104, 'NO ONE\nIS UP HERE.', 54, [764, 800], { bend: 10 })
    + balloon(300, 1610, 238, 112, "WAIT, THERE'S\nA SHIP!", 54, [420, 1440], { bend: 14 })
    + balloon(786, 1772, 194, 96, 'WATCH OUT!', 75, [0, 0], { shout: true, font: 'Bangers', fill: '#0A4FD8' })));

const book = () => page(`body{background:#E9E2D2}main{width:1160px;margin:0 auto;height:1000px;background:#FBF6EA;padding:92px 130px;box-shadow:0 0 60px #0002}h1{font:700 54px/1.2 Livro;color:#2A2118;margin:0 0 36px}p{font:400 31px/1.6 Livro;color:#3A3026;margin:0 0 26px}`,
  `<main><h1>Chapter One</h1><p>Clara was twelve years old when she lit the lamp for the first time. Her father was sick, and someone had to do it.</p><p>“Are you afraid?” he asked. “Only of the stairs,” she answered, and he laughed.</p><p>That night, the sea was so quiet that she could hear her own heart. The storm had passed, but nobody in the village was asleep.</p><p>Then, far away, a small light blinked three times. Someone was answering.</p></main>`);

const news = () => page(`body{background:#fff}header{height:84px;border-bottom:1px solid #ddd;display:flex;align-items:center;justify-content:center;font:700 34px Merri;color:#111}main{display:grid;grid-template-columns:690px 1fr;gap:64px;padding:58px 84px 0}h5{font:800 22px Frank;color:#0A5BD8;margin:0 0 18px}h1{font:700 55px/1.2 Merri;color:#111;margin:0 0 26px}h2{font:400 27px/1.5 Frank;color:#444;margin:0 0 26px}small{font:600 19px Frank;color:#666}figure{margin:0}figure img{width:678px;height:700px;border-radius:6px;object-fit:cover;object-position:62% 60%;display:block}figcaption{font:400 21px/1.4 Frank;color:#555;margin-top:16px}p{font:400 25px/1.6 Merri;color:#222;margin:30px 0 0}`,
  `<header>Harbor</header><main><section><h5>Culture</h5><h1>The Lighthouse That Became a Library</h1><h2>Sailors have been leaving books at the door for forty years. Now there are more than nine thousand.</h2><small>5 min read</small><p>The first one arrived in a wooden box, with no name and no address. That same night, the keeper read it aloud to the children of the village.</p><p>“We never lock the door,” says Helen, who takes care of the place.</p></section><figure><img src="${art('biblioteca')}"><figcaption>${process.env.LEGENDA || 'The books follow the stairs up to the top of the tower.'}</figcaption></figure></main>`);

const posts = () => {
  const list = [
    ['Books', '3 h', '10 books everyone should read before turning 30', 'Number four completely changed the way I see my own family.', '#FF8A1F', 'livros', '50% 60%'],
    ['Manhwa', '5 h', 'Season 2 release date confirmed', 'The author posted the first page this morning.', '#0A66F0', 'menina', '68% 68%'],
    ['Travel', '8 h', 'I slept in a lighthouse for a week', 'No phone, no neighbors, and a lot of stairs.', '#12A5C8', 'biblioteca', '50% 90%'],
    ['Cooking', '9 h', 'Homemade ramen from scratch', 'It took me two days, but the broth was worth it.', '#E5483B', 'lamen', '50% 50%'],
  ];
  return page(`body{background:#F1F3F6}main{width:1300px;margin:0 auto;padding:34px 0}article{background:#fff;border-radius:20px;padding:24px 26px 24px 38px;margin:0 0 20px;display:grid;grid-template-columns:1fr 166px;gap:20px;align-items:center;height:218px}section{display:grid;gap:18px}div{display:flex;gap:14px;align-items:center;font:600 21px Inter;color:#3a3f47}i{width:38px;height:38px;border-radius:50%}span{color:#7a808a;font-weight:400}h1{font:700 36px/1.25 Inter;color:#111418;margin:4px 0 0}p{font:400 24px/1.45 Inter;color:#414750;margin:0}img{width:166px;height:166px;border-radius:14px;object-fit:cover}`,
    `<main>${list.map(([w, t, h, p, c, a, f]) => `<article><section><div><i style="background:${c}"></i>${w}<span>${t}</span></div><h1>${h}</h1><p>${p}</p></section><img src="${art(a)}" style="object-position:${f}"></article>`).join('')}</main>`);
};

const recipe = () => page(`body{background:#FFFDF9}main{display:grid;grid-template-columns:740px 1fr;height:1000px}img{width:740px;height:1000px;object-fit:cover;object-position:46% 50%;display:block}section{padding:92px 90px 0 84px}h5{font:700 24px Inter;color:#C24E00;margin:0 0 16px}h1{font:700 60px/1.16 Merri;color:#1E1710;margin:0 0 20px}small{font:500 25px Inter;color:#76695C}h2{font:700 32px Merri;color:#1E1710;margin:46px 0 18px}ul{margin:0;padding:0;list-style:none}li{font:400 28px/1.3 Inter;color:#352C24;padding:13px 0;border-bottom:2px solid #EFE7DB}p{font:400 28px/1.5 Inter;color:#352C24;margin:0}`,
  `<main><img src="${art('bolo')}"><section><h5>Recipes</h5><h1>My Grandmother’s Favorite Cake</h1><small>Ready in 50 minutes</small><h2>Ingredients</h2><ul><li>3 eggs</li><li>2 cups of sugar</li><li>1 cup of orange juice</li></ul><h2>Instructions</h2><p>Mix everything in a bowl. Bake for 40 minutes.</p></section></main>`);

const faces = [['Neue', 'comic-neue-latin-700-normal'], ['Bangers', 'bangers-latin-400-normal'], ['Livro', 'noto-serif-latin-400-normal', 400], ['Livro', 'noto-serif-latin-700-normal', 700], ['Merri', 'merriweather-latin-400-normal', 400], ['Merri', 'merriweather-latin-700-normal', 700], ['Frank', 'libre-franklin-latin-400-normal', 400], ['Frank', 'libre-franklin-latin-600-normal', 600], ['Frank', 'libre-franklin-latin-800-normal', 800], ['Inter', 'inter-latin-wght-normal', '100 900']]
  .map(([f, file, w]) => `@font-face{font-family:${f};src:url(http://fontes.local/${file}.woff2);${w ? `font-weight:${w}` : ''}}`).join('');

const out = resolve(process.argv[2] || 'saida'), only = process.argv[3];
mkdirSync(out, { recursive: true });
const browser = await chromium.launch();
for (const [name, w, h, make] of [['quadrinho-pc', 1920, 1200, spread], ['quadrinho-celular', 1080, 2340, strip], ['livro', 1600, 1000, book], ['noticia', 1600, 1000, news], ['posts', 1600, 1000, posts], ['receita', 1600, 1000, recipe]]) {
  if (only && !name.includes(only)) continue;
  const p = await browser.newPage({ viewport: { width: w, height: h } });
  await p.route('http://fontes.local/**', r => r.fulfill({ path: resolve(here, 'fontes', r.request().url().split('/').pop()), headers: { 'access-control-allow-origin': '*' } }));
  await p.setContent(`<!DOCTYPE html><meta charset="utf-8"><style>${faces}*{box-sizing:border-box}body{margin:0;width:${w}px;height:${h}px;overflow:hidden;position:relative}</style>${make()}`);
  await p.evaluate(() => Promise.all([document.fonts.ready, ...[...document.images].map(i => i.decode())]));
  await p.screenshot({ path: `${out}/${name}.png` });
  await p.close();
}
await browser.close();
