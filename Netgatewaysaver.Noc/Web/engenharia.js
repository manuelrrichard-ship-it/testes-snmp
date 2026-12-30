'use strict';
const modulosEngenharia = new Map([['painel-backbone','Painel do backbone'],['optica-preventiva','Contingência óptica'],['simulador-backbone','Simulador de backbone'],['contingencia-backbone','Contingência BGP/MPLS'],['backbone-bgp','BGP / MPLS'],['backbone-vrf','VRFs MPLS'],['backbone-mpls','Backbone MPLS'],['chassi','Inventário físico'],['optica','NMS óptico'],['camada-dois','Engenharia L2'],['vlan-stp','VLAN / STP'],['ipam','IPAM'],['topologia-integrada','Topologia integrada'],['redundancia','Redundância N-1/N-2'],['poe','PoE / CFTV'],['dcim','DCIM / Racks'],['previsao-engenharia','Engenharia preditiva']]);
let consultaEngenharia = null, geracaoEngenharia = 0, buscandoEngenharia = false, erroEngenharia = '';
function limparConsultaEngenharia() {
  geracaoEngenharia++;
  consultaEngenharia = null;
  buscandoEngenharia = false;
  erroEngenharia = '';
}
function ferramentasEngenharia() {
  $('ferramentas').innerHTML = '<h2>'+esc(modulosEngenharia.get(aba))+(['ipam','redundancia','dcim'].includes(aba)?'':' · '+esc(nome(sel)))+'</h2>'+
    botao(buscandoEngenharia?'Consultando…':'Consultar equipamento','consultar-engenharia','','main');
  if(aba==='painel-backbone'){ $('ferramentas').innerHTML='<h2>Painel do backbone</h2>'+botao('Selecionar rede','painel-backbone','','main');return;}
  if(aba==='optica-preventiva'){ $('ferramentas').innerHTML='<h2>Contingência óptica · '+esc(nome(sel))+'</h2>'+botao('Analisar canal','avaliar-optica-preventiva','','main');$('ferramentas').querySelector('button').disabled=!atual()||atual().passivo;return;}
  if(aba==='simulador-backbone'){ $('ferramentas').innerHTML='<h2>Simulador de backbone · '+esc(nome(sel))+'</h2>'+botao('Avaliar falhas','simular-backbone','','main');$('ferramentas').querySelector('button').disabled=!podeConsultarEngenharia();return;}
  if(aba==='contingencia-backbone'){ $('ferramentas').innerHTML='<h2>Contingência BGP/MPLS · '+esc(nome(sel))+'</h2>'+botao('Calcular cenário','calcular-backbone','','main')+(consultaEngenharia?.modulo==='contingencia-backbone'&&consultaEngenharia.id===sel?botao('Preparar mudança NCM','preparar-backbone','','secondary'):'');$('ferramentas').querySelector('button').disabled=!podeConsultarEngenharia();return;}
  if(aba==='backbone-bgp'){ $('ferramentas').innerHTML='<h2>BGP / MPLS · '+esc(nome(sel))+'</h2>'+botao('Consultar prefixo','consultar-prefixo-backbone','','main');$('ferramentas').querySelector('button').disabled=!podeConsultarEngenharia();return;}
  if(aba==='vlan-stp'){ $('ferramentas').innerHTML='<h2>VLAN / STP · '+esc(nome(sel))+'</h2>'+botao('Consultar VLAN','consultar-vlan','','main');$('ferramentas').querySelector('button').disabled=!podeConsultarEngenharia();return;}
  if(aba==='previsao-engenharia'){ $('ferramentas').innerHTML='<h2>Engenharia preditiva</h2>'+botao('Analisar séries','calcular-previsao','','main');return;}
  if(aba==='redundancia'){ $('ferramentas').innerHTML='<h2>Redundância N-1/N-2</h2>'+botao('Calcular cenários','calcular-redundancia','','main');return;}
  if(aba==='dcim') $('ferramentas').insertAdjacentHTML('beforeend',botao('＋ Rack','novo-rack'));
  if(aba==='ipam') $('ferramentas').insertAdjacentHTML('beforeend',botao('＋ Sub-rede','nova-rede-ipam'));
  if(aba==='optica') $('ferramentas').insertAdjacentHTML('beforeend',botao('＋ Canal','novo-canal-optico'));
  $('ferramentas').querySelector('button').disabled = buscandoEngenharia || !podeConsultarEngenharia();
}
function podeConsultarEngenharia(){return aba==='dcim' || aba==='ipam' || aba==='topologia-integrada'&&!!atual() || atual() && !atual().passivo && (aba==='optica' || atual().snmp);}
async function consultarEngenharia() {
  if (buscandoEngenharia || !podeConsultarEngenharia()) return;
  const modulo = aba, id = sel, vez = ++geracaoEngenharia;
  buscandoEngenharia = true;
  erroEngenharia = '';
  consultaEngenharia = null;
  ferramentasEngenharia(); pintarEngenharia();
  try {
    const r = await api(modulo+'?id='+encodeURIComponent(id||vazio),{});
    if (vez === geracaoEngenharia && sel === id && aba === modulo) consultaEngenharia = {modulo,id,r};
  } catch(e) {
    if (vez === geracaoEngenharia) erroEngenharia = e.message;
  } finally {
    if (vez === geracaoEngenharia) {
      buscandoEngenharia=false;
      if (aba===modulo && sel===id && estado) { ferramentasEngenharia(); pintarEngenharia(); }
    }
  }
}
function tabelaEngenharia(titulo,colunas,linhas) {
  return '<section class="cartao-engenharia"><h3>'+esc(titulo)+' ('+linhas.length+')</h3>'+tabelaHtml(colunas,linhas)+'</section>';
}
function pintarEngenharia() {
  const atualConsulta = consultaEngenharia?.id===sel && consultaEngenharia?.modulo===aba ? consultaEngenharia.r : null;
  if (!atualConsulta) {
    $('conteudo').innerHTML='<div class="vazio">'+esc(erroEngenharia || (buscandoEngenharia?'Consultando tabelas do equipamento…':'Selecione um equipamento com SNMP ativo e consulte os dados reais.'))+'</div>';
    return;
  }
  if (aba==='painel-backbone') $('conteudo').innerHTML=painelBackboneHtml(atualConsulta);
  if (aba==='optica-preventiva') $('conteudo').innerHTML=opticaPreventivaHtml(atualConsulta);
  if (aba==='simulador-backbone') $('conteudo').innerHTML=simuladorBackboneHtml(atualConsulta);
  if (aba==='contingencia-backbone') $('conteudo').innerHTML=contingenciaBackboneHtml(atualConsulta);
  if (aba==='backbone-bgp') $('conteudo').innerHTML=bgpBackboneHtml(atualConsulta);
  if (aba==='backbone-vrf') $('conteudo').innerHTML=vrfsBackboneHtml(atualConsulta);
  if (aba==='backbone-mpls') $('conteudo').innerHTML=backboneMplsHtml(atualConsulta);
  if (aba==='vlan-stp') $('conteudo').innerHTML=vlanHtml(atualConsulta);
  if (aba==='previsao-engenharia') $('conteudo').innerHTML=preditivaHtml(atualConsulta);
  if (aba==='dcim') $('conteudo').innerHTML=dcimHtml(atualConsulta);
  if (aba==='poe') $('conteudo').innerHTML=poeHtml(atualConsulta);
  if (aba==='chassi') $('conteudo').innerHTML = chassiHtml(atualConsulta);
  if (aba==='optica') $('conteudo').innerHTML = opticaHtml(atualConsulta);
  if (aba==='camada-dois') $('conteudo').innerHTML = camadaDoisHtml(atualConsulta);
  if (aba==='ipam') $('conteudo').innerHTML = ipamHtml(atualConsulta);
  if (aba==='topologia-integrada') pintarTopologiaIntegrada(atualConsulta);
  if (aba==='redundancia') $('conteudo').innerHTML=redundanciaHtml(atualConsulta);
}
function chassiHtml(r) {
  const interfacePorId = new Map((r.interfaces??[]).map(i=>[i.index,i]));
  const comp = r.componentes??[], porId = new Map(comp.map(x=>[x.indice,x]));
  const caminho = x => {
    const ids = new Set([x.indice]), nomes = [x.nome||x.classe+' '+x.indice];
    let pai=porId.get(x.pai);
    while(pai && !ids.has(pai.indice) && ids.size<24) {
      ids.add(pai.indice); nomes.unshift(pai.nome||pai.classe+' '+pai.indice); pai=porId.get(pai.pai);
    }
    return nomes.join(' / ');
  };
  const avisos=(r.avisos??[]).map(a=>'<li>'+esc(a)+'</li>').join('');
  return '<div class="engenharia-painel"><div class="cartao-engenharia"><h3>'+esc(r.nomeSnmp||r.nome)+'</h3>'+
    '<div class="dados">'+dado('Gerência',r.ip)+dado('Local',r.local)+dado('Fabricante cadastrado',r.fabricante)+dado('Tempo da consulta SNMP',r.duracaoMs==null?'Sem resposta':numero(r.duracaoMs)+' ms')+
    dado('sysObjectID',r.oid)+dado('Coletado',data(r.instante))+'</div><p>'+esc(r.modelo)+'</p><small>'+esc(r.origem)+' · Tempo de requisição, não latência da fibra.</small></div>'+
    (avisos?'<div class="cartao-engenharia"><h3>Limitações da coleta</h3><ul>'+avisos+'</ul></div>':'')+
    '<div class="chassi-modulos">'+comp.filter(x=>['Chassi','Contêiner / slot','Módulo / placa','Fonte','Ventilador'].includes(x.classe)).map(x=>
      '<div class="chassi-modulo"><small>'+esc(x.classe)+'</small><strong>'+esc(x.nome||x.indice)+'</strong><span>'+esc(x.modelo||x.descricao||'Sem modelo informado')+'</span><small>'+esc(x.pai>0?'Pai '+x.pai:'Raiz')+' · '+esc(x.posicao>=0?'Posição '+x.posicao:'Posição não informada')+'</small></div>').join('')+'</div>'+
    tabelaEngenharia('Componentes ENTITY-MIB',['Caminho','Índice','Classe','Modelo','Fabricante','Nº de série','Hardware','Firmware','Software','ifIndex / porta'],comp.map(x=>[caminho(x),x.indice,x.classe,x.modelo,x.fabricante,x.serie,x.hardware,x.firmware,x.software,x.interfaces.map(i=>interfacePorId.get(i)?.name||i).join(', ')]))+
    tabelaEngenharia('Interfaces · '+data(r.instanteInterfaces),['ifIndex','Nome','Descrição','Estado','Velocidade','Utilização'],(r.interfaces??[]).map(x=>[x.index,x.name,x.alias,x.statusText,x.speedText,x.utilText]))+
    tabelaEngenharia('Vizinhos LLDP / CDP',['Protocolo','Porta local','Equipamento remoto','Porta remota','IP anunciado'],(r.vizinhos??[]).map(x=>[x.protocol,x.localPort,x.remoteName,x.remotePort,x.remoteIp]))+'</div>';
}
const tiposOpticos = ['optical.rx','optical.tx','optical.osnr','optical.ber','optical.postber','optical.q','optical.fec','optical.bias','optical.temperature','optical.voltage'];
function editarCanalOptico(id) {
  if(!atual()||atual().passivo)return;
  const alvo=sel;
  const dados=consultaEngenharia?.modulo==='optica'&&consultaEngenharia.id===alvo?consultaEngenharia.r:null;
  const c=dados?.canais.find(x=>x.canal.id===id)?.canal;
  if(id&&!c)return;
  const disponiveis=estado.sensores.filter(x=>x.s.alvo===alvo && tiposOpticos.includes(x.s.tipo));
  const usados=new Set((dados?.canais??[]).filter(x=>x.canal.id!==id).flatMap(x=>x.canal.sensores));
  modal(c?'Editar canal óptico':'Cadastrar canal óptico',
    campo('nome','Identificador do canal',c?.nome,'text','required')+campo('portaLinha','Porta de linha / fibra',c?.portaLinha,'text','required')+
    campo('portaCliente','Porta cliente / OTN',c?.portaCliente)+selecionarCampo('sentido','Sentido',opcoes(['TX','RX','Bidirecional'],c?.sentido||'Bidirecional'))+
    num('frequencia','Frequência central (THz)',c?c.frequenciaMHz/1000000:193.1,'required min="100" max="500"')+
    num('largura','Slot (GHz)',c?c.larguraMHz/1000:50,'required min="12.5" max="1000"')+
    num('capacidadeGbps','Capacidade nominal (Gbps)',c?.capacidadeGbps,'min="0.001" max="100000"')+
    campo('circuito','Identificador do circuito',c?.circuito)+'<h3>Sensores existentes</h3>'+
    tiposOpticos.map((tipo,i)=>selecionarCampo('sensor'+i,def(tipo)?.nome||tipo,
      opt('','Sem vínculo')+disponiveis.filter(x=>x.s.tipo===tipo&&!usados.has(x.s.id)).map(x=>opt(x.s.id,x.s.rotulo,c?.sensores.includes(x.s.id)?x.s.id:'')).join(''))).join('')+
    '<p>Cadastre os OIDs e fatores reais no módulo Sensores. A grade e a capacidade são metadados informados pelo operador, não configuração do equipamento.</p>',
    async v=>{
      const sensores=tiposOpticos.map((_,i)=>v['sensor'+i]).filter(Boolean);
      await api('canal-optico',{id:c?.id||vazio,alvo,nome:v.nome,portaLinha:v.portaLinha,portaCliente:v.portaCliente,sentido:v.sentido,frequenciaMHz:Math.round(v.frequencia*1000000),larguraMHz:Math.round(v.largura*1000),capacidadeGbps:v.capacidadeGbps,circuito:v.circuito,sensores});
      if(aba==='optica'&&sel===alvo)await consultarEngenharia();
    });
}
function opticaHtml(r){
  const medicao=x=>[def(x.tipo)?.nome||x.tipo,x.rotulo,x.valor==null?'Sem dados':numero(x.valor),x.unidadeCanal||unidade(x.tipo),x.estado,data(x.instante),x.oid];
  const grupos=new Map();
  for(const linha of r.canais) {
    const c=linha.canal;
    const chave=c.portaLinha+' · '+c.sentido;
    if(!grupos.has(chave))grupos.set(chave,[]);
    grupos.get(chave).push(linha);
  }
  const espectro=[...grupos.entries()].map(([chave,itens])=>{
    const min=Math.min(...itens.map(x=>x.canal.frequenciaMHz-x.canal.larguraMHz/2));
    const max=Math.max(...itens.map(x=>x.canal.frequenciaMHz+x.canal.larguraMHz/2));
    return '<div class="cartao-engenharia"><h3>'+esc(chave)+'</h3><div class="espectro-optico" role="img" aria-label="Posições dos slots cadastrados">'+itens.map(x=>{
      const c=x.canal, esquerda=100*(c.frequenciaMHz-c.larguraMHz/2-min)/(max-min), largura=100*c.larguraMHz/(max-min);
      const estados=x.medicoes.map(m=>m.estado);
      const classe=estados.includes('Critico')?'red':estados.includes('Aviso')||x.sobreposicoes.length?'yellow':estados.length&&estados.every(e=>e==='Saudavel')?'green':'sem-dados';
      return '<span class="slot-optico '+classe+'" style="left:'+esquerda+'%;width:'+largura+'%" title="'+esc(c.nome+' · '+numero(c.frequenciaMHz/1000000)+' THz')+'"></span>';
    }).join('')+'</div><div class="linha"><small>'+esc(numero(min/1000000))+' THz</small><small>'+esc(numero(max/1000000))+' THz</small></div></div>';
  }).join('');
  return '<div class="engenharia-painel"><div class="cartao-engenharia"><h3>Grade óptica cadastrada</h3><p>Slots dimensionados pela frequência e largura informadas. A cor representa o estado dos sensores, não a potência medida por um analisador de espectro.</p><small>Consulta '+esc(data(r.instante))+'</small></div>'+espectro+
    r.canais.map(x=>{const c=x.canal;return '<section class="cartao-engenharia"><div class="linha"><h3>'+esc(c.nome)+'</h3>'+botao('Editar','editar-canal-optico',c.id)+botao('Excluir','remover-canal-optico',c.id)+'</div><div class="dados">'+dado('Porta de linha',c.portaLinha)+dado('Porta cliente',c.portaCliente)+dado('Sentido',c.sentido)+dado('Frequência',numero(c.frequenciaMHz/1000000)+' THz')+dado('Slot',numero(c.larguraMHz/1000)+' GHz')+dado('Comprimento',numero(x.comprimentoNm)+' nm')+dado('Capacidade',c.capacidadeGbps==null?'Não informada':numero(c.capacidadeGbps)+' Gbps')+dado('Circuito',c.circuito)+dado('Enlaces associados',x.enlaces.length)+'</div>'+
      (x.sobreposicoes.length?'<p class="yellow">Sobreposição com outro slot cadastrado nesta porta e sentido. Verifique a grade.</p>':'')+
      tabelaEngenharia('Medições reais vinculadas',['Métrica','Sensor','Valor','Unidade','Estado','Coleta','OID'],x.medicoes.map(medicao))+
      tabelaEngenharia('Enlaces do circuito',['Ponta A','Porta A','Ponta B','Porta B','Camada'],x.enlaces.map(e=>[nome(e.a),e.portaA,nome(e.b),e.portaB,e.camada]))+'</section>';}).join('')+
    tabelaEngenharia('Sensores ópticos sem canal',['Métrica','Sensor','Valor','Unidade','Estado','Coleta','OID'],r.semCanal.map(medicao))+'</div>';
}
function camadaDoisHtml(r){
  const sim=v=>v==null?'Sem dados':v?'Sim':'Não';
  return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>Árvore STP</h3><p>'+esc(r.contexto)+'</p><div class="dados">'+
    dado('Bridge MAC',r.macLocal)+dado('Root ID',r.raiz)+dado('Root bridge',sim(r.ehRaiz))+dado('Prioridade',r.prioridade)+dado('Porta raiz',r.portaRaiz)+dado('Custo raiz',r.custoRaiz)+dado('Mudanças desde boot',r.mudancas)+dado('Mudanças entre consultas',r.deltaMudancas)+dado('Desde última mudança (s)',numero(r.segundosDesdeMudanca))+dado('Coletado',data(r.instante))+'</div></section>'+
    tabelaEngenharia('Portas STP',['Porta bridge','ifIndex','Interface','Estado','Papel observado','Prioridade','Custo','Raiz designada','Bridge designada','Porta designada','Transições'],r.portas.map(x=>{const p=x.dados;return [p.porta,p.interface,x.nome,p.estado,p.papel,p.prioridade,p.custo,p.raiz,p.ponteDesignada,p.portaDesignada,p.transicoes]}))+
    '<section class="cartao-engenharia"><h3>LACP / agregação</h3><p>Capacidade agregada nominal não garante velocidade por fluxo. Estados de interface: '+esc(data(r.instanteInterfaces))+'</p></section>'+
    r.agregadores.map(g=>'<section class="cartao-engenharia"><h3>'+esc(g.nome||'Agregador '+g.indice)+'</h3><div class="dados">'+dado('ifIndex',g.indice)+dado('Membros ativos comprovados',g.ativos+' / '+g.total)+dado('Capacidade ativa',g.capacidadeAtivaBps==null?'Desconhecida':numero(g.capacidadeAtivaBps/1e9)+' Gbps')+dado('Capacidade dos membros',g.capacidadeNominalBps==null?'Desconhecida':numero(g.capacidadeNominalBps/1e9)+' Gbps')+'</div>'+tabelaEngenharia('Membros',['ifIndex','Porta','Estado','Velocidade','Uso','Parceiro','Sincronizado','Coletando','Distribuindo','Expirado'],g.membros.map(x=>[x.dados.interface,x.nome,x.estado,x.velocidade,x.uso,x.dados.parceiro,sim(x.dados.sincronizado),sim(x.dados.coletando),sim(x.dados.distribuindo),sim(x.dados.expirado)]))+'</section>').join('')+
    tabelaEngenharia('Membros sem agregador informado',['ifIndex','Agregador','Parceiro','Sincronizado','Expirado'],r.naoAgregados.map(x=>[x.interface,x.agregador,x.parceiro,sim(x.sincronizado),sim(x.expirado)]))+
    '<section class="cartao-engenharia"><h3>Indícios de alteração L2</h3><p>'+esc(r.macsAprendidos)+' MACs aprendidos na leitura · '+esc(r.totalMovimentos==null?'Sem comparação anterior':r.totalMovimentos+' mudanças observadas')+'</p><p>Movimentos entre duas fotografias não comprovam MAC flapping ou loop. A consulta não altera portas nem STP.</p><ul>'+[...r.indicios,...r.avisos].map(x=>'<li>'+esc(x)+'</li>').join('')+'</ul></section>'+
    tabelaEngenharia('Mudanças MAC observadas (até 100)',['MAC','Porta anterior','Porta atual'],r.movimentos.map(x=>[x.mac,x.anterior,x.atual]))+'</div>';
}
const redeIpamAtual = id => consultaEngenharia?.modulo==='ipam' ? consultaEngenharia.r.find(x=>x.rede.id===id) : null;
function editarRedeIpam(id){
  const r=redeIpamAtual(id)?.rede;
  if(id&&!r)return;
  modal(r?'Editar sub-rede':'Cadastrar sub-rede',campo('nome','Nome',r?.nome,'text','required')+
    campo('pop','POP / local',r?.pop||atual()?.pop,'text','required')+campo('vrf','VRF / domínio',r?.vrf||'default','text','required')+
    campo('cidr','Prefixo IPv4 ou IPv6',r?.cidr,'text','required placeholder="192.168.10.0/24"')+
    num('vlan','VLAN (opcional)',r?.vlan,'min="1" max="4094"')+campo('gateway','Gateway (opcional)',r?.gateway)+
    '<p>Prefixos podem repetir em domínios POP/VRF distintos. O cadastro não altera DHCP, DNS ou roteadores.</p>',
    async v=>{await api('rede-ipam',{id:r?.id||vazio,revisao:r?.revisao||0,...v,reservas:[]});await consultarEngenharia();});
}
function editarReservaIpam(id){
  const r=redeIpamAtual(id);if(!r)return;
  modal('Reservar endereço · '+r.rede.nome,
    campo('endereco','Endereço',undefined,'text','required')+campo('finalidade','Finalidade',undefined,'text','required')+
    selecionarCampo('equipamento','Equipamento (opcional)',opt('','Sem vínculo')+estado.ativos.map(a=>opt(a.id,a.nome+' · '+a.ip)).join(''))+
    '<p>A reserva é administrativa. Não representa ausência de host ou atribuição DHCP.</p>',
    async v=>{await api('reserva-ipam?id='+id,{revisao:r.rede.revisao,reserva:{...v,equipamento:v.equipamento||null},excluir:false});await consultarEngenharia();});
}
async function removerRedeIpam(id){
  const r=redeIpamAtual(id);if(!r||!confirm('Excluir a sub-rede sem reservas?'))return;
  await api('remover-rede-ipam?id='+id,{revisao:r.rede.revisao});await consultarEngenharia();
}
async function removerReservaIpam(id,ip){
  const r=redeIpamAtual(id);if(!r||!confirm('Remover a reserva de '+ip+'?'))return;
  await api('reserva-ipam?id='+id,{revisao:r.rede.revisao,reserva:{endereco:ip,finalidade:'',equipamento:null},excluir:true});await consultarEngenharia();
}
function descobrirIpam(id){
  const r=redeIpamAtual(id);if(!r)return;
  modal('Descoberta autorizada · '+r.rede.cidr,num('porta','Porta TCP opcional',null,'min="1" max="65535"')+
    '<p>Consulta ICMP e, se informada, uma porta TCP, somente a partir da estação NOC em IPv4 privado /24 a /32. Confirme o acesso autorizado e o domínio de gerenciamento correto. Ausência de resposta não significa IP livre.</p><button type="button" id="ipam-descobrir" class="main">Executar consulta</button><div id="ipam-resultados"></div>');
  $('ipam-descobrir').onclick=async()=>{
    if(!confirm('Confirmar consulta ativa a esta rede sob sua administração?'))return;
    const b=$('ipam-descobrir');b.disabled=true;
    const ipamResultado=$('ipam-resultados');
    try {
      const porta=$('form').elements.porta;
      if(porta.value&&!porta.checkValidity())throw Error('Porta inválida.');
      const d=await api('descobrir-ipam?id='+id,{porta:porta.value?porta.valueAsNumber:null});
      ipamResultado.innerHTML='<p>'+esc(d.consultados)+' endereços consultados · '+esc(d.respondem.length)+' responderam</p>'+
        tabelaHtml(['IP','ICMP','TCP','Reserva'],d.respondem.map(h=>[h.ip,h.icmp?'Respondeu':'Sem resposta',h.tcp?'Aceitou':'Sem confirmação',r.rede.reservas.some(a=>a.endereco===h.ip)?'Cadastrada':'Não cadastrada']));
    }catch(e){ipamResultado.textContent=e.message;}finally{b.disabled=false;}
  };
}
function ipamHtml(redes){
  return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>Endereçamento por POP e VRF</h3><p>Endereços não reservados são apenas disponíveis no cadastro. Valide no domínio real antes de atribuir. Candidatos de inventário são correspondências por POP e endereço, sem comprovação de VRF.</p></section>'+
    redes.map(x=>{const r=x.rede;return '<section class="cartao-engenharia"><div class="linha"><h3>'+esc(r.nome)+' · '+esc(x.cidr)+'</h3>'+botao('Editar','editar-rede-ipam',r.id)+botao('Reservar IP','reservar-ipam',r.id)+botao('Descobrir','descobrir-ipam',r.id)+botao('DHCP','dhcp-ipam',r.id)+botao('DNS','dns-ipam',r.id)+botao('Excluir','remover-rede-ipam',r.id)+'</div><div class="dados">'+
    dado('POP',r.pop)+dado('VRF',r.vrf)+dado('VLAN',r.vlan)+dado('Gateway',r.gateway)+dado('Primeiro',x.primeiro)+dado('Último',x.ultimo)+dado('Broadcast',x.broadcast)+dado('Endereços utilizáveis',x.total)+dado('Comprometidos no cadastro',x.comprometidos)+dado('Não reservados',x.naoReservados)+'</div>'+
    '<h3>Reservas</h3><div class="scroll"><table><thead><tr><th>Endereço</th><th>Finalidade</th><th>Equipamento</th><th>Ação</th></tr></thead><tbody>'+r.reservas.map(v=>'<tr><td>'+esc(v.endereco)+'</td><td>'+esc(v.finalidade)+'</td><td>'+esc(v.equipamento?nome(v.equipamento):'Sem vínculo')+'</td><td><button type="button" data-acao="remover-reserva-ipam" data-id="'+esc(r.id)+'" data-ip="'+esc(v.endereco)+'">Remover</button></td></tr>').join('')+'</tbody></table></div>'+
    tabelaEngenharia('Candidatos no inventário',['IP','Equipamento'],x.candidatos.map(a=>[a.ip,a.nome]))+
    tabelaEngenharia('IPs repetidos no inventário deste POP',['IP','Equipamentos'],x.duplicados.map(a=>[a.ip,a.equipamentos.map(nome).join(', ')]))+'</section>';}).join('')+'</div>';
}
let filtroTopologiaIntegrada='';
function pintarTopologiaIntegrada(r){
  const nos=new Map([...r.nos,...r.nosSuporte].map(n=>[n.id,n]));
  const enlaces=r.enlaces.filter(l=>!filtroTopologiaIntegrada||(
    filtroTopologiaIntegrada==='Óptica / L1'?['L1','DWDM','GPON'].includes(l.enlace.camada):
    filtroTopologiaIntegrada==='L2'?['L2','VLAN'].includes(l.enlace.camada):
    filtroTopologiaIntegrada==='L3 / MPLS'?['L3','MPLS','BGP','OSPF'].includes(l.enlace.camada):l.enlace.camada===filtroTopologiaIntegrada));
  const ids=new Set([r.centro,...enlaces.flatMap(l=>[l.enlace.a,l.enlace.b])]);
  const listaNos=r.nos.filter(n=>ids.has(n.id)), outros=listaNos.filter(n=>n.id!==r.centro);
  const largura=Math.max(720,180*Math.ceil(Math.sqrt(outros.length+1))),altura=Math.max(340,120*Math.ceil(outros.length/6)+150);
  const centroX=largura/2,centroY=altura/2,rx=largura/2-95,ry=altura/2-42;
  const pos=new Map([[r.centro,{x:centroX,y:centroY}]]);
  for(let i=0;i<outros.length;i++){
    const a=2*Math.PI*i/Math.max(1,outros.length)-Math.PI/2;
    pos.set(outros[i].id,{x:centroX+rx*Math.cos(a),y:centroY+ry*Math.sin(a)});
  }
  const cor=e=>({'L1':'#8EDFC0','DWDM':'#35D6A0','GPON':'#54E6AE','L2':'#E6B86B','VLAN':'#E6B86B','L3':'#829BEF','MPLS':'#D2A8E8','BGP':'#829BEF','OSPF':'#829BEF','Gerência':'#A8B9AE'})[e.camada]||'#618474';
  const grafo=outros.length<=20?'<div class="grafo-integrado"><svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 '+largura+' '+altura+'" role="img" aria-label="Conexões cadastradas, não caminhos de encaminhamento comprovados">'+
    enlaces.map(l=>{const e=l.enlace,a=pos.get(e.a),b=pos.get(e.b);return a&&b?'<line x1="'+a.x+'" y1="'+a.y+'" x2="'+b.x+'" y2="'+b.y+'" stroke="'+cor(e)+'" stroke-width="2"><title>'+esc(e.camada+' · '+e.portaA+' / '+e.portaB+' · '+e.circuito)+'</title></line>':'';}).join('')+
    listaNos.map(n=>{const p=pos.get(n.id);return '<g><rect x="'+(p.x-70)+'" y="'+(p.y-24)+'" width="140" height="48" rx="8" fill="#17231E" stroke="'+(n.id===r.centro?'#35D6A0':'#618474')+'"/><text x="'+p.x+'" y="'+(p.y-2)+'" fill="#F0F7F2" text-anchor="middle" font-size="12">'+esc(n.nome.slice(0,21))+'</text><text x="'+p.x+'" y="'+(p.y+15)+'" fill="#A8B9AE" text-anchor="middle" font-size="10">'+esc(n.tipo)+'</text><title>'+esc(n.nome+' · '+(n.endereco||'Passivo'))+'</title></g>';}).join('')+'</svg></div>':'<p>Muitos pontos para o diagrama radial: selecione uma camada ou consulte a tabela detalhada.</p>';
  const nomeNo=id=>nos.get(id)?.nome||nome(id);
  $('conteudo').innerHTML='<div class="engenharia-painel"><section class="cartao-engenharia"><div class="linha"><h3>Conexões até dois saltos do ativo</h3><label>Camada <select id="filtro-topologia-integrada">'+opt('','Todas',filtroTopologiaIntegrada)+opcoes(['Óptica / L1','L2','L3 / MPLS','Gerência'],filtroTopologiaIntegrada)+'</select></label></div>'+
    '<p>Os enlaces são cadastrados. Vizinhos LLDP/CDP aparecem separadamente e não comprovam o trajeto da carga útil. A gerência é uma camada distinta.</p>'+(r.limite?'<p class="yellow">Limite de nós, enlaces ou vizinhos atingido; visão parcial.</p>':'')+grafo+'</section>'+
    tabelaEngenharia('Enlaces de '+(filtroTopologiaIntegrada||'todas as camadas'),['Camada','Circuito','Ponta A','Porta A','Ponta B','Porta B','Suporte cadastrado','Canais associados'],enlaces.map(x=>{
      const e=x.enlace;return [e.camada,e.circuito,nomeNo(e.a),e.portaA,nomeNo(e.b),e.portaB,x.suportes.map(id=>r.suportes.find(s=>s.id===id)?.circuito||id).join(' → '),x.canaisOpticos.map(id=>r.canais.find(c=>c.id===id)?.nome||id).join(', ')];}))+
    tabelaEngenharia('Cadeias de suporte físico cadastradas',['Camada','Circuito','Ponta A','Ponta B','Grupo de risco'],r.suportes.map(e=>[e.camada,e.circuito,nomeNo(e.a),nomeNo(e.b),[e.engenharia?.grupo,...(e.engenharia?.gruposDeRisco??[])].filter(Boolean).join(' · ')]))+
    tabelaEngenharia('Descoberta de vizinhos observados',['Origem','Protocolo','Porta local','Remoto anunciado','Porta remota','IP anunciado','Candidatos no inventário','Instante'],r.vizinhos.map(v=>[nomeNo(v.local),v.protocolo,v.portaLocal,v.remoto,v.portaRemota,v.endereco,v.candidatos.map(nomeNo).join(', '),data(v.instante)]))+'</div>';
  $('filtro-topologia-integrada').onchange=e=>{filtroTopologiaIntegrada=e.target.value;pintarTopologiaIntegrada(r);};
}
function calcularRedundancia(){
  const redes=[...new Set(estado.enlaces.filter(e=>e.engenharia).map(e=>e.engenharia.rede))];
  if(!redes.length){aviso('Cadastre enlaces de engenharia, capacidade e fontes de utilização na aba Impacto e rotas.');return;}
  modal('Auditoria de redundância',selecionarCampo('rede','Rede de engenharia',opcoes(redes))+
    selecionarCampo('origem','Origem',ativos.map(a=>opt(a.id,a.nome,sel)).join(''))+
    selecionarCampo('destino','Destino',ativos.map(a=>opt(a.id,a.nome)).join(''))+
    num('demandaMbps','Demanda adicional a transportar (Mbps)',100,'required min="0.001" max="100000000"')+
    selecionarCampo('ordem','Falhas',opt('1','N-1 · simples')+opt('2','N-1 e N-2 · simples e duplas'))+
    selecionarCampo('tipo','Unidades de falha',opt('enlace','Enlaces e suportes físicos')+opt('equipamento','Equipamentos intermediários')+opt('risco','Grupos cadastrais de risco compartilhado'))+
    '<p>Usa o estado atual e as cadeias de suporte cadastradas. Até 96 unidades em N-1 ou 40 em N-2. Não executa alteração na rede.</p>',
    async v=>{
      const id=sel,vez=++geracaoEngenharia;buscandoEngenharia=true;consultaEngenharia=null;
      try {
        const r=await api('redundancia',{...v,ordem:Number(v.ordem)});
        if(vez===geracaoEngenharia&&aba==='redundancia'&&sel===id)consultaEngenharia={modulo:'redundancia',id,r};
      }finally{if(vez===geracaoEngenharia)buscandoEngenharia=false;}
    });
}
function redundanciaHtml(r){
  return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>'+esc(r.pedido.rede)+' · '+esc(nome(r.pedido.origem))+' → '+esc(nome(r.pedido.destino))+'</h3><div class="dados">'+
    dado('Demanda adicional',numero(r.pedido.demandaMbps)+' Mbps')+dado('Base atual',r.baseAtual)+dado('Unidades simuladas',r.unidades)+dado('Recursos',r.recursos)+dado('Recursos sem grupo de risco',r.semGrupoDeRisco)+dado('Calculado',data(r.instante))+'</div><p>A análise é baseada na topologia e telemetria disponíveis. Um cálculo favorável não confirma a FIB, QoS, política BGP, reconvergência ou diversidade física não documentada.</p></section>'+
    '<div class="chassi-modulos">'+r.resumo.map(x=>'<div class="chassi-modulo"><strong>N-'+esc(x.ordem)+'</strong>'+dado('Cenários',x.total)+dado('Demanda atendida no cálculo',x.favoraveis)+dado('Capacidade não demonstrada',x.semCapacidade)+dado('Sem caminho',x.semCaminho)+'</div>').join('')+'</div>'+
    tabelaEngenharia('Matriz de riscos compartilhados',['SRLG cadastrado','Recursos','Enlaces dependentes'],(r.gruposDeRisco??[]).map(x=>[x.nome,x.recursos.join(' · '),x.enlacesDependentes]))+
    tabelaEngenharia('Cenários ordenados por impacto',['Ordem','Falhas hipotéticas','Avaliação','Gargalo livre (Mbps)','Caminho estimado','Pontos impactados'],r.cenarios.map(x=>['N-'+x.ordem,x.falhas.join(' + '),x.resultado,numero(x.livreMbps),x.caminho.map(nome).join(' → '),x.impactados]))+'</div>';
}

function poeHtml(r){
 return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>Alimentação de câmeras e outros dispositivos</h3><p>Índices PSE por grupo e porta. Não equivalem necessariamente ao ifIndex. Consulte a câmera diretamente pelo CFTV do inventário desktop.</p><p>'+esc((r.avisos??[]).join(' · ')||'Consulta concluída')+'</p></section>'+
 tabelaEngenharia('Fontes PoE',['Grupo','Estado','Capacidade (W)','Consumo (W)','Limiar (%)'],(r.fontes??[]).map(x=>[x.grupo,x.estado,x.capacidadeW??'—',x.consumoW??'—',x.alertaPercentual??'—']))+
 tabelaEngenharia('Portas PSE',['Grupo','Porta','Habilitada','Estado','Classe'],(r.portas??[]).map(x=>[x.grupo,x.porta,x.habilitada,x.estado,x.classe??'—']))+'</div>';
}

const rackAtual=id=>consultaEngenharia?.modulo==='dcim'?consultaEngenharia.r.find(x=>x.rack.id===id):null;
function editarRack(id){
 const r=rackAtual(id)?.rack;if(id&&!r)return;
 const ids=new Set((r?.montagens??[]).map(m=>m.equipamento));
 const medidores=(estado.sensores??[]).filter(x=>ids.has(x.s.alvo)&&x.s.tipo==='snmp.numeric'&&x.s.unidadeCanal?.toUpperCase()==='W');
 const selecionar=(chave,titulo)=>selecionarCampo(chave,titulo,opt('','Não vinculado')+medidores.map(x=>opt(x.s.id,x.s.rotulo,r?.[chave])).join(''));
 modal(r?'Editar rack':'Cadastrar rack',campo('nome','Nome',r?.nome,'text','required')+campo('pop','POP',r?.pop,'text','required')+campo('local','Sala / posição',r?.local)+
 num('alturaU','Altura (U)',r?.alturaU??42,'required min="1" max="60" step="1"')+num('limiteAW','Limite da alimentação A (W)',r?.limiteAW,'min="1" step="any"')+
 num('limiteBW','Limite da alimentação B (W)',r?.limiteBW,'min="1" step="any"')+selecionar('sensorA','Medição total A (W)')+selecionar('sensorB','Medição total B (W)')+
 '<p>Vincule somente a leitura total da respectiva alimentação, em watts, do PDU ou medidor instalado; não some entradas e saídas do mesmo circuito.</p>',
 async v=>{await api('rack',{id:r?.id||vazio,revisao:r?.revisao||0,...v,sensorA:v.sensorA||null,sensorB:v.sensorB||null,montagens:[]});await consultarEngenharia();});
}
function editarMontagemRack(id,equipamento){
 const r=rackAtual(id)?.rack;if(!r)return;
 const m=r.montagens.find(x=>x.equipamento===equipamento);
 const ocupados=new Set(consultaEngenharia.r.flatMap(x=>x.rack.montagens.map(y=>y.equipamento)));
 const disponiveis=estado.ativos.filter(x=>!x.passivo&&(!ocupados.has(x.id)||x.id===equipamento));
 modal(m?'Editar montagem':'Montar equipamento',selecionarCampo('equipamento','Equipamento',disponiveis.filter(x=>!m||x.id===equipamento).map(x=>opt(x.id,x.nome,m?.equipamento)).join(''))+
 num('inicioU','U inicial (de baixo para cima)',m?.inicioU??1,'required min="1" max="'+r.alturaU+'" step="1"')+num('alturaU','Altura (U)',m?.alturaU??1,'required min="1" max="'+r.alturaU+'" step="1"')+
 selecionarCampo('alimentacao','Alimentação declarada',opcoes(['Não informada','A','B','A+B'],m?.alimentacao)),
 async v=>{await api('montagem-rack?id='+id,{revisao:r.revisao,montagem:v,excluir:false});await consultarEngenharia();});
}
async function desmontarRack(id,equipamento){
 const r=rackAtual(id)?.rack,m=r?.montagens.find(x=>x.equipamento===equipamento);
 if(!m||!confirm('Remover equipamento do rack sem excluir do inventário?'))return;
 await api('montagem-rack?id='+id,{revisao:r.revisao,montagem:m,excluir:true});await consultarEngenharia();
}
async function excluirRack(id){
 const r=rackAtual(id)?.rack;if(!r||!confirm('Excluir rack vazio?'))return;
 await api('remover-rack?id='+id,{revisao:r.revisao});await consultarEngenharia();
}
function dcimHtml(lista){
 const alimentacao=(l,x)=>'<div class="cartao-engenharia"><h3>Alimentação '+esc(l)+'</h3><div class="dados">'+dado('Potência medida',x.watts==null?'Sem dados':numero(x.watts)+' W')+dado('Limite',x.limiteW==null?'Não informado':numero(x.limiteW)+' W')+dado('Utilização',x.percentual==null?'—':numero(x.percentual)+' %')+dado('Estado',x.estado)+dado('Coleta',data(x.instante))+'</div></div>';
 return '<div class="engenharia-painel">'+(lista.length?'':'<div class="vazio">Cadastre um rack para iniciar.</div>')+lista.map(x=>{
 const r=x.rack;
 let unidades='';for(let u=r.alturaU;u>=1;u--){const m=x.montagens.find(m=>u>=m.inicioU&&u<m.inicioU+m.alturaU);
 unidades+='<div class="rack-unidade '+(m?'rack-ocupada':'')+'"><span>U'+u+'</span><span>'+esc(m?(u===m.inicioU+m.alturaU-1?m.nome+' · '+m.alimentacao:'↳'):'Livre')+'</span></div>';}
 return '<section class="cartao-engenharia"><div class="linha"><h3>'+esc(r.pop+' · '+r.nome+' · '+r.local)+'</h3>'+botao('Editar','editar-rack',r.id)+botao('Montar','montar-rack',r.id)+botao('Excluir','excluir-rack',r.id)+'</div>'+
 '<div class="dados">'+dado('Altura',r.alturaU+' U')+dado('Livres',x.livres+' U')+dado('Uma alimentação declarada',x.alimentacaoUnica)+dado('Alimentação não informada',x.alimentacaoDesconhecida)+'</div><p>A/B indica cabeamento informado; não comprova independência elétrica.</p><div class="rack-layout"><div class="rack-chassi">'+unidades+'</div><div>'+alimentacao('A',x.a)+alimentacao('B',x.b)+
 x.montagens.map(m=>'<div class="linha"><span>'+esc(m.nome+' · U'+m.inicioU+'–'+(m.inicioU+m.alturaU-1))+'</span><button data-acao="editar-montagem-rack" data-id="'+esc(r.id)+'" data-equipamento="'+esc(m.equipamento)+'">Editar</button><button data-acao="desmontar-rack" data-id="'+esc(r.id)+'" data-equipamento="'+esc(m.equipamento)+'">Desmontar</button></div>').join('')+
 '</div></div>'+tabelaEngenharia('Telemetria de ambiente e energia',['Ativo','Sensor','Valor','Unidade','Estado','Coleta'],x.medicoes.map(m=>[nome(m.alvo),m.rotulo,numero(m.valor),m.unidadeCanal||m.unidade,m.estado,data(m.instante)]))+'</section>';
 }).join('')+'</div>';
}

const tiposPreditivos=new Set(['icmp.ping','http.response','https.response','snmp.cpu','snmp.memory','snmp.disk','snmp.temperature','snmp.interface.rx','snmp.interface.tx','optical.rx','optical.tx','optical.osnr','optical.ber','optical.postber','optical.temperature','optical.bias','optical.voltage','optical.q','gpon.onu.rx','gpon.onu.tx','gpon.olt.rx','power.battery','power.runtime','power.current','power.voltage','ambient.humidity','snmp.numeric']);
function calcularPreditiva(){
 const sensores=estado.sensores.filter(x=>tiposPreditivos.has(x.s.tipo));
 modal('Análise preditiva',Array.from({length:4},(_,i)=>selecionarCampo('s'+i,'Sensor '+(i+1),opt('','Selecionar')+sensores.map(x=>opt(x.s.id,nome(x.s.alvo)+' · '+x.s.rotulo)).join(''))).join('')+
 selecionarCampo('dias','Histórico (dias)',[7,14,30].map(n=>opt(n,n,7)).join(''))+
 selecionarCampo('horizonteDias','Horizonte máximo (dias)',[1,3,7,14].map(n=>opt(n,n,3)).join(''))+
 '<p>Análise de médias horárias válidas, incluindo validação temporal e correlação entre variações simultâneas. Sem ações automáticas na rede.</p>',
 async v=>{
   const ids=[v.s0,v.s1,v.s2,v.s3].filter(Boolean);
   if(!ids.length||new Set(ids).size!==ids.length)throw Error('Escolha sensores distintos.');
   const vez=++geracaoEngenharia,id=sel;
   const r=await api('previsao-engenharia',{sensores:ids,dias:Number(v.dias),horizonteDias:Number(v.horizonteDias)});
   if(aba==='previsao-engenharia'&&vez===geracaoEngenharia&&sel===id){consultaEngenharia={modulo:aba,id,r};pintarEngenharia();}
 });
}
function preditivaGrafico(x){
 const obs=x.observados??[],prev=x.previstos??[],todos=[...obs,...prev];
 if(todos.length<2)return '<p>Sem pontos para gráfico.</p>';
 const valores=todos.map(p=>p.valor),escala=Math.max(1e-20,...valores.map(Math.abs)),min=Math.min(...valores.map(v=>v/escala)),max=Math.max(...valores.map(v=>v/escala));
 const de=Date.parse(todos[0].instante),ate=Date.parse(todos[todos.length-1].instante);
 if(!Number.isFinite(de)||!Number.isFinite(ate)||ate<=de)return '';
 const w=640,h=170,px=p=>8+(w-16)*(Date.parse(p.instante)-de)/(ate-de),py=p=>h-8-(h-16)*(p.valor/escala-min)/(max-min||1);
 function segmentos(itens){let seg=[],grupos=[];for(const p of itens){if(seg.length&&Date.parse(p.instante)-Date.parse(seg[seg.length-1].instante)>3600000){grupos.push(seg);seg=[];}seg.push(p);}if(seg.length)grupos.push(seg);return grupos.map(g=>g.map(p=>px(p).toFixed(2)+','+py(p).toFixed(2)).join(' '));}
 return '<div class="preditiva-grafico"><p>'+esc(numero(min*escala))+' a '+esc(numero(max*escala))+' '+esc(x.unidade)+' · verde: observado · amarelo: projetado</p><svg role="img" aria-label="Médias horárias observadas e projetadas" viewBox="0 0 640 170">'+
 segmentos(obs).map(p=>'<polyline points="'+p+'" fill="none" stroke="#35cda1" stroke-width="1.8"/>').join('')+
 segmentos(prev).map(p=>'<polyline points="'+p+'" fill="none" stroke="#e6b96c" stroke-width="2" stroke-dasharray="5 4"/>').join('')+'</svg><div class="linha"><small>'+esc(data(todos[0].instante))+'</small><small>'+esc(data(todos[todos.length-1].instante))+'</small></div></div>';
}
function preditivaHtml(r){
 const nomes=new Map(r.resultados.map(x=>[x.id,x.nome]));
 const ordenados=[...r.resultados].sort((a,b)=>(a.cruzamentoUtc?Date.parse(a.cruzamentoUtc):Infinity)-(b.cruzamentoUtc?Date.parse(b.cruzamentoUtc):Infinity));
 return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>Planejamento de capacidade</h3><p>Janela '+esc(data(r.inicio))+' a '+esc(data(r.fim))+'. Projeção somente após comparar com referência de persistência. Os limites representam médias horárias e não picos instantâneos.</p></section>'+
 tabelaEngenharia('Possíveis cruzamentos',['Sensor','Limite','Previsão (local)','Situação'],ordenados.map(x=>[x.nome,numero(x.limite),data(x.cruzamentoUtc),x.situacao]))+
 r.resultados.map(x=>'<section class="cartao-engenharia"><h3>'+esc(x.nome)+'</h3><div class="dados">'+dado('Cobertura',x.horas+' / '+x.esperadas+' h')+dado('Variação / dia',numero(x.variacaoPorDia)+' '+x.unidade)+dado('R²',numero(x.r2))+dado('Erro validação',numero(x.erroValidacao))+dado('Erro referência',numero(x.erroReferencia))+'</div><p>'+esc(x.situacao)+'</p>'+preditivaGrafico(x)+'</section>').join('')+
 '<section class="cartao-engenharia"><h3>Correlações entre variações simultâneas</h3><p>Pearson sobre diferenças entre horas consecutivas; pelo menos 48 pares. Correlação não demonstra causalidade ou falha em comum.</p></section>'+
 tabelaEngenharia('Pares',['Sensor A','Sensor B','Pares horários','r'],r.correlacoes.map(x=>[nomes.get(x.a),nomes.get(x.b),x.pares,numero(x.correlacao)]))+'</div>';
}

function consultarVlan(){
 if(!podeConsultarEngenharia())return;
 const id=sel;
 modal('Consulta VLAN / STP',num('vlan','VLAN',1,'required min="1" max="4094" step="1"')+
 campo('contexto','Contexto SNMPv3 específico (opcional)','','text','maxlength="32"')+
 '<p>Informe somente contexto já configurado no agente. Não se presume que um contexto corresponda à VLAN. A leitura MSTP usa o mapeamento VID/MSTI reportado pelo equipamento.</p>',
 async v=>{const vez=++geracaoEngenharia,r=await api('vlan-stp?id='+id,{vlan:v.vlan,contexto:v.contexto});if(aba==='vlan-stp'&&sel===id&&vez===geracaoEngenharia){consultaEngenharia={modulo:aba,id,r};pintarEngenharia();}});
}
function vlanHtml(r){
 const c=r.contexto;
 return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>VLAN '+esc(r.vlan)+' · '+esc(r.nome??'Sem nome informado')+'</h3><div class="dados">'+dado('FDB',r.fdb)+dado('Portas egress',r.quantidade)+dado('Status Q-BRIDGE',r.status)+dado('Coleta',data(r.instante))+'</div><p>'+esc((r.avisos??[]).join(' · '))+'</p></section>'+
 tabelaEngenharia('Portas da VLAN',['Porta bridge','ifIndex','PVID','Modo'],r.portas.map(x=>[x.porta,x.ifIndex,x.pvid,x.modo]))+
 (r.instancias.length?r.instancias.map(x=>'<section class="cartao-engenharia"><h3>MSTI '+esc(x.msti)+' · componente '+esc(x.componente)+'</h3><div class="dados">'+dado('Bridge',x.bridge)+dado('Raiz',x.raiz)+dado('Custo',x.custo)+dado('Porta raiz',x.portaRaiz)+dado('Mudanças',x.mudancas)+'</div>'+tabelaEngenharia('Portas da instância',['Porta','Estado','Papel'],x.portas.map(p=>[p.porta,p.estado,p.papel]))+'</section>').join(''):'<p>Nenhum vínculo VLAN/MSTI confirmado; verifique o suporte MIB.</p>')+
 (c?'<section class="cartao-engenharia"><h3>STP no contexto informado · '+esc(c.nome)+'</h3><p>Associação com a VLAN depende da configuração do agente.</p><div class="dados">'+dado('Raiz',c.raiz)+dado('Custo',c.custo)+dado('Porta raiz',c.portaRaiz)+'</div>'+tabelaEngenharia('STP contextual',['Porta','ifIndex','Estado','Papel','Custo'],c.portas.map(p=>[p.porta,p.interface,p.estado,p.papel,p.custo]))+'<p>'+esc(c.avisos.join(' · '))+'</p></section>':'')+'</div>';
}

function consultarDhcpIpam(id){
 const r=redeIpamAtual(id);if(!r)return;
 modal('DHCP · '+r.rede.cidr,selecionarCampo('servidor','Servidor DHCP cadastrado',estado.ativos.filter(a=>!a.passivo).map(a=>opt(a.id,a.nome+' · '+a.ip)).join(''))+
 selecionarCampo('tipo','Tipo',['Windows','Kea'].map(t=>opt(t,t)).join(''))+
 num('subredeKea','Kea: subnet-id',null,'min="1" step="1"')+num('porta','Kea: porta HTTPS',8000,'min="1" max="65535" step="1"')+
 '<p>Windows: conta Windows autorizada e RSAT DHCP. Kea: credencial dedicada configurada na estação NOC. Consulta sem alterar leases. Confirme o domínio de rede correto.</p><button type="button" id="ipam-dhcp-executar" class="main">Consultar leases</button><div id="ipam-dhcp-resultado"></div>');
 $('ipam-dhcp-executar').onclick=async()=>{
   const b=$('ipam-dhcp-executar'),out=$('ipam-dhcp-resultado'),f=$('form').elements;b.disabled=true;
   try{
     const d=await api('dhcp-ipam?id='+id,{servidor:f.servidor.value,tipo:f.tipo.value,subredeKea:f.subredeKea.value?f.subredeKea.valueAsNumber:null,porta:f.porta.value?f.porta.valueAsNumber:null});
     out.innerHTML='<p>'+esc(d.servidor)+' · '+esc(d.leases.length)+' leases na rede · '+esc(d.foraDaRede)+' registros fora da sub-rede ignorados'+(d.parcial?' · resultado parcial':'')+'</p><p>Ausência de lease não significa endereço livre. IPs repetidos: '+esc(d.duplicados.join(', ')||'Nenhum no resultado')+'</p>'+
     tabelaHtml(['IP','Nome','Identificador cliente / MAC','Estado','Expiração','Reserva IPAM'],d.leases.map(x=>[x.ip,x.nome,x.mac,x.estado,data(x.expiracao),x.reserva??'Não cadastrada']));
   }catch(e){out.textContent=e.message;}finally{b.disabled=false;}
 };
}
function consultarDnsIpam(id){
 const r=redeIpamAtual(id);if(!r)return;
 const ips=[...new Set([...r.rede.reservas.map(x=>x.endereco),...r.candidatos.map(x=>x.ip)])].slice(0,16);
 modal('DNS · '+r.rede.cidr,selecionarCampo('servidor','Servidor DNS cadastrado',estado.ativos.filter(a=>!a.passivo).map(a=>opt(a.id,a.nome+' · '+a.ip)).join(''))+
 campo('enderecos','IPs da rede (até 16, separados por vírgula)',ips.join(', '),'text','required')+
 '<p>Verifica PTR e retorno A/AAAA pelo resolvedor informado. Não cria ou exclui registros. Necessita Windows nesta versão.</p><button type="button" id="ipam-dns-executar" class="main">Consultar DNS</button><div id="ipam-dns-resultado"></div>');
 $('ipam-dns-executar').onclick=async()=>{
   const b=$('ipam-dns-executar'),out=$('ipam-dns-resultado'),f=$('form').elements;b.disabled=true;
   try{
     const d=await api('dns-ipam?id='+id,{servidor:f.servidor.value,enderecos:f.enderecos.value.split(',').map(s=>s.trim()).filter(Boolean)});
     out.innerHTML='<p>'+esc(d.servidor)+' · '+esc(data(d.instante))+'</p>'+tabelaHtml(['IP','PTR','A/AAAA','Situação'],d.resultados.map(x=>[x.ip,x.nomes.join(', '),x.enderecos.join(', '),x.estado]));
   }catch(e){out.textContent=e.message;}finally{b.disabled=false;}
 };
}

function estadoBackbone(n){return ({1:'Up',2:'Down',3:'Testing',4:'Unknown',5:'Dormant',6:'Not present',7:'Lower layer down'})[n]??'Sem dados';}
function avisosBackbone(r){return (r.avisos??[]).length?'<section class="cartao-engenharia"><h3>Limitações</h3><ul>'+r.avisos.map(a=>'<li>'+esc(a)+'</li>').join('')+'</ul></section>':'';}
function backboneMplsHtml(r){
 const seg=(x)=>[x.indice,x.interface,x.label,x.remocoes??(x.empilha==null?'—':x.empilha?'Sim':'Não'),x.nextHop,x.xc,x.linha];
 return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>Encaminhamento MPLS observado</h3><p>'+esc(data(r.instante))+' · Índices locais, não identificadores globais. Label desconhecido não é zero. Tabelas ausentes ou parciais não comprovam falta de redundância.</p></section>'+
 avisosBackbone(r)+
 tabelaEngenharia('Cross-connects',['XC','Entrada','Saída','Label recebido','Label de saída','Next hop','LSP ID','Operacional'],r.comutacoes.map(x=>[x.xc,x.entrada,x.saida,x.recepcao?.label,x.transmissao?.label,x.transmissao?.nextHop,x.lsp,estadoBackbone(x.operacional)]))+
 tabelaEngenharia('Segmentos de entrada',['Índice','ifIndex','Label','NPop','Next hop','XC','RowStatus'],r.entradas.map(seg))+
 tabelaEngenharia('Segmentos de saída',['Índice','ifIndex','Label','Empilha','Next hop','XC','RowStatus'],r.saidas.map(seg))+
 tabelaEngenharia('Túneis TE',['Índice MIB','Ingresso','Egresso','Nome','ifIndex','Caminho em uso','Proteção local','Mudanças','Operacional'],r.tuneis.map(x=>[x.indice,x.ingresso,x.egresso,x.nome,x.interface,x.caminhoEmUso,x.protecaoLocal==null?'—':x.protecaoLocal?'Em uso':'Não em uso',x.mudancas,estadoBackbone(x.operacional)]))+'</div>';
}

function consultarPrefixoBackbone(){
 if(!podeConsultarEngenharia())return;
 const id=sel;
 modal('Prefixo IPv4 observado no BGP',campo('prefixo','Endereço de rede / prefixo','','text','required maxlength="25"')+'<p>Consulta exata de um prefixo na BGP4-MIB. Não altera anúncios nem políticas.</p>',async v=>{
 const vez=++geracaoEngenharia,r=await api('backbone-bgp?id='+id,{prefixo:v.prefixo});
 if(aba==='backbone-bgp'&&sel===id&&vez===geracaoEngenharia){consultaEngenharia={modulo:aba,id,r};pintarEngenharia();}
 });
}
function bgpBackboneHtml(r){
 return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>'+esc(r.prefixo)+'</h3><p>'+esc(data(r.instante))+' · BGP4-MIB / IPv4 unicast. Não equivale a uma leitura MP-BGP VPNv4.</p></section>'+avisosBackbone(r)+
 tabelaEngenharia('Rotas observadas',['Peer','AS remoto','Sessão','Next hop','Local Pref','Pref calculada','MED','Best','AS_PATH bruto'],r.rotas.map(x=>[x.peer,x.asRemoto,({1:'Idle',2:'Connect',3:'Active',4:'OpenSent',5:'OpenConfirm',6:'Established'})[x.estadoPeer]??'—',x.nextHop,x.localPref,x.localPrefCalculada,x.med,x.melhor==null?'—':x.melhor?'Sim':'Não',x.asPathHex]))+
 r.rotas.map(x=>'<section class="cartao-engenharia"><h3>'+esc(x.peer)+' → '+esc(x.nextHop??'Desconhecido')+'</h3><p>Ativos cadastrados com IP coincidente: '+esc(x.destinosCandidatos.map(nome).join(', ')||'Nenhum')+'</p></section>'+
 tabelaEngenharia('Adjacências OSPF coincidentes',['Endereço','Router ID','Estado MIB'],x.adjacencias.map(a=>[a.endereco,a.routerId,a.estado]))+
 tabelaEngenharia('Segmentos MPLS coincidentes',['Índice','ifIndex','Label','Next hop','XC'],x.segmentosCandidatos.map(a=>[a.indice,a.interface,a.label,a.nextHop,a.xc]))).join('')+'</div>';
}
function vrfsBackboneHtml(r){
 return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>Instâncias L3VPN observadas</h3><p>'+esc(data(r.instante))+' · RD e RT como retornados pelo agente. Não demonstra importação efetiva de prefixos.</p></section>'+avisosBackbone(r)+
 tabelaEngenharia('VRFs',['Nome','RD','Descrição','Estado','Ativas','Associadas','Limite de rotas'],r.vrfs.map(x=>[x.nome,x.rd,x.descricao,estadoBackbone(x.operacional),x.interfacesAtivas,x.interfacesAssociadas,x.maxRotas]))+
 tabelaEngenharia('Route targets',['VRF','Índice','Tipo','Valor','RowStatus'],r.vrfs.flatMap(x=>x.targets.map(t=>[x.nome,t.indice,t.tipo,t.valor,t.linha])))+'</div>';
}

function calcularBackbone(){
 if(!podeConsultarEngenharia())return;
 const id=sel,redes=[...new Set(estado.enlaces.filter(e=>e.camada==='MPLS'&&e.engenharia).map(e=>e.engenharia.rede))];
 if(!redes.length){aviso('Cadastre enlaces de camada MPLS em Impacto e rotas.');return;}
 modal('Contingência de prefixo BGP',selecionarCampo('rede','Rede MPLS',opcoes(redes))+
 campo('prefixo','Prefixo IPv4 CIDR','','text','required maxlength="25"')+
 num('demandaMbps','Tráfego adicional a transferir (Mbps)',100,'required min="0.001" max="100000000"')+
 selecionarCampo('falha','Enlace ou suporte a retirar',opt('','Nenhum')+estado.enlaces.filter(e=>e.engenharia).map(e=>opt(e.id,(e.circuito||e.camada)+' · '+nome(e.a)+' → '+nome(e.b))).join(''))+
 selecionarCampo('queda','Ou equipamento / ponto a retirar',opt('','Nenhum')+ativos.map(a=>opt(a.id,a.nome)).join(''))+
 '<p>Simula a retirada de um recurso ou usa o estado atual. Não executa comandos BGP, MPLS nem NETCONF.</p>',async v=>{
 const vez=++geracaoEngenharia,r=await api('contingencia-backbone?id='+id,{...v,falha:v.falha||null,queda:v.queda||null});
 if(aba==='contingencia-backbone'&&sel===id&&vez===geracaoEngenharia){consultaEngenharia={modulo:aba,id,r};ferramentasEngenharia();pintarEngenharia();}
 });
}
function contingenciaBackboneHtml(r){
 const caminho=x=>x?x.pontos.map(nome).join(' → ')+' · custo '+x.custo:'Não demonstrado';
 return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>'+esc(r.pedido.prefixo)+' · '+esc(r.pedido.rede)+'</h3><div class="dados">'+dado('Demanda incremental',r.pedido.demandaMbps+' Mbps')+dado('Coleta',data(r.instante))+'</div><p>'+esc(r.nota)+'</p></section>'+(r.planoPreparado?'<section class="cartao-engenharia"><h3>Plano temporário preparado</h3><p>'+esc(r.planoPreparado.id)+' · '+esc(r.planoPreparado.endereco)+' · expira em '+esc(data(r.planoPreparado.expiraUtc))+'. Abra o NCM do mesmo equipamento no aplicativo Windows e selecione o plano.</p></section>':'')+avisosBackbone(r)+
 (r.planos.length?r.planos.map(p=>'<section class="cartao-engenharia"><h3>'+esc(p.rota.peer)+' → '+esc(p.rota.nextHop??'—')+'</h3><div class="dados">'+dado('Resultado',p.situacao)+dado('Best BGP',p.rota.melhor==null?'—':p.rota.melhor?'Sim':'Não')+dado('Capacidade conservadora',p.capacidadeLivreConservadora==null?'Sem dados':numero(p.capacidadeLivreConservadora)+' Mbps')+'</div><p>'+esc((p.observacoes??[]).join(' · '))+'</p>'+
 tabelaHtml(['Caminho','Topologia calculada'],[['Referência',caminho(p.referencia)],['Após falha',caminho(p.restante)],['Com capacidade calculada',caminho(p.capacidade)],['Disjunto cadastrado',caminho(p.redundante)]])+
 '<p>Grupos de risco: '+esc(p.riscos.join(', ')||'Sem evidência')+'</p></section>').join(''):'<div class="vazio">Nenhuma rota BGP exposta para este prefixo.</div>')+'</div>';
}

function simularBackbone(){
 if(!podeConsultarEngenharia())return;
 const id=sel,redes=[...new Set(estado.enlaces.filter(e=>e.camada==='MPLS'&&e.engenharia).map(e=>e.engenharia.rede))];
 if(!redes.length){aviso('Cadastre enlaces MPLS em Impacto e rotas.');return;}
 modal('Simulação N-1/N-2 por prefixo',selecionarCampo('rede','Rede MPLS',opcoes(redes))+campo('prefixo','Prefixo IPv4 CIDR','','text','required maxlength="25"')+
 num('demandaMbps','Demanda incremental (Mbps)',100,'min="0.001" max="100000000" required')+
 selecionarCampo('tipo','Unidade de falha',opt('pop','POP cadastrado')+opt('equipamento','Equipamento / ponto')+opt('enlace','Enlace / suporte')+opt('risco','Grupo SRLG'))+
 selecionarCampo('ordem','Ordem',opt('1','N-1')+opt('2','N-1 e N-2'))+
 '<p>Consulta o prefixo uma vez; analisa falhas hipotéticas sobre o mesmo retrato de telemetria e topologia. Não confirma reconvergência futura.</p>',async v=>{
 const vez=++geracaoEngenharia,r=await api('simulador-backbone?id='+id,{...v,ordem:Number(v.ordem)});
 if(aba==='simulador-backbone'&&sel===id&&vez===geracaoEngenharia){consultaEngenharia={modulo:aba,id,r};pintarEngenharia();}
 });
}
function simuladorBackboneHtml(r){
 return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>'+esc(r.pedido.prefixo)+' · '+esc(r.pedido.rede)+'</h3><div class="dados">'+dado('Base atual',r.referencia.resultado)+dado('Cenários',r.cenarios.length)+dado('Unidades',r.unidades)+dado('Pontos sem POP',r.semPop)+dado('Recursos sem SRLG',r.semGrupo)+'</div><p>Falhas hipotéticas; não simulador de protocolo. Capacidade calculada não confirma FIB ou política BGP.</p></section>'+avisosBackbone(r)+
 tabelaEngenharia('Impacto por cenário',['Ordem','Falhas','Resultado','Rotas com caminho','Rotas com capacidade','Peer candidato','Next hop','Livre (Mbps)','Caminho'],r.cenarios.map(x=>['N-'+x.ordem,x.falhas.join(' + '),x.resultado,x.rotasComCaminho,x.rotasComCapacidade,x.peer,x.nextHop,x.livreMbps,x.caminho.map(nome).join(' → ')]))+'</div>';
}

function avaliarOpticaPreventiva(){
 const id=sel,canais=(estado.canaisOpticos??[]).filter(c=>c.alvo===id);
 if(!canais.length){aviso('Cadastre canais e sensores em NMS óptico.');return;}
 const redes=[...new Set(estado.enlaces.filter(e=>e.camada==='MPLS'&&e.engenharia).map(e=>e.engenharia.rede))];
 modal('Análise de risco óptico',selecionarCampo('canal','Canal monitorado',canais.map(c=>opt(c.id,c.nome+' · '+c.circuito)).join(''))+
 selecionarCampo('roteador','Roteador de origem BGP (opcional)',opt('','Somente analisar risco')+ativos.filter(a=>a.snmp&&!a.passivo).map(a=>opt(a.id,a.nome)).join(''))+
 selecionarCampo('rede','Rede MPLS',opt('','Sem rede')+opcoes(redes))+campo('prefixo','Prefixo IPv4 CIDR','','text','maxlength="25"')+
 num('demandaMbps','Demanda incremental (Mbps)',100,'min="0.001" max="100000000"')+
 '<p>São necessárias pelo menos três violações consecutivas de limite configurado e leitura recente. Somente simula contingência após confirmação; não altera equipamentos.</p>',async v=>{
 const vez=++geracaoEngenharia,r=await api('optica-preventiva?id='+id,{canal:v.canal,roteador:v.roteador||null,rede:v.rede||null,prefixo:v.prefixo||null,demandaMbps:v.demandaMbps});
 if(aba==='optica-preventiva'&&sel===id&&vez===geracaoEngenharia){consultaEngenharia={modulo:aba,id,r};pintarEngenharia();}
 });
}
function opticaPreventivaHtml(r){
 const a=r.risco;
 return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>'+esc(a.nome)+' · '+esc(a.circuito)+'</h3><div class="dados">'+dado('Situação',a.situacao)+dado('Suportes relacionados',a.recursos.length)+dado('Enlaces MPLS dependentes',a.enlacesMpls.length)+'</div><p>'+esc(r.motivo)+'</p></section>'+
 tabelaEngenharia('Evidências ópticas',['Sensor','Tipo','Valor','Unidade','Limite','Direção','Amostras consecutivas','Status'],a.evidencias.map(x=>[x.nome,x.tipo,x.valor,x.unidade,x.limite,x.direcao,x.amostras,x.situacao]))+
 tabelaEngenharia('Enlaces administrativamente vinculados',['Identificador','Camada','Circuito','Extremos'],[...a.recursos,...a.enlacesMpls].map(id=>{const e=estado.enlaces.find(x=>x.id===id);return [id,e?.camada,e?.circuito,e?nome(e.a)+' → '+nome(e.b):'—'];}))+'</div>'+(r.plano?contingenciaBackboneHtml(r.plano):'');
}

function prepararBackbone(){
 const id=sel,r=consultaEngenharia?.id===id&&consultaEngenharia.modulo==='contingencia-backbone'?consultaEngenharia.r:null;
 const candidatos=(r?.planos??[]).filter(p=>p.capacidade&&p.situacao==='Candidato com capacidade calculada');
 if(!candidatos.length){aviso('Nenhum candidato com capacidade demonstrada.');return;}
 modal('Preparar mudança assistida',selecionarCampo('peer','Peer observado',candidatos.map(p=>opt(p.rota.peer,p.rota.peer+' → '+p.rota.nextHop)).join(''))+
 campo('justificativa','Justificativa operacional','','text','required minlength="12" maxlength="500"')+
 '<p>O servidor recolhe o prefixo e recalcula capacidade. Plano vinculado ao operador e roteador, válido por 10 minutos. Não gera XML nem altera configuração; revise a política no NCM Windows.</p>',async v=>{
 const plano=await api('preparar-backbone?id='+id,{pedido:r.pedido,peer:v.peer,justificativa:v.justificativa});
 if(aba==='contingencia-backbone'&&sel===id&&consultaEngenharia?.r===r){r.planoPreparado=plano;pintarEngenharia();}
 });
}

function selecionarPainelBackbone(){
 const id=sel,redes=[...new Set(estado.enlaces.filter(e=>e.camada==='MPLS'&&e.engenharia).map(e=>e.engenharia.rede))];
 if(!redes.length){aviso('Cadastre enlaces MPLS em Impacto e rotas.');return;}
 modal('Painel do backbone',selecionarCampo('rede','Rede MPLS',opcoes(redes))+
 '<p>Atualiza estados de capacidade e suporte. As consultas MPLS/BGP recentes são mantidas somente durante a execução do NOC.</p>',async v=>{
 const vez=++geracaoEngenharia,r=await api('painel-backbone',{rede:v.rede});
 if(aba==='painel-backbone'&&sel===id&&vez===geracaoEngenharia){consultaEngenharia={modulo:aba,id,r};pintarEngenharia();}
 });
}
function painelBackboneHtml(r){
 const t=r.totais,cor=x=>({'Indisponível ou crítico':'#ed7777','Risco compartilhado':'#e6b86b','Sem margem livre':'#e6b86b','Sem capacidade demonstrada':'#82918b','Margem medida':'#35d6a0'})[x]||'#82918b';
 const nodes=r.equipamentos,lista=r.linhas;
 let grafo='<p>Rede extensa: consulte a tabela e a topologia integrada para navegar nos enlaces.</p>';
 if(nodes.length<=24){
 const w=960,h=540,pos=new Map(nodes.map((n,i)=>{const a=2*Math.PI*i/Math.max(1,nodes.length)-Math.PI/2;return [n.id,{x:w/2+(w/2-125)*Math.cos(a),y:h/2+(h/2-46)*Math.sin(a)}];}));
 grafo='<div class="grafo-integrado"><svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 '+w+' '+h+'" role="img" aria-label="Grafo lógico de enlaces MPLS cadastrados">'+
 lista.map(e=>{const a=pos.get(e.a),b=pos.get(e.b);return a&&b?'<line x1="'+a.x+'" y1="'+a.y+'" x2="'+b.x+'" y2="'+b.y+'" stroke="'+cor(e.estado)+'" stroke-width="3" opacity=".82"><title>'+esc(e.circuito+' · '+e.estado)+'</title></line>':'';}).join('')+
 nodes.map(n=>{const p=pos.get(n.id);return '<g><rect x="'+(p.x-65)+'" y="'+(p.y-20)+'" width="130" height="40" rx="6" fill="#14201d" stroke="'+(n.mplsRecente?'#35d6a0':'#82918b')+'"/><text x="'+p.x+'" y="'+(p.y-2)+'" text-anchor="middle" font-size="12" fill="#e4f0ea">'+esc(n.nome.slice(0,18))+'</text><text x="'+p.x+'" y="'+(p.y+12)+'" text-anchor="middle" font-size="9" fill="#a8b9ae">'+esc((n.pop||'Sem POP').slice(0,24))+'</text></g>';}).join('')+'</svg></div>';
 }
 return '<div class="engenharia-painel"><section class="cartao-engenharia"><h3>'+esc(r.rede)+' · visão do backbone</h3><p>'+esc(data(r.instante))+' · Estados de capacidade e suporte; caminhos representam cadastro lógico, não LFIB confirmada.</p></section>'+
 '<div class="chassi-modulos">'+[['Enlaces MPLS',t.enlaces],['Indisponíveis / críticos',t.criticos],['Risco compartilhado',t.risco],['Sem margem',t.semMargem],['Capacidade desconhecida',t.semCapacidade],['Suporte incompleto',t.suporteIncompleto],['LSRs consultados ≤ 5 min',t.mplsRecentes],['Prefixos BGP ≤ 5 min',t.bgpRecentes]].map(x=>'<div class="chassi-modulo">'+dado(x[0],x[1])+'</div>').join('')+'</div>'+
 '<section class="cartao-engenharia"><h3>Topologia lógica cadastrada</h3>'+grafo+'<p>Verde: margem medida · amarelo: risco/sem margem · vermelho: crítico · cinza: capacidade desconhecida.</p></section>'+
 tabelaEngenharia('Capacidade por enlace',['Circuito','A','B','Custo','Nominal Mbps','Livre Mbps','Estado','Suportes','Grupos SRLG'],lista.map(x=>[x.circuito,nome(x.a),nome(x.b),x.custo,x.nominalMbps,x.livreMbps??'Sem dados',x.estado,x.suportes.length,x.grupos.join(' · ')]))+
 tabelaEngenharia('Últimas consultas MPLS',['Equipamento','Coleta','Atualidade','Entradas','Saídas','XC','Túneis up','Túneis indisponíveis','Avisos'],nodes.map(n=>[n.nome,n.mpls?data(n.mpls.instante):'Não consultado',n.mplsRecente?'Recente':n.mpls?'Antiga':'Sem dados',n.mpls?.entradas,n.mpls?.saidas,n.mpls?.xc,n.mpls?.tuneisOperantes,n.mpls?.tuneisInoperantes,(n.mpls?.avisos??[]).join(' · ')]))+
 tabelaEngenharia('Último prefixo BGP por equipamento',['Equipamento','Prefixo','Coleta','Atualidade','Rotas','Best','Established','Next-hops únicos','Avisos'],nodes.map(n=>[n.nome,n.bgp?.prefixo,n.bgp?data(n.bgp.instante):'Não consultado',n.bgpRecente?'Recente':n.bgp?'Antiga':'Sem dados',n.bgp?.rotas,n.bgp?.best,n.bgp?.established,n.bgp?.nextHopsUnicos,(n.bgp?.avisos??[]).join(' · ')]))+
 tabelaEngenharia('SRLG',['Grupo','Enlaces envolvidos','Risco atual'],r.riscos.map(x=>[x.grupo,x.enlaces.length,x.emRisco?'Sim':'Sem evidência de risco atual']))+
 tabelaEngenharia('Canais ópticos vinculados',['Canal','Equipamento','Circuito','Frequência MHz'],r.canais.map(x=>[x.nome,nome(x.alvo),x.circuito,x.frequenciaMHz]))+'</div>';
}
