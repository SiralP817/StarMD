using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
namespace StarMD {
    public static partial class Probe {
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
            if(args.Length==2 && args[1]=="--benchmark") {
                PrepareBenchmark(notes);
                timeout=new System.Threading.Timer(_=>{Log("benchmark timeout");Environment.Exit(7);},null,135000,-1);
                Program.Boot(new string[0]);timeout.Dispose();return;
            }
            string text="# 城市手记\n\n漫步在傍晚的街巷，记录光线、声音和晚风。\n\n## 一条沿河的路\n\n街道的尽头是一座**浅灰色的桥**，太阳在桥下的水面上晃动。\n\n### 傍晚的渡口\n\n> 有些地方，只有在放慢脚步时才看得见。\n\n#### 河岸边的树\n\n##### 灯光的颜色\n\n###### 夜色\n\n";
            for(int i=0;i<24;i++)text+="第 "+(i+1)+" 段，*晚风*拂过河面。\n\n";
            File.WriteAllText(md,text,new UTF8Encoding(false));File.WriteAllText(second,"# 暮色与灯光\n\n东京没有雨。",new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(notes,"同目录.txt"),"txt");
            File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(notes,"附件")).FullName,"星标.png"),Program.Bytes("icon.png"));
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
        static async Task CheckZoom(Window w) {
            await Js(w,"window.zoomKey=key=>document.dispatchEvent(new KeyboardEvent('keydown',{key,ctrlKey:true,bubbles:true,cancelable:true}));window.zoomButton=id=>document.querySelector('[data-do=zoom'+id+']');"+
                "window.wide=article.querySelector('img[height]');window.sizesNow=()=>{const font=s=>parseFloat(getComputedStyle(document.querySelector(s)).fontSize),width=s=>article.querySelector(s).getBoundingClientRect().width;"+
                "return [font('#panes .reader'),font('#panes .reader h1'),font('#panes .math-display .katex'),width('img'),width('.math-display .mfrac'),width('img:not([width])'),font('#docBar'),width('img[height]'),article.querySelector('img[height]').getBoundingClientRect().height]};"+
                "window.baseSizes=sizesNow();window.scaledBy=f=>sizesNow().every((n,i)=>n>0&&Math.abs(n-baseSizes[i]*(i===6?1:f))<1)");
            await Check(w,"scaledBy(1) && zoomButton('Reset').textContent==='100%' && probe.state.settings.zoom===100","default zoom and both sized and intrinsic images");
            Log("zoom 100 "+await Js(w,"JSON.stringify(baseSizes)"));
            await Check(w,"Math.abs(baseSizes[7]-wide.parentElement.clientWidth)<1 && Math.abs(baseSizes[7]/baseSizes[8]-4)<.02","oversized image fits its column and retains the requested aspect ratio");
            await Input(w,"dispatchMouseEvent",new {type="mouseWheel",x=720,y=340,deltaX=0,deltaY=-120,modifiers=2});
            await Check(w,"zoomButton('Reset').textContent==='110%' && probe.state.settings.zoom===100","Ctrl+wheel changes only this tab");
            await Js(w,"zoomKey('=');zoomKey('+');for(let i=0;i<4;i++)zoomButton('In').click()");
            Log("zoom 150 "+await Js(w,"JSON.stringify(sizesNow())"));
            await Check(w,"scaledBy(1.5) && zoomButton('In').disabled && probe.active.zoom===150","150 percent scales body, heading, formula and images, but keeps UI size");
            await Check(w,"wide.parentElement.scrollWidth>wide.parentElement.clientWidth && probe.active.reader.scrollWidth===probe.active.reader.clientWidth","only the enlarged image scrolls horizontally");
            await Js(w,"zoomButton('Reset').click();for(let i=0;i<7;i++)zoomKey('-')");
            Log("zoom 50 "+await Js(w,"JSON.stringify(sizesNow())"));
            await Check(w,"scaledBy(.5) && zoomButton('Out').disabled && probe.active.zoom===50","50 percent scales text, formula and images proportionally");
            await Js(w,"zoomKey('0')");
            await Check(w,"scaledBy(1) && zoomButton('Reset').textContent==='100%' && probe.state.settings.zoom===100 && probe.active.text===notationSample","Ctrl+0 restores size without editing Markdown");
            await Js(w,"probe.prefs()");
            await Check(w,"document.querySelector('#modal').open && document.querySelector('#zoom').value==='100'","settings show the current scale");
            await Js(w,"document.querySelector('#zoom').value=85;document.querySelector('#modal form').requestSubmit()");
            await Check(w,"!document.querySelector('#modal').open && scaledBy(1) && probe.state.settings.zoom===85","changing default to 85 percent leaves current tab unchanged");
            await Js(w,"probe.mode(false);zoomButton('Out').click()");
            await Check(w,"parseFloat(getComputedStyle(probe.active.view.dom).fontSize)===15.3 && probe.active.zoom===90","editor and reader share the same scale");
            await Js(w,"zoomButton('Reset').click();probe.mode(true)");
            await Check(w,"scaledBy(.85) && probe.state.settings.zoom===85 && probe.active.text===notationSample","click percentage resets this tab to the chosen default");
            await Js(w,"zoomKey('+')");
        }
        static async Task CheckNotation(Window w) {
            string sample="# 光线与构图\n\n拍摄前先确定== 画面的重心 ==，再选择取景范围。%%仅编辑时可见%%\n\n"+
                "> [!tips] 留意光线的方向\n> 侧光能表现物体的**立体感**，逆光可以勾勒轮廓。参考 [[暮色与灯光|傍晚的拍摄记录]]。\n\n"+
                "> [!note]- 构图练习\n> 调整快门，记录曝光变化。\n> > [!warning] 检查高光\n> > 保留窗外的细节。\n\n"+
                "## 视角计算\n\n焦距为 $f$、感光元件宽度为 $d$ 时，水平视角为\n\n$\n\\theta=2\\arctan\\left(\\frac{d}{2f}\\right)\n$\n\n"+
                "![[附件/星标.png|48]]\n\n[!tips] 独立写法\n简短提示\n\n$$x^2+y^2=r^2$$\n\n![普通图片](附件/星标.png)\n\n![[附件/星标.png|2800x700]]\n";
            await Js(w,"window.savedSource=probe.active.text;window.newSource=text=>{const p=probe.active;p.view.dispatch({changes:{from:0,to:p.text.length,insert:text},selection:{anchor:0}});p.scroller.scrollTop=0;p.focus()};newSource('');document.querySelector('#formatbar [data-do=math]').click()");
            await Check(w,"probe.active.text==='$\\n\\n$' && probe.active.sel.head===2 && probe.active.sel.empty","math toolbar inserts the requested dollar block and places the caret inside");
            await Js(w,"probe.active.el.dispatchEvent(new MouseEvent('contextmenu',{clientX:440,clientY:90,bubbles:true}))");
            await Check(w,"document.querySelector('#menu').innerText.includes('LaTeX') && !/高亮|提示块|笔记块|注释|内链/.test(document.querySelector('#menu').innerText) && !/高亮|提示块|笔记块|注释|内链/.test(document.querySelector('#formatbar').innerHTML)","only math added to the toolbar and context menu");
            await Js(w,"document.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true}));window.notationSample="+Json.Encode(sample)+";newSource(notationSample);window.article=probe.active.article");
            await Check(w,"document.querySelector('.md-NoteHighlight') && document.querySelector('.md-calloutTag') && document.querySelector('.md-comment') && document.querySelector('.md-WikiLink') && document.querySelector('.md-mathBlock')","editor styles without hiding source");
            await Shot(w,"notation-edit");
            await Js(w,"probe.mode(true)");
            await Check(w,"article.querySelector('mark')?.textContent==='画面的重心' && !article.innerText.includes('==') && !article.innerText.includes('仅编辑时可见')","reader trims highlight padding and hides comments");
            await Check(w,"article.querySelectorAll('[data-callout=tips]').length===2 && article.querySelector('.callout-icon svg') && article.querySelector('.callout strong')?.textContent==='立体感' && !article.querySelector('details').open","quoted and bare tips, nested callouts, icons and Markdown");
            await Check(w,"article.querySelectorAll('.math-inline .katex').length===2 && article.querySelectorAll('.math-display .katex').length===2 && article.querySelector('.katex .mfrac')","inline, single-dollar and double-dollar math");
            await Check(w,"Array.from(document.fonts).some(f=>f.family.includes('KaTeX')&&f.status==='loaded')","embedded KaTeX fonts load without a network");
            await Check(w,"article.querySelector('img')?.naturalWidth>0 && article.querySelector('img').width===48","sized local wiki image from subfolder");
            await Shot(w,"notation-read");
            await CheckZoom(w);
            await Js(w,"probe.active.search('窗外','text')");
            await Check(w,"probe.active.hits.length===1 && article.querySelector('details').open","search opens a collapsed callout");
            await Js(w,"probe.active.search('','text');probe.active.folds.toggle(0);probe.active.search('重心','text')");
            await Check(w,"probe.active.hits.length===1 && article.querySelector('mark').getClientRects().length && !probe.active.folds.body.size","highlight inside a folded heading remains searchable");
            await Js(w,"probe.active.search('','text');article.querySelector('a[data-wiki]').click()");
            await Check(w,"probe.pages.length===2 && probe.active.text.includes('东京')","wiki alias opens the local Markdown file");
            await Check(w,"probe.active.zoom===85 && probe.pages[0].zoom===95 && !probe.pages[0].article.childElementCount","new tab starts at default, inactive tab releases its DOM and keeps its own zoom");
            await Js(w,"probe.closePage(probe.active)");
            await Check(w,"probe.pages.length===1 && probe.active.reading && probe.active.text===notationSample","returning to the source preserves original syntax");
            await Check(w,"scaledBy(.95) && zoomButton('Reset').textContent==='95%' && article.querySelector('details').open","returning to tab restores scale and expanded callout");
            await Js(w,"zoomKey('0')");
            await Check(w,"scaledBy(.85) && probe.active.zoom===85","Ctrl+0 applies user default");
            await Js(w,"probe.configure({zoom:100});zoomKey('0')");
            await Js(w,"probe.mode(false);newSource(savedSource)");
            await Task.Delay(280);
            await Check(w,"probe.active.text===savedSource && !window._failure && !document.querySelector('.md-NoteHighlight')","source and style reset");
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
                if(samples!=null){await Benchmark(w);return;}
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
                await CheckNotation(w);
                await Js(w,Encoding.UTF8.GetString(Program.Bytes("position.js")));
                await Check(w,"window.positionDone || window.positionError","viewport regression complete",180);
                Log("positions "+await Js(w,"window.positionChecks"));
                if(await Js(w,"window.positionError || false")!="false")throw new Exception(await Js(w,"window.positionError"));
                await Check(w,"probe.active.text===savedSource&&!probe.active.reading","viewport regression restored the editing fixture");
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
                await Js(w,"document.querySelector('#zoom').value=117;document.querySelector('#openGuide').click()");
                await Check(w,"document.querySelector('#guide').open && document.querySelector('#guide article').innerText.includes('文档缩放') && document.querySelector('#guide article').innerText.includes('StarMDSync') && document.querySelector('#guide code').textContent && document.querySelector('#guide table')","full offline guide available inside settings");
                await Shot(w,"guide");
                await Js(w,"document.querySelector('#guide button').click()");
                await Check(w,"document.querySelector('#modal').open && !document.querySelector('#guide').open && document.querySelector('#zoom').value==='117' && probe.state.settings.zoom===100","guide preserves unsaved settings and returns to the same form");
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
                await Js(w,"window.keptLine=probe.active.snapshot().anchor.first;probe.configure({zoom:85})");
                await Check(w,"probe.state.settings.zoom===85 && probe.active.zoom===100","default change does not resize open tabs");
                await Js(w,"probe.closePage(probe.active)");
                await Check(w,"probe.pages.length===1","closed for different zoom");
                w.ReceiveArgs(new[]{md});
                await Check(w,"probe.pages.length===2 && probe.active.zoom===85 && probe.active.reading && probe.active.snapshot().anchor?.first===keptLine && Math.abs(probe.active.reader.scrollTop-450)>8","reopen at a different scale uses source position instead of pixel offset");
                await Js(w,"probe.configure({zoom:100})");
                await Js(w,"probe.selectPage(probe.pages[0]);probe.mode(false)");
                await Js(w,"zoomKey('-');window.detachedZoom=probe.active.zoom");
                await Js(w,"probe.transfer(probe.pages[0])");
                for(int i=0;i<100&&Hub.Windows.Count<2;i++)await Task.Delay(100);
                var other=Hub.Windows.Last();
                if(other==w)throw new Exception("no second window");
                for(int i=0;i<80&&!other.ready;i++)await Task.Delay(100);
                await Check(other,"probe.active && probe.active.text.startsWith('序言')","separate WebView2 window");
                if(other.fullScreen || other.Bounds.Width>=Screen.FromControl(other).Bounds.Width)throw new Exception("standalone should not fill screen");
                Log("PASS detached window is resizable "+other.Bounds);
                await Check(other,"probe.active.zoom===90 && probe.state.settings.zoom===100","detach preserves tab zoom independently of the saved default");
                await Js(other,"probe.transfer(probe.active,"+Json.Encode(w.wid)+")");
                await Check(w,"probe.pages.length===2","reattach tab");
                await Check(w,"probe.active.zoom===detachedZoom","reattach retains temporary tab zoom");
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
