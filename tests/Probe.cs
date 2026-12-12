using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
namespace StarMD {
    public static class Probe {
        public static string SyncRoot;
        static string md,second;
        static bool testStarted;
        static System.Threading.Timer timeout;
        public static void Run(string[] args) {
            string root=Path.GetFullPath(args[0]); Directory.SetCurrentDirectory(root);
            Program.data=Path.Combine(root,"device");
            var notes=Path.Combine(root,"测试笔记");Directory.CreateDirectory(notes);
            md=Path.Combine(notes,"城市手记.md");second=Path.Combine(notes,"暮色与灯光.md");
            if(args.Length==2 && args[1]=="--forward"){Program.Boot(new[]{second});return;}
            if(Directory.GetFileSystemEntries(notes).Length!=0)throw new IOException("请选择空测试目录。");
            string text="# 城市手记\n\n漫步在傍晚的街巷，记录光线、声音和晚风。\n\n## 一条沿河的路\n\n街道的尽头是一座**浅灰色的桥**，太阳在桥下的水面上晃动。\n\n### 傍晚的渡口\n\n> 有些地方，只有在放慢脚步时才看得见。\n\n#### 河岸边的树\n\n##### 灯光的颜色\n\n###### 夜色\n\n";
            for(int i=0;i<24;i++)text+="第 "+(i+1)+" 段，*晚风*拂过河面。\n\n";
            File.WriteAllText(md,text,new UTF8Encoding(false));File.WriteAllText(second,"# 暮色与灯光\n\n东京没有雨。",new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(notes,"同目录.txt"),"txt");
            timeout=new System.Threading.Timer(_=>{File.AppendAllText("probe.log","timeout");Environment.Exit(7);},null,75000,-1);
            Program.Boot(new string[0]);timeout.Dispose();
            if(File.ReadAllText(second).StartsWith("退出保存"))Log("PASS close flush\r\nCOMPLETE");
            else throw new Exception("exit save failed");
        }
        static void Log(string s) { File.AppendAllText("probe.log",s+"\r\n",Encoding.UTF8); }
        static async Task<string> Js(Window w,string script) {
            return await w.browser.CoreWebView2.ExecuteScriptAsync(script);
        }
        static async Task Check(Window w,string expr,string label,int count=45) {
            for(int i=0;i<count;i++) {
                if(await Js(w,"Boolean("+expr+")")=="true"){Log("PASS "+label);return;}
                await Task.Delay(100);
            }
            throw new Exception(label+": "+await Js(w,"[document.body.innerText.slice(0,950), document.querySelector('#toast')?.textContent,window._failure]"));
        }
        static async Task Shot(Window w,string name) {
            await Task.Delay(340);
            using(var s=File.Create(name+".png"))await w.browser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,s);
        }
        static async Task Input(Window w,string method,object args) {
            await w.browser.CoreWebView2.CallDevToolsProtocolMethodAsync("Input."+method,Json.Encode(args));
        }
        static async Task TypeText(Window w,string text) {
            await Input(w,"insertText",new {text});
        }
        static async Task Mouse(Window w,string type,int pos) {
            var xy=Json.Decode<double[]>(await Js(w,"(()=>{const r=probe.active.view.coordsAtPos("+pos+");return [r.left,(r.top+r.bottom)/2]})()"));
            await Input(w,"dispatchMouseEvent",new {type,x=xy[0],y=xy[1],button="left",buttons=type=="mouseReleased"?0:1,clickCount=type=="mouseMoved"?0:1});
        }
        static async Task ClickFold(Window w,string button) {
            var xy=Json.Decode<double[]>(await Js(w,"(()=>{const r="+button+".getBoundingClientRect();return [(r.left+r.right)/2,(r.top+r.bottom)/2]})()"));
            foreach(var type in new[]{"mousePressed","mouseReleased"})
                await Input(w,"dispatchMouseEvent",new {type,x=xy[0],y=xy[1],button="left",buttons=type=="mouseReleased"?0:1,clickCount=1});
        }
        static async Task CheckFolds(Window w) {
            await Js(w,"window.beforeFolds=probe.active.text;window.part=(selector,i)=>document.querySelector(selector+'=\"'+i+'\"]');window.branch=i=>part('[data-branch',i);window.section=i=>part(probe.active.reading?'.reader [data-section':'.cm-content [data-section',i);window.isFolded=b=>b?.getAttribute('aria-expanded')==='false'");
            await Check(w,"!probe.state.settings.syncFolds && branch(0) && !branch(5) && section(5)","independent folding by default, six heading levels");
            await ClickFold(w,"branch(1)");
            await Check(w,"isFolded(branch(1)) && document.querySelectorAll('.out').length===2 && section(5) && !probe.active.folds.body.size","fold only outline descendants");
            await ClickFold(w,"section(2)");
            await Check(w,"isFolded(section(2)) && !section(3) && isFolded(branch(1)) && document.querySelector('.sectionMore')","editor folds independently");
            await Js(w,"branch(1).click()");
            await Check(w,"branch(4) && !isFolded(branch(2)) && isFolded(section(2))","outline can expand while text stays folded");
            await Shot(w,"fold-editor");
            await Js(w,"probe.mode(true)");
            await Check(w,"isFolded(section(2)) && !probe.active.article.innerText.includes('夜色') && probe.active.article.innerText.includes('傍晚的渡口')","reader keeps editor fold and parent heading");
            await Js(w,"probe.prefs()");
            await Check(w,"document.querySelector('#modal').open && !document.querySelector('#syncFolds').checked","fold setting initially off");
            await Js(w,"document.querySelector('#syncFolds').click();document.querySelector('#modal [type=submit]').click()");
            await Check(w,"!document.querySelector('#modal').open && probe.state.settings.syncFolds && isFolded(branch(2)) && document.querySelectorAll('.out').length===3","enabling sync follows current body folds");
            await Js(w,"branch(1).click()");
            await Check(w,"isFolded(section(1)) && !probe.active.article.innerText.includes('傍晚的渡口') && !branch(2)","outline collapses reader when linked");
            await ClickFold(w,"section(1)");
            await Check(w,"!isFolded(branch(1)) && isFolded(branch(2)) && !branch(3) && probe.active.article.innerText.includes('傍晚的渡口') && !probe.active.article.innerText.includes('夜色')","reader expands outline and preserves nested fold");
            await Shot(w,"fold-reader");
            await Js(w,"probe.active.search('晚风','em')");
            await Check(w,"probe.active.hits.length===24 && branch(5) && !isFolded(branch(2)) && probe.active.article.innerText.includes('夜色')","reader search reveals a folded match");
            await Js(w,"probe.active.search('','text');probe.mode(false)");
            await Task.Delay(250);
            await Js(w,"branch(0).click()");
            await Check(w,"isFolded(section(0)) && !section(1) && !branch(1)","synced outline folds editor");
            await Js(w,"document.querySelector('.sectionMore').click()");
            await Check(w,"section(5) && !isFolded(branch(0)) && branch(5)","editor placeholder expands linked outline");
            await Js(w,"section(1).click()");
            await Check(w,"isFolded(branch(1)) && !branch(2)","editor collapses linked outline");
            await Js(w,"probe.active.search('河岸边的树','heading')");
            await Check(w,"probe.active.hits.length===1 && !isFolded(branch(1)) && section(3)","editor finds a hidden heading");
            await Js(w,"probe.active.search('','text');probe.prefs()");
            await Check(w,"document.querySelector('#modal').open && document.querySelector('#syncFolds').checked","global fold setting retained");
            await Js(w,"document.querySelector('#syncFolds').click();document.querySelector('#modal [type=submit]').click()");
            await Check(w,"!document.querySelector('#modal').open && !probe.state.settings.syncFolds && !branch(5)","unlink folds immediately");
            await Js(w,"section(1).click();part('[data-head',3).click()");
            await Check(w,"probe.active.sel.head===probe.active.structure.headings[3].start && section(3) && !isFolded(branch(1))","jump to a hidden heading from independent outline");
            await Check(w,"!probe.active.dirty && probe.active.text===beforeFolds && !window._failure","folding does not edit or dirty Markdown");
            if(File.ReadAllText(md)!=Json.Decode<string>(await Js(w,"beforeFolds")))throw new IOException("folding changed file");
            await Js(w,"probe.active.jumpHeading(0);probe.active.scroller.scrollTop=0");
            await Task.Delay(200);
        }
        static async Task CheckEditing(Window w) {
            await Js(w,"window.originalNote=probe.active.text;probe.active.focus();probe.active.view.dispatch({selection:{anchor:6}})");
            await TypeText(w,"“");
            await Check(w,"probe.active.text.startsWith('# 城市手记“”') && probe.active.sel.head===7 && getComputedStyle(document.querySelector('.pending-close')).opacity==='0.45'","auto close and dim Chinese quote");
            await TypeText(w,"《");
            await Input(w,"imeSetComposition",new {text="shu",selectionStart=3,selectionEnd=3});
            await TypeText(w,"书");
            await Check(w,"probe.active.text.startsWith('# 城市手记“《书》”') && document.querySelectorAll('.pending-close').length===2","IME composition inside nested book title and quotes");
            await Shot(w,"pairs");
            await TypeText(w,"》");
            await TypeText(w,"”");
            await Check(w,"probe.active.text.startsWith('# 城市手记“《书》”\\n') && probe.active.sel.head===11 && !document.querySelector('.pending-close')","skip both closers without duplicates");
            await Input(w,"imeSetComposition",new {text="(",selectionStart=1,selectionEnd=1});
            await TypeText(w,"（");
            await Check(w,"probe.active.text.startsWith('# 城市手记“《书》”（）') && probe.active.sel.head===12 && document.querySelector('.pending-close')","IME commits opening punctuation");
            await Input(w,"imeSetComposition",new {text=")",selectionStart=1,selectionEnd=1});
            await TypeText(w,"）");
            await Check(w,"probe.active.text.startsWith('# 城市手记“《书》”（）\\n') && probe.active.sel.head===13 && !document.querySelector('.pending-close')","IME commits closing punctuation once");
            await TypeText(w,"【");
            await Input(w,"dispatchKeyEvent",new {type="rawKeyDown",key="Backspace",code="Backspace",windowsVirtualKeyCode=8});
            await Input(w,"dispatchKeyEvent",new {type="keyUp",key="Backspace",code="Backspace",windowsVirtualKeyCode=8});
            await Check(w,"probe.active.text.startsWith('# 城市手记“《书》”（）\\n') && probe.active.sel.head===13 && !document.querySelector('.pending-close')","backspace removes an empty automatic pair");
            await Js(w,"probe.active.view.dispatch({changes:{from:0,to:probe.active.text.length,insert:originalNote},selection:{anchor:0}})");
            await Mouse(w,"mousePressed",2);
            await Mouse(w,"mouseMoved",4);
            await Mouse(w,"mouseReleased",4);
            await Check(w,"probe.active.selection==='城市'","select text with the mouse");
            await Mouse(w,"mousePressed",3);
            await Mouse(w,"mouseMoved",6);
            await Check(w,"document.querySelector('.text-drop-caret')?.hidden===false && probe.active.selection==='城市'","visible insertion point while dragging");
            await Shot(w,"drag");
            await Mouse(w,"mouseReleased",6);
            await Check(w,"probe.active.text.startsWith('# 手记城市\\n') && probe.active.selection==='城市' && !document.querySelector('.text-drop-caret')","drop selected text later in the document");
            await Js(w,"probe.active.format('undo')");
            await Check(w,"probe.active.text===originalNote","single undo after drop");
            await Js(w,"probe.active.view.dispatch({selection:{anchor:4,head:6}})");
            await Mouse(w,"mousePressed",5);
            await Mouse(w,"mouseMoved",2);
            await Mouse(w,"mouseReleased",2);
            await Check(w,"probe.active.text.startsWith('# 手记城市\\n') && probe.active.selection==='手记'","drop selected text earlier in the document");
            await Js(w,"probe.active.format('undo');probe.active.view.dispatch({selection:{anchor:2,head:4}})");
            await Mouse(w,"mousePressed",3);
            await Mouse(w,"mouseMoved",6);
            await Js(w,"window.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape'}))");
            await Mouse(w,"mouseReleased",6);
            await Check(w,"probe.active.text===originalNote && !document.querySelector('.text-drop-caret')","cancel drag without editing");
            await Js(w,"probe.active.view.dispatch({changes:{from:0,insert:'[跳到看板](#board)\\n\\n'+originalNote+'<a id=\"board\"></a>\\n\\n## 看板\\n\\n'},selection:{anchor:0}});probe.mode(true)");
            await Check(w,"probe.active.article.querySelector('[data-md-anchor=board]') && !probe.active.article.innerText.includes('<a id=')","named anchor hidden in reading mode");
            await Task.Delay(160);
            await Js(w,"section(0).click()");
            await Check(w,"!probe.active.article.querySelector('[data-md-anchor=board]').getClientRects().length","anchor initially inside folded content");
            await Js(w,"probe.active.article.querySelector('a[href=\"#board\"]').click()");
            await Check(w,"Math.abs(probe.active.article.querySelector('[data-md-anchor=board]').getBoundingClientRect().top-probe.active.reader.getBoundingClientRect().top)<60","jump to named anchor");
            await Js(w,"probe.active.reader.scrollTop=0;probe.mode(false);probe.active.view.dispatch({changes:{from:0,to:probe.active.text.length,insert:'# 同名\\n甲\\n\\n## 子标题\\n乙\\n\\n# 同名\\n丙\\n\\n# 空节'},selection:{anchor:0}})");
            await Task.Delay(300);
            await Js(w,"section(0).click()");
            await Check(w,"isFolded(section(0)) && !section(1) && section(2) && !section(3) && probe.active.view.contentDOM.innerText.includes('丙')","fold stops at same-level headings even with duplicate titles");
            await Js(w,"probe.active.view.dispatch({changes:{from:0,insert:'前言\\n\\n'},selection:{anchor:1}})");
            await Task.Delay(300);
            await Check(w,"isFolded(section(0)) && !section(1) && section(2) && probe.active.text.includes('乙')","an edit before the fold preserves hidden content and position");
            await Js(w,"probe.active.view.dispatch({changes:{from:4,to:6},selection:{anchor:4}})");
            await Task.Delay(300);
            await Check(w,"!probe.active.folds.body.size && probe.active.view.contentDOM.innerText.includes('乙')","removing a heading never strands hidden text");
            await Js(w,"probe.active.view.dispatch({changes:{from:0,to:probe.active.text.length,insert:originalNote},selection:{anchor:0}})");
            await Check(w,"probe.active.text===originalNote && !window._failure","editing fixture restored");
        }
        public static async void Ready(Window w) {
            if(testStarted)return;
            testStarted=true;
            try {
                Log("ready "+DateTime.Now);
                Log("screen "+Screen.PrimaryScreen.WorkingArea+" viewport "+await Js(w,"[innerWidth,innerHeight,devicePixelRatio]"));
                await Js(w,"window.onerror=(m,s,l,c,e)=>{window._failure=m+' | '+e?.stack};window.onunhandledrejection=e=>{window._failure=String(e.reason)+' | '+e.reason?.stack}");
                await Check(w,"!!window.probe && !!probe.state","UI bootstrap");
                var area=Screen.FromControl(w).WorkingArea;
                var client=w.RectangleToScreen(w.ClientRectangle);
                if(w.fullScreen || w.FormBorderStyle!=FormBorderStyle.Sizable || w.WindowState!=FormWindowState.Maximized)
                    throw new Exception("expected maximized startup with native title bar: "+w.WindowState+" "+w.FormBorderStyle);
                if(!area.Contains(client) || client.Top<=area.Top)throw new Exception("client overlaps taskbar or title bar: "+client);
                Log("PASS maximized startup with native title bar, client "+client+" within "+area);
                await Check(w,"document.querySelector('[data-do=windowClose]').hidden && document.querySelector('[data-do=minimize]').hidden","native window controls on startup");
                await Shot(w,"welcome");
                await Js(w,"document.dispatchEvent(new KeyboardEvent('keydown',{key:'F11',bubbles:true}))");
                await Check(w,"!document.querySelector('[data-do=windowClose]').hidden","F11 enters fullscreen");
                if(!w.fullScreen || w.FormBorderStyle!=FormBorderStyle.None || w.Bounds!=Screen.FromControl(w).Bounds)throw new Exception("fullscreen bounds "+w.Bounds);
                await Js(w,"document.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true}))");
                await Check(w,"document.querySelector('[data-do=windowClose]').hidden","escape fullscreen");
                if(w.fullScreen || w.FormBorderStyle!=FormBorderStyle.Sizable || w.WindowState!=FormWindowState.Maximized || w.RectangleToScreen(w.ClientRectangle)!=client)throw new Exception("expected restored maximized window");
                Log("PASS Esc restores original maximized client area");
                w.ReceiveArgs(new[]{md});
                await Check(w,"probe.active && document.querySelectorAll('.hn.h6').length>0","real CodeMirror document");
                await Shot(w,"edit");
                string sizes="s=>[1,2,3,4,5,6].map(i=>parseFloat(getComputedStyle(document.querySelector(s+i)).fontSize))";
                Log("editor sizes "+await Js(w,"("+sizes+")('.hn.h')"));
                await Check(w,"("+sizes+")('.hn.h').every((v,i,a)=>v>17&&(!i||a[i-1]>v))","six editor levels");
                await CheckFolds(w);
                await CheckEditing(w);
                await Js(w,"probe.mode(true)");
                await Check(w,"document.querySelector('.reader h6')","Markdown rendered");
                Log("reader sizes "+await Js(w,"("+sizes+")('.reader h')"));
                await Check(w,"("+sizes+")('.reader h').every((v,i,a)=>v>17&&(!i||a[i-1]>v))","six reader levels");
                await Shot(w,"reader");
                await Js(w,"probe.find();document.querySelector('#q').value='晚风';document.querySelector('#scope').value='em';probe.runSearch();probe.step(10)");
                await Check(w,"probe.active.hits.length===24 && probe.active.at===10","reader filtered search and +10");
                await Shot(w,"find");
                await Js(w,"document.querySelector('[data-do=endFind]').click();probe.mode(false);probe.find();document.querySelector('#q').value='晚风';document.querySelector('#scope').value='em';probe.runSearch();document.querySelector('#q').dispatchEvent(new KeyboardEvent('keydown',{key:'PageDown',bubbles:true}))");
                await Check(w,"probe.active.hits.length===24&&probe.active.at===10","editor search keyboard");
                await Js(w,"document.querySelector('[data-do=endFind]').click();probe.active.view.dispatch({selection:{anchor:2,head:6}});document.querySelector('#formatbar [data-do=bold]').click();probe.configure({interval:1000})");
                await Check(w,"probe.active.text.startsWith('# **城市手记**') && !probe.active.dirty","format and autosave");
                if(!File.ReadAllText(md).StartsWith("# **城市手记**"))throw new IOException("not on disk");
                await Js(w,"document.querySelector('[data-do=files]').click()");
                await Check(w,"document.querySelectorAll('#near button').length===2","same-folder .md only");
                var child=new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath,"\""+Directory.GetCurrentDirectory()+"\" --forward");
                child.WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden;
                System.Diagnostics.Process.Start(child);
                await Check(w,"probe.pages.length===2 && probe.active.text.includes('东京')","second launch forwarded into tabs",80);
                await Js(w,"probe.active.view.dispatch({changes:{from:0,insert:'序言\\n\\n'}});probe.selectPage(probe.pages[0])");
                await Check(w,"probe.pages.length===2 && !probe.pages[1].dirty","background autosave");
                if(!File.ReadAllText(second).StartsWith("序言"))throw new IOException("background edit not on disk");
                await Js(w,"document.querySelector('[data-do=history]').click()");
                await Check(w,"document.querySelectorAll('.row[data-id]').length===2","history landing");
                await Shot(w,"home");
                await Js(w,"probe.prefs()");
                await Check(w,"document.querySelector('#modal').open","settings");
                await Shot(w,"settings");
                SyncRoot=Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(),"云端索引")).FullName;
                var proposed=Path.Combine(SyncRoot,"StarMDSync");
                await Js(w,"document.querySelector('#syncPick').click()");
                await Check(w,"document.querySelector('#syncPath').textContent==="+Json.Encode(proposed),"preview chosen location");
                await Js(w,"document.querySelector('#modal .actions [data-cancel]').click()");
                await Task.Delay(150);
                if(Directory.Exists(proposed) || File.Exists(Path.Combine(Program.data,"sync.json")))throw new Exception("cancel created folder");
                Log("PASS cancel leaves settings and directory untouched");
                await Js(w,"probe.prefs()");
                await Check(w,"document.querySelector('#modal').open && document.querySelector('#syncPath').textContent.includes('仅保存在本机')","fresh settings local only");
                await Js(w,"document.querySelector('#syncPick').click()");
                await Check(w,"document.querySelector('#syncPath').textContent==="+Json.Encode(proposed),"reselect parent");
                await Js(w,"document.querySelector('#modal [type=submit]').click()");
                await Check(w,"!document.querySelector('#modal').open && probe.state.syncDir==="+Json.Encode(proposed)+" && document.querySelector('#syncStatus').textContent==='StarMDSync'","save creates StarMDSync and updates live status");
                if(!File.Exists(Path.Combine(proposed,Hub.V.db.device+".json")) || SyncFolders.Read(Program.data)!=proposed)throw new Exception("preference not saved");
                var nested=Directory.CreateDirectory(Path.Combine(SyncRoot,"第二个","StarMDSync")).FullName;
                await Js(w,"probe.prefs()");
                await Check(w,"document.querySelector('#modal').open","reopen sync preferences");
                await Js(w,"document.querySelector('#syncPick').click()");
                await Check(w,"!document.querySelector('#syncMatches').hidden && document.querySelector('#syncMatches').options.length===3 && document.querySelector('#modal [type=submit]').disabled","multiple matches require an explicit choice");
                await Js(w,"{const el=document.querySelector('#syncMatches');el.value="+Json.Encode(nested)+";el.dispatchEvent(new Event('change'));document.querySelector('#modal [type=submit]').click()}");
                await Check(w,"!document.querySelector('#modal').open && probe.state.syncDir==="+Json.Encode(nested),"switch active sync folder without restart");
                await Js(w,"probe.prefs()");
                await Check(w,"document.querySelector('#modal').open","local-only control");
                await Js(w,"document.querySelector('#syncLocal').click();document.querySelector('#modal [type=submit]').click()");
                await Check(w,"!document.querySelector('#modal').open && !probe.state.syncDir && document.querySelector('#syncStatus').textContent==='仅本机'","disable sync without deleting notes");
                await Js(w,"probe.selectPage(probe.pages[0]);document.querySelector('[data-do=outline]').click();window.dispatchEvent(new Event('focus'));document.dispatchEvent(new KeyboardEvent('keydown',{key:'F9',bubbles:true}))");
                await Check(w,"document.body.classList.contains('fold')","F9 collapse");
                await Js(w,"document.dispatchEvent(new KeyboardEvent('keydown',{key:'F9',bubbles:true}));probe.active.el.dispatchEvent(new MouseEvent('contextmenu',{clientX:400,clientY:120,bubbles:true}))");
                await Check(w,"!document.querySelector('#menu').hidden && document.querySelector('#menu').innerText.includes('[**, **]')","context menu syntax");
                await Shot(w,"menu");
                await Js(w,"document.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true}));probe.configure({size:20,interval:5000})");
                await Check(w,"getComputedStyle(document.querySelector('.hn.h3')).fontSize==='29.4px' && getComputedStyle(document.querySelector('.hn.h6')).fontSize==='21.6px'","font scaling and 5000ms setting");
                await Js(w,"probe.mode(true)");
                await Task.Delay(300);
                await Js(w,"probe.active.reader.scrollTop=450");
                await Task.Delay(360);
                await Js(w,"probe.closePage(probe.active)");
                await Check(w,"probe.pages.length===1","close single tab");
                w.ReceiveArgs(new[]{md});
                await Check(w,"probe.pages.length===2 && probe.active.reading && Math.abs(probe.active.reader.scrollTop-450)<3","reopen and restore reading position");
                await Js(w,"probe.selectPage(probe.pages[0]);probe.mode(false)");
                await Js(w,"probe.transfer(probe.pages[0])");
                for(int i=0;i<100&&Hub.Windows.Count<2;i++)await Task.Delay(100);
                var other=Hub.Windows.Last();
                if(other==w)throw new Exception("no second window");
                for(int i=0;i<80&&!other.ready;i++)await Task.Delay(100);
                await Check(other,"probe.active && probe.active.text.startsWith('序言')","separate WebView2 window");
                if(other.fullScreen || other.Bounds.Width>=Screen.FromControl(other).Bounds.Width)throw new Exception("standalone should not fill screen");
                Log("PASS detached window is resizable "+other.Bounds);
                await Js(other,"probe.transfer(probe.active,"+Json.Encode(w.wid)+")");
                await Check(w,"probe.pages.length===2","reattach tab");
                await Js(w,"probe.active.view.dispatch({changes:{from:0,insert:'退出保存\\n'}})");
                w.Close();
                return;
            }catch(Exception e) {
                Log(e.ToString());
                Environment.ExitCode=3;
            }
            if(Environment.ExitCode!=0){
                foreach(var win in Hub.Windows.ToArray()) {win.canClose=true;win.Close();}
                Application.ExitThread();
            }
        }
    }
}
