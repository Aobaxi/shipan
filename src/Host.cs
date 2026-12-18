using System;
using System.IO;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Reflection;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("拾盘 · 磁盘清理与整理")]
[assembly: AssemblyProduct("拾盘")]
[assembly: AssemblyVersion("1.1.0.0")]
namespace Shipan {
static class Host {
    [DllImport("user32.dll")] public static extern int GetDpiForSystem();
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h,int name,ref int value,int len);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    static void Activate(){
        using(var own=Process.GetCurrentProcess()){
            foreach(var app in Process.GetProcessesByName(own.ProcessName))using(app)try{
                if(app.Id==own.Id||app.MainWindowHandle==IntPtr.Zero||app.MainModule.FileName!=own.MainModule.FileName)continue;
                if(IsIconic(app.MainWindowHandle))ShowWindowAsync(app.MainWindowHandle,9);
                SetForegroundWindow(app.MainWindowHandle);
                return;
            }catch{}
        }
    }
    [STAThread]
    public static void Main(){
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException+=(s,e)=>Log(e.Exception);
        AppDomain.CurrentDomain.UnhandledException+=(s,e)=>Log(e.ExceptionObject as Exception);
        try{
            using(var single=new Mutex(false,@"Local\Shipan.Main.v1")){
                try{if(!single.WaitOne(0)){Activate();return;}}catch(AbandonedMutexException){}
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using(var win=new Desktop()){
                    Application.Run(win);
                    single.ReleaseMutex();
                }
            }
        }catch(Exception ex){Log(ex);}
    }
    public static void Log(Exception ex) {
        try{
            var file=Path.Combine(Path.GetTempPath(),"Shipan-error-"+Disk.Id()+".txt");
            File.WriteAllText(file,ex.ToString(),new UTF8Encoding(false));
        }catch{}
    }
}

sealed class Desktop:Form {
    WebView2 browser=new WebView2();
    Shelf shelf=new Shelf();
    CancellationTokenSource active;
    bool writing;
    const string origin="https://shipan.local/";
    public Desktop(){
        Text="拾盘   ·   磁盘清理与整理";
        StartPosition=FormStartPosition.CenterScreen;
        var area=Screen.PrimaryScreen.WorkingArea;
        float scale=Host.GetDpiForSystem()/96f;
        Size=new Size(Math.Min((int)(1248*scale),area.Width-24),Math.Min((int)(838*scale),area.Height-28));
        MinimumSize=new Size(Math.Min((int)(872*scale),Width),Math.Min((int)(598*scale),Height));
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor=Color.FromArgb(249,250,249);
        browser.DefaultBackgroundColor=BackColor;
        browser.Dock=DockStyle.Fill;Controls.Add(browser);
        Shown+=async(s,e)=>await Init();
        FormClosing+=(s,e)=>{
            if(writing){e.Cancel=true;Send(new {eventName="closing"});return;}
            if(active!=null)active.Cancel();
        };
    }
    async Task Init(){
        try{
            string folder=Path.Combine(Disk.State,"WebView");
            Disk.EnsurePrivate(folder);
            var env=await CoreWebView2Environment.CreateAsync(null,folder,new CoreWebView2EnvironmentOptions("--disable-background-networking --disable-features=msEdgeSidebarV2"));
            await browser.EnsureCoreWebView2Async(env);
            var core=browser.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled=false;
            core.Settings.AreBrowserAcceleratorKeysEnabled=false;
            core.Settings.AreDefaultScriptDialogsEnabled=false;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.IsStatusBarEnabled=false;
            core.Settings.IsZoomControlEnabled=false;
            core.Settings.IsPasswordAutosaveEnabled=false;
            core.Settings.IsGeneralAutofillEnabled=false;
            core.Settings.IsBuiltInErrorPageEnabled=false;
            core.Settings.IsPinchZoomEnabled=false;
            browser.AllowExternalDrop=false;
            core.NewWindowRequested+=(s,e)=>e.Handled=true;
            core.NavigationStarting+=(s,e)=>e.Cancel=e.Uri!=origin;
            core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
            core.DownloadStarting+=(s,e)=>e.Cancel=true;
            byte[] page;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("page"))
            using(var output=new MemoryStream()){
                stream.CopyTo(output);page=output.ToArray();
            }
            core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
            core.WebResourceRequested+=(s,e)=>{
                if(e.Request.Uri==origin)e.Response=env.CreateWebResourceResponse(new MemoryStream(page,false),200,"OK",
                    "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\nContent-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; frame-src 'none'; base-uri 'none'; form-action 'none'");
                else e.Response=env.CreateWebResourceResponse(new MemoryStream(new byte[0]),404,"Not Found","Content-Type: text/plain");
            };
            core.WebMessageReceived+=Received;
            core.Navigate(origin);
        }catch(Exception e){
            Host.Log(e);
            browser.Visible=false;
            Controls.Add(new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,
                Text="无法启动本地界面。请检查 Microsoft Edge WebView2 运行时。\n"+e.Message});
        }
    }
    void Send(object obj){
        if(IsDisposed||Disposing)return;
        if(InvokeRequired){BeginInvoke(new Action<object>(Send),obj);return;}
        if(browser.CoreWebView2!=null)browser.CoreWebView2.PostWebMessageAsJson(Json.Dump(obj));
    }
    object Work(Request q,CancellationToken cancel){
        Action<object> progress=value=>Send(new {eventName="progress",value,req=q.req});
        switch(q.cmd){
            case "info":return Disk.Info();
            case "history":return shelf.History();
            case "scan":
                var x=new Scan(q,cancel,progress);
                x.Run();cancel.ThrowIfCancellationRequested();shelf.Remember(x);return x.View();
            case "preview":return shelf.Preview(q,cancel,progress).View();
            case "commit":return shelf.Commit(q.plan,progress);
            case "discard":shelf.Discard();return true;
            default:throw new InvalidOperationException("未知请求");
        }
    }
    async void Received(object sender,CoreWebView2WebMessageReceivedEventArgs e) {
        if(e.Source!=origin)return;
        Request q=null;
        try{
            q=Json.Load<Request>(e.WebMessageAsJson);
            if(q.cmd=="cancel"){if(active!=null&&!writing)active.Cancel();return;}
            if(q.cmd=="theme"){
                int dark=q.mode=="dark"?1:0;
                Host.DwmSetWindowAttribute(Handle,20,ref dark,4);return;
            }
            if(active!=null)throw new IOException("正在处理上一项任务");
            if(q.cmd=="folder"){
                BeginInvoke(new Action(()=>{try{Send(new {req=q.req,value=Picker.Select(Handle)});}
                    catch(Exception ex){Send(new {req=q.req,error=ex.Message});}}));return;
            }
            if(q.cmd=="locate"){
                Scan x;
                if(!shelf.scans.TryGetValue(q.key,out x))throw new IOException("结果已过期");
                string path=x.rows[q.ids[0]].path;
                if(!File.Exists(path))throw new IOException("原文件已变动，请重新扫描");
                Picker.Locate(path);
                Send(new {req=q.req,value=true});return;
            }
            active=new CancellationTokenSource();writing=q.cmd=="commit";
            try{
                var token=active.Token;
                var value=await Task.Run(()=>Work(q,token));
                Send(new {req=q.req,value});
            } finally{writing=false;active.Dispose();active=null;}
        }catch(Exception ex){
            if(q!=null)Send(new {req=q.req,error=ex is OperationCanceledException?"已停止扫描":ex.Message});
        }
    }
}

static class Picker {
    [ComImport,Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Dialog {
        [PreserveSig]int Show(IntPtr parent);
        void SetFileTypes();void SetFileTypeIndex();void GetFileTypeIndex();void Advise();void Unadvise();
        void SetOptions(uint flags);void GetOptions(out uint flags);void SetDefaultFolder();void SetFolder();void GetFolder();
        void GetCurrentSelection();void SetFileName();void GetFileName();
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
        void SetOkButtonLabel();void SetFileNameLabel();void GetResult(out Item item);
    }
    [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Item {
        void BindToHandler();void GetParent();void GetDisplayName(uint type,out IntPtr value);
    }
    public static string Select(IntPtr parent) {
        var d=(Dialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")));
        try{
            uint flags;d.GetOptions(out flags);d.SetOptions(flags|0x20|0x40|0x800|0x2000000);
            d.SetTitle("选择本机文件夹");
            if(d.Show(parent)!=0)return null;
            Item item;d.GetResult(out item);
            try{
                IntPtr value;item.GetDisplayName(0x80058000,out value);
                try{return Marshal.PtrToStringUni(value);}finally{Marshal.FreeCoTaskMem(value);}
            }finally{Marshal.ReleaseComObject(item);}
        }finally{Marshal.ReleaseComObject(d);}
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern IntPtr ILCreateFromPathW(string p);
    [DllImport("shell32.dll")]static extern int SHOpenFolderAndSelectItems(IntPtr p,uint count,IntPtr children,uint flags);
    [DllImport("shell32.dll")]static extern void ILFree(IntPtr p);
    public static void Locate(string file) {
        var item=ILCreateFromPathW(file);
        if(item==IntPtr.Zero)throw new IOException("找不到文件");
        try{Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(item,0,IntPtr.Zero,0));}
        finally{ILFree(item);}
    }
}
}
