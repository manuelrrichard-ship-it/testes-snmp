'use strict';
(() => {
  const nav = document.getElementById('tabs');
  const busca = document.getElementById('modulos-busca');
  const grupos = [...nav.querySelectorAll('.nav-group')];
  const botao = document.getElementById('alternar-inventario');
  const menu = document.getElementById('alternar-modulos');
  const compacto = matchMedia('(max-width:980px)');
  let menuFechado = compacto.matches;
  const layout = document.getElementById('layout');
  const inventario = document.getElementById('inventario');
  let recolhido = false;
  const normalizar = texto => texto.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
  function filtrar() {
    const termos = normalizar(busca.value.trim()).split(/\s+/);
    let total = 0;
    for (const grupo of grupos) {
      let visiveis = 0;
      for (const modulo of grupo.querySelectorAll('button')) {
        const palavras = normalizar(modulo.textContent + ' ' + (modulo.dataset.termos || ''));
        modulo.hidden = !termos.every(t => palavras.includes(t));
        if (!modulo.hidden) visiveis++;
      }
      grupo.hidden = visiveis === 0;
      total += visiveis;
    }
    document.getElementById('modulos-vazio').hidden = total !== 0;
  }
  busca.addEventListener('input', filtrar);
  busca.addEventListener('keydown', e => {
    if (e.key === 'Escape') { busca.value = ''; filtrar(); }
    if (e.key === 'Enter') {
      const visiveis = grupos.flatMap(g => [...g.querySelectorAll('button:not([hidden])')]);
      if (visiveis.length === 1) { visiveis[0].focus(); visiveis[0].click(); }
    }
  });
  function atualizarMenu() {
    const fechado = compacto.matches && menuFechado;
    nav.classList.toggle('minimizado', fechado);
    const atual = nav.querySelector('button[aria-current=page]');
    menu.textContent = fechado ? 'Módulos · ' + (atual?.textContent || 'Abrir') : 'Recolher módulos';
    menu.setAttribute('aria-expanded', String(!fechado));
  }
  menu.addEventListener('click', () => { menuFechado = !menuFechado; atualizarMenu(); });
  compacto.addEventListener('change', () => { menuFechado = compacto.matches; atualizarMenu(); });
  nav.addEventListener('click', e => {
    if (compacto.matches && e.target.closest('button[data-tab]')) {
      menuFechado = true;
      atualizarMenu();
      menu.focus();
    }
  });
  function atualizarInventario() {
    const telaInteira = layout.classList.contains('com-fluxos');
    botao.hidden = layout.hidden || telaInteira;
    inventario.hidden = recolhido;
    layout.classList.toggle('inventario-recolhido', recolhido);
    botao.textContent = recolhido ? 'Mostrar inventário' : 'Ocultar inventário';
    botao.setAttribute('aria-expanded', String(!recolhido));
    botao.setAttribute('aria-controls', 'inventario');
  }
  botao.addEventListener('click', () => {
    recolhido = !recolhido;
    atualizarInventario();
    requestAnimationFrame(() => { window.dispatchEvent(new Event('resize')); });
  });
  document.addEventListener('linkvia-modulo', () => { atualizarInventario(); atualizarMenu(); });
  atualizarInventario();
  atualizarMenu();

  const larguras = new Map();
  const chave = 'ngs.linkvia.colunas.v2';
  try {
    const salvo = JSON.parse(localStorage.getItem(chave) || '[]');
    if (Array.isArray(salvo)) for (const par of salvo.slice(0, 300)) {
      if (Array.isArray(par) && typeof par[0] === 'string' && par[0].length <= 1024 &&
          Number.isInteger(par[1]) && par[1] >= 64 && par[1] <= 900) larguras.set(par[0], par[1]);
    }
  } catch {}
  function guardar() {
    while (larguras.size > 300) larguras.delete(larguras.keys().next().value);
    try { localStorage.setItem(chave, JSON.stringify([...larguras])); } catch {}
  }
  function aplicarColunas() {
    const modulo = nav.querySelector('button[aria-current=page]')?.dataset.tab || 'geral';
    for (const tabela of document.querySelectorAll('#conteudo table, #detalhe table')) {
      const cab = [...tabela.querySelectorAll('thead th')];
      const assinatura = modulo + ':' + cab.map(t => t.textContent.trim()).join('|');
      cab.forEach((th, i) => {
        if (th.querySelector('.alca-coluna')) return;
        const id = (assinatura + ':' + i).slice(0, 1024);
        const rotulo = th.textContent.trim() || 'Coluna ' + (i + 1);
        const alca = document.createElement('span');
        alca.className = 'alca-coluna';
        alca.tabIndex = 0;
        alca.setAttribute('role', 'separator');
        alca.setAttribute('aria-orientation', 'vertical');
        alca.setAttribute('aria-label', 'Largura: ' + rotulo + '. Use as setas esquerda e direita.');
        alca.setAttribute('aria-valuemin', '64');
        alca.setAttribute('aria-valuemax', '900');
        alca.title = 'Arraste ou use as setas para redimensionar';
        function definir(valor, salvar) {
          const n = Math.round(Math.max(64, Math.min(900, valor)));
          th.style.width = th.style.minWidth = n + 'px';
          alca.setAttribute('aria-valuenow', String(n));
          if (salvar) larguras.set(id, n);
        }
        if (larguras.has(id)) definir(larguras.get(id), false);
        else alca.setAttribute('aria-valuenow', String(Math.max(64, Math.min(900, Math.round(th.getBoundingClientRect().width)))));
        th.append(alca);
        alca.addEventListener('keydown', e => {
          if (!['ArrowLeft','ArrowRight'].includes(e.key)) return;
          e.preventDefault();
          definir(th.getBoundingClientRect().width + (e.key === 'ArrowLeft' ? -16 : 16), true);
          guardar();
        });
        alca.addEventListener('pointerdown', e => {
          if (e.button !== 0) return;
          e.preventDefault();
          const inicio = e.clientX, largura = th.getBoundingClientRect().width;
          alca.setPointerCapture(e.pointerId);
          function mover(ev) { definir(largura + ev.clientX - inicio, true); }
          function parar() {
            alca.removeEventListener('pointermove', mover);
            alca.removeEventListener('lostpointercapture', parar);
            guardar();
          }
          alca.addEventListener('pointermove', mover);
          alca.addEventListener('lostpointercapture', parar);
        });
      });
    }
  }
  let pendente = false;
  const observador = new MutationObserver(() => {
    if (pendente || document.hidden) return;
    pendente = true;
    requestAnimationFrame(() => { pendente = false; aplicarColunas(); });
  });
  for (const id of ['conteudo','detalhe']) observador.observe(document.getElementById(id), {childList:true,subtree:true});
  aplicarColunas();
})();
