'use strict';
const fs=require('fs'),path=require('path'),cp=require('child_process'),assert=require('assert/strict');
const root=path.resolve(__dirname,'..');
const dist=path.join(root,'dist');
const sdk=path.join(root,'webview2.nupkg');
const sdkDigest='JTguDuhy2e2m/J+U0taLWyoqtCmkuXZr8GFhlzsVKO45BSqCilojiydeIVDQBWfXD3A+iGwrxb/MqhABfhQyuw==';
if(process.platform!=='win32' || process.arch!=='x64')throw Error('需要 Windows x64 和 64 位 Node.js');
if(!fs.existsSync(sdk))throw Error('请按 README 下载 webview2.nupkg 到项目根目录');
assert.equal(require('node:crypto').createHash('sha512').update(fs.readFileSync(sdk)).digest('base64'),sdkDigest,'WebView2 SDK 校验失败');
fs.mkdirSync(dist,{recursive:true});
const out=fs.mkdtempSync(path.join(dist,'shipan-'));
console.log(out);
const get=f=>fs.readFileSync(path.join(__dirname,f),'utf8');
const save=(f,b)=>{fs.writeFileSync(path.join(out,f),b,{flag:'wx'});assert(fs.readFileSync(path.join(out,f)).equals(Buffer.from(b)))};
const names=('LayoutDashboard Brush ChartPie Copy Folders History ArrowRightLeft FileText Table2 Presentation Box Image Film Music FileArchive Package ShieldCheck Info RefreshCw Monitor HardDrive ChevronRight FileBox FolderInput ChevronDown ScanLine ArrowUp FolderOpen Files Folder Search File Ellipsis Trash2 Undo2 Archive ArrowLeft CircleCheck Sun Moon X Square Check CircleHelp LockKeyhole Download CopyCheck').split(' ');
function iconData(){
 const lucide=require('lucide');
 const icons={};
 for(const n of names){
   if(!lucide[n])throw Error(n);
   icons[n]=lucide[n][2].map(([tag,attrs])=>'<'+tag+' '+Object.keys(attrs).map(k=>k+'="'+attrs[k]+'"').join(' ')+'/>').join('');
 }
 return JSON.stringify(icons);
}
async function ico(){
 const pw=require('playwright-core');
 const browser=await pw.chromium.launch({headless:true});
 const pg=await browser.newPage();
 const sizes=[16,20,24,32,40,48,64,128,256],imgs=[],buf=Buffer.alloc(6+sizes.length*16);let offset=buf.length;
 buf.writeUInt16LE(1,2);buf.writeUInt16LE(sizes.length,4);
 for(let i=0;i<sizes.length;i++){
    const n=sizes[i];await pg.setViewportSize({width:n,height:n});
    await pg.setContent('<style>body{margin:0}svg{display:block;width:100%}</style>'+get('mark.svg'));
    const png=await pg.screenshot({omitBackground:true});
    const idx=6+16*i;
    buf[idx]=buf[idx+1]=n%256;buf.writeUInt16LE(1,idx+4);buf.writeUInt16LE(32,idx+6);
    buf.writeUInt32LE(png.length,idx+8);buf.writeUInt32LE(offset,idx+12);
    offset+=png.length;imgs.push(png);
 }
 await browser.close();
 save('app.ico',Buffer.concat([buf,...imgs]));
}
async function run(){
 let html=get('index.html');
 for(const [k,v] of Object.entries({'<!--MARK-->':get('mark.svg'),'<!--STYLE-->':get('style.css'),'<!--DRIVE-->':get('drive.svg'),'/*ICONS*/{}':iconData(),'/*VIEW*/':get('view.js'),'/*APP*/':get('app.js')})){
   assert(html.includes(k));html=html.replace(k,()=>v);
 }
 new Function(html.split('<script>')[1].split('</script>')[0]);
 save('page.html',html);
 const tar=path.join(process.env.SystemRoot,'System32','tar.exe');
 for(const entry of ['lib/net45/Microsoft.Web.WebView2.Core.dll','lib/net45/Microsoft.Web.WebView2.WinForms.dll','build/native/x64/WebView2Loader.dll']){
   const data=cp.execFileSync(tar,['-xOf',sdk,entry],{windowsHide:true,maxBuffer:8*1024*1024});
   assert.equal(data.subarray(0,2).toString(),'MZ');
   save(path.basename(entry),data);
 }
 await ico();
 const cc=path.join(process.env.SystemRoot,'Microsoft.NET','Framework64','v4.0.30319','csc.exe');
 const common=['/nologo','/platform:x64','/optimize+','/codepage:65001','/nowarn:0649','/r:System.Web.Extensions.dll'];
 const files=['Disk.cs','Scan.cs','Transfer.cs','Shelf.cs'].map(f=>path.join(__dirname,f));
 const invoke=(exe,args)=>cp.execFileSync(exe,args,{cwd:out,windowsHide:true,stdio:'inherit'});
 invoke(cc,[...common,'/target:winexe','/r:System.Drawing.dll','/r:System.Windows.Forms.dll',
   '/r:Microsoft.Web.WebView2.Core.dll','/r:Microsoft.Web.WebView2.WinForms.dll',
   '/win32icon:app.ico','/win32manifest:'+path.join(__dirname,'app.manifest'),
   '/resource:page.html,page','/out:Shipan.exe',...files,path.join(__dirname,'Host.cs')]);
 const exe=fs.readFileSync(path.join(out,'Shipan.exe'));assert(exe.length>60000 && exe.slice(0,2).toString()==='MZ');
 console.log('exe',exe.length,'ui',html.length);
 if(process.argv.includes('--test')){
   invoke(cc,[...common,'/target:exe','/define:CHECKS','/out:Checks.exe',...files,path.join(__dirname,'Checks.cs')]);
   invoke(path.join(out,'Checks.exe'),[]);
   invoke(process.execPath,[path.join(__dirname,'ui-tests.cjs'),out]);
 }
}
run().catch(e=>{console.error(e);process.exit(1)});
