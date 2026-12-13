import {icon,icons} from './icons.js'
import {Page,render} from './editor.js'
import {lastBefore} from './location.js'
import guideText from '../docs/guide.md'
import {base,parent,esc,by,formats} from './model.js'
const $=s=>document.querySelector(s), $$=s=>[...document.querySelectorAll(s)]
let state,settings,registered=false,side='history',filterKind='recent',filterValue='',active=null,pages=[],serial=0,saveTimer,toastTimer,menuFns=[],lastActive=null,scan=false,closing=false,dragging=null,sideEpoch=0,isDetached=false
const pending=new Map(), bridge=window.chrome.webview
let fullScreen=false
function fullScreenState(value) {
  fullScreen=!!value
  const button=$('[data-do=fullscreen]')
  button.title=value?'退出全屏  Esc / F11':'进入全屏  F11'
  button.setAttribute('aria-label',button.title)
  button.innerHTML=icon(value?'minimize':'maximize')
  $('[data-do=minimize]').hidden=!value
  $('[data-do=windowClose]').hidden=!value
}
const send=(cmd,data={})=>bridge.postMessage({cmd,...data})
function rpc(cmd,data={}) {
  return new Promise((resolve,reject)=>{pending.set(++serial,{resolve,reject});send(cmd,{id:serial,...data})})
}
function toast(text,delay=3400) {
  const el=$('#toast');el.textContent=text;el.hidden=false;clearTimeout(toastTimer)
  toastTimer=setTimeout(()=>el.hidden=true,delay)
}
const fail=e=>toast(e?.message||String(e),5500)
const safely=fn=>{try{Promise.resolve(fn()).catch(fail)}catch(e){fail(e)}}
window.addEventListener('unhandledrejection',e=>fail(e.reason))
window.addEventListener('error',e=>fail(e.message))
const findNote=uid=>state.notes.find(n=>n.uid===uid)
const findPage=uid=>pages.find(p=>p.uid===uid)
const sortTime=last=>{
  if(!last)return '尚未打开'
  const sec=Math.max(0,(Date.now()-last)/1000),date=new Date(last)
  if(sec<60)return '刚刚'
  if(sec<3600)return Math.floor(sec/60)+' 分钟前'
  const hm=[date.getHours(),date.getMinutes()].map(n=>String(n).padStart(2,'0')).join(':')
  if(date.toDateString()===new Date().toDateString())return '今天 '+hm
  return date.toLocaleDateString('zh-CN') 
}
// Resize text at layout time so CodeMirror can measure carets and selection normally.
// KaTeX uses em units. Images with intrinsic or explicit pixel sizes need their own scale.
function displayZoom() {
  if(!active)return
  const percent=active.zoom,scale=percent/100,style=active.el.style
  const size=settings.size*scale+'px'
  if(style.getPropertyValue('--size')!==size||style.getPropertyValue('--zoom')!==String(scale)) {
    const anchor=active.el.hidden?null:active.location.capture()
    style.setProperty('--zoom',scale)
    style.setProperty('--base-size',settings.size+'px')
    style.setProperty('--size',size)
    if(!active.el.hidden) {
      active.view.requestMeasure()
      active.location.place(anchor)
    }
  }
  $('[data-do=zoomReset]').textContent=percent+'%'
  $('[data-do=zoomReset]').title='恢复默认缩放 '+settings.zoom+'%  Ctrl+0'
  $('[data-do=zoomOut]').disabled=percent<=50
  $('[data-do=zoomIn]').disabled=percent>=150
}
function zoomBy(step) {
  if(!active)return
  active.zoom=step?Math.max(50,Math.min(150,active.zoom+step)):settings.zoom
  displayZoom()
}
function applySettings(p) {
  const prev=settings;settings={...p}
  const style=document.documentElement.style
  const set=(k,v)=>style.setProperty('--'+k,v)
  for(const [k,v] of Object.entries({bg:p.background,fg:p.foreground,gold:p.accent,muted:p.gray,blue:p.blue,font:JSON.stringify(p.font),side:p.width+'px'}))set(k,v)
  displayZoom()
  const rgb=p.accent.slice(1).match(/../g).map(x=>parseInt(x,16))
  set('onGold',rgb[0]*.3+rgb[1]*.59+rgb[2]*.11>140?'#1c1914':'#fff')
  document.documentElement.style.colorScheme=parseInt(p.background.slice(1,3),16)>140?'light':'dark'
  document.body.classList.toggle('fold',!p.side)
  $('#sort').value=p.sort
  if(!prev || prev.interval!==p.interval) {
    clearInterval(saveTimer)
    saveTimer=setInterval(()=>{for(const page of pages)if(page.dirty&&!page.error&&!page.view.composing)safely(()=>save(page))},p.interval)
  }
  if(prev && (prev.font!==p.font||prev.side!==p.side))for(const page of pages)page.view.requestMeasure()
  if(prev&&prev.syncFolds!==p.syncFolds) {
    for(const page of pages)page.folds.independent=new Set(page.folds.body.keys())
    if(active&&side==='outline')renderSide()
  }
}
async function configure(changes) {
  const p={...settings,...changes}
  applySettings(p);await rpc('settings',{settings:p})
}
function update(s) {
  const before=state;state=s
  if(!before||JSON.stringify(s.settings)!==JSON.stringify(settings))applySettings(s.settings)
  for(const p of pages) {
    const n=findNote(p.uid)
    if(n && n.path!==p.note.path)toast('已核对 UID，路径已更新到 '+n.path)
    if(n)p.note=n
  }
  $('#syncStatus').textContent=state.syncText
  $('#refresh').title=(state.syncDir||'仅本机')+'\n刷新文件和阅读记录'
  if(state.warning && state.warning!==before?.warning)toast(state.warning)
  tabs()
  if(active)renderDoc()
  else renderHome()
  if(!active || side==='history' || (side==='files' && !$('#siblings:focus')))renderSide()
}
function tabs() {
  const el=$('#tabs'),scroll=el.scrollLeft
  el.innerHTML=`<div class="tab homeTab ${active?'':'active'}" data-do="history" title="历史首页">${icon('home')}首页</div>`+pages.map(p=>`<div class="tab ${p===active?'active':''} ${p.dirty?'dirty':''}" data-id="${p.uid}" title="${esc(p.note.path)}&#10;拖出窗口可独立显示">${icon('file')}<span class="ell">${esc(base(p.note.path))}</span><button class="close" title="关闭  Ctrl+W" data-do="close">${icon('x')}</button></div>`).join('')
  el.scrollLeft=scroll
}
function selectPage(p,focus=true) {
  if(active!==p) {
    if(active){remember(active);active.show(false);lastActive=active}
    CSS.highlights.clear();$('#finder').hidden=true
    active=p
  }
  $('#doc').hidden=!p;$('#home').hidden=!!p
  if(p) {
    if(side==='history')side='outline'
    lastActive=p;displayZoom();renderDoc();p.show(true)
    if(p.searchText) {
      $('#finder').hidden=false;$('#q').value=p.searchText;$('#scope').value=p.scope;p.paint(false)
    }
    if(focus)p.focus()
  } else {side='history';renderHome()}
  tabs();renderSide();send('title',{text:p?base(p.note.path):''})
  $('#tabs .active')?.scrollIntoView({block:'nearest',inline:'nearest'})
}
function renderDoc() {
  if(!active)return
  const p=active,n=p.note,dir=parent(n.path)
  $('#crumb').innerHTML=`${icon('folder')}<span class="ell">${esc(base(dir)||dir)}</span>${icon('right')}<b class="ell">${esc(base(n.path))}</b>`
  $('#crumb').title=n.path
  $('#tagDoc').innerHTML=icon('tag')+'<span class="ell">'+esc(n.category||'分类')+'</span>'
  $('#tagDoc').title=(n.category||'未分类')+' · 分配分类'
  $('#formatbar').hidden=p.reading
  for(const btn of $$('#modes button'))btn.classList.toggle('active',p.reading===(btn.dataset.do==='read'))
  status(p)
}
function status(p) {
  const tab=$(`#tabs [data-id="${p.uid}"]`)
  if(tab)tab.classList.toggle('dirty',p.dirty)
  if(p!==active)return
  const st=$('#saveState')
  st.className=p.error?'error':p.dirty?'pending':''
  st.innerHTML=icon(p.error?'alert':p.dirty?'clock':'saved')+(p.error?'已暂停保存':p.saving?'保存中…':p.dirty?'等待保存':'已保存')
  st.title=`每 ${settings.interval} ms 检查修改 · Ctrl+S 立即保存`
  $('#encoding').textContent=p.encoding+'  ·  '+p.eol
  $('#length').textContent=p.view.state.doc.length.toLocaleString()+' 字符'
  const a=$('#alert');a.hidden=!p.error
  if(p.error)a.innerHTML=esc(p.error)+' <button data-do="retry">重试</button><button data-do="reload">重新读取</button><button data-do="copyAs">另存副本</button>'
  pos(p)
}
function pos(p) {
  if(p!==active)return
  const line=p.view.state.doc.lineAt(p.sel.head)
  $('#pos').textContent=p.reading?'阅读进度 '+Math.round(p.position().ratio*100)+'%':`第 ${line.number} 行，第 ${p.sel.head-line.from+1} 列`
}
function renderHome() {
  const q=$('#filter').value.trim().toLowerCase()
  const data=state.notes.filter(n=>
    (filterKind==='all'||(filterKind==='recent'&&n.last)||(filterKind==='none'&&!n.category)||(filterKind==='cat'&&n.category===filterValue)||(filterKind==='root'&&inside(n.path,filterValue)))&&
    (!q||n.path.toLowerCase().includes(q)||n.category.toLowerCase().includes(q))
  ).sort(by(settings.sort))
  const first=state.notes.length===0&&!q&&['recent','all'].includes(filterKind)&&!state.roots.length
  $('#home').classList.toggle('first',first);$('#welcome').hidden=!first
  $('#homeTitle').textContent=({all:'全部文件',recent:'最近打开',none:'未分类',cat:filterValue,root:base(filterValue)||filterValue})[filterKind]
  $('#homeCount').textContent=data.length+' 篇'
  $('[data-do=clearFilter]').hidden=!q;$('.searchbox kbd').hidden=!!q
  const name=(k,t)=>`<span class="${k===settings.sort?'selected':''}" data-sort="${k}">${t}${k===settings.sort?k==='name'?' ↑':' ↓':''}</span>`
  const head=`<div class="row head">${name('name','文件名称')}<span>分类</span>${name('count','打开次数')}${name('recent','最近打开')}<span></span></div>`
  $('#list').innerHTML=first?'':!data.length?`<div class="noresult">${q?'没有匹配的文件':filterKind==='recent'?'还没有阅读记录':'此处没有 Markdown 文件'}<br><button data-do="all" class="subtle">查看全部文件 ${icon('right')}</button></div>`:head+data.map(n=>`<div class="row ${n.missing?'missing':''}" data-id="${n.uid}" tabindex="0" title="${esc(n.path)}&#10;UID · ${n.uid}">
    <div class="name"><span class="fileTile">${icon(n.missing?'missing':'file')}</span><div><b class="ell">${esc(base(n.path))}</b><small class="ell">${n.missing?'未找到 · 点击重新定位':esc(n.path)}</small></div></div>
    <button data-do="tag" class="cat ${n.category?'':'none'}"><span class="ell">${esc(n.category||'未分类')}</span></button>
    <span class="count">${n.count}</span><time>${sortTime(n.last)}</time><button data-do="rowMore" data-i="more" title="更多">${icon('more')}</button></div>`).join('')
}
function inside(path,root){return path.toLowerCase().startsWith(root.toLowerCase().replace(/\\$/,'')+'\\')}
function switchFilter(kind,value='') {
  filterKind=kind;filterValue=value;$('#filter').value='';$('#list').scrollTop=0
  if(active)selectPage(null)
  else {side='history';renderSide();renderHome()}
}
function sideItem(type,label,ic,count,value='') {
  const on=filterKind===type&&filterValue===value
  return `<div class="sideRow ${on?'active':''}" data-filter="${type}" data-value="${esc(value)}" title="${esc(value||label)}">${icon(ic)}<span class="ell">${esc(label)}</span>${type==='root'?`<button class="tiny" title="停止索引此文件夹，保留文件和历史" data-do="unroot">${icon('unroot')}</button>`:`<small>${count}</small>`}</div>`
}
function outlineRows(page) {
  const {headings,outline}=page.folds
  let hiddenUntil=-1,html=''
  for(const [i,h] of headings.entries()) {
    if(h.start<hiddenUntil)continue
    const closed=outline.has(h.end),label=esc(h.title)
    if(closed)hiddenUntil=h.until
    const canFold=h.hasChildren||settings.syncFolds&&h.until>h.end
    const action=closed?'展开':'折叠'
    const arrow=canFold?`<button class="foldButton" data-branch="${i}" aria-expanded="${!closed}" aria-label="${action} ${label}" title="${action}${settings.syncFolds?'本节':'子目录'}">${icon('right')}</button>`:'<span class="branchSpace"></span>'
    html+=`<div class="sideRow out d${h.level}" style="padding-left:${2+(h.level-1)*10}px">${arrow}<button class="headLink" data-head="${i}" title="${label}"><span class="lev">H${h.level}</span><span class="ell">${label}</span></button></div>`
  }
  return html||'<div class="hint">添加一级至六级标题后，可在这里跳转。</div>'
}
function renderSide() {
  const epoch=++sideEpoch
  const el=$('#sideContent')
  $$('#sideTabs button').forEach(b=>b.classList.toggle('active',b.dataset.do===side))
  if(side==='history') {
    const notes=state.notes
    el.innerHTML=`<div class="sideTitle">我的 Vault</div>`+
      sideItem('recent','最近打开','history',notes.filter(n=>n.last).length)+
      sideItem('all','全部文件','files',notes.length)+
      `<div class="sideLine"></div><div class="sideTitle">分类<button data-do="category" title="新建分类" data-i="plus">${icon('plus')}</button></div>`+
      state.categories.map(c=>sideItem('cat',c,'tag',notes.filter(n=>n.category===c).length,c)).join('')+
      sideItem('none','未分类','layers',notes.filter(n=>!n.category).length)+
      `<div class="sideLine"></div><div class="sideTitle">文件夹</div>`+
      state.roots.map(p=>sideItem('root',base(p)||p,'folder',0,p)).join('')+
      `<button class="sideRow sideAdd" data-do="folder">${icon('folderPlus')}添加文件夹</button>`
  } else if(!active) {
    el.innerHTML=`<div class="hint">打开一篇笔记后，在这里查看${side==='outline'?'标题目录':'同文件夹下的 Markdown 文件'}。</div><button class="sideRow" data-do="pick">${icon('folderOpen')}打开文件</button>`
  } else if(side==='outline') {
    const h=active.structure.headings
    el.innerHTML=`<div class="sideTitle">文档目录　${h.length}</div>`+outlineRows(active)
    markHeading()
  } else {
    const p=active,dir=parent(p.note.path),prev=$('#siblings')?.value||''
    el.innerHTML=`<div class="sideTitle" title="${esc(dir)}">${icon('folder')}<span class="ell">${esc(base(dir)||dir)}</span><button title="在资源管理器中显示" data-do="show">${icon('show')}</button></div><label class="searchbox">${icon('search')}<input id="siblings" placeholder="同文件夹内搜索" spellcheck="false"></label><button class="sideRow sideAdd" data-do="system">${icon('system')}在系统中搜索 .md</button><div class="sideLine"></div><div id="near"></div>`
    const field=$('#siblings');field.value=prev
    safely(async()=>{
      const files=await rpc('siblings',{uid:p.uid});if(epoch!==sideEpoch)return
      const show=()=>$('#near').innerHTML=files.filter(path=>base(path).toLowerCase().includes(field.value.toLowerCase())).map(path=>`<button class="sideRow ${path===p.note.path?'active':''}" title="${esc(path)}" data-path="${esc(path)}">${icon('file')}<span class="ell">${esc(base(path))}</span></button>`).join('')||'<p class="hint">没有匹配的文件。</p>'
      field.oninput=show;show()
    })
  }
}
function markHeading() {
  if(side!=='outline'||!active||!active.tree)return
  const p=active
  let idx=-1
  const {headings}=p.structure
  if(p.reading) {
    const first=p.location.lineAtViewport(85)
    if(first)idx=lastBefore(headings,p.view.state.doc.line(first).to,h=>h.start)
  } else {
    const v=p.view,top=v.scrollDOM.getBoundingClientRect().top-v.documentTop
    const caret=v.lineBlockAt(p.sel.head)
    const anchor=caret.bottom>=top&&caret.top<=top+v.scrollDOM.clientHeight?p.sel.head:v.lineBlockAtHeight(top+45).from
    idx=lastBefore(headings,anchor,h=>h.start)
  }
  let next
  while(idx>=0&&!(next=$(`[data-head="${idx}"]`)?.closest('.out')))idx=p.structure.headings[idx]?.parent??-1
  const old=$('.out.active')
  if(next!==old){old?.classList.remove('active');next?.classList.add('active')}
}

function remember(p) {
  if(!pages.includes(p))return
  clearTimeout(p.posTimer)
  send('position',p.snapshot())
}
const events={
  get syncFolds(){return !!settings.syncFolds},
  foldsChanged(p) {
    if(p!==active)return
    if(side==='outline')renderSide()
    this.moved(p)
  },
  edited(p) {
    status(p)
    clearTimeout(p.editTimer);p.editTimer=setTimeout(()=>{
      p.folds.refresh()
      p.refreshStyles()
      if(p===active) {
        if(side==='outline')renderSide()
        if(!$('#finder').hidden)runSearch(false,true)
      }
    },155)
  },
  moved(p) {
    if(p!==active)return
    pos(p)
    clearTimeout(p.posTimer);p.posTimer=setTimeout(()=>{remember(p);markHeading()},320)
  },
  context(p,e){editorMenu(p,e.clientX,e.clientY)},
  link(p,url,wiki=false){
    if(!url)return
    safely(async()=>{
      if(/^https?:\/\//i.test(url))return rpc('link',{text:url})
      if(url.startsWith('#'))return p.jumpFragment(decodeURIComponent(url.slice(1)))
      const [path,fragment]=url.split('#'),ref=decodeURIComponent(path)
      if(wiki) {
        const page=await open({path:await rpc('wiki',{uid:p.uid,path:ref})})
        if(page&&fragment) {
          page.restore=null
          page.jumpFragment(decodeURIComponent(fragment))
        }
        return
      }
      if(/\.md$/i.test(ref)&&!/^([a-z]+:|[\\/])/i.test(ref))return open({path:parent(p.note.path)+'\\'+ref.replaceAll('/','\\')})
      toast('仅支持本地 .md 链接和网页链接。')
    })
  }
}
async function open(arg,cmd='open') {
  if(!arg)return
  const current=pages.find(p=>p.uid===arg.uid || (arg.path && p.note.path.toLowerCase()===arg.path.toLowerCase()))
  if(current && cmd==='open'){selectPage(current);return current}
  const result=await rpc(cmd,arg)
  if(!result)return
  if(result.candidate) {
    const n=result.candidate
    const use=await openDialog('这是移走的同一份文件吗？','<p>原文件已不在旧位置，所选文件与上次记录的内容完全一致。沿用记录将保留 UID、分类和阅读位置。</p><br><p class="smallText">原位置　'+esc(n.path)+'<br>新位置　'+esc(result.destination)+'</p>','沿用原记录','作为新文件打开')
    if(use) {
      await rpc('relink',{uid:n.uid,path:result.destination})
      return open({uid:n.uid,enable:true})
    }
    return open({uid:result.detected,enable:true})
  }
  const known=findPage(result.note.uid)
  if(known){selectPage(known);return known}
  const p=new Page(result,events,cmd==='adopt'&&arg.zoom>=50&&arg.zoom<=150?arg.zoom:settings.zoom)
  pages.push(p);selectPage(p);return p
}
async function openNote(n) {
  if(n.missing && !await rpc('locate',{uid:n.uid}))return
  await open({uid:n.uid})
}
async function pick() {for(const path of await rpc('pick'))await open({path})}
async function create() {
  const path=await rpc('new',{path:active?parent(active.note.path):filterKind==='root'?filterValue:null})
  if(path) {await open({path});if(active?.reading)mode(false)}
}
async function save(p,manual=false) {
  if(!p)return true
  if(p.saving)await p.saving
  if(!p.dirty){if(manual)toast('已保存');return true}
  if(p.error&&!manual)return false
  const version=p.version
  p.saving=rpc('save',{uid:p.uid,hash:p.hash,text:p.text}).then(r=>{
    p.saved=version;p.hash=r.hash;p.note.path=r.path;p.error=''
    if(manual)toast('已保存到 '+r.path)
    return true
  }).catch(e=>{p.error=e.message;return false}).finally(()=>{p.saving=null;status(p)})
  status(p);return p.saving
}
async function flush(p) {
  remember(p)
  while(p.dirty)if(!(await save(p)))return false
  return true
}
async function closePage(p,transfer=false,discard=false) {
  if(!p || !pages.includes(p) || p.closing)return
  p.closing=true
  try {
    if(!discard&&!transfer&&!await flush(p)){selectPage(p);return}
    if(!transfer)await rpc('close',{uid:p.uid})
    const idx=pages.indexOf(p);pages.splice(idx,1)
    if(p===active) {active=null;selectPage(pages[Math.min(idx,pages.length-1)]||null)}
    else tabs()
    if(lastActive===p)lastActive=pages.at(-1)||null
    p.dispose()
    if(!pages.length&&isDetached)await rpc('exit')
  } finally {p.closing=false}
}
async function reload(p,ask=true) {
  if(ask&&p.dirty&&!await confirmBox('重新读取文件','未保存的编辑将被放弃，使用磁盘上的内容。','重新读取'))return
  const version=p.version,position=p.snapshot()
  const data=await rpc('reload',{uid:p.uid})
  if(!data||!pages.includes(p)||p.version!==version)return
  Object.assign(data.note,position)
  const replacement=new Page(data,events,p.zoom)
  pages[pages.indexOf(p)]=replacement
  if(active===p){active=null;selectPage(replacement)}
  if(lastActive===p)lastActive=replacement
  p.dispose();tabs()
}
async function diskChange(uid) {
  const p=findPage(uid)
  if(!p||p.saving||p.error||p.checking)return
  if(p.dirty || p.note.missing) {
    p.error='原文件已变化或移走，未覆盖磁盘内容。';status(p);return
  }
  p.checking=true
  try {await reload(p,false);toast('已载入外部修改 · '+base(p.note.path))}
  catch(e){p.error=e.message;status(p)}
  finally{p.checking=false}
}
async function copyAs(p) {
  const version=p.version
  const path=await rpc('copy',{path:parent(p.note.path),text:p.text})
  if(!path)return
  await open({path})
  if(p.version===version)await closePage(p,false,true)
}
async function transfer(p,target='') {
  if(!p||p.transferring)return
  p.transferring=true
  try {
    if(!await flush(p)){selectPage(p);return}
    p.el.inert=true
    await rpc('transfer',{uid:p.uid,target,zoom:p.zoom})
    await closePage(p,true)
  } finally {p.el.inert=false;p.transferring=false}
}
async function quit() {
  if(closing)return
  closing=true
  try {
    document.body.inert=true
    for(const p of [...pages])if(!await flush(p)) {
      selectPage(p);toast('有内容未保存，请先处理上方提示。');send('exitCancel');return
    }
    await rpc('exit')
  } catch(e){send('exitCancel');throw e}
  finally{closing=false;document.body.inert=false}
}
function mode(reading) {
  if(!active||active.reading===reading)return
  const anchor=active.setMode(reading)
  renderDoc()
  if(!$('#finder').hidden)runSearch(false,true)
  active.location.place(anchor)
  active.focus()
  events.moved(active)
}
function runSearch(scroll=true,keep=false) {
  if(active)active.search($('#q').value,$('#scope').value,scroll,keep)
}
function find() {
  if(!active) {
    if(!state.notes.length) {toast('打开 .md 文件后即可查找。');return}
    $('#filter').focus();$('#filter').select();return
  }
  const selected=active.selection
  if($('#finder').hidden)$('#scope').value='text'
  $('#finder').hidden=false
  if(selected && !selected.includes('\n') && selected.length<180)$('#q').value=selected
  $('#q').focus();$('#q').select();runSearch()
}
function endFind() {
  $('#finder').hidden=true
  if(active){active.search('','text',false);active.focus()}
}
function closeMenu(){ $('#menu').hidden=true;menuFns=[] }
function menu(x,y,items) {
  const m=$('#menu');menuFns=[]
  m.innerHTML=items.map(item=>{
    if(!item)return '<hr>'
    if(typeof item==='string')return '<small>'+esc(item)+'</small>'
    const [label,ic,fn,shortcut,example]=item
    const i=menuFns.push(fn)-1
    return `<button data-fn="${i}">${icon(ic)}<span class="${example?'mi ell':'ell'}">${esc(label)}</span>${example?'<span class="example">'+esc(example)+'</span>':''}${shortcut||example?'<span class="key">'+esc(shortcut)+'</span>':''}</button>`
  }).join('')
  m.hidden=false;m.scrollTop=0
  m.style.left=Math.max(7,Math.min(x,innerWidth-m.offsetWidth-8))+'px'
  m.style.top=Math.max(7,Math.min(y,innerHeight-m.offsetHeight-8))+'px'
}
function below(btn,items) {const r=btn.getBoundingClientRect();menu(r.left,r.bottom+5,items)}
const headingStart=formats.findIndex(([id])=>id==='h1')
function formatItems(p,start=0,end=formats.length) {return formats.slice(start,end).map(([id,label,ex,key])=>[label,id,()=>p.format(id),key,ex])}
function editorMenu(p,x,y) {
  const copy=()=>rpc('clip',{text:p.selection})
  if(p.reading){menu(x,y,[['复制','copy',copy,'Ctrl+C'],['切换到编辑','pen',()=>mode(false),'Ctrl+E'],['查找','search',find,'Ctrl+F']]);return}
  menu(x,y,[
    ['剪切','cut',async()=>{if(p.selection){await copy();p.replace('')}},'Ctrl+X'],
    ['复制','copy',copy,'Ctrl+C'],['粘贴','paste',async()=>p.replace(await rpc('paste')),'Ctrl+V'],
    null,'行内格式　·　[前缀, 后缀]',...formatItems(p,0,6),null,
    ['标题 1 – 6','heading',()=>menu(x,y,formatItems(p,headingStart)),'Ctrl+1–6','[# … ######]'],
    ...formatItems(p,6,headingStart)
  ])
}
function fileItems(n) {
  const p=findPage(n.uid)
  return [
    [n.missing?'重新定位':'打开文件',n.missing?'locate':'file',()=>openNote(n)],
    ['设置分类','tag',()=>tagMenu(n,innerWidth/2-90,innerHeight/3)],
    ['复制绝对路径','copy',async()=>{await rpc('clip',{text:n.path});toast('已复制绝对路径')}],
    ['复制 UID','hash',async()=>{await rpc('clip',{text:n.uid});toast('已复制 UID')}],
    ['在资源管理器中显示','show',()=>rpc('show',{path:n.path})],
    ...(p?[null,['移至独立窗口','transfer',()=>transfer(p)],['关闭标签页','x',()=>closePage(p),'Ctrl+W']]:[])
  ]
}
function tagMenu(n,x,y) {
  const tag=value=>rpc('tag',{uid:n.uid,value})
  menu(x,y,[[ '未分类',!n.category?'check':'layers',()=>tag('')],...state.categories.map(c=>[c,c===n.category?'check':'tag',()=>tag(c)]),null,['新建分类','plus',()=>category(n)]])
}
function openDialog(title,html,ok,cancel='取消') {
  const d=$('#modal')
  d.innerHTML=`<form method="dialog"><div class="dlgHead"><h2>${esc(title)}</h2><button type="button" data-cancel title="关闭">${icon('x')}</button></div>${html}<div class="actions"><button type="button" class="borderBtn" data-cancel>取消</button><button type="submit" value="ok" class="primary">${ok}</button></div></form>`
  d.querySelector('.actions [data-cancel]').textContent=cancel
  d.returnValue='';d.showModal()
  d.querySelectorAll('[data-cancel]').forEach(b=>b.onclick=()=>d.close())
  return new Promise(resolve=>d.onclose=()=>resolve(d.returnValue==='ok'))
}
const confirmBox=(title,text,ok)=>openDialog(title,'<p>'+esc(text)+'</p>',ok)
async function category(n) {
  const done=openDialog('新建分类','<input class="wide" id="categoryName" maxlength="48" required placeholder="输入分类名称" autocomplete="off">','创建')
  $('#categoryName').focus()
  if(await done) {
    const value=$('#categoryName').value.trim()
    if(!value)return
    await rpc('tag',{uid:n?.uid,value})
    if(!n)switchFilter('cat',value)
  }
}
function showGuide() {
  const guide=$('#guide'),article=guide.querySelector('article')
  if(!article.childElementCount)article.innerHTML=render(guideText.replace(/^# .*\r?\n/,''))
  guide.showModal()
  article.parentElement.scrollTop=0
  article.parentElement.focus({preventScroll:true})
}
$('#guide button').onclick=()=>$('#guide').close()
async function prefs() {
  const fonts=await rpc('fonts'),p={...settings}
  const colorFields=[['background','背景'],['foreground','文字'],['gray','灰色'],['accent','主高亮'],['blue','链接']]
  const html=`<div class="syncTitle"><h3>阅读记录同步</h3>
   <button id="syncLocal" type="button" class="borderBtn">仅本机</button>
   <button id="syncPick" type="button" class="borderBtn">${icon('folderOpen')}选择文件夹</button></div>
   <div class="syncPath" id="syncPath"></div>
   <select class="wide" id="syncMatches" aria-label="选择找到的 StarMDSync" hidden></select>
   <p class="smallText" id="syncHint" role="status"></p>
   <p class="smallText">选择上级文件夹后，会在其子目录中查找或新建 StarMDSync。只同步路径、分类和阅读记录等索引，不复制正文。</p>
   <h3>编辑与阅读</h3>
   <label class="setting">全局字体<select id="font">${[...new Set([p.font,...fonts])].map(f=>`<option ${p.font===f?'selected':''}>${esc(f)}</option>`).join('')}</select></label>
   <label class="setting">正文字号（px）<input type="number" min="12" max="36" id="size" value="${p.size}" required></label>
   <label class="setting foldSetting"><span>默认缩放（50%–150%）<small>打开文档时使用。右下角只调整当前标签。</small></span><input type="number" min="50" max="150" id="zoom" value="${p.zoom}" required></label>
   <label class="setting">自动保存间隔（1000–5000 ms）<input type="number" min="1000" max="5000" id="interval" value="${p.interval}" required></label>
   <label class="setting foldSetting"><span>同步目录与正文的标题折叠<small>开启时以正文为准，之后两边一起展开或折叠。</small></span><input type="checkbox" id="syncFolds" ${p.syncFolds?'checked':''}></label>
   <h3>界面颜色</h3><div class="colors">${colorFields.map(([k,label])=>`<label class="setting"><input type="color" id="color-${k}" value="${p[k]}">${label}</label>`).join('')}<button class="borderBtn" type="button" id="resetColor">恢复默认</button></div>
   <h3>Windows 打开方式</h3>
   <div class="setting"><button class="borderBtn" type="button" id="register"></button><button class="borderBtn" type="button" id="defaultApp">选择默认应用 ${icon('show')}</button></div>
   <p class="smallText">仅关联 .md。注册后，在 Windows 默认应用中搜索 .md 并选择 StarMD。</p>`
  const done=openDialog('全局设置',html,'保存设置')
  $('#modal .dlgHead h2').insertAdjacentHTML('afterend','<button type="button" id="openGuide">'+icon('book')+'使用说明</button>')
  $('#openGuide').onclick=showGuide
  const modal=$('#modal'),form=modal.querySelector('form'),pick=$('#syncPick'),local=$('#syncLocal')
  const matches=$('#syncMatches'),pathLabel=$('#syncPath'),hint=$('#syncHint'),submit=form.querySelector('[type=submit]')
  let choice,searching=false,saving=false
  function syncView(message='') {
    const folder=choice===undefined?state.syncDir:choice
    pathLabel.textContent=folder||'仅保存在本机'
    pathLabel.title=folder||''
    local.hidden=!folder&&matches.hidden
    hint.textContent=message
    pick.disabled=local.disabled=searching||saving
    submit.disabled=searching||saving||(!matches.hidden&&!matches.value)
  }
  syncView(state.syncText==='同步暂不可用'?'当前目录不可用。请检查连接或重新选择。':'')
  local.onclick=()=>{choice='';matches.hidden=true;syncView('保存后停止同步，原目录和已有记录会保留。')}
  matches.onchange=()=>{choice=matches.value;syncView('保存后使用所选目录。')}
  pick.onclick=async()=>{
    searching=true;syncView('正在选择或查找 StarMDSync…')
    let message=''
    try {
      const result=await rpc('pickSync')
      if(!result || !modal.open || !form.isConnected)return
      matches.hidden=result.paths.length<2
      matches.replaceChildren()
      if(matches.hidden) {
        choice=result.paths[0]
        message=result.create?'保存时将在此位置新建目录。':'已找到现有目录，保存后使用。'
      } else {
        choice=undefined
        matches.add(new Option('请选择一个同步目录','',true,true))
        for(const path of result.paths)matches.add(new Option(path,path))
        message=`找到 ${result.paths.length} 个 StarMDSync，请选择其中一个。`
      }
      if(result.skipped)message+=` 已跳过 ${result.skipped} 个不可访问或重定向的目录。`
    } catch(e) {message=e.message}
    finally {searching=false;if(form.isConnected)syncView(message)}
  }
  $('#resetColor').onclick=()=>colorFields.forEach(([k],i)=>$('#color-'+k).value=['#181818','#ffffff','#a3a3a3','#e5bd78','#85b6f8'][i])
  const regLabel=()=>$('#register').textContent=registered?'取消注册 StarMD':'注册到「打开方式」'
  regLabel()
  $('#register').onclick=()=>safely(async()=>{registered=await rpc('register',{enable:!registered});regLabel()})
  $('#defaultApp').onclick=()=>send('default')
  form.onsubmit=async e=>{
    e.preventDefault()
    if(submit.disabled||saving)return
    const next={font:$('#font').value,size:+$('#size').value,zoom:+$('#zoom').value,interval:+$('#interval').value,syncFolds:$('#syncFolds').checked}
    for(const [k] of colorFields)next[k]=$('#color-'+k).value
    if(next.foreground===next.background){syncView('背景与文字不能使用同一种颜色。');hint.scrollIntoView({block:'nearest'});return}
    saving=true;syncView('正在保存…')
    try {
      await rpc('settings',{settings:{...settings,...next},path:choice})
      if(form.isConnected)modal.close('ok')
      toast('设置已应用到所有窗口')
    } catch(err) {saving=false;syncView(err.message);hint.scrollIntoView({block:'nearest'})}
  }
  await done
  if(searching)send('cancelSyncSearch')
}

async function runScan(folder=false) {
  if(scan)return
  scan=true;$('#refresh').classList.add('busy')
  try {
    const done=await rpc(folder?'folder':'scan')
    if(folder&&done)switchFilter('root',done)
    else if(done)toast(state.warning||'文件和阅读记录已刷新')
  } finally {scan=false;$('#refresh').classList.remove('busy')}
}
function buildTools() {
  const sep='<span class="sep"></span>'
  const b=(id,name,txt='')=>`<button data-do="${id}" title="${esc(name)}" aria-label="${esc(name)}">${icon(id)}${txt}</button>`
  const fmt=id=>{const [,label,ex,key]=formats.find(f=>f[0]===id);return b(id,label+'   '+ex+'   '+key)}
  $('#formatbar').innerHTML=b('heading','标题级别  Ctrl+1–6','标题 '+icon('down'))+sep+
    ['bold','italic','strike','inline'].map(fmt).join('')+sep+
    ['list','number','task','quote'].map(fmt).join('')+sep+['link','image','block','math','rule'].map(fmt).join('')+
    '<div class="spacer"></div>'+b('undo','撤销  Ctrl+Z')+b('redo','重做  Ctrl+Y')
}
async function action(k,el,event) {
  const id=el?.closest('[data-id]')?.dataset.id
  const p=id?findPage(id):active,n=id?findNote(id):p?.note
  const value=el?.closest('[data-value]')?.dataset.value
  if(formats.some(x=>x[0]===k)||k==='undo'||k==='redo'){p?.format(k);return}
  switch(k) {
    case 'fullscreen':case 'minimize':case 'windowClose':return send(k)
    case 'side':return configure({side:!settings.side})
    case 'history':return switchFilter('recent')
    case 'all':return switchFilter('all')
    case 'outline':case 'files':
      if(!active&&lastActive&&pages.includes(lastActive))selectPage(lastActive,false)
      side=k;renderSide();return
    case 'file':return openNote(n)
    case 'new':return create()
    case 'pick':return pick()
    case 'prefs':return prefs()
    case 'close':return closePage(p)
    case 'tag': {const r=el.getBoundingClientRect();return tagMenu(n,r.left,r.bottom+4)}
    case 'category':return category()
    case 'unroot':await rpc('unroot',{path:value});return switchFilter('all')
    case 'folder':return runScan(true)
    case 'scan':return runScan()
    case 'clearFilter':$('#filter').value='';renderHome();$('#filter').focus();return
    case 'rowMore':case 'docMore':return below(el,fileItems(n))
    case 'show':return rpc('show',{path:n.path})
    case 'system':return rpc('system',{text:$('#siblings')?.value||''})
    case 'read':return mode(true)
    case 'edit':return mode(false)
    case 'zoomOut':return zoomBy(-10)
    case 'zoomIn':return zoomBy(10)
    case 'zoomReset':return zoomBy(0)
    case 'find':return find()
    case 'endFind':return endFind()
    case 'next':case 'prev':return p.next((event.shiftKey?10:1)*(k==='next'?1:-1))
    case 'heading':return below(el,formatItems(p,headingStart))
    case 'retry':
      if(p.dirty)return save(p,true)
      return reload(p,false)
    case 'reload':return reload(p)
    case 'copyAs':return copyAs(p)
  }
}
let suppressClickUntil=0
document.addEventListener('click',e=>safely(async()=>{
  if(!state||performance.now()<suppressClickUntil)return
  const target=e.target.closest('button,[data-do],[data-id],[data-head],[data-filter],[data-path],[data-sort]')
  if(!target)return
  if(target.dataset.fn!==undefined) {
    const fn=menuFns[+target.dataset.fn];closeMenu()
    if(fn)await fn();return
  }
  if(target.dataset.do)return action(target.dataset.do,target,e)
  if(target.dataset.branch!==undefined)return active.folds.toggle(+target.dataset.branch,true)
  if(target.dataset.head!==undefined)return active.jumpHeading(+target.dataset.head)
  if(target.dataset.filter)return switchFilter(target.dataset.filter,target.dataset.value)
  if(target.dataset.path)return open({path:target.dataset.path})
  if(target.dataset.sort)return configure({sort:target.dataset.sort})
  if(target.dataset.id) {
    if(target.classList.contains('tab'))return selectPage(findPage(target.dataset.id))
    return openNote(findNote(target.dataset.id))
  }
}))
document.addEventListener('pointerdown',e=>{
  if(!e.target.closest('#menu'))closeMenu()
  if(e.target.closest('#formatbar,#menu,#zoomControls'))e.preventDefault()
},true)
document.addEventListener('contextmenu',e=>{
  const el=e.target.closest('[data-id]')
  if(el){e.preventDefault();menu(e.clientX,e.clientY,fileItems(findNote(el.dataset.id)))}
})
document.addEventListener('keydown',e=>{
  if(!state || e.isComposing || $('#modal').open)return
  const ctrl=e.ctrlKey||e.metaKey,k=e.key.toLowerCase(),p=active
  const run=fn=>{e.preventDefault();e.stopPropagation();safely(fn)}
  if(k==='escape'&&!$('#menu').hidden)return run(closeMenu)
  if(k==='f11'||(k==='escape'&&fullScreen&&(!p||$('#finder').hidden)&&!(!p&&$('#filter').value)))return run(()=>send('fullscreen'))
  if(k==='f9')return run(()=>configure({side:!settings.side}))
  if(ctrl&&k==='o')return run(pick)
  if(ctrl&&k==='n')return run(create)
  if(ctrl&&k==='f')return run(find)
  if(ctrl&&k===',')return run(prefs)
  if(ctrl&&k==='tab'&&pages.length)return run(()=>selectPage(pages[(pages.indexOf(p)+(e.shiftKey?-1:1)+pages.length)%pages.length]))
  if(!p) {
    if(k==='escape'&&$('#filter').value)return run(()=>{$('#filter').value='';renderHome()})
    if(k==='enter'&&e.target.matches('.row'))return run(()=>openNote(findNote(e.target.dataset.id)))
    return
  }
  if(ctrl&&k==='s'&&!e.shiftKey)return run(()=>save(p,true))
  if(ctrl&&k==='w')return run(()=>closePage(p))
  if(ctrl&&k==='e')return run(()=>mode(!p.reading))
  if(ctrl&&!e.altKey) {
    if(k==='+'||k==='=')return run(()=>zoomBy(10))
    if(k==='-'||k==='_')return run(()=>zoomBy(-10))
    if(k==='0')return run(()=>zoomBy(0))
  }
  if(!$('#finder').hidden) {
    if(k==='escape')return run(endFind)
    if(e.target!==$('#scope') && (e.target===$('#q')||k==='f3'||e.target.closest('#finder')||e.shiftKey||k.startsWith('page'))) {
      if(['arrowup','arrowdown','pageup','pagedown','enter','f3'].includes(k))
        return run(()=>p.next((k==='arrowup'||k==='pageup'||(['enter','f3'].includes(k)&&e.shiftKey)?-1:1)*((k.startsWith('page')||k.startsWith('arrow')&&e.shiftKey)?10:1)))
    }
  }
  if(!ctrl||p.reading||e.target.closest('input,select'))return
  const cmd=({'b':'bold','i':'italic','k':'link','`':'inline','s':'strike','>':'quote','。':'quote'})[k]||(/^[1-6]$/.test(k)?'h'+k:null)
  if(cmd)return run(()=>p.format(cmd))
},true)
$('#panes').addEventListener('wheel',e=>{
  if(!active||!e.ctrlKey||!e.deltaY||$('#modal').open)return
  e.preventDefault()
  e.stopPropagation()
  zoomBy(e.deltaY<0?10:-10)
},{passive:false,capture:true})
$('#filter').oninput=renderHome
$('#sort').onchange=e=>safely(()=>configure({sort:e.target.value}))
$('#q').oninput=()=>runSearch()
$('#scope').onchange=()=>{runSearch();$('#q').focus()}
$('#tabs').onwheel=e=>{if(e.deltaY){e.preventDefault();$('#tabs').scrollLeft+=e.deltaY}}
$('#tabs').onpointerdown=e=>{
  const tab=e.target.closest('.tab[data-id]')
  if(!tab||e.target.closest('button'))return
  if(e.button===1){e.preventDefault();safely(()=>closePage(findPage(tab.dataset.id)));return}
  if(e.button!==0)return
  dragging={uid:tab.dataset.id,x:e.clientX,y:e.clientY,started:false,tab}
  $('#tabs').setPointerCapture(e.pointerId)
}
$('#tabs').onpointermove=e=>{
  const d=dragging
  if(!d)return
  if(!d.started&&Math.hypot(e.clientX-d.x,e.clientY-d.y)>7) {
    d.started=true;d.tab.classList.add('dragging');send('drag',{uid:d.uid})
  }
  if(!d.started)return
  document.body.classList.toggle('detach',e.clientY>119)
  $$('.tab.target').forEach(t=>t.classList.remove('target'))
  const over=document.elementFromPoint(e.clientX,e.clientY)?.closest('.tab[data-id]')
  if(over&&over!==d.tab)over.classList.add('target')
}
$('#tabs').onpointerup=e=>{
  const d=dragging;dragging=null
  document.body.classList.remove('detach')
  if(!d)return
  suppressClickUntil=performance.now()+55
  if(!d.started){selectPage(findPage(d.uid));return}
  const over=document.elementFromPoint(e.clientX,e.clientY)?.closest('.tab[data-id]')
  if(over&&over.dataset.id!==d.uid) {
    const old=pages.indexOf(findPage(d.uid)),next=pages.indexOf(findPage(over.dataset.id))
    pages.splice(next,0,...pages.splice(old,1))
  }
  tabs()
}
$('#tabs').onpointercancel=()=>{dragging=null;document.body.classList.remove('detach');tabs()}
let resizing=false
$('#handle').onpointerdown=e=>{resizing=true;e.target.setPointerCapture(e.pointerId)}
$('#handle').onpointermove=e=>{
  if(!resizing)return
  document.documentElement.style.setProperty('--side',Math.max(192,Math.min(460,innerWidth*.42,e.clientX))+'px')
}
$('#handle').onpointerup=e=>{
  if(!resizing)return
  resizing=false;safely(()=>configure({width:Math.round($('aside').getBoundingClientRect().width)}))
}
window.addEventListener('blur',()=>{closeMenu();if(active){remember(active);if(active.dirty&&!active.view.composing)safely(()=>save(active))}})
bridge.addEventListener('message',({data:m})=>{
  if(m.id) {
    const entry=pending.get(m.id);if(!entry)return
    pending.delete(m.id)
    if(m.error)entry.reject(new Error(m.error));else entry.resolve(m.result)
    return
  }
  const d=m.data
  safely(async()=>{
    switch(m.kind) {
      case 'hello':registered=d.registered;isDetached=d.detached;fullScreenState(d.fullscreen);break
      case 'fullscreen':fullScreenState(d);break
      case 'state':update(d);break
      case 'error':fail(d);break
      case 'open':await open(d);break
      case 'adopt':await open(d,'adopt');break
      case 'focus':if(findPage(d))selectPage(findPage(d));break
      case 'disk':for(const uid of d)await diskChange(uid);break
      case 'drop':await transfer(findPage(d.uid),d.target);break
      case 'exit':await quit();break
    }
  })
})
icons();buildTools()
if(TESTING)window.probe={open,pick,selectPage,find,runSearch,mode,save,transfer,prefs,closePage,configure,remember,step:n=>active.next(n),get active(){return active},get pages(){return pages},get state(){return state}}
send('hello')



