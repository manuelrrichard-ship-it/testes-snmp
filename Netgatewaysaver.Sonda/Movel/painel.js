'use strict';
const el = id => document.getElementById(id);
const fmt = new Intl.NumberFormat('pt-BR',{maximumFractionDigits:2});
const percentual = n => n == null ? '—' : n > 0 && n < .01 ? '<0,01%' : fmt.format(n)+'%';
let chave = '', dados, sessao = 0, requisicao;
let avisar=false, anteriores=null;
el('alertar').onclick=async()=>{
  try {
    avisar=!avisar && 'Notification' in window && await Notification.requestPermission()==='granted';
    el('alertar').textContent=avisar?'Desativar avisos':'Ativar avisos com a tela aberta';
    if(!avisar && (!('Notification' in window)||Notification.permission!=='granted')) el('status').textContent='Avisos indisponíveis ou sem permissão neste navegador.';
  } catch { el('status').textContent='Este navegador não suporta avisos locais.'; }
};
function sair(mensagem = '') {
  anteriores=null;
  el("busca").value="";
  sessao++;
  requisicao?.abort();
  chave = el('chave').value = '';
  dados = null;
  el('lista').replaceChildren();
  for (const id of ['total','pop','tempo']) el(id).textContent = '';
  el('dados').hidden = el('sair').hidden = true;
  el('acesso').hidden = false;
  el('status').textContent = mensagem;
}
function mostrar() {
  if (!dados) return;
  const c = dados.ciclo;
  const itens = c?.leituras || [];
  const atraso = c ? Date.parse(dados.fim)-Date.parse(c.instante) : Infinity;
  const atual = c && atraso >= -10000 && atraso <= c.intervalo*3000;
  el('acesso').hidden = true;
  el('dados').hidden = el('sair').hidden = false;
  el('status').textContent = atual ? '' : 'Sem contato recente com a sonda.';
  el('pop').textContent = 'POP '+dados.pop;
  el('tempo').textContent = c ? c.no+' · '+new Date(c.instante).toLocaleString('pt-BR') : 'Nenhum ciclo na última hora.';
  const ruins = itens.filter(l=>!atual || l.estado!=='OK').length;
  const falhas=atual?itens.filter(x=>x.estado==='Crítico').map(x=>x.id):['Sem contato'];
  const novas=falhas.filter(id=>!anteriores?.has(id));
  if(avisar && anteriores && novas.length && !document.hidden) {
    try {
      const titulo='Novo alerta';
      const opcoes={body:'Abra o painel para consultar os sensores.',tag:'ngs-pop'};
      if('serviceWorker' in navigator && navigator.serviceWorker.controller){
        navigator.serviceWorker.ready.then(r=>r.showNotification(titulo,opcoes)).catch(()=>{});
      }else new Notification(titulo,opcoes);
    }
    catch {el('status').textContent='Aviso local indisponível. '+novas.slice(0,6).join(', ');}
  }
  anteriores=new Set(falhas);
  el('total').textContent = ruins+' de '+itens.length+' em atenção';
  const lista = el('lista');
  lista.replaceChildren();
  const indicadores = new Map(dados.indicadores.map(s=>[s.id,s]));
  const incluir = (pai,tag,t='') => {
    const n=document.createElement(tag);
    n.textContent=t;
    pai.appendChild(n);
    return n;
  };
  for(const l of [...itens].sort((a,b)=>Number(a.estado==='OK')-Number(b.estado==='OK'))) {
    if(!(l.id+' '+l.tipo).toLowerCase().includes(el('busca').value.trim().toLowerCase())) continue;
    if(el('filtrar').checked && atual && l.estado==='OK') continue;
    const s=indicadores.get(l.id);
    const cartao=incluir(lista,'article');
    cartao.className=atual && l.estado==='OK'?'ok':atual && l.estado==='Crítico'?'critico':'';
    const cabecalho=incluir(cartao,'div');
    incluir(cabecalho,'b',l.id);
    incluir(cabecalho,'span',atual ? l.estado : 'Sem contato');
    incluir(cartao,'strong',atual && l.valor!=null ? fmt.format(l.valor)+' '+l.unidade : '—');
    if(atual && l.causa) incluir(cartao,'p',l.causa);
    incluir(cartao,'small','SLA '+percentual(s?.disponibilidade)+' · Cobertura '+percentual(s?.cobertura));
  }
  if(!lista.childElementCount && atual) incluir(lista,'p',el('busca').value?'Nenhum resultado.':'Nenhuma pendência.');
}
async function consultar() {
  if (!chave || requisicao) return;
  const id=sessao;
  requisicao=new AbortController();
  const prazo=setTimeout(()=>requisicao?.abort(),12000);
  try {
    const r = await fetch('/resumo',{headers:{Authorization:'Bearer '+chave},signal:requisicao.signal,cache:'no-store',redirect:'error',credentials:'omit'});
    if(id!==sessao) return;
    if(r.status===401) return sair('Chave inválida.');
    if(!r.ok) throw Error();
    const novo=await r.json();
    if(id===sessao) { dados=novo; mostrar(); }
  } catch {
    if(id===sessao) {
      dados=null;
      el('lista').replaceChildren();
      el('dados').hidden=true;
      el('status').textContent='Sem atualização. Nova tentativa em 15 segundos.';
    }
  } finally {
    clearTimeout(prazo);
    requisicao=null;
  }
}
el('abrir').onclick=()=>{
  chave=el('chave').value.trim();
  el('chave').value='';
  if(!chave) return sair('Informe a chave de leitura.');
  el('sair').hidden=false;
  consultar();
};
el('chave').onkeydown=e=>{if(e.key==='Enter') el('abrir').click();};
el('sair').onclick=()=>sair();
el('filtrar').onchange=mostrar;
el('busca').oninput=mostrar;
let instalacao;
if('serviceWorker' in navigator)navigator.serviceWorker.register('/sw.js').catch(()=>{el('rede').textContent='Instalação local indisponível.';});
window.addEventListener('beforeinstallprompt',e=>{e.preventDefault();instalacao=e;el('instalar').hidden=false;});
el('instalar').onclick=async()=>{if(!instalacao)return;el('instalar').hidden=true;await instalacao.prompt();instalacao=null;};
function rede(){
  el('rede').textContent=navigator.onLine?'':'Sem conexão. Os dados do POP exigem acesso à rede.';
  if(!navigator.onLine){el('dados').hidden=true;el('lista').replaceChildren();dados=null;requisicao?.abort();}
  else if(chave)consultar();
}
window.addEventListener('online',rede);window.addEventListener('offline',rede);rede();
el('atualizar').onclick=consultar;
window.addEventListener('pagehide',()=>sair());
document.addEventListener('visibilitychange',()=>{if(!document.hidden) consultar();});
setInterval(()=>{if(!document.hidden) consultar();},15000);
