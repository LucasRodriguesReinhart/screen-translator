// O sinal do programa: um "a" que tambem e um balao de fala (o pe dele e o rabicho) com o til em laranja, o acento que faz o texto
// virar portugues. Daqui saem todos os lugares em que ele aparece: node tools/icone/gerar.js (precisa do Playwright).
//   tools/icone/icone.svg, docs/icone.png, src/TelaTradutor.App/app.ico, o recurso "Marca" do Theme.xaml e os icones do Android.
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const root = path.join(__dirname, '../..'), write = (file, body) => fs.writeFileSync(path.join(root, file), body);

// Numa caixa de 100.
const TILE = 'M0,31 C0,9 9,0 31,0 H69 C91,0 100,9 100,31 V69 C100,91 91,100 69,100 H31 C9,100 0,91 0,69 Z';
const LETTER = 'M43,36.5 C50,36.5 55.6,39 59.6,43.4 C60.2,39.4 62.6,37 66.6,37 C71.2,37 73.9,39.8 73.9,44.4 V67.4 C73.9,75.6 77.4,81.2 84.4,85.2 C86.4,86.4 85.7,89.2 83.3,89.2 C74.6,89.2 67.4,86.6 62.6,80.6 C57.8,85.2 51,87.8 43,87.8 C28.4,87.8 17.6,76.8 17.6,62.1 C17.6,47.4 28.4,36.5 43,36.5 Z ' +
  'M45.7,50 C38.6,50 33.5,55 33.5,62.1 C33.5,69.2 38.6,74.2 45.7,74.2 C52.8,74.2 57.9,69.2 57.9,62.1 C57.9,55 52.8,50 45.7,50 Z';
const TILDE = 'M20.6,27.5 C22.5,16.5 29,9.8 37,9.8 C42.8,9.8 46.6,12.6 50.4,15.2 C53.6,17.4 56,18.7 58.6,18.7 C62.6,18.7 65,15.8 66.6,11.4 C67.4,9.2 72.2,9.6 72.2,12.6 C71.2,23.6 65.4,31 57,31 C51.2,31 47.4,28.2 43.6,25.6 C40.4,23.4 38,22.1 35.4,22.1 C31.2,22.1 28.6,25.2 26.6,29.6 C25.4,32 20.2,30.8 20.6,27.5 Z';
const BLUE = ['#3C8DFF', '#0A4FD8'], PAPER = ['#FFFFFF', '#DCE9FF'], ORANGE = ['#FFB347', '#FF7A0F'], SHADE = '#07328F';
const CENTER = [51.8, 49.5];

/** O caminho em outra escala e lugar. So M, C, H, V e Z, com numeros absolutos. */
function move(text, scale, dx, dy, digits = 2) {
  let command = '', index = 0;
  return text.replace(/([MCHVZ])|(-?\d+(?:\.\d+)?)/g, (all, letter, number) => {
    if (letter) { command = letter; index = 0; return letter; }
    const flat = command === 'H' || command !== 'V' && index++ % 2 === 0;
    return String(+(number * scale + (flat ? dx : dy)).toFixed(digits));
  });
}
/** A reticula das paginas de quadrinho, do canto para dentro: [x, y, raio]. */
function dots(size, corner, reach, step) {
  const all = [];
  for (let row = 0; row * step * .864 < size + step; row++)
    for (let column = 0; column * step < size + step; column++) {
      const x = column * step + (row % 2) * step / 2, y = row * step * .864, radius = (1 - Math.hypot(x - corner, y - corner) / reach) * step * .545;
      if (radius > step * .07) all.push([+x.toFixed(1), +y.toFixed(1), +radius.toFixed(2)]);
    }
  return all;
}
const round = ([x, y, r]) => `M${+(x - r).toFixed(2)},${y}a${r},${r} 0 1,0 ${+(2 * r).toFixed(2)},0a${r},${r} 0 1,0 ${-(2 * r).toFixed(2)},0Z`;
const RASTER = dots(100, 104, 80, 6.6).map(round).join('');
const gradient = (id, [from, to], end = 'x2="0" y2="1"') => `<linearGradient id="${id}" x1="0" y1="0" ${end}><stop offset="0" stop-color="${from}"/><stop offset="1" stop-color="${to}"/></linearGradient>`;

const svg = `<!-- Feito por gerar.js. -->
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">
  <defs>${gradient('b', BLUE)}${gradient('p', PAPER)}${gradient('o', ORANGE, 'x2="1" y2="1"')}<clipPath id="c"><path d="${TILE}"/></clipPath></defs>
  <g clip-path="url(#c)">
    <path fill="url(#b)" d="${TILE}"/>
    <path fill="#fff" fill-opacity=".16" d="${RASTER}"/>
    <path fill="${SHADE}" fill-opacity=".32" fill-rule="evenodd" d="${move(LETTER, 1, 0, 3.4)}"/>
    <path fill="${SHADE}" fill-opacity=".32" d="${move(TILDE, 1, 0, 3.4)}"/>
    <path fill="url(#p)" fill-rule="evenodd" d="${LETTER}"/>
    <path fill="url(#o)" d="${TILDE}"/>
  </g>
</svg>
`;
// Ate 24 px: so a letra e o til, maiores. A reticula e a sombra virariam sujeira.
const small = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100"><defs>${gradient('b', BLUE)}</defs><path fill="url(#b)" d="${TILE}"/>` +
  `<path fill="#fff" fill-rule="evenodd" d="${move(LETTER, 1.1, 50 - 1.1 * CENTER[0], 51 - 1.1 * CENTER[1])}"/>` +
  `<path fill="#FF9A2E" stroke="#FF9A2E" stroke-width="3" d="${move(TILDE, 1.1, 50 - 1.1 * CENTER[0], 48.5 - 1.1 * CENTER[1])}"/></svg>`;

const XML = '<?xml version="1.0" encoding="utf-8"?>\n<!-- Feito por tools/icone/gerar.js. -->\n';
const vector = (size, body, more = '') => `${XML}<vector xmlns:android="http://schemas.android.com/apk/res/android"${more} android:width="${size}dp" android:height="${size}dp" android:viewportWidth="${size}" android:viewportHeight="${size}">\n${body}</vector>\n`;
const AAPT = ' xmlns:aapt="http://schemas.android.com/aapt"';
const painted = (data, [from, to], [x1, y1, x2, y2], rule = '') => `    <path${rule} android:pathData="${data}">\n        <aapt:attr name="android:fillColor"><gradient android:startX="${x1}" android:startY="${y1}" android:endX="${x2}" android:endY="${y2}" android:startColor="${from}" android:endColor="${to}" /></aapt:attr>\n    </path>\n`;
const plain = (data, color, rule = '', alpha = 1) => `    <path android:fillColor="${color}"${alpha < 1 ? ` android:fillAlpha="${alpha}"` : ''}${rule} android:pathData="${data}" />\n`;
const HOLES = ' android:fillType="evenOdd"';

// No Android o sistema corta o icone na forma dele: a letra fica dentro do circulo de 66 que ele nunca corta.
const s = .62, dx = +(54 - s * CENTER[0]).toFixed(2), dy = +(54 - s * CENTER[1]).toFixed(2), at = (x, y) => [+(x * s + dx).toFixed(1), +(y * s + dy).toFixed(1)];
const front = move(LETTER, s, dx, dy), top = move(TILDE, s, dx, dy);
write('android/app/src/main/res/drawable/icone_fundo.xml', vector(108, painted('M0,0H108V108H0Z', BLUE, [54, 18, 54, 90]) + plain(dots(108, 94, 58, 4.8).map(round).join(''), '#FFFFFF', '', .16), AAPT));
write('android/app/src/main/res/drawable/icone_frente.xml', vector(108, plain(move(LETTER, s, dx, dy + 2.1), SHADE, HOLES, .32) + plain(move(TILDE, s, dx, dy + 2.1), SHADE, '', .32) +
  painted(front, PAPER, [54, at(0, 36)[1], 54, at(0, 89)[1]], HOLES) + painted(top, ORANGE, [...at(20, 10), ...at(72, 31)]), AAPT));
write('android/app/src/main/res/drawable/icone_uma_cor.xml', vector(108, plain(`${front} ${top}`, '#FFFFFF', HOLES)));
const k = .256, [letter, tilde] = [LETTER, TILDE].map(shape => move(shape, k, 12 - k * CENTER[0], 12 - k * CENTER[1]));
write('android/app/src/main/res/drawable/sinal.xml', vector(24, plain(`${letter} ${tilde}`, '#FFFFFF', HOLES)));

// Os desenhos dentro dos programas.
function swap(file, begin, end, body) {
  const full = path.join(root, file), text = fs.readFileSync(full, 'utf8'), from = text.indexOf(begin), to = text.indexOf(end, from + begin.length);
  if (from < 0 || to < 0) throw new Error(`${file}: falta "${begin}"`);
  fs.writeFileSync(full, text.slice(0, from + begin.length) + body + text.slice(to));
}
const crlf = fs.readFileSync(path.join(root, 'src/TelaTradutor.App/Brand/Theme.xaml'), 'utf8').includes('\r\n') ? '\r\n' : '\n';
const brush = ([from, to], end) => `<LinearGradientBrush StartPoint="0,0" EndPoint="${end}"><GradientStop Color="${from}" Offset="0"/><GradientStop Color="${to}" Offset="1"/></LinearGradientBrush>`;
const shape = (data, paint, holes) => `<GeometryDrawing Geometry="${holes ? '' : 'F1 '}${data}"${paint.startsWith('<') ? `><GeometryDrawing.Brush>${paint}</GeometryDrawing.Brush></GeometryDrawing>` : ` Brush="${paint}"/>`}`;
swap('src/TelaTradutor.App/Brand/Theme.xaml', '<DrawingImage x:Key="Marca">', '</DrawingImage>', ['', '        <DrawingImage.Drawing>', '            <DrawingGroup>',
  '                ' + shape(TILE, brush(BLUE, '0,1')), '                ' + shape(LETTER, brush(PAPER, '0,1'), true), '                ' + shape(TILDE, brush(ORANGE, '1,1')),
  '            </DrawingGroup>', '        </DrawingImage.Drawing>', '    '].join(crlf));
swap('android/app/src/main/kotlin/com/lnstudios/telatradutor/ui/Icons.kt', '"marca" to ("" to "', '"', letter);
swap('android/app/src/main/kotlin/com/lnstudios/telatradutor/ui/Icons.kt', '"til" to ("" to "', '"', tilde);

write('tools/icone/icone.svg', svg);
(async () => {
  const sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256], browser = await chromium.launch(), images = [];
  const picture = async (body, size) => {
    const page = await browser.newPage({ viewport: { width: size, height: size }, deviceScaleFactor: 1 });
    await page.setContent(`<style>*{margin:0}svg{display:block;width:${size}px;height:${size}px}</style>` + body);
    const image = await page.screenshot({ omitBackground: true });
    await page.close();
    return image;
  };
  for (const size of sizes) images.push(await picture(size <= 24 ? small : svg, size));
  write('docs/icone.png', await picture(svg, 512));
  await browser.close();
  // ICO com PNG dentro: cabecalho, uma entrada de 16 bytes por tamanho e as imagens em seguida.
  const head = Buffer.alloc(6 + 16 * sizes.length);
  head.writeUInt16LE(1, 2); head.writeUInt16LE(sizes.length, 4);
  let place = head.length;
  sizes.forEach((size, i) => {
    const entry = 6 + 16 * i;
    head[entry] = head[entry + 1] = size & 255;
    head.writeUInt16LE(1, entry + 4); head.writeUInt16LE(32, entry + 6);
    head.writeUInt32LE(images[i].length, entry + 8); head.writeUInt32LE(place, entry + 12);
    place += images[i].length;
  });
  write('src/TelaTradutor.App/app.ico', Buffer.concat([head, ...images]));
})();
