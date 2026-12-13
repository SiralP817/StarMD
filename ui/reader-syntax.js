import katex from 'katex'
import {callout,doubleEquals,mathAt,wikiAt,sourceRegions,projectSource} from './notation.js'

function mathBlock(state,start,end,silent) {
  if(state.sCount[start]-state.blkIndent>=4||state.src[state.bMarks[start]+state.tShift[start]]!=='$')return false
  const line=n=>state.src.slice(state.bMarks[n]+state.tShift[n],state.eMarks[n]).trimEnd()
  const first=line(start)
  let last=start,body,fence=first
  if(first==='$'||first==='$$') {
    for(last++;last<end;last++) {
      if(!state.isEmpty(last)&&state.sCount[last]<state.blkIndent)return false
      const s=line(last)
      if(s===fence)break
      if(/^(?:~~~|```)/.test(s))return false
    }
    if(last===end)return false
    body=state.getLines(start+1,last,state.blkIndent,false)
  } else {
    const span=mathAt(first,0)
    if(!span?.display||span.end!==first.length)return false
    body=span.body
    fence='$$'
  }
  if(silent)return true
  const t=state.push('math_block','div',0)
  t.map=[start,last+1]
  t.markup=fence
  t.content=body
  t.block=true
  state.line=last+1
  return true
}

function renderMath(tokens,i,options,env,renderer) {
  const t=tokens[i],display=t.block||t.meta?.display,tag=t.block?'div':'span'
  const attrs=renderer.renderAttrs(t)
  const source=t.content.trim()
  if(!source)return ''
  try {
    const html=katex.renderToString(source,{displayMode:!!display,trust:false,throwOnError:true,
      strict:'ignore',maxSize:40,maxExpand:1000})
    return '<'+tag+attrs+' class="'+(display?'math-display':'math-inline')+'">'+html+'</'+tag+'>'
  } catch {
    const sep=t.block?'\n':''
    return '<'+tag+attrs+' class="math-source">'+escapeText(t.markup+sep+t.content+sep+t.markup)+'</'+tag+'>'
  }
}
function escapeText(s) {
  return s.replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;')
}

function inlineNotation(state,silent) {
  const {src,pos,posMax}=state
  if(src[pos]==='$') {
    const math=mathAt(src,pos,posMax)
    if(!math)return false
    if(!silent) {
      const t=state.push('math_inline','span',0)
      t.markup=math.display?'$$':'$'
      t.content=math.body
      t.meta={display:math.display}
    }
    state.pos=math.end
    return true
  }
  if(doubleEquals(src,pos,posMax)) {
    if(silent)return false
    state.push('text','',0).content='=='
    state.delimiters.push({marker:61,length:0,token:state.tokens.length-1,end:-1,open:true,close:true})
    state.pos+=2
    return true
  }
  const wiki=wikiAt(src,pos,posMax)
  if(!wiki) {
    // Unsupported embeds remain literal, without a second pass as links.
    if(!src.startsWith('![[',pos)&&!src.startsWith('[[',pos))return false
    const raw=/^!?\[\[[^\[\]\n]*\]\]/.exec(src.slice(pos,posMax))
    if(!raw)return false
    if(!silent)state.push('note_literal','',0).content=raw[0]
    state.pos+=raw[0].length
    return true
  }
  if(state.linkLevel&&!wiki.embed)return false
  if(!silent) {
    if(wiki.embed) {
      const image=state.push('image','img',0)
      image.attrSet('src',encodeURIComponent(wiki.path))
      image.content=wiki.label
      image.children=[]
      image.meta=wiki
    } else {
      const link=state.push('link_open','a',1)
      let path=wiki.path
      if(path&&!/\.md$/i.test(path))path+='.md'
      const fragment=wiki.fragment?'#'+encodeURIComponent(wiki.fragment):''
      link.attrSet('href',path.split('/').map(encodeURIComponent).join('/')+fragment)
      link.attrSet('data-wiki','')
      state.push('text','',0).content=wiki.label
      state.push('link_close','a',-1)
    }
  }
  state.pos=wiki.end
  return true
}

// Use Markdown's own balanced delimiters so nested emphasis, links and escapes survive.
function highlights(state) {
  function convert(delimiters) {
    for(const d of delimiters) {
      if(d.marker!==61||d.end<0)continue
      const a=d.token,b=delimiters[d.end].token
      if(b<=a+1||b===a+2&&state.tokens[a+1].type==='text'&&!state.tokens[a+1].content.trim())continue
      for(const i of [a,b]) {
        Object.assign(state.tokens[i],{type:i===a?'mark_open':'mark_close',tag:'mark',nesting:i===a?1:-1,content:'',markup:'=='})
      }
      const first=state.tokens[a+1],last=state.tokens[b-1]
      if(first.type==='text')first.content=first.content.trimStart()
      if(last.type==='text')last.content=last.content.trimEnd()
    }
  }
  convert(state.delimiters)
  for(const meta of state.tokens_meta)if(meta?.delimiters)convert(meta.delimiters)
}

function calloutBlocks(state) {
  const src=state.tokens,out=[],quotes=[]
  const make=(type,tag,nesting)=>new state.Token(type,tag,nesting)
  for(let i=0;i<src.length;i++) {
    const first=src[i],quoted=first.type==='blockquote_open'
    if(first.type==='blockquote_close') {
      const tag=quotes.pop()
      if(tag)first.tag=tag
      out.push(first)
      continue
    }
    if(quoted)quotes.push(null)
    const p=quoted?i+1:i
    if((!quoted&&first.level!==0)||src[p]?.type!=='paragraph_open'||src[p+1]?.type!=='inline'||
       src[p+2]?.type!=='paragraph_close'||first.map[0]!==src[p].map[0]) {
      out.push(first)
      continue
    }
    const inline=src[p+1],info=callout(inline.content,quoted)
    if(!info){out.push(first);continue}
    const newline=inline.content.indexOf('\n')
    const title=inline.content.slice(info.size,newline<0?undefined:newline).trim()||info.label
    const body=newline<0?'':inline.content.slice(newline+1)
    const tag=info.fold?'details':'section',head=info.fold?'summary':'div'
    const open=make('callout_open',tag,1)
    open.attrSet('class','callout')
    open.attrSet('data-callout',info.type)
    if(info.fold==='+')open.attrSet('open','')
    const top=make('callout_title_open',head,1)
    top.map=[first.map[0],first.map[0]+1]
    top.attrSet('class','callout-title')
    const glyph=make('callout_icon','span',0)
    glyph.meta=info.icon
    const name=make('inline','',0)
    name.content=title
    name.children=[]
    out.push(open,top,glyph,make('callout_text_open','span',1),name,make('callout_text_close','span',-1),make('callout_title_close',head,-1))
    if(body) {
      src[p].map=[src[p].map[0]+1,src[p].map[1]]
      inline.content=body
      out.push(src[p],inline,src[p+2])
    }
    if(quoted)quotes[quotes.length-1]=tag
    else out.push(make('callout_close',tag,-1))
    i=p+2
  }
  state.tokens=out
}

export function readerSyntax(md) {
  md.core.ruler.before('block','note_comments',state=>{
    if(!state.src.includes('%%'))return
    const source=state.src
    const {text,position}=projectSource(source,sourceRegions(source),true)
    state.src=text
    if(state.env.doc&&text.length!==source.length) {
      // markdown-it numbers lines after comment removal. Keep the original CodeMirror lines.
      const lines=[]
      for(let i=0;i<=text.length;) {
        lines.push(state.env.doc.lineAt(position(i)).number)
        const next=text.indexOf('\n',i)
        if(next<0)break
        i=next+1
      }
      state.env.lines=lines
    }
  })
  md.block.ruler.before('fence','math_block',mathBlock,{alt:['paragraph','reference','blockquote','list']})
  md.inline.ruler.before('link','note_syntax',inlineNotation)
  md.inline.ruler2.before('fragments_join','note_highlights',highlights)
  md.core.ruler.before('inline','note_callouts',calloutBlocks)
  md.renderer.rules.note_literal=(tokens,i)=>escapeText(tokens[i].content)
  md.renderer.rules.callout_icon=(tokens,i)=>'<span class="callout-icon" aria-hidden="true" data-i="'+tokens[i].meta+'"></span>'
  md.renderer.rules.math_block=md.renderer.rules.math_inline=renderMath
}
