'use strict';
const cacheGraficos=new Map();
let giroPainel=null, sequenciaPainel=0, arrastoPainel=null;
function pararGiro(){
  clearInterval(giroPainel);
  giroPainel=null;
  sequenciaPainel++;
}
function atualPainel(){return estado.paineis.find(x=>x.id===$('painelEscolha')?.value)||estado.paineis[0];}
function barraPaineis(){
  const lista=estado.paineis;
  $('ferramentas').innerHTML='<h2>Painéis</h2>'+selecionarNoc('painelEscolha','Exibir',lista.map(p=>opt(p.id,p.nome,preferencia('painelEscolha'))).join(''))+
    botao('Novo painel','novo-painel','','main')+(lista.length?botao('Editar','editar-painel')+botao('Excluir','excluir-painel','','link perigo')+
    botao('Modo TV','tv')+botao(giroPainel?'Parar rotação':'Girar a cada 30 s','girar-paineis'):'');
  $('painelEscolha').onchange=()=>{guardar('painelEscolha');pintarPaineis();};
}
function configurarPainel(item){
  const escolhidos=item?.sensores||[];
  modal(item?'Editar painel':'Novo painel',campo('nome','Nome do painel',item?.nome,'text','required')+
    selecionarCampo('horas','Período do gráfico',[1,6,24,168,720].map(n=>opt(n,n<24?n+' h':n/24+' dias',item?.horas??24)).join(''))+
    selecionarCampo('colunas','Colunas',[1,2,3,4,5,6].map(n=>opt(n,n,item?.colunas??3)).join(''))+
    '<label class="descobrir"><input id="mostrarGrafico" type="checkbox" '+(item?.mostrarGrafico===false?'':'checked')+'> Exibir gráficos</label>'+
    '<fieldset class="isp-lote larga"><legend>Escolha até 24 sensores</legend>'+
    [...estado.sensores].sort((a,b)=>Number(escolhidos.includes(b.s.id))-Number(escolhidos.includes(a.s.id))).map(x=>
      '<label><input type="checkbox" data-escolha="'+esc(x.s.id)+'" '+(escolhidos.includes(x.s.id)?'checked':'')+'> '+
      esc(nome(x.s.alvo)+' · '+x.s.rotulo+' · '+x.s.tipo)+'</label>').join('')+'</fieldset>',async v=>{
      const ids=[...$('form').querySelectorAll('[data-escolha]:checked')].map(n=>n.dataset.escolha);
      if(!ids.length||ids.length>24)throw Error('Escolha de 1 a 24 sensores.');
      const sensores=[...escolhidos.filter(id=>ids.includes(id)),...ids.filter(id=>!escolhidos.includes(id))];
      await api('painel'+(item?'?id='+item.id:''),{nome:v.nome,sensores,colunas:+v.colunas,horas:+v.horas,mostrarGrafico:$('mostrarGrafico').checked});
      pararGiro();
    });
}
function desenharAmostras(x,itens,horas){
  const agora=Date.now(), inicio=agora-horas*3600000;
  const serie=itens.filter(i=>Number.isFinite(i.valor)&&Date.parse(i.coletadoEmUtc)>=inicio&&Date.parse(i.coletadoEmUtc)<=agora+10000)
    .sort((a,b)=>Date.parse(a.coletadoEmUtc)-Date.parse(b.coletadoEmUtc));
  if(serie.length<2)return '<small>Aguardando histórico</small>';
  const valores=serie.map(i=>i.valor), min=Math.min(...valores), max=Math.max(...valores);
  const intervalo=(x.regra?.intervalo||x.s.intervalo)*2500;
  const t0=Date.parse(serie[0].coletadoEmUtc),t1=Date.parse(serie.at(-1).coletadoEmUtc);
  const linha=serie.map((a,i)=>{
    const t=Date.parse(a.coletadoEmUtc), px=2+296*(t-t0)/(t1-t0||1),py=max===min?39:74-70*(a.valor-min)/(max-min);
    return (!i||t-Date.parse(serie[i-1].coletadoEmUtc)>intervalo?'M':'L')+px.toFixed(2)+' '+py.toFixed(2);
  }).join(' ');
  const mediana=lista=>{const ordenados=[...lista].sort((a,b)=>a-b);return (ordenados[Math.floor((lista.length-1)/2)]+ordenados[Math.floor(lista.length/2)])/2;};
  let aviso='';
  if(valores.length>=25&&x.valor!=null&&agora-t1<intervalo){
    const base=valores.slice(-121,-1), centro=mediana(base), desvio=mediana(base.map(v=>Math.abs(v-centro)));
    if(desvio>0 && Math.abs(valores.at(-1)-centro)>4.5*1.4826*desvio)
      aviso='<b class="yellow">Fora do padrão recente · mediana '+numero(centro)+'</b>';
  }
  return '<svg viewBox="0 0 300 78" role="img" aria-label="Histórico de leituras"><path d="'+linha+
    '" stroke="#57e6cd" stroke-width="2" fill="none"/></svg><small>'+serie.length+' leituras · mín. '+numero(min)+' · máx. '+numero(max)+
    '</small><small>'+esc(data(serie[0].coletadoEmUtc))+' – '+esc(data(serie.at(-1).coletadoEmUtc))+'</small>'+aviso;
}
async function carregarGraficos(p,seq){
  const fila=[...p.sensores];
  async function operario(){
    while(fila.length && seq===sequenciaPainel && aba==='paineis'){
      const id=fila.shift(),x=sensor(id);
      if(!x)continue;
      let entrada=cacheGraficos.get(id);
      if(!entrada||Date.now()-entrada.quando>60000){
        if(!entrada?.pendente){
          const pendente=api('v1/sensores/'+id+'/leituras?limite=500').then(r=>{
            if(cacheGraficos.size>128)cacheGraficos.delete(cacheGraficos.keys().next().value);
            cacheGraficos.set(id,{itens:r.itens,quando:Date.now()});
          }).catch(()=>cacheGraficos.set(id,{falha:true,quando:Date.now()}));
          entrada={pendente,quando:0};
          cacheGraficos.set(id,entrada);
        }
        await entrada.pendente;
        entrada=cacheGraficos.get(id);
      }
      const el=$('serie-'+id);
      if(seq===sequenciaPainel&&el&&aba==='paineis')el.innerHTML=entrada?.itens?desenharAmostras(x,entrada.itens,p.horas):'<small>Histórico indisponível</small>';
    }
  }
  await Promise.all([operario(),operario(),operario()]);
}
async function moverCartao(id,destino){
  const p=atualPainel(), sensores=[...p.sensores],i=sensores.indexOf(id);
  if(i<0 || destino<0 || destino>=sensores.length || destino===i)return;
  sensores.splice(destino,0,sensores.splice(i,1)[0]);
  await api('painel?id='+p.id,{...p,sensores});
  await atualizar();
}
function pintarPaineis(){
  if(arrastoPainel)return;
  const seq=++sequenciaPainel;
  const assinatura=JSON.stringify(estado.paineis.map(p=>[p.id,p.nome]));
  if($('ferramentas').dataset.paineis!==assinatura||!$('painelEscolha')){
    barraPaineis();
    $('ferramentas').dataset.paineis=assinatura;
  }
  const p=atualPainel(),corpo=$('conteudo');
  if(!p){corpo.innerHTML=avisoNoc('Crie um painel com os sensores do inventário.');return;}
  const topo=corpo.scrollTop;
  corpo.innerHTML='<div class="grade-noc wall" style="--colunas:'+p.colunas+'">'+p.sensores.map(id=>{
    const x=sensor(id);
    if(!x)return '';
    return '<section tabindex="0" draggable="true" data-cartao="'+esc(id)+'"><div class="linha"><small>'+esc(nome(x.s.alvo))+'</small>'+
      nivel(x.estado)+'</div><b>'+esc(x.s.rotulo)+'</b><strong>'+esc(leitura(x))+'</strong>'+
      (p.mostrarGrafico?'<div id="serie-'+esc(id)+'"><small>Consultando histórico…</small></div>':'')+
      '<div class="linha"><small>'+esc(data(x.instante))+'</small>'+botao('Histórico','historico',id,'link')+'</div></section>';
  }).join('')+'</div><p class="nota-noc">Arraste os cartões ou use as setas. Gráficos com até 500 leituras recentes. O aviso de desvio é indicativo e não gera incidente.</p>';
  corpo.scrollTop=topo;
  for(const n of corpo.querySelectorAll('[data-cartao]')){
    const id=n.dataset.cartao;
    n.ondragstart=e=>{arrastoPainel=id;e.dataTransfer.setData('text/plain',id);};
    n.ondragend=()=>{arrastoPainel=null;};
    n.ondragover=e=>e.preventDefault();
    n.ondrop=e=>{e.preventDefault();const origem=arrastoPainel;arrastoPainel=null;if(origem)moverCartao(origem,p.sensores.indexOf(id)).catch(e=>aviso(e.message));};
    n.onkeydown=e=>{if(e.key==='ArrowLeft'||e.key==='ArrowRight'){e.preventDefault();moverCartao(id,p.sensores.indexOf(id)+(e.key==='ArrowLeft'?-1:1)).catch(e=>aviso(e.message));}};
  }
  if(p.mostrarGrafico)carregarGraficos(p,seq).catch(e=>aviso(e.message));
}
function giroDePaineis(){
  if(giroPainel)pararGiro();
  else giroPainel=setInterval(()=>{
    if(aba!=='paineis')return pararGiro();
    if(document.hidden||$('janela').open||arrastoPainel)return;
    const seletor=$('painelEscolha');
    if(!seletor?.options.length)return;
    seletor.selectedIndex=(seletor.selectedIndex+1)%seletor.options.length;
    seletor.onchange();
  },30000);
  barraPaineis();
}
