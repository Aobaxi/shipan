const web=window.chrome.webview;
let seq=0,waiting=new Map(),timer,holdTimer,preview=null;
function rpc(cmd,extra={}){
 const req=String(++seq);
 return new Promise((ok,no)=>{waiting.set(req,{ok,no});web.postMessage({cmd,req,...extra})});
}
web.addEventListener('message',({data:d})=>{
 if(d.eventName==='closing'){progress('正在写入，请稍候…');return}
 const pair=waiting.get(d.req);
 if(!pair)return;
 if(d.eventName==='progress'){
  const v=d.value;
  const line=v.total?(S.busy==='commit'?'已处理 ':'已检查 ')+num(v.done)+' / '+num(v.total)+' 项':'已扫描 '+num(v.files)+' 个文件 · 找到 '+num(v.found)+' 项'+(v.checks?' · 已校验 '+num(v.checks)+' 项':'');
  progress(line,v.folder);return;
 }
 waiting.delete(d.req);if(d.error)pair.no(new Error(d.error));else pair.ok(d.value);
});
function notify(text){
 const n=$('#notice');n.textContent=text;n.classList.add('show');
 clearTimeout(timer);timer=setTimeout(()=>n.classList.remove('show'),3200);
}
const match=matchMedia('(prefers-color-scheme:dark)');
function theme(pref=localStorage.getItem('theme')||'auto'){
 const mode=pref==='auto'?(match.matches?'dark':'light'):pref;
 document.documentElement.dataset.mode=mode;
 localStorage.setItem('theme',pref);
 $('.theme').innerHTML=[['light','Sun','浅色'],['auto','Monitor','系统'],['dark','Moon','深色']].map(([id,i,t])=>
  btn('theme:'+id,'<span>'+t+'</span>',i,'','title="'+t+'" aria-label="'+t+'" aria-pressed="'+(pref===id)+'"')).join('');
 web.postMessage({cmd:'theme',mode});
}
match.addEventListener('change',()=>theme());
const place=k=>k.startsWith('disk')?S.info.drives[Number(k.slice(4))]?.root:S.info[k];
function reset(){
 S.selected.clear();S.filter='';S.query='';S.page=0;S.sort='big';S.error='';S.tabOpen=true;S.direct=false;
}
function go(m){
 if(m!==S.mode||S.batch){reset();S.batch=null;S.mode=m;}
 render(true);
}
function syncChecks(){
 const all=$('#all');if(!all)return;
 let data=filtered(),n=data.filter(x=>S.selected.has(x.id)).length;
 all.disabled=data.length===0;all.checked=n>0&&n===data.length;all.indeterminate=n>0&&n<data.length;
 $$('[data-check]').forEach(c=>{
  c.checked=S.selected.has(+c.dataset.check);c.closest('.file').classList.toggle('checked',c.checked);
 });
 $('.summary').innerHTML=selection();
}
function updateList(scroll=false){
 $('#files').innerHTML=list();syncChecks();
 if(scroll)$('#files').scrollIntoView({block:'start'});
}
function show(title,body,footer='',locked=false){
 modal.dataset.locked=locked?'yes':'no';
 modal.innerHTML='<div class="modalhead"><h2 id="dialogtitle">'+title+'</h2>'+(locked?'':iconButton('close','X','关闭'))+'</div>'+
 '<div class="modalbody">'+body+'</div>'+(footer?'<div class="modalfoot">'+footer+'</div>':'');
 if(!modal.open)modal.showModal();
 $('.modalbody').scrollTop=0;
}
function close(){
 stopHold();
 if(preview){preview=null;web.postMessage({cmd:'discard',req:String(++seq)})}
 modal.close();modal.innerHTML='';
}
modal.addEventListener('cancel',e=>{e.preventDefault();if(modal.dataset.locked!=='yes')close()});
function loading(title,canStop=true){
 show(title,'<div class="empty" style="min-height:132px;padding:10px"><div class="scanline"></div><b id="progress">正在准备…</b><small class="ell" style="max-width:100%" id="folder"></small></div>',canStop?btn('stop','停止','Square'):'',true);
}
function progress(text,path=''){
 if(!$('#progress'))return;
 $('#progress').textContent=text;$('#folder').textContent=path||'';
}
async function getHistory(){
 const h=await rpc('history');S.hist=h.list;S.bad=h.unreadable;
}
function saveScan(d,quick){
 S.data[d.mode]=d;
 if(quick)S.quick[d.mode]={n:d.items.length,bytes:count(d.items)};
}
async function start(){
 S.busy='boot';S.error='';
 try{
  S.info=await rpc('info');
  S.roots={sort:S.info.downloads,large:S.info.downloads,dup:S.info.downloads};
  S.mb={large:100,dup:1};S.days=7;S.data={};S.quick={};
  render();
  await getHistory();
  if(!S.info.game){
   for(const mode of ['sort','large','cache']){
    try{
     const d=await rpc('scan',{mode,root:S.info.downloads,mb:mode==='large'?100:0,days:7});
     saveScan(d,true);
    }catch(e){S.error=titles[mode]+' · '+e.message;}
    render();
   }
  }
 }finally{S.busy='';render();document.body.dataset.ready='yes'}
}
async function scan(root){
 const m=S.mode;if(S.busy)return;
 if(root)S.roots[m]=root;
 delete S.data[m];reset();S.busy='scan';
 loading('正在扫描 · '+titles[m]);
 try{
  const d=await rpc('scan',{mode:m,root:S.roots[m],mb:S.mb[m]||0,days:S.days});
  saveScan(d,(m==='cache'&&S.days===7)||(m==='large'&&d.root===S.info.downloads&&d.mb===100)||(m==='sort'&&d.root===S.info.downloads));
 }catch(e){S.error=e.message}
 finally{S.busy='';close();render(true)}
}
function details(id){
 const x=source().find(y=>y.id===id);
 const field=(name,v)=>v?'<h3>'+name+'</h3><div class="pathbox">'+esc(v)+'</div>':'';
 show('文件详情',field('原始位置',x.path)+field(x.keep?'同目录保留文件':'',x.keep)+field('目标位置',x.to)+
 '<p>'+esc(x.group)+'　·　'+fmt(x.size)+(x.day?'　·　修改于 '+esc(x.day):'')+'</p>',
 (S.mode!=='history'?btn('locate:'+id,'在文件夹中显示','FolderOpen'):'')+btn('close','完成','','btn main'));
}
function reviewRows(items,act){
 return items.map(x=>'<div class="review"><div class="between"><b>'+esc(tail(x.original))+'</b><span style="flex:none">'+fmt(x.size)+'</span></div>'+
 '<small>'+esc(x.original)+'</small>'+(x.keep?'<small class="link">保留 '+esc(x.keep)+'</small>':'')+
 (['sort','transfer'].includes(act)?'<small class="link">→ '+esc(x.to)+'</small>':act==='restore'?'<small>从 '+esc(x.path)+'</small>':'')+'</div>').join('');
}
const errorBox=(n,err)=>n?'<div class="alert">跳过 '+num(n)+' 项'+(err?.length?'<br>'+err.map(esc).join('<br>'):'')+'</div>':'';
function showPreview(p){
 const act=p.act,permanent=act==='purge';
 const notes={stage:'移到原盘暂存区，文件保持原样。暂存不会释放空间，可到「暂存与撤销」还原或彻底删除。',
 sort:'按下方路径在当前目录归类，已有同名文件不会被覆盖。可以在「暂存与撤销」还原。',
 transfer:'逐个复制并核对 SHA-256。内容一致后才移除源文件，可从记录撤销。搬移可能影响引用这些文件的项目。',
 restore:'将文件还原到原位置。遇到同名文件、内容变动或原目录不存在时跳过。',
 purge:'这些暂存文件将永久删除，不经过系统回收站，无法撤销。请核对下方清单。'};
 preview=p.items.length?p:null;
 const html='<h2>'+num(p.items.length)+' 项 · '+fmt(p.size)+'</h2><p class="'+(permanent?'danger':'')+'">'+notes[act]+'</p>'+errorBox(p.skipped,p.errors)+
 '<div id="previewRows">'+reviewRows(p.items.slice(0,100),act)+'</div>'+(p.items.length>100?btn('more','显示更多','','bare link','data-n="100"'):'');
 const footer=btn('close','取消')+(p.items.length?(permanent?btn('hold','按住 2 秒彻底删除','Trash2','btn red'):btn('confirm','确认'+labels[act],'Check','btn main')):'');
 show('确认'+labels[act],html,footer);
}
async function plan(act){
 if(S.busy||!S.selected.size)return;
 let root=null;
 if(act==='transfer'){root=await rpc('folder');if(!root)return}
 S.busy='preview';loading(act==='transfer'?'正在校验源文件':'正在检查所选文件');
 try{
  const p=await rpc('preview',{key:current().key,ids:[...S.selected],mode:act,root});
  showPreview(p);
 }catch(e){close();notify(e.message)}finally{S.busy=''}
}
async function commit(){
 const p=preview;if(!p||S.busy)return;
 preview=null;S.busy='commit';loading('正在'+labels[p.act],false);
 try{
  const r=await rpc('commit',{plan:p.plan});
  reset();S.data={};S.quick={};S.batch=null;S.mode='history';
  S.info=await rpc('info');await getHistory();
  const text=r.ok===0?'本批没有成功处理的项目，请查看跳过原因。':r.act==='stage'?'文件仍占用原盘空间。可在下方批次中还原，或勾选后彻底删除。':r.act==='purge'?'删除结果已核对。实际可用空间以磁盘概览为准。':'可以在操作记录中核对文件位置。';
  show(labels[r.act]+'结果','<h2>完成 '+num(r.ok)+' 项 · '+fmt(r.bytes)+'</h2><p>'+text+'</p>'+errorBox(r.failed,r.errors),btn('close','查看记录','','btn main'));
 }catch(e){close();notify(e.message)}
 finally{S.busy='';render(true)}
}
function help(){
 show('扫描与清理规则','<h3>扫描范围</h3><p>拾盘在本机运行。首页检查常见缓存和下载目录，整盘分析需要手动开始。仅读取本机固定磁盘，文件操作支持 NTFS。</p>'+
 '<h3>占用统计</h3><p>磁盘容量来自 Windows。目录按文件逻辑大小统计，1 GB = 1024 MB。系统和常见软件目录仅统计占用，跳过已识别的网盘路径、链接和不可访问的项目。只列出常见个人文件类型，目录统计可能大于列表合计。</p>'+
 '<h3>清理与归类</h3><p>仅勾选明确不再使用的文件。缓存按创建及修改时间筛选，浏览器和应用下次使用时可能重新生成。不要选择自定义同步目录、软件安装目录或仍在使用的项目目录。</p>'+
 '<h3>撤销与释放空间</h3><p>暂存保留原文件。确认彻底删除后不能恢复。归类、搬移和还原都不覆盖现有文件，跨盘搬移时校验内容。撤销归类后保留空文件夹。</p>'+
 '<h3>本地存储</h3><p>记录和系统盘暂存在 %LocalAppData%\\Shipan。其他盘使用根目录下的隐藏文件夹 .Shipan-用户标识。请先处理完暂存文件再移除工具。</p>',btn('close','知道了','','btn main'));
}
async function action(key,el){
 const [a,v]=key.split(':');
 if(a==='theme')return theme(v);
 if(a==='help')return help();
 if(a==='close')return close();
 if(a==='stop'){web.postMessage({cmd:'cancel'});el.disabled=true;el.textContent='正在停止…';return}
 if(S.busy){notify('正在更新磁盘信息，请稍候');return}
 switch(a){
 case 'refresh':return start();
 case 'nav':
  if(v==='history')await getHistory();
  go(v);
  if(v==='home'&&Object.keys(S.quick).length===0&&!S.info.game)return start();
  break;
 case 'quick':
  go(v);
  if(v==='cache'){S.days=7;if(S.data.cache?.days!==7)return scan()}
  else{
    if(v==='large')S.mb.large=100;
    if(current()?.root!==S.info.downloads||(v==='large'&&current()?.mb!==100))return scan(S.info.downloads);
  }
  render(true);break;
 case 'disk':go('large');return scan(S.info.drives[+v].root);
 case 'dir':return scan(current().folders[+v].path);
 case 'direct':
   if(!current().items.length){notify('当前目录没有可处理的大文件');break}
   S.tabOpen=false;S.query='';S.filter='';S.page=0;S.direct=true;render();$('.tabs')?.scrollIntoView();break;
 case 'undirect':S.direct=false;S.page=0;render();break;
 case 'where':return scan(place(v));
 case 'up':return scan(parent(S.roots[S.mode]));
 case 'choose':{const path=await rpc('folder');if(path)return scan(path);render();break}
 case 'scan':return scan();
 case 'filter':S.filter=v;S.page=0;render();break;
 case 'next':case 'prev':S.page+=a==='next'?1:-1;updateList(true);break;
 case 'clear':S.selected.clear();syncChecks();break;
 case 'detail':details(+v);break;
 case 'locate':close();return rpc('locate',{key:current().key,ids:[+v]});
 case 'preview':return plan(v);
 case 'confirm':if(preview?.act!=='purge')return commit();break;
 case 'more':{
  const n=+el.dataset.n;$('#previewRows').insertAdjacentHTML('beforeend',reviewRows(preview.items.slice(n,n+100),preview.act));
  el.dataset.n=n+100;if(n+100>=preview.items.length)el.remove();break}
 case 'batch':reset();S.batch=S.hist.find(b=>b.key===v);render(true);break;
 case 'back':case 'history':await getHistory();S.batch=null;reset();render(true);break;
 }
}
function safely(p){Promise.resolve(p).catch(e=>{if(modal.open)close();notify(e.message)})}
document.addEventListener('click',e=>{
 const el=e.target.closest('button[data-a]');
 if(el)return safely(action(el.dataset.a,el));
 const row=e.target.closest('.file');
 if(!row||e.target.matches('input')||String(getSelection()))return;
 const id=+row.dataset.id;S.selected.has(id)?S.selected.delete(id):S.selected.add(id);syncChecks();
});
document.addEventListener('change',e=>{
 const el=e.target,v=el.value;
 if(el.matches('[data-check]')){
  const id=+el.dataset.check;
  el.checked?S.selected.add(id):S.selected.delete(id);syncChecks();
 }else if(el.id==='all'){
  for(const x of filtered())el.checked?S.selected.add(x.id):S.selected.delete(x.id);
  syncChecks();
 }else if(el.id==='root'){
  if(v==='custom')safely(action('choose'));else safely(scan(place(v)));
 }else if(el.id==='sort'){S.sort=v;S.page=0;updateList()}
 else if(el.id==='mb'){S.mb[S.mode]=+v;safely(scan())}
 else if(el.id==='days'){S.days=+v;safely(scan())}
});
document.addEventListener('input',e=>{if(e.target.id==='query'){S.query=e.target.value;S.page=0;updateList()}});
const holdTarget=e=>e.target.closest?.('[data-a=hold]');
function startHold(el){
 if(!el||holdTimer||preview?.act!=='purge')return;
 el.classList.add('hold');
 holdTimer=setTimeout(()=>{holdTimer=0;if(modal.open&&el.isConnected&&preview?.act==='purge')safely(commit())},2000);
}
function stopHold(){clearTimeout(holdTimer);holdTimer=0;$('[data-a=hold]')?.classList.remove('hold')}
document.addEventListener('pointerdown',e=>{if(e.button===0)startHold(holdTarget(e))});
document.addEventListener('pointerout',e=>{const el=holdTarget(e);if(el&&!el.contains(e.relatedTarget))stopHold()});
for(const type of ['pointerup','pointercancel','focusout'])document.addEventListener(type,stopHold);
window.addEventListener('blur',stopHold);
document.addEventListener('visibilitychange',stopHold);
document.addEventListener('keydown',e=>{
 if(holdTarget(e)&&['Enter',' '].includes(e.key)){e.preventDefault();if(!e.repeat)startHold(holdTarget(e));return}
 if(modal.open)return;
 if(e.ctrlKey&&e.key.toLowerCase()==='f'&&$('#query')){e.preventDefault();$('#query').focus()}
 if(e.key==='Escape'&&S.selected.size){S.selected.clear();syncChecks()}
});
document.addEventListener('keyup',e=>{if(['Enter',' '].includes(e.key))stopHold()});
theme();nav();safely(start());
