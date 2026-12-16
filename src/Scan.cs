using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.ComponentModel;
using System.Threading;
using System.Security.Cryptography;

namespace Shipan {
class Request {
    public string cmd, req, mode, root, key, plan;
    public int[] ids;
    public int mb,days;
}
class CachePath {
    public string group,baseDir;
    public int days;
    public CachePath(string name,string path,int minimum){group=name;baseDir=Disk.Norm(path);days=minimum;}
    public static List<CachePath> ListRoots(){
        var result=new List<CachePath>();
        Action<string,string,int> add=(name,rel,days)=>result.Add(new CachePath(name,Path.Combine(Disk.Local,rel),days));
        add("临时文件","Temp",7);
        add("崩溃报告","CrashDumps",7);
        add("错误报告",@"Microsoft\Windows\WER\ReportArchive",7);
        add("图形缓存","D3DSCache",7);
        add("图形缓存",@"NVIDIA\DXCache",7);
        add("图形缓存",@"NVIDIA\GLCache",7);
        add("开发缓存",@"pip\Cache\http-v2",14);
        add("开发缓存",@"npm-cache\_logs",14);
        add("开发缓存",@"npm-cache\_cacache\content-v2",14);
        string roaming=Path.GetFullPath(Path.Combine(Disk.Local,@"..\Roaming"));
        foreach(var app in new[]{"Cursor","Code","GenOffice","Motrix","CherryStudio","KOOK","QQ","dreamina-desktop","VipVideo","5E对战平台","Docker Desktop","anythingllm-desktop"}){
            foreach(var area in new[]{@"Cache\Cache_Data",@"Code Cache\js",@"Code Cache\wasm","GPUCache"})
                add("应用缓存",Path.Combine(roaming,app,area),7);
        }
        foreach(string browser in new[]{"Edge","Chrome"}) {
            var user=Path.Combine(Disk.Local,browser=="Edge"?@"Microsoft\Edge\User Data":@"Google\Chrome\User Data");
            try{
                Disk.DirectoryGuard(user,true);
                foreach(var sub in new DirectoryInfo(user).GetDirectories()){
                    if(sub.Name!="Default" && !sub.Name.StartsWith("Profile "))continue;
                    if(Disk.UnsafeAttr(sub.Attributes))continue;
                    foreach(var part in new[]{@"Cache\Cache_Data",@"Code Cache\js",@"Code Cache\wasm","GPUCache"})
                        add(browser+" 缓存",Path.Combine(sub.FullName,part),7);
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return result;
    }
}
class Entry {
    public int id;
    public string path, group, keep, to, fid, twinId, hash;
    public long size, stamp, twinStamp;
    public CachePath cache;
    public Entry(FileInfo file) {
        path=file.FullName;size=file.Length;stamp=file.LastWriteTimeUtc.ToFileTimeUtc();
    }
    public object View(){
        return new {id,path,group,size,keep,to,day=DateTime.FromFileTimeUtc(stamp).ToLocalTime().ToString("yyyy-MM-dd")};
    }
    public string Pin() {
        using(var f=new Pinned(path,size,stamp,fid,false))return f.Identity;
    }
}
class Bucket {
    public string path; public long size,count; public bool direct,locked;
    public void Add(long bytes){size+=bytes;count++;}
}
class Scan {
    public readonly string key=Disk.Id();
    public string mode,root;
    public readonly List<Entry> rows=new List<Entry>();
    public readonly List<Bucket> folders=new List<Bucket>();
    public int skipped,dirs,files,checks,mb,days;
    public bool limited;
    public long bytes;
    const int Cap=50000;
    readonly CancellationToken token;
    readonly Action<object> report;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Stopwatch game=Stopwatch.StartNew();
    readonly HashSet<string> targets=new HashSet<string>(Disk.CI);
    public Scan(Request q,CancellationToken ct,Action<object> progress) {
        mode=q.mode;token=ct;report=progress;mb=Math.Max(0,Math.Min(102400,q.mb));
        days=new[]{1,3,7,14,30}.Contains(q.days)?q.days:7;
        if(mode!="cache")root=Disk.Norm(q.root);
    }
    public object View(){
        return new {key,mode,root,skipped,dirs,files,checks,mb,days,bytes,limited,
            folders=folders.OrderByDescending(x=>x.size).Take(1000).ToArray(),folderCount=folders.Count,
            items=rows.Select(x=>x.View()).ToArray(),time=DateTime.Now.ToString("HH:mm:ss")};
    }
    void Tick(string folder) {
        token.ThrowIfCancellationRequested();
        if(game.ElapsedMilliseconds>2500) {
            game.Restart();
            if(Disk.Game())throw new IOException("检测到游戏在运行，已停止扫描");
        }
        if(clock.ElapsedMilliseconds<170)return;
        clock.Restart();
        report(new {files,dirs,checks,bytes,folder,found=rows.Count});
    }
    public static string Hash(string file,Action tick) {
        using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,262144,FileOptions.SequentialScan))
        using(var sha=SHA256.Create()) {
            byte[] buf=new byte[524288];
            int n;
            while((n=stream.Read(buf,0,buf.Length))>0) {
                tick(); sha.TransformBlock(buf,0,n,buf,0);
            }
            sha.TransformFinalBlock(buf,0,0);
            return Convert.ToBase64String(sha.Hash);
        }
    }
    public void Run() {
        if(Disk.Game())throw new IOException("游戏运行中，已暂停磁盘扫描");
        if(mode=="cache"){
            foreach(var c in CachePath.ListRoots()){
                c.days=c.group=="开发缓存"?Math.Max(14,days):days;
                if(!Directory.Exists(c.baseDir))continue;
                try{Disk.DirectoryGuard(c.baseDir,true);Walk(c.baseDir,c);}
                catch(DirectoryNotFoundException){skipped++;}
                catch(UnauthorizedAccessException){skipped++;}
                catch(IOException e){if(e.Message.Contains("游戏"))throw;skipped++;}
            }
        }else{
            if(mode!="large"&&mode!="dup"&&mode!="sort")throw new IOException("扫描类型无效");
            Disk.DirectoryGuard(root,false,mode=="large");
            if(mode=="sort" && root.Length==3)throw new IOException("请选择具体的文件夹，不能整理磁盘根目录");
            Walk(root,null);
        }
        if(mode=="sort")rows.Sort((a,b)=>String.Compare(a.to,b.to,StringComparison.CurrentCultureIgnoreCase));
        else rows.Sort((a,b)=>b.size.CompareTo(a.size));
        for(int i=0;i<rows.Count;i++)rows[i].id=i;
    }
    void Walk(string start,CachePath cache) {
        var stack=new Stack<Tuple<DirectoryInfo,Bucket,bool>>();
        Bucket first=null;
        bool measure=mode=="large"&&Disk.ReadArea(start);
        if(mode=="large"){ first=new Bucket{path=start,direct=true,locked=measure};folders.Add(first); }
        stack.Push(Tuple.Create(new DirectoryInfo(start),first,measure));
        var threshold=(long)mb*1024*1024;
        long old=cache!=null?DateTime.UtcNow.AddDays(-cache.days).ToFileTimeUtc():0;
        while(stack.Count>0){
            var frame=stack.Pop();var dir=frame.Item1;var bucket=frame.Item2;
            Tick(dir.FullName);
            List<Entry> dup=mode=="dup"?new List<Entry>():null;
            dirs++;
            try{
                if(dir.Parent!=null && Disk.UnsafeAttr(dir.Attributes)){skipped++;continue;}
                foreach(var node in dir.EnumerateFileSystemInfos()){
                    Tick(dir.FullName);
                    try{
                        if(Disk.UnsafeAttr(node.Attributes)){skipped++;continue;}
                        var sub=node as DirectoryInfo;
                        if(sub!=null){
                            if(mode=="sort")continue;
                            bool special=Disk.StatsOnly(node.Name);
                            if((special && mode!="large") || (!special && ((node.Attributes&FileAttributes.Hidden)!=0 || Disk.BlockPart(node.Name))) ||
                               Disk.Below(node.FullName,Disk.State) || Disk.Below(node.FullName,AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'))){
                                skipped++;continue;
                            }
                            var branch=bucket;
                            if(mode=="large" && Disk.CI.Equals(start,dir.FullName)){
                                branch=new Bucket{path=sub.FullName,locked=special||frame.Item3};folders.Add(branch);
                            }
                            stack.Push(Tuple.Create(sub,branch,special||frame.Item3));continue;
                        }
                        FileInfo file=(FileInfo)node;
                        if((file.Attributes&FileAttributes.Hidden)!=0)continue;
                        files++;bytes+=file.Length;
                        if(bucket!=null)bucket.Add(file.Length);
                        if(frame.Item3 || file.Length<threshold || !Disk.FileOK(file,cache!=null))continue;
                        var item=new Entry(file);
                        if(cache!=null){
                            if(item.stamp>old || file.CreationTimeUtc.ToFileTimeUtc()>old || Disk.Cloud(file.Name))continue;
                            item.group=cache.group;item.cache=cache;
                        }else item.group=Disk.Types[file.Extension];
                        if(mode=="dup"){dup.Add(item);continue;}
                        if(mode=="sort"){
                            string folder=Path.Combine(start,item.group);
                            if(Disk.CI.Equals(item.group,dir.Name))continue;
                            if(Disk.Exists(folder))Disk.DirectoryGuard(folder,false);
                            string target=Path.Combine(folder,file.Name);
                            for(int n=2; Disk.Exists(target)||targets.Contains(target);n++) {
                                if(n>20000)throw new IOException("同名文件过多");
                                target=Path.Combine(folder,Path.GetFileNameWithoutExtension(file.Name)+" ("+n+")"+file.Extension);
                            }
                            targets.Add(target);item.to=target;
                        }
                        if(rows.Count<Cap)rows.Add(item);else limited=true;
                    }catch(UnauthorizedAccessException){skipped++;}catch(IOException){skipped++;}
                    catch(System.Security.SecurityException){skipped++;}catch(ArgumentException){skipped++;}
                }
            }catch(UnauthorizedAccessException){skipped++;}catch(IOException e){if(e.Message.Contains("游戏"))throw;skipped++;}
            catch(System.Security.SecurityException){skipped++;}
            if(dup!=null)ComparePeers(dup,dir.FullName);
        }
    }
    void ComparePeers(List<Entry> candidates,string folder) {
        foreach(var peers in candidates.GroupBy(x=>x.size).Where(g=>g.Count()>1)) {
            var map=new Dictionary<string,Entry>();
            foreach(var f in peers.OrderBy(x=>x.stamp).ThenBy(x=>x.path.Length).ThenBy(x=>x.path)){
                Tick(folder);
                try{
                    f.fid=f.Pin();
                    string hash=Hash(f.path,()=>Tick(folder));
                    f.Pin();checks++;
                    Entry first;
                    if(!map.TryGetValue(hash,out first)){map[hash]=f;continue;}
                    if(Disk.CI.Equals(first.path,f.path)||first.fid==f.fid)continue;
                    f.keep=first.path;f.twinId=first.fid;f.twinStamp=first.stamp;f.hash=hash;
                    if(rows.Count<Cap)rows.Add(f);else limited=true;
                }catch(IOException e){if(e.Message.Contains("游戏"))throw;skipped++;}
                catch(UnauthorizedAccessException){skipped++;}catch(Win32Exception){skipped++;}
            }
        }
    }
}
}
