import {parser,GFM} from '@lezer/markdown'

// Shared recognition for the Markdown source, outline and reading view.
const labels=[
  ['note notes','笔记','note'],['tip tips hint','提示','tip'],['important','重要','tip'],
  ['abstract summary tldr','摘要','summary'],['info','信息','info'],['todo','待办','task'],
  ['success check done','成功','success'],['question help faq','问题','question'],
  ['warning caution attention','注意','alert'],['failure fail missing','失败','failure'],
  ['danger error','危险','alert'],['bug','缺陷','bug'],['example','示例','example'],['quote cite','引用','cite']
]
const types=new Map()
for(const [names,label,icon] of labels)for(const name of names.split(' '))types.set(name,{label,icon})

export function callout(text,quoted) {
  const match=/^\[!([\p{L}\p{N}_-]+)\]([+-]?)(?!\(|:)[ \t]*/u.exec(text)
  if(!match)return null
  const type=match[1].toLowerCase()
  if(!quoted&&!types.has(type))return null
  return {type,fold:match[2],size:match[0].trimEnd().length,...(types.get(type)||{label:match[1],icon:'note'})}
}

const wikiPattern=/(!?)\[\[([^\[\]\r\n|]+?)(?:\\?\|([^\[\]\r\n]*))?\]\]/y
export function wikiAt(src,pos,max=src.length) {
  if(src[pos]!=='['&&src[pos]!=='!'||!src.startsWith('[[',pos+(src[pos]==='!'?1:0)))return null
  wikiPattern.lastIndex=pos
  const m=wikiPattern.exec(src)
  if(!m||wikiPattern.lastIndex>max)return null
  const end=wikiPattern.lastIndex,embed=!!m[1],raw=m[2].trim(),alias=m[3]?.trim()
  const at=raw.indexOf('#'),path=(at<0?raw:raw.slice(0,at)).trim().replaceAll('\\','/')
  const fragment=at<0?'':raw.slice(at+1).trim()
  if((!path&&!fragment)||/^\/|[:<>?"*|\x00-\x1f]/.test(path)||path.split('/').some(p=>p==='..'))return null
  if(embed&&(!/\.(?:png|jpe?g|gif|webp)$/i.test(path)||fragment))return null
  const size=embed&&/^([1-9]\d{0,3})(?:x([1-9]\d{0,3}))?$/i.exec(alias||'')
  const label=!size&&alias||raw.replace(/\.md(?=#|$)/i,'').replace(/^#/,'')
  return {end,embed,path,fragment,label,width:size?.[1],height:size?.[2]}
}

export function mathAt(src,pos,max=src.length) {
  if(src[pos]!=='$'||src[pos-1]==='$')return null
  const n=src[pos+1]==='$'?2:1,start=pos+n
  if(start>=max||src[start]==='$'||n===1&&/\s/.test(src[start]))return null
  for(let i=start;i<max&&src[i]!=='\n';i++) {
    if(src[i]==='\\'&&src[i+1]!=='\n'){i++;continue}
    if(src[i]!=='$')continue
    if(n===2&&src[i+1]!=='$')continue
    if(i+n>max||src[i+n]==='$'||n===1&&(/\s/.test(src[i-1])||/\d/.test(src[i+1])))return null
    if(!src.slice(start,i).trim())return null
    return {end:i+n,body:src.slice(start,i),display:n===2}
  }
  return null
}

const mark={resolve:'NoteHighlight',mark:'HighlightMark'}
export function doubleEquals(src,pos,max=src.length) {
  return src[pos]==='='&&src[pos+1]==='='&&pos+1<max&&src[pos-1]!=='='&&src[pos+2]!=='='
}
const notation={
  defineNodes:['NoteHighlight','HighlightMark','WikiLink','InlineMath'],
  parseInline:[{name:'NoteSyntax',before:'Link',parse(cx,ch,pos) {
    const at=pos-cx.offset
    if(ch===61&&doubleEquals(cx.text,at))return cx.addDelimiter(mark,pos,pos+2,true,true)
    if(ch===36||ch===91||ch===33) {
      const token=ch===36?mathAt(cx.text,at):wikiAt(cx.text,at)
      if(token)return cx.addElement(cx.elt(ch===36?'InlineMath':'WikiLink',pos,cx.offset+token.end))
    }
    return -1
  }}]
}
export const noteParser=parser.configure([GFM,notation])

// Locate multiline constructs without interpreting delimiters in examples or link destinations.
export function sourceRegions(text) {
  if(!text.includes('%%')&&!/^[ \t]*(?:>[ \t]*)*\${1,2}[ \t]*$/m.test(text))return []
  const ignored=[]
  noteParser.parse(text).iterate({enter({name,from,to}) {
    if(['InlineCode','CodeBlock','FencedCode','Escape','URL','HTMLTag','InlineMath','WikiLink'].includes(name)) {
      ignored.push({from,to,name})
      return false
    }
  }})
  // Pair like markers first. An unfinished formula must not expose later comments.
  const markers=[],prior=new Map()
  let index=0,fence=0
  for(const match of text.matchAll(/^([ \t]*(?:>[ \t]*)*)(\${1,2})[ \t]*$|%%/gm)) {
    const prefix=match[1]||'',from=match.index+prefix.length,marker=match[2]||'%%'
    while(ignored[index]?.to<=from)if(ignored[index++].name==='FencedCode')fence++
    if(ignored[index]?.from<=from)continue
    const key=marker==='%%'?marker:fence+marker+prefix.replace(/[ \t]/g,'')
    const previous=prior.get(key),item={from,kind:marker==='%%'?'comment':'mathBlock'}
    if(previous)previous.to=from+marker.length
    prior.set(key,item)
    markers.push(item)
  }
  const spans=[]
  let end=0
  for(const item of markers)if(item.to&&item.from>=end) {
    spans.push(item)
    end=item.to
  }
  return spans
}

export function projectSource(text,regions,reading=false) {
  let cursor=0,out='',removed=0
  const cuts=[]
  for(const {from,to,kind} of regions) {
    if(reading&&kind!=='comment')continue
    out+=text.slice(cursor,from)
    if(kind==='comment') {
      removed+=to-from
      cuts.push({at:out.length,removed})
    } else out+=text.slice(from,to).replace(/[^\n]/g,'x')
    cursor=to
  }
  // Spaces in place of a leading comment would make the rest of the line a code block.
  // Parse the same text as the reader, then map ranges back to the editor's source.
  function position(pos,end=false) {
    let low=0,high=cuts.length
    while(low<high) {
      const mid=(low+high)>>1,at=cuts[mid].at
      if(at<pos||at===pos&&!end)low=mid+1
      else high=mid
    }
    return pos+(low?cuts[low-1].removed:0)
  }
  return {text:cursor?out+text.slice(cursor):text,position}
}
