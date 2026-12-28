'use strict';
function resolverMibs(texto){
  const bases=new Map(Object.entries({iso:'1',org:'1.3',dod:'1.3.6',internet:'1.3.6.1',directory:'1.3.6.1.1',mgmt:'1.3.6.1.2',
    'mib-2':'1.3.6.1.2.1',system:'1.3.6.1.2.1.1',interfaces:'1.3.6.1.2.1.2',experimental:'1.3.6.1.3',private:'1.3.6.1.4',
    enterprises:'1.3.6.1.4.1',snmpV2:'1.3.6.1.6',transmission:'1.3.6.1.2.1.10'}));
  const declaracoes=[],erros=new Set();
  const limpo=texto.replace(/"(?:""|[^"])*"|--[^\r\n]*/g,' ');
  const tiposNumericos=new Set(['INTEGER','Integer32','Unsigned32','Gauge','Gauge32','Counter','Counter32','Counter64','TimeTicks']);
  const aliases=new Map();
  for(const m of limpo.matchAll(/(?:^|\n)\s*([A-Za-z][\w-]*)\s*::=\s*TEXTUAL-CONVENTION\b([\s\S]{0,4000}?)(?=\bSYNTAX\s+[\w-]+)/g)){
    const fim=limpo.slice(m.index+m[0].length).match(/^SYNTAX\s+([\w-]+)/);
    if(fim)aliases.set(m[1],fim[1]);
  }
  for(const m of limpo.matchAll(/(?:^|\n)\s*([A-Z][\w-]*)\s*::=\s*(INTEGER|Integer32|Unsigned32|Gauge32|Counter32|Counter64|TimeTicks)\b/g))
    aliases.set(m[1],m[2]);
  for(let i=0;i<32;i++){
    let mudou=false;
    for(const [nome,base] of aliases)if(tiposNumericos.has(base)&&!tiposNumericos.has(nome)){tiposNumericos.add(nome);mudou=true;}
    if(!mudou)break;
  }
  for(const bloco of limpo.split('::=').map((x,i,a)=>[x,a[i+1]])){
    if(!bloco[1])continue;
    const id=[...bloco[0].matchAll(/\b([A-Za-z][\w-]*)\s+(OBJECT-TYPE|OBJECT IDENTIFIER|MODULE-IDENTITY|OBJECT-IDENTITY)\b/g)].at(-1);
    const valor=bloco[1].match(/^\s*\{([^}]{1,600})\}/);
    if(!id||!valor)continue;
    const tipo=bloco[0].match(/\bSYNTAX\s+([\w-]+)/)?.[1];
    const numerico=id[2]==='OBJECT-TYPE' && tiposNumericos.has(tipo)
      && !/\b(?:MAX-ACCESS|ACCESS)\s+(?:not-accessible|accessible-for-notify|write-only)/.test(bloco[0]);
    declaracoes.push({nome:id[1],partes:valor[1].trim().split(/\s+/),numerico});
    if(declaracoes.length>6000)throw Error('Divida os módulos em lotes menores.');
  }
  for(let rodada=0;rodada<64;rodada++){
    let progresso=false;
    for(const d of declaracoes){
      if(d.oid)continue;
      let partes=d.partes.map((p,i)=>p.match(/^(?:[\w-]+\()?(\d+)\)?$/)?.[1]??(i===0?bases.get(p):undefined));
      if(partes.some(p=>p==null))continue;
      const oid=partes.join('.');
      if(oid.length>256)continue;
      if(bases.has(d.nome)&&bases.get(d.nome)!==oid)erros.add(d.nome);
      bases.set(d.nome,oid);d.oid=oid;progresso=true;
    }
    if(!progresso)break;
  }
  if(erros.size)throw Error('Conflito de símbolos. Importe módulos compatíveis separadamente.');
  const canais=declaracoes.filter(d=>d.numerico&&d.oid?.startsWith('1.3.')).map(d=>({nome:d.nome,oid:d.oid,indice:'',unidade:'',fator:1}));
  return {canais,pendentes:declaracoes.filter(d=>!d.oid).length};
}
function importarMibs(){
  let canais=[];
  const escolher=()=>[...$('form').querySelectorAll('[data-canal]:checked')].map(el=>{
    const i=+el.dataset.canal,c=canais[i],valor=k=>$('mib'+k+i).value.trim();
    const n=k=>valor(k)===''?null:Number(valor(k));
    if(!/^\d+(\.\d+)*$/.test(valor('indice')))throw Error('Informe 0 para escalar ou o índice da tabela.');
    return {...c,indice:valor('indice'),fator:n('fator'),unidade:valor('unidade'),minimo:n('min'),maximo:n('max')};
  });
  modal('Biblioteca SNMP','<p>Selecione a MIB e suas dependências, ou um perfil JSON exportado. Revise cada OID e informe o índice antes de salvar.</p>'+
    '<input class="larga" id="mibArquivos" type="file" multiple accept=".mib,.txt,.my,.json">'+campo('grupo','Sensor multicanal','','text','required maxlength="32"')+
    num('intervalo','Intervalo em segundos',60,'min="5" max="86400" required')+
    '<fieldset class="isp-lote larga"><legend>Alvos SNMP</legend>'+estado.ativos.filter(a=>a.snmp).map(a=>'<label><input type="checkbox" data-mib-alvo="'+esc(a.id)+'" '+(a.id===sel?'checked':'')+'>'+esc(a.nome)+'</label>').join('')+
    '</fieldset><div class="linha"><input type="search" id="mibFiltro" placeholder="Nome ou OID"><button type="button" id="mibPerfil">Exportar perfil</button></div>'+
    '<p id="mibInfo"></p><div class="larga" id="mibLista"></div>',async v=>{
      const alvos=[...$('form').querySelectorAll('[data-mib-alvo]:checked')].map(x=>x.dataset.mibAlvo);
      const itens=escolher().map(({nome,oid,indice,fator,unidade,minimo,maximo})=>({nome,oid:oid+'.'+indice,fator,unidade,minimo,maximo}));
      if(itens.some(x=>!Number.isFinite(x.fator)||x.fator===0))throw Error('Confira o fator de cada canal.');
      if(!itens.length||!alvos.length)throw Error('Escolha canais e equipamentos.');
      await api('biblioteca',{...v,alvos,canais:itens});
    });
  $('mibArquivos').onchange=async e=>{
    canais=[];$('mibLista').replaceChildren();
    try{
      const arquivos=[...e.target.files];
      if(!arquivos.length||arquivos.length>24||arquivos.reduce((s,f)=>s+f.size,0)>2097152)throw Error('Selecione até 24 arquivos com 2 MB no total.');
      const texto=(await Promise.all(arquivos.map(f=>f.text()))).join('\n');
      const perfil=arquivos.length===1&&arquivos[0].name.toLowerCase().endsWith('.json');
      const r=perfil?{canais:JSON.parse(texto),pendentes:0}:resolverMibs(texto);
      if(!Array.isArray(r.canais)||!r.canais.length||r.canais.length>2000||r.canais.some(c=>typeof c?.nome!=='string'||typeof c.oid!=='string'))throw Error('Use um perfil válido ou módulos com até 2000 objetos numéricos resolvidos.');
      canais=r.canais;
      $('mibInfo').textContent=canais.length+' canais · '+r.pendentes+' declarações sem referência resolvida';
      const entrada=(k,i,v,t='number')=>'<input aria-label="'+k+'" id="mib'+k+i+'" type="'+t+'" step="any" value="'+esc(v??'')+'">';
      $('mibLista').innerHTML=tabelaHtml(['Usar','Objeto','OID base','Índice','Fator','Unidade','Mín.','Máx.'],canais.map((c,i)=>[
        ()=>'<input type="checkbox" data-canal="'+i+'" '+(perfil?'checked':'')+'>',c.nome,c.oid,()=>entrada('indice',i,c.indice,'text')+'<button type="button" data-indices="'+i+'">Ler índices</button>',()=>entrada('fator',i,c.fator??1),
        ()=>entrada('unidade',i,c.unidade,'text'),()=>entrada('min',i,c.minimo),()=>entrada('max',i,c.maximo)]));
    }catch(err){$('erro').textContent=err.message;}
  };
  $('mibLista').onclick=async e=>{
    const b=e.target.closest('[data-indices]');if(!b)return;
    const i=Number(b.dataset.indices), selecionados=[...$('form').querySelectorAll('[data-mib-alvo]:checked')];
    if(selecionados.length!==1){$('erro').textContent='Selecione exatamente um equipamento para descobrir índices.';return;}
    const a=selecionados[0].dataset.mibAlvo;
    b.disabled=true;$('erro').textContent='';
    try{
      const r=await api('mib-indices',{alvo:a,oid:canais[i].oid});
      if(!r.indices.length)throw Error('Nenhuma instância numérica encontrada.');
      if(!b.isConnected)return;
      const anterior=b.parentElement.querySelector('select');anterior?.remove();
      const s=document.createElement('select');s.setAttribute('aria-label','Índices encontrados');
      for(const k of ['',...r.indices]){const o=document.createElement('option');o.value=k;o.textContent=k||'Escolher índice';s.append(o);}
      s.onchange=()=>{if(s.value)$('mibindice'+i).value=s.value;};b.parentElement.append(s);
      if(r.parcial)$('mibInfo').textContent='Até 256 instâncias consultadas. Resultado possivelmente parcial.';
    }catch(err){$('erro').textContent=err.message;}finally{b.disabled=false;}
  };
  $('mibFiltro').oninput=e=>{for(const tr of $('mibLista').querySelectorAll('tbody tr'))tr.hidden=!tr.textContent.toLowerCase().includes(e.target.value.toLowerCase());};
  $('mibPerfil').onclick=()=>{
    try{
      const lista=escolher();if(!lista.length)throw Error('Escolha pelo menos um canal.');
      const a=document.createElement('a');a.href=URL.createObjectURL(new Blob([JSON.stringify(lista,null,2)],{type:'application/json'}));
      a.download='perfil-snmp.json';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),5000);
    }catch(e){$('erro').textContent=e.message;}
  };
}
function gruposDeCanais(linhas){
  const grupos=new Map();
  for(const x of linhas)if(x.s.grupoCanal){
    if(!grupos.has(x.s.grupoCanal))grupos.set(x.s.grupoCanal,[]);
    grupos.get(x.s.grupoCanal).push(x);
  }
  return [...grupos].map(([grupo,itens])=>{
    const pior=['Critico','Aviso','SemDados','Dependente','Pausado','Aguardando','Saudavel'].find(e=>itens.some(x=>x.estado===e));
    return '<details><summary>'+esc(grupo)+' · '+itens.length+' canais · '+nivel(pior||'SemDados')+'</summary>'+
      tabelaHtml(['Canal','Valor','Estado','Ações'],itens.map(x=>[x.s.rotulo,leitura(x),()=>nivel(x.estado),()=>botao('Histórico','historico',x.s.id)+botao('Limites','limites',x.s.id)]))+'</details>';
  }).join('');
}
