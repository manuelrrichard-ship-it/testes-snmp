'use strict';
const $ = (id) => document.getElementById(id),
  esc = (x) =>
    String(x ?? '—').replace(
      /[&<>"']/g,
      (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c],
    );
const vazio = '00000000-0000-0000-0000-000000000000';
const formatoToken = /^[a-fA-F0-9]{64}$/;
let token = location.hash.slice(1);
const entrar = formatoToken.test(token);
if (!entrar) token = '';
try { sessionStorage.removeItem('noc'); } catch {}
history.replaceState(null, '', '/');

let estado,
  ativos = [],
  sel,
  aba = 'mapa',
  camada = '',
  ruas,
  geo,
  grafo,
  plano,
  rede,
  foco = false,
  definido = '',
  busca = '',
  indice = 0,
  tabela = 'bgpPeers',
  rotas,
  interfaces,
  fluxos,
  incidentes,
  ocupado = false,
  carregando = false;
const botao = (txt, acao, id = '', classe = '') =>
  '<button type="button" class="' +
  classe +
  '" data-acao="' +
  acao +
  '" data-id="' +
  esc(id) +
  '">' +
  esc(txt) +
  '</button>';
const opt = (id, nome, atual) =>
  '<option value="' + esc(id) + '" ' + (id === atual ? 'selected' : '') + '>' + esc(nome) + '</option>';
const opcoes = (lista, atual) => lista.map((x) => opt(x, x, atual)).join('');
const data = (t) => (t ? new Date(t).toLocaleString('pt-BR') : '—');
const numero = (n) => (n == null ? '—' : n.toLocaleString('pt-BR', { maximumSignificantDigits: 8 }));
const ativo = (id) => ativos.find((a) => a.id === id);
const atual = () => ativo(sel);
const nome = (id) => ativo(id)?.nome ?? 'Ativo ausente';
const sensor = (id) => estado.sensores.find((x) => x.s.id === id);
const def = (tipo) => estado.catalogo.find((d) => d.id === tipo);
const unidade = (tipo) =>
  ({
    DecibeisMiliwatt: 'dBm',
    Milissegundos: 'ms',
    BitsPorSegundo: 'bit/s',
    Decibeis: 'dB',
    GrausCelsius: '°C',
    Percentual: '%',
    SemUnidade: '',
  })[def(tipo)?.unidade] ?? '';
const leitura = (x) => (x.valor == null ? '—' : numero(x.valor) + ' ' + (x.s.unidadeCanal||unidade(x.s.tipo)));
const ponto = (a) => (a?.p?.latitude != null ? [a.p.latitude, a.p.longitude] : null);
const cor = (a) =>
  a?.responde === false || a?.critico
    ? 'red'
    : a?.aviso
      ? 'yellow'
      : a?.responde
        ? 'green'
        : a?.passivo
          ? 'blue'
          : '';
const tom = { red: '#fc766f', yellow: '#fdb449', green: '#27ce9a', blue: '#19bcf0', '': '#9eb7cd' };
const corEstado = (x) =>
  ({
    Saudavel: 'green',
    Critico: 'red',
    SemDados: 'yellow',
    Aviso: 'yellow',
    Critical: 'red',
    Warning: 'yellow',
    Full: 'green',
    Established: 'green',
  })[x] || '';
const legivel = (x) =>
  ({
    Saudavel: 'Saudável',
    Critico: 'Crítico',
    SemDados: 'Sem dados',
    Critical: 'Crítico',
    Warning: 'Aviso',
    EmAtendimento: 'Em atendimento',
  })[x] || x;
const nivel = (x) => '<b class="' + corEstado(x) + '">' + esc(legivel(x)) + '</b>';
const st = (a) =>
  a.passivo
    ? 'Cadastro passivo'
    : !a.snmp
      ? 'SNMP desativado'
      : a.responde === false
        ? 'Sem resposta'
        : a.responde
          ? 'Respondeu'
          : 'Sem leitura atual';
const dado = (k, v) => '<div><small>' + esc(k) + '</small><b>' + esc(v) + '</b></div>';
function aviso(msg = '') {
  $('alerta').hidden = !msg;
  $('alerta').textContent = msg;
}
function encerrarSessao() {
  token = '';
  limparConsultaEngenharia();
  estado = undefined;
  ativos = [];
  sel = undefined;
  plano?.clearLayers();
  rede?.clearLayers();
  if ($('janela').open) $('janela').close();
  for (const id of ['lista', 'detalhe', 'stats', 'ferramentas', 'legenda', 'conteudo']) {
    $(id)?.replaceChildren();
  }
  $('janela').querySelector('form')?.replaceChildren();
  $('layout').hidden = $('detalhe').hidden = $('stats').hidden = $('tabs').hidden = true;
  document.dispatchEvent(new Event('linkvia-modulo'));
}
async function api(path, body, formato='json') {
  if (!formatoToken.test(token)) throw Error('Abra a central pelo aplicativo para iniciar uma sessão.');
  const credencial = token;
  const r = await fetch('/api/' + path, {
    method: body ? 'POST' : 'GET',
    headers: { Authorization: 'Bearer ' + credencial, 'Content-Type': 'application/json' },
    body: body ? JSON.stringify(body) : undefined,
    cache: 'no-store',
    redirect: 'error',
  });
  if (token !== credencial) throw Error('Sessão encerrada.');
  if (r.status === 401 || r.status === 403) {
    encerrarSessao();
    throw Error('Sessão encerrada. Abra a central novamente pelo aplicativo.');
  }
  if (!r.ok) throw Error((await r.json().catch(() => ({}))).erro || 'Consulta indisponível.');
  const dados = await (formato === 'pdf' ? r.blob() : r.json());
  if (token !== credencial) throw Error('Sessão encerrada.');
  return dados;
}
function tabelaHtml(colunas, linhas, filtrar = false) {
  const linhasVisiveis =
    filtrar && busca
      ? linhas.filter((r) => r.some((c) => String(c).toLowerCase().includes(busca.toLowerCase())))
      : linhas;
  if (!linhasVisiveis.length)
    return (
      '<div class="vazio">' +
      (busca && filtrar ? 'Nenhum resultado para esse filtro.' : 'Sem registros nesta consulta.') +
      '</div>'
    );
  let pagina = filtrar ? Math.min(indice, Math.floor((linhasVisiveis.length - 1) / 75)) : 0;
  let itens = filtrar ? linhasVisiveis.slice(pagina * 75, pagina * 75 + 75) : linhasVisiveis;
  return (
    '<div class="scroll"><table><thead><tr>' +
    colunas.map((c) => '<th>' + esc(c) + '</th>').join('') +
    '</tr></thead><tbody>' +
    itens
      .map(
        (r) =>
          '<tr>' +
          r
            .map(
              (v, i) =>
                '<td class="' +
                (/OID|Prefixo|IP |Next hop|Peer/.test(colunas[i]) ? 'mono' : '') +
                '">' +
                (typeof v === 'function' ? v() : esc(v)) +
                '</td>',
            )
            .join('') +
          '</tr>',
      )
      .join('') +
    '</tbody></table></div>' +
    (filtrar && linhasVisiveis.length > 75
      ? '<div class="linha pad">' +
        (pagina ? botao('Anterior', 'pagina', pagina - 1) : '') +
        ' Página ' +
        (pagina + 1) +
        ' de ' +
        Math.ceil(linhasVisiveis.length / 75) +
        ' · ' +
        linhasVisiveis.length +
        ' registros ' +
        ((pagina + 1) * 75 < linhasVisiveis.length ? botao('Próxima', 'pagina', pagina + 1) : '') +
        '</div>'
      : '')
  );
}
function lista() {
  let texto = $('busca').value.toLowerCase();
  let itens = ativos.filter((a) => [a.nome, a.pop, a.ip, a.tipo].join(' ').toLowerCase().includes(texto));
  $('lista').innerHTML =
    itens
      .map(
        (a) =>
          '<button data-acao="selecionar" data-id="' +
          esc(a.id) +
          '" class="' +
          (a.id === sel ? 'ativo' : '') +
          '"><i class="dot ' +
          cor(a) +
          '"></i><b>' +
          esc(a.nome) +
          '</b><small>' +
          esc(a.tipo) +
          ' · ' +
          esc(a.ip || a.pop || 'Passivo') +
          (ponto(a) ? '' : ' · sem GPS') +
          '</small></button>',
      )
      .join('') ||
    '<p>' +
      (ativos.length
        ? 'Nenhum ativo encontrado.'
        : 'Cadastre um equipamento no aplicativo ou adicione um ponto passivo.') +
      '</p>';
}
function detalhes() {
  const a = atual();
  if (!a) {
    $('detalhe').innerHTML = '';
    return;
  }
  let dados =
    dado('SNMP', st(a)) + dado('Posição', ponto(a)?.join(', ') ?? 'Sem coordenadas') + dado('POP', a.pop || '—');
  if (!a.passivo)
    dados +=
      dado('CPU', a.cpu != null ? numero(a.cpu) + '%' : '—') +
      dado('Interfaces ativas', a.portas != null ? a.ativas + ' / ' + a.portas : '—') +
      dado('Última consulta', data(a.instante));
  if (a.p?.capacidade) dados += dado('Ocupação cadastrada', (a.p.ocupadas ?? '—') + ' / ' + a.p.capacidade);
  let ss = estado.sensores.filter((x) => x.s.alvo === sel || x.s.pontoMedido === sel);
  let links = estado.enlaces.filter((e) => e.a === sel || e.b === sel);
  $('detalhe').innerHTML =
    '<div class="linha"><h2>' +
    esc(a.nome) +
    ' <small> · ' +
    esc([a.tipo, a.ip, a.fabricante].filter(Boolean).join(' · ')) +
    '</small></h2><div>' +
    botao('Editar ponto', 'editar') +
    (ativos.length > 1 ? botao('＋ Enlace', 'enlace') : '') +
    (!a.passivo ? botao('＋ Sensor', 'sensor', '', 'main') : '') +
    (a.passivo ? botao('Excluir', 'excluir', a.id, 'perigo') : '') +
    '</div></div><div class="dados">' +
    dados +
    '</div>' +
    (ss.length && aba !== 'sensores'
      ? tabelaHtml(
          ['Sensor', 'Fonte', 'Ponto medido', 'Porta ou canal', 'Valor', 'Estado', 'Coleta', ''],
          ss.map((x) => [
            def(x.s.tipo).nome,
            nome(x.s.alvo),
            nome(x.s.pontoMedido || x.s.alvo),
            x.s.rotulo,
            leitura(x),
            () => nivel(x.estado),
            data(x.instante),
            () => botao('Histórico', 'historico', x.s.id, 'link'),
          ]),
        )
      : '') +
    (links.length
      ? '<h3 class="pad">Conexões cadastradas</h3>' +
        tabelaHtml(
          ['Porta local', 'Destino', 'Porta remota', 'Camada', 'Circuito', ''],
          links.map((e) => {
            let local = e.a === sel,
              id = local ? e.b : e.a;
            return [
              local ? e.portaA : e.portaB,
              () => botao(nome(id), 'selecionar', id, 'link'),
              local ? e.portaB : e.portaA,
              e.camada,
              e.circuito || '—',
              () => botao('Remover', 'excluir', e.id, 'link perigo'),
            ];
          }),
        )
      : '');
}
function mudar(nova) {
  pararGiro();
  arrastoPainel=null;
  aba = nova;
  versaoOperacao++;
  document.body.classList.remove('modo-tv');
  $('layout').classList.toggle('com-fluxos', ['fluxos','sondas','impacto','isp','paineis'].includes(aba));
  if (aba !== 'fluxos') {
    consultaFluxos++;
    fluxos = null;
  }
  busca = '';
  indice = 0;
  foco = false;
  definido = '';
  document.querySelectorAll('#tabs button[data-tab]').forEach((b) => {
    const selecionado = b.dataset.tab === aba;
    b.classList.toggle('ativo', selecionado);
    if (selecionado) b.setAttribute('aria-current', 'page');
    else b.removeAttribute('aria-current');
  });
  document.dispatchEvent(new Event('linkvia-modulo'));
  $('geo').hidden = aba !== 'mapa';
  $('grafo').hidden = aba !== 'logica';
  $('conteudo').innerHTML = '';
  $('legenda').innerHTML = '';
  ferramentas();
  pintar();
  detalhes();
  if (['interfaces', 'fluxos', 'alarmes', 'sondas', 'impacto'].includes(aba)) extra();
}
function ferramentas() {
  if (modulosEngenharia.has(aba)) return ferramentasEngenharia();
  if(aba==='paineis') return barraPaineis();
  if(aba==='isp') return ferramentasIsp();
  if (aba === 'sondas' || aba === 'impacto') return ferramentasOperacao();
  let html = '';
  if (['mapa', 'logica'].includes(aba)) {
    html =
      '<h2>' +
      (aba === 'mapa' ? 'Mapa geográfico' : 'Conexões por camada') +
      '</h2><select aria-label="Camada" id="camada">' +
      opt('', 'Todas as camadas', camada) +
      opcoes([...estado.camadas, 'LLDP', 'CDP'], camada) +
      '</select>' +
      botao('Enquadrar', 'ajustar') +
      (aba === 'mapa'
        ? botao(ruas ? 'Ocultar ruas' : 'Ativar ruas', 'ruas', '', 'main') +
          (sel ? botao(foco ? 'Cancelar posição' : 'Posicionar', 'posicionar') : '')
        : botao('＋ Enlace', 'enlace'));
  } else {
    html =
      '<h2>' +
      esc(
        {
          alarmes: 'Alarmes e incidentes',
          sensores: 'Sensores da rede',
          fluxos: 'Fluxos recebidos',
          interfaces: 'Interfaces · ' + nome(sel),
          rotas: 'Tabelas · ' + nome(sel),
        }[aba],
      ) +
      '</h2>';
    if (aba === 'rotas')
      html +=
        '<select aria-label="Tabela" id="tipoTabela">' +
        Object.entries(colunas)
          .map(([k, v]) => opt(k, v[0], tabela))
          .join('') +
        '</select>' +
        botao(ocupado ? 'Consultando…' : 'Consultar SNMP', 'rotas', '', 'main') + botao('Simular BGP','simular-bgp');
    if (aba === 'fluxos') html += controlesFluxos();
    if (aba === 'sensores') html += botao('Importar MIB','mibs')+botao('Descoberta por modelo','auto-modelo')+botao('Modelos SNMP','modelos-snmp')+botao('＋ Sensor', 'sensor', '', 'main');
    if (aba !== 'alarmes')
      html +=
        '<input type="search" aria-label="Filtrar tabela" id="filtro" placeholder="Filtrar tabela" value="' +
        esc(busca) +
        '">';
  }
  $('ferramentas').innerHTML = html;
  if (aba === 'fluxos') ligarControlesFluxos();
  if ($('filtro'))
    $('filtro').oninput = (e) => {
      busca = e.target.value;
      indice = 0;
      pintar();
    };
  if ($('camada'))
    $('camada').onchange = (e) => {
      camada = e.target.value;
      mapear();
    };
  if ($('tipoTabela'))
    $('tipoTabela').onchange = (e) => {
      tabela = e.target.value;
      indice = 0;
      pintar();
    };
}
function mapaInicial() {
  geo = L.map('geo', { worldCopyJump: false, maxZoom: 19, minZoom: 2, attributionControl: true }).setView(
    [-14.2, -51.9],
    4,
  );
  geo.attributionControl.setPrefix(false);
  plano = L.layerGroup().addTo(geo);
  geo.on('click', (e) => {
    if (foco && sel) {
      foco = false;
      ferramentas();
      editar(atual(), [e.latlng.lat.toFixed(6), e.latlng.wrap().lng.toFixed(6)]);
    }
  });
  grafo = L.map('grafo', { crs: L.CRS.Simple, minZoom: -6, maxZoom: 2, attributionControl: false }).setView(
    [0, 0],
    0,
  );
  rede = L.layerGroup().addTo(grafo);
}
function linksObservados() {
  const encontrados = [];
  for (let a of estado.ativos)
    for (let v of a.vizinhos || []) {
      const outros = estado.ativos.filter(
        (b) =>
          b.id !== a.id &&
          ((v.remoteIp && v.remoteIp === b.ip) ||
            (v.remoteName && v.remoteName.toLowerCase() === b.nome.toLowerCase())),
      );
      if (outros.length === 1)
        encontrados.push({
          a: a.id,
          b: outros[0].id,
          portaA: v.localPort,
          portaB: v.remotePort,
          camada: v.protocol,
          observado: true,
        });
    }
  return encontrados;
}
function mapear() {
  let logico = aba === 'logica',
    m = logico ? grafo : geo,
    grupo = logico ? rede : plano;
  m.invalidateSize();
  grupo.clearLayers();
  let pos = new Map(),
    todos = [...estado.enlaces, ...linksObservados()].filter((e) => !camada || e.camada === camada);
  if (logico) {
    let niveis = new Map();
    for (let a of ativos) {
      let n =
        { Firewall: 0, Router: 1, Roteador: 1, DWDM: 2, Switch: 3, OLT: 4, Splitter: 5, CTO: 6, ONU: 7, ONT: 7 }[
          a.tipo
        ] ?? 8;
      if (!niveis.has(n)) niveis.set(n, []);
      niveis.get(n).push(a);
    }
    let linha = 0;
    for (let [, itens] of [...niveis].sort((a, b) => a[0] - b[0])) {
      itens.forEach((a, i) => pos.set(a.id, [-115 * linha, (i - (itens.length - 1) / 2) * 200]));
      linha++;
    }
  } else for (let a of ativos) if (ponto(a)) pos.set(a.id, ponto(a));
  let visiveis = 0;
  for (let e of todos) {
    if (!pos.has(e.a) || !pos.has(e.b)) continue;
    visiveis++;
    L.polyline([pos.get(e.a), pos.get(e.b)], {
      color: e.observado
        ? '#f7b846'
        : { GPON: '#07cda9', DWDM: '#b09bff', MPLS: '#ff888c' }[e.camada] || '#009bcf',
      weight: 3,
      dashArray: e.observado ? '7 5' : null,
    })
      .bindTooltip(
        esc([nome(e.a), e.portaA, '↔', nome(e.b), e.portaB, '·', e.camada, e.circuito].filter(Boolean).join(' ')),
      )
      .addTo(grupo);
  }
  for (let a of ativos) {
    if (!pos.has(a.id)) continue;
    let escolhido = sel === a.id;
    let otica = estado.sensores.find(
      (x) => (x.s.alvo === a.id || x.s.pontoMedido === a.id) && x.valor != null && unidade(x.s.tipo) === 'dBm',
    );
    L.circleMarker(pos.get(a.id), {
      radius: escolhido ? 11 : 8,
      fillColor: tom[cor(a)],
      color: escolhido ? 'white' : '#063753',
      weight: escolhido ? 3 : 2,
      fillOpacity: 1,
    })
      .bindTooltip(esc(a.nome + (otica ? ' · ' + otica.s.rotulo + ' ' + leitura(otica) : '')), {
        permanent: escolhido || pos.size <= 20,
        direction: 'top',
        offset: [0, -9],
      })
      .on('click', () => selecionar(a.id, false))
      .addTo(grupo);
  }
  let assinatura = aba + pos.size;
  if (assinatura !== definido && pos.size) {
    m.fitBounds([...pos.values()], { padding: [60, 65], maxZoom: logico ? 0 : 16, animate: false });
    definido = assinatura;
  }
  const cont = m.getContainer();
  cont.querySelector('.instrucao')?.remove();
  if (!pos.size && !(ruas && !logico) && !foco) {
    const box = document.createElement('div');
    box.className = 'instrucao';
    box.innerHTML =
      '<svg width="58" height="58" viewBox="0 0 56 56" fill="none" stroke="#35D6A0" stroke-width="2.3"><circle cx="28" cy="20" r="6"/><path d="M28 46S12 30 12 20a16 16 0 0 1 32 0C44 30 28 46 28 46Z"/><path d="M14 40Q-11 52 28 52T42 40"/></svg><h2>' +
      (logico ? 'Sem equipamentos cadastrados' : 'Nenhum ponto georreferenciado') +
      '</h2><p>Selecione um equipamento ou adicione um ponto passivo. Informe as coordenadas em graus decimais ou ative as ruas e escolha a posição no mapa.</p>';
    cont.appendChild(box);
  }
  $('legenda').innerHTML =
    (foco ? '<b class="yellow">Clique na posição de ' + esc(nome(sel)) + '.</b>' : '') +
    [
      ['green', 'SNMP OK'],
      ['yellow', 'Aviso'],
      ['red', 'Falha ou crítico'],
      ['blue', 'Passivo'],
      ['', 'Sem leitura'],
    ]
      .map(([c, t]) => '<span><i class="dot ' + c + '"></i>' + t + '</span>')
      .join('') +
    '<span>' +
    pos.size +
    '/' +
    ativos.length +
    ' pontos · ' +
    visiveis +
    ' enlaces · tracejado = vizinho observado</span>' +
    (logico
      ? ''
      : '<span>' + (ruas ? 'Ruas ativadas' : 'Fundo local sem ruas') + ' · linhas retas entre coordenadas</span>');
}
function selecionar(id, mover = true) {
  if (!ativo(id)) return;
  sel = id;
  limparConsultaEngenharia();
  foco = false;
  interfaces = null;
  rotas = null;
  indice = 0;
  lista();
  detalhes();
  ferramentas();
  pintar();
  if (aba === 'mapa' && mover && ponto(atual())) geo.setView(ponto(atual()), Math.max(geo.getZoom(), 13));
  if (aba === 'interfaces') extra();
}
const colunas = {
  bgpPeers: [
    'Peers BGP',
    ['IP local', 'Peer', 'AS remoto', 'Estado', 'OID de estado'],
    (r) => [r.localAddress, r.peerAddress, r.asNumber, r.state, r.oid],
  ],
  bgpRoutes: [
    'Rotas BGP',
    ['Prefixo', 'Peer', 'Next hop', 'AS path', 'MED', 'Local pref', 'Melhor', 'OID de next hop'],
    (r) => [
      r.prefix,
      r.peerAddress,
      r.nextHop,
      r.asPath,
      r.med,
      r.localPref,
      r.isBest == null ? '—' : r.isBest ? 'Sim' : 'Não',
      r.oid,
    ],
  ],
  adjacencias: [
    'Vizinhos OSPF',
    ['Peer', 'Router ID', 'Estado', 'Interface local', 'Custo', 'OID de estado'],
    (r) => [r.peer, r.routerId, r.estado, r.interfaceLocal, r.custo, r.oid],
  ],
  routes: [
    'Rotas IPv4',
    ['Destino', 'Máscara', 'Next hop', 'ifIndex', 'Métrica', 'Protocolo', 'OID de next hop'],
    (r) => [r.destination, r.mask, r.nextHop, r.ifIndex || '—', r.metric, r.protocol, r.oid],
  ],
  mpls: [
    'Segmentos MPLS',
    ['Direção', 'Índice', 'Rótulo', 'ifIndex', 'Next hop', 'XC', 'OID'],
    (r) => [r.sentido, r.indice, r.rotulo, r.ifIndex, r.nextHop, r.xc, r.oid],
  ],
  vlans: [
    'PVID por porta',
    ['Porta bridge', 'ifIndex', 'Interface', 'PVID', 'OID'],
    (r) => [r.porta, r.indice, r.nome, r.vlan, r.oid],
  ],
  macEntries: [
    'Tabela MAC',
    ['MAC', 'Porta bridge', 'ifIndex', 'Interface', 'Estado'],
    (r) => [r.mac, r.portIndex, r.interfaceIndex, r.interfaceName, r.status],
  ],
};
let detalheErro = '';
function pintar() {
  if (modulosEngenharia.has(aba)) return pintarEngenharia();
  if(aba==='paineis') return pintarPaineis();
  if(aba==='isp') return pintarIsp();
  if (aba === 'sondas' || aba === 'impacto') return;
  if (aba === 'mapa' || aba === 'logica') return mapear();
  let html = '',
    sem = (msg) => '<div class="vazio">' + esc(msg) + '</div>';
  if (aba === 'sensores') {
    html = estado.sensores.length
      ? tabelaHtml(
          [
            'Fonte',
            'Ponto medido',
            'Sensor',
            'Porta ou canal',
            'Valor',
            'Estado',
            'Coleta válida',
            'Falhas',
            'Detalhes',
            'OID',
            'Ações',
          ],
          estado.sensores.map((x) => [
            nome(x.s.alvo),
            nome(x.s.pontoMedido || x.s.alvo),
            def(x.s.tipo)?.nome,
            x.s.rotulo,
            leitura(x),
            legivel(x.estado),
            data(x.instante),
            x.falhas,
            x.mensagem,
            x.s.oid || '—',
            () =>
              botao('Histórico', 'historico', x.s.id, 'link') +
              botao('Limites', 'limites', x.s.id, 'link') +
              botao('Excluir', 'excluir', x.s.id, 'link perigo'),
          ]),
          true,
        )
      : sem('Escolha um equipamento do inventário para configurar a primeira coleta.');
  }
  if (aba === 'interfaces') {
    html = interfaces
      ? '<div class="pad">' +
        esc(interfaces.sysName) +
        ' · ' +
        esc(data(interfaces.at)) +
        '<p>' +
        esc(interfaces.sysDescr) +
        '</p></div>' +
        tabelaHtml(
          ['ifIndex', 'Interface', 'Descrição', 'Link', 'Velocidade', 'Entrada', 'Saída', 'Uso', 'Δ erros'],
          interfaces.interfaces.map((i) => [
            i.index,
            i.name,
            i.alias,
            i.statusText,
            i.speedText,
            i.inText,
            i.outText,
            i.utilText,
            i.erros,
          ]),
          true,
        ) +
        '<h3 class="pad">Vizinhos observados</h3>' +
        tabelaHtml(
          ['Protocolo', 'Porta local', 'Vizinho', 'IP remoto', 'Porta remota'],
          (interfaces.neighbors || []).map((v) => [
            v.protocol,
            v.localPort,
            v.remoteName,
            v.remoteIp,
            v.remotePort,
          ]),
        )
      : sem(detalheErro || 'Aguardando leitura do equipamento.');
  }
  if (aba === 'rotas') {
    let cfg = colunas[tabela];
    html = ocupado
      ? sem('Consultando as MIBs do equipamento selecionado…')
      : rotas
        ? '<div class="pad">Consulta de ' +
          esc(data(rotas.instante)) +
          ' · ' +
          rotas[tabela].length +
          ' registros' +
          (rotas.incompletas
            ? ' · <b class="yellow">' + rotas.incompletas + ' consultas com falha ou limite de leitura</b>'
            : '') +
          '<p>As tabelas dependem das MIBs expostas pelo agente. Custo OSPF apenas em adjacências Full com interface correlacionada.</p></div>' +
          tabelaHtml(cfg[1], rotas[tabela].map(cfg[2]), true)
        : sem('Escolha um equipamento com SNMP e clique em Consultar SNMP.');
  }
  if (aba === 'alarmes') {
    html =
      '<h3 class="pad">Alarmes ativos e recentes</h3>' +
      tabelaHtml(
        ['Nível', 'Ativo', 'Alarme', 'Desde', 'Estado', 'Eventos', 'Detalhe'],
        estado.alarmes.map((a) => [
          () => nivel(a.nivel),
          nome(a.device) === 'Ativo ausente' ? a.device : nome(a.device),
          a.title,
          a.since,
          a.state,
          a.count,
          a.detail,
        ]),
      ) +
      '<h3 class="pad">Incidentes recentes</h3>' +
      tabelaHtml(
        ['Atualização', 'Título', 'Descrição', 'Nível', 'Estado','Histórico'],
        (incidentes || []).map((i) => [
          data(i.atualizadoEmUtc),
          i.titulo,
          i.descricao,
          () => nivel(i.nivel),
          i.estado,
          ()=>botao('Atender','atender-incidente',i.id,'link'),
        ]),
      );
  }
  if (aba === 'fluxos') html = fluxos ? painelFluxos(fluxos) : sem(erroFluxos || 'Consultando fluxos…');
  let scroll = $('conteudo').querySelector('.scroll'),
    x = scroll?.scrollLeft,
    y = scroll?.scrollTop;
  $('conteudo').innerHTML = html;
  $('conteudo')
    .querySelector('.scroll')
    ?.scrollTo(x || 0, y || 0);
}
async function extra() {
  if (aba === 'sondas' || aba === 'impacto') return atualizarOperacao();
  let id = sel,
    tab = aba;
  try {
    if (tab === 'interfaces' && id) {
      const resp = await api('interfaces?id=' + id);
      if (sel === id) interfaces = resp;
    } else if (tab === 'fluxos') return consultarFluxos();
    else if (tab === 'alarmes') incidentes = await api('incidentes');
    detalheErro = '';
  } catch (e) {
    if (tab === 'interfaces' && sel === id) {
      interfaces = null;
      detalheErro = e.message;
    } else aviso(e.message);
  }
  if (tab === aba) pintar();
}
async function atualizar() {
  if (carregando) return;
  carregando = true;
  try {
    const primeiro = !estado;
    estado = await api('estado');
    $('layout').hidden = $('detalhe').hidden = $('stats').hidden = $('tabs').hidden = false;
    document.dispatchEvent(new Event('linkvia-modulo'));
    ativos = [...estado.ativos, ...estado.passivos.map((p) => ({ ...p, p }))];
    for (const a of ativos) {
      const ss = estado.sensores.filter((x) => x.s.alvo === a.id || x.s.pontoMedido === a.id);
      a.critico = ss.some((x) => x.estado === 'Critico');
      a.aviso = ss.some((x) => ['Aviso', 'SemDados'].includes(x.estado));
    }
    if (!atual()) sel = ativos[0]?.id;
    if ($('clock').textContent === 'Sem atualização') aviso();
    $('clock').textContent = '●  Atualizado ' + new Date(estado.agora).toLocaleTimeString('pt-BR');
    $('rodape').textContent = [estado.armazenamento, estado.revisaoCadastro ? 'Rev. ' + estado.revisaoCadastro : '', estado.avisos].filter(Boolean).join(' · ');
    if (estado.erro || estado.manutencao) aviso(estado.manutencao || 'Um serviço de coleta foi interrompido.');
    $('stats').innerHTML = [
      ['Equipamentos', estado.ativos.length, ''],
      [
        'OLTs / CTOs',
        ativos.filter((a) => a.tipo === 'OLT').length + ' / ' + ativos.filter((a) => a.tipo === 'CTO').length,
        'blue',
      ],
      ['SNMP respondendo', ativos.filter((a) => a.responde).length, 'green'],
      [
        'Sensores com dados',
        estado.sensores.filter((x) => x.valor != null).length + ' / ' + estado.sensores.length,
        '',
      ],
      ['Alarmes ativos', estado.alarmes.filter((a) => a.state === 'Ativo').length, 'yellow'],
    ]
      .map(([k, v, c]) => '<div><span>' + k + '</span><strong class="' + c + '">' + v + '</strong></div>')
      .join('');
    lista();
    detalhes();
    if (primeiro) {
      mapaInicial();
      mudar(aba);
    } else {
      if (aba !== 'fluxos') pintar();
      if (['interfaces', 'fluxos', 'alarmes', 'sondas', 'impacto'].includes(aba)) await extra();
    }
  } catch (e) {
    $('clock').textContent = 'Sem atualização';
    aviso(e.message);
    if (estado && Date.now() - Date.parse(estado.agora) > 15000) {
      $('layout').hidden = true;
      $('detalhe').hidden = true;
      $('stats').hidden = true;
      document.dispatchEvent(new Event('linkvia-modulo'));
    }
  } finally {
    carregando = false;
  }
}
const campo = (id, titulo, valor = '', tipo = 'text', attrs = '') =>
  '<label>' +
  titulo +
  '<input name="' +
  id +
  '" type="' +
  tipo +
  '" value="' +
  esc(valor ?? '') +
  '" ' +
  (tipo === 'number' ? 'step="any"' : 'maxlength="96"') +
  ' ' +
  attrs +
  '></label>';
const num = (id, titulo, valor, attrs = '') => campo(id, titulo, valor, 'number', attrs);
const selecionarCampo = (id, titulo, opts) =>
  '<label>' + titulo + '<select name="' + id + '">' + opts + '</select></label>';
const escolha = (id, outro = false) =>
  selecionarCampo(
    id,
    'Equipamento ' + (outro ? 'B' : 'A'),
    ativos
      .filter((a) => !outro || a.id !== sel)
      .map((a) => opt(a.id, a.nome + ' · ' + a.tipo, sel))
      .join(''),
  );
function modal(titulo, conteudo, salvar) {
  $('erro').textContent = '';
  $('titulo').textContent = titulo;
  const form = $('form');
  form.innerHTML = conteudo + (salvar ? '<button class="main larga" type="submit">Salvar</button>' : '');
  form.onsubmit = async (e) => {
    e.preventDefault();
    if (!salvar) return;
    let valores = {};
    for (const input of form.elements)
      if (input.name && !input.disabled)
        valores[input.name] =
          input.type === 'number' ? (input.value === '' ? null : input.valueAsNumber) : input.value.trim();
    const btn = form.querySelector('[type=submit]');
    btn.disabled = true;
    try {
      await salvar(valores);
      $('janela').close();
      aviso();
      definido = '';
      await atualizar();
    } catch (err) {
      $('erro').textContent = err.message;
    } finally {
      btn.disabled = false;
    }
  };
  $('janela').showModal();
}
function editar(a, local) {
  const p = a?.p,
    t = a?.tipo === 'Roteador' ? 'Router' : a?.tipo === 'Transporte óptico' ? 'DWDM' : a?.tipo;
  modal(
    a ? 'Editar ponto' : 'Novo ponto passivo',
    campo('nome', 'Nome', a?.nome, 'text', 'required') +
      selecionarCampo('tipo', 'Tipo', opcoes(estado.tipos, t || 'CTO')) +
      campo('pop', 'POP ou região', a?.pop) +
      num('capacidade', 'Capacidade em portas', p?.capacidade, 'min="1"') +
      num('ocupadas', 'Portas ocupadas', p?.ocupadas, 'min="0"') +
      '<p>Use coordenadas WGS 84 em graus decimais. Deixe ambas vazias para manter o ponto apenas na topologia.</p>' +
      num('latitude', 'Latitude', local?.[0] ?? p?.latitude) +
      num('longitude', 'Longitude', local?.[1] ?? p?.longitude) +
      (a
        ? ''
        : '<p>O ponto passivo representa infraestrutura cadastrada. Para monitorar um equipamento, adicione-o ao inventário no aplicativo.</p>'),
    (v) => api('ponto', { ...v, id: a?.id || vazio }),
  );
}
function enlace() {
  if (ativos.length < 2) throw Error('Cadastre ao menos dois pontos para ligar portas.');
  modal(
    'Ligar portas',
    escolha('a') +
      escolha('b', true) +
      campo('portaA', 'Porta A', '', 'text', 'required') +
      campo('portaB', 'Porta B', '', 'text', 'required') +
      selecionarCampo('camada', 'Camada ou tecnologia', opcoes(estado.camadas)) +
      campo('circuito', 'Circuito, VLAN ou canal'),
    (v) => api('enlace', { ...v, id: vazio }),
  );
  const f = $('form').elements;
  f.a.onchange = () => {
    f.b.innerHTML = ativos
      .filter((a) => a.id !== f.a.value)
      .map((a) => opt(a.id, a.nome + ' · ' + a.tipo))
      .join('');
  };
}
function novaSonda() {
  if (!estado.ativos.length) throw Error('Cadastre um equipamento no aplicativo antes de configurar sensores.');
  modal(
    'Adicionar sensor',
    selecionarCampo('alvo', 'Equipamento', estado.ativos.map((a) => opt(a.id, a.nome, sel)).join('')) +
      selecionarCampo('tipo', 'Medição', estado.catalogo.map((x) => opt(x.id, x.nome + ' · ' + x.id)).join('')) +
      campo('rotulo', 'Porta, canal ou rótulo', '', 'text', 'required') +
      num('intervalo', 'Intervalo em segundos', 60, 'required min="5" max="86400"') +
      selecionarCampo(
        'pontoMedido',
        'Ponto medido no mapa',
        opt('', 'Próprio equipamento') + ativos.map((a) => opt(a.id, a.nome + ' · ' + a.tipo)).join(''),
      ) +
      num('porta', 'Porta TCP ou HTTP') +
      campo('oid', 'OID com índice') +
      num('fator', 'Fator de conversão', 1) +
      num('ignorar', 'Valor bruto inválido') +
      '<p id="ajuda"></p>' +
      num('criticoMin', 'Crítico abaixo de') +
      num('minimo', 'Aviso abaixo de') +
      num('maximo', 'Aviso acima de') +
      num('criticoMax', 'Crítico acima de') +
      '<p>Limites opcionais aplicados após conversão. A falha de três coletas consecutivas gera alarme.</p>',
    (v) => api('sensor', { oid: '', fator: 1, ...v, pontoMedido: v.pontoMedido || null, id: vazio }),
  );
  const f = $('form').elements;
  function escolhaTipo() {
    const tipo = f.tipo.value,
      snmp = def(tipo).snmp;
    for (const k of ['oid', 'fator', 'ignorar', 'pontoMedido', 'porta']) {
      const ocultar = k === 'porta' ? !['tcp.port', 'http.response', 'https.response'].includes(tipo) : !snmp;
      f[k].disabled = ocultar;
      f[k].parentNode.hidden = ocultar;
    }
    f.porta.required = tipo === 'tcp.port';
    f.oid.required = f.fator.required = snmp;
    $('ajuda').textContent =
      (unidade(tipo) || 'Valor numérico') +
      ' · ' +
      (snmp
        ? 'Use a instância, escala e sentinela da MIB do fabricante. Valor = leitura × fator.'
        : tipo === 'dns.query'
          ? 'Usa o resolvedor do sistema e o nome do inventário.'
          : tipo.includes('http')
            ? 'HEAD na raiz, sem redirecionamento.'
            : 'Latência da operação.');
  }
  f.tipo.onchange = escolhaTipo;
  escolhaTipo();
}
function ajustar(id) {
  const s = sensor(id).s;
  modal(
    'Limites · ' + s.rotulo,
    '<p>' +
      esc(def(s.tipo).nome) +
      ' ' +
      esc(unidade(s.tipo)) +
      ' · Os novos limites valem a partir da próxima coleta.</p>' +
      num('criticoMin', 'Crítico abaixo de', s.criticoMin) +
      num('minimo', 'Aviso abaixo de', s.minimo) +
      num('maximo', 'Aviso acima de', s.maximo) +
      num('criticoMax', 'Crítico acima de', s.criticoMax) +
      num('intervalo', 'Intervalo em segundos', s.intervalo, 'required min="5" max="86400"'),
    (v) => api('limites', { ...s, ...v }),
  );
}
async function historico(id) {
  const x = sensor(id),
    itens = await api('historico?id=' + id);
  if (!itens.length) throw Error('Ainda não há amostras válidas para este sensor.');
  const valores = itens.map((i) => i.v),
    min = Math.min(...valores),
    max = Math.max(...valores),
    t0 = Date.parse(itens[0].t),
    t1 = Date.parse(itens.at(-1).t);
  let d = '',
    marcas = '';
  itens.forEach((i, n) => {
    let a = 18 + (484 * (Date.parse(i.t) - t0)) / (t1 - t0 || 1),
      b = max === min ? 72 : 129 - (112 * (i.v - min)) / (max - min);
    d +=
      (n && Date.parse(i.t) - Date.parse(itens[n - 1].t) < x.s.intervalo * 2000 ? 'L' : 'M') + a + ' ' + b + ' ';
    marcas +=
      '<circle cx="' +
      a +
      '" cy="' +
      b +
      '" r="2" fill="#57e6cd"><title>' +
      esc(data(i.t) + ' · ' + numero(i.v)) +
      '</title></circle>';
  });
  modal(
    x.s.rotulo + ' · ' + def(x.s.tipo).nome,
    tendenciaIsp(x,itens) + '<p>' +
      itens.length +
      ' amostras · mínimo ' +
      numero(min) +
      ' · máximo ' +
      numero(max) +
      ' ' +
      esc(unidade(x.s.tipo)) +
      '</p><svg class="chart" viewBox="0 0 520 146" role="img" aria-label="Histórico de medidas válidas"><path d="' +
      d +
      '" stroke="#29cfff" stroke-width="2" fill="none"/>' +
      marcas +
      '</svg><p>' +
      data(itens[0].t) +
      ' até ' +
      data(itens.at(-1).t) +
      '</p>' +
      tabelaHtml(
        ['Data', 'Valor', 'Origem'],
        itens.reverse().map((i) => [data(i.t), numero(i.v) + ' ' + unidade(x.s.tipo), i.origem]),
      ),
  );
}
document.addEventListener('click', async (e) => {
  let b = e.target.closest('button');
  if (!b || !estado) return;
  const { acao, id, tab } = b.dataset;
  try {
    if (tab) {
      mudar(tab);
      return;
    }
    if (!acao) return;
    aviso();
    switch (acao) {
      case 'engenharia': editarEngenharia(id); break;
      case 'consultar-engenharia': await consultarEngenharia(); break;
      case 'calcular-redundancia': calcularRedundancia(); break;
      case 'painel-backbone': selecionarPainelBackbone(); break;
      case 'preparar-backbone': prepararBackbone(); break;
      case 'avaliar-optica-preventiva': avaliarOpticaPreventiva(); break;
      case 'simular-backbone': simularBackbone(); break;
      case 'calcular-backbone': calcularBackbone(); break;
      case 'consultar-prefixo-backbone': consultarPrefixoBackbone(); break;
      case 'consultar-vlan': consultarVlan(); break;
      case 'calcular-previsao': calcularPreditiva(); break;
      case 'novo-rack': editarRack(); break;
      case 'editar-rack': editarRack(id); break;
      case 'montar-rack': editarMontagemRack(id); break;
      case 'editar-montagem-rack': editarMontagemRack(id,b.dataset.equipamento); break;
      case 'desmontar-rack': await desmontarRack(id,b.dataset.equipamento); break;
      case 'excluir-rack': await excluirRack(id); break;
      case 'nova-rede-ipam': editarRedeIpam(); break;
      case 'editar-rede-ipam': editarRedeIpam(id); break;
      case 'remover-rede-ipam': await removerRedeIpam(id); break;
      case 'reservar-ipam': editarReservaIpam(id); break;
      case 'remover-reserva-ipam': await removerReservaIpam(id,b.dataset.ip); break;
      case 'descobrir-ipam': descobrirIpam(id); break;
      case 'dhcp-ipam': consultarDhcpIpam(id); break;
      case 'dns-ipam': consultarDnsIpam(id); break;
      case 'novo-canal-optico': editarCanalOptico(); break;
      case 'editar-canal-optico': editarCanalOptico(id); break;
      case 'remover-canal-optico':
        if(confirm('Remover o cadastro do canal e preservar seus sensores?')) { await api('remover-canal-optico?id='+id,{}); await consultarEngenharia(); }
        break;
      case 'desvincular':
        if (confirm('Retirar este enlace da análise e manter o cadastro no mapa?')) {
          await api('desvincular?id=' + id, {});
          await atualizar();
        }
        break;
      case 'csv-operacao': exportarOperacao(); break;
      case 'plano': abrirPlano(); break;
      case 'novo-painel': configurarPainel(); break;
      case 'editar-painel': configurarPainel(atualPainel()); break;
      case 'girar-paineis': giroDePaineis(); break;
      case 'excluir-painel':
        if(confirm('Excluir este painel e preservar seus sensores?')){
          await api('remover-painel?id='+atualPainel().id,{});
          pararGiro();
          await atualizar();
        }
        break;
      case 'mibs': importarMibs(); break;
      case 'auto-modelo': descobertaPorModelo(); break;
      case 'modelos-snmp': editarModelosSnmp(); break;
      case 'simular-bgp': simularBgpIsp(); break;
      case 'atender-incidente': atenderIncidente(id); break;
      case 'ordens-isp': await listarOrdensIsp(); break;
      case 'abrir-os': abrirOrdemIsp(id); break;
      case 'ver-os': await ordemIsp(id); break;
      case 'grupo-isp': grupoIsp(id); break;
      case 'modelo-isp': modeloIsp(); break;
      case 'erp-isp': contratosIsp(); break;
      case 'descobrir-isp': await descobrirIsp(id); break;
      case 'perfil-fabricante': await perfilFabricante(id); break;
      case 'relatorios-isp': editorRelatorios(id); break;
      case 'mapa-isp': mudar('mapa'); selecionar(id,true); break;
      case 'politica': await editarPolitica(id); break;
      case 'tv': document.body.classList.toggle('modo-tv'); break;
      case 'selecionar':
        selecionar(id);
        break;
      case 'editar':
        editar(atual());
        break;
      case 'sensor':
        novaSonda();
        break;
      case 'enlace':
        enlace();
        break;
      case 'posicionar':
        foco = !foco;
        ferramentas();
        mapear();
        break;
      case 'ajustar':
        definido = '';
        mapear();
        break;
      case 'ruas':
        if (ruas) {
          geo.removeLayer(ruas);
          ruas = null;
        } else if (
          confirm(
            'Ativar OpenStreetMap? O provedor receberá o IP da conexão e as áreas visualizadas. Os nomes e dados dos ativos ficam no painel local.',
          )
        ) {
          ruas = L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution:
              '© <a href="https://www.openstreetmap.org/copyright" target="_blank" rel="noopener">OpenStreetMap contributors</a>',
          }).addTo(geo);
          ruas.on('tileerror', () => aviso('Falha ao carregar ruas. Os pontos locais continuam disponíveis.'));
        }
        ferramentas();
        mapear();
        break;
      case 'limites':
        ajustar(id);
        break;
      case 'historico':
        await historico(id);
        break;
      case 'pagina':
        indice = Number(id);
        pintar();
        break;
      case 'excluir':
        if (confirm('Remover este registro do cadastro?')) {
          await api('excluir?id=' + id, {});
          await atualizar();
        }
        break;
      case 'rotas':
        if (ocupado) return;
        if (!atual()?.snmp) throw Error('Selecione um equipamento com SNMP habilitado.');
        let alvo = sel;
        ocupado = true;
        rotas = null;
        ferramentas();
        pintar();
        try {
          const r = await api('tabelas?id=' + alvo, {});
          if (sel === alvo) rotas = r;
        } finally {
          ocupado = false;
          ferramentas();
          pintar();
        }
        break;
    }
  } catch (err) {
    aviso(err.message);
  }
});
$('novo').onclick = () => {
  if (estado) editar(null);
};
$('fechar').onclick = () => $('janela').close();
$('busca').oninput = () => {
  if (estado) lista();
};
async function iniciar() {
  try {
    if (!entrar) {
      encerrarSessao();
      throw Error('Abra a central novamente pelo aplicativo.');
    }
    const bilhete = token;
    const sessao = (await api('entrar', {})).token;
    if (typeof sessao !== 'string' || !formatoToken.test(sessao) || sessao === bilhete) {
      encerrarSessao();
      throw Error('Não foi possível estabelecer uma sessão segura.');
    }
    token = sessao;
    await atualizar();
    setInterval(() => {
      if (!token) return;
      if ($('janela').open) {
        api('sessao').catch(() => {
          $('janela').close();
          aviso('Sessão indisponível. Abra novamente pelo aplicativo.');
        });
      } else if (!document.hidden) atualizar();
    }, 5000);
  } catch (e) {
    $('clock').textContent = 'Sem sessão';
    aviso(e.message);
  }
}
iniciar();
