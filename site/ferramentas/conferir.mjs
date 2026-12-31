// Confere um site montado: node site/ferramentas/conferir.mjs PASTA
// Todo arquivo citado existe, todo #lugar existe, toda imagem tem alt e tamanho, e nenhum {{valor}} sobrou.
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';

const folder = process.argv[2], wrong = [], used = new Set();
const pages = readdirSync(folder).filter(f => f.endsWith('.html'));
const ids = Object.fromEntries(pages.map(p => [p, new Set([...readFileSync(join(folder, p), 'utf8').matchAll(/\sid="([^"]+)"/g)].map(m => m[1]))]));
for (const page of pages) {
  const html = readFileSync(join(folder, page), 'utf8');
  for (const [, key] of html.matchAll(/\{\{(\w+)\}\}/g)) wrong.push(`${page}: sobrou {{${key}}}`);
  for (const [, link] of html.matchAll(/\s(?:href|src|srcset)="([^"]*)"/g)) {
    if (/^(https?:|mailto:|data:)/.test(link)) continue;
    const [path, place] = link.split('#'), file = path === '' ? page : path === './' ? 'index.html' : path;
    used.add(file);
    if (!existsSync(join(folder, file))) wrong.push(`${page}: ${link} nao existe`);
    else if (place && !ids[file]?.has(place)) wrong.push(`${page}: ${link} nao leva a lugar nenhum`);
  }
  for (const [tag] of html.matchAll(/<img\b[^>]*>/g)) for (const need of ['alt', 'width', 'height']) if (!new RegExp(`\\s${need}="`).test(tag)) wrong.push(`${page}: imagem sem ${need}: ${tag.slice(0, 80)}`);
  const all = [...html.matchAll(/\sid="([^"]+)"/g)].map(m => m[1]);
  for (const id of all) if (all.indexOf(id) !== all.lastIndexOf(id)) wrong.push(`${page}: id repetido ${id}`);
}
for (const [, link] of readFileSync(join(folder, 'estilo.css'), 'utf8').matchAll(/url\((?!["']?data:)["']?([^"')]+)/g)) if (!existsSync(join(folder, link))) wrong.push(`estilo.css: ${link} nao existe`);
const index = readFileSync(join(folder, 'index.html'), 'utf8');
for (const image of readdirSync(join(folder, 'img'))) if (!index.includes(`img/${image}`)) wrong.push(`img/${image} nao e usada`);
console.log(wrong.length ? wrong.join('\n') : `${pages.length} paginas conferidas, nada errado`);
process.exit(wrong.length ? 1 : 0);
