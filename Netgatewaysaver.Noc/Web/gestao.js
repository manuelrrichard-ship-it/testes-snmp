'use strict';
async function editarPolitica(chave) {
  const [pop,sensor]=chave.split('/');
  const p=(await api('v1/sondas/politicas?pop='+encodeURIComponent(pop))).find(x=>x.sensor===sensor)||{};
  const fim=p.pausaAte ? new Date(p.pausaAte) : null;
  const local=fim?new Date(fim.getTime()-fim.getTimezoneOffset()*60000).toISOString().slice(0,16):'';
  modal('Política de '+pop+' / '+sensor,'<p>Em branco, os limites seguem o plano da sonda. A janela aceita horários que cruzam a meia-noite. Deixe dias e horários vazios para desativá-la.</p>'+
    num('minimo','Mínimo',p.minimo)+num('maximo','Máximo',p.maximo)+campo('equipe','Equipe responsável',p.equipe)+
    num('variacaoMaxima','Variação absoluta máxima entre leituras',p.variacaoMaxima,'min="0"')+
    num('somaMaxima','Soma máxima das amostras na janela',p.somaMaxima,'min="0"')+
    num('janelaSegundos','Janela da soma em segundos',p.janelaSegundos??3600,'min="15" max="86400" required')+
    campo('pausaAte' ,'Pausar avisos até',local,'datetime-local')+
    num('atraso','Atraso inicial em segundos',p.atraso||0,'min="0" max="86400" required')+
    campo('dias','Manutenção semanal · dias de 1 (seg) a 7 (dom), ex. 67',p.dias)+
    campo('inicio','Início da manutenção',p.inicio,'time')+campo('fim','Fim da manutenção',p.fim,'time')+
    num('fusoMinutos','Deslocamento UTC em minutos',p.fusoMinutos??-180,'min="-720" max="840" required')+
    selecionarCampo('pausarColeta','Durante a manutenção',opt('nao','Silenciar avisos','')+opt('sim','Pausar coletas e avisos',p.pausarColeta?'sim':''))+
    num('escalar','Escalar após segundos, zero desativa',p.escalar||0,'min="0" max="604800" required')+
    num('repetir','Repetir em segundos, zero desativa',p.repetir||0,'min="0" max="604800" required'),
    v=>api('politica',{...p,...v,pop,sensor,pausarColeta:v.pausarColeta==='sim',pausaAte:v.pausaAte?new Date(v.pausaAte).toISOString():null}));
}

let arrastandoIsp=false;
const pastaIsp=a=>a.pop?.trim()||'Sem POP';
const caminhosIsp=()=>[...new Set([...ativos.map(pastaIsp),...estado.grupos.map(g=>g.caminho)]
  .flatMap(p=>p.split('/').map((_,i,a)=>a.slice(0,i+1).join('/'))))].sort((a,b)=>a.localeCompare(b,'pt-BR'));
function ferramentasIsp(){
  $('ferramentas').innerHTML='<h2>Rede ISP</h2>'+selecionarNoc('grupoIsp','Regional ou POP',
    opt('','Toda a rede','')+opcoes(caminhosIsp(),preferencia('grupoIsp')))+
    '<input id="filtroIsp" type="search" aria-label="Filtrar rede" placeholder="Equipamento, IP ou sensor">'+
    botao('Grupo','grupo-isp')+botao('Aplicar modelo','modelo-isp')+botao('Contratos','erp-isp')+
    botao('Ordens de serviço','ordens-isp')+botao('Relatórios','relatorios-isp')+botao('Modo TV','tv');
  $('grupoIsp').onchange=()=>{guardar('grupoIsp');pintarIsp();};
  $('filtroIsp').oninput=pintarIsp;
}
function selecionadosIsp(){
  const g=$('grupoIsp').value, termo=$('filtroIsp').value.toLowerCase();
  const alvos=new Set(estado.sensores.filter(x=>[x.s.tipo,x.s.rotulo,x.regra.equipe].join(' ').toLowerCase().includes(termo)).map(x=>x.s.alvo));
  return ativos.filter(a=>(!g || (pastaIsp(a)+'/').startsWith(g+'/')) && (!termo || alvos.has(a.id) ||
    [a.nome,a.ip,a.tipo,a.pop].join(' ').toLowerCase().includes(termo)));
}
function pintarIsp(){
  if(arrastandoIsp || !$('grupoIsp')) return;
  const corpo=$('conteudo'), lista=selecionadosIsp(),ids=new Set(lista.map(a=>a.id)), sensores=estado.sensores.filter(x=>ids.has(x.s.alvo));
  const porAlvo=Map.groupBy?Map.groupBy(sensores,x=>x.s.alvo):new Map(lista.map(a=>[a.id,sensores.filter(x=>x.s.alvo===a.id)]));
  const medidores=[
    ['Equipamentos',lista.filter(a=>!a.passivo).length,'blue'],['Sem resposta',lista.filter(a=>a.responde===false).length,'red'],
    ['Sensores saudáveis',sensores.filter(x=>x.estado==='Saudavel').length,'green'],['Críticos',sensores.filter(x=>x.estado==='Critico').length,'red'],
    ['Pausados ou dependentes',sensores.filter(x=>['Pausado','Dependente'].includes(x.estado)).length,'yellow'],
    ['Contratos',estado.contratos.filter(c=>ids.has(c.cliente)).length,'blue']];
  const ordem=[...new Set([...(localStorage.getItem('noc.ordemIsp')||'').split(',').filter(x=>/^[0-5]$/.test(x)).map(Number),0,1,2,3,4,5])];
  const cards=ordem.map(i=>'<section tabindex="0" draggable="true" data-pos="'+i+'" title="Arraste ou use as setas para mudar a ordem"><small>'+
    medidores[i][0]+'</small><strong class="'+medidores[i][2]+'">'+medidores[i][1]+'</strong></section>').join('');
  const abertos=new Set([...corpo.querySelectorAll('details[open]')].map(n=>n.dataset.pasta));
  const raiz={filhos:new Map(),itens:[]};
  for(const a of lista){
    let no=raiz;
    for(const parte of pastaIsp(a).split('/')){
      if(!no.filhos.has(parte)) no.filhos.set(parte,{filhos:new Map(),itens:[]});
      no=no.filhos.get(parte);
    }
    no.itens.push(a);
  }
  function ramo(no,caminho=''){
    const filhos=[...no.filhos.entries()].sort(([a],[b])=>a.localeCompare(b)).map(([nomeGrupo,g])=>{
      const chave=(caminho?caminho+'/':'')+nomeGrupo;
      const regra=estado.grupos.find(x=>x.caminho===chave);
      return '<details data-pasta="'+esc(chave)+'" '+(abertos.has(chave)||lista.length<=20||$('grupoIsp').value?'open':'')+
        '><summary>'+esc(nomeGrupo)+' · '+esc(regra?.equipe||'')+' '+botao('Regras','grupo-isp',chave,'link')+'</summary>'+ramo(g,chave)+'</details>';
    }).join('');
    return filhos+no.itens.map(a=>{
      const todos=porAlvo.get(a.id)||[],linhas=todos.filter(x=>!x.s.grupoCanal);
      return '<details data-pasta="'+esc(a.id)+'" '+(abertos.has(a.id)?'open':'')+'><summary><b class="'+cor(a)+'">'+esc(a.nome)+'</b> · '+
        esc([a.tipo,a.ip,st(a),todos.length+' sensores'].filter(Boolean).join(' · '))+'</summary><div class="linha">'+
        botao('Mapa','mapa-isp',a.id,'link')+(a.snmp?botao('Portas e vizinhos','descobrir-isp',a.id,'link')+botao('Identificar fabricante','perfil-fabricante',a.id,'link'):'')+
        (a.tipo==='Cliente'?'<small>ID do cliente '+esc(a.id)+'</small>':'')+'</div>'+
        gruposDeCanais(todos)+(linhas.length?tabelaHtml(['Sensor','Estado','Leitura','Coleta','Equipe','Histórico'],linhas.map(x=>[x.s.rotulo,()=>nivel(x.estado),leitura(x),
          x.regra.intervalo+' s',x.regra.equipe||'—',()=>botao('Abrir','historico',x.s.id,'link')])):'')+'</details>';
    }).join('');
  }
  const topo=corpo.scrollTop;
  corpo.innerHTML='<div class="grade-noc isp-cards">'+cards+'</div><div class="arvore-isp">'+
    (lista.length?ramo(raiz):avisoNoc('Nenhum equipamento neste filtro.'))+'</div>';
  corpo.scrollTop=topo;
  function mover(i,j){
    if(j<0 || j>=ordem.length) return;
    ordem.splice(j,0,ordem.splice(ordem.indexOf(i),1)[0]);
    localStorage.setItem('noc.ordemIsp',ordem.join(','));
    arrastandoIsp=false;
    pintarIsp();
    corpo.querySelector('[data-pos="'+i+'"]')?.focus();
  }
  for(const el of corpo.querySelectorAll('[data-pos]')){
    const i=+el.dataset.pos;
    el.ondragstart=e=>{arrastandoIsp=true;e.dataTransfer.setData('text/plain',String(i));};
    el.ondragend=()=>{arrastandoIsp=false;};
    el.ondragover=e=>e.preventDefault();
    el.ondrop=e=>{e.preventDefault();if(arrastandoIsp)mover(+e.dataTransfer.getData('text/plain'),ordem.indexOf(i));};
    el.onkeydown=e=>{if(['ArrowLeft','ArrowRight'].includes(e.key))mover(i,ordem.indexOf(i)+(e.key==='ArrowLeft'?-1:1));};
  }
}
function grupoIsp(id){
  const caminho=id||$('grupoIsp').value;
  const g=estado.grupos.find(v=>v.caminho===caminho)||{};
  const t=g.pausaAte?new Date(g.pausaAte):null;
  modal('Regras do grupo','<p>Use Regional/POP no campo POP do equipamento. A pausa de um grupo também vale para os subgrupos.</p>'+
    campo('caminho','Caminho',caminho,'text','required')+campo('equipe','Equipe',g.equipe)+
    num('intervalo','Intervalo em segundos, vazio para herdar',g.intervalo,'min="5" max="86400"')+
    campo('pausaAte','Pausar coletas até',t?new Date(t.getTime()-t.getTimezoneOffset()*60000).toISOString().slice(0,16):'','datetime-local')+
    selecionarCampo('depende','Depender do sensor',opt('','Herdar ou sem dependência','')+
      estado.sensores.map(x=>opt(x.s.id,nome(x.s.alvo)+' · '+x.s.rotulo,g.depende)).join('')),
    async v=>{await api('grupo',{...v,depende:v.depende||null,pausaAte:v.pausaAte?new Date(v.pausaAte).toISOString():null});});
}
function modeloIsp(){
  const alvos=selecionadosIsp().filter(x=>!x.passivo);
  if(!alvos.length||!estado.sensores.length) throw Error('Escolha um grupo com equipamentos e cadastre um sensor de origem.');
  const op=(classe,id,rotulo)=>'<label><input type="checkbox" class="'+classe+'" value="'+esc(id)+'"> '+esc(rotulo)+'</label>';
  modal('Aplicar sensores em lote','<p>Revise os OIDs de cada modelo. O lote preserva rótulos existentes e remove vínculos com pontos remotos nas cópias.</p>'+
    '<fieldset class="isp-lote"><legend>Sensores de origem</legend>'+estado.sensores.map(x=>op('modeloOrigem',x.s.id,nome(x.s.alvo)+' · '+x.s.rotulo)).join('')+
    '</fieldset><fieldset class="isp-lote"><legend>Destinos no filtro atual</legend>'+alvos.map(a=>op('modeloDestino',a.id,a.nome)).join('')+'</fieldset>',()=>{
      const conferir=classe=>[...$('form').querySelectorAll('.'+classe+':checked')].map(n=>n.value);
      return api('modelo',{sensores:conferir('modeloOrigem'),alvos:conferir('modeloDestino')});
    });
}
async function descobrirIsp(id){
  const r=await api('interfaces?id='+id);
  const portas=r.interfaces.filter(x=>Number.isInteger(x.index)&&x.index>0);
  modal('Descoberta de '+nome(id),'<p>Crie um sensor de estado para uma porta observada via SNMP. O índice vem da última coleta.</p>'+
    (portas.length?selecionarCampo('indice','Porta',portas.map(x=>opt(String(x.index),x.index+' · '+x.name+' · '+x.statusText,'')).join('')):'')+
    tabelaHtml(['Porta local','Vizinho','IP','Porta remota'],(r.neighbors||[]).map(v=>[v.localPort,v.remoteName,v.remoteIp,v.remotePort])),
    portas.length?v=>api('sensor',{alvo:id,tipo:'snmp.interface.status',rotulo:('Estado '+v.indice+' · '+portas.find(p=>p.index===+v.indice).name).slice(0,96),
      intervalo:60,oid:'1.3.6.1.2.1.2.2.1.8.'+v.indice,fator:1,criticoMax:1}):null);
}
function contratosIsp(){
  const clientes=ativos.filter(a=>a.tipo==='Cliente');
  const exemplo={cliente:clientes[0]?.id||'UUID do ponto Cliente',contrato:'C-001',plano:'Fibra 500',mensalidade:99.9};
  modal('Importar contratos do ERP','<p>Carregue uma lista JSON. Cada número atualiza um contrato ou cria um novo. Os demais permanecem cadastrados.</p>'+
    '<pre class="larga">'+esc(JSON.stringify([exemplo],null,2))+'</pre><input type="file" accept=".json" id="loteErp" required>'+
    tabelaHtml(['Cliente','Identificador'],clientes.map(c=>[c.nome,c.id]))+
    tabelaHtml(['Cliente','Contrato','Plano','Mensalidade'],estado.contratos.map(x=>[nome(x.cliente),x.contrato,x.plano,numero(x.mensalidade)])),async()=>{
      const f=$('loteErp').files[0];
      if(!f||f.size>2097152) throw Error('Escolha um arquivo de até 2 MB.');
      const lote=JSON.parse(await f.text());
      if(!Array.isArray(lote)||!lote.length||lote.some(x=>!x?.cliente||!x.contrato||typeof x.mensalidade!=='number'))throw Error('Confira o formato do lote.');
      await api('contratos',lote);
    });
}

function atenderIncidente(id){
  const i=incidentes.find(x=>x.id===id);
  const proximos=({Aberto:[1,2],Reconhecido:[2,3],EmAtendimento:[3],Resolvido:[4,0]})[i.estado]||[];
  const nomes=['Reabrir','Reconhecer','Assumir atendimento','Resolver','Encerrar'];
  modal(i.titulo,tabelaHtml(['Data','Operador','Ação','Observação'],i.historico.map(h=>[data(h.emUtc),h.ator,h.acao,h.observacao]))+
    (proximos.length?selecionarCampo('estado','Próxima ação',proximos.map(n=>opt(n,nomes[n],null)).join(''))+
      campo('observacao','Observação','','text','required'):''),
    proximos.length?v=>api('incidente?id='+id,{...v,estado:+v.estado,versao:i.versao}):null);
}
const estadosIsp=['Aberta','Atribuída','Em deslocamento','Em execução','Aguardando material','Aguardando terceiro','Aguardando NOC','Concluída','Validada','Rejeitada','Cancelada'];
async function listarOrdensIsp(){
  const ordens=await api('ordens');
  modal('Ordens de serviço',botao('Nova ordem','abrir-os','','main')+
    tabelaHtml(['Número','Título','Estado','Responsável','Detalhe'],ordens.map(o=>[o.numero,o.titulo,estadosIsp[o.estado],
      o.tecnicoResponsavel||'Livre',()=>botao('Abrir','ver-os',o.id)])));
}
function abrirOrdemIsp(id){
  modal('Nova ordem de serviço',campo('texto','Título','','text','minlength="4" required')+
    '<label class="larga">Descrição<textarea name="resultado" required minlength="8" maxlength="4000"></textarea></label>'+
    selecionarCampo('enlace','Enlace',opt('','Sem vínculo','')+estado.enlaces.map(e=>opt(e.id,nomeTrecho(e),id)).join('')),
    v=>api('ordem',{...v,acao:'abrir',enlace:v.enlace||null}));
}
async function ordemIsp(id){
  const r=await api('ordens?id='+id), o=r.ordem;
  const proximo=[[10],[2,3,10],[3,6,10],[4,5,6,7],[3,6,10],[3,6,10],[3,7,9],[8,9],[],[3,10],[]][o.estado];
  const acoes=[];
  if(o.estado<=1)acoes.push(['assumir','Assumir ordem']);
  if(proximo.length)acoes.push(['estado','Alterar estado']);
  if([3,4,5,6].includes(o.estado))acoes.push(['execucao','Registrar execução']);
  if(proximo.length)acoes.push(['medicao','Registrar medição']);
  modal(o.numero+' · '+estadosIsp[o.estado],'<p>'+esc(o.titulo)+' · '+esc(o.descricao)+'</p>'+
    (o.enlaceId&&trecho(o.enlaceId)?'<p>'+esc(nomeTrecho(trecho(o.enlaceId)))+'</p>':'')+
    tabelaHtml(['Horário','Operador','Evento','Descrição'],r.historico.map(h=>[data(h.ocorridoEmUtc),h.autor,h.tipoEvento,h.descricao]))+
    (r.execucoes.length?tabelaHtml(['Atividade','Resultado'],r.execucoes.map(x=>[x.atividadeExecutada,x.resultado])):'')+
    (r.medicoes.length?tabelaHtml(['Grandeza','Valor','Ponto'],r.medicoes.map(x=>[x.grandeza,numero(x.valor)+' '+x.unidade,x.pontoDeMedicao])):'')+
    (acoes.length?selecionarCampo('acao','Ação',acoes.map(([k,n])=>opt(k,n,'')).join(''))+'<div id="camposOs" class="larga"></div>':''),
    acoes.length?v=>api('ordem?id='+id,{...v,estado:+v.estado||0}):null);
  if(!acoes.length)return;
  const seletor=$('form').elements.namedItem('acao');
  seletor.onchange=()=>{$('camposOs').innerHTML=({
    estado:selecionarCampo('estado','Novo estado',proximo.map(n=>opt(n,estadosIsp[n],null)).join(''))+campo('texto','Justificativa','','text','minlength="8" required'),
    execucao:campo('texto','Atividade','','text','minlength="8" required')+campo('resultado','Resultado','','text','minlength="3" required'),
    medicao:campo('texto','Grandeza')+num('valor','Leitura',null,'required')+campo('unidade','Unidade')+campo('instrumento','Instrumento')+campo('ponto','Ponto de medição')
  })[seletor.value]||'';};
  seletor.onchange();
}

function simularBgpIsp(){
  if(!rotas?.bgpRoutes?.length) throw Error('Consulte primeiro as rotas BGP via SNMP.');
  const ativosBgp=new Set(rotas.bgpPeers.filter(p=>p.state==='Established').map(p=>p.peerAddress));
  const prefixos=[...new Set(rotas.bgpRoutes.map(r=>r.prefix))];
  modal('Simular retirada de peer',selecionarCampo('prefixo','Prefixo',opcoes(prefixos,''))+
    selecionarCampo('peer','Retirar da análise',opt('','Nenhum','')+opcoes([...ativosBgp],''))+
    '<p>Apenas sessões estabelecidas. Ordenação simplificada por preferência local e pelo tamanho do caminho AS. Não altera o roteador.</p><div id="opcoesBgp" class="larga"></div>');
  const f=$('form').elements;
  const tamanho=r=>String(r.asPath??'').trim().split(/\s+/).filter(Boolean).length;
  function atualizarBgp(){
    const candidatos=rotas.bgpRoutes.filter(r=>r.prefix===f.prefixo.value && ativosBgp.has(r.peerAddress) && r.peerAddress!==f.peer.value)
      .sort((a,b)=>Number(b.localPref??0)-Number(a.localPref??0)||tamanho(a)-tamanho(b));
    $('opcoesBgp').innerHTML=tabelaHtml(['Peer','Next hop','Preferência','Caminho AS'],candidatos.map(r=>[r.peerAddress,r.nextHop,r.localPref,r.asPath]));
  }
  f.prefixo.onchange=f.peer.onchange=atualizarBgp;
  atualizarBgp();
}
function tendenciaIsp(x,itens){
  if(!['optical.rx','optical.tx','gpon.onu.rx','gpon.olt.rx','gpon.onu.tx'].includes(x.s.tipo)||itens.length<8)return '';
  const serie=itens.filter(i=>Number.isFinite(i.v)).sort((a,b)=>Date.parse(a.t)-Date.parse(b.t)).slice(-120);
  if(serie.length<8)return '';
  const t=serie.map(i=>(Date.parse(i.t)-Date.parse(serie[0].t))/3600000);
  if(t.at(-1)<1)return '';
  const media=a=>a.reduce((s,v)=>s+v,0)/a.length;
  const a=media(t),b=media(serie.map(i=>i.v));
  const taxa=serie.reduce((s,i,k)=>s+(t[k]-a)*(i.v-b),0)/t.reduce((s,v)=>s+(v-a)**2,0);
  const horas=x.s.criticoMin==null||taxa>=0?null:(x.s.criticoMin-serie.at(-1).v)/taxa;
  return '<p>Tendência linear de '+numero(taxa)+' dB/h'+(horas>0?' · Se mantida, atingirá o mínimo crítico em '+numero(horas)+' h.':'')+'</p>';
}
function descobertaPorModelo(){
  const cadastrados=new Set(estado.descobertas.map(x=>x.alvo));
  const check=(id,titulo,sim)=>'<label class="descobrir"><input type="checkbox" id="'+id+'" '+(sim?'checked':'')+'> '+titulo+'</label>';
  modal('Descoberta por modelo','<p>Use as leituras recentes do inventário. As portas precisam estar em operação. RX e TX exigem contadores de 64 bits. Os sensores existentes ficam preservados.</p>'+
    '<fieldset class="isp-lote larga"><legend>Equipamentos</legend>'+estado.ativos.map(a=>'<label><input type="checkbox" data-alvo="'+esc(a.id)+'" '+
    (a.id===sel?'checked':'')+'> '+esc(a.nome)+' · '+esc(a.ip)+(cadastrados.has(a.id)?' · recorrente':'')+'</label>').join('')+'</fieldset>'+
    check('modeloPing','Ping',true)+check('modeloTempo','Uptime SNMP',true)+check('modeloPorta','Estado das portas',true)+
    check('modeloPerfil','Identificar e aplicar OIDs confirmados · inclui modelos SNMP habilitados (até 4 ativos)',false)+check('modeloErros','Erros RX e TX acumulados',false)+check('modeloTaxa','Tráfego RX e TX',false)+num('intervalo','Intervalo em segundos',60,'required min="15" max="3600"')+
    check('recorrencia','Repetir descoberta a cada 15 minutos',false)+
    '<p>Salvar substitui a recorrência desses equipamentos. Desmarque todos os tipos e a repetição para desativá-la.</p>',
    async v=>{
      const alvos=[...$('form').querySelectorAll('[data-alvo]:checked')].map(n=>n.dataset.alvo);
      const r=await api('descoberta',{alvos,intervalo:v.intervalo,ping:$('modeloPing').checked,uptime:$('modeloTempo').checked,
        estadoPortas:$('modeloPorta').checked,perfil:$('modeloPerfil').checked,erros:$('modeloErros').checked,trafego:$('modeloTaxa').checked,recorrente:$('recorrencia').checked});
      window.alert(r.total+' sensores criados. Confira o cadastro em Sensores.');
    });
}

function editarModelosSnmp(){
  const modelos=estado.modelosSnmp||[];
  const vazio='00000000-0000-0000-0000-000000000000';
  modal('Catálogo de modelos SNMP',
    selecionarCampo('modeloId','Modelo',opt(vazio,'Novo modelo',vazio)+modelos.map(m=>opt(m.id,m.nome,vazio)).join(''))+
    campo('modeloNome','Nome do modelo','','text','required maxlength="32"')+
    campo('modeloObjeto','sysObjectID (OID privado retornado pelo equipamento)','','text','required maxlength="256"')+
    selecionarCampo('modeloEscopo','Correspondência',opt('exato','Exata (recomendado)','exato')+opt('prefixo','Prefixo de família (subárvore)','exato'))+
    '<label class="descobrir"><input type="checkbox" id="automModelo"> Autorizar aplicação na descoberta por modelo</label>'+
    '<label class="larga">Canais (JSON; OID completo ou coluna indexada)<textarea id="jsonModelo" rows="11" maxlength="65536" required aria-label="Canais SNMP JSON"></textarea></label>'+
    '<p>Campos: nome, oid, unidade, fator, indexado, maxInstancias (1–8), minimo e maximo opcionais. Apenas OIDs numéricos realmente respondidos serão adicionados. Não inclua credenciais.</p>'+
    '<div class="linha"><button type="button" id="exportModelo">Exportar canais</button><button type="button" id="excluirModelo">Excluir modelo</button></div>',
    async v=>{
      const canais=JSON.parse($('jsonModelo').value);
      if(!Array.isArray(canais)||!canais.length||canais.length>24)throw Error('Informe de 1 a 24 canais em JSON.');
      await api('modelo-snmp',{id:v.modeloId,nome:v.modeloNome,sysObjectId:v.modeloObjeto,
        prefixo:v.modeloEscopo==='prefixo',automatico:$('automModelo').checked,canais});
    });
  const f=$('form'),preencher=()=>{
    const m=modelos.find(x=>x.id===f.elements.modeloId.value);
    f.elements.modeloNome.value=m?.nome||'';
    f.elements.modeloObjeto.value=m?.sysObjectId||'';
    f.elements.modeloEscopo.value=m?.prefixo?'prefixo':'exato';
    $('automModelo').checked=m?.automatico===true;
    $('jsonModelo').value=JSON.stringify(m?.canais||[{nome:'Tempo ligado',oid:'1.3.6.1.2.1.1.3.0',unidade:'s',fator:0.01,indexado:false,maxInstancias:1}],null,2);
    $('excluirModelo').disabled=!m;
  };
  f.elements.modeloId.onchange=preencher;
  $('exportModelo').onclick=()=>{
    try{
      const json=JSON.parse($('jsonModelo').value);
      const a=document.createElement('a');a.href=URL.createObjectURL(new Blob([JSON.stringify(json,null,2)],{type:'application/json'}));
      a.download='canais-modelo-snmp.json';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),5000);
    }catch(e){$('erro').textContent=e.message;}
  };
  $('excluirModelo').onclick=async()=>{
    const id=f.elements.modeloId.value;
    if(id===vazio||!confirm('Excluir o modelo e preservar os sensores já criados?'))return;
    try{await api('remover-modelo-snmp?id='+id,{});$('janela').close();await atualizar();}
    catch(e){$('erro').textContent=e.message;}
  };
  preencher();
}

async function perfilFabricante(id){
  const r=await api('perfil-fabricante?id='+id,{});
  const canais=r.canais||[];
  modal('Modelo SNMP · '+nome(id),'<p>'+esc(r.fabricante)+' · '+esc(r.sysObjectId||'sysObjectID ausente')+'</p><p>'+esc(r.descricao||'')+'</p>'+
    (r.modelo?'<p>Modelo cadastrado: '+esc(r.modelo)+'</p>':'')+
    (r.parcial?'<p>Consulta parcial. Apenas OIDs numéricos respondidos são mostrados.</p>':'')+
    campo('grupo','Grupo do modelo','Perfil '+r.fabricante,'text','required maxlength="32"')+num('intervalo','Intervalo em segundos',60,'required min="15" max="3600"')+
    tabelaHtml(['Aplicar','Métrica','OID','Unidade'],canais.map((c,i)=>[()=>'<input type="checkbox" data-perfil="'+i+'" checked>',c.nome,c.oid,c.unidade]))+
    (canais.length&&r.sysObjectId?.startsWith('1.3.6.1.4.1.')?'<button type="button" id="guardarModelo">Salvar seleção como modelo exato</button>':''),
    canais.length?async v=>{
      const itens=[...$('form').querySelectorAll('[data-perfil]:checked')].map(x=>canais[Number(x.dataset.perfil)]);
      if(!itens.length)throw Error('Escolha pelo menos um sensor.');
      await api('biblioteca',{grupo:v.grupo,intervalo:v.intervalo,alvos:[id],canais:itens});
    }:null);
  const guardar=$('guardarModelo');
  if(guardar)guardar.onclick=async()=>{
    const nomeModelo=prompt('Nome do modelo (até 32 caracteres)',r.fabricante);
    if(!nomeModelo)return;
    const itens=[...$('form').querySelectorAll('[data-perfil]:checked')].map(x=>canais[Number(x.dataset.perfil)]);
    if(!itens.length||itens.length>24)return $('erro').textContent='Selecione até 24 canais.';
    guardar.disabled=true;
    try{
      await api('modelo-snmp',{id:'00000000-0000-0000-0000-000000000000',nome:nomeModelo,sysObjectId:r.sysObjectId,prefixo:false,automatico:false,
        canais:itens.map((c,i)=>({...c,nome:c.nome.length<=36?c.nome:c.nome.slice(0,29)+' '+(i+1),indexado:false,maxInstancias:1}))});
      $('janela').close();await atualizar();aviso('Modelo salvo. Habilite a aplicação automática apenas após revisar os canais.');
    }catch(e){$('erro').textContent=e.message;}
    finally{guardar.disabled=false;}
  };
}

function editorRelatorios(id){
  const itens=estado.sensores;
  const agora=new Date(),local=d=>new Date(d.getTime()-d.getTimezoneOffset()*60000).toISOString().slice(0,16);
  const colunas=[['nome','Sensor'],['unidade','Unidade'],['amostras','Amostras'],['limitado','Limite de amostras'],['faixasComDadosPercentual','Faixas com dados (%)'],
    ['minimo','Mínimo'],['maximo','Máximo'],['media','Média'],['p95','P95'],['ultimo','Último'],['primeiraUtc','Primeira coleta'],['ultimaUtc','Última coleta'],
    ['taxa','Variação/dia'],['r2','R²'],['limite','Limite projetado'],['previsao','Data estimada'],['situacao','Condição da previsão'],['sazErro','MAE validação sazonal'],['sazRef','MAE referência sazonal'],['sazLimite','Limite sazonal'],['sazData','Cruzamento sazonal UTC'],['sazSituacao','Condição sazonal']];
  let resultado=null;
  modal('Editor de relatórios','<div class="linha">'+campo('rTitulo','Título','Relatório de monitoramento')+
    campo('rInicio','Início',local(new Date(agora.getTime()-86400000)),'datetime-local')+campo('rFim','Fim',local(agora),'datetime-local')+
    selecionarCampo('rFaixas','Faixas', ['12','24','48','96'].map(x=>opt(x,x,'24')).join(''))+'</div>'+
    '<label><input id="rPrever" type="checkbox"> Projetar cruzamento dos limites existentes (métricas contínuas)</label>'+
    selecionarCampo('rSazonal','Modelo sazonal UTC (até 4 sensores)',[opt('','Desativado',''),opt('diaria','Diário · ao menos 4 dias completos',''),opt('semanal','Semanal · ao menos 28 dias completos','')].join(''))+
    selecionarCampo('rOrigem','Origem',[opt('noc','Sensores NOC','noc'),opt('pop','Sondas distribuídas','noc')].join(''))+campo('rPop','POP distribuído','')+campo('rIds','IDs dos sensores distribuídos (vírgulas)','')+'<input id="rFiltro" type="search" placeholder="Pesquisar sensor"><fieldset class="isp-lote larga" id="rSensores"><legend>Até 12 sensores</legend>'+
    itens.map(x=>'<label><input type="checkbox" data-rsensor="'+esc(x.s.id)+'" '+(id===x.s.id?'checked':'')+'>'+esc(nome(x.s.alvo)+' · '+x.s.rotulo)+'</label>').join('')+'</fieldset>'+
    '<fieldset class="isp-lote larga"><legend>Colunas do relatório</legend>'+colunas.map(([k,n])=>'<label><input type="checkbox" data-rcol="'+k+'" checked>'+esc(n)+'</label>').join('')+'</fieldset>'+
    '<fieldset class="isp-lote larga"><legend>Layout do PDF</legend>'+
    campo('rEmpresa','Organização','')+campo('rNota','Nota do relatório','')+
    selecionarCampo('rPapel','Papel A4',[opt('retrato','Retrato','retrato'),opt('paisagem','Paisagem','retrato')].join(''))+
    selecionarCampo('rTema','Cor do cabeçalho',[opt('azul','Azul','azul'),opt('verde','Verde','azul'),opt('grafite','Grafite','azul')].join(''))+
    selecionarCampo('rOrdem','Ordem dos blocos',[opt('resumo','Resumo primeiro','resumo'),opt('graficos','Gráficos primeiro','resumo'),opt('faixas','Tabelas primeiro','resumo')].join(''))+
    [['resumo','Resumo'],['graficos','Gráficos'],['faixas','Tabela histórica'],['sazonal','Previsão sazonal']].map(([k,n])=>'<label><input type="checkbox" data-rbloco="'+k+'" '+(['resumo','graficos'].includes(k)?'checked':'')+'>'+n+'</label>').join('')+'</fieldset>'+
    '<div class="linha">'+['Gerar relatório','Exportar CSV','Exportar JSON','Exportar HTML','Salvar modelo JSON','Gerar PDF nativo'].map((n,i)=>'<button type="button" id="rAcao'+i+'">'+n+'</button>').join('')+
    '<label class="arquivo-plano">Abrir modelo<input id="rModelo" type="file" accept=".json,application/json"></label></div>'+
    '<p id="rStatus" role="status"></p><div id="rResultado" class="larga"></div>',null);
  const form=$('form');
  const atualizarOrigem=()=>{
    const pop=form.elements.rOrigem.value==='pop';
    for(const k of ['rPop','rIds'])form.elements[k].closest('label').hidden=!pop;
    $('rFiltro').hidden=pop;$('rSensores').hidden=pop;
  };
  form.elements.rOrigem.onchange=atualizarOrigem;form.elements.rIds.maxLength=800;atualizarOrigem();
  const checked=k=>[...form.querySelectorAll('[data-'+k+']:checked')].map(x=>x.dataset[k]);
  const valor=n=>form.elements.namedItem(n).value;
  const layout=()=>({titulo:valor('rTitulo').slice(0,100),empresa:valor('rEmpresa').slice(0,100),nota:valor('rNota').slice(0,500),papel:valor('rPapel'),tema:valor('rTema'),
    blocos:[valor('rOrdem'),...['resumo','graficos','faixas','sazonal'].filter(x=>x!==valor('rOrdem'))].filter(x=>checked('rbloco').includes(x)),colunas:checked('rcol')});
  const config=()=>({versao:1,layout:layout(),titulo:valor('rTitulo').slice(0,100),desdeUtc:new Date(valor('rInicio')).toISOString(),ateUtc:new Date(valor('rFim')).toISOString(),
    faixas:Number(valor('rFaixas')),prever:$('rPrever').checked,sazonalidade:valor('rSazonal'),origem:valor('rOrigem'),pop:valor('rPop'),ids:valor('rIds'),sensores:checked('rsensor'),colunas:checked('rcol')});
  const valores=x=>({...x,taxa:x.tendencia?.variacaoPorDia,r2:x.tendencia?.r2,limite:x.tendencia?.limite,
    previsao:x.tendencia?.previsaoUtc,situacao:x.tendencia?.situacao,
    sazErro:x.sazonal?.erroValidacao,sazRef:x.sazonal?.erroReferencia,sazLimite:x.sazonal?.limite,sazData:x.sazonal?.cruzamentoUtc,sazSituacao:x.sazonal?.situacao});
  const selecionadas=()=>colunas.filter(([k])=>checked('rcol').includes(k));
  const formatar=v=>v==null?'—':typeof v==='number'?numero(v):typeof v==='boolean'?(v?'Sim':'Não'):String(v);
  const htmlTabela=()=>tabelaHtml(selecionadas().map(x=>x[1]),resultado.dados.sensores.map(x=>selecionadas().map(([k])=>formatar(valores(x)[k]))));
  function exportar(texto,mime,nome){
    const a=document.createElement('a');a.href=URL.createObjectURL(new Blob([texto],{type:mime}));a.download=nome;a.click();setTimeout(()=>URL.revokeObjectURL(a.href),5000);
  }
  form.querySelector('#rFiltro').oninput=e=>{
    for(const x of $('rSensores').querySelectorAll('label'))x.hidden=!x.textContent.toLowerCase().includes(e.target.value.toLowerCase());
  };
  form.querySelector('#rAcao0').onclick=async()=>{
    const b=$('rAcao0');b.disabled=true;resultado=null;$('rResultado').replaceChildren();
    $('rStatus').textContent='Consultando histórico real…';
    try{
      const p=config(); if(p.origem==='noc'&&(!p.sensores.length||p.sensores.length>12))throw Error('Selecione de 1 a 12 sensores.');
      const ids=p.origem==='pop'?p.ids.split(',').map(x=>x.trim()).filter(Boolean):p.sensores;
      if(p.origem==='pop'&&(!p.pop||!ids.length||ids.length>8))throw Error('Informe o POP e de 1 a 8 IDs de sensores.');
      if(p.sazonalidade&&ids.length>4)throw Error('Modelo sazonal: selecione até quatro sensores.');
      const dados=await api(p.origem==='pop'?'relatorio-pop':'relatorio-configuravel',
        {sensores:ids,...(p.origem==='pop'?{pop:p.pop}:{}),desdeUtc:p.desdeUtc,ateUtc:p.ateUtc,faixas:p.faixas,prever:p.prever,sazonalidade:p.sazonalidade});
      if(!b.isConnected)return;
      resultado={titulo:p.titulo,dados};
      $('rResultado').innerHTML=htmlTabela()+dados.sensores.map(x=>'<details><summary>'+esc(x.nome)+' · série por faixas</summary>'+
        tabelaHtml(['Início UTC','Fim UTC','Amostras','Média'],x.faixas.map(f=>[f.inicioUtc,f.fimUtc,f.amostras,formatar(f.media)]))+'</details>'+
        (x.sazonal?'<details><summary>'+esc(x.nome)+' · projeção sazonal ('+esc(x.sazonal.periodicidade)+')</summary><p>'+esc(x.sazonal.situacao)+' · '+x.sazonal.horasObservadas+'/'+x.sazonal.horasEsperadas+' horas observadas</p>'+
        tabelaHtml(['Hora UTC','Média prevista'],x.sazonal.horas.map(h=>[h.inicioUtc,formatar(h.mediaPrevista)]))+'</details>':'')).join('');
      $('rStatus').textContent=(dados.sensores.some(x=>x.limitado)?'Há séries truncadas (últimas 10 mil leituras). ':'')+
        'Cobertura indica faixas com dados, não disponibilidade. Previsões condicionais; confira R², lacunas e limites.';
    }catch(e){if(b.isConnected)$('rStatus').textContent=e.message;}finally{b.disabled=false;}
  };
  function precisa(){if(!resultado)throw Error('Gere o relatório primeiro.');}
  function seguroCsv(v){
    let x=v==null?'':String(v);
    if(typeof v==='string'&&/^[\s\u0000-\u001f]*[=+\-@]/.test(x))x="'"+x;
    return '"'+x.replaceAll('"','""')+'"';
  }
  for(const [i,acao] of [
    [1,()=>{precisa();const cols=selecionadas();exportar('\ufeff'+[['Desde UTC','Até UTC',...cols.map(c=>c[1])].map(seguroCsv).join(';'),
      ...resultado.dados.sensores.map(x=>[resultado.dados.desdeUtc,resultado.dados.ateUtc,...cols.map(([k])=>valores(x)[k])].map(seguroCsv).join(';'))].join('\r\n'),'text/csv;charset=utf-8','relatorio-monitoramento.csv');}],
    [2,()=>{precisa();exportar(JSON.stringify(resultado,null,2),'application/json','relatorio-monitoramento.json');}],
    [3,()=>{precisa();exportar('<!doctype html><html lang="pt-BR"><meta charset="utf-8"><title>'+esc(resultado.titulo)+'</title><style>body{font-family:Arial,sans-serif;margin:32px;color:#152439}table{border-collapse:collapse;width:100%}th,td{border:1px solid #ddd;padding:6px;text-align:left}h1{font-size:22px}@media print{body{margin:8px}td,th{font-size:9px}}</style><h1>'+esc(resultado.titulo)+'</h1><p>'+
      esc(resultado.dados.desdeUtc+' — '+resultado.dados.ateUtc)+'</p><p>Faixas com dados não equivalem a SLA. Previsões condicionais; série bruta truncada quando indicada. A projeção sazonal usa médias horárias.</p>'+htmlTabela()+'</html>','text/html;charset=utf-8','relatorio-monitoramento.html');}],
    [4,()=>exportar(JSON.stringify(config(),null,2),'application/json','modelo-relatorio.json')]
  ])$('rAcao'+i).onclick=()=>{try{acao();}catch(e){$('rStatus').textContent=e.message;}};
  $('rAcao5').onclick=async()=>{
    const b=$('rAcao5');b.disabled=true;
    try{
      const p=config(),ids=p.origem==='pop'?p.ids.split(',').map(x=>x.trim()).filter(Boolean):p.sensores;
      if(!p.layout.blocos.length)throw Error('Selecione os blocos do PDF.');
      const pedido={sensores:ids,desdeUtc:p.desdeUtc,ateUtc:p.ateUtc,faixas:p.faixas,prever:p.prever,sazonalidade:p.sazonalidade};
      $('rStatus').textContent='Gerando PDF com o histórico do servidor…';
      const blob=await api('relatorio-pdf',{layout:p.layout,...(p.origem==='pop'?{pop:{...pedido,pop:p.pop}}:{noc:pedido})},'pdf');
      if(!b.isConnected)return;
      const a=document.createElement('a');a.href=URL.createObjectURL(blob);a.download='relatorio-monitoramento.pdf';a.click();
      setTimeout(()=>URL.revokeObjectURL(a.href),5000);$('rStatus').textContent='PDF gerado com os dados do período solicitado.';
    }catch(err){if(b.isConnected)$('rStatus').textContent=err.message;}finally{b.disabled=false;}
  };
  $('rModelo').onchange=async e=>{
    try{
      const arquivo=e.target.files[0];if(!arquivo||arquivo.size>32768)throw Error('Modelo de até 32 KiB.');
      const p=JSON.parse(await arquivo.text());
      if(p?.versao!==1||!Array.isArray(p.sensores)||!Array.isArray(p.colunas)||typeof p.titulo!=='string'||![12,24,48,96].includes(p.faixas)||
        !Number.isFinite(Date.parse(p.desdeUtc))||!Number.isFinite(Date.parse(p.ateUtc)))throw Error('Modelo inválido.');
      form.elements.rTitulo.value=p.titulo.slice(0,100);form.elements.rInicio.value=local(new Date(p.desdeUtc));form.elements.rFim.value=local(new Date(p.ateUtc));
      form.elements.rFaixas.value=String(p.faixas);$('rPrever').checked=p.prever===true;form.elements.rSazonal.value=['diaria','semanal'].includes(p.sazonalidade)?p.sazonalidade:'';
      form.elements.rOrigem.value=p.origem==='pop'?'pop':'noc';form.elements.rPop.value=typeof p.pop==='string'?p.pop:'';form.elements.rIds.value=typeof p.ids==='string'?p.ids:'';
      for(const x of form.querySelectorAll('[data-rsensor]'))x.checked=p.sensores.includes(x.dataset.rsensor);
      for(const x of form.querySelectorAll('[data-rcol]'))x.checked=p.colunas.includes(x.dataset.rcol);
      if(p.layout&&typeof p.layout==='object'){
        form.elements.rEmpresa.value=typeof p.layout.empresa==='string'?p.layout.empresa.slice(0,100):'';
        form.elements.rNota.value=typeof p.layout.nota==='string'?p.layout.nota.slice(0,500):'';
        form.elements.rPapel.value=p.layout.papel==='paisagem'?'paisagem':'retrato';
        form.elements.rTema.value=['azul','verde','grafite'].includes(p.layout.tema)?p.layout.tema:'azul';
        if(Array.isArray(p.layout.blocos)){
          form.elements.rOrdem.value=['resumo','graficos','faixas'].includes(p.layout.blocos[0])?p.layout.blocos[0]:'resumo';
          for(const x of form.querySelectorAll('[data-rbloco]'))x.checked=p.layout.blocos.includes(x.dataset.rbloco);
        }
      }
      atualizarOrigem();resultado=null;$('rResultado').replaceChildren();$('rStatus').textContent='Modelo importado. Confira os sensores e gere o relatório.';
    }catch(err){$('rStatus').textContent=err.message;}
  };
}
