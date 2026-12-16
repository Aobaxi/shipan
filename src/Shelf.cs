using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;

namespace Shipan {
class Record {
    public string src,dst,fid,group,cacheRoot,digest;
    public long size,stamp;
}
class Batch {
    public string key,mode,date;
    public List<Record> items=new List<Record>();
}
class Step {
    public Entry entry;
    public Record record;
    public int id;
    public string From(bool reverse){return reverse?record.dst:record.src;}
}
class Plan {
    public string act,id=Disk.Id();
    public Batch batch;
    public readonly List<Step> steps=new List<Step>();
    public readonly List<string> errors=new List<string>();
    public int skipped;
    public long size;
    public bool reverse {get{return act=="restore"||act=="purge";}}
    public void Error(string path,Exception ex){
        skipped++;
        if(errors.Count<6)errors.Add(Path.GetFileName(path)+" · "+ex.Message);
    }
    public object View(){
        return new {plan=id,act,size,skipped,errors,mode=batch.mode,items=steps.Select(s=>new {
            path=s.From(reverse),to=act=="purge"?null:reverse?s.record.src:s.record.dst,
            original=s.record.src,size=s.record.size,keep=s.entry==null?null:s.entry.keep
        }).ToArray()};
    }
}
class Shelf {
    public Dictionary<string,Scan> scans=new Dictionary<string,Scan>();
    public Dictionary<string,Batch> history=new Dictionary<string,Batch>();
    Plan pending;
    public static string LogDir {get{return Path.Combine(Disk.State,"Records");}}
    public void Remember(Scan scan) {
        foreach(var s in scans.Values.Where(v=>v.mode==scan.mode).ToArray())scans.Remove(s.key);
        scans.Add(scan.key,scan);
    }
    // Append-only receipts keep a restored batch closed even if the same name is used again.
    static void Receipt(Plan p,List<int> ids) {
        var name=p.batch.key+(p.reverse?"."+Disk.Id()+".closed":".moved");
        string path=Path.Combine(LogDir,name),text=Json.Dump(ids);
        Disk.DirectoryGuard(LogDir,true);
        var bytes=Encoding.UTF8.GetBytes(text);
        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            output.Write(bytes,0,bytes.Length);output.Flush(true);
        }
        if(File.ReadAllText(path,Encoding.UTF8)!=text)throw new IOException("结果记录未写入");
    }
    static HashSet<int> Ids(string path){
        if(Disk.UnsafeAttr(File.GetAttributes(path)))throw new IOException("记录路径异常");
        return new HashSet<int>(Json.Load<int[]>(File.ReadAllText(path,Encoding.UTF8)));
    }
    public object History(){
        history.Clear();
        var list=new List<object>();
        int unreadable=0;
        if(Directory.Exists(LogDir)){
            Disk.DirectoryGuard(LogDir,true);
            var closed=Directory.EnumerateFiles(LogDir,"*.closed").ToLookup(path=>Path.GetFileName(path).Split('.')[0],Disk.CI);
            foreach(var file in new DirectoryInfo(LogDir).EnumerateFiles("*.json").OrderByDescending(f=>f.CreationTimeUtc)){
                try{
                    if(Disk.UnsafeAttr(file.Attributes)||file.Length>64000000)throw new IOException();
                    var b=Json.Load<Batch>(File.ReadAllText(file.FullName,Encoding.UTF8));
                    if(!Valid(b.key)||file.Name!=b.key+".json"||b.items==null)throw new IOException();
                    var active=new List<object>();
                    var results=Path.Combine(LogDir,b.key+".moved");
                    HashSet<int> moved=null;
                    try{if(File.Exists(results))moved=Ids(results);}catch{unreadable++;}
                    var finished=new HashSet<int>();
                    foreach(var fn in closed[b.key])try{finished.UnionWith(Ids(fn));}catch{unreadable++;}
                    long total=0,available=0;
                    for(int i=0;i<b.items.Count;i++){
                        var r=b.items[i];total+=r.size;
                        if(finished.Contains(i)||(moved!=null&&!moved.Contains(i))||!File.Exists(r.dst))continue;
                        active.Add(new {id=i,path=r.src,to=r.dst,size=r.size,group=r.group});available+=r.size;
                    }
                    history.Add(b.key,b);
                    list.Add(new {b.key,b.mode,b.date,active,total,available,count=b.items.Count});
                }catch{unreadable++;}
            }
        }
        return new {list,unreadable};
    }
    static bool Valid(string id) {
        Guid value;
        return Guid.TryParseExact(id,"N",out value);
    }
    static void Save(Batch b) {
        Disk.EnsurePrivate(LogDir);
        var file=Path.Combine(LogDir,b.key+".json");
        string body=Json.Dump(b);
        byte[] bytes=Encoding.UTF8.GetBytes(body);
        using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            stream.Write(bytes,0,bytes.Length);stream.Flush(true);
        }
        if(File.ReadAllText(file,Encoding.UTF8)!=body)throw new IOException("撤销记录未写入，已停止");
    }
    static void Validate(Record r,Batch b) {
        bool cache=b.mode=="cache";
        var src=Disk.Norm(r.src); var dst=Disk.Norm(r.dst);
        if(b.mode=="transfer"){Transfer.Validate(r);return;}
        if(!Disk.CI.Equals(src,r.src)||!Disk.CI.Equals(dst,r.dst)||Disk.CI.Equals(src,dst)||
           !Disk.CI.Equals(Disk.Root(src),Disk.Root(dst))||String.IsNullOrEmpty(r.fid)||
           !Disk.Fixed(src)||!Disk.CI.Equals(new DriveInfo(Disk.Root(src)).DriveFormat,"NTFS"))
            throw new IOException("记录无效或磁盘不支持安全移动");
        if(cache){
            if(!Disk.Below(src,r.cacheRoot)||!(Disk.Below(r.cacheRoot,Disk.Local)||Disk.Below(r.cacheRoot,Path.GetFullPath(Path.Combine(Disk.Local,@"..\Roaming"))))||Disk.Below(src,Disk.State))
                throw new IOException("已跳过缓存范围之外的路径");
        }
        if(b.mode=="sort"){
            string group;
            if(!Disk.Types.TryGetValue(Path.GetExtension(src),out group)||
               !Disk.CI.Equals(Path.GetDirectoryName(dst),Path.Combine(Path.GetDirectoryName(src),group))||
               !Disk.CI.Equals(Path.GetExtension(src),Path.GetExtension(dst)))throw new IOException("归类记录不匹配");
        }else if(!Disk.CI.Equals(Path.GetDirectoryName(dst),Path.Combine(Disk.Vault(src),b.key))||
                 !Valid(Path.GetFileName(dst)))throw new IOException("暂存记录不匹配");
    }
    static void CheckSource(Entry e) {
        Disk.DirectoryGuard(Path.GetDirectoryName(e.path),e.cache!=null);
        var f=new FileInfo(e.path);
        if(!Disk.FileOK(f,e.cache!=null))throw new IOException("文件状态已变动");
        if(e.cache!=null){
            var cutoff=DateTime.UtcNow.AddDays(-e.cache.days);
            if(!Disk.Below(e.path,e.cache.baseDir)||f.LastWriteTimeUtc>cutoff||f.CreationTimeUtc>cutoff)
                throw new IOException("缓存仍在使用");
        }
    }
    static void CheckReturn(Record r,Batch batch,bool purge) {
        Validate(r,batch);
        if(batch.mode=="transfer"){
            if(purge||Disk.Exists(r.src))throw new IOException("原位置已被占用，不能撤销");
            using(new Pinned(r.dst,r.size,r.stamp,null,false)){}
            return;
        }
        Disk.DirectoryGuard(Path.GetDirectoryName(r.dst),batch.mode!="sort");
        if(purge){
            if(batch.mode=="sort")throw new IOException("归类文件不能从这里删除");
        }else{
            Disk.DirectoryGuard(Path.GetDirectoryName(r.src),batch.mode=="cache");
            if(Disk.Exists(r.src))throw new IOException("原位置已有同名文件，未覆盖");
        }
        using(new Pinned(r.dst,r.size,r.stamp,r.fid,false)){}
    }
    public Plan Preview(Request q,CancellationToken ct,Action<object> onProgress) {
        pending=null;
        var p=new Plan {act=q.mode};
        Scan source=null;
        if(p.reverse) {
            if(!history.TryGetValue(q.key,out p.batch))throw new IOException("请刷新操作记录");
            if(p.act=="purge" && p.batch.mode=="sort")throw new IOException("归类记录只支持撤销");
        }else{
            if(!scans.TryGetValue(q.key,out source))throw new IOException("结果已过期，请重新扫描");
            if(q.mode=="transfer" && source.mode=="large"){
                q.root=Disk.Norm(q.root);
                Disk.DirectoryGuard(q.root,false);
                if(Disk.CI.Equals(Disk.Root(source.root),Disk.Root(q.root)))throw new IOException("请选择另一块磁盘上的文件夹");
            }else if(q.mode!=(source.mode=="sort"?"sort":"stage"))throw new IOException("所选操作不适用");
            p.batch=new Batch{key=Disk.Id(),mode=q.mode=="transfer"?"transfer":source.mode,date=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")};
        }
        if(q.ids==null||q.ids.Length==0)throw new IOException("请先选中文件");
        var names=new HashSet<string>(Disk.CI);
        var time=Stopwatch.StartNew();int done=0;
        foreach(var id in q.ids.Distinct()){
            ct.ThrowIfCancellationRequested();
            if(time.ElapsedMilliseconds>200){time.Restart();onProgress(new {done,total=q.ids.Length});}
            done++;
            var step=new Step{id=id};
            string path="文件";
            try{
                if(p.reverse){
                    var r=p.batch.items[id];path=r.src;
                    CheckReturn(r,p.batch,p.act=="purge");step.record=r;
                }else{
                    var e=source.rows[id];path=e.path;step.entry=e;
                    CheckSource(e);
                    string target=e.to??Path.Combine(Disk.Vault(path),p.batch.key,Disk.Id());
                    if(q.mode=="transfer"){
                        target=Path.Combine(q.root,Path.GetFileName(path));
                        if(!names.Add(target))throw new IOException("本批中有同名目标，已跳过");
                        if(new DriveInfo(Disk.Root(target)).AvailableFreeSpace<p.size+e.size+16777216L)throw new IOException("目标盘剩余空间不足");
                    }
                    var r=new Record{src=path,dst=target,size=e.size,stamp=e.stamp,group=e.group,
                        fid=e.Pin(),cacheRoot=e.cache==null?null:e.cache.baseDir};
                    Validate(r,p.batch);
                    if(Disk.Exists(target))throw new IOException("目标重名，请重新扫描");
                    if(q.mode=="transfer"){
                        r.digest=Scan.Hash(path,()=>{ct.ThrowIfCancellationRequested();if(time.ElapsedMilliseconds>200){
                            time.Restart();onProgress(new {done=done-1,total=q.ids.Length,folder="校验 "+Path.GetFileName(path)});}});
                        using(new Pinned(path,e.size,e.stamp,r.fid,false)){}
                    }
                    if(p.act=="sort" && Directory.Exists(Path.GetDirectoryName(target)))Disk.DirectoryGuard(Path.GetDirectoryName(target),false);
                    step.id=p.batch.items.Count;step.record=r;p.batch.items.Add(r);
                }
                p.size+=step.record.size;p.steps.Add(step);
            }catch(OperationCanceledException){throw;}
            catch(Exception ex){p.Error(path,ex);}
        }
        if(p.steps.Count>0)pending=p;
        return p;
    }
    public void Discard(){pending=null;}
    static void Stage(Step step,Plan p) {
        var r=step.record;
        CheckSource(step.entry);Validate(r,p.batch);
        if(p.act=="transfer"){Transfer.Move(r,false);return;}
        string folder=Path.GetDirectoryName(r.dst);
        if(p.act=="sort"){
            if(!Directory.Exists(folder))Directory.CreateDirectory(folder);
            Disk.DirectoryGuard(folder,false);
        }else{
            string vault=Disk.Vault(r.src);
            Disk.EnsurePrivate(folder);
            if(!Disk.CI.Equals(Disk.Root(vault),Disk.Root(Disk.State)))
                File.SetAttributes(vault,File.GetAttributes(vault)|FileAttributes.Hidden);
        }
        var e=step.entry;
        using(var keep=e.keep==null?null:new Pinned(e.keep,e.size,e.twinStamp,e.twinId,false)){
            if(keep!=null){
                if(!Disk.CI.Equals(Path.GetDirectoryName(e.path),Path.GetDirectoryName(e.keep))||
                    Scan.Hash(e.keep,()=>{})!=e.hash||Scan.Hash(e.path,()=>{})!=e.hash)
                    throw new IOException("原件已变化，跳过副本");
            }
            using(var f=new Pinned(r.src,r.size,r.stamp,r.fid,true))f.Move(r.dst);
        }
        using(new Pinned(r.dst,r.size,r.stamp,r.fid,false)){}
        if(File.Exists(r.src))throw new IOException("源路径仍有文件，请核对记录");
    }
    static void Return(Step s,Plan p) {
        var r=s.record;bool purge=p.act=="purge";
        CheckReturn(r,p.batch,purge);
        if(p.batch.mode=="transfer"){Transfer.Move(r,true);return;}
        using(var f=new Pinned(r.dst,r.size,r.stamp,r.fid,true)){
            if(purge)f.Purge();else f.Move(r.src);
        }
        if(Disk.Exists(r.dst))throw new IOException("文件仍在目标目录，请核对记录");
        if(!purge)using(new Pinned(r.src,r.size,r.stamp,r.fid,false)){}
    }
    public object Commit(string id,Action<object> report) {
        var p=pending;pending=null;
        if(p==null||id!=p.id)throw new IOException("预览已过期，请重新选择");
        if(Disk.Game())throw new IOException("游戏运行中，暂不执行磁盘操作");
        if(!p.reverse)Save(p.batch);
        int done=0,ok=0;
        long bytes=0;
        var timer=Stopwatch.StartNew();
        var confirmed=new List<int>();bool uncertain=false;
        foreach(var s in p.steps){
            if(timer.ElapsedMilliseconds>160||s.record.size>=104857600L){
                timer.Restart();report(new {done,total=p.steps.Count,folder=Path.GetFileName(s.record.src)});
            }
            try{
                if(p.reverse)Return(s,p);else Stage(s,p);
                ok++;bytes+=s.record.size;confirmed.Add(s.id);
            }catch(Exception ex){
                if(!p.reverse&&!File.Exists(s.record.src)&&File.Exists(s.record.dst))uncertain=true;
                p.Error(s.record.src,ex);
            }
            done++;
        }
        try{if(!uncertain)Receipt(p,confirmed);}catch(Exception err){p.Error("记录",err);}
        scans.Clear();history.Clear();
        return new {ok,bytes,act=p.act,failed=p.skipped,errors=p.errors};
    }
}
}
