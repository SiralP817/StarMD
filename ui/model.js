import {parser,GFM} from '@lezer/markdown'
const md=parser.configure(GFM)
const headingType=/^(ATX|Setext)Heading([1-6])$/
// A section ends at the next peer, higher heading, or enclosing block boundary.
function sectionEnd(heading,level) {
  let last=heading
  for(let n=heading.nextSibling;n;n=n.nextSibling) {
    const match=headingType.exec(n.name)
    if(match&&+match[2]<=level)break
    last=n
  }
  return last.to
}
export const emptyAnchor=/<a[ \t]+id[ \t]*=[ \t]*(["'])([^\s"'<>]+)\1[ \t]*>[ \t]*<\/a[ \t]*>/gi
export function structure(text) {
  const headings=[], emphasis=[]
  md.parse(text).iterate({enter(node) {
    const {from,to,name}=node
    const match=headingType.exec(name)
    if(match) {
      let a=from,b=to
      for(let n=node.node.firstChild;n;n=n.nextSibling) if(n.name==='HeaderMark'){
        if(n.from===from) a=n.to
        else b=n.from
      }
      while(a<b && /\s/.test(text[a]))a++
      while(b>a && /\s/.test(text[b-1]))b--
      const label=text.slice(a,b).replace(emptyAnchor,(tag,quote,id,index)=>
        node.node.resolve(a+index,1).name==='HTMLTag'?'':tag)
      const level=+match[2],until=sectionEnd(node.node,level)
      headings.push({from:a,to:b,start:from,end:to,until,level,title:label.replace(/!\[([^\]]*)\]\([^)]*\)/g,'$1').replace(/\[([^\]]+)\]\([^)]*\)/g,'$1').replace(/(\*\*|__|`|~~|\*)/g,'').trim()||'未命名标题'})
    }
    if(name==='Emphasis' || name==='StrongEmphasis') {
      const m=name==='Emphasis'?1:2
      emphasis.push({from:from+m,to:to-m})
    }
  }})
  const ancestors=[]
  for(const [i,h] of headings.entries()) {
    while(ancestors.length&&headings[ancestors.at(-1)].until<=h.start)ancestors.pop()
    h.parent=ancestors.at(-1)??-1
    h.hasChildren=i+1<headings.length&&headings[i+1].start<h.until
    ancestors.push(i)
  }
  return {headings,emphasis}
}
export function literal(q) {return new RegExp(q.replace(/[.*+?^$()|[\]\\]/g,'\\$&'),'giu')}
export function matches(text,q,scope,tree) {
  if(!q)return []
  const re=literal(q)
  const ranges=scope==='text'?[{from:0,to:text.length}]:scope==='em'?tree.emphasis:tree.headings.filter(h=>scope==='heading'||'h'+h.level===scope)
  const found=new Map()
  for(const r of ranges) {
    re.lastIndex=0
    const part=text.slice(r.from,r.to)
    for(const m of part.matchAll(re)){
      const from=r.from+m.index
      found.set(from,{from,to:from+m[0].length})
    }
  }
  return [...found.values()].sort((a,b)=>a.from-b.from)
}
export function step(i,delta,n) {
  if(!n)return -1
  if(Math.abs(delta)===1)return (i+delta+n)%n
  return Math.min(n-1,Math.max(0,i+delta))
}
export const formats=[
  ['bold','加粗','[**, **]','Ctrl+B','**','**'],
  ['italic','斜体','[*, *]','Ctrl+I','*','*'],
  ['strike','删除线','[~~, ~~]','Ctrl+Shift+S','~~','~~'],
  ['inline','行内代码','[`, `]','Ctrl+`','`','`'],
  ['link','链接','[文字](地址)','Ctrl+K','[','](https://)'],
  ['image','图片','![说明](路径)','','![','](图片路径)'],
  ['block','代码块','[```, ```]','','```\n','\n```'],
  ['quote','引用','> 内容','Ctrl+Shift+.','> '],
  ['list','无序列表','- 内容','','- '],
  ['number','有序列表','1. 内容','','1. '],
  ['task','任务列表','- [ ] 内容','','- [ ] '],
  ['rule','分隔线','---','','\n---\n',''],
  ...Array.from({length:6},(_,i)=>['h'+(i+1),'标题 '+(i+1),'#'.repeat(i+1)+' 标题','Ctrl+'+(i+1),'#'.repeat(i+1)+' '])
]
export function transform(s,from,to,id) {
  const [, , , ,left,right]=formats.find(f=>f[0]===id)
  let inner=s.slice(from,to)
  if(right!==undefined) {
    if(id==='rule') return {from,to,insert:left,a:from+left.length,b:from+left.length}
    if(left===right && from>=left.length && s.slice(from-left.length,from)===left && s.slice(to,to+right.length)===right) {
      from-=left.length
      return {from,to:to+right.length,insert:inner,a:from,b:from+inner.length}
    }
    if(left===right && inner.startsWith(left) && inner.endsWith(right) && inner.length>=2*left.length){
      inner=inner.slice(left.length,-right.length)
      return {from,to,insert:inner,a:from,b:from+inner.length}
    }
    let pre=left,post=right
    if(id==='block') {
      if(from>0&&s[from-1]!=='\n')pre='\n'+pre
      if(to<s.length&&s[to]!=='\n')post+='\n'
    }
    const a=from+pre.length
    return {from,to,insert:pre+inner+post,a,b:a+inner.length}
  }
  const start=from===0?0:s.lastIndexOf('\n',from-1)+1
  const e=s.indexOf('\n',to>from && s[to-1]==='\n'?to-1:to)
  const end=e===-1?s.length:e
  const lines=s.slice(start,end).split('\n'), heading=/^h\d$/.test(id)
  const all=lines.every(x=>id==='number'?/^\d+\. /.test(x):x.startsWith(left))
  const insert=lines.map((x,i)=>{
    if(all)return id==='number'?x.replace(/^\d+\. /,''):x.slice(left.length)
    if(heading)return left+x.replace(/^#{1,6} +/,'')
    return (id==='number'?(i+1)+'. ':left)+x
  }).join('\n')
  let a=from===to?Math.max(start,Math.min(start+insert.length,from+insert.length-(end-start))):start
  return {from:start,to:end,insert,a,b:from===to?a:start+insert.length}
}
export function by(sort) {
  return (a,b)=> (sort==='count'?b.count-a.count:sort==='recent'?b.last-a.last:0) || base(a.path).localeCompare(base(b.path),'zh-CN',{numeric:true}) || a.path.localeCompare(b.path)
}
export const base=p=>p.split(/[\\/]/).pop()
export const parent=p=>p.slice(0,p.length-base(p).length).replace(/\\$/,'').replace(/^([A-Za-z]:)$/,'$1\\')
export const esc=s=>String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]))

