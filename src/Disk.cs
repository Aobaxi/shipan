using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ComponentModel;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System.Web.Script.Serialization;

namespace Shipan {
static class Json {
    public static JavaScriptSerializer Codec() { return new JavaScriptSerializer { MaxJsonLength=64000000 }; }
    public static string Dump(object value) { return Codec().Serialize(value); }
    public static T Load<T>(string text) { return Codec().Deserialize<T>(text); }
}
static class Disk {
    public static readonly StringComparer CI=StringComparer.OrdinalIgnoreCase;
    public static string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string Home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string State=Path.Combine(Local,"Shipan");
    public static string Desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    public static string Documents=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    public static string Downloads=Environment.ExpandEnvironmentVariables(Convert.ToString(Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",
        "{374DE290-123F-4565-9164-39C4925E467B}",Path.Combine(Home,"Downloads"))));
    public static string Id() {return Guid.NewGuid().ToString("N");}
    public static string Root(string p) {return Path.GetPathRoot(p).ToUpperInvariant();}
    public static string Norm(string p) {
        if (String.IsNullOrWhiteSpace(p) || p.Length<3 || p[1]!=':' || p[2]!='\\' || p.IndexOf(':',2)>=0)
            throw new IOException("请选择本机磁盘上的文件夹");
        string full=Path.GetFullPath(p);
        return full.Length==3?Root(full):full.TrimEnd('\\');
    }
    public static bool Below(string path,string folder) {
        return !String.IsNullOrWhiteSpace(folder) && (CI.Equals(path,folder) ||
            path.StartsWith(folder.TrimEnd('\\')+@"\",StringComparison.OrdinalIgnoreCase));
    }
    public static bool Game() {
        foreach(string name in new[]{"cs2","VALORANT","VALORANT-Win64-Shipping","DeltaForce","DeltaForceClient-Win64-Shipping"}) {
            var procs=Process.GetProcessesByName(name);
            foreach(var p in procs)p.Dispose();
            if(procs.Length>0)return true;
        }
        return false;
    }
    public static bool Fixed(string path) {
        var drive=new DriveInfo(Root(path));
        return drive.DriveType==DriveType.Fixed && drive.IsReady;
    }
    public static object Info() {
        var ds=new List<object>();
        foreach(var d in DriveInfo.GetDrives()) try {
            if(d.DriveType!=DriveType.Fixed||!d.IsReady||d.TotalSize<=0)continue;
            bool system=CI.Equals(d.Name,Root(Environment.SystemDirectory));
            ds.Add(new {root=d.Name, total=d.TotalSize, free=d.AvailableFreeSpace, label=d.VolumeLabel,
                system, fs=d.DriveFormat});
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return new {drives=ds, downloads=Downloads, desktop=Desktop, documents=Documents, home=Home,
            time=DateTime.Now.ToString("HH:mm:ss"), game=Game()};
    }
    public static string Vault(string path) {
        var root=Root(path);
        return CI.Equals(root,Root(State)) ? Path.Combine(State,"Vault") :
            Path.Combine(root,".Shipan-"+WindowsIdentity.GetCurrent().User.Value);
    }
    static readonly string[] BlockNames={ "onedrive","pikpak","baidunetdisk","baiduyun","baidupan","baidusyncdisk",
        "百度网盘","百度云","夸克","quark","aliyundrive","alipandrive","阿里云盘","阿里云","天翼云盘","坚果云","nutstore",
        "dropbox","googledrive","google drive","icloud","115网盘","123云盘","微云","同步盘","网盘","云盘","cloud drive","clouddrive","megasync" };
    static readonly HashSet<string> Skip=new HashSet<string>(new[]{"System Volume Information","$Recycle.Bin",
        "Windows","Windows.old","Program Files","Program Files (x86)","ProgramData","Recovery","PerfLogs",
        "Config.Msi","Boot","EFI","AppData","MicrosoftEdgeBackups","System32","WindowsApps","WpSystem",
        "MSOCache","Documents and Settings","node_modules","__pycache__","venv",
        "steamapps","riot games","wegame","steam","windows kits","ModifiableWindowsApps","XboxGames"},CI);
    public static bool Cloud(string part) {
        foreach(string s in BlockNames)if(part.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0)return true;
        return false;
    }
    static readonly string[] Protected={Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'),
        Path.Combine(Home,"AppData"),Environment.GetEnvironmentVariable("OneDrive"),Environment.GetEnvironmentVariable("OneDriveCommercial")};
    public static bool BlockPart(string name) {
        return name.StartsWith(".")||name.StartsWith("$")||Skip.Contains(name)||Cloud(name)||
            name.EndsWith(" ")||name.EndsWith(".");
    }
    const FileAttributes Offline=(FileAttributes)(0x40000|0x400000|0x1000);
    public static bool UnsafeAttr(FileAttributes a) {
        return (a & (FileAttributes.System|FileAttributes.ReparsePoint|Offline))!=0;
    }
    static readonly HashSet<string> StatsNames=new HashSet<string>(new[]{"Windows","Windows.old","Program Files","Program Files (x86)","ProgramData","AppData",
        "steamapps","steam","SteamLibrary","Riot Games","WeGame","XboxGames","NVIDIA","Epic Games","Windows Kits","ModifiableWindowsApps","node_modules","venv",
        "Battle.net","EA Games","Rockstar Games","Ubisoft","SteamGames","Program Files (Arm)","Games","游戏","腾讯游戏"},CI);
    public static bool StatsOnly(string name){return StatsNames.Contains(name);}
    public static bool ReadArea(string path){return path.Split('\\').Any(StatsOnly);}
    public static void DirectoryGuard(string path,bool internalArea,bool stats=false) {
        path=Norm(path);
        if(!Fixed(path))throw new IOException("只支持本机固定磁盘");
        if(!internalArea && Protected.Any(x=>Below(path,x)) && !(stats && ReadArea(path)))throw new IOException("已跳过系统、应用或同步目录");
        var dir=new DirectoryInfo(path);
        while(dir.Parent!=null) {
            if(!dir.Exists)throw new DirectoryNotFoundException("目录不存在或无法读取");
            var a=dir.Attributes;
            if(UnsafeAttr(a)||Cloud(dir.Name)||(!internalArea && !(stats && StatsOnly(dir.Name)) && (StatsOnly(dir.Name)||BlockPart(dir.Name)||(a&FileAttributes.Hidden)!=0)))
                throw new IOException("已跳过链接、隐藏目录或云盘路径");
            dir=dir.Parent;
        }
    }
    public static void EnsurePrivate(string path) {
        if(!Directory.Exists(path)) {
            string parent=Path.GetDirectoryName(path);
            if(!Directory.Exists(parent))EnsurePrivate(parent);
            DirectoryGuard(parent,true);
            Directory.CreateDirectory(path);
        }
        DirectoryGuard(path,true);
    }
    public static bool Exists(string p) {
        try { File.GetAttributes(p); return true; }
        catch(FileNotFoundException){return false;} catch(DirectoryNotFoundException){return false;}
    }
    public static bool FileOK(FileInfo f,bool cache) {
        var a=f.Attributes;
        if(UnsafeAttr(a)||(a&(FileAttributes.ReadOnly|FileAttributes.Hidden|FileAttributes.Directory))!=0 ||
           f.Name.StartsWith(".") || f.Name.StartsWith("$") || f.Name.StartsWith("~") ||
           f.Name.EndsWith(".") || f.Name.EndsWith(" ") || f.Length==0)return false;
        if(!cache && (Cloud(f.Name)||!Types.ContainsKey(f.Extension)))return false;
        return true;
    }
    public static readonly Dictionary<string,string> Types=MakeTypes();
    static Dictionary<string,string> MakeTypes(){
        var result=new Dictionary<string,string>(CI);
        Action<string,string> add=(name,exts)=>{foreach(var x in exts.Split(' '))result["."+x]=name;};
        add("文档","pdf doc docx docm rtf txt md odt epub mobi azw3 wps caj");
        add("表格","xls xlsx xlsm csv ods et");
        add("演示文稿","ppt pptx pps ppsx odp dps");
        add("图纸与模型","dwg dxf dgn rvt skp stl obj ifc 3dm fbx step stp blend mct");
        add("图片","jpg jpeg png webp gif svg tif tiff avif bmp heic heif raw cr2 nef dng psd ai ico");
        add("视频","mp4 avi mov mkv ts mts flv webm wmv m4v mpg mpeg rmvb m2ts");
        add("音频","mp3 aac flac wav m4a ogg opus wma ape alac");
        add("压缩包","zip rar 7z tar gz xz bz2 tgz zst cab");
        add("安装包与镜像","exe msi msix msixbundle apk dmg iso img");
        return result;
    }
}

// Pin the NTFS object while checking its identity and while changing the directory entry.
sealed class Pinned : IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    struct Info {
        public uint Attr;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Write;
        public uint Volume,Hi,Lo,Links,IndexHi,IndexLo;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr tmpl);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle h,out Info info);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle h,int cls,IntPtr data,uint len);
    SafeFileHandle h;
    public string Identity;
    public Pinned(string path,long size,long stamp,string expected,bool mutate) {
        h=CreateFile(path,mutate?0x80010080U:0x80000080U,mutate?0U:1U,IntPtr.Zero,3,0x00200000,IntPtr.Zero);
        try {
            if(h.IsInvalid)throw new Win32Exception(Marshal.GetLastWin32Error());
            Info i;
            if(!GetFileInformationByHandle(h,out i))throw new Win32Exception(Marshal.GetLastWin32Error());
            Identity=i.Volume.ToString("X8")+i.IndexHi.ToString("X8")+i.IndexLo.ToString("X8")+
                i.Created.dwHighDateTime.ToString("X8")+i.Created.dwLowDateTime.ToString("X8");
            long write=((long)i.Write.dwHighDateTime<<32)+(uint)i.Write.dwLowDateTime;
            if(i.Links!=1 || Disk.UnsafeAttr((FileAttributes)i.Attr) || (i.Attr&0x13)!=0 ||
               size!=((long)i.Hi<<32)+i.Lo || stamp!=write || (expected!=null && expected!=Identity))
                throw new IOException("文件已变动、受保护或存在硬链接");
        }catch{h.Dispose();throw;}
    }
    public void Move(string dest) {
        // FILE_RENAME_INFO x64. ReplaceIfExists is always FALSE.
        byte[] name=Encoding.Unicode.GetBytes(dest);
        int len=24+name.Length;
        IntPtr ptr=Marshal.AllocHGlobal(len);
        try {
            Marshal.Copy(new byte[len],0,ptr,len);
            Marshal.WriteInt32(ptr,16,name.Length);
            Marshal.Copy(name,0,IntPtr.Add(ptr,20),name.Length);
            if(!SetFileInformationByHandle(h,3,ptr,(uint)len))throw new Win32Exception(Marshal.GetLastWin32Error());
        }finally{Marshal.FreeHGlobal(ptr);}
    }
    public void Purge() {
        IntPtr ptr=Marshal.AllocHGlobal(4);
        try{
            Marshal.WriteInt32(ptr,1);
            if(!SetFileInformationByHandle(h,4,ptr,4))throw new Win32Exception(Marshal.GetLastWin32Error());
        }finally{Marshal.FreeHGlobal(ptr);}
    }
    public void Dispose(){h.Dispose();}
}
}
