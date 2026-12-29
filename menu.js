(()=>{
'use strict';
if(window.kpaxMenu07)return;
window.kpaxMenu07=true;
let polling=false,until=0,player=null,generation=0,dismiss=null;
function leavePlayer(){
 generation++;player=null;until=0;if(dismiss)dismiss();
}
function visiblePlayer(){
 return player && player.isConnected && !player.closest('[hidden],.hide,[aria-hidden="true"]') &&
  player.getClientRects().length>0 && getComputedStyle(player).visibility!=='hidden';
}
function checkPlayer(){if(player&&!visiblePlayer())leavePlayer()}
new MutationObserver(checkPlayer).observe(document.documentElement,{
 childList:true,subtree:true,attributes:true,attributeFilter:['class','hidden','aria-hidden','style']
});
window.addEventListener('pagehide',leavePlayer);
window.addEventListener('hashchange',()=>{
 if(!/videoplayer|videoosd/i.test(location.hash))leavePlayer();
});
document.addEventListener('ended',e=>{if(e.target===player)leavePlayer()},true);
async function notice(){
 const api=window.ApiClient;
 const expected=generation;
 if(!visiblePlayer()||polling||Date.now()>until||!(api && api.accessToken && api.accessToken()))return;
 polling=true;
 try{
  const url=new URL(api.getUrl('Kpax/notice'),location.href);
  if(url.origin!==location.origin)return;
  const token=api.accessToken();
  const r=await fetch(url,{headers:{Authorization:'MediaBrowser Token="'+token+'"'},redirect:'error',cache:'no-store',signal:AbortSignal.timeout(6000)});
  if(!r.ok)return;
  const {message}=await r.json();
  if(!message||api.accessToken()!==token||expected!==generation||!visiblePlayer())return;
  if(dismiss)dismiss();
  const box=document.createElement('div');
  box.setAttribute('role','alert');
  box.style.cssText='position:fixed;z-index:2147483647;left:50%;transform:translateX(-50%);top:9%;width:min(86vw,32em);box-sizing:border-box;padding:1.2em;background:#111;color:white;border-left:5px solid #e50914;border-radius:6px;box-shadow:0 6px 26px #0009;font:16px/1.5 system-ui';
  const heading=document.createElement('strong');heading.textContent='KPAX.TV · Sessão encerrada';
  box.append(heading,document.createElement('br'),message);
  // Use the top layer for fullscreen, but tie its lifetime to this player.
  document.body.append(box);
  if(box.showPopover){
   box.popover='manual';
   box.style.cssText+=';margin:0;right:auto;bottom:auto;border:0;border-left:5px solid #e50914';
   box.showPopover();
  }
  const close=()=>{clearTimeout(timer);box.remove();dismiss=null};
  dismiss=close;
  const timer=setTimeout(close,35000);
  box.onclick=close;
 }catch(err){}finally{polling=false}
}
document.addEventListener('playing',e=>{if(e.target.tagName==='VIDEO'){if(player!==e.target){leavePlayer();player=e.target}until=Date.now()+30000;notice()}},true);
setInterval(()=>{
 checkPlayer();
 if(player&&!player.paused&&!player.ended)until=Date.now()+30000;
 notice();
},5000);
function mount(){
 const profile=document.querySelector('#myPreferencesMenuPage .lnkUserProfile');const section=profile && profile.parentElement;
 if(!section||section.querySelector('.kpaxAccount'))return;
 const b=document.createElement('a');
 b.className=profile.className;
 b.classList.remove('lnkUserProfile');
 b.classList.add('kpaxAccount','listItem-border');
 b.href='#';b.setAttribute('role','button');
 Object.assign(b.style,{display:'block',margin:'0',padding:'0'});
 b.innerHTML='<div class="listItem"><span class="material-icons listItemIcon listItemIcon-transparent link" aria-hidden="true"></span><div class="listItemBody"><div class="listItemBodyText">KPAX.TV — Discord</div></div></div>';
 b.onclick=e=>{e.preventDefault();e.stopPropagation();openAccount()};
 b.onkeydown=e=>{if(e.key===' '){e.preventDefault();b.click()}};
 profile.after(b);
}
function openAccount(){
 if(document.getElementById('kpaxAccountDialog'))return;
 const dlg=document.createElement('dialog');
 dlg.id='kpaxAccountDialog';
 dlg.style.cssText='background:#181d24;color:#fafafa;width:min(26rem,82vw);padding:1.5em;border:1px solid #ffffff24;border-radius:16px;box-shadow:0 12px 64px #0009;line-height:1.45;overflow-wrap:anywhere';
 dlg.setAttribute('aria-labelledby','kpaxTitle');
 dlg.innerHTML=`<style>#kpaxAccountDialog::backdrop{background:#000a}#kpaxAccountDialog button{font:inherit;color:white;border:0;border-radius:6px;padding:.65em 1em;margin:.3em .4em .3em 0;cursor:pointer;background:#394452}#kpaxAccountDialog button:disabled{opacity:.55}#kpaxAccountDialog [data-primary]{background:#126a80}#kpaxAccountDialog [data-remove]{background:#973c45}#kpaxAccountDialog [hidden]{display:none}</style>
 <h2 id="kpaxTitle" style="margin:0">KPAX.TV — Discord</h2>
 <p data-state role="status">A consultar a tua conta…</p>
 <div data-empty hidden><p>Gera um código e usa o comando no Discord da KPAX.TV. Envia o código em privado a um administrador para associar a tua conta Discord.</p>
 <button data-primary>Gerar código de associação</button>
 <div data-code hidden><code style="display:block;padding:.8em;background:#0c1116;user-select:all"></code><p data-time></p><small>Não partilhes o código. Um novo código invalida o anterior.</small></div></div>
 <div data-linked hidden><p data-user dir="auto"></p><p data-roles></p>
 <button data-ask>Desassociar conta</button>
 <div data-confirm hidden><p>Vais perder o acesso aos canais em todos os dispositivos desta conta Jellyfin. Continuar?</p><button data-remove>Confirmar desassociação</button><button data-cancel>Cancelar</button></div></div>
 <p data-error role="alert" style="color:#ffb5ad"></p>
 <button data-close>Fechar</button>`;
 document.body.append(dlg);
 const el=k=>dlg.querySelector('[data-'+k+']'), api=window.ApiClient;
 dlg.showModal();
 const token=(api && api.accessToken && api.accessToken());
 let end=0,poll=0,version=0;
 function close(){dlg.close()}
 el('close').onclick=close;
 const clock=setInterval(()=>{
  if(!end)return;
  const n=Math.max(0,Math.ceil((end-Date.now())/1000));
  el('time').textContent='Expira em '+Math.floor(n/60)+':'+String(n%60).padStart(2,'0');
  if(!n){clearCode();el('state').textContent='Código expirado. Gera um novo código.'}
 },500);
 function clearCode(){end=0;clearInterval(poll);el('code').hidden=true;dlg.querySelector('code').textContent=''}
 addEventListener('hashchange',close);
 dlg.onclose=()=>{version++;clearInterval(clock);clearCode();removeEventListener('hashchange',close);dlg.remove()};
 async function call(path,method='GET'){
  if(!token||api!==window.ApiClient||api.accessToken()!==token)throw Error('Inicia sessão novamente.');
  const url=new URL(api.getUrl('Kpax/'+path),location.href);
  if(url.origin!==location.origin)throw Error('Abre o Jellyfin Web no próprio servidor.');
  const r=await fetch(url,{method,headers:{Authorization:'MediaBrowser Token="'+token+'"'},cache:'no-store',redirect:'error',signal:AbortSignal.timeout(8000)});
  if(r.status===409)throw Error('Já existe uma associação. Fecha e volta a abrir esta janela.');
  if(!r.ok)throw Error('Não foi possível concluir o pedido. Tenta novamente.');
  return r.status===204?{}:r.json();
 }
 async function refresh(){
  const v=version;
  try{
   const a=await call('account');
   if(v!==version||!dlg.open)return;
   el('error').textContent='';
   el('empty').hidden=a.linked;el('linked').hidden=!a.linked;
   el('state').textContent=a.linked?'● Associado':end?'A aguardar associação':'○ Não associado';
   el('state').style.color=a.linked?'#65e0ba':'#f5c46e';
   if(a.linked){
    const paired=!!end;clearCode();if(paired)el('error').textContent='Atualiza a página para ver os canais disponíveis.';
    el('user').textContent=a.display||'Discord · ID '+a.discordId;
    el('roles').textContent=a.fresh?['FREE','PRO'].map(k=>k+' — '+(a[k.toLowerCase()]?'com acesso':'sem acesso')).join('   ·   '):'A aguardar validação dos cargos pelo Discord.';
   }
  }catch(e){if(v===version){el('error').textContent=e.message;el('state').textContent='Estado indisponível'}}
 }
 el('primary').onclick=async()=>{
  const v=++version;
  el('primary').disabled=true;el('error').textContent='';clearCode();
  try{
   const a=await call('pair','POST');
   if(v!==version||!dlg.open)return;
   end=Date.now()+a.seconds*1000;
   el('time').textContent='Expira em 5:00';
   el('state').textContent='A aguardar associação';
   dlg.querySelector('code').textContent='/jellyfin associar codigo:'+a.code;
   el('code').hidden=false;el('primary').textContent='Gerar novo código';
   poll=setInterval(refresh,5000);
  }catch(e){el('error').textContent=e.message}finally{el('primary').disabled=false}
 };
 function confirmMode(on){el('ask').hidden=on;el('confirm').hidden=!on}
 el('ask').onclick=()=>confirmMode(true);
 el('cancel').onclick=()=>confirmMode(false);
 el('remove').onclick=async()=>{
  ++version;el('remove').disabled=true;
  try{await call('unlink','POST');confirmMode(false);await refresh()}catch(e){el('error').textContent=e.message}finally{el('remove').disabled=false}
 };
 refresh();
}
new MutationObserver(mount).observe(document.documentElement,{childList:true,subtree:true});mount();
})();
// Jellyfin Web cards only. Never alter global sorting or the selected skin.
(()=>{
 const assetBase=new URL('.',(document.currentScript && document.currentScript.src)||new URL('../Kpax/menu.js',location.href));
 const style=document.createElement('style');
 style.textContent=`
 .kpaxLibrary{order:-1!important}
 .kpaxWide .cardPadder{width:100%!important;height:auto!important;aspect-ratio:16/9!important;padding:0!important;box-sizing:border-box!important}
 .kpaxWide .cardImageContainer{aspect-ratio:16/9!important;width:100%!important;height:auto!important}
 .kpaxWide:not(.kpaxLibrary){width:clamp(16rem,26vw,28rem)!important;max-width:100%!important}
 .kpaxWide .cardImageContainer{background:#121822!important;overflow:hidden}
 .kpaxArt{position:absolute;top:0;right:0;bottom:0;left:0;inset:0;pointer-events:none;display:flex;align-items:center;justify-content:center;flex-direction:column;background:radial-gradient(ellipse at 75% 10%,#24516a,transparent 65%),#0b111c;color:white;font:800 1.32em/1.1 system-ui;isolation:isolate}
 .kpaxArt[data-key=pro]{background:radial-gradient(ellipse at 75% 10%,#684b26,transparent 65%),#17120e}
 @supports not (aspect-ratio:16/9){
  button.kpaxWide .cardPadder{padding-bottom:56.25%!important}
  button.kpaxWide .cardImageContainer{height:100%!important}
 }
 .kpaxArt small{font-size:.52em;letter-spacing:.24em;margin-top:.7em}
 .kpaxArt img{position:absolute;top:0;left:0;inset:0;width:100%;height:100%;object-fit:contain!important;background:#000!important}
 .kpaxArt[data-live] img{object-fit:cover!important}
 .kpaxWide:not(.kpaxLibrary) :is(.playedIndicator,.playedIndicatorContainer,.playstatebutton,.playstateButton,.itemProgressBar,.cardProgressBar,[data-action="markplayed"],[data-action="markunplayed"]){display:none!important}
 .kpaxArt[data-live]::after{content:'EM DIRETO';position:absolute;left:5%;top:9%;font:700 11px system-ui;background:#c71524;color:white;padding:4px 7px;border-radius:3px}
 @font-face{font-family:KpaxBebas;src:url("${assetBase}BebasNeue.ttf") format("truetype");font-style:normal;font-weight:400;font-display:swap}
 .kpaxLibrary .cardImageContainer{container-type:inline-size}
 .kpaxArt[data-key=library]{background:#090a0d url("${assetBase}logo.jpg") center/cover no-repeat;font-size:0}
 .kpaxArt[data-key=library] small{display:none}
 .kpaxLibrary .kpaxArt[data-custom]{background:var(--kpax-image) center/cover no-repeat!important;font-size:0!important}
 .kpaxLibrary .kpaxArt[data-custom]::after{display:none!important}
 .kpaxCinema .kpaxArt[data-key=library]{
  background:linear-gradient(90deg,#101010 0%,#101010 19%,rgba(16,16,16,.91) 26%,rgba(16,16,16,.36) 42%,transparent 65%),linear-gradient(0deg,#0007,transparent 46%),#101010 url("${assetBase}sports.jpg") center/cover no-repeat;
  color:#fff;box-sizing:border-box;align-items:flex-start;justify-content:flex-end;
  padding:0 0 6.65% 6.1%;font:400 2.6rem/1 KpaxBebas,Impact,sans-serif;font-size:13cqw;
  letter-spacing:0;text-shadow:0 1px 5px #0008;font-synthesis:none;
 }
 .kpaxCinema .kpaxArt[data-key=library]::after{
  content:'';position:absolute;left:6.1%;bottom:10.4%;width:20%;height:2px;height:max(1px,.56cqw);
  background:linear-gradient(90deg,#ed0014 0%,#ca0012 20%,rgba(224,0,20,0) 100%);
 }
 .kpaxCinema .kpaxArt[data-key=library] small{display:none}
 .kpaxCinema .kpaxLibrary .cardText{display:none}
 @media(max-width:640px){.kpaxWide:not(.kpaxLibrary){width:100%!important}}
 `;
 document.head.append(style);
 const states=new Map();
 let scheduled=false;
 function removeImage(art){const img=art.querySelector('img');if(img)img.remove()}
 function reset(tile){
  const state=states.get(tile);
  if(state){if(state.ctrl)state.ctrl.abort();if(state.blob)URL.revokeObjectURL(state.blob);state.art.remove()}
  states.delete(tile);tile.classList.remove('kpaxLibrary','kpaxWide');
 }
 function prepare(key,origin){
  if(document.hidden||(navigator.connection && navigator.connection.saveData)||!['free','pro'].includes(key))return;
  if(!origin||!/^https:\/\/[a-z0-9.-]+$/.test(origin))return;
  const href=origin;
  if(document.head.querySelector('link[rel="preconnect"][href="'+href+'"]'))return;
  const link=document.createElement('link');
  link.rel='preconnect';link.crossOrigin='anonymous';link.setAttribute('href',href);
  document.head.append(link);
  setTimeout(()=>link.remove(),30000);
 }
 async function artwork(t,s){
  if(!(window.ApiClient && ApiClient.accessToken && ApiClient.accessToken()))return;
  const url=new URL(ApiClient.getUrl('Kpax/library-art'),location.href);
  if(url.origin!==location.origin)return;
  if(s.ctrl)s.ctrl.abort();
  const ctrl=s.ctrl=new AbortController(),timeout=setTimeout(()=>ctrl.abort(),8000);
  try{
   const r=await fetch(url,{headers:{Authorization:'MediaBrowser Token="'+ApiClient.accessToken()+'"'},signal:ctrl.signal,redirect:'error',cache:'no-store'});
   if(r.status!==204&&(!r.ok||r.headers.get('Content-Type')!=='image/jpeg'))return;
   const data=r.status===204?null:await r.blob();
   if(states.get(t)!==s||ctrl.signal.aborted)return;
   if(s.blob)URL.revokeObjectURL(s.blob);
   s.blob=data?URL.createObjectURL(data):null;
   if(data)s.art.setAttribute('data-custom','');else s.art.removeAttribute('data-custom');
   if(data)s.art.style.setProperty('--kpax-image','url("'+s.blob+'")');
   else s.art.style.removeProperty('--kpax-image');
  }catch(err){}finally{clearTimeout(timeout)}
 }
 window.addEventListener('kpax-art-changed',()=>{for(const [t,s] of states)if(s.key==='library')artwork(t,s)});
 async function refresh(t,s){
  if(s.key==='library'||s.busy||document.hidden)return;
  const api=window.ApiClient;
  if(!(api && api.accessToken && api.accessToken()))return;
  s.busy=true;
  const ctrl=s.ctrl=new AbortController(),timeout=setTimeout(()=>ctrl.abort(),8500);
  try{
   const url=new URL(api.getUrl('Kpax/preview/'+s.key),location.href);
   if(url.origin!==location.origin)throw Error();
   const r=await fetch(url,{headers:{Authorization:'MediaBrowser Token="'+api.accessToken()+'"'},signal:ctrl.signal,redirect:'error',cache:'no-store'});
   if(r.status===404||r.status===403){throw Error()}
   if(!r.ok||!/^image\/(png|jpeg)/i.test(r.headers.get('Content-Type')||''))throw Error();
   const data=await r.blob();
   if(states.get(t)!==s)return;
   const img=new Image();img.alt='KPAX.TV '+s.key.toUpperCase();
   if(s.blob)URL.revokeObjectURL(s.blob);
   s.blob=img.src=URL.createObjectURL(data);
   if(img.decode)await img.decode();
   if(states.get(t)!==s)return;
   removeImage(s.art);s.art.append(img);
   const live=r.headers.get('X-KPAX-Live')==='1';
   if(live)s.art.setAttribute('data-live','');else s.art.removeAttribute('data-live');
   if(live)prepare(s.key,r.headers.get('X-KPAX-Media-Origin'));
  }catch(err){
   s.art.removeAttribute('data-live');removeImage(s.art);
  }finally{clearTimeout(timeout);s.busy=false}
 }
 function cardKey(t){
   const text=t.querySelector('.cardText-primary,.cardText:not(.secondary),.cardDefaultText');
   const title=(t.getAttribute('aria-label')||(text && text.textContent)||t.dataset.name||t.title||'').trim();
   return ({'KPAX.TV':'library','KPAX.TV FREE':'free','KPAX.TV PRO':'pro'})[title];
 }
 // Legacy Web: forward only ordinary channel navigation to Jellyfin's own
 // play button. Keep selection, menus, favorites and modified clicks intact.
 document.addEventListener('click',e=>{
  if(e.defaultPrevented||e.button!==0||e.altKey||e.shiftKey||e.ctrlKey||e.metaKey)return;
  const target=e.target;
  const t=target.closest && target.closest('.card[data-id]');
  if(!t||!['free','pro'].includes(cardKey(t))||!/^(Video|ChannelVideoItem)$/i.test(t.dataset.type||''))return;
  // Jellyfin Web TV renders the card itself as a focusable button.
  const button=target.closest('button');
  if((button && button!==t)||t.closest('.withMultiSelect,.itemSelectionPanel,.selectionMode')||
     target.closest('input,select,textarea,label,.cardOverlayButton,[role="checkbox"],[contenteditable="true"]'))return;
  const control=target.closest('[data-action]');
  const action=control && control.dataset.action;
  if(action&&!['link','details'].includes(action))return;
  const play=t.querySelector('button[data-action="play"],button.cardOverlayFab-primary[data-action="resume"]');
  if(!play){
   // Mobile cards may omit the overlay button. Jellyfin's itemsContainer
   // reads data-action while this same click bubbles, preserving the chosen player.
   const link=target.closest('.itemAction');
   if(!link||!t.contains(link)||(!t.closest('.itemsContainer') && !t.matches('button.itemAction'))||
      !['link','details'].includes(link.dataset.action)||link.getAttribute('aria-disabled')==='true')return;
   const previous=link.dataset.action;
   link.dataset.action='play';
   e.preventDefault();
   setTimeout(()=>{if(link.dataset.action==='play')link.dataset.action=previous},0);
   return;
  }
  if(play.disabled||play.getAttribute('aria-disabled')==='true')return;
  e.preventDefault();
  e.stopImmediatePropagation();
  play.click();
 },true);
 function scan(){
  scheduled=false;
  const cinema=/netflin|jellyflix/i.test(document.title+' '+document.body.className)||
    !!document.querySelector('link[href*="jellyflix" i],style[id*="jellyflix" i],img[alt*="netflin" i]')||
    [...document.querySelectorAll('style')].some(s=>s!==style&&/jellyflix|netflin/i.test(s.textContent));
  document.documentElement.classList.toggle('kpaxCinema',cinema);
  for(const [t,s] of states)if(!t.isConnected||!s.art.isConnected)reset(t);
  for(const t of document.querySelectorAll('.card[data-id]')){
   const key=cardKey(t);
   const box=t.querySelector('.cardImageContainer');
   const identity=t.dataset.id+'|'+(window.ApiClient && ApiClient.getCurrentUserId && ApiClient.getCurrentUserId());
   const prev=states.get(t);
   if(prev&&prev.key===key&&prev.identity===identity)continue;
   if(prev)reset(t);
   if(!key||!box||!['library','free','pro'].includes(key))continue;
   if(key==='library'&&!/^(Channel|CollectionFolder|UserView)$/i.test(t.dataset.type||''))continue;
   if(key!=='library'&&!/^(Video|ChannelVideoItem)$/i.test(t.dataset.type||''))continue;
   t.classList.add('kpaxWide');
   if(key==='library')t.classList.add('kpaxLibrary');
   const art=document.createElement('span');art.className='kpaxArt';art.dataset.key=key;
   art.append('KPAX.TV');const sub=document.createElement('small');sub.textContent=key==='library'?'EMISSÕES':key.toUpperCase();art.append(sub);
   box.append(art);
   const state={art,key,identity};states.set(t,state);if(key==='library')artwork(t,state);else refresh(t,state);
  }
  for(const a of document.querySelectorAll('.headerTabs a,.headerTabs button,.tabsContainer .emby-tab-button')){
   if(a.textContent.trim()==='KPAX.TV')a.style.order='-1';
  }
 }
 function update(){if(!scheduled){scheduled=true;requestAnimationFrame(scan)}}
 function tick(){update();for(const [t,s] of states)if(t.isConnected&&t.getClientRects().length)refresh(t,s)}
 new MutationObserver(update).observe(document.body,{childList:true,subtree:true});
 setInterval(tick,45000);document.addEventListener('visibilitychange',tick);update();
})();
