using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;
namespace StarMD {
    public class Window:Form {
        public WebView2 browser=new WebView2();
        public bool ready,closing,canClose;
        string[] startup;
        public string pending;
        int pendingZoom;
        string lastDir="";
        SyncFolders.Result syncOptions;
        System.Threading.CancellationTokenSource syncSearch;
        public string wid=Guid.NewGuid().ToString("N");
        const string Origin="https://starmd.local/";
        public HashSet<string> open=new HashSet<string>();
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr handle,int attr,ref int value,int size);
        [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
        readonly Timer drag=new Timer{Interval=35};
        string dragged;
        public bool fullScreen;
        Rectangle restore;
        public void SetFullScreen(bool on) {
            if(on==fullScreen)return;
            var screen=Screen.FromControl(this);
            if(on && WindowState==FormWindowState.Normal)restore=Bounds;
            fullScreen=on;
            SuspendLayout();
            WindowState=FormWindowState.Normal;
            FormBorderStyle=on?FormBorderStyle.None:FormBorderStyle.Sizable;
            if(on)Bounds=screen.Bounds;
            else {
                var a=screen.WorkingArea;
                Size=new Size(Math.Min(restore.Width,a.Width),Math.Min(restore.Height,a.Height));
                Location=new Point(a.Left+(a.Width-Width)/2,a.Top+(a.Height-Height)/2);
                WindowState=FormWindowState.Maximized;
            }
            ResumeLayout();
            Send("fullscreen",on);
            browser.Focus();
        }
        public Window(string[] args,bool standalone=false) {
            startup=args;Hub.Windows.Add(this);
            Text=Program.Name;Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition=FormStartPosition.CenterScreen;
            AutoScaleMode=AutoScaleMode.None;
            var display=Screen.FromPoint(Cursor.Position);
            var area=display.WorkingArea;
            float scale=1;
            using(var g=Graphics.FromHwnd(IntPtr.Zero)) scale=g.DpiX/96f;
            MinimumSize=new Size((int)(690*scale),(int)(465*scale));
            Size=new Size(Math.Min(area.Width,(int)((standalone?925:1240)*scale)),Math.Min(area.Height,(int)((standalone?690:814)*scale)));
            restore=Bounds;
            if(!standalone) WindowState=FormWindowState.Maximized;
            BackColor=Color.FromArgb(24,24,24);
            browser.Dock=DockStyle.Fill; browser.DefaultBackgroundColor=BackColor;browser.AllowExternalDrop=false;
            Controls.Add(browser);
            Shown+=LoadPage;
            drag.Tick+=(s,e)=> {
                if((GetAsyncKeyState(1)&0x8000)!=0) return;
                drag.Stop(); var pt=Cursor.Position;
                var dest=Hub.Windows.LastOrDefault(w=>w!=this && w.Visible && w.WindowState!=FormWindowState.Minimized && w.RectangleToScreen(w.ClientRectangle).Contains(pt) && w.PointToClient(pt).Y<Math.Max(75,DeviceDpi*0.7));
                if(dest!=null || !Bounds.Contains(pt) || PointToClient(pt).Y>DeviceDpi*1.24) Send("drop",new {uid=dragged,target=dest==null?"":dest.wid});
            };
            FormClosing+=(s,e)=>{
                if(!ready || canClose) return;
                e.Cancel=true;
                if(!closing) {closing=true;Send("exit",null);}
            };
            FormClosed+=(s,e)=>{if(syncSearch!=null)syncSearch.Cancel();drag.Dispose();Hub.Windows.Remove(this);browser.Dispose();};
        }
        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            try {int dark=1,color=0x181818; DwmSetWindowAttribute(Handle,20,ref dark,4);DwmSetWindowAttribute(Handle,35,ref color,4);} catch {}
        }
        async void LoadPage(object sender,EventArgs e) {
            try {
                var env=await Hub.env;
                await browser.EnsureCoreWebView2Async(env);
                var c=browser.CoreWebView2; var s=c.Settings;
                s.AreDevToolsEnabled=false;s.AreDefaultContextMenusEnabled=false;s.AreBrowserAcceleratorKeysEnabled=false;
                s.IsSwipeNavigationEnabled=false;s.IsGeneralAutofillEnabled=false;s.IsPasswordAutosaveEnabled=false;
                s.IsZoomControlEnabled=false;s.IsPinchZoomEnabled=false;
                c.Profile.PreferredColorScheme=CoreWebView2PreferredColorScheme.Dark;
                // Keep autosave running while minimized, but let WebView2 shed caches.
                Resize+=(o,a)=>SetMemoryTarget(WindowState==FormWindowState.Minimized);
                c.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
                c.WebResourceRequested+=(o,a)=>Resource(env,a);
                c.NavigationStarting+=(o,a)=>{if(a.Uri!=Origin || ready) a.Cancel=true;};
                c.NewWindowRequested+=(o,a)=>a.Handled=true;
                c.PermissionRequested+=(o,a)=>a.State=CoreWebView2PermissionState.Deny;
                c.WebMessageReceived+=Message;
                c.ProcessFailed+=(o,a)=> {if(a.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited) {ready=false;Text="页面已退出 · "+Program.Name;}};
                c.Navigate(Origin);
            } catch(Exception ex) {
#if TESTING
                File.WriteAllText("fatal.log",ex.ToString());
#else
                MessageBox.Show("需要 Windows WebView2 运行时。\n"+ex.GetBaseException().Message,Program.Name);
#endif
                canClose=true;Close();
            }
        }
        bool lowMemory;
        void SetMemoryTarget(bool low) {
            if(low==lowMemory||browser.IsDisposed||browser.CoreWebView2==null)return;
            try {
                browser.CoreWebView2.MemoryUsageTargetLevel=low?CoreWebView2MemoryUsageTargetLevel.Low:CoreWebView2MemoryUsageTargetLevel.Normal;
                lowMemory=low;
            } catch(NotImplementedException) {} catch(COMException) {}
        }
        void Resource(CoreWebView2Environment env,CoreWebView2WebResourceRequestedEventArgs a) {
            var u=a.Request.Uri;
            string type=null;byte[] b=null;
            if(u==Origin){type="text/html; charset=utf-8";b=Program.Bytes("index.html");}
            if(u==Origin+"app.js"){type="text/javascript; charset=utf-8";b=Program.Bytes("app.js");}
            if(u==Origin+"app.css"){type="text/css; charset=utf-8";b=Program.Bytes("app.css");}
            if(u==Origin+"icon.png"){type="image/png";b=Program.Bytes("icon.png");}
            if(u.StartsWith(Origin+"img/")) {
                try {
                    var parts=u.Substring((Origin+"img/").Length).Split('/');
                    if(parts.Length==2 && open.Contains(parts[0])) {
                        string dir=Path.GetDirectoryName(Hub.V.Find(parts[0]).path).TrimEnd('\\')+"\\";
                        string file=Path.GetFullPath(Path.Combine(dir,Uri.UnescapeDataString(parts[1])));
                        if(file.StartsWith(dir,StringComparison.OrdinalIgnoreCase) && File.Exists(file) && new FileInfo(file).Length<24000000) {
                            switch(Path.GetExtension(file).ToLowerInvariant()) {
                                case ".png":type="image/png";break;case ".jpg":case ".jpeg":type="image/jpeg";break;
                                case ".gif":type="image/gif";break;case ".webp":type="image/webp";break;
                            }
                            if(type!=null) using(var h=Disk.Handle(file)) if(Vault.Eq.Equals(Disk.FinalPath(h),file)) b=File.ReadAllBytes(file);
                        }
                    }
                } catch {}
            }
            a.Response=b==null?env.CreateWebResourceResponse(null,404,"Not Found",""):
                env.CreateWebResourceResponse(new MemoryStream(b),200,"OK","Content-Type: "+type+"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff");
        }
        public void Post(string json) {if(ready && !IsDisposed && browser.CoreWebView2!=null) browser.CoreWebView2.PostWebMessageAsJson(json);}
        public void Send(string kind,object data) {if(ready) Post(Json.Encode(new {kind,data}));}
        public void Bring() { if(WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal; Activate();BringToFront(); }
        public void ReceiveArgs(string[] args) {
            if(!ready){startup=startup.Concat(args).ToArray();return;}
            foreach(string a in args) {
                try {
                    if(!Disk.IsMD(a)) throw new Exception("仅支持 .md 文件。");
                    Send("open",new {path=Disk.Full(a)});
                } catch(Exception e) {Send("error",e.Message);}
            }
        }
        async void Message(object sender,CoreWebView2WebMessageReceivedEventArgs e) {
            if(e.Source!=Origin) return;
            Request r=null;
            try {
                r=Json.Decode<Request>(e.WebMessageAsJson);
                if(r.cmd=="hello") {
                    ready=true;
                    string state=await Hub.IO(()=>Json.Encode(new {kind="state",data=Hub.V.State()})); Post(state);
                    Send("hello",new {registered=Association.Registered(),detached=pending!=null,fullscreen=fullScreen});
                    if(pending!=null) { Send("adopt",new {uid=pending,zoom=pendingZoom});pending=null; }
                    ReceiveArgs(startup);startup=new string[0]; Hub.Start();
#if TESTING
                    Probe.Ready(this);
#endif
                    return;
                }
                object result=await Dispatch(r);
                if(r.id!=0) Post(Json.Encode(new {id=r.id,result}));
            } catch(Exception ex) {
                if(r!=null && r.id!=0) Post(Json.Encode(new {id=r.id,error=ex.GetBaseException().Message}));
                else Send("error",ex.GetBaseException().Message);
            }
        }
        string[] Pick(bool multi) {
            using(var d=new OpenFileDialog {Filter="Markdown (*.md)|*.md",DefaultExt="md",CheckFileExists=true,Multiselect=multi,RestoreDirectory=true,Title=multi?"打开 Markdown 文件":"重新定位原文件"}) {
                if(Directory.Exists(lastDir))d.InitialDirectory=lastDir;
                if(d.ShowDialog(this)!=DialogResult.OK)return new string[0];
                lastDir=Path.GetDirectoryName(d.FileName);return d.FileNames.Select(Disk.Full).ToArray();
            }
        }
        string NewPath(string dir) {
            using(var d=new SaveFileDialog {Filter="Markdown (*.md)|*.md",DefaultExt="md",AddExtension=true,OverwritePrompt=false,RestoreDirectory=true,Title="新建 Markdown 文件",FileName="未命名.md"}) {
                if(Directory.Exists(dir)) d.InitialDirectory=dir;
                else if(Directory.Exists(lastDir)) d.InitialDirectory=lastDir;
                if(d.ShowDialog(this)!=DialogResult.OK)return null;
                lastDir=Path.GetDirectoryName(d.FileName);return Disk.Full(d.FileName);
            }
        }
        string PickSyncRoot() {
#if TESTING
            if(Probe.SyncRoot!=null)return Probe.SyncRoot;
#endif
            var path=Hub.V.sync;
            if(String.IsNullOrEmpty(path))path=Environment.GetEnvironmentVariable("OneDriveConsumer")??Environment.GetEnvironmentVariable("OneDrive");
            using(var d=new FolderBrowserDialog {Description="选择上级文件夹，或直接选择 StarMDSync。保存设置后才会启用同步。",ShowNewFolderButton=true}) {
                if(!String.IsNullOrEmpty(path) && Directory.Exists(path))d.SelectedPath=path;
                return d.ShowDialog(this)==DialogResult.OK?d.SelectedPath:null;
            }
        }
        async Task<SyncFolders.Result> ChooseSync() {
            string root=PickSyncRoot();
            if(String.IsNullOrEmpty(root))return null;
            if(syncSearch!=null)syncSearch.Cancel();
            using(var cts=new System.Threading.CancellationTokenSource()) {
                syncSearch=cts;
                try {
                    var result=await Task.Run(()=>SyncFolders.Search(root,cts.Token));
                    if(cts.IsCancellationRequested)return null;
                    syncOptions=result;
                    return result;
                } catch(OperationCanceledException) {return null;}
                finally {if(syncSearch==cts)syncSearch=null;}
            }
        }
        public async Task<object> Dispatch(Request r) {
            var v=Hub.V;
            switch(r.cmd) {
                case "fullscreen": SetFullScreen(!fullScreen);return fullScreen;
                case "minimize": WindowState=FormWindowState.Minimized;return null;
                case "windowClose": BeginInvoke(new Action(Close));return null;
                case "pick": return Pick(true);
                case "pickSync":return await ChooseSync();
                case "cancelSyncSearch":if(syncSearch!=null)syncSearch.Cancel();return null;
                case "new":
                case "copy": {
                    string p=NewPath(r.path);
                    if(p==null) return null;
                    Disk.Write(p,new System.Text.UTF8Encoding(false,true).GetBytes(r.text??""));
                    return p;
                }
                case "folder": {
                    using(var d=new FolderBrowserDialog {Description="选择要在 Vault 中索引的文件夹，原文件保留在原处",ShowNewFolderButton=false}) {
                        if(d.ShowDialog(this)!=DialogResult.OK)return false;
                        r.path=d.SelectedPath;
                    }
                    break;
                }
                case "locate": {
                    var p=Pick(false);if(p.Length==0)return false; r.path=p[0];break;
                }
                case "title": Text=String.IsNullOrEmpty(r.text)?Program.Name:r.text+"  ·  "+Program.Name;return null;
                case "fonts":return FontFamily.Families.Select(f=>f.Name).Distinct().OrderBy(x=>x).ToArray();
                case "clip":if(!String.IsNullOrEmpty(r.text)) Clipboard.SetText(r.text);return true;
                case "paste":return Clipboard.ContainsText()?Clipboard.GetText():"";
                case "default":Process.Start("ms-settings:defaultapps");return null;
                case "register":Association.Apply(r.enable);return Association.Registered();
                case "show": {
                    var p=Disk.Full(r.path);
                    if(!File.Exists(p)) throw new IOException("文件不存在。");
                    Process.Start("explorer.exe","/select,\""+p+"\"");return null;
                }
                case "system":Process.Start("search-ms:query="+Uri.EscapeDataString("ext:md "+(r.text??"")));return null;
                case "link": {
                    Uri u;
                    if(Uri.TryCreate(r.text,UriKind.Absolute,out u) && (u.Scheme=="https"||u.Scheme=="http")) Process.Start(new ProcessStartInfo(u.AbsoluteUri){UseShellExecute=true});
                    return null;
                }
                case "drag":dragged=r.uid;drag.Start();return null;
                case "transfer": {
                    if(!open.Contains(r.uid)) throw new InvalidOperationException("标签页已关闭。");
                    var target=Hub.Windows.FirstOrDefault(w=>w.wid==r.target && w!=this && w.ready && !w.closing);
                    if(target==null) {
                        target=new Window(new string[0],true);target.pending=r.uid;target.pendingZoom=r.zoom;
                        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
                        target.StartPosition=FormStartPosition.Manual;
                        target.Size=new Size(Math.Min(target.Width,area.Width),Math.Min(target.Height,area.Height));
                        target.Location=new Point(Math.Max(area.Left,Math.Min(area.Right-target.Width,Cursor.Position.X-target.Width/3)),Math.Max(area.Top,Math.Min(area.Bottom-target.Height,Cursor.Position.Y-30)));
                        target.Show();
                    } else {target.Send("adopt",new {uid=r.uid,zoom=r.zoom});target.Bring();}
                    open.Remove(r.uid);target.open.Add(r.uid);
                    return true;
                }
                case "exitCancel":closing=false;return null;
                case "exit": {
                    var items=open.ToArray();
                    await Hub.IO(()=>{foreach(var id in items) v.Find(id).Release();v.Flush();Hub.X.Run();return 0;});
                    canClose=true;BeginInvoke(new Action(Close));return true;
                }
            }
            if(r.cmd=="open" || r.cmd=="reload" || r.cmd=="adopt") {
                var n=await Hub.IO(()=>String.IsNullOrEmpty(r.uid)?v.Track(r.path):v.Find(r.uid));
                if(r.cmd=="open" && !r.enable && n.total==0) {
                    var candidate=await Hub.IO(()=>v.MoveCandidate(n));
                    if(candidate!=null)return new {candidate=candidate.View(),destination=n.path,detected=n.uid};
                }
                var owner=Hub.Windows.FirstOrDefault(w=>w!=this && w.open.Contains(n.uid));
                if(owner!=null) {owner.Bring();owner.Send("focus",n.uid);return null;}
                bool existed=open.Contains(n.uid);
                if(existed && r.cmd=="open") {Send("focus",n.uid);return null;}
                open.Add(n.uid);
                try {
                    var item=await Hub.IO(()=>{object o=v.Open(n,r.cmd=="open");v.Flush();return o;});
                    lastDir=Path.GetDirectoryName(n.path);
                    await Hub.Update();return item;
                } catch {if(!existed)open.Remove(n.uid);throw;}
            }
            bool push=false;
            object data=await Hub.IO<object>(()=>{
                Note n=String.IsNullOrEmpty(r.uid)?null:v.Find(r.uid);
                switch(r.cmd) {
                    case "wiki":return v.WikiPath(n,r.path);
                    case "siblings": {
                        var dir=Path.GetDirectoryName(n.path);
                        return Vault.Children(dir,false).OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase).ToArray();
                    }
                    case "close": n.Release();return true;
                    case "save": {var saved=v.Save(n,r.hash,r.text);v.Flush();return saved;}
                    case "position":v.Position(n,r.cursor,r.scroll,r.ratio,r.reading,r.anchor);return true;
                    case "tag":v.Tag(n,r.value);break;
                    case "settings":
                        var p=r.settings;
                        p.interval=Math.Min(5000,Math.Max(1000,p.interval));p.size=Math.Min(36,Math.Max(12,p.size));p.width=Math.Min(460,Math.Max(192,p.width));
                        if(r.path!=null)Hub.X.Select(r.path,syncOptions);
                        v.db.settings=p;v.Touch(false);break;
                    case "folder":
                        if(!v.db.roots.Contains(r.path,Vault.Eq))v.db.roots.Add(r.path);
                        v.Touch(false);v.Scan();Hub.Watch();Hub.X.Run(true);break;
                    case "scan":v.Scan();Hub.X.Run(true);break;
                    case "locate":case "relink":v.Relocate(n,r.path);break;
                    case "unroot":v.db.roots.Remove(r.path);v.Touch(false);Hub.Watch();break;
                    default:throw new ArgumentException("未知操作。");
                }
                push=true;v.Flush();return true;
            });
            if(r.cmd=="close")open.Remove(r.uid);
            if(push)await Hub.Update(true);
            if(r.cmd=="folder")return r.path;
            return data;
        }
    }
}


