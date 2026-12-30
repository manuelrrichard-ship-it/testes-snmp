'use strict';
const nome='ngs-plantao-127';
const publicos=['/','/painel.js','/painel.css','/app.webmanifest','/icone192.png','/icone512.png'];
self.addEventListener('install',e=>e.waitUntil(caches.open(nome).then(c=>c.addAll(publicos))));
self.addEventListener('activate',e=>e.waitUntil((async()=>{
  for(const k of await caches.keys())if(k.startsWith('ngs-plantao-')&&k!==nome)await caches.delete(k);
  await self.clients.claim();
})()));
self.addEventListener('fetch',e=>{
  const req=e.request,u=new URL(req.url);
  if(req.method!=='GET'||u.origin!==self.location.origin||u.search||req.headers.has('Authorization')||!publicos.includes(u.pathname))return;
  e.respondWith(fetch(req).catch(async()=>await (await caches.open(nome)).match(req)||Response.error()));
});
self.addEventListener('notificationclick',e=>{
  e.notification.close();
  e.waitUntil((async()=>{
    const janelas=await self.clients.matchAll({type:'window'});
    if(janelas.length)return janelas[0].focus();
    return self.clients.openWindow('/');
  })());
});
