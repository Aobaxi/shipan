#if CHECKS
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;

namespace Shipan {
static class Checks {
    static int passed=0;
    static readonly List<string> made=new List<string>();
    static Shelf s=new Shelf();
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateHardLink(string newName,string existing,IntPtr unused);
    static void Assert(bool ok,string msg) {
        if(!ok)throw new Exception(msg);
        Console.WriteLine("PASS  "+msg);passed++;
    }
    static string Dir(string parent,string name) {
        string p=Path.Combine(parent,name);
        Directory.CreateDirectory(p);return p;
    }
    static string Add(string root,string name,string data) {
        string p=Path.Combine(root,name);File.WriteAllText(p,data,Encoding.UTF8);return p;
    }
    static Scan Run(string mode,string root) {
        var a=new Scan(new Request{mode=mode,root=root},CancellationToken.None,x=>{});
        a.Run();s.Remember(a);return a;
    }
    static Plan Plan(string key,string mode,int id,string dest=null) {
        return s.Preview(new Request{key=key,mode=mode,ids=new[]{id},root=dest},CancellationToken.None,x=>{});
    }
    static string Execute(Plan p,bool success) {
        string result=Json.Dump(s.Commit(p.id,x=>{}));
        if(!result.Contains(success?"\"ok\":1":"\"ok\":0"))throw new Exception(result);
        s.History();return result;
    }
    static string Area(string parent){
        var name="ShipanCheck_"+Disk.Id();
        var target=Path.Combine(parent,name);
        if(Directory.Exists(target))throw new IOException();
        var dir=Dir(parent,name);
        made.Add(dir);return dir;
    }
    // The test data is a sibling of the build, outside the protected executable folder.
    static readonly string sandbox=Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\')).FullName;
    static void Test(){
        Disk.DirectoryGuard(sandbox,false);
        string test=Area(sandbox);
        var other=Dir(test,"Other");
        Disk.State=Dir(test,"State");Disk.Local=Dir(test,"Local");
        var work=Dir(test,"素材");
        var nest=Dir(work,"子目录");
        var docs=Dir(work,"文档");
        var a=Add(work,"桥梁报告.pdf","自建数据01");
        Add(docs,"桥梁报告.pdf","自建数据02");
        Add(nest,"桥梁报告.pdf","自建数据01");
        Add(Dir(work,"百度网盘"),"不可触碰.pdf","自建数据03");
        Add(work,"setup.dll","app");
        var b=Add(work,"报告副本.pdf","自建数据01");
        File.SetLastWriteTimeUtc(a,DateTime.UtcNow.AddDays(-1));
        var dup=Run("dup",work);
        Assert(dup.rows.Count==1&&dup.rows[0].path==b&&dup.rows[0].keep==a,"same-folder SHA256 and protected original");
        var p=Plan(dup.key,"stage",0);
        Assert(p.steps.Count==1&&File.Exists(b)&&!File.Exists(p.steps[0].record.dst),"read-only preview");
        File.AppendAllText(a,"changed");
        Execute(p,false);Assert(File.Exists(b),"changed original blocks duplicate removal");
        var large=Run("large",work);
        Assert(large.rows.Count==4&&large.folders.Count==3,"filtered folders and application files");
        var games=Dir(work,"steamapps");
        Add(games,"not-a-download.exe","install");
        var meter=Run("large",work);
        Assert(meter.rows.Count==4&&meter.folders.Any(y=>y.path==games&&y.size>0&&y.locked),"application folders measured only");
        Assert(Run("large",games).rows.Count==0,"protected folder drill-down is read-only");
        bool blocked=false;
        try{Run("sort",games);}catch(IOException){blocked=true;}
        Assert(blocked,"protected directories cannot be organized");
        var sort=Run("sort",work);
        Assert(sort.rows.Count==2 && sort.rows.Any(x=>x.to.EndsWith(" (2).pdf")),"top-level sort and name collision");
        p=Plan(sort.key,"sort",sort.rows.Single(x=>x.path==a).id);
        var dest=p.steps.Single().record.dst;
        Execute(p,true);Assert(!File.Exists(a)&&File.Exists(dest),"sort, journal and read-back");
        s=new Shelf();s.History();var undo=Plan(p.batch.key,"restore",0);
        Execute(undo,true);Assert(File.Exists(a)&&!File.Exists(dest),"restore after restarting");
        var again=Run("sort",work);
        var newBatch=Plan(again.key,"sort",again.rows.Single(x=>x.path==a).id);
        Execute(newBatch,true);
        var results=Json.Dump(s.History());
        Assert(results.Split(new[]{p.batch.items[0].fid},StringSplitOptions.None).Length==1 && results.Split(new[]{"\"id\":0"},StringSplitOptions.None).Length==2,"a restored batch never reactivates");
        Execute(Plan(newBatch.batch.key,"restore",0),true);
        large=Run("large",work);
        p=Plan(large.key,"stage",large.rows.First(x=>x.path==a).id);
        File.AppendAllText(a,"changed again");Execute(p,false);
        Assert(File.Exists(a),"changed source after preview");
        large=Run("large",work);
        using(File.Open(a,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){
            var locked=Plan(large.key,"stage",large.rows.First(x=>x.path==a).id);
            Assert(locked.skipped==1 && locked.steps.Count==0,"locked files skipped");
        }
        p=Plan(large.key,"stage",large.rows.First(x=>x.path==b).id);
        Execute(p,true);
        Assert(!File.Exists(b)&&File.Exists(p.steps[0].record.dst),"same-volume quarantine");
        Add(work,"报告副本.pdf","新文件");
        Assert(Plan(p.batch.key,"restore",0).skipped==1,"never overwrite on restore");
        var purge=Plan(p.batch.key,"purge",0);
        Execute(purge,true);
        Assert(File.Exists(b)&&!File.Exists(p.steps[0].record.dst),"purge only selected quarantine object");
        large=Run("large",work);
        bool sameDriveBlocked=false;
        try{ Plan(large.key,"transfer",large.rows.First(x=>x.path==a).id,other); }
        catch(IOException){sameDriveBlocked=true;}
        Assert(sameDriveBlocked && File.Exists(a) && !File.Exists(Path.Combine(other,Path.GetFileName(a))),"same-drive transfer rejected");
        var temp=Dir(Disk.Local,"Temp");
        var old=Add(temp,"old.tmp","cache-data");
        File.SetCreationTimeUtc(old,DateTime.UtcNow.AddDays(-10));File.SetLastWriteTimeUtc(old,DateTime.UtcNow.AddDays(-10));
        Add(temp,"new.tmp","fresh-data");
        var cache=Run("cache",null);
        Assert(cache.rows.Count==1&&cache.rows[0].path==old,"cache age checks creation and write time");
        p=Plan(cache.key,"stage",0);Execute(p,true);Execute(Plan(p.batch.key,"restore",0),true);
        Assert(File.Exists(old),"undo cache staging");
        Assert(CreateHardLink(Path.Combine(work,"link.pdf"),a,IntPtr.Zero),"generate test hard link");
        large=Run("large",work);
        Assert(Plan(large.key,"stage",large.rows.First(x=>x.path==a).id).skipped==1,"hard links rejected");
        bool cancelled=false;
        try {new Scan(new Request{mode="large",root=work},new CancellationToken(true),x=>{}).Run();}
        catch(OperationCanceledException){cancelled=true;}
        Assert(cancelled,"cancelled scan");
    }
    public static int Main() {
        Console.OutputEncoding=Encoding.UTF8;
        try{
            Test();Console.WriteLine("TOTAL "+passed);
            return 0;
        }catch(Exception ex){Console.WriteLine(ex.ToString());return 1;}
        finally{
            foreach(var testDir in made){
                string actual=Path.GetFullPath(testDir);
                if(Disk.CI.Equals(Path.GetDirectoryName(actual),sandbox) &&
                   Path.GetFileName(actual).StartsWith("ShipanCheck_")&&Path.GetFileName(actual).Length==44 &&
                   !Disk.UnsafeAttr(File.GetAttributes(actual)))
                    Directory.Delete(actual,true);
            }
        }
    }
}
}
#endif
