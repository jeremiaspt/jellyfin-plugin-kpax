// Render the channel cards using the same bundled artwork and typeface as the library.
const {chromium}=require(process.env.PW || 'playwright');
const path=require('node:path');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM});
 try{
 const page=await browser.newPage({viewport:{width:800,height:1200}});
 await page.route('https://poster.invalid/**',r=>{
  const file=new URL(r.request().url()).pathname.slice(1);
  return ['sports.jpg','BebasNeue.ttf'].includes(file)
    ? r.fulfill({path:path.join(__dirname,file)}) : r.fulfill({contentType:'text/html',body:'<!doctype html>'});
 });
 await page.goto('https://poster.invalid/');
 for(const tier of ['free','pro']){
 const accent=tier==='free'?'#ff2639':'#ffbf43';
 await page.setContent(`<!doctype html><style>
 @font-face{font-family:Bebas;src:url('BebasNeue.ttf')}
 body{margin:0;background:#08090b;color:white;font:240px/1 Bebas;text-align:center;--accent:${accent}}
 header{position:relative;background:url('sports.jpg') right center/auto 100%;height:720px}
 header:after{content:'';position:absolute;inset:0;background:linear-gradient(transparent 45%,rgba(8,9,11,.40) 66%,#08090b 99%)}
 main{position:absolute;inset:565px 0 0;background:radial-gradient(ellipse at 50% 115%,${accent}38,transparent 65%)}
 svg{display:block;margin:auto;filter:drop-shadow(0 4px 12px #000b)}
 h1{margin:36px 0 0;font:232px/.93 Bebas;letter-spacing:-3px;text-shadow:0 6px 12px #0008}
 footer{color:var(--accent);font:160px/1 Bebas;letter-spacing:7px;display:flex;align-items:center;justify-content:center;gap:26px}
 footer:before,footer:after{content:'';width:140px;height:5px;background:linear-gradient(90deg,transparent,var(--accent));margin-bottom:20px}
 footer:after{transform:rotate(180deg)}
 </style><header></header><main>
 <svg width="244" height="180" viewBox="0 0 244 180" fill="none" stroke="white" stroke-width="16" stroke-linecap="round" stroke-linejoin="round">
 <path d="M206 61V45Q206 10 171 10H47Q12 10 12 45V135Q12 170 47 170H171Q206 170 206 135V119"/>
 <path d="M53 68l44 44m0-44l-44 44m70-44l44 44m0-44l-44 44m68-22h43"/>
 </svg><h1>KPAX.TV</h1><footer>${tier.toUpperCase()}</footer></main>`);
 await page.evaluate(async()=>{await document.fonts.ready;await document.fonts.load('232px Bebas');await Promise.all(['sports.jpg'].map(src=>{let i=new Image();i.src=src;return i.decode()}))});
 await page.screenshot({path:'poster-'+tier+'.jpg',quality:94});
 }
 }finally{await browser.close()}
})();