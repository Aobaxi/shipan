const fs=require('fs'),path=require('path'),assert=require('assert/strict');
const pw=require('playwright-core');
const dir=process.argv[2];
(async()=>{
 const browser=await pw.chromium.launch({headless:true});
 try{
 const page=await browser.newPage({viewport:{width:1220,height:810}});
 const errs=[];page.on('pageerror',e=>{console.error(e.message);errs.push(e.message)});
 page.setDefaultTimeout(3500);
 await page.route('https://shipan.local/',r=>r.fulfill({contentType:'text/html;charset=utf-8',body:fs.readFileSync(path.join(dir,'page.html'),'utf8')}));
 await page.addInitScript(()=>{
  let receive;
  const root='D:\\Downloads',docs='C:\\Documents';
  const drives=[{root:'C:\\',total:232152252453,free:3241525223,system:true},{root:'D:\\',label:'测试',total:128120123124,free:23661233555}];
  const samples=Array.from({length:120},(_,id)=>({id,day:'2026-12-12',group:id%2?'图纸与模型':'文档',path:root+(id%2?'\\下层':'')+'\\文件 '+id+' & <演示>.pdf',size:199923124+id}));
  window.sent=[];
  window.chrome??={};
  Object.defineProperty(window.chrome,'webview',{value:{
   addEventListener:(type,fn)=>receive=fn,
   postMessage:q=>{
    sent.push(q);
    const answer=v=>receive({data:{value:v,req:q.req}});
    setTimeout(()=>{
     if(q.cmd==='info')answer({drives,downloads:root,desktop:'C:\\Desktop',documents:docs,time:'15:20:01'});
     if(q.cmd==='scan')answer({key:q.mode,mode:q.mode,root:q.root,files:120,dirs:3,items:samples.map(x=>({...x,to:q.mode==='sort'?docs+'\\文件夹\\'+x.id:undefined})),folders:q.mode==='large'?[{path:root,direct:true,size:500},{path:root+'\\下层',size:500}]:[],bytes:1000,skipped:0,days:q.days,mb:q.mb});
     if(q.cmd==='history')answer({list:[{key:'k',mode:'cache',active:samples.slice(0,2),available:3378912,date:'2026-12-12 10:36:41'}]});
     if(q.cmd==='folder')answer('C:\\Example');
     if(q.cmd==='preview')answer({act:q.mode,plan:'plan',skipped:0,size:20000,items:q.ids.map(i=>({original:samples[i].path,to:docs+'\\测试',size:1234}))});
     if(q.cmd==='commit')answer({ok:1,act:'purge',bytes:1234,failed:0});
    },5);
   }
  }});
 });
 await page.goto('https://shipan.local/');
 const click=a=>page.locator('[data-a="'+a+'"]').first().click();
 const test=async(msg,fn)=>{await fn();console.log('PASS '+msg)};
 await page.waitForSelector('body[data-ready=yes]');
 await test('theme persists',async()=>{
  await click('theme:dark');await page.reload();await page.waitForSelector('body[data-ready=yes]');
  assert.equal(await page.locator('html').getAttribute('data-mode'),'dark');await click('theme:light');
 });
 await test('paging, select all filtered, query and clear',async()=>{
  await click('nav:cache');await click('next');assert.equal(await page.locator('.file').count(),60);
  await click('filter:文档');await page.check('#all');assert.equal(await page.evaluate(()=>S.selected.size),60);
  await page.fill('#query','文件 18 ');assert.equal(await page.locator('.file').count(),1);await click('clear');
  assert.equal(await page.evaluate(()=>S.selected.size),0);
 });
 await test('escape, details and preview cancellation',async()=>{
  await page.locator('.file').first().click();await click('preview:stage');await page.waitForSelector('[data-a=confirm]');
  await page.keyboard.press('Escape');await page.waitForSelector('dialog',{state:'hidden'});await click('detail:18');await click('close');
  assert.equal(await page.evaluate(()=>sent.filter(q=>q.cmd==='commit').length),0);
 });
 await test('scope, top-level filter and transfer plan',async()=>{
  await click('nav:large');await click('direct');assert.equal(await page.evaluate(()=>filtered().length),60);
  await click('undirect');await page.locator('.file').first().click();await click('preview:transfer');await page.waitForSelector('[data-a=confirm]');
  assert.equal(await page.evaluate(()=>preview.act),'transfer');await click('close');
 });
 await test('duplicate scan and organization',async()=>{
  await click('nav:dup');await click('where:desktop');await page.waitForSelector('.file');assert.equal(await page.evaluate(()=>S.roots.dup),'C:\\Desktop');
  await click('nav:sort');await page.locator('.file').first().click();await click('preview:sort');await page.waitForSelector('[data-a=confirm]');await click('close');
 });
 await test('purge hold cancels and confirms once after 2s',async()=>{
  await click('nav:history');await click('batch:k');await page.check('#all');await click('preview:purge');
  const b=page.locator('[data-a=hold]');await b.click({delay:200});
  assert.equal(await page.evaluate(()=>sent.filter(q=>q.cmd==='commit').length),0);
  await b.focus();await page.keyboard.down('Space');await page.waitForTimeout(2200);await page.keyboard.up('Space');await page.waitForSelector('[data-a=close]');
  assert.equal(await page.evaluate(()=>sent.filter(q=>q.cmd==='commit').length),1);
 });
 assert.deepEqual(errs,[]);assert.deepEqual(await page.evaluate(()=>failures),[]);console.log('PASS no script errors');
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exit(1)});
