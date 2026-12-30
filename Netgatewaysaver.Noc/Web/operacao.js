'use strict';
let versaoOperacao = 0, painelAtual, slaPop, assinaturaRedes = '';
const formatoNoc = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 2 });
const formatarNoc = (n, unidade = '') => n == null ? '—' : formatoNoc.format(n) + unidade;
const nomeTrecho = e => nome(e.a) + ' / ' + e.portaA + ' → ' + nome(e.b) + ' / ' + e.portaB + (e.circuito ? ' · ' + e.circuito : '');
const preferencia = k => sessionStorage.getItem('operacao.' + k) || '';
const guardar = k => sessionStorage.setItem('operacao.' + k, $(k).value);
const avisoNoc = t => '<div class="vazio">' + esc(t) + '</div>';
const selecionarNoc = (id, nome, lista) => '<label>' + nome + '<select id="' + id + '">' + lista + '</select></label>';
const trecho = id => estado.enlaces.find(e => e.id === id);

function ferramentasOperacao() {
  const f = $('ferramentas');
  if (aba === 'sondas') {
    f.innerHTML = '<h2>Sondas por POP</h2>' +
      selecionarNoc('popTela', 'Local', opt('', 'Todos os POPs', '')) +
      selecionarNoc('situacaoTela', 'Exibir', opt('', 'Todos os estados', preferencia('situacaoTela')) +
        opt('falhas','Só pendências',preferencia('situacaoTela')) + opt('ok','Só saudáveis',preferencia('situacaoTela'))) +
      selecionarNoc('horasTela','SLA observado',[1,6,24,168,720,2160,8760].map(n => opt(String(n),n<=24?n+' h':n/24+' dias',preferencia('horasTela') || '24')).join('')) +
      '<input id="buscarSonda" type="search" aria-label="Filtrar sensores" placeholder="Sensor ou tipo">' + botao('Exportar CSV','csv-operacao') + botao('Modo TV','tv') + botao('Plano de coleta','plano','','main');
    $('buscarSonda').oninput = () => { if (painelAtual) exibirSondas(painelAtual); };
    for (const id of ['popTela','situacaoTela','horasTela']) $(id).onchange = () => {
      guardar(id);
      atualizarOperacao();
    };
    return;
  }
  const redes = [...new Set(estado.enlaces.map(x => x.engenharia?.rede).filter(Boolean))].sort();
  assinaturaRedes = JSON.stringify(estado.enlaces);
  f.innerHTML = '<h2>Impacto e rotas</h2>' + (redes.length ?
      selecionarNoc('redeNoc','Rede',opcoes(redes,preferencia('redeNoc'))) +
      selecionarNoc('deNoc','Origem','') + selecionarNoc('ateNoc','Destino','') +
      selecionarNoc('falhaNoc','Cenário','') + selecionarNoc('quedaNoc','Queda de ponto','') + '<label>Demanda adicional em Mbps<input id="demandaNoc" type="number" min="0" max="100000000" step="any" value="' +
      esc(preferencia('demandaNoc') || '0') + '"></label>' + botao('Exportar CSV','csv-operacao') : '');
  if (!redes.length) return;
  function opcoesDaRede() {
    const lista = estado.enlaces.filter(x => x.engenharia?.rede === $('redeNoc').value);
    const ids = [...new Set(lista.flatMap(e => [e.a,e.b]))];
    for (const id of ['deNoc','ateNoc']) $(id).innerHTML = ids.map(x => opt(x,nome(x),preferencia(id))).join('');
    if ($('deNoc').value === $('ateNoc').value) $('ateNoc').value = ids.find(id => id !== $('deNoc').value);
    const recursos=new Map(lista.map(e=>[e.id,e]));
    for(const e of recursos.values()) {
      const suporte=trecho(e.engenharia?.suporte);
      if(suporte) recursos.set(suporte.id,suporte);
    }
    const pontos=[...new Set([...recursos.values()].flatMap(e=>[e.a,e.b]))];
    $('quedaNoc').innerHTML=opt('','Nenhum','')+pontos.map(id=>opt(id,nome(id),preferencia('quedaNoc'))).join('');
    $('falhaNoc').innerHTML = opt('', 'Somente eventos atuais', preferencia('falhaNoc')) +
      [...recursos.values()].map(e => opt(e.id, 'Retirar ' + nomeTrecho(e),preferencia('falhaNoc'))).join('');
  }
  opcoesDaRede();
  for (const id of ['redeNoc','deNoc','ateNoc','falhaNoc','quedaNoc','demandaNoc']) $(id).onchange = () => {
    guardar(id);
    if (id === 'redeNoc') opcoesDaRede();
    atualizarOperacao();
  };
}

async function atualizarOperacao() {
  const seq = ++versaoOperacao;
  const alvo = $('conteudo');
  if (!alvo.innerHTML) alvo.innerHTML = avisoNoc('Consultando a central…');
  try {
    if (aba === 'sondas') {
      const p = await api('v1/sondas');
      if (seq !== versaoOperacao) return;
      const lista = p.itens.map(x => x.pop);
      const selPop = $('popTela');
      if (selPop.dataset.lista !== JSON.stringify(lista)) {
        selPop.innerHTML = opt('', 'Todos os POPs', preferencia('popTela')) + opcoes(lista,preferencia('popTela'));
        selPop.dataset.lista = JSON.stringify(lista);
      }
      const pop = selPop.value, horas = $('horasTela').value;
      if (pop && (slaPop?.pop !== pop || slaPop?.horas !== horas || Date.now() - slaPop.quando > 60000)) {
        const s = await api(+horas>24 ? 'v1/sondas/arquivo?'+new URLSearchParams({pop,dias:horas/24}) : 'v1/sondas/sla?' + new URLSearchParams({pop,horas}));
        if (seq !== versaoOperacao) return;
        slaPop = { ...s, horas, quando: Date.now() };
      }
      painelAtual = p;
      exibirSondas(p);
    } else if (aba === 'impacto') {
      if (assinaturaRedes !== JSON.stringify(estado.enlaces)) ferramentasOperacao();
      if (!$('redeNoc')) return exibirImpacto(null);
      const q = new URLSearchParams({rede: $('redeNoc').value, origem: $('deNoc').value, destino: $('ateNoc').value,
        demanda: $('demandaNoc').value});
      if ($('quedaNoc').value) q.set('queda',$('quedaNoc').value);
      if ($('falhaNoc').value) q.set('falha',$('falhaNoc').value);
      const d = await api('v1/impacto?' + q);
      if (seq === versaoOperacao) exibirImpacto(d);
    }
  } catch (e) {
    if (seq !== versaoOperacao) return;
    painelAtual = null;
    if (aba === 'impacto') exibirImpacto(null,e.message);
    else alvo.innerHTML = avisoNoc(e.message + ' Confira a migração 009 e a conexão com o PostgreSQL.');
  }
}

function exibirSondas(p) {
  if (!p.configurado || !p.itens.length) {
    $('conteudo').innerHTML = avisoNoc(p.configurado ? 'Nenhuma sonda publicou medições. Inicie a sonda do POP com o plano de coleta.' :
      'As sondas distribuídas usam o PostgreSQL. Abra o aplicativo com iniciar-postgresql.ps1 para consultar os POPs.');
    return;
  }
  const pop = $('popTela').value, filtro = $('situacaoTela').value, termo = $('buscarSonda').value.toLowerCase();
  const itens = p.itens.filter(x => !pop || x.pop === pop);
  const sla = new Map((pop && slaPop?.pop === pop ? slaPop.itens : []).map(s => [s.id,s]));
  let linhas = [];
  const cards = itens.map(x => {
    for (const l of x.leituras) {
      const s = sla.get(l.id);
      const status = x.atual ? l.estado : 'Sem contato';
      if (filtro === 'ok' && status !== 'OK' || filtro === 'falhas' && status === 'OK' ||
          ![l.id,l.tipo].join(' ').toLowerCase().includes(termo)) continue;
      const classe = status === 'OK' ? 'green' : status === 'Crítico' ? 'red' : 'yellow';
      const valores = [x.pop,l.id,l.tipo,() => '<b class="' + classe + '">' + esc(status) + '</b>',
        x.atual ? formatarNoc(l.valor,' ' + l.unidade) : '—', x.atual ? l.causa || '—' : 'Sonda atrasada'];
      if (pop) valores.push(formatarNoc(s?.disponibilidade,'%'),s?.cobertura > 0 && s.cobertura < .01 ? '<0,01%' : formatarNoc(s?.cobertura,'%'),
        x.atual ? formatarNoc(s?.horasAteLimite,' h') : '—');
      valores.push(()=>botao('Configurar','politica',x.pop+'/'+l.id));
      linhas.push(valores);
    }
    const fora = x.leituras.filter(l => l.estado !== 'OK').length;
    return '<section><small>' + esc(x.pop) + ' · ' + esc(x.no) + '</small><strong class="' +
      (!x.atual ? 'red' : fora ? 'yellow' : 'green') + '">' + (!x.atual ? 'Sem contato' :
      (x.leituras.length-fora) + ' / ' + x.leituras.length + ' saudáveis') + '</strong><small>' + esc(data(x.instante)) + '</small></section>';
  }).join('');
  $('conteudo').innerHTML = '<div class="grade-noc">' + cards + '</div><p class="nota-noc">' +
    ($('horasTela').value>24 && pop ? 'Dias completos em UTC. Dias sem dados reduzem a cobertura. ' : '') + (pop ? 'Disponibilidade sobre o tempo medido. A cobertura mostra quanto do período foi observado. A previsão depende de tendência consistente.' :
    'Escolha um POP para ver disponibilidade, cobertura e previsão até o limite.') + '</p>' +
    tabelaHtml(['POP','Sensor','Tipo','Estado','Leitura','Causa ou dependência',...(pop ? ['Disponibilidade','Cobertura','Até o limite'] : []),'Política'],linhas);
}

function editarEngenharia(id) {
  const e = trecho(id), p = e.engenharia || {};
  modal('Configurar enlace', '<p>' + esc(nomeTrecho(e)) + '</p>' +
    campo('rede','Nome da rede de análise',p.rede || 'Transporte','text','required') +
    num('custo','Custo do enlace',p.custo || 1,'min="1" required') +
    num('capacidadeMbps','Capacidade em Mbps',p.capacidadeMbps,'min="0.001" required') +
    num('reservaMbps','Reserva em Mbps',p.reservaMbps || 0,'min="0" required') +
    campo('grupo','Grupo de risco principal (fibra, duto, energia)',p.grupo) +
    campo('gruposDeRisco','Grupos adicionais separados por ;',(p.gruposDeRisco??[]).join('; '),'text','maxlength="1552"')+
    selecionarCampo('suporte','Enlace de suporte',opt('','Sem suporte','')+estado.enlaces.filter(x=>x.id!==id && x.engenharia)
      .map(x=>opt(x.id,x.engenharia.rede+' · '+nomeTrecho(x),p.suporte)).join(''))+
    selecionarCampo('sentido','Sentido',opt('ambos','Ambos','') + opt('ida','A para B',p.unidirecional ? 'ida' : '')) +
    selecionarCampo('sensor','Falha no limite crítico',opt('', 'Sem vínculo',p.sensor) +
      estado.sensores.filter(({s}) => [s.alvo,s.pontoMedido].some(v => v === e.a || v === e.b))
        .map(({s}) => opt(s.id, s.rotulo + ' · ' + s.tipo,p.sensor)).join('')) +
    '<p>Para medir o uso, informe o ifIndex da ponta A ou o POP e o ID de uma medição em Mbps.</p>' +
    num('interfaceA','ifIndex da ponta A',p.interfaceA,'min="1"') +
    campo('pop','POP da sonda',p.pop) + campo('medicao','ID da medição',p.medicao),
    v => api('engenharia?id=' + id, {rede:v.rede,custo:v.custo,capacidadeMbps:v.capacidadeMbps,reservaMbps:v.reservaMbps,
      grupo:v.grupo,gruposDeRisco:[...new Set(v.gruposDeRisco.split(';').map(x=>x.trim()).filter(Boolean))],suporte:v.suporte||null,sensor:v.sensor || null,interfaceA:v.interfaceA,pop:v.pop || null,medicao:v.medicao || null,unidirecional:v.sentido === 'ida'}));
}

function exibirImpacto(d, erro) {
  const ids = lista => lista.map(nome).map(esc).join(', ') || 'Nenhum';
  const analise = new Map((d?.enlaces || []).map(e => [e.id,e]));
  const caminho = (titulo,c) => '<section><small>' + titulo + '</small><strong>' +
    (c ? c.pontos.map(nome).map(esc).join(' → ') : 'Indisponível') + '</strong>' +
    (c ? '<small>Custo ' + numero(c.custo) + ' · Livre ' + formatarNoc(c.livreMbps,' Mbps') + '</small>' : '') + '</section>';
  const linhas = estado.enlaces.map(e => {
    const x = analise.get(e.id);
    const evidencia = x?.evidencia || (d?.riscoComum.includes(e.id) ? 'Risco compartilhado' :
      d?.indisponiveis.includes(e.id) ? 'Retirado no cenário' : '—');
    return [nomeTrecho(e),e.camada,e.engenharia?.rede || 'Fora da análise',[e.engenharia?.grupo,...(e.engenharia?.gruposDeRisco??[])].filter(Boolean).join(' · ') || '—',evidencia,
      formatarNoc(x?.livreMbps,' Mbps'),() => botao('Configurar','engenharia',e.id,'link') + botao('Abrir OS','abrir-os',e.id,'link') +
        (e.engenharia ? botao('Desvincular','desvincular',e.id,'link perigo') : '')];
  });
  $('conteudo').innerHTML = (d ? '<div class="grade-noc">' +
    caminho('Referência sem falhas',d.referencia) + caminho('Após as exclusões',d.restante) +
    caminho('Com folga para a demanda',d.recomendado) + caminho('Outra rota sem enlaces ou riscos comuns cadastrados',d.redundante) +
    '</div><div class="pad resumo-impacto"><h3>' + (d.impactados.length === 1 ? '1 ponto perderia acesso' : d.impactados.length + ' pontos perderiam acesso') + ' · ' +
    (d.clientes.length === 1 ? '1 cliente afetado' : d.clientes.length + ' clientes afetados') + '</h3><p>' + ids(d.impactados) + '</p><b>Clientes</b> · ' +
    ids(d.clientes.map(p => p.id)) + '<p>'+d.contratosAfetados+' contratos · Mensalidades vinculadas '+
    Number(d.mensalidades).toLocaleString('pt-BR',{style:'currency',currency:'BRL'})+' · Valor mensal, sem estimativa de indenização.</p>' + '<p>' + (d.semReferencia.length === 1 ? '1 ponto já estava' : d.semReferencia.length + ' pontos já estavam') + ' fora do alcance da origem na referência.</p>' +
    '<small>Cálculo pelo cadastro e pelas leituras atuais. Confirme a política BGP, o encaminhamento MPLS e as rotas instaladas antes de intervir.</small></div>'
    : avisoNoc(erro || (linhas.length ? 'Configure abaixo os enlaces que participam da mesma rede de análise.' :
      'Cadastre os pontos e ligue as portas na aba Topologia.'))) + tabelaHtml(
        ['Enlace','Camada','Rede','Risco comum','Evidência ou cenário','Livre','Ações'],linhas);
}

document.addEventListener('keydown', e => {
  if (e.key === 'Escape') document.body.classList.remove('modo-tv');
});

function exportarOperacao() {
  const linhas = [...$('conteudo').querySelectorAll('table tr')];
  if (linhas.length<2) return aviso('Não há linhas para exportar.');
  const celula = v => {
    const texto = String(v).replace(/[\r\n\t]+/g,' ');
    const seguro = /^\s*[=+@-]/.test(texto) ? "'"+texto : texto;
    return '"'+seguro.replaceAll('"','""')+'"';
  };
  const conteudo = linhas.map(l=>[...l.cells].filter(c=>!c.querySelector('button')).map(c=>c.innerText));
  if(aba==='impacto'){
    if(conteudo[0].at(-1)==='Ações') conteudo[0].pop();
    conteudo.unshift(['Rede','Origem','Destino','Cenário','Queda de ponto','Demanda (Mbps)'],
      ['redeNoc','deNoc','ateNoc','falhaNoc','quedaNoc','demandaNoc'].map(id=>$(id).selectedOptions?.[0]?.textContent || $(id).value),
      [],...Array.from($('conteudo').querySelectorAll('.grade-noc section'),s=>[...s.children].map(x=>x.innerText)),
      ...Array.from($('conteudo').querySelectorAll('.resumo-impacto h3,.resumo-impacto p'),s=>[s.innerText]),[]);
  }
  const arquivo = new Blob(['\uFEFF',conteudo.map(l=>l.map(celula).join(';')).join('\r\n')],{type:'text/csv;charset=utf-8'});
  const link = document.createElement('a');
  link.download = aba+'-'+new Date().toISOString().slice(0,10)+'.csv';
  link.href = URL.createObjectURL(arquivo);
  link.click();
  setTimeout(()=>URL.revokeObjectURL(link.href),30000);
}
