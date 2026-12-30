'use strict';
const el=id=>document.getElementById(id), lista=el('itens');
let chave='', eu=null, geracao=0, controle=new AbortController(), federacao=false, corporativa=null;
const estados=['Aberto','Reconhecido','Em atendimento','Resolvido','Encerrado'];
const data=s=>new Date(s).toLocaleString('pt-BR');
function marcarModulo(id){
  for(const b of document.querySelectorAll('#area nav button')){
    if(b.id===id)b.setAttribute('aria-current','page');
    else b.removeAttribute('aria-current');
  }
}
function fechar(){
  ++geracao;controle.abort();controle=new AbortController();
  eu=null;chave=el('token').value='';lista.replaceChildren();marcarModulo('');
  el('titulo').textContent=el('aviso').textContent='';
  el('login').hidden=false;el('login-ldap').hidden=!corporativa?.ldap;el('login-saml').hidden=!corporativa?.saml; el('area').hidden=el('sair').hidden=true;
}
async function executar(fn){
  const n=geracao;
  try{await fn();}catch(e){if(n===geracao) el('aviso').textContent=e.message;}
}
async function api(caminho,corpo,binario=false){
  const headers={'X-NGS-Portal':'1'};
  if(chave)headers.Authorization='Bearer '+chave;
  if(corpo)headers['Content-Type']='application/json';
  const r=await fetch('/v1/'+caminho,{headers,signal:controle.signal,cache:'no-store',redirect:'error',
    method:corpo?'POST':'GET',body:corpo?JSON.stringify(corpo):undefined});
  if(r.status===401){fechar();el('aviso').textContent='Sessão ou chave inválida ou expirada.';throw Error('Sessão expirada.');}
  if(!r.ok) throw Error(({401:'Chave inválida ou expirada.',403:'Acesso negado.',409:'O item mudou. Atualize a lista.'})[r.status]||'Falha na operação · '+r.status);
  return r.status===204?null:binario?r.blob():r.json();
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
    if(eu.perfil==='administracao'&&!eu.sensor&&c.pop!=='local')acao(a,'Limites em lote',()=>limitesLote(c.pop));
    for(const l of c.leituras){
      const linha=criar(a,'div');
      criar(linha,'p',l.id+' · '+l.estado+' · '+(l.valor??'—')+' '+l.unidade);
      acao(linha,'Histórico',()=>serie(c.pop,l.id,6));
      if(eu.perfil==='administracao'){
        acao(linha,'Política',()=>politica(c.pop,l.id));
        if(c.pop!=='local')acao(linha,'Limites do plano',()=>limitesSensor(c.pop,l.id));
      }
    }
  }
}
async function limitesLote(pop){
  const dados=await api('plano/sensores?pop='+encodeURIComponent(pop));
  pagina('Limites em lote · '+pop);acao(lista,'Voltar',sondas);
  if(!dados.sensores.length){criar(lista,'p','Não há sensores no plano publicado.');return;}
  criar(lista,'p','Revisão '+dados.revisao+' · selecione até 64 sensores. Campo vazio remove o limite.');
  const campos=[];
  const tabela=criar(lista,'table'), cab=criar(tabela,'tr');
  for(const t of ['Editar','Sensor','Unidade','Mínimo','Máximo'])criar(cab,'th',t);
  for(const s of dados.sensores){
    const tr=criar(tabela,'tr'), marca=criar(criar(tr,'td'),'input');marca.type='checkbox';marca.setAttribute('aria-label','Editar '+s.id);
    criar(tr,'td',s.id);criar(tr,'td',s.unidade);
    const min=criar(criar(tr,'td'),'input'),max=criar(criar(tr,'td'),'input');
    for(const [i,v,rotulo] of [[min,s.min,'Mínimo'],[max,s.max,'Máximo']]){
      i.type='number';i.step='any';i.value=v??'';i.setAttribute('aria-label',rotulo+' '+s.id);i.oninput=()=>marca.checked=true;
    }
    campos.push({s,marca,min,max});
  }
  const valor=i=>{if(i.value==='')return null;const n=Number(i.value);if(!Number.isFinite(n))throw Error('Limites inválidos.');return n;};
  const pedido=validarSomente=>{
    const alteracoes=campos.filter(c=>c.marca.checked).map(c=>({sensor:c.s.id,min:valor(c.min),max:valor(c.max)}));
    if(alteracoes.length<1||alteracoes.length>64)throw Error('Selecione de um a 64 sensores.');
    return {pop,revisao:dados.revisao,alteracoes,validarSomente};
  };
  acao(lista,'Validar lote',async()=>{await api('plano/sensores/limites',pedido(true));el('aviso').textContent='Lote válido; nada publicado.';});
  acao(lista,'Publicar lote',async()=>{
    const p=pedido(false);if(!confirm('Publicar '+p.alteracoes.length+' alterações em uma única revisão?'))return;
    await api('plano/sensores/limites',p);await limitesLote(pop);
  });
}
async function limitesSensor(pop,sensor){
  const x=await api('plano/sensor?pop='+encodeURIComponent(pop)+'&sensor='+encodeURIComponent(sensor));
  pagina('Limites · '+pop+' / '+sensor);
  criar(lista,'p',x.tipo+' · '+x.unidade+' · revisão '+x.revisao);
  const min=criar(criar(lista,'label','Mínimo'),'input'),max=criar(criar(lista,'label','Máximo'),'input');
  for(const [i,v] of [[min,x.min],[max,x.max]]){i.type='number';i.step='any';i.value=v??'';}
  const valor=i=>{if(i.value==='')return null;const n=Number(i.value);if(!Number.isFinite(n))throw Error('Limite inválido.');return n;};
  const pedido=validarSomente=>({pop,sensor,revisao:x.revisao,min:valor(min),max:valor(max),validarSomente});
  acao(lista,'Validar',async()=>{await api('plano/sensor/limites',pedido(true));el('aviso').textContent='Limites válidos; não publicados.';});
  acao(lista,'Publicar limites',async()=>{await api('plano/sensor/limites',pedido(false));await limitesSensor(pop,sensor);});
  acao(lista,'Voltar',sondas);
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
  el('area').hidden=el('sair').hidden=false;el('login').hidden=el('login-ldap').hidden=el('login-saml').hidden=true;
  el('auditoria').hidden=el('cadastro-noc').hidden=eu.perfil!=='administracao'||!!eu.pop;el('incidentes').hidden=!!eu.pop;el('nos').hidden=!!eu.sensor;await sondas();marcarModulo('sondas');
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
  try{if(corporativa)await corp('sair',{});const r=await oauth('iniciar',true);location.assign(r.url);}
  finally{botao.disabled=false;}
});
el('sair').onclick=async()=>{
  fechar();
  if(corporativa)try{await corp("sair",{});}catch{el("aviso").textContent="Não foi possível encerrar a sessão corporativa.";}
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
    if(eu.perfil==='administracao'&&!eu.sensor&&x.pop!=='local'){acao(a,'Plano distribuído',()=>configurarPlano(x.pop));acao(a,'Cofre de credenciais',()=>cofrePop(x.pop));}
  }
}
for(const fn of [nos,sondas,incidentes,auditoria])el(fn.name).onclick=()=>executar(async()=>{await fn();marcarModulo(fn.name);});
addEventListener('pagehide',fechar);
async function serie(pop,sensor,horas){
  const dados=await api('serie?'+new URLSearchParams({pop,sensor,horas}));
  pagina(pop+' · '+sensor);
  for(const h of [1,6,24])acao(lista,h+' h',()=>serie(pop,sensor,h));
  acao(lista,'Histórico diário até 500 dias',()=>serieDiaria(pop,sensor));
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
    acao(lista,'Editar sensores e intervalo',()=>editarPlano(pop,existente));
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

function editarPlano(pop,base){
  pagina('Editar plano · '+pop);
  const doc=base.documento;
  if(!doc)throw Error('Publique um plano inicial.');
  const sensores=doc.sensores.map(s=>({...s})), operacoes=[];
  acao(lista,'Voltar sem publicar',()=>configurarPlano(pop));
  criar(lista,'p','Base: revisão '+base.revisao+'. Organize as dependências antes dos sensores que as utilizam. Nada é publicado até confirmar.');
  const intervalo=criar(criar(lista,'label','Intervalo (s)'),'input');
  intervalo.type='number';intervalo.min=15;intervalo.max=3600;intervalo.value=doc.intervalo;
  const paralelo=criar(criar(lista,'label','Paralelismo'),'input');
  paralelo.type='number';paralelo.min=1;paralelo.max=16;paralelo.value=doc.paralelismo;
  const aviso=criar(lista,'p'), tabela=criar(lista,'div'), editor=criar(lista,'div');
  let editando=false;
  function atualizar(){
    tabela.replaceChildren();aviso.textContent=operacoes.length+' operações pendentes · '+sensores.length+' sensores';
    for(let i=0;i<sensores.length;i++){
      const s=sensores[i],linha=criar(tabela,'article');
      criar(linha,'h3',s.id+' · '+s.tipo);
      criar(linha,'p',[s.alvo,s.campo,s.depende?'depende de '+s.depende:''].filter(Boolean).join(' · '));
      acao(linha,'Editar',()=>abrir(i,false));
      acao(linha,'Clonar',()=>abrir(i,true));
      if(i>0)acao(linha,'Subir',()=>mover(i,i-1));
      if(i+1<sensores.length)acao(linha,'Descer',()=>mover(i,i+1));
      acao(linha,'Remover',()=>{
        if(editando)throw Error('Conclua a edição do sensor.');
        if(!confirm('Remover '+s.id+' desta proposta? O histórico não será apagado.'))return;
        sensores.splice(i,1);operacoes.push({acao:'remover',id:s.id});atualizar();
      });
    }
  }
  function mover(i,destino){
    if(editando)throw Error('Conclua a edição do sensor.');
    const [s]=sensores.splice(i,1);sensores.splice(destino,0,s);
    operacoes.push({acao:'mover',id:s.id,posicao:destino});atualizar();
  }
  function abrir(i,clonar){
    if(editando)throw Error('Conclua a edição anterior.');
    editando=true;editor.replaceChildren();
    const atual=i<0?{tipo:'ping',fator:1}:sensores[i],campos={};
    criar(editor,'h3',clonar?'Clonar sensor':i<0?'Novo sensor':'Editar '+atual.id);
    for(const [k,rotulo] of Object.entries({id:'ID',tipo:'Tipo (ID do catálogo)',alvo:'Destino',porta:'Porta',campo:'Parâmetro',segredo:'Variável de credencial',depende:'Depende de (ID)',min:'Mínimo',max:'Máximo',fator:'Fator',unidade:'Unidade'})){
      const c=campos[k]=criar(criar(editor,'label',rotulo),'input');
      c.type=['porta','min','max','fator'].includes(k)?'number':'text';c.step=k==='porta'?'1':'any';
      c.value=k==='id'&&clonar?'':atual[k]??(k==='fator'?1:'');
      if(k==='id'&&i>=0&&!clonar)c.readOnly=true;
      if(k==='campo')c.maxLength=1024;
      if(k==='segredo')c.placeholder='NGS_CRED_... (nome, não senha)';
    }
    function fecharEditor(){editando=false;editor.replaceChildren();}
    acao(editor,'Cancelar',fecharEditor);
    acao(editor,'Aplicar à proposta',()=>{
      const s={};
      for(const [k,c] of Object.entries(campos)){
        if(!c.checkValidity())throw Error('Valores inválidos.');
        if(c.value!=='')s[k]=c.type==='number'?Number(c.value):c.value.trim();
      }
      if(!/^[a-zA-Z0-9._-]{1,96}$/.test(s.id||'')||!s.tipo||sensores.some((x,j)=>x.id===s.id&&(j!==i||clonar)))
        throw Error('Informe ID único e tipo.');
      if(s.segredo&&!/^NGS_CRED_[A-Z0-9_]{1,64}$/.test(s.segredo))throw Error('Use exclusivamente o nome NGS_CRED_... da credencial.');
      if(i<0||clonar){
        sensores.push(s);operacoes.push({acao:'adicionar',id:s.id,sensor:s});
      }else{
        sensores[i]=s;operacoes.push({acao:'alterar',id:s.id,sensor:s});
      }
      fecharEditor();atualizar();
    });
    editor.scrollIntoView({block:'nearest'});
  }
  acao(lista,'Adicionar sensor',()=>abrir(-1,false));
  async function enviar(validarSomente){
    if(editando)throw Error('Conclua a edição do sensor.');
    if(!intervalo.checkValidity()||!paralelo.checkValidity()||!intervalo.value||!paralelo.value)throw Error('Revise intervalo e paralelismo.');
    if(operacoes.length>256)throw Error('Máximo de 256 operações por revisão.');
    if(!operacoes.length&&Number(intervalo.value)===doc.intervalo&&Number(paralelo.value)===doc.paralelismo)throw Error('Nenhuma alteração.');
    const pedido={pop,revisao:base.revisao,operacoes,intervalo:Number(intervalo.value),paralelismo:Number(paralelo.value),validarSomente};
    if(!validarSomente&&!confirm('Publicar '+sensores.length+' sensores para '+pop+'?'))return;
    const r=await api('planos/editar',pedido);
    if(validarSomente)aviso.textContent='Proposta válida no servidor · revisão proposta '+r.revisaoProposta+'. A autorização de destinos ainda será verificada na sonda.';
    else await configurarPlano(pop);
  }
  acao(lista,'Validar proposta',()=>enviar(true));
  acao(lista,'Publicar proposta',()=>enviar(false));
  atualizar();
}

async function serieDiaria(pop,sensor){
  pagina('Histórico diário · '+pop+' / '+sensor);
  acao(lista,'Voltar às leituras',()=>serie(pop,sensor,24));
  criar(lista,'p','Datas UTC, início inclusivo e fim exclusivo. As médias usam o número de amostras válidas. Dias sem registro não são zeros.');
  const hoje=new Date(),iso=d=>d.toISOString().slice(0,10);
  const de=criar(criar(lista,'label','Desde (UTC)'),'input');de.type='date';de.value=iso(new Date(+hoje-30*86400000));
  const ate=criar(criar(lista,'label','Até (exclusivo, UTC)'),'input');ate.type='date';ate.value=iso(new Date(+hoje+86400000));ate.max=ate.value;
  const painel=criar(lista,'div');
  async function consultar(){
    if(!de.value||!ate.value||de.value>=ate.value||(Date.parse(ate.value)-Date.parse(de.value))/86400000>500)
      throw Error('Informe um período de 1 a 500 dias.');
    const datas={de:de.value,ate:ate.value};
    const r=await api('serie-diaria?'+new URLSearchParams({pop,sensor,...datas}));
    painel.replaceChildren();
    criar(painel,'p',r.linhas.length+' faixas de dia/tipo/unidade · '+r.diasSemRegistro.length+' dias sem registros.');
    const fmt=v=>v===null||v===undefined?'—':Number(v).toLocaleString('pt-BR',{maximumFractionDigits:5});
    acao(painel,'Baixar JSON',()=>baixarArquivo(JSON.stringify(r,null,2),'application/json',pop+'-'+sensor+'-diario.json'));
    acao(painel,'Baixar CSV',()=>{
      const csv=v=>{
        let s=String(v??'').replace(/[\r\n\t]/g,' ');
        if(/^[=+\-@]/.test(s)&&typeof v!=='number')s="'"+s;
        return '"'+s.replaceAll('"','""')+'"';
      };
      const campos=['dia','tipo','unidade','registros','amostras','minimo','maximo','media','ok','aviso','critico','semDados','dependente','pausado'];
      const linhas=[campos.join(';'),...r.linhas.map(x=>campos.map(k=>csv(x[k])).join(';'))];
      baixarArquivo('\uFEFF'+linhas.join('\r\n'),'text/csv;charset=utf-8',pop+'-'+sensor+'-diario.csv');
    });
    if(r.diasSemRegistro.length){
      const detalhes=criar(painel,'details');criar(detalhes,'summary','Dias sem registro');
      criar(detalhes,'p',r.diasSemRegistro.join(', '));
    }
    const tipos=new Set(r.linhas.map(x=>JSON.stringify([x.tipo,x.unidade])));
    if(tipos.size>1)criar(painel,'p','A série contém diferentes tipos/unidades, mostrados separadamente; não combine suas médias.');
    for(const x of [...r.linhas].reverse()){
      const a=criar(painel,'article');criar(a,'h3',x.dia+' · '+x.tipo+' · '+x.unidade);
      criar(a,'p','Média '+fmt(x.media)+' · mínimo '+fmt(x.minimo)+' · máximo '+fmt(x.maximo));
      criar(a,'p',x.amostras+' amostras numéricas / '+x.registros+' registros · OK '+x.ok+' · aviso '+x.aviso+
        ' · crítico '+x.critico+' · sem dados '+x.semDados+' · dependente '+x.dependente+' · pausado '+x.pausado);
    }
  }
  acao(lista,'Consultar período',consultar);
  await consultar();
}
function baixarArquivo(texto,tipo,nome){
  const a=document.createElement('a');a.href=URL.createObjectURL(new Blob([texto],{type:tipo}));
  a.download=nome;a.click();setTimeout(()=>URL.revokeObjectURL(a.href),10000);
}

async function corp(acao,corpo){
  const r=await fetch('/corporativo/'+acao,{method:corpo?'POST':'GET',headers:{'X-NGS-Portal':'1',...(corpo?{'Content-Type':'application/json'}:{})},
    body:corpo?JSON.stringify(corpo):undefined,credentials:'same-origin',cache:'no-store',redirect:'error'});
  if(!r.ok)throw Error(r.status===429?'Muitas tentativas. Aguarde dois minutos.':'Autenticação corporativa recusada.');
  return r.status===204?null:r.json();
}
el('login-ldap').onsubmit=e=>{e.preventDefault();executar(async()=>{
  const senha=el('senha-ldap').value;el('senha-ldap').value='';chave='';
  if(federacao)await oauth('sair',true);await corp('ldap',{usuario:el('usuario-ldap').value,senha});await entrar();
});};
el('login-saml').onclick=()=>executar(async()=>{if(federacao)await oauth('sair',true);const r=await corp('saml/iniciar',{});location.assign(r.url);});
(async()=>{
  if(new URLSearchParams(location.search).get('corporativo')==='erro'){
    history.replaceState(null,'','/');el('aviso').textContent='Resposta SAML recusada ou expirada.';
  }
  try{corporativa=await corp('estado');if(corporativa.conectado)await executar(entrar);
    else if(!eu){el('login-ldap').hidden=!corporativa.ldap;el('login-saml').hidden=!corporativa.saml;}
  }catch{}
})();

function relatorios(modelo,agenda){
  pagina('Editor de relatórios entre POPs');
  const campo=(p,n,v='',t='text')=>{const i=criar(criar(p,'label',n),'input');i.type=t;i.value=v;return i;};
  const hoje=new Date(),iso=d=>d.toISOString().slice(0,10);
  const titulo=campo(lista,'Título',modelo?.titulo||'Relatório de capacidade');
  const modo=criar(criar(lista,'label','Período'),'select');
  for(const [v,n] of [['atual','Últimas leituras sincronizadas'],['diario','Série diária (UTC)']]){
    const o=criar(modo,'option',n);o.value=v;
  }modo.value=modelo?.modo||'atual';
  const de=campo(lista,'Desde (UTC)',modelo?.de||iso(new Date(+hoje-7*86400000)),'date');
  const ate=campo(lista,'Até exclusivo (UTC)',modelo?.ate||iso(hoje),'date');
  const desvio=campo(lista,'Diferença máxima entre coletas (segundos)',modelo?.desvioSegundos||120,'number');
  desvio.min=1;desvio.max=900;
  const notas=campo(lista,'Notas',modelo?.notas||'');
  const fontes=criar(lista,'section');criar(fontes,'h3','Fontes de dados');
  const fs=criar(fontes,'div'), cs=criar(lista,'section');criar(cs,'h3','Colunas calculadas');
  const linhas=criar(cs,'div');
  let arrastado=null;
  function ordem(a){
    const alca=criar(a,'button','Arrastar para ordenar');alca.type='button';alca.draggable=true;
    alca.addEventListener('dragstart',e=>{arrastado=a;e.dataTransfer.effectAllowed='move';e.dataTransfer.setData('text/plain','ngs-ordem');});
    alca.addEventListener('dragend',()=>{arrastado=null;});
    a.addEventListener('dragover',e=>{if(arrastado&&arrastado!==a&&arrastado.parentElement===a.parentElement){e.preventDefault();e.dataTransfer.dropEffect='move';}});
    a.addEventListener('drop',e=>{
      if(!arrastado||arrastado===a||arrastado.parentElement!==a.parentElement)return;
      e.preventDefault();const depois=e.clientY>a.getBoundingClientRect().top+a.getBoundingClientRect().height/2;
      a.parentElement.insertBefore(arrastado,depois?a.nextSibling:a);arrastado=null;
    });
    acao(a,'Subir',()=>{if(a.previousElementSibling)a.parentElement.insertBefore(a,a.previousElementSibling);});
    acao(a,'Descer',()=>{if(a.nextElementSibling)a.parentElement.insertBefore(a.nextElementSibling,a);});
  }
  function fonte(x={}){
    if(fs.children.length>=16)throw Error('Até 16 fontes.');
    const a=criar(fs,'article'),i={};
    for(const [k,n] of Object.entries({alias:'Alias',pop:'POP',sensor:'Sensor',unidade:'Unidade esperada'}))i[k]=campo(a,n,x[k]??(k==='pop'?eu.pop||'':k==='sensor'?eu.sensor||'':''));
    if(eu.pop)i.pop.readOnly=true;if(eu.sensor)i.sensor.readOnly=true;
    i.agregacao=criar(criar(a,'label','Agregação diária'),'select');
    for(const n of ['media','minimo','maximo','disponibilidade']){const o=criar(i.agregacao,'option',n);o.value=n;}
    i.agregacao.value=x.agregacao||'media';
    a.ler=()=>Object.fromEntries(Object.entries(i).map(([k,v])=>[k,v.value.trim()]));
    ordem(a);acao(a,'Remover fonte',()=>a.remove());
  }
  function coluna(x={}){
    if(linhas.children.length>=24)throw Error('Até 24 colunas.');
    const a=criar(linhas,'article'),i={};
    for(const [k,n] of Object.entries({nome:'Nome',expressao:'Expressão',unidade:'Unidade de saída'}))i[k]=campo(a,n,x[k]??'');
    a.ler=()=>Object.fromEntries(Object.entries(i).map(([k,v])=>[k,v.value.trim()]));
    ordem(a);
    acao(a,'Remover coluna',()=>a.remove());
  }
  for(const x of modelo?.fontes||[{alias:'a'},{alias:'b'}])fonte(x);
  for(const x of modelo?.colunas||[{nome:'Total',expressao:'valor(a)+valor(b)'}])coluna(x);
  acao(fontes,'Adicionar fonte',()=>fonte());acao(cs,'Adicionar coluna',()=>coluna());
  criar(lista,'p','Use valor(alias), ok(alias), operações matemáticas e funções min/max/media conforme a sintaxe dos sensores. Escolha unidades compatíveis; o editor não converte automaticamente. A disponibilidade diária é a proporção de OK nos estados válidos.');
  const projeto=criar(lista,'section');criar(projeto,'h3','Composição do PDF');
  const orientacao=criar(criar(projeto,'label','Papel A4'),'select');
  for(const [v,n] of [['retrato','Retrato'],['paisagem','Paisagem']]){const o=criar(orientacao,'option',n);o.value=v;}
  orientacao.value=modelo?.layout?.orientacao||'paisagem';
  const blocos=criar(projeto,'div');
  const sugestoes=criar(projeto,'datalist');sugestoes.id='colunas-pdf';
  function atualizarSugestoes(){sugestoes.replaceChildren();for(const l of linhas.children){const c=l.ler();if(c.nome){const o=criar(sugestoes,'option');o.value=c.nome;}}}
  function bloco(b){
    if(blocos.children.length>=26)throw Error('Até 26 blocos.');
    const a=criar(blocos,'article');criar(a,'h4',({tabela:'Tabela de todas as colunas',grafico:'Gráfico de uma coluna',texto:'Texto de apoio'})[b.tipo]||'Bloco');
    let i=null;
    if(b.tipo==='grafico'){i=campo(a,'Coluna calculada (nome exato)',b.coluna||'');i.setAttribute('list',sugestoes.id);i.onfocus=atualizarSugestoes;}
    else if(b.tipo==='texto'){i=campo(a,'Texto',b.texto||'');i.maxLength=1000;}
    else if(b.tipo!=='tabela')throw Error('Tipo de bloco inválido.');
    a.ler=()=>({tipo:b.tipo,coluna:b.tipo==='grafico'?i.value.trim():null,texto:b.tipo==='texto'?i.value.trim():null});
    ordem(a);acao(a,'Remover bloco',()=>a.remove());
  }
  for(const b of modelo?.layout?.blocos||[{tipo:'tabela'}])bloco(b);
  acao(projeto,'Adicionar tabela',()=>bloco({tipo:'tabela'}));
  acao(projeto,'Adicionar gráfico',()=>bloco({tipo:'grafico'}));
  acao(projeto,'Adicionar texto',()=>bloco({tipo:'texto'}));
  const pdfEmail=criar(criar(projeto,'label','Anexar também PDF nos envios SMTP da agenda'),'input');pdfEmail.type='checkbox';pdfEmail.checked=modelo?.layout?.anexarPdf??false;
  function pedido(){return {titulo:titulo.value.trim(),modo:modo.value,notas:notas.value.trim(),desvioSegundos:Number(desvio.value),
    layout:{orientacao:orientacao.value,blocos:[...blocos.children].map(x=>x.ler()),anexarPdf:pdfEmail.checked},
    fontes:[...fs.children].map(x=>x.ler()),colunas:[...linhas.children].map(x=>x.ler()),
    de:modo.value==='diario'?de.value:null,ate:modo.value==='diario'?ate.value:null};}
  acao(lista,'Salvar modelo JSON',()=>baixarArquivo(JSON.stringify(pedido(),null,2),'application/json','modelo-relatorio.json'));
  const importar=criar(criar(lista,'label','Abrir modelo JSON'),'input');importar.type='file';importar.accept='.json,application/json';
  importar.onchange=()=>executar(async()=>{
    const f=importar.files[0];if(!f||f.size>65536)throw Error('Modelo acima de 64 KiB.');
    const p=JSON.parse(await f.text());if(!Array.isArray(p.fontes)||!Array.isArray(p.colunas)||p.fontes.length>16||p.colunas.length>24||p.layout&&(!Array.isArray(p.layout.blocos)||p.layout.blocos.length>26||p.layout.blocos.some(b=>!b||!['tabela','grafico','texto'].includes(b.tipo))))throw Error('Modelo inválido.');
    relatorios(p);
  });
  if(eu.perfil==='administracao'&&!eu.pop&&!eu.sensor){
    acao(lista,'Agendas de relatórios',agendasRelatorios);
    const a=criar(lista,'section');criar(a,'h3','Agendamento');
    const freq=criar(criar(a,'label','Frequência'),'select');
    for(const [v,n] of [['dia','Diária'],['semana','Semanal (segunda-feira)'],['mes','Mensal (primeiro dia)']]){const o=criar(freq,'option',n);o.value=v;}
    freq.value=agenda?.frequencia||'dia';
    const hora=campo(a,'Hora UTC (0–23)',agenda?.horaUtc??6,'number');hora.min=0;hora.max=23;
    const ativo=criar(criar(a,'label','Ativa'),'input');ativo.type='checkbox';ativo.checked=agenda?.ativo??true;
    const email=criar(criar(a,'label','Enviar CSV e JSON aos destinatários SMTP definidos pela central'),'input');email.type='checkbox';email.checked=agenda?.enviarEmail??false;
    criar(a,'p','A agenda usa o período anterior completo em UTC para séries diárias. Leituras atuais são executadas no momento da coleta do relatório. A configuração vale para toda a central.');
    acao(a,agenda?'Salvar agenda':'Criar agenda',async()=>{
      const h=Number(hora.value);if(hora.value===''||!Number.isInteger(h)||h<0||h>23)throw Error('Hora UTC inválida.');
      await api('relatorios/agendas',{id:agenda?.id||'00000000-0000-0000-0000-000000000000',revisao:agenda?.revisao||0,
        ativo:ativo.checked,enviarEmail:email.checked,frequencia:freq.value,horaUtc:h,modelo:{...pedido(),de:null,ate:null}});
      await agendasRelatorios();
    });
  }
  const saida=criar(lista,'section');
  acao(lista,'Gerar relatório',async()=>{
    const p=pedido(),r=await api('relatorio-entre-pops',p);
    mostrarRelatorio(saida,r,f=>api('relatorio-entre-pops?formato='+f,p,true),true);
  });
}
function mostrarRelatorio(saida,r,exportar,recalcular=false){
    saida.replaceChildren();criar(saida,'h3',r.titulo);criar(saida,'p',r.notas||'');
    const tabela=criar(saida,'table'), h=criar(tabela,'tr');criar(h,'th','Período');
    for(const c of r.linhas[0]?.celulas||[])criar(h,'th',c.nome+' ('+c.unidade+')');
    for(const l of r.linhas){const tr=criar(tabela,'tr');criar(tr,'td',l.periodo);
      for(const c of l.celulas){const td=criar(tr,'td',c.valor==null?'—':Number(c.valor).toLocaleString('pt-BR',{maximumFractionDigits:6}));if(c.motivo)td.title=c.motivo;}}
    if(exportar){
      for(const f of ['pdf','xml'])acao(saida,(recalcular?'Gerar novamente ':'Baixar ')+f.toUpperCase(),async()=>{
        const arquivo=await exportar(f);baixarArquivo(arquivo,arquivo.type,'relatorio.'+f);
      });
      if(recalcular)criar(saida,'p','PDF e XML consultam novamente as fontes com o mesmo modelo; leituras atuais podem mudar.');
    }
    acao(saida,'JSON',()=>baixarArquivo(JSON.stringify(r,null,2),'application/json','relatorio.json'));
    acao(saida,'CSV',()=>{
      const csv=v=>{let s=String(v??'').replace(/[\r\n\t]/g,' ');if(typeof v!=='number'&&/^[=+\-@]/.test(s.trimStart()))s="'"+s;return '"'+s.replaceAll('"','""')+'"';};
      const rows=[['Período','Coluna','Unidade','Valor','Motivo'],...r.linhas.flatMap(l=>l.celulas.map(c=>[l.periodo,c.nome,c.unidade,c.valor,c.motivo]))];
      baixarArquivo('\uFEFF'+rows.map(l=>l.map(csv).join(';')).join('\r\n'),'text/csv;charset=utf-8','relatorio.csv');
    });
    acao(saida,'HTML para impressão/PDF',()=>{
      const doc=document.implementation.createHTMLDocument(r.titulo);
      doc.body.append(saida.querySelector('h3').cloneNode(true),saida.querySelector('p').cloneNode(true),tabela.cloneNode(true));
      baixarArquivo('<!doctype html>'+doc.documentElement.outerHTML,'text/html;charset=utf-8','relatorio.html');
    });
}

async function agendasRelatorios(){
  const agendas=await api('relatorios/agendas');pagina('Agendas de relatórios');
  acao(lista,'Novo relatório',()=>relatorios());
  if(!agendas.length)criar(lista,'p','Nenhuma agenda cadastrada.');
  for(const a of agendas){
    const sec=criar(lista,'article');criar(sec,'h3',a.modelo.titulo);
    criar(sec,'p',(a.ativo?'Ativa':'Desativada')+' · '+a.frequencia+' · '+a.horaUtc+'h UTC · revisão '+a.revisao);
    if(a.ativo)criar(sec,'p','Próxima: '+new Date(a.proxima).toLocaleString('pt-BR')+' · tentativas: '+a.tentativas);
    acao(sec,'Editar',()=>relatorios(a.modelo,a));
    acao(sec,'Histórico',()=>historicoAgenda(a));
    if(!a.ativo)acao(sec,'Excluir agenda e histórico',async()=>{
      if(!confirm('Excluir definitivamente esta agenda e seus resultados?'))return;
      await api('relatorios/agendas/excluir',{id:a.id,revisao:a.revisao});await agendasRelatorios();
    });
  }
}
async function historicoAgenda(a){
  const historico=await api('relatorios/execucoes?agenda='+encodeURIComponent(a.id));
  pagina('Execuções · '+a.modelo.titulo);acao(lista,'Voltar',agendasRelatorios);
  if(!historico.length)criar(lista,'p','Nenhuma execução concluída.');
  for(const x of historico){
    const linha=criar(lista,'article');criar(linha,'p',new Date(x.instante).toLocaleString('pt-BR')+' · '+x.estado+' · revisão '+x.revisao+(x.erro?' · '+x.erro:''));
    criar(linha,'p','Envio: '+x.envioEstado+' · tentativas '+x.envioTentativas+(x.envioErro?' · '+x.envioErro:''));
    if(x.estado==='pronto')acao(linha,'Abrir resultado',async()=>{
      const rota='relatorios/resultado?agenda='+encodeURIComponent(a.id)+'&revisao='+encodeURIComponent(x.revisao)+'&instante='+encodeURIComponent(x.instante);
      const r=await api(rota);
      const saida=criar(lista,'section');mostrarRelatorio(saida,r,f=>api(rota+'&formato='+f,undefined,true));
    });
  }
}

el('relatorios').onclick=()=>executar(async()=>{await relatorios();marcarModulo('relatorios');});

async function cofrePop(pop){
  const entradas=await api('cofre?pop='+encodeURIComponent(pop));pagina('Cofre · '+pop);
  criar(lista,'p','Publique somente envelopes cifrados com a chave pública verificada do nó. O servidor não recebe a credencial em texto aberto.');
  const arquivo=criar(criar(lista,'label','Envelope JSON'),'input');arquivo.type='file';arquivo.accept='.json,application/json';
  acao(lista,'Publicar envelope',async()=>{
    const f=arquivo.files[0];if(!f||f.size>16000)throw Error('Escolha um envelope JSON de até 16 kB.');
    const p=JSON.parse(await f.text());
    if(p.pop!==pop||!p.envelope||!p.no||!p.nome||!Number.isSafeInteger(p.revisao))throw Error('Envelope incompatível com este POP.');
    if(!confirm('Publicar credencial '+p.nome+' no nó '+p.no+'?'))return;
    await api('cofre',p);await cofrePop(pop);
  });
  for(const x of entradas){
    const a=criar(lista,'article');criar(a,'h3',x.no+' · '+x.nome);
    criar(a,'p',(x.ativo?'Publicada':'Revogada')+' · revisão '+x.revisao+' · '+data(x.atualizado));
    criar(a,'p',x.confirmada===x.revisao?'Confirmação '+x.estado+' · '+data(x.confirmadaEm):'Aguardando confirmação da revisão '+x.revisao);
    if(x.ativo)acao(a,'Revogar no nó',async()=>{
      if(!confirm('Revogar '+x.nome+' de '+x.no+'? Os sensores podem perder acesso.'))return;
      await api('cofre',{pop,no:x.no,nome:x.nome,revisao:x.revisao,envelope:null});await cofrePop(pop);
    });
  }
}

async function cadastroNoc(){
  const r=await api('cadastro-noc');pagina('Cadastro NOC · revisão '+r.revisao);
  const tipos={equipamento:r.equipamentos,ponto:r.mapa.pontos,enlace:r.mapa.enlaces,sensor:r.mapa.sondas,
    grupo:r.mapa.grupos,contrato:r.mapa.contratos,descoberta:r.mapa.descobertas,painel:r.mapa.paineis,'modelo-snmp':r.mapa.modelosSnmp};
  const tipo=criar(criar(lista,'label','Objeto'),'select');
  for(const k of Object.keys(tipos)){const o=criar(tipo,'option',k);o.value=k;}
  const objetos=criar(criar(lista,'label','Registro existente'),'select');
  const chaveObjeto=x=>x.id??x.caminho??x.contrato??x.alvo;
  const lote=criar(criar(lista,'label','Alterações (lote JSON)'),'textarea');lote.rows=16;lote.value='[]';
  function atualizar(){
    objetos.replaceChildren();const inicial=criar(objetos,'option','Selecione…');inicial.value='';
    for(const x of tipos[tipo.value]||[]){const k=chaveObjeto(x);const o=criar(objetos,'option',(x.nome??x.rotulo??x.caminho??x.contrato??k)+' · '+k);o.value=k;}
  }
  tipo.onchange=atualizar;atualizar();
  function adicionar(acao){
    const objeto=tipo.value,anterior=(tipos[objeto]||[]).find(x=>chaveObjeto(x)===objetos.value);
    let chave=objetos.value,item=anterior;
    if(acao==='criar'){
      chave=prompt('ID UUID (ou caminho do grupo/número do contrato)',['grupo','contrato'].includes(objeto)?'':crypto.randomUUID());
      if(!chave)return;
      item=objeto==='equipamento'?{id:chave,nome:'',endereco:'',tipo:'Outro',fabricante:'',localizacao:'',serie:'',snmpAtivo:false,portaSnmp:161,versaoSnmp:1,intervalo:30}:
        objeto==='grupo'?{caminho:chave,intervalo:60,equipe:''}:objeto==='contrato'?{contrato:chave}:objeto==='descoberta'?{alvo:chave}:{id:chave};
    }else if(!anterior)throw Error('Selecione o registro.');
    const itens=JSON.parse(lote.value);
    itens.push({objeto,acao,chave,item:acao==='excluir'?null:item});lote.value=JSON.stringify(itens,null,2);
  }
  acao(lista,'Adicionar criação ao lote',()=>adicionar('criar'));
  acao(lista,'Adicionar edição ao lote',()=>adicionar('alterar'));
  acao(lista,'Adicionar exclusão ao lote',()=>adicionar('excluir'));
  const retorno=criar(lista,'p');
  async function enviar(apenasValidar){
    const alteracoes=JSON.parse(lote.value);if(!Array.isArray(alteracoes)||!alteracoes.length)throw Error('Lote vazio.');
    if(!apenasValidar&&!confirm('Confirmar alterações do cadastro NOC?'))return;
    const x=await api('cadastro-noc/editar',{revisao:r.revisao,alteracoes,apenasValidar});
    if(apenasValidar)retorno.textContent='Lote validado, nenhuma alteração publicada.';
    else {await cadastroNoc();el('aviso').textContent='Revisão '+x.revisao+' publicada.';}
  }
  acao(lista,'Validar lote sem publicar',()=>enviar(true));acao(lista,'Publicar lote',()=>enviar(false));
  acao(lista,'Exportar cadastro sem credenciais',()=>baixarArquivo(JSON.stringify(r,null,2),'application/json','cadastro-noc.json'));
}
el('cadastro-noc').onclick=()=>executar(async()=>{await cadastroNoc();marcarModulo('cadastro-noc');});
