'use strict';
let minutosFluxos = 60, exportadorFluxos = '', consultaFluxos = 0, erroFluxos = '';
const horaFluxo = new Intl.DateTimeFormat('pt-BR', { hour: '2-digit', minute: '2-digit' });
const escalaFluxo = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 2 });

function volume(bytes) {
  const unidades = ['B', 'kB', 'MB', 'GB', 'TB', 'PB', 'EB', 'ZB', 'YB'];
  let i = 0;
  while (bytes >= 1000 && i < unidades.length - 1) {
    bytes /= 1000;
    i++;
  }
  return escalaFluxo.format(bytes) + ' ' + unidades[i];
}

function opcoesExportadores(itens) {
  const ips = itens.map((f) => f.ip).sort();
  if (exportadorFluxos && !ips.includes(exportadorFluxos)) ips.push(exportadorFluxos);
  return opt('', 'Todos os exportadores', exportadorFluxos) + opcoes(ips, exportadorFluxos);
}

function controlesFluxos() {
  return '<select id="janelaFluxos" aria-label="Período do histórico">' +
    [60, 360, 1440].map((m) => opt(m, 'Histórico de ' + m / 60 + ' h', minutosFluxos)).join('') +
    '</select><select id="fonteFluxos" aria-label="Exportador das conversas recentes">' +
    opcoesExportadores(fluxos?.resumo.exportadores || []) + '</select>';
}

function ligarControlesFluxos() {
  $('filtro').placeholder = 'Filtrar conversas';
  $('filtro').setAttribute('aria-label', 'Filtrar conversas');
  $('janelaFluxos').onchange = $('fonteFluxos').onchange = () => {
    minutosFluxos = Number($('janelaFluxos').value);
    exportadorFluxos = $('fonteFluxos').value;
    indice = 0;
    consultarFluxos();
  };
}

async function consultarFluxos() {
  const pedido = ++consultaFluxos;
  try {
    const [resumo, historico] = await Promise.all([
      api('v1/fluxos' + (exportadorFluxos ? '?exportador=' + encodeURIComponent(exportadorFluxos) : '')),
      api('v1/fluxos/historico?minutos=' + minutosFluxos),
    ]);
    if (pedido !== consultaFluxos || aba !== 'fluxos') return;
    const seletor = $('fonteFluxos');
    const opcoes = opcoesExportadores(resumo.exportadores);
    if (seletor.dataset.lista !== opcoes) {
      seletor.innerHTML = opcoes;
      seletor.dataset.lista = opcoes;
    }
    fluxos = { resumo, historico };
    erroFluxos = '';
  } catch (e) {
    if (pedido !== consultaFluxos || aba !== 'fluxos') return;
    fluxos = null;
    erroFluxos = e.message;
  }
  pintar();
}

function graficoFluxos(h) {
  const passo = h.minutos === 60 ? 1 : h.minutos === 360 ? 5 : 15;
  const inicio = Date.parse(h.inicio);
  const grupos = Array.from({ length: h.minutos / passo }, (_, i) => ({
    em: inicio + i * passo * 60000, bytes: 0, minutos: 0,
  }));
  for (const m of h.itens) {
    const g = grupos[Math.floor((Date.parse(m.minuto) - inicio) / (passo * 60000))];
    g.bytes += m.bytes;
    g.minutos++;
  }
  const pico = Math.max(...grupos.map((g) => g.bytes));
  const barras = grupos.map((g) => {
    const rotulo = data(g.em) + ' · ' + (g.minutos
      ? volume(g.bytes) + ' · ' + g.minutos + '/' + passo + ' min com dados'
      : 'Sem dados');
    const altura = pico ? 100 * g.bytes / pico : 0;
    return '<div class="faixa-fluxo" title="' + esc(rotulo) + '">' +
      (g.minutos ? '<i class="' + (g.minutos < passo ? 'incompleta' : '') + '" style="height:' + altura + '%"></i>' : '') +
      '</div>';
  }).join('');
  const rotulos = [0, 0.25, 0.5, 0.75, 1].map((x) =>
    '<span>' + horaFluxo.format(x === 1 ? Date.parse(h.ate) : inicio + x * h.minutos * 60000) + '</span>').join('');
  return `<section class="serie-fluxo">
    <div class="linha"><h3>Volume por ${passo === 1 ? 'minuto' : passo + ' minutos'}</h3><span>Máximo de ${volume(pico)}</span></div>
    <div class="barras-fluxo" role="img" aria-label="Volume observado em ${h.comDados} minutos. Máximo de ${volume(pico)} por intervalo.">${barras}</div>
    <div class="linha eixo-fluxo">${rotulos}</div>
    <small>Horário local de recepção · Lacunas indicam ausência de registros. O último intervalo está em curso.</small>
  </section>`;
}

function protocolosFluxo(h) {
  const protocolos = [['TCP', h.tcp, 'var(--cyan)'], ['UDP', h.udp, 'var(--green)'],
    ['Outros', Math.max(0, h.bytes - h.tcp - h.udp), 'var(--yellow)']];
  return '<section class="protocolos-fluxo"><h3>Volume por protocolo</h3>' + protocolos.map(([nome, bytes, cor]) => {
    const parte = h.bytes ? bytes / h.bytes * 100 : 0;
    return `<div class="linha"><span>${nome}</span><span>${volume(bytes)} · ${h.bytes ? escalaFluxo.format(parte) + '%' : '—'}</span></div>
      <div class="trilho-fluxo"><i style="width:${parte}%;background:${cor}"></i></div>`;
  }).join('') + '</section>';
}

function painelFluxos({ resumo: f, historico: h }) {
  const a = h.armazenamento, avisos = [];
  if (!f.ativo) avisos.push('Para receber fluxos, inicie o aplicativo com o IP local, a porta UDP e os IPs dos exportadores. Consulte o guia da Preview 40.');
  if (a.falhaLeitura || a.falhaGravacao || a.falhaExpurgo) {
    const falhas = [a.falhaLeitura && 'leitura', a.falhaGravacao && 'gravação', a.falhaExpurgo && 'limpeza'].filter(Boolean);
    avisos.push('Falha de ' + falhas.join(', ') + '. ' + (a.tipo === 'PostgreSQL'
      ? 'Confira a conexão e a instalação de 007_fluxos.sql.' : 'Confira a pasta de fluxos e suas permissões.'));
  }
  if (f.parcial) avisos.push('Lista recente limitada a 10 mil registros. O histórico inclui todos os registros processados.');
  const fonte = f.exportadores.find((s) => s.ip === f.exportador);
  const metricas = [
    ['Volume observado', h.comDados ? volume(h.bytes) : '—'],
    ['Registros', numero(h.registros)],
    ['Minutos com dados', numero(h.comDados) + ' / ' + numero(h.minutos)],
    ['Volume IPv6', h.comDados ? volume(h.ipv6) : '—'],
    ['Com amostragem indicada', numero(h.amostrados)],
  ].map(([k, v]) => dado(k, v)).join('');
  const conversas = f.top.length ? tabelaHtml(
    ['Formato', 'Exportador', 'IP de origem', 'Porta', 'IP de destino', 'Porta', 'Protocolo', 'Bytes', 'Registros', 'Amostragem', 'Último'],
    f.top.map(({ key: k, bytes, registros, ultimo }) => [
      k.formato, k.exportador, k.origem, k.portaOrigem || '—', k.destino, k.portaDestino || '—',
      ({ 1: 'ICMP', 6: 'TCP', 17: 'UDP', 58: 'ICMPv6' })[k.protocolo] || k.protocolo,
      bytes.toLocaleString('pt-BR'), registros, k.amostragem ? '1 / ' + numero(k.amostragem) : '—', data(ultimo),
    ]), true) : '';
  return `<div class="painel-fluxos">
    <div class="linha estado-fluxo">
      <b class="${f.ativo ? 'green' : 'yellow'}">●  ${esc(f.estado)}</b>
      <span>Último datagrama válido · ${esc(data(f.ultimaRecepcao))}</span>
      <span>${esc(a.tipo)} · ${!a.carregado ? 'histórico pendente' : a.pendentes ? numero(a.pendentes) + ' min a gravar' : 'sem gravações pendentes'}</span>
    </div>
    ${avisos.map((msg) => '<p class="yellow">' + esc(msg) + '</p>').join('')}
    <h3>Todos os exportadores · ${h.minutos / 60} h</h3>
    <div class="dados totais-fluxo">${metricas}</div>
    ${h.comDados ? '<div class="graficos-fluxo">' + graficoFluxos(h) + protocolosFluxo(h) + '</div>' :
      '<div class="sem-fluxos">' + (a.falhaLeitura ? 'Histórico indisponível.' : !a.carregado ? 'Carregando histórico…' : 'Nenhum registro recebido neste período.') + '</div>'}
    <div class="diagnostico-fluxo">
      <strong>Desde a abertura</strong>
      <span>Datagramas válidos  ${numero(f.aceitos)}</span><span>Modelos  ${numero(f.modelos)}</span>
      <span class="${f.semModelo ? 'yellow' : ''}">Conjuntos sem modelo  ${numero(f.semModelo)}</span>
      <span>Bloqueados por origem  ${numero(f.bloqueados)}</span><span>Inválidos  ${numero(f.invalidos)}</span>
      <span>Acima do limite  ${numero(f.excedentes)}</span>
    </div>
    <div class="linha"><h3>Maiores conversas · últimos 5 min</h3>
      <span>${f.exportador ? esc(f.exportador) + (fonte ? ' · ' + volume(fonte.bytes) : '') :
        numero(f.exportadores.length) + (f.exportadores.length === 1 ? ' exportador' : ' exportadores')} · ${numero(f.registros)} registros</span></div>
    <small>Até 100 conversas por volume. O exportador e a busca filtram só a tabela. Os volumes usam os bytes informados, sem extrapolar amostras.</small>
    ${f.top.length ? '' : '<p>Sem conversas recentes para esta seleção.</p>'}
  </div>${conversas}`;
}
