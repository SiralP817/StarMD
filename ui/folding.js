import {MapMode,StateEffect,StateField} from '@codemirror/state'
import {Decoration,EditorView,WidgetType} from '@codemirror/view'
import {codeFolding,foldEffect,unfoldEffect,foldedRanges} from '@codemirror/language'
import {icon} from './icons.js'

const setMarkers=StateEffect.define()
const markers=StateField.define({
  create:()=>Decoration.none,
  update(value,tr) {
    for(const e of tr.effects)if(e.is(setMarkers))return e.value
    return value.map(tr.changes)
  },
  provide:field=>EditorView.decorations.from(field)
})

export const headingFolding=[markers,codeFolding({
  placeholderDOM(view,open) {
    const el=document.createElement('button')
    el.className='sectionMore'
    el.type='button'
    el.title='展开本节'
    el.setAttribute('aria-label',el.title)
    el.innerHTML=icon('more')
    el.onmousedown=e=>e.preventDefault()
    el.onclick=open
    return el
  }
})]

function setButton(button,collapsed) {
  button.setAttribute('aria-expanded',String(!collapsed))
  button.title=collapsed?'展开本节':'折叠本节'
  button.setAttribute('aria-label',button.title)
}

class SectionButton extends WidgetType {
  constructor(folds,index,collapsed) {
    super()
    this.folds=folds
    this.index=index
    this.collapsed=collapsed
  }
  eq(other){return this.index===other.index&&this.collapsed===other.collapsed}
  toDOM() {
    const slot=document.createElement('span'),button=document.createElement('button')
    slot.className='sectionSlot'
    button.type='button'
    button.className='foldButton'
    button.dataset.section=this.index
    button.innerHTML=icon('right')
    setButton(button,this.collapsed)
    button.onmousedown=e=>e.preventDefault()
    button.onclick=e=>{e.stopPropagation();this.folds.toggle(this.index)}
    slot.append(button)
    return slot
  }
}

// Each open note owns two independent states. The reader always uses the editor's folds.
export class HeadingFolds {
  constructor(page) {
    this.page=page
    this.body=new Map()
    this.independent=new Set()
    this.refresh()
  }
  get headings(){return this.page.structure.headings}
  get outline(){return this.page.events.syncFolds?this.body:this.independent}
  update(u) {
    if(u.docChanged) {
      const mapped=new Set()
      for(const end of this.independent) {
        const pos=u.changes.mapPos(end,1,MapMode.TrackBefore)
        if(pos!=null)mapped.add(pos)
      }
      this.independent=mapped
    }
    if(foldedRanges(u.startState)===foldedRanges(u.state))return
    this.body.clear()
    foldedRanges(u.state).between(0,u.state.doc.length,(from,to)=>{this.body.set(from,to)})
    if(u.docChanged)return // The normal edit debounce will recheck the section boundaries.
    this.paintReader()
    if(this.pending)return
    this.pending=true
    queueMicrotask(()=>{
      this.pending=false
      if(this.page.view.destroyed)return
      this.refresh()
      this.page.events.foldsChanged(this.page)
    })
  }
  refresh() {
    const {view}=this.page,buttons=[],effects=[]
    const sections=new Map()
    for(const [i,h] of this.headings.entries()) {
      if(h.until<=h.end)continue
      sections.set(h.end,h.until)
      const widget=new SectionButton(this,i,this.body.has(h.end))
      buttons.push(Decoration.widget({widget,side:-1}).range(view.state.doc.lineAt(h.start).from))
    }
    // Discard stale folds after changes such as deleting a # or splitting a heading.
    for(const [from,to] of this.body)if(sections.get(from)!==to)effects.push(unfoldEffect.of({from,to}))
    for(const end of this.independent)if(!sections.has(end))this.independent.delete(end)
    effects.push(setMarkers.of(Decoration.set(buttons)))
    view.dispatch({effects})
  }
  toggle(i,outline=false) {
    const h=this.headings[i]
    if(!h||h.until<=h.end)return
    if(outline&&!this.page.events.syncFolds) {
      if(!this.independent.delete(h.end))this.independent.add(h.end)
      this.page.events.foldsChanged(this.page)
      return
    }
    const {view,sel}=this.page,from=h.end,to=h.until
    const closed=this.body.has(from)
    const spec={effects:closed?unfoldEffect.of({from,to:this.body.get(from)}):foldEffect.of({from,to})}
    if(!closed&&sel.to>from&&sel.from<=to)spec.selection={anchor:from}
    view.dispatch(spec)
  }
  // Expand only the enclosing sections of a navigation or search target.
  reveal(target) {
    const effects=[]
    if(typeof target==='number') {
      for(const [from,to] of this.body)if(from<target&&target<=to)effects.push(unfoldEffect.of({from,to}))
    } else {
      for(let el=target;el&&el!==this.page.article;el=el.parentElement) {
        if(el.tagName==='DETAILS'&&el.classList.contains('callout'))el.open=true
        for(const from of this.blocks?.get(el)||[]) {
          if(this.body.has(from))effects.push(unfoldEffect.of({from,to:this.body.get(from)}))
        }
      }
    }
    if(effects.length)this.page.view.dispatch({effects})
  }
  mountReader() {
    this.blocks=new Map()
    this.readerButtons=new Map()
    for(const el of this.page.article.querySelectorAll('[data-idx]')) {
      const i=+el.dataset.idx,h=this.headings[i]
      if(!h||h.until<=h.end)continue
      const slot=new SectionButton(this,i,this.body.has(h.end)).toDOM()
      el.prepend(slot)
      this.readerButtons.set(h.end,slot.firstChild)
    }
    this.paintReader()
  }
  unmountReader(){this.blocks=this.readerButtons=null}
  paintReader() {
    if(!this.blocks)return
    this.page.location.visible=null
    for(const el of this.blocks.keys())el.hidden=false
    this.blocks.clear()
    // Only folded sections need a reverse lookup for search and navigation.
    for(const [end,button] of this.readerButtons) {
      const closed=this.body.has(end)
      if(button.getAttribute('aria-expanded')===String(closed))setButton(button,closed)
      if(!closed)continue
      const heading=button.parentElement.parentElement,level=+heading.tagName[1]
      for(let el=heading.nextElementSibling;el;el=el.nextElementSibling) {
        if(el.hasAttribute('data-idx')&&+el.tagName[1]<=level)break
        if(!this.blocks.has(el))this.blocks.set(el,[])
        this.blocks.get(el).push(end)
        el.hidden=true
      }
    }
  }
}
