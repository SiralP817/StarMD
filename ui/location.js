// markdown-it maps a block to a half-open, zero-based line range. CodeMirror uses
// one-based line numbers. A source line, unlike a heading title, is unambiguous.
const tracked=new Set(['heading_open','paragraph_open','tr_open','fence','code_block','math_block','callout_title_open','hr'])
export function mapBlocks(tokens,lines) {
  for(let i=0;i<tokens.length;i++) {
    const t=tokens[i]
    if(t.type==='table_open'&&t.map)t.attrSet('style','--rows:'+Math.max(1,t.map[1]-t.map[0]-1))
    let map=t.map
    if(t.type==='list_item_open'&&tokens[i+1]?.hidden)map=tokens[i+1].map
    else if(!tracked.has(t.type)||t.hidden)continue
    if(!map)continue
    const first=lines?.[map[0]]??map[0]+1,last=lines?.[map[1]-1]??map[1]
    t.attrSet('data-line',first===last?String(first):first+':'+last)
  }
}

export function lastBefore(list,value,key) {
  let lo=0,hi=list.length
  while(lo<hi) {
    const mid=(lo+hi)>>1
    if(key(list[mid])<=value)lo=mid+1
    else hi=mid
  }
  return lo-1
}
const byLine=b=>b.first
export function validAnchor(a,lines) {
  return !!a&&Number.isInteger(a.first)&&Number.isInteger(a.last)&&a.first>=1&&a.last>=a.first&&a.last<=lines
    &&Number.isFinite(a.gap)&&a.gap>=0&&a.gap<=64&&Number.isFinite(a.part)&&a.part>=0&&a.part<=1
}
const topOf=b=>b.el.getBoundingClientRect().top
function atLine(blocks,line) {
  const i=lastBefore(blocks,line,byLine)
  if(i<0)return blocks[0]
  // Empty lines between paragraphs have no rendered box. Follow the next visible block.
  return blocks[i].last<line&&blocks[i+1]?blocks[i+1]:blocks[i]
}
export function relative(first,last,y,height) {
  return {first,last,gap:Math.min(64,Math.max(0,y)),part:Math.min(1,Math.max(0,-y/Math.max(1,height)))}
}
function editorBox(view,first,last) {
  const doc=view.state.doc
  const start=view.lineBlockAt(doc.line(first).from)
  const end=last===first?start:view.lineBlockAt(doc.line(last).from)
  return {y:view.documentTop+start.top-view.scrollDOM.getBoundingClientRect().top,height:end.bottom-start.top}
}

// Only store source positions across mode changes. Never retain a detached preview node.
export class Location {
  constructor(page) {
    this.page=page
    this.blocks=[]
    const stop=()=>this.cancel()
    for(const name of ['wheel','pointerdown','keydown','touchstart'])
      page.el.addEventListener(name,stop,{capture:true,passive:true})
    page.reader.addEventListener('load',()=>{
      if(page.reading&&this.anchor&&!page.el.hidden)this.schedule(1)
    },true)
    page.article.addEventListener('toggle',()=>{this.visible=null},true)
  }
  index() {
    this.blocks=Array.from(this.page.article.querySelectorAll('[data-line]'),el=>{
      const [first,last=first]=el.dataset.line.split(':').map(Number)
      return {first,last,el:el.tagName==='CODE'?el.parentElement:el}
    })
    this.visible=null
  }
  clear() {this.blocks=[];this.visible=null}
  shown() {
    if(this.visible)return this.visible
    const p=this.page
    if(!p.folds.body.size&&!p.article.querySelector('details:not([open])'))return this.visible=this.blocks
    return this.visible=this.blocks.filter(({el})=>{
      if(el.closest('[hidden]'))return false
      return !(el.tagName==='SUMMARY'?el.parentElement.parentElement:el).closest('details:not([open])')
    })
  }
  cancel() {
    cancelAnimationFrame(this.frame)
    this.anchor=null
    this.heading=null
  }
  lineAtViewport(offset) {
    const blocks=this.shown()
    const top=this.page.reader.getBoundingClientRect().top+offset
    return blocks[lastBefore(blocks,top,topOf)]?.first
  }
  capture() {
    const p=this.page,el=p.scroller
    if(el.scrollTop<1)return {start:true}
    if(this.anchor&&Math.abs(el.scrollTop-this.placed)<1)return this.anchor
    if(this.heading) {
      const {line,index}=this.heading
      const h=p.reading?p.article.querySelector('[data-idx="'+index+'"]'):null
      const y=p.reading?(h?h.getBoundingClientRect().top-el.getBoundingClientRect().top:-1):editorBox(p.view,line,line).y
      if(y>=-1&&y<64)return relative(line,line,y,1)
    }
    const top=el.getBoundingClientRect().top
    if(!p.reading) {
      const v=p.view
      const block=v.lineBlockAtHeight(top-v.documentTop+1)
      let line=v.state.doc.lineAt(block.from).number
      const range=atLine(this.blocks,line)
      if(!range&&line<v.state.doc.lines&&!v.state.doc.line(line).length)line++
      const first=range?.first??line,last=range?.last??line
      const box=editorBox(v,first,last)
      return relative(first,last,box.y,box.height)
    }
    const blocks=this.shown()
    const i=lastBefore(blocks,top+1,topOf)
    let block=blocks[Math.max(0,i)]
    if(!block)return {ratio:p.position().ratio}
    let rect=block.el.getBoundingClientRect()
    if(rect.bottom<=top+1&&blocks[i+1]) {
      block=blocks[i+1]
      rect=block.el.getBoundingClientRect()
    }
    return relative(block.first,block.last,rect.top-top,rect.height)
  }
  align() {
    const a=this.anchor,p=this.page
    if(!a||p.el.hidden)return
    const el=p.scroller
    let y,height
    if(a.start)el.scrollTop=0
    else if(a.ratio!=null)el.scrollTop=a.ratio*Math.max(0,el.scrollHeight-el.clientHeight)
    else {
      if(p.reading) {
        const b=atLine(this.shown(),a.first)
        if(!b)return
        const r=b.el.getBoundingClientRect()
        y=r.top-el.getBoundingClientRect().top
        height=r.height
      } else {
        if(a.last>p.view.state.doc.lines)return
        const box=editorBox(p.view,a.first,a.last)
        y=box.y; height=box.height
      }
      const delta=y+height*a.part-a.gap
      if(Math.abs(delta)>.5)el.scrollTop+=delta
    }
    this.placed=el.scrollTop
  }
  schedule(n) {
    cancelAnimationFrame(this.frame)
    this.frame=requestAnimationFrame(()=>{
      this.align()
      if(n>1)this.schedule(n-1)
    })
  }
  place(anchor) {
    this.cancel()
    if(!anchor)return
    this.anchor=anchor
    this.align()
    // CodeMirror replaces estimated line heights as it measures a distant viewport.
    // Correct the residual before paint. User input always takes priority.
    this.schedule(this.page.reading?1:3)
  }
}
