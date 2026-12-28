'use strict';
const el=id=>document.getElementById(id), lista=el('itens');
let chave='', eu=null, geracao=0, controle=new AbortController(), federacao=false;
const estados=['Aberto','Reconhecido','Em atendimento','Resolvido','Encerrado'];
const data=s=>new Date(s).toLocaleString('pt-BR');
function fechar(){
  ++geracao;controle.abort();controle=new AbortController();
  eu=null;chave=el('token').value='';lista.replaceChildren();
  el('titulo').textContent=el('aviso').textContent='';
  el('login').hidden=false; el('area').hidden=el('sair').hidden=true;
}
async function executar(fn){
  const n=geracao;
  try{await fn();}catch(e){if(n===geracao) el('aviso').textContent=e.message;}
}
async function api(caminho,corpo){
  const headers={'X-NGS-Portal':'1'};
  if(chave)headers.Authorization='Bearer '+chave;
  if(corpo)headers['Content-Type']='application/json';
  const r=await fetch('/v1/'+caminho,{headers,signal:controle.signal,cache:'no-store',redirect:'error',
    method:corpo?'POST':'GET',body:corpo?JSON.stringify(corpo):undefined});
  if(r.status===401){fechar();el('aviso').textContent='Sessão ou chave inválida ou expirada.';throw Error('Sessão expirada.');}
  if(!r.ok) throw Error(({401:'Chave inválida ou expirada.',403:'Acesso negado.',409:'O item mudou. Atualize a lista.'})[r.status]||'Falha na operação · '+r.status);
  return r.status===204?null:r.json();
}
function criar(p,t,s=''){const x=document.createElement(t);x.textContent=s;p.append(x);return x;}
function acao(p,s,fn){const b=criar(p,'button',s);b.onclick=()=>executar(async()=>{b.disabled=true;try{await fn();}finally{b.disabled=false;}});}
function pagina(s){lista.replaceChildren();el('titulo').textContent=s;el('aviso').textContent=eu.id+' · '+eu.perfil;}
async function sondas(){
  const dados=await api('sondas');pagina('Últimas leituras');
  if(!dados.length) criar(lista,'p','Nenhuma sonda cadastrada.');
  for(const c of dados){
    const a=criar(lista,'article'), atual=Date.now()-Date.parse(c.instante)<=c.intervalo*3000;
    criar(a,'h3',c.pop+' · '+c.no);criar(a,'p',(atual?'':'Sem atualização · ')+data(c.instante));
    if(!eu.sensor)acao(a,'SLA de 7 dias',()=>sla(c.pop));
    for(const l of c.leituras){
      const linha=criar(a,'div');
      criar(linha,'p',l.id+' · '+l.estado+' · '+(l.valor??'—')+' '+l.unidade);
      acao(linha,'Histórico',()=>serie(c.pop,l.id,6));
      if(eu.perfil==='administracao') acao(linha,'Política',()=>politica(c.pop,l.id));
    }
  }
}
async function sla(pop){
  const itens=await api('sla?dias=7&pop='+encodeURIComponent(pop));pagina('Disponibilidade · '+pop);
  for(const x of itens) criar(lista,'article',x.id+' · '+(x.disponibilidade?.toFixed(2)??'—')+'% · cobertura '+x.cobertura.toFixed(2)+'%');
}
async function politica(pop,sensor){
  const p=(await api('politicas?pop='+encodeURIComponent(pop))).find(i=>i.sensor===sensor)||{pop,sensor};
  pagina(pop+' / '+sensor);
  const campos={};
  for (const [k,s] of Object.entries({minimo:'Mínimo',maximo:'Máximo',equipe:'Equipe',atraso:'Atraso em segundos',repetir:'Repetir após segundos',escalar:'Escalar após segundos',variacaoMaxima:'Variação máxima',somaMaxima:'Soma máxima',janelaSegundos:'Janela em segundos'})){
    const l=criar(lista,'label',s), i=campos[k]=criar(l,'input');i.type=k==='equipe'?'text':'number';i.step='any';i.value=p[k]??(k==='janelaSegundos'?3600:'');
  }
  criar(lista,'p',p.pausaAte?'Pausa configurada até '+data(p.pausaAte):'Sem pausa temporária');
  acao(lista,'Salvar',async()=>{
    const nova={...p};
    for(const [k,i] of Object.entries(campos)){
      if(!i.checkValidity())throw Error('Revise os valores.');
      nova[k]=i.type==='text'?i.value.trim():i.value===''?(['minimo','maximo','variacaoMaxima','somaMaxima'].includes(k)?null:0):Number(i.value);
    }
    await api('politicas',nova);await sondas();
  });
  for(const min of [30,0])acao(lista,min?'Pausar 30 min':'Remover pausa',async()=>{
    await api('politicas',{...p,pausaAte:min?new Date(Date.now()+min*60000).toISOString():null});await sondas();
  });
}
async function incidentes(){
  const dados=await api('incidentes');pagina('Incidentes');
  if(!dados.length)criar(lista,'p','Sem incidentes.');
  for(const x of dados){
    const a=criar(lista,'article');
    criar(a,'h3',x.titulo);criar(a,'p',estados[x.estado]+' · '+data(x.atualizadoEmUtc));
    criar(a,'p',x.descricao);
    const h=criar(a,'details');criar(h,'summary','Histórico');
    for(const s of x.historico)criar(h,'p',data(s.emUtc)+' · '+s.ator+' · '+s.acao+' '+(s.observacao??''));
    if(eu.perfil==='leitura'||x.estado===4)continue;
    const obs=criar(a,'input');obs.placeholder='Observação obrigatória';obs.maxLength=500;
    for (const estado of [[1,2],[2,3],[3],[4,0],[]][x.estado])acao(a,estados[estado],async()=>{
      if(!obs.value.trim())throw Error('Registre uma observação.');
      await api('incidentes',{id:x.id,versao:x.versao,estado,observacao:obs.value.trim()});await incidentes();
    });
  }
}
async function auditoria(){
  const dados=await api('auditoria');pagina('Últimas solicitações de alteração');
  for(const x of dados)criar(lista,'article',data(x.instante)+' · '+x.operador+' · '+x.origem+' · '+x.acao+' · '+x.alvo);
}
async function entrar(){
  eu=await api('eu');
  el('area').hidden=el('sair').hidden=false;el('login').hidden=true;
  el('auditoria').hidden=eu.perfil!=='administracao'||!!eu.pop;el('incidentes').hidden=!!eu.pop;el('nos').hidden=!!eu.sensor;await sondas();
}
async function oauth(acao,post=false){
  const r=await fetch('/oauth/'+acao,{method:post?'POST':'GET',headers:{'X-NGS-Portal':'1'},credentials:'same-origin',cache:'no-store',redirect:'error'});
  if(!r.ok)throw Error('Identidade federada indisponível · '+r.status);
  return r.status===204?null:r.json();
}
el('login').onsubmit=e=>{e.preventDefault();executar(async()=>{
  chave=el('token').value.trim();el('token').value='';await entrar();
});};
el('federar').onclick=()=>executar(async()=>{
  const botao=el('federar');botao.disabled=true;
  try{const r=await oauth('iniciar',true);location.assign(r.url);}
  finally{botao.disabled=false;}
});
el('sair').onclick=async()=>{
  fechar();
  if(federacao)try{await oauth('sair',true);}catch{el('aviso').textContent='Painel fechado. Não foi possível encerrar a sessão remota; ela expira automaticamente.';}
};
(async()=>{
  const erro=new URLSearchParams(location.search).get('federada')==='erro';
  if(erro){history.replaceState(null,'','/');el('aviso').textContent='Login federado recusado ou expirado.';}
  try{
    const estado=await oauth('estado');federacao=true;el('federar').hidden=false;
    if(estado.conectado&&!erro)await executar(entrar);
  }catch{}
})();
async function nos(){
  const dados=await api('nos');pagina('Nós de coleta');
  const totais=new Map();
  for(const x of dados)totais.set(x.pop,(totais.get(x.pop)||0)+Number(x.atual&&x.titular));
  for(const [pop,n] of totais)if(n!==1)criar(lista,'p',pop+' · '+n+' titulares recentes. Confira a eleição e os intervalos.');
  for(const x of dados){
    const a=criar(lista,'article');a.className=x.atual?'ok':'critico';
    criar(a,'h3',x.pop+' · '+x.no+' · '+(!x.atual?'Sem contato':x.titular?'Titular':'Reserva'));
    criar(a,'p',x.sensores+' sensores · '+x.pendencias+' ciclos pendentes · '+x.versao);
    criar(a,'small',data(x.instante));
    criar(a,'p','Plano '+x.estadoPlano+' · revisão aplicada '+x.revisaoAplicada+' / '+x.revisaoDisponivel);
    if(eu.perfil==='administracao'&&!eu.sensor&&x.pop!=='local')acao(a,'Plano distribuído',()=>configurarPlano(x.pop));
  }
}
for(const fn of [nos,sondas,incidentes,auditoria])el(fn.name).onclick=()=>executar(fn);
addEventListener('pagehide',fechar);
async function serie(pop,sensor,horas){
  const dados=await api('serie?'+new URLSearchParams({pop,sensor,horas}));
  pagina(pop+' · '+sensor);
  for(const h of [1,6,24])acao(lista,h+' h',()=>serie(pop,sensor,h));
  if(!dados.length){criar(lista,'p','Sem medições no período.');return;}
  acao(lista,'Baixar JSON',()=>{
    const a=document.createElement('a');
    a.href=URL.createObjectURL(new Blob([JSON.stringify({pop,sensor,horas,dados})],{type:'application/json'}));
    a.download=pop+'-'+sensor+'-'+horas+'h.json';a.click();
    setTimeout(()=>URL.revokeObjectURL(a.href),10000);
  });
  const bons=dados.filter(x=>Number.isFinite(x.valor));
  if(bons.length){
    const u=bons.at(-1).unidade;
    const valores=bons.filter(x=>x.unidade===u).map(x=>x.valor).sort((a,b)=>a-b);
    const min=valores[0],max=valores.at(-1),p95=valores[Math.ceil(.95*valores.length)-1];
    const fmt=x=>x.toLocaleString('pt-BR',{maximumFractionDigits:4});
    criar(lista,'p',valores.length+' medições em '+(u||'unidades')+' · mín. '+fmt(min)+' · P95 '+fmt(p95)+' · máx. '+fmt(max));
    const grafico=criar(lista,'canvas');grafico.width=960;grafico.height=320;
    grafico.setAttribute('aria-label','Série no período de '+horas+' horas. Pontos vermelhos indicam estado crítico.');
    const ctx=grafico.getContext('2d');
    const fim=Math.max(Date.now(),Date.parse(dados.at(-1).instante)),dur=horas*3600000;
    ctx.strokeStyle='#2f526a';ctx.lineWidth=1;
    for(let j=0;j<5;j++){
      ctx.beginPath();ctx.moveTo(12,18+j*63);ctx.lineTo(948,18+j*63);ctx.stroke();
      ctx.font='19px system-ui';ctx.fillStyle='#bbd2df';
      ctx.fillText(new Date(fim-dur+j*dur/4).toLocaleTimeString('pt-BR',{hour:'2-digit',minute:'2-digit'}),12+219*j,310);
    }
    let ant=null;
    for(const x of dados){
      if(!Number.isFinite(x.valor)||x.unidade!==u){ant=null;continue;}
      const t=Date.parse(x.instante),px=12+936*(1-(fim-t)/dur),py=max===min?144:270-252*(x.valor-min)/(max-min);
      ctx.lineWidth=2;ctx.strokeStyle='#5ee4fa';
      if(ant && t-ant.t<=1500*x.intervalo){
        ctx.beginPath();ctx.moveTo(ant.px,ant.py);ctx.lineTo(px,py);ctx.stroke();
      }
      ctx.fillStyle=x.estado==='Crítico'?'#ff6653':'#5ee4fa';
      ctx.fillRect(px-2,py-2,5,5);
      ant={px,py,t};
    }
  }
  criar(lista,'h3','Últimas 50 amostras');
  for(const x of dados.slice(-50).reverse())criar(lista,'article',data(x.instante)+' · '+x.no+' · '+x.estado+' · '+
    (x.valor??'—')+' '+x.unidade+(x.causa?' · '+x.causa:''));
}
async function configurarPlano(pop){
  const existente=await api('plano?pop='+encodeURIComponent(pop));
  pagina('Plano distribuído · '+pop);
  criar(lista,'p','Revisão publicada '+existente.revisao+'. Só sondas habilitadas aplicam a configuração. Os destinos e credenciais precisam ser permitidos localmente.');
  if(existente.documento){
    criar(lista,'p',existente.documento.sensores.length+' sensores · intervalo '+existente.documento.intervalo+' s · '+existente.documento.paralelismo+' em paralelo');
    acao(lista,'Baixar configuração',()=>{
      const a=document.createElement('a');
      a.href=URL.createObjectURL(new Blob([JSON.stringify({...existente.documento,pop,no:'remoto'},null,2)],{type:'application/json'}));
      a.download='plano-'+pop+'.json';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),10000);
    });
  }
  acao(lista,'Histórico de revisões',()=>historicoPlanos(pop,existente.revisao));
  const arq=criar(lista,'input');arq.type='file';arq.accept='.json,application/json';
  acao(lista,'Publicar nova revisão',async()=>{
    const p=arq.files[0];if(!p||p.size>1048576)throw Error('Escolha um plano JSON de até 1 MiB.');
    const doc=JSON.parse(await p.text());
    if(doc.central||doc.pop!==pop||!Array.isArray(doc.sensores))throw Error('Use o plano de coleta do POP '+pop+'.');
    if(!confirm('Publicar '+doc.sensores.length+' sensores para '+pop+'?'))return;
    await api('plano',{pop,revisao:existente.revisao,documento:{sensores:doc.sensores,intervalo:doc.intervalo??60,paralelismo:doc.paralelismo??6}});
    await configurarPlano(pop);
  });
  acao(lista,'Retornar ao plano local',async()=>{
    if(!confirm('Publicar uma revisão que restaura o plano local nas sondas habilitadas?'))return;
    await api('plano',{pop,revisao:existente.revisao,documento:null});await configurarPlano(pop);
  });
}

async function historicoPlanos(pop,atual){
  const dados=await api('planos/historico?'+new URLSearchParams({pop}));
  pagina('Revisões · '+pop);
  acao(lista,'Voltar ao plano',()=>configurarPlano(pop));
  if(!dados.length)criar(lista,'p','Nenhuma revisão registrada.');
  for(const x of dados){
    const a=criar(lista,'article');criar(a,'h3','Revisão '+x.revisao+(x.revisao===atual?' · vigente':''));
    criar(a,'p',data(x.publicado)+(x.local?' · retorno ao plano local':''));
    if(!x.local)acao(a,'Baixar revisão',async()=>{
      const r=await api('planos/revisao?'+new URLSearchParams({pop,revisao:x.revisao}));
      const link=document.createElement('a');
      link.href=URL.createObjectURL(new Blob([JSON.stringify({...r.documento,pop,no:'remoto'},null,2)],{type:'application/json'}));
      link.download='plano-'+pop+'-r'+x.revisao+'.json';link.click();setTimeout(()=>URL.revokeObjectURL(link.href),10000);
    });
    if(x.revisao!==atual)acao(a,'Restaurar como nova revisão',async()=>{
      if(!confirm('Publicar a configuração da revisão '+x.revisao+' como nova revisão do POP '+pop+'?'))return;
      await api('planos/restaurar',{pop,revisaoAtual:atual,revisaoOrigem:x.revisao});
      await configurarPlano(pop);
    });
  }
}
