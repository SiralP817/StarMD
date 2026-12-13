import {EditorState,StateEffect,StateField} from '@codemirror/state'
import {EditorView,Decoration,keymap,placeholder} from '@codemirror/view'
import {history,defaultKeymap,historyKeymap,indentWithTab,undo,redo} from '@codemirror/commands'
import {HighlightStyle,syntaxHighlighting} from '@codemirror/language'
import {tags as t} from '@lezer/highlight'
import {markdown,markdownLanguage} from '@codemirror/lang-markdown'
import MarkdownIt from 'markdown-it'
import {matches,literal,structure,transform,step,esc,emptyAnchor} from './model.js'
import {chinesePairs,moveSelection} from './editing.js'
import {headingFolding,HeadingFolds} from './folding.js'
import {readerSyntax} from './reader-syntax.js'
import {icons} from './icons.js'

const markHits=StateEffect.define()
const markNotes=StateEffect.define()
const noteStyles=StateField.define({
  create:()=>Decoration.none,
  update(set,tr) {
    for(const e of tr.effects)if(e.is(markNotes))return e.value
    return set.map(tr.changes)
  },
  provide:f=>EditorView.decorations.from(f)
})
function noteDecorations(doc,styles) {
  const ranges=[]
  for(const {from,to,kind} of styles) {
    if(kind==='callout'||kind==='mathBlock') {
      const first=doc.lineAt(from).number,last=doc.lineAt(to).number
      for(let n=first;n<=last;n++) {
        const cls='md-'+kind+(n===first?' note-first':'')+(n===last?' note-last':'')
        ranges.push(Decoration.line({class:cls}).range(doc.line(n).from))
      }
    } else if(to>from)ranges.push(Decoration.mark({class:'md-'+kind}).range(from,to))
  }
  return Decoration.set(ranges,true)
}
const finder=StateField.define({
  create(){return Decoration.none},
  update(value,tr){
    for(const e of tr.effects)if(e.is(markHits))return e.value
    return tr.docChanged?Decoration.none:value
  },
  provide:f=>EditorView.decorations.from(f)
})
const syntax=HighlightStyle.define([
  ...Array.from({length:6},(_,i)=>({tag:t['heading'+(i+1)],class:'hn h'+(i+1)})),
  {tag:[t.processingInstruction,t.contentSeparator,t.meta],class:'md-marker'},
  {tag:t.strong,class:'md-strong'},{tag:t.emphasis,class:'md-em'},
  {tag:t.strikethrough,class:'md-del'},{tag:[t.url,t.link],class:'md-url'},
  {tag:t.monospace,class:'md-code'},{tag:t.quote,class:'md-quote'}
])
const md=new MarkdownIt({html:false,breaks:false,linkify:true,typographer:false}).use(readerSyntax)
// Recognise only empty anchor tags. Never give note HTML an id in the application DOM.
const anchorAt=new RegExp(emptyAnchor.source,'iy')
md.inline.ruler.before('html_inline','md_anchor',(state,silent)=>{
  if(state.src[state.pos]!=='<')return false
  anchorAt.lastIndex=state.pos
  const match=anchorAt.exec(state.src)
  if(!match||anchorAt.lastIndex>state.posMax)return false
  if(!silent)state.push('md_anchor','span',0).content=match[2]
  state.pos=anchorAt.lastIndex
  return true
})
md.renderer.rules.md_anchor=(tokens,i)=>'<span data-md-anchor="'+esc(tokens[i].content)+'"></span>'
md.renderer.rules.image=(tokens,i,opts,env)=>{
  const token=tokens[i],src=token.attrGet('src')||''
  const alt=esc(token.content||'图片')
  if(/^(?:[a-z]+:|[\\/])/i.test(src))return '〔'+alt+'〕'
  let p
  try {p=encodeURIComponent(decodeURIComponent(src))}catch{return alt}
  const {width,height}=token.meta||{}
  const dimensions=(width?' width="'+width+'"':'')+(height?' height="'+height+'" style="aspect-ratio:'+width+'/'+height+'"':'')
  return `<span class="imageBox"><img src="/img/${env.uid}/${p}" alt="${alt}"${dimensions} loading="lazy"></span>`
}
const inline=md.renderer.rules.text
md.renderer.rules.text=(tokens,i,o,e,r)=>{
  const body=inline(tokens,i,o,e,r)
  return i===0?body.replace(/^\[([ xX])\] /,(_,c)=>'<span class="check">'+(c===' '?'☐':'☑')+'</span>'):body
}
export function render(text,uid) {
  const env={uid},tokens=md.parse(text,env)
  let n=0
  for(const token of tokens)if(token.type==='heading_open')token.attrSet('data-idx',String(n++))
  return md.renderer.render(tokens,md.options,env)
}
function readerMatches(root,q,scope) {
  if(!q)return []
  const re=literal(q)
  const sel=scope==='em'?'strong,em':scope==='heading'?'h1,h2,h3,h4,h5,h6':scope==='text'?null:scope
  const walk=document.createTreeWalker(root,NodeFilter.SHOW_TEXT)
  const groups=new Map()
  for(let node=walk.nextNode();node;node=walk.nextNode()) {
    if(node.parentElement.closest('.katex-mathml'))continue
    const container=node.parentElement.closest(sel||'p,li,th,td,h1,h2,h3,h4,h5,h6,pre,blockquote,.callout-title,.math-display,.math-source')
    if(!container)continue
    if(!groups.has(container))groups.set(container,{text:'',nodes:[]})
    const g=groups.get(container);g.nodes.push({node,start:g.text.length});g.text+=node.data
  }
  const list=[]
  for(const {text,nodes} of groups.values()) {
    let idx=0
    for(const m of text.matchAll(re)) {
      const r=new Range(),to=m.index+m[0].length
      while(idx+1<nodes.length&&nodes[idx+1].start<=m.index)idx++
      r.setStart(nodes[idx].node,m.index-nodes[idx].start)
      while(idx+1<nodes.length&&nodes[idx+1].start<to)idx++
      r.setEnd(nodes[idx].node,to-nodes[idx].start)
      list.push(r)
    }
  }
  list.sort((a,b)=>a.compareBoundaryPoints(Range.START_TO_START,b))
  return list
}
export class Page {
  constructor(data,events) {
    this.events=events
    this.uid=data.note.uid
    this.note=data.note
    this.hash=data.hash
    this.encoding=data.encoding
    this.eol=data.eol
    this.version=0; this.saved=0;this.error='';this.external=false;this.saving=null
    this.hits=[];this.at=-1;this.searchText='';this.scope='text'
    this.reading=this.note.reading
    this.el=document.createElement('div');this.el.className='pane';this.el.hidden=true
    this.el.innerHTML='<div class="editor"></div><div class="reader" tabindex="0"><article></article></div>'
    document.querySelector('#panes').append(this.el)
    this.reader=this.el.lastChild;this.article=this.reader.firstChild
    const state=EditorState.create({doc:data.text,selection:{anchor:Math.min(data.text.length,Math.max(0,this.note.cursor))},extensions:[
      history(),markdown({base:markdownLanguage}),syntaxHighlighting(syntax),chinesePairs,moveSelection,
      keymap.of([...defaultKeymap,...historyKeymap,indentWithTab]),
      placeholder('开始写作…'),EditorView.lineWrapping,finder,headingFolding,noteStyles,
      EditorView.contentAttributes.of({spellcheck:'false','aria-label':'Markdown 正文'}),
      EditorView.updateListener.of(u=>{
        if(u.docChanged) {this.version++;this.tree=null;this.events.edited(this)}
        this.folds?.update(u)
        if(u.docChanged||u.selectionSet)this.events.moved(this)
      })
    ]})
    this.view=new EditorView({state,parent:this.el.firstChild})
    this.folds=new HeadingFolds(this)
    this.refreshStyles()
    for(const el of [this.reader,this.view.scrollDOM])el.addEventListener('scroll',()=>this.events.moved(this),{passive:true})
    this.reader.addEventListener('click',e=>{
      const a=e.target.closest('a');if(!a)return
      e.preventDefault();this.events.link(this,a.getAttribute('href'),a.hasAttribute('data-wiki'))
    })
    this.el.addEventListener('contextmenu',e=>{e.preventDefault();this.events.context(this,e)})
    this.setMode(this.reading,true)
    this.restore={scroll:this.note.scroll,ratio:this.note.ratio}
  }
  get text(){return this.view.state.doc.toString()}
  get structure(){return this.tree??=structure(this.text)}
  refreshStyles() {
    const {styles}=this.structure
    if(styles.length||this.view.state.field(noteStyles).size)
      this.view.dispatch({effects:markNotes.of(noteDecorations(this.view.state.doc,styles))})
  }
  get dirty(){return this.version!==this.saved}
  get scroller(){return this.reading?this.reader:this.view.scrollDOM}
  get selection(){return this.reading?window.getSelection()?.toString()||'':this.view.state.sliceDoc(this.sel.from,this.sel.to)}
  get sel(){return this.view.state.selection.main}
  position() {
    const el=this.scroller, max=el.scrollHeight-el.clientHeight
    const scroll=this.restore?.scroll??el.scrollTop
    return {uid:this.uid,cursor:this.sel.head,reading:this.reading,scroll,ratio:this.restore?.ratio??(max>0?scroll/max:0)}
  }
  focus(){if(this.reading)this.reader.focus({preventScroll:true});else this.view.focus()}
  show(on) {
    if(!on && !this.el.hidden)this.restore=this.position()
    this.el.hidden=!on
    if(on) {
      this.view.requestMeasure()
      requestAnimationFrame(()=>requestAnimationFrame(()=>{
        if(this.el.hidden || !this.restore)return
        const el=this.scroller
        el.scrollTop=Math.min(this.restore.scroll,el.scrollHeight-el.clientHeight)
        this.restore=null
      }))
    }
  }
  setMode(reading,init=false) {
    if(!init && reading===this.reading)return
    const pos=init?null:this.position()
    this.reading=reading
    this.reader.hidden=!reading
    this.el.firstChild.hidden=reading
    if(reading) {
      this.article.innerHTML=render(this.text,this.uid)
      icons(this.article)
      this.folds.mountReader()
    } else {
      this.folds.unmountReader()
      this.view.requestMeasure()
      this.article.textContent=''
    }
    if(!init) {
      this.restore=null
      requestAnimationFrame(()=>{
        const el=this.scroller
        el.scrollTop=pos.ratio*Math.max(0,el.scrollHeight-el.clientHeight)
        this.events.moved(this)
      })
      this.focus()
    }
  }
  jumpHeading(i) {
    const h=this.structure.headings[i]
    if(!h)return
    this.folds.reveal(h.start)
    if(this.reading) {
      const target=this.article.querySelector('[data-idx="'+i+'"]')
      this.folds.reveal(target)
      target?.scrollIntoView({block:'start'})
    } else this.view.dispatch({selection:{anchor:h.start},effects:EditorView.scrollIntoView(h.start,{y:'start',yMargin:30})})
    this.focus()
  }
  jumpFragment(fragment) {
    const anchor=Array.from(this.article.querySelectorAll('[data-md-anchor]')).find(el=>el.dataset.mdAnchor===fragment)
    if(anchor) {
      this.folds.reveal(anchor)
      anchor.scrollIntoView({block:'start'})
      this.focus()
      return
    }
    const title=fragment.toLowerCase()
    let i=this.structure.headings.findIndex(h=>h.title.toLowerCase()===title)
    if(i<0)i=this.structure.headings.findIndex(h=>h.title.toLowerCase()===title.replaceAll('-',' '))
    if(i>=0)this.jumpHeading(i)
  }
  format(id) {
    if(this.reading)return
    if(id==='undo'||id==='redo'){(id==='undo'?undo:redo)(this.view);this.focus();return}
    const {from,to}=this.sel
    const op=transform(this.text,from,to,id)
    this.view.dispatch({changes:{from:op.from,to:op.to,insert:op.insert},selection:{anchor:op.a,head:op.b},scrollIntoView:true,userEvent:'input'})
    this.focus()
  }
  replace(s) {
    if(this.reading)return
    this.view.dispatch(this.view.state.replaceSelection(s),{scrollIntoView:true,userEvent:'input.paste'})
    this.focus()
  }
  search(q,scope,scroll=true,keep=false) {
    this.searchText=q;this.scope=scope
    this.hits=!q?[]:this.reading?readerMatches(this.article,q,scope):matches(this.text,q,scope,this.structure)
    this.at=this.hits.length?(keep?Math.min(Math.max(this.at,0),this.hits.length-1):0):-1
    this.paint(scroll)
  }
  next(d){this.at=step(this.at,d,this.hits.length);this.paint(true)}
  paint(scroll) {
    const current=this.hits[this.at]
    if(scroll&&current)this.folds.reveal(this.reading?current.startContainer:current.from)
    CSS.highlights.clear()
    if(this.reading) {
      const all=new Highlight()
      for(const r of this.hits)all.add(r)
      CSS.highlights.set('hits',all)
      if(current) {
        const h=new Highlight(current);h.priority=2;CSS.highlights.set('chosen',h)
        if(scroll) {
          const box=current.getBoundingClientRect(),port=this.reader.getBoundingClientRect()
          this.reader.scrollTop+=box.top-port.top-port.height*.4
        }
      }
    } else {
      const set=Decoration.set(this.hits.map((h,i)=>Decoration.mark({class:i===this.at?'found currentHit':'found'}).range(h.from,h.to)),true)
      const effects=[markHits.of(set)]
      if(scroll && current)effects.push(EditorView.scrollIntoView(current.from,{y:'center'}))
      this.view.dispatch({effects})
    }
    document.querySelector('#matches').textContent=this.searchText?`${this.at+1} / ${this.hits.length}`:''
  }
  dispose(){clearTimeout(this.posTimer);clearTimeout(this.editTimer);this.view.destroy();this.el.remove()}
}
