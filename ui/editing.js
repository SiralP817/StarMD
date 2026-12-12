import {MapMode,StateEffect,StateField} from '@codemirror/state'
import {Decoration,EditorView,ViewPlugin,keymap} from '@codemirror/view'
import {isolateHistory} from '@codemirror/commands'

const pairs=new Map(['“”','‘’','《》','〈〉','「」','『』','（）','【】','〔〕','［］','｛｝','〖〗','〘〙','〚〛'].map(pair=>[...pair]))
const addPair=StateEffect.define()
const faint=Decoration.mark({class:'pending-close'})

// Both characters are real document text. Only the unconfirmed right side is dimmed.
const pending=StateField.define({
  create:()=>[],
  update(list,tr) {
    if(!tr.docChanged&&!tr.selection)return list
    const next=[],sel=tr.newSelection.main
    for(const pair of list) {
      const left=tr.changes.mapPos(pair.left,1,MapMode.TrackAfter)
      const right=tr.changes.mapPos(pair.right,1,MapMode.TrackAfter)
      if(left!=null&&right!=null&&left<sel.from&&sel.to<=right)next.push({left,right})
    }
    for(const effect of tr.effects)if(effect.is(addPair))next.push(effect.value)
    return next
  },
  provide:field=>EditorView.decorations.from(field,list=>
    Decoration.set(list.map(({right})=>faint.range(right,right+1)),true))
})

function pendingAt(state,pos) {
  return state.field(pending).find(pair=>pair.right===pos)
}

// IME commits have already inserted their character. Never rewrite the pre-edit string.
export function pairInput(state,text,committed=false) {
  if(state.readOnly||text.length!==1)return null
  const {from,to,empty}=state.selection.main
  const close=pairs.get(text)
  if(close) {
    const left=from-(committed?1:0),right=left+1
    return {
      changes:{from,to,insert:committed?close:text+close},selection:{anchor:right},
      effects:addPair.of({left,right}),userEvent:committed?'input.type.compose':'input.type',scrollIntoView:true
    }
  }
  if(!empty||!pendingAt(state,from)||state.sliceDoc(from,from+1)!==text)return null
  return {
    changes:committed?{from:from-1,to:from}:undefined,
    selection:{anchor:from+(committed?0:1)},userEvent:committed?'input.type.compose':'select',scrollIntoView:true
  }
}

function deleteEmptyPair({state,dispatch}) {
  const {empty,head}=state.selection.main
  if(state.readOnly||!empty||pendingAt(state,head)?.left!==head-1)return false
  dispatch(state.update({changes:{from:head-1,to:head+1},userEvent:'delete.backward',scrollIntoView:true}))
  return true
}

const composition=ViewPlugin.fromClass(class {
  start=null
},{
  eventHandlers:{
    compositionstart(_,view){this.start=view.state.selection.main.from},
    compositionend(e,view) {
      const start=this.start
      this.start=null
      if(start==null||e.data?.length!==1)return
      // WebView2 may flush the final DOM edit just after compositionend.
      queueMicrotask(()=>{
        if(view.destroyed||view.compositionStarted)return
        const {state}=view,sel=state.selection.main
        if(!sel.empty||sel.head!==start+1||state.sliceDoc(start,sel.head)!==e.data)return
        const spec=pairInput(state,e.data,true)
        if(spec)view.dispatch(spec)
      })
    }
  }
})

export const chinesePairs=[
  pending,composition,
  EditorView.inputHandler.of((view,from,to,text,insert)=>{
    const {state}=view,sel=state.selection.main
    if(text.length!==1||from!==sel.from||to!==sel.to||view.compositionStarted)return false
    const spec=pairInput(state,text)
    if(!spec||insert().isUserEvent('input.type.compose'))return false
    view.dispatch(spec)
    return true
  }),
  keymap.of([{key:'Backspace',run:deleteEmptyPair}])
]

export function moveText(state,target) {
  const {from,to}=state.selection.main
  if(state.readOnly||from===to||target==null||target<0||target>state.doc.length||
     (target>=from&&target<=to))return null
  const changes=state.changes([{from,to},{from:target,insert:state.doc.slice(from,to)}])
  return {
    changes,selection:{anchor:changes.mapPos(target,-1),head:changes.mapPos(target,1)},
    userEvent:'move.drop',annotations:isolateHistory.of('full'),scrollIntoView:true
  }
}

// Keep the move inside the current editor without relying on WebView2 external drops.
class SelectionDrag {
  constructor(view){this.view=view}
  begin(e) {
    const view=this.view,{state}=view
    if(e.button!==0||e.detail!==1||e.shiftKey||e.ctrlKey||e.metaKey||e.altKey||
       state.readOnly||state.selection.main.empty||view.compositionStarted)return false
    const sel=window.getSelection()
    if(!sel?.rangeCount||!view.contentDOM.contains(sel.anchorNode))return false
    const rects=sel.getRangeAt(0).getClientRects()
    if(!Array.from(rects).some(r=>e.clientX>=r.left&&e.clientX<=r.right&&e.clientY>=r.top&&e.clientY<=r.bottom))return false
    this.cancel()
    this.start=e
    this.controller=new AbortController()
    const opts={capture:true,signal:this.controller.signal}
    window.addEventListener('mousemove',event=>this.move(event),opts)
    window.addEventListener('mouseup',event=>this.finish(event),opts)
    window.addEventListener('blur',()=>this.cancel(),{signal:opts.signal})
    window.addEventListener('keydown',event=>{
      if(event.key==='Escape'){event.preventDefault();event.stopPropagation()}
      this.cancel()
    },opts)
    return true
  }
  target() {
    const {clientX:x,clientY:y}=this.pointer
    const scroller=this.view.scrollDOM,box=scroller.getBoundingClientRect()
    if(x<box.left||x>=box.left+scroller.clientWidth||y<box.top||y>=box.bottom)return null
    return this.view.posAtCoords({x,y},false)
  }
  move(e) {
    if(!(e.buttons&1))return this.cancel()
    if(!this.caret) {
      if(Math.hypot(e.clientX-this.start.clientX,e.clientY-this.start.clientY)<4)return
      this.view.dom.classList.add('moving-text')
      this.caret=document.createElement('div')
      this.caret.className='text-drop-caret'
      document.body.append(this.caret)
    }
    this.pointer=e
    this.draw()
  }
  draw() {
    cancelAnimationFrame(this.frame)
    const pos=this.target(),{from,to}=this.view.state.selection.main
    const rect=pos==null||pos>=from&&pos<=to?null:this.view.coordsAtPos(pos)
    this.caret.hidden=!rect
    if(rect)Object.assign(this.caret.style,{left:rect.left+'px',top:rect.top+'px',height:(rect.bottom-rect.top)+'px'})
    if(pos==null)return
    const el=this.view.scrollDOM,{top,bottom}=el.getBoundingClientRect(),y=this.pointer.clientY
    const dy=Math.min(0,y-top-26)+Math.max(0,y-bottom+26)
    if(dy&&(dy<0?el.scrollTop>0:el.scrollTop+el.clientHeight<el.scrollHeight-1))
      this.frame=requestAnimationFrame(()=>{el.scrollTop+=dy*.6;this.draw()})
  }
  finish(e) {
    this.pointer=e
    const view=this.view,target=this.target()
    const spec=this.caret?moveText(view.state,target):target==null?null:{selection:{anchor:target},userEvent:'select.pointer'}
    this.cancel()
    if(spec){view.focus();view.dispatch(spec)}
  }
  cancel() {
    if(!this.controller)return
    this.controller.abort()
    cancelAnimationFrame(this.frame)
    this.caret?.remove()
    this.view.dom.classList.remove('moving-text')
    this.caret=this.controller=this.pointer=this.start=null
  }
  update(u){if(u.docChanged||u.selectionSet||!u.view.hasFocus)this.cancel()}
  destroy(){this.cancel()}
}

export const moveSelection=ViewPlugin.fromClass(SelectionDrag,{
  eventHandlers:{mousedown(e){return this.begin(e)}}
})
