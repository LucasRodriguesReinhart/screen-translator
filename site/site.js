{
  const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const $ = id => document.getElementById(id);

  // O aparelho de quem visita vem primeiro.
  if (/Windows/.test(navigator.userAgent) && $('acoes')) {
    const [first, second] = $('acoes').children;
    first.classList.add('vazado'); second.classList.remove('vazado'); second.after(first);
    $('cartoes').append($('cartoes').firstElementChild);
  }

  // O menu do celular.
  const bar = $('topo'), opener = $('abre');
  const menu = open => { bar.classList.toggle('aberta', open); opener.setAttribute('aria-expanded', open); };
  opener.addEventListener('click', () => menu(!bar.classList.contains('aberta')));
  $('menu').addEventListener('click', e => e.target.closest('a') && menu(false));
  addEventListener('keydown', e => { if (e.key === 'Escape' && bar.classList.contains('aberta')) { menu(false); opener.focus(); } });

  // Comparar arrastando: --p diz quanto da pagina esta em portugues. De lado arrasta, para cima e para baixo a pagina rola.
  const stage = $('palco');
  const set = (box, p) => {
    (box.closest('.palco') || box).style.setProperty('--p', p);
    const range = box.querySelector('input'); if (range) range.value = p;
  };
  for (const box of document.querySelectorAll('[data-arrasta]')) {
    const range = box.querySelector('input');
    if (range) { set(box, range.value); range.addEventListener('input', () => set(box, range.value)); }
    const move = e => { const r = box.getBoundingClientRect(); set(box, Math.max(0, Math.min(100, (e.clientX - r.left) / r.width * 100)).toFixed(2)); };
    box.addEventListener('pointerdown', e => {
      if (e.button) return;
      if (box.closest('.palco')) next(stage);
      box.setPointerCapture(e.pointerId); e.pointerType === 'mouse' && move(e); if (range) range.focus({ preventScroll: true });
    });
    box.addEventListener('pointermove', e => box.hasPointerCapture(e.pointerId) && move(e));
    box.addEventListener('dragstart', e => e.preventDefault());
  }

  // A traducao passa pela pagina de ponta a ponta. Cada palco tem a sua vez, e um movimento novo cancela o anterior.
  const turns = new Map(), next = box => (turns.set(box, (turns.get(box) || 0) + 1), turns.get(box));
  const at = box => +getComputedStyle(box).getPropertyValue('--p');
  const wait = time => new Promise(r => setTimeout(r, time));
  const sweep = (box, to, time) => new Promise(done => {
    const mine = next(box), from = at(box), start = performance.now();
    if (calm) { box.style.setProperty('--p', to); return done(true); }
    const step = now => {
      if (mine !== turns.get(box)) return done(false);
      const t = Math.max(0, Math.min(1, (now - start) / time)), k = t < .5 ? 4 * t ** 3 : 1 - (2 - 2 * t) ** 3 / 2;
      box.style.setProperty('--p', from + (to - from) * k);
      t < 1 ? requestAnimationFrame(step) : done(true);
    };
    requestAnimationFrame(step);
  });
  /** Espera e so continua se ninguem mexeu no palco enquanto isso. */
  const calmly = async (box, time) => { const mine = turns.get(box); await wait(time); return mine === turns.get(box); };
  const whenSeen = (box, part, act) => new IntersectionObserver((seen, eye) => { if (seen[0].isIntersecting) { eye.disconnect(); act(); } }, { threshold: part }).observe(box);

  // Na abertura ela passa uma vez; o botao do celular mostra e esconde o original, como no aplicativo.
  if (stage) {
    const float = $('flutua'), rest = at(stage);
    float.addEventListener('click', () => {
      const original = float.getAttribute('aria-pressed') !== 'true';
      float.setAttribute('aria-pressed', original);
      float.setAttribute('aria-label', original ? 'Mostrar a tradução' : 'Mostrar o original');
      sweep(stage, original ? 0 : 100, 900);
    });
    if (!calm) whenSeen(stage, .35, async () => await calmly(stage, 500) && await sweep(stage, 0, 700) && await calmly(stage, 250)
      && await sweep(stage, 100, 2400) && await calmly(stage, 1500) && sweep(stage, rest, 1100));
  }

  // No computador, as teclas ligam e desligam a traducao: clicando nelas ou apertando de verdade.
  const keys = $('teclas'), screen = $('mostra');
  if (keys) {
    const turnOn = async on => {
      keys.setAttribute('aria-pressed', on);
      keys.classList.add('aperta'); setTimeout(() => keys.classList.remove('aperta'), 220);
      screen.classList.toggle('parada', !on); screen.classList.add('passando');
      if (await sweep(screen, on ? 100 : 0, on ? 1300 : 700)) screen.classList.remove('passando');
    };
    const flip = () => turnOn(keys.getAttribute('aria-pressed') !== 'true');
    keys.addEventListener('click', flip);
    addEventListener('keydown', e => { if (e.ctrlKey && e.altKey && e.code === 'KeyT' && !e.repeat) { e.preventDefault(); flip(); } });
    if (!calm) {
      screen.classList.add('parada'); screen.style.setProperty('--p', 0); keys.setAttribute('aria-pressed', false);
      whenSeen(screen, .5, async () => await calmly(screen, 900) && keys.getAttribute('aria-pressed') === 'false' && turnOn(true));
    }
  }

  // As palavras acendem conforme a pagina sobe.
  const phrase = $('frase');
  if (phrase && !calm) {
    phrase.innerHTML = phrase.textContent.split(' ').map(w => `<span>${w}</span>`).join(' ');
    const words = [...phrase.children]; let asked = false;
    const light = () => {
      asked = false;
      const r = phrase.getBoundingClientRect(), done = (innerHeight * .86 - r.top) / (r.height + innerHeight * .3);
      words.forEach((w, i) => w.classList.toggle('lida', i / words.length < done));
    };
    addEventListener('scroll', () => { if (!asked) { asked = true; requestAnimationFrame(light); } }, { passive: true });
    light();
  }

  // Abas: setas trocam, como manda o teclado.
  const tabs = [...document.querySelectorAll('[role=tab]')];
  const pick = tab => tabs.forEach(t => {
    const on = t === tab;
    t.setAttribute('aria-selected', on); t.tabIndex = on ? 0 : -1; $(t.getAttribute('aria-controls')).hidden = !on;
  });
  tabs.forEach((t, i) => {
    t.addEventListener('click', () => pick(t));
    t.addEventListener('keydown', e => {
      const way = { ArrowRight: 1, ArrowLeft: -1 }[e.key]; if (!way) return;
      const next = tabs[(i + way + tabs.length) % tabs.length]; pick(next); next.focus();
    });
  });
}
