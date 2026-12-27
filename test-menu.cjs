const {chromium}=require(process.env.KPAX_PLAYWRIGHT || 'playwright');
const assert=require('node:assert/strict');
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM || '/usr/bin/chromium',args:['--no-sandbox']});
 try{
 const p=await b.newPage({viewport:{width:1360,height:550}});
 const errors=[];p.on('pageerror',e=>errors.push(e.message));
 const card=(id,title,type)=>'<div class="card" data-id="'+id+'" data-type="'+type+'"><div class="cardPadder"><div class="cardImageContainer"></div></div><div class="cardText">'+title+'</div></div>';
 const html='<title>Netflin</title><style>body{background:#111;color:white;font:16px sans-serif}.row{display:flex;gap:12px;margin:12px}.card{width:320px}.cardPadder{position:relative;padding-bottom:56.25%}.cardImageContainer{position:absolute;inset:0;background:#333}</style><div class="row">'+card('a','Filmes','CollectionFolder')+card('b','KPAX.TV','Channel')+card('c','Séries','CollectionFolder')+'</div><div class="row">'+card('d','KPAX.TV FREE','Video')+card('e','KPAX.TV PRO','Video')+'</div>';
 let state='live',custom=false;
 await p.route('http://test.local/**',route=>{
  if(route.request().url().endsWith('/library-art'))return custom?route.fulfill({path:'logo.jpg',contentType:'image/jpeg'}):route.fulfill({status:204});
  if(!route.request().url().includes('preview/'))return route.fulfill({contentType:'text/html',body:html});
  assert.equal(route.request().headers().authorization,'MediaBrowser Token="fixture"');
  if(state==='error')return route.fulfill({status:503});
  return route.fulfill({contentType:'image/png',headers:{'X-KPAX-Live':state==='live'?'1':'0'},body:Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==','base64')})
 });
 await p.goto('http://test.local/');
 await p.evaluate(()=>{window.ApiClient={accessToken:()=> 'fixture',getCurrentUserId:()=> 'a',getUrl:p=>'/'+p}});
 await p.addScriptTag({path:'menu.js'});
 await p.waitForTimeout(500);
 assert.equal(await p.locator('.kpaxWide').count(),3);
 assert.equal(await p.locator('.kpaxCinema .kpaxLibrary').count(),1);
 assert.ok((await p.locator('[data-id=b]').boundingBox()).x<(await p.locator('[data-id=a]').boundingBox()).x);
 const rect=await p.locator('[data-id=d] .cardImageContainer').boundingBox();
 assert(Math.abs(rect.width/rect.height-16/9)<0.02);
 console.log('cards',rect);
 assert.equal(await p.locator('[data-live]').count(),2);
 for(state of ['offline','error']){
  await p.evaluate(()=>document.dispatchEvent(new Event('visibilitychange')));
  await p.waitForTimeout(300);
  assert.equal(await p.locator('[data-live]').count(),0);
  assert.equal(await p.locator('.kpaxArt img').count(),state==='error'?0:2);
 }
 assert.equal(await p.locator('.kpaxArt').count(),3);
 await p.evaluate(()=>{
  document.body.insertAdjacentHTML('beforeend','<section id="myPreferencesMenuPage"><a class="emby-button lnkUserProfile listItem-border" href="#/profile">Perfil</a></section>');
 });
 await p.waitForSelector('a.emby-button.kpaxAccount.listItem-border');
 assert.equal(await p.locator('.lnkUserProfile').count(),1);
 assert.equal(await p.locator('.kpaxAccount').count(),1);
 custom=true;
 await p.evaluate(()=>window.dispatchEvent(new Event('kpax-art-changed')));
 await p.waitForSelector('.kpaxLibrary [data-custom]');
 assert.equal(await p.locator('[data-custom]').evaluate(el=>getComputedStyle(el).fontSize),'0px');
 custom=false;
 await p.evaluate(()=>window.dispatchEvent(new Event('kpax-art-changed')));
 await p.waitForSelector('[data-custom]',{state:'detached'});
 await p.evaluate(()=>{document.title='Jellyfin';document.body.append(document.createElement('div'))});
 await p.waitForSelector('.kpaxCinema',{state:'detached'});
 assert.match(await p.locator('.kpaxLibrary .kpaxArt').evaluate(el=>getComputedStyle(el).backgroundImage),/logo.jpg/);
 assert.deepEqual(errors,[]);
 console.log('web ok');
 }finally{await b.close()}
})()