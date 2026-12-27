(() => {
  // Nunca nas páginas de login do Google: só no YouTube Music e na página local de erro.
  if (window.top !== window || !window.chrome?.webview) return;
  if (location.host !== 'music.youtube.com') return;
  const config = "__CONFIG__";
  const webview = window.chrome.webview;
  const send = (type) => webview.postMessage({ type });
  const $ = (s, root = document) => root.querySelector(s);
  const $$ = (s, root = document) => [...root.querySelectorAll(s)];

  // --- Player -------------------------------------------------------------
  const player = () => document.getElementById('movie_player');
  const video = () => $('video');
  const barButton = (name) => ($(`ytmusic-player-bar .${name} button`) || $(`ytmusic-player-bar .${name}`))?.click();

  function toggle() {
    const v = video();
    if (!v?.src) return;
    if (v.paused) player()?.playVideo?.(); else player()?.pauseVideo?.();
  }
  function seekTo(seconds) {
    const v = video();
    if (v?.duration && Number.isFinite(seconds)) player()?.seekTo?.(Math.min(Math.max(seconds, 0), v.duration), true);
  }
  function state() {
    const v = video(), m = navigator.mediaSession?.metadata;
    return {
      title: m?.title || '', artist: m?.artist || '', art: m?.artwork?.at(-1)?.src || '',
      time: v?.currentTime || 0, duration: Number.isFinite(v?.duration) ? v.duration : 0,
      paused: !v?.src || v.paused, ad: !!player()?.classList.contains('ad-showing'),
    };
  }
  // Mantém o cartão de mídia do Windows em dia: a cada mudança e, tocando, a cada 5 s pela posição.
  let sentMedia = '', sentAt = 0;
  setInterval(() => {
    const s = state(), key = JSON.stringify([s.title, s.artist, s.art, s.duration, s.paused]);
    if (key === sentMedia && (s.paused || Date.now() - sentAt < 5000)) return;
    sentMedia = key; sentAt = Date.now();
    webview.postMessage({ type: 'media', state: s });
  }, 1000);
  // Navegação interna do site: trocar location recarregaria a página e pararia a música.
  function goTo(endpoint) {
    $('ytmusic-app')?.dispatchEvent(new CustomEvent('yt-navigate', { bubbles: true, composed: true, detail: { endpoint } }));
    setCurrent(null);
  }
  const search = (query) => query?.trim() && goTo({ searchEndpoint: { query: query.trim() } });
  const home = () => goTo({ browseEndpoint: { browseId: 'FEmusic_home' } });

  // --- Navegação por direcional ------------------------------------------
  // O site é feito para mouse; aqui escolhemos o item mais próximo na direção pedida.
  const CARD = 'ytmusic-two-row-item-renderer,ytmusic-responsive-list-item-renderer,ytmusic-player-queue-item,' +
    'ytmusic-multi-row-list-item-renderer,ytmusic-chip-cloud-chip-renderer,ytmusic-guide-entry-renderer,' +
    'ytmusic-navigation-button-renderer,ytmusic-menu-navigation-item-renderer,ytmusic-menu-service-item-renderer,' +
    'ytmusic-toggle-menu-service-item-renderer,ytmusic-search-suggestion';
  const BUTTON = 'button,a[href],input:not([type=range]),[role=button],[role=tab],[role=menuitem],[role=option],[role=checkbox]';
  const POPUP = 'ytmusic-popup-container tp-yt-iron-dropdown,ytmusic-popup-container tp-yt-paper-dialog,ytmusic-popup-container ytmusic-dialog';

  let current = null, ring = null;

  const isShown = (e) => e.checkVisibility({ visibilityProperty: true });
  const popup = () => $$(POPUP).filter((e) => isShown(e) && e.getBoundingClientRect().height > 20).pop();
  const playerOpen = () => $('ytmusic-app-layout')?.hasAttribute('player-page-open');
  const region = (e) => e.closest('ytmusic-player-bar') ? 'player'
    : e.closest('ytmusic-guide-renderer,ytmusic-mini-guide-renderer,#guide,#mini-guide') ? 'guide'
    : e.closest('ytmusic-nav-bar') ? 'nav' : 'main';

  /** Está na tela que não aparece agora (lista atrás do player aberto, ou o player fechado). */
  const behind = (e) => region(e) === 'main' && !e.closest('ytmusic-popup-container') &&
    !!e.closest('ytmusic-player-page') !== !!playerOpen();

  /** Itens alcançáveis: [{ e, r: retângulo, area, visible }]. */
  function candidates() {
    const layer = popup(), out = [];
    for (const e of $$(`${CARD},${BUTTON}`, layer || document)) {
      if (e.parentElement?.closest(`${CARD},${BUTTON}`)) continue; // só o elemento mais externo
      if (e.disabled || e.getAttribute('aria-disabled') === 'true' || e.closest('[data-vitrola]')) continue;
      // As setas do carrossel são para o mouse: o direcional já rola a fileira.
      if (e.closest('#previous-items-button,#next-items-button')) continue;
      const r = e.getBoundingClientRect();
      if (r.width < 12 || r.height < 12 || !isShown(e)) continue;
      const area = layer ? 'popup' : region(e);
      if (area === 'main' && behind(e)) continue;
      const x = r.x + r.width / 2, y = r.y + r.height / 2;
      const inside = x > 0 && y > 0 && x < innerWidth && y < innerHeight;
      let visible = false;
      if (inside) {
        const hit = document.elementFromPoint(x, y);
        visible = !!hit && (e.contains(hit) || hit.contains(e));
        // Coberto só pela barra do topo, lateral ou do player: basta rolar. Coberto por outra coisa: fora.
        if (!visible && (area !== 'main' || !hit || region(hit) === 'main')) continue;
      } else if (area !== 'main' && area !== 'popup') continue;
      out.push({ e, r, area, visible });
    }
    return out;
  }

  function score(a, b, dir) {
    const vertical = dir === 'up' || dir === 'down';
    const ahead = { down: b.top - a.bottom, up: a.top - b.bottom, right: b.left - a.right, left: a.left - b.right }[dir];
    if (ahead < -8) return Infinity;
    const gap = vertical
      ? Math.max(0, b.left - a.right, a.left - b.right)
      : Math.max(0, b.top - a.bottom, a.top - b.bottom);
    const drift = vertical ? Math.abs(b.left - a.left) : Math.abs((b.top + b.bottom) - (a.top + a.bottom)) / 2;
    return Math.max(0, ahead) + gap * 2 + drift * 0.1;
  }

  function move(dir) {
    const list = candidates();
    if (!list.length) return;
    const from = current?.isConnected && list.find((c) => c.e === current);
    if (!from) {
      const main = list.filter((c) => c.visible && (c.area === 'main' || c.area === 'popup'));
      setCurrent((main[0] || list.find((c) => c.visible) || list[0]).e);
      return;
    }
    const sideways = dir === 'left' || dir === 'right';
    const best = (items) => items
      .map((c) => ({ c, s: score(from.r, c.r, dir) }))
      .filter((x) => x.s < Infinity)
      .sort((x, y) => x.s - y.s)[0]?.c;
    const same = list.filter((c) => c !== from && c.area === from.area &&
      // Na horizontal, só o que está na mesma linha; senão a esquerda nunca chegaria ao menu lateral.
      (!sideways || Math.min(c.r.bottom, from.r.bottom) - Math.max(c.r.top, from.r.top) > 6));
    // Do menu lateral para o conteúdo, só com a direita.
    const next = best(same) || best(list.filter((c) => c.area !== from.area && c.visible &&
      (sideways || from.area !== 'guide' || c.area !== 'main')));
    if (next) setCurrent(next.e);
  }

  function setCurrent(e) {
    current = e;
    if (!e) { ring?.remove(); return; }
    if (region(e) === 'main') e.scrollIntoView({ block: 'center', inline: 'center', behavior: 'smooth' });
    if (!ring) {
      ring = document.createElement('div');
      ring.dataset.vitrola = 'ring';
      ring.style.cssText = 'position:fixed;z-index:2147483640;pointer-events:none;border:3px solid #ffb03a;border-radius:10px;box-shadow:0 0 0 2px rgba(0,0,0,.6)';
    }
    if (!ring.isConnected) { document.body.append(ring); requestAnimationFrame(follow); }
  }

  // O destaque é um elemento à parte, que acompanha o item durante a rolagem.
  function follow() {
    if (!ring.isConnected) return;
    // Item removido ou escondido atrás do player: nada mais a destacar nem a ativar.
    if (!current?.isConnected || behind(current)) { setCurrent(null); return; }
    const r = current.getBoundingClientRect();
    if (r && r.width) ring.style.cssText = ring.style.cssText.replace(/;?\s*(left|top|width|height):[^;]*/g, '') +
      `;left:${r.x - 5}px;top:${r.y - 5}px;width:${r.width + 4}px;height:${r.height + 4}px`;
    ring.style.visibility = r && r.width ? 'visible' : 'hidden';
    requestAnimationFrame(follow);
  }

  function activate() {
    const e = current;
    if (!e?.isConnected) { move('down'); return; }
    if (e.matches('input')) { e.focus(); return; }
    const target = e.matches('ytmusic-two-row-item-renderer') ? $('a.image-wrapper', e)
      : e.matches('ytmusic-responsive-list-item-renderer,ytmusic-player-queue-item,ytmusic-multi-row-list-item-renderer')
        ? $('ytmusic-play-button-renderer', e) || $('a[href]', e)
        : e.matches(CARD) ? $('a[href],button,tp-yt-paper-item', e) : e;
    (target || e).click();
  }

  function openMenu() {
    const card = current?.isConnected && current.closest(CARD);
    const button = (card && $('ytmusic-menu-renderer button', card)) || $('ytmusic-player-bar ytmusic-menu-renderer yt-button-shape#button-shape button');
    button?.click();
  }

  function back() {
    if (panel) { togglePanel(); return; }
    if (typing()) { document.activeElement.blur(); return; }
    const layer = popup();
    if (layer) {
      if (typeof layer.close === 'function') layer.close();
      else document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape', keyCode: 27, bubbles: true }));
      return;
    }
    if (playerOpen()) { setCurrent(null); $('ytmusic-player-bar .toggle-player-page-button')?.click(); return; }
    setCurrent(null);
    history.back();
  }

  const ACTIONS = {
    up: () => move('up'), down: () => move('down'), left: () => move('left'), right: () => move('right'),
    ok: activate, back, menu: openMenu, home, toggle,
    play: () => { if (video()?.paused) toggle(); }, pause: () => { if (video()?.paused === false) toggle(); },
    next: () => barButton('next-button'), previous: () => barButton('previous-button'),
    forward: () => seekTo((video()?.currentTime || 0) + 10), rewind: () => seekTo((video()?.currentTime || 0) - 10),
    seek: (arg) => seekTo(Number(arg)), search,
  };

  // Chamado pelo app quando chega um comando do celular.
  Object.defineProperty(window, '__vitrola', {
    value: Object.freeze({
      command(name, arg) {
        if (Object.hasOwn(ACTIONS, name)) ACTIONS[name](arg);
        return state();
      },
    }),
  });

  // --- Controle -----------------------------------------------------------
  const DEADZONE = 0.5, REPEAT_DELAY = 420, REPEAT_EVERY = 130;
  // Índices do "standard gamepad" (nomes do Xbox); 100+ são os analógicos.
  const PAD = {
    0: 'ok', 1: 'back', 2: 'toggle', 3: 'menu', 4: 'previous', 5: 'next', 6: 'volumeDown', 7: 'volumeUp',
    8: 'fullscreen', 9: 'panel', 12: 'up', 13: 'down', 14: 'left', 15: 'right', 100: 'rewind', 101: 'forward',
  };
  const REPEATS = new Set(['up', 'down', 'left', 'right', 'volumeUp', 'volumeDown', 'rewind', 'forward']);
  const held = new Map();

  for (const ev of ['gamepadconnected', 'gamepaddisconnected'])
    window.addEventListener(ev, () => toast(ev === 'gamepadconnected' ? 'Controle conectado · Start mostra a ajuda' : 'Controle desconectado'));

  function pressed() {
    const now = new Set();
    if (!document.hasFocus()) return now;
    for (const pad of navigator.getGamepads()) {
      if (!pad?.connected) continue;
      for (const i in PAD) if (pad.buttons[i]?.pressed || pad.buttons[i]?.value > DEADZONE) now.add(+i);
      const [x = 0, y = 0, rx = 0] = pad.axes;
      if (Math.max(Math.abs(x), Math.abs(y)) > DEADZONE)
        now.add(Math.abs(x) > Math.abs(y) ? (x < 0 ? 14 : 15) : (y < 0 ? 12 : 13));
      if (Math.abs(rx) > DEADZONE) now.add(rx < 0 ? 100 : 101);
    }
    return now;
  }

  function firePad(i) {
    const name = PAD[i];
    if (panel) {
      if (name === 'back' || name === 'panel') togglePanel();
      else if (name === 'toggle') send('exit');
    } else if (name === 'panel') togglePanel();
    else if (ACTIONS[name]) ACTIONS[name]();
    else send(name);
  }

  setInterval(() => {
    const now = performance.now(), down = pressed();
    for (const i of [...held.keys()]) if (!down.has(i)) held.delete(i);
    for (const i of down) {
      if (!held.has(i)) { held.set(i, now + REPEAT_DELAY); firePad(i); }
      else if (now >= held.get(i) && REPEATS.has(PAD[i])) { held.set(i, now + REPEAT_EVERY); firePad(i); }
    }
  }, 16);

  // --- Teclado ------------------------------------------------------------
  // Espaço, J/K e os demais atalhos do próprio YouTube Music continuam valendo.
  const typing = () => {
    const a = document.activeElement;
    return !!a && (a.matches('input:not([type=range]),textarea') || a.isContentEditable);
  };
  const ARROWS = { ArrowUp: 'up', ArrowDown: 'down', ArrowLeft: 'left', ArrowRight: 'right' };

  window.addEventListener('keydown', (e) => {
    const plain = !e.ctrlKey && !e.altKey && !e.metaKey && !e.shiftKey;
    if (e.key === 'F11') { if (!e.repeat) send('fullscreen'); }
    else if (e.key === 'F1') togglePanel();
    else if (panel) {
      if (e.key === 'Escape' || e.key === 'Backspace') togglePanel();
      else if (e.key === 'F4') send('exit');
    }
    else if (!e.isTrusted || !plain) return;
    else if (typing()) { if (e.key !== 'Escape') return; back(); }
    else if (ARROWS[e.key]) move(ARROWS[e.key]);
    else if (e.key === 'Enter' && ring?.isConnected) { if (!e.repeat) activate(); }
    else if (e.key === 'Escape' || e.key === 'Backspace') { if (!e.repeat) back(); }
    else return;
    e.preventDefault();
    e.stopImmediatePropagation();
  }, true);

  // Com o mouse, o destaque do direcional só atrapalha.
  window.addEventListener('mousedown', () => setCurrent(null), true);

  // --- Painel de ajuda e avisos ------------------------------------------
  // Só createElement/textContent: a página exige Trusted Types para innerHTML.
  const el = (tag, style, ...children) => {
    const n = document.createElement(tag);
    n.style.cssText = style;
    n.append(...children);
    return n;
  };
  const FONT = 'font-family:"Segoe UI",sans-serif;color:#f4efe8;';
  let panel = null, toastEl = null;

  function toast(text) {
    if (!document.body) return;
    toastEl?.remove();
    const t = toastEl = el('div', FONT + 'position:fixed;z-index:2147483647;bottom:100px;left:50%;transform:translateX(-50%);' +
      'background:#2b2722;padding:12px 22px;border-radius:10px;font-size:16px', text);
    document.body.append(t);
    setTimeout(() => t.remove(), 3500);
  }

  function qrCanvas() {
    const n = config.qr.length, scale = Math.max(1, Math.floor(220 / n));
    const c = el('canvas', 'border-radius:8px;display:block');
    c.width = c.height = n * scale;
    const g = c.getContext('2d');
    g.fillStyle = '#fff'; g.fillRect(0, 0, c.width, c.height);
    g.fillStyle = '#000';
    config.qr.forEach((row, y) => [...row].forEach((bit, x) => bit === '1' && g.fillRect(x * scale, y * scale, scale, scale)));
    return c;
  }

  function togglePanel() {
    if (panel) { panel.remove(); panel = null; return; }
    const row = (k, v) => el('div', 'display:flex;gap:14px;padding:5px 0',
      el('span', 'width:135px;flex:none;font-weight:600', k), el('span', 'color:#c9bfb3', v));
    const column = (title, ...rows) => el('div', '', el('div', 'font-size:20px;font-weight:600;margin-bottom:10px', title), ...rows);
    const button = (label, action) => {
      const b = el('button', FONT + 'background:#3a342d;border:0;border-radius:20px;padding:10px 20px;font-size:15px;cursor:pointer', label);
      b.addEventListener('click', action);
      return b;
    };
    panel = el('div', FONT + 'position:fixed;inset:0;z-index:2147483646;background:rgba(0,0,0,.8);display:grid;place-content:center;font-size:15px;line-height:1.4;overflow:auto',
      el('div', 'background:#1e1b17;border-radius:16px;padding:28px 32px;display:flex;flex-wrap:wrap;gap:36px;max-width:94vw;box-sizing:border-box',
        column('Celular', ...(config.remoteUrl
          ? [qrCanvas(), el('div', 'width:220px;margin-top:10px;color:#c9bfb3', 'Na mesma rede Wi-Fi, aponte a câmera para usar o celular como controle remoto.')]
          : [el('div', 'width:220px;color:#c9bfb3', 'Controle pelo celular indisponível: sem rede ou porta 47322 ocupada.')])),
        column('Controle',
          row('Direcional', 'Navegar'), row('A', 'Tocar / abrir'), row('B', 'Voltar'), row('X', 'Pausar / tocar'), row('Y', 'Opções do item'),
          row('LB · RB', 'Anterior · próxima'), row('LT · RT', 'Volume'), row('Analógico dir.', 'Voltar / avançar 10 s'),
          row('View', 'Tela cheia'), row('Start', 'Esta ajuda')),
        column('Teclado',
          row('Setas', 'Navegar'), row('Enter', 'Tocar / abrir'), row('Esc', 'Voltar'), row('Espaço', 'Pausar / tocar'),
          row('K · J', 'Anterior · próxima'), row('/', 'Buscar'), row('F11', 'Tela cheia'), row('F1', 'Esta ajuda'))),
      el('div', 'display:flex;gap:14px;justify-content:center;margin-top:18px',
        button('Fechar (B / Esc)', togglePanel), button('Tela cheia (F11)', () => send('fullscreen')), button('Sair (X / F4)', () => send('exit'))));
    panel.dataset.vitrola = 'panel';
    panel.addEventListener('click', (e) => { if (e.target === panel) togglePanel(); });
    document.body?.append(panel);
  }

  // Quem usa mouse precisa de um caminho visível até a ajuda e o QR code.
  const addButton = setInterval(() => {
    const cast = $('ytmusic-nav-bar #right-content, ytmusic-nav-bar .right-content');
    if (!cast) return;
    clearInterval(addButton);
    const b = el('button', FONT + 'background:transparent;border:1px solid #6b6156;border-radius:18px;padding:6px 14px;margin-right:12px;font-size:14px;cursor:pointer', 'Controles');
    b.title = 'Usar o celular como controle remoto, atalhos (F1)';
    b.addEventListener('click', togglePanel);
    cast.prepend(b);
  }, 500);
})();
