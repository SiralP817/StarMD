using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.VisualBasic.ApplicationServices;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;

namespace StarMD {
    public static class Program {
        public const string Name="StarMD";
        public static string data,exchange;
        public static byte[] Bytes(string name) {
            using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using(var m=new MemoryStream()) {s.CopyTo(m); return m.ToArray();}
        }
        static Assembly Resolve(object sender,ResolveEventArgs e) {
            var name=new AssemblyName(e.Name).Name;
            if(name!="Microsoft.Web.WebView2.Core" && name!="Microsoft.Web.WebView2.WinForms") return null;
            return Assembly.Load(Bytes(name+".dll"));
        }
        [STAThread]
        public static void Main(string[] args) {
            try {
                AppDomain.CurrentDomain.AssemblyResolve+=Resolve;
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"StarMD");
                var drive=Environment.GetEnvironmentVariable("OneDriveConsumer");
                if(String.IsNullOrEmpty(drive)) drive=Environment.GetEnvironmentVariable("OneDrive");
                if(!String.IsNullOrEmpty(drive) && Directory.Exists(drive)) exchange=Path.Combine(drive,@"Workspace\output\StarMD\Vault同步");
#if TESTING
                Probe.Run(args);
#else
                if(args.Length==1 && (args[0]=="--register" || args[0]=="--unregister")) {Association.Apply(args[0]=="--register");return;}
                Boot(args);
#endif
            } catch(Exception e) {
#if TESTING
                File.WriteAllText("fatal.log",e.ToString());
#else
                MessageBox.Show(e.GetBaseException().Message,Name,MessageBoxButtons.OK,MessageBoxIcon.Error);
#endif
                Environment.ExitCode=1;
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Loader() {
            byte[] lib=Bytes("WebView2Loader.dll");
            string dir=Path.Combine(data,"runtime",Disk.Hash(lib).Substring(0,16));
            Directory.CreateDirectory(dir);string p=Path.Combine(dir,"WebView2Loader.dll");
            if(!File.Exists(p)) {
                try {Disk.Write(p,lib);} catch(IOException) {if(!File.Exists(p)) throw;}
            }
            if(Disk.HashFile(p)!=Disk.Hash(lib)) throw new InvalidDataException("WebView2 组件校验失败。");
            CoreWebView2Environment.SetLoaderDllFolderPath(dir);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Boot(string[] args) {Loader(); new Desktop().Run(args);}
    }

    class Desktop:WindowsFormsApplicationBase {
        public Desktop() {IsSingleInstance=true; ShutdownStyle=ShutdownMode.AfterAllFormsClose;EnableVisualStyles=true;}
        protected override void OnCreateMainForm() {
            Hub.Init();
            MainForm=new Window(CommandLineArgs.ToArray());
        }
        protected override void OnStartupNextInstance(StartupNextInstanceEventArgs e) {
            var w=Hub.Windows.FirstOrDefault();
            if(w!=null) {w.Bring();w.ReceiveArgs(e.CommandLine.ToArray());}
        }
    }

    public static class Association {
        const string cls=@"Software\Classes\", prog="StarMD.Markdown", cap=@"Software\StarMD\Capabilities", reg=@"Software\RegisteredApplications";
        static string app {get{return cls+@"Applications\"+Path.GetFileName(Application.ExecutablePath);}}
        [DllImport("shell32.dll")]static extern void SHChangeNotify(uint ev,uint flags,IntPtr a,IntPtr b);
        static void Set(string key,string name,string val) {using(var k=Registry.CurrentUser.CreateSubKey(key)) k.SetValue(name,val,RegistryValueKind.String);}
        static void Remove(string key,string name) {using(var k=Registry.CurrentUser.OpenSubKey(key,true)) if(k!=null) k.DeleteValue(name,false);}
        public static bool Registered() {
            using(var k=Registry.CurrentUser.OpenSubKey(cls+prog+@"\shell\open\command")) return k!=null && String.Equals(k.GetValue(null) as string,Command,StringComparison.OrdinalIgnoreCase);
        }
        static string Command {get{return "\""+Application.ExecutablePath+"\" \"%1\"";}}
        public static void Apply(bool enable) {
            string list=cls+@".md\OpenWithProgids";
            if(enable) {
                Set(app,"FriendlyAppName",Program.Name);
                Set(app+@"\SupportedTypes",".md","");
                Set(cls+prog,null,"Markdown 文档");
                Set(cls+prog,"FriendlyTypeName","Markdown 文档");
                Set(cls+prog+@"\DefaultIcon",null,"\""+Application.ExecutablePath+"\",0");
                foreach(var s in new[]{cls+prog,app}) {
                    Set(s+@"\shell\open\command",null,Command);
                    Set(s+@"\shell\edit\command",null,Command);
                }
                Set(list,prog,"");
                Set(cap,"ApplicationName",Program.Name);Set(cap,"ApplicationDescription","本地 Markdown 阅读与编辑");
                Set(cap,"ApplicationIcon",Application.ExecutablePath+",0");
                Set(cap+@"\FileAssociations",".md",prog);Set(reg,"StarMD",cap);
            } else {
                if(!Registered()) return;
                Remove(list,prog);Remove(reg,"StarMD");
                Registry.CurrentUser.DeleteSubKeyTree(app,false);
                Registry.CurrentUser.DeleteSubKeyTree(cls+prog,false);
                Registry.CurrentUser.DeleteSubKeyTree(cap,false);
            }
            SHChangeNotify(0x8000000,0,IntPtr.Zero,IntPtr.Zero);
        }
    }

    public static class Hub {
        public static Vault V;
        public static Exchange X;
        public static List<Window> Windows=new List<Window>();
        static readonly System.Threading.SemaphoreSlim gate=new System.Threading.SemaphoreSlim(1,1);
        static readonly Timer pulse=new Timer {Interval=2000};
        static bool working, initial;
        static int tick;
        static readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
        static volatile bool needScan;
        public static Task<CoreWebView2Environment> env;
        public static void Init() {
            V=new Vault(Program.data,Program.exchange); X=new Exchange(V);
            env=CoreWebView2Environment.CreateAsync(null,Path.Combine(Program.data,"WebView2"));
            pulse.Tick+=Pulse;
        }
        public static async Task<T> IO<T>(Func<T> work) {
            await gate.WaitAsync();
            try {return await Task.Run(work);} finally {gate.Release();}
        }
        public static void All(string kind,object data) {foreach(var w in Windows.ToArray()) w.Send(kind,data);}
        public static string Snapshot() {V.redraw=false;return Json.Encode(new {kind="state",data=V.State()});}
        public static async Task Update(bool force=false) {
            string s=await IO(()=> (force || V.redraw)?Snapshot():null);
            if(s!=null) foreach(var w in Windows.ToArray()) w.Post(s);
        }
        public static void Watch() {
            foreach(var w in watchers) w.Dispose(); watchers.Clear();
            foreach(var folder in V.db.roots) {
                try {
                    var w=new FileSystemWatcher(folder) {IncludeSubdirectories=true,NotifyFilter=NotifyFilters.DirectoryName|NotifyFilters.FileName};
                    w.Created+=(s,e)=>{if(Disk.IsMD(e.FullPath)||Directory.Exists(e.FullPath)) needScan=true;};
                    w.Deleted+=(s,e)=>{if(Disk.IsMD(e.FullPath) || Path.GetExtension(e.FullPath)=="") needScan=true;};
                    w.Renamed+=(s,e)=>{if(Disk.IsMD(e.FullPath)||Disk.IsMD(e.OldFullPath)||Directory.Exists(e.FullPath)) needScan=true;};
                    w.Error+=(s,e)=>needScan=true;
                    w.EnableRaisingEvents=true;watchers.Add(w);
                } catch {}
            }
        }
        public static async void Start() {
            if(initial) return; initial=true;
            try {
                await IO(()=>{X.Run(true);V.Scan();X.Run(true);V.Flush();Watch();return 0;});
                await Update(true);
            } catch(Exception e) {All("error",e.Message);}
            pulse.Start();
        }
        static async void Pulse(object sender,EventArgs e) {
            if(working) return;working=true;
            try {
                var warnings=await IO(()=>{
                    var problems=new List<string>();
                    tick++;
                    if(needScan) {needScan=false;V.Scan();}
                    foreach(Note n in V.db.notes.Where(q=>q.handle!=null).ToArray()) {
                        try {
                            if(!V.Resolve(n,false) || Disk.Stamp(n.path)!=n.stamp) problems.Add(n.uid);
                        } catch {problems.Add(n.uid);}
                    }
                    if(tick%4==0) X.Run();
                    V.Flush(); return problems;
                });
                if(warnings.Count>0) All("disk",warnings);
                await Update();
            } catch(Exception ex) {All("error",ex.Message);}
            finally {working=false;}
        }
    }
    public class Request {
        public int id, cursor;
        public string cmd,uid,path,text,hash,key,value,target;
        public double scroll,ratio;
        public bool reading,enable;
        public Settings settings;
        public string[] tabs;
    }
}

