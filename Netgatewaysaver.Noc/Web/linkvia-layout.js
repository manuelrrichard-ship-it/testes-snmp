
/* Ajustes locais de visualização: nenhuma chamada de rede ou alteração de dados */
(()=>{const key='ngs.linkvia.colunas.v1';let sizes={};try{sizes=JSON.parse(localStorage.getItem(key)||'{}')}catch{};
function apply(){document.body.classList.toggle('aba-rotas',document.querySelector('#tabs .ativo')?.dataset.tab==='rotas');document.body.classList.toggle('aba-interfaces',document.querySelector('#tabs .ativo')?.dataset.tab==='interfaces');
 document.querySelectorAll('#conteudo table').forEach((table,ti)=>{const heads=[...table.querySelectorAll('thead th')];if(!heads.length)return;
 heads.forEach((th,i)=>{if(th.querySelector('.alca-coluna'))return;th.classList.add('coluna-arrastavel');const id=(document.querySelector('#tabs .ativo')?.dataset.tab||'geral')+':'+heads.map(x=>x.textContent.trim()).join('|')+':'+i;
 if(sizes[id]){th.style.width=sizes[id]+'px';th.style.minWidth=sizes[id]+'px'}
 const grip=document.createElement('span');grip.className='alca-coluna';grip.title='Arraste para alterar a largura da coluna';grip.setAttribute('aria-hidden','true');th.append(grip);
 grip.addEventListener('pointerdown',e=>{e.preventDefault();e.stopPropagation();const x=e.clientX,w=th.getBoundingClientRect().width;grip.setPointerCapture(e.pointerId);const move=ev=>{const n=Math.max(65,Math.min(900,w+ev.clientX-x));th.style.width=n+'px';th.style.minWidth=n+'px';sizes[id]=Math.round(n)};const stop=()=>{grip.removeEventListener('pointermove',move);grip.removeEventListener('pointerup',stop);grip.removeEventListener('pointercancel',stop);try{localStorage.setItem(key,JSON.stringify(sizes))}catch{}};grip.addEventListener('pointermove',move);grip.addEventListener('pointerup',stop);grip.addEventListener('pointercancel',stop)})})})}
const observer=new MutationObserver(()=>{if(!document.hidden)requestAnimationFrame(apply)});document.addEventListener('DOMContentLoaded',()=>{apply();observer.observe(document.querySelector('#conteudo'),{childList:true,subtree:false});observer.observe(document.querySelector('#tabs'),{attributes:true,subtree:true,attributeFilter:['class']});});
})();
