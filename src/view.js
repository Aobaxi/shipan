const $=q=>document.querySelector(q), $$=q=>[...document.querySelectorAll(q)];
const esc=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const ico=(n,cls='')=>'<svg class="i '+cls+'" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">'+icons[n]+'</svg>';
const btn=(action,txt,icon='',cls='btn',attr='')=>'<button type="button" data-a="'+action+'" class="'+cls+'" '+attr+'>'+(icon?ico(icon):'')+txt+'</button>';
const iconButton=(act,i,label)=>btn(act,'',i,'iconbtn','aria-label="'+label+'" title="'+label+'"');
const num=n=>Number(n).toLocaleString('zh-CN');
const count=(items)=>items.reduce((a,i)=>a+i.size,0);
const amount=n=>{
 if(!Number.isFinite(n)||n<0)return ['—',''];
 const i=n?Math.min(4,Math.max(0,Math.floor(Math.log2(n)/10))):0,x=n/1024**i;
 return [String(+(x.toFixed(i===0?0:i===4||x<10?2:1))),['B','KB','MB','GB','TB'][i]];
};
const fmt=n=>amount(n).join(' '), tail=p=>p?.split('\\').pop()||p;
const parent=p=>p.length<=3?p:p.slice(0,Math.max(3,p.lastIndexOf('\\')));
const shorten=(path)=>'<span class="ell" title="'+esc(path)+'">'+esc(path)+'</span>';
const tile=(i,c='mint')=>'<span class="tile" style="--accent:var(--'+c+')">'+ico(i)+'</span>';
const titles={home:'磁盘概览',cache:'缓存清理',large:'空间分析',dup:'重复文件',sort:'文件归类',history:'暂存与撤销',transfer:'跨盘搬移'};
const symbols={home:'LayoutDashboard',cache:'Brush',large:'ChartPie',dup:'Copy',sort:'Folders',history:'History',transfer:'ArrowRightLeft'};
const desc={
 cache:'只列出达到保留天数的临时文件、缓存和错误报告。开发缓存至少保留 14 天。',
 large:'按文件夹查看占用，筛出大文件。可将选中项暂存，或搬到其他磁盘。',
 dup:'只比较同一文件夹里的文件。内容相同时保留修改时间最早的一份，跨目录副本不参与。',
 sort:'只整理当前文件夹第一层。按类型放入同名子文件夹，重名时自动添加序号。'
};
const labels={sort:'归类',stage:'暂存',purge:'彻底删除',restore:'还原',transfer:'跨盘搬移'};
const colorList=['mint','blue','gold','violet','peach'];
const fileKinds={'文档':['FileText','blue'],'表格':['Table2','mint'],'演示文稿':['Presentation','peach'],'图纸与模型':['Box','blue'],'图片':['Image','violet'],'视频':['Film','peach'],'音频':['Music','violet'],'压缩包':['FileArchive','gold'],'安装包与镜像':['Package','mint']};
const main=$('#main'),modal=$('#modal'),hero=$('#hero').innerHTML;
const state={mode:'home',info:null,data:{},hist:[],batch:null,selected:new Set(),filter:'',query:'',page:0,sort:'big',progress:null,mb:{large:100,dup:1},days:7,roots:{},quick:{},error:'',busy:'',tabOpen:true};
const S=state;
const current=()=>S.mode==='history'?S.batch:S.data[S.mode];
const source=()=>current()?.items||current()?.active||[];
function nav(){
 const item=m=>'<button class="navitem" data-a="nav:'+m+'" '+(S.mode===m?'aria-current="page"':'')+'>'+ico(symbols[m])+titles[m]+(m==='history'&&staged()?'<span class="counter">'+fmt(staged())+'</span>':'')+'</button>';
 $('#nav').innerHTML='<div class="navtitle">工作区</div>'+['home','large'].map(item).join('')+'<div class="navtitle">清理与整理</div>'+['cache','dup','sort'].map(item).join('')+'<div class="navtitle">记录</div>'+item('history');
 $('#shelf').innerHTML='<div class="sideinfo">'+btn('help','扫描与清理规则','ShieldCheck','')+'</div>';
}
function staged(){return S.hist.reduce((n,b)=>n+(['sort','transfer'].includes(b.mode)?0:b.available),0)}
const head=(buttons='')=>'<div class="head"><h1>'+titles[S.mode]+'</h1><div class="actions">'+buttons+'</div></div>';
const hint=text=>'<div class="hint">'+ico('Info')+'<span>'+text+'</span></div>';
function empty(icon,title,text,action=''){
 return '<div class="empty">'+tile(icon)+'<h2>'+title+'</h2><p>'+text+'</p>'+action+'</div>';
}
const attrDisabled=()=>S.busy?'disabled':'';
const spinning=()=>S.busy?ico('RefreshCw','spin'):'';
function home(){
 let info=S.info;
 if(!info)return empty('HardDrive','正在读取磁盘','');
 const ds=info.drives,free=ds.reduce((n,d)=>n+d.free,0),total=ds.reduce((n,d)=>n+d.total,0);
 if(!total)return empty('HardDrive','没有可用的本地磁盘','请检查磁盘连接',btn('refresh','刷新','RefreshCw'));
 const figure=amount(free);
 const color=i=>'var(--'+colorList[i%colorList.length]+')';
 const usage=(d,i)=>'<span style="--accent:'+color(i)+';flex:'+(d.total-d.free)+'" title="'+esc(d.root)+' 已用 '+fmt(d.total-d.free)+'"></span>';
 const legend=(d,i)=>'<button data-a="disk:'+i+'" style="--accent:'+color(i)+'"><i class="dot"></i>'+d.root[0]+' 盘 '+fmt(d.total-d.free)+'</button>';
 const card=(d,i)=>{
   const percent=(1-d.free/d.total)*100,pc=percent.toFixed(1);
   const title=(d.system?'系统盘':d.label||'本地磁盘')+' ('+d.root.slice(0,2)+')';
   return '<button class="disk" data-a="disk:'+i+'" style="--accent:'+color(i)+'" title="分析 '+esc(d.root)+' 的文件占用">'+
    tile(d.system?'Monitor':'HardDrive',colorList[i%5])+'<div class="stack"><span class="name ell">'+esc(title)+'</span><small>共 '+fmt(d.total)+'</small></div>'+
    '<div class="bar"><div style="width:'+pc+'%"></div></div><div class="pct '+(percent>=92?'hot':'')+'">'+pc+'%</div>'+
    '<div class="stack free"><b class="name">'+fmt(d.free)+'</b><small>可用</small></div>'+ico('ChevronRight','next')+'</button>';
 };
 const quick=(m,i,c,text)=>{
  const v=S.quick[m],line=v?(m==='sort'?num(v.n)+' 个文件':fmt(v.bytes)):(S.busy?'扫描中…':'开始扫描');
  return '<button class="quick panel" data-a="quick:'+m+'">'+tile(i,c)+'<div class="stack"><small>'+text+'</small><strong>'+line+'</strong></div>'+ico('ChevronRight','next')+'</button>';
 };
 return head('<small>'+(S.busy?'正在更新…':'更新于 '+esc(info.time))+'</small>'+btn('refresh',spinning()+'刷新',S.busy?'':'RefreshCw','btn',attrDisabled()))+
  '<div class="hero"><div class="art">'+hero+'</div><div class="total"><div class="eyebrow">可用空间</div><div class="figure">'+figure[0]+'<span class="unit">'+figure[1]+'</span><span class="of">/ &nbsp;'+fmt(total)+'</span></div>'+
  '<div class="scale">'+ds.map(usage).join('')+'<span style="flex:'+free+'"></span></div><div class="legend">'+ds.map(legend).join('')+'</div></div></div>'+
  '<div class="section"><h2>本地磁盘</h2><small>已用 '+fmt(total-free)+' · '+((1-free/total)*100).toFixed(1)+'%</small></div>'+
  '<div class="panel">'+ds.map(card).join('')+'</div>'+
  '<div class="section"><h2>快速处理</h2><small>缓存与下载目录</small></div><div class="quickgrid">'+
  quick('cache','Brush','mint','过期缓存')+quick('large','FileBox','blue','下载中的大文件')+quick('sort','FolderInput','gold','下载待归类')+'</div>'+
  (info.game?'<div class="alert">游戏运行中，已暂停扫描。</div>':'')+(S.error?'<div class="alert">'+esc(S.error)+'</div>':'');
}
function select(id,options,value,label){
 return '<span class="select"><select id="'+id+'" aria-label="'+label+'">'+options.map(([k,v])=>'<option value="'+esc(k)+'" '+(String(k)===String(value)?'selected':'')+'>'+esc(v)+'</option>').join('')+'</select>'+ico('ChevronDown')+'</span>';
}
function controls(){
 const m=S.mode,root=S.roots[m],data=current(),go=btn('scan',data?'重新扫描':m==='sort'?'预览归类':'开始扫描',data?'RefreshCw':'ScanLine','btn main',attrDisabled());
 if(m==='cache')return '<div class="scope"><span class="small">保留最近</span>'+select('days',[1,3,7,14,30].map(x=>[x,x+' 天']),S.days,'保留时间')+'<span class="space"></span>'+go+'</div>';
 const opts=[['downloads','下载'],['desktop','桌面'],['documents','文档']];
 if(m!=='sort')opts.push(...S.info.drives.map((d,i)=>['disk'+i,d.root[0]+' 盘']));
 opts.push(['custom','其他位置…']);
 return '<div class="scope">'+select('root',opts,opts.find(([k])=>place(k)===root)?.[0]||'custom','快捷位置')+
 (m!=='sort'&&root?.length>3?iconButton('up','ArrowUp','上一级'):'')+
 btn('choose',shorten(root)+ico('FolderOpen'),'','pickbox','title="选择文件夹"')+
 (m!=='sort'?select('mb',(m==='dup'?[0,1,10,100,500]:[10,50,100,500,1024,5120]).map(n=>[n,n===0?'所有大小':'≥ '+(n>=1024?n/1024+' GB':n+' MB')]),S.mb[m],'文件大小下限'):'')+go+'</div>';
}
function folders(data){
 if(!data?.folders?.length||!data.bytes)return '';
 const dirs=data.folders.map((d,i)=>[d,i]).filter(([d])=>d.size>0);
 return '<details class="fold" '+(S.tabOpen?'open':'')+'><summary>文件夹占用　<span class="muted">统计到 '+fmt(data.bytes)+' · 点击子目录继续分析</span></summary><div class="folderlist">'+dirs.map(([d,i])=>
 '<button class="dir" data-a="'+(d.direct?'direct':'dir:'+i)+'">'+ico(d.locked?'LockKeyhole':d.direct?'Files':'Folder')+shorten((d.direct?'当前层文件':tail(d.path))+(d.locked?'  ·  仅统计':''))+'<div class="tinybar"><div style="width:'+(d.size/data.bytes*100)+'%"></div></div><span class="size">'+fmt(d.size)+'</span>'+ico('ChevronRight','next')+'</button>').join('')+
 (data.folderCount>1000?'<small>仅显示占用最高的 1,000 项</small>':'')+'</div></details>';
}
function filtered(){
 const term=S.query.trim().toLowerCase();
 const result=source().filter(x=>(!S.direct||parent(x.path).toLowerCase()===S.roots.large.toLowerCase())&&(!S.filter||x.group===S.filter)&&(!term||[x.path,x.keep,x.to,x.group].some(p=>p?.toLowerCase().includes(term))));
 result.sort((a,b)=>S.sort==='name'?tail(a.path).localeCompare(tail(b.path),'zh-Hans'):S.sort==='new'?(b.day||'').localeCompare(a.day||''):S.sort==='small'?a.size-b.size:b.size-a.size);
 return result;
}
function filters(){
 const map=new Map();
 for(const x of source())map.set(x.group,(map.get(x.group)||0)+x.size);
 const chip=(k,t)=>btn('filter:'+k,esc(k||'全部')+(t?' <span class="amt">'+fmt(t)+'</span>':''),'','chip '+(S.filter===k?'on':''));
 return '<div class="tools"><div class="tabs">'+(S.direct?btn('undirect','仅当前层 ×','','chip on'):'')+chip('')+[...map.entries()].sort((a,b)=>b[1]-a[1]).map(([k,t])=>chip(k,t)).join('')+'</div></div>'+
 '<div class="tools">'+select('sort',[['big','从大到小'],['small','从小到大'],['name','文件名'],...(S.mode==='history'?[]:[['new','最近修改']])],S.sort,'排序')+
 '<span class="space"></span><label class="search">'+ico('Search')+'<input type="search" id="query" placeholder="搜索文件或路径" value="'+esc(S.query)+'"></label></div>';
}
function list(){
 let data=filtered(),n=data.length,per=60,pages=Math.max(1,Math.ceil(n/per));S.page=Math.min(pages-1,S.page);
 const front=data.slice(per*S.page,per*(S.page+1));
 const row=x=>{
  const ck=S.selected.has(x.id),kind=fileKinds[x.group]||['File','mint'];
  const desc=S.mode==='sort'?'→ '+x.group+'\\'+tail(x.to):x.keep?'保留 '+tail(x.keep)+'　·　'+parent(x.path):S.mode==='history'&&['sort','transfer'].includes(S.batch.mode)?'→ '+x.to:parent(x.path);
  return '<div class="file '+(ck?'checked':'')+'" data-id="'+x.id+'"><input type="checkbox" data-check="'+x.id+'" aria-label="选择 '+esc(tail(x.path))+'" '+(ck?'checked':'')+'>'+
   '<div class="row">'+tile(...kind)+'<div class="stack"><span class="label ell" title="'+esc(x.path)+'">'+esc(tail(x.path))+'</span><small class="ell" title="'+esc(desc)+'">'+esc(desc)+'</small></div></div>'+
   '<span class="ell muted">'+esc(x.day||x.group)+'</span><span class="size">'+fmt(x.size)+'</span>'+iconButton('detail:'+x.id,'Ellipsis','文件详情')+'</div>';
 };
 return '<div class="panel"><div class="thead"><input type="checkbox" id="all" aria-label="全选筛选结果"><label for="all">全选当前结果　'+num(n)+' 项</label><span>'+(S.mode==='history'?'类型':'修改日期')+'</span><span class="size">大小</span><span></span></div>'+
 (n?front.map(row).join(''):empty('Search','没有匹配项','换个关键词或切回全部类型'))+'</div><div class="pager"><small>匹配 '+fmt(count(data))+'</small>'+
 (pages>1?'<div class="row">'+btn('prev','上一页','','bare',!S.page?'disabled':'')+(S.page+1)+' / '+pages+btn('next','下一页','','bare',S.page+1>=pages?'disabled':'')+'</div>':'')+'</div>';
}
function selection(){
 const n=S.selected.size,bytes=count(source().filter(x=>S.selected.has(x.id))),m=S.mode;
 const b=(act,title,i,cls='main')=>btn('preview:'+act,title,i,'btn '+cls,n&&!S.busy?'':'disabled');
 const actions=m==='history'?(!['sort','transfer'].includes(S.batch.mode)?b('purge','彻底删除','Trash2','danger'):'')+b('restore',S.batch.mode==='sort'?'撤销归类':S.batch.mode==='transfer'?'撤销搬移':'还原文件','Undo2'):
  m==='sort'?b('sort','预览归类','FolderInput'):(m==='large'?b('transfer','跨盘搬移','ArrowRightLeft',''):'')+b('stage','预览暂存','Archive');
 return '<div class="row"><span class="count">已选 '+num(n)+' 项 · '+fmt(bytes)+'</span>'+(n?btn('clear','清空选择','','bare'):'')+'</div><div class="buttons">'+actions+'</div>';
}
function history(){
 if(S.batch)return head(btn('back','全部记录','ArrowLeft'))+
 '<div class="stat"><h2>'+titles[S.batch.mode]+'　<small>'+esc(S.batch.date)+'</small></h2><small>现有 '+num(S.batch.active.length)+' 项</small></div>'+results();
 let active=S.hist.filter(b=>b.active.length);
 return head(btn('history','刷新记录','RefreshCw','btn',attrDisabled()))+hint('暂存文件留在原磁盘，彻底删除后才释放空间。归类和搬移可以从记录里撤销。')+
 (S.bad?'<div class="alert">有 '+S.bad+' 份记录无法读取</div>':'')+
 (active.length?'<div class="section"><h2>暂存 '+fmt(staged())+'</h2><small>可处理的批次</small></div><div class="panel">'+active.map(b=>
 '<button class="hist" data-a="batch:'+b.key+'">'+tile(symbols[b.mode],b.mode==='sort'?'gold':'mint')+'<div class="stack"><b>'+titles[b.mode]+'</b><small>'+esc(b.date)+'</small></div><div class="stack meta"><b>'+fmt(b.available)+'</b><small>'+num(b.active.length)+' 项 · '+(['sort','transfer'].includes(b.mode)?'可撤销':'暂存中')+'</small></div>'+ico('ChevronRight','next')+'</button>').join('')+'</div>':
 empty('History','暂无可还原的文件','完成暂存、归类或跨盘搬移后，可以在这里核对记录。'))+
 (S.hist.length>active.length?'<details class="fold" style="margin-top:16px"><summary>已结束或文件不在目标位置的记录 · '+(S.hist.length-active.length)+'</summary>'+S.hist.filter(b=>!b.active.length).map(b=>'<div class="hist"><span>'+titles[b.mode]+'</span><small>'+esc(b.date)+'</small><small class="meta">原计划 '+num(b.count)+' 项</small></div>').join('')+'</details>':'');
}
function results(){return filters()+'<div id="files">'+list()+'</div><div class="summary">'+selection()+'</div>'}
function scanPage(){
 const m=S.mode,d=current();
 let html=head(btn('help','扫描规则','CircleHelp','bare'))+controls();
 if(!d&&m==='dup'&&!S.error)return html+
  '<div class="section"><h2>常用位置</h2><small>点击下方位置直接查重</small></div><div class="quickgrid">'+
  [['downloads','下载','Download','mint'],['desktop','桌面','Monitor','blue'],['documents','文档','FileText','gold']].map(([key,label,i,c])=>
   '<button class="quick panel" data-a="where:'+key+'">'+tile(i,c)+'<div class="stack"><h3>'+label+'</h3><small class="ell" title="'+esc(place(key))+'">'+esc(place(key))+'</small></div>'+ico('ChevronRight','next')+'</button>').join('')+
  '</div><div class="section"><h2>查重规则</h2></div><div class="panel">'+
  [['Folders','只比同一文件夹','扫描会进入子文件夹，各个目录独立比较。'],['CopyCheck','核对文件内容','先比较大小，再计算 SHA-256。即使名称不同也能识别副本。'],['ShieldCheck','保留原件','保留修改最早的一份，其他副本由你勾选。暂存前再次校验。']].map(([i,t,s])=>
    '<div class="hist">'+tile(i)+'<div class="stack"><b>'+t+'</b><small>'+s+'</small></div></div>').join('')+'</div>';
 if(!d)return html+empty(symbols[m],S.error?'扫描未完成':m==='large'?'找出占空间的文件':m==='sort'?'按文件类型生成归类清单':'查找可清理的缓存',esc(S.error||desc[m]));
 const title={cache:'缓存',dup:'重复副本',large:'大文件',sort:'待归类'}[m];
 return html+folders(d)+'<div class="stat"><div class="data"><strong>'+title+' '+fmt(count(d.items))+'</strong><small>'+num(d.items.length)+' 项</small></div><small>检查 '+num(d.files)+' 个文件 · 跳过 '+num(d.skipped)+' 项</small></div>'+
 '<div style="margin-bottom:15px">'+hint(desc[m])+'</div>'+
 (d.limited?'<div class="alert">仅展示先找到的 50,000 项，请缩小扫描范围。</div>':'')+
 (d.items.length?results():d.folders?.some(f=>f.direct&&f.locked)?empty('LockKeyhole','当前目录仅统计占用','为保护系统和应用文件，这里不会列出可搬移或清理的项目。'):empty('CircleCheck','没有符合条件的文件',m==='cache'?'可以改变保留时间后重新扫描。':'换个文件夹或调整筛选条件。'));
}
function render(animate=false){
 nav();
 const y=main.scrollTop;
 main.innerHTML='<div class="page '+(animate?'in ':'')+(S.mode==='home'?'':'listpage')+'">'+
 (S.mode==='home'?home():S.mode==='history'?history():scanPage())+'</div>';
 main.scrollTop=animate?0:y;
 if($('#all'))syncChecks();
 const fold=$('details.fold');
 if(fold&&S.mode==='large')fold.ontoggle=()=>S.tabOpen=fold.open;
}
