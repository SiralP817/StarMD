import {test} from 'node:test'
import assert from 'node:assert/strict'
import {structure,matches,step,transform,by,base,parent} from '../ui/model.js'
import {EditorState} from '@codemirror/state'
import {chinesePairs,pairInput,moveText} from '../ui/editing.js'
import {render} from '../ui/editor.js'
const s='# 星页\n\n正文 星页 **星页** 和 _星页_ 、***星页***\n\n'+Array.from({length:5},(_,i)=>'#'.repeat(i+2)+' 星页').join('\n')+'\n\n```js\n# 星页 **星页**\n```\n\n星页\n---\n'
const ast=structure(s)
test('标题 1 到 6 和 Setext，排除围栏代码',()=>{
 assert.deepEqual(ast.headings.map(x=>x.level),[1,2,3,4,5,6,2])
 assert.equal(matches(s,'星页','heading',ast).length,7)
 assert.equal(matches(s,'星页','h2',ast).length,2)
})
test('折叠按标题层级分段，同级、上级、代码围栏和跳级标题边界正确',()=>{
 const text='# 甲\n正文\n\n### 同名\n\n```md\n# 代码\n```\n\n###### 末级\n下属段落\n\n### 同名\n下一节\n\n# 乙\n'
 const h=structure(text).headings
 assert.deepEqual(h.map(x=>x.parent),[-1,0,1,0,-1])
 assert.deepEqual(h.map(x=>x.hasChildren),[true,true,false,false,false])
 assert.equal(text.slice(h[1].end,h[1].until),'\n\n```md\n# 代码\n```\n\n###### 末级\n下属段落')
 assert.equal(text.slice(h[2].end,h[2].until),'\n下属段落')
 assert.equal(h[0].until,h[3].until)
 assert.equal(h[4].until,h[4].end)
})
test('下划线标题保留标题行，引用内的折叠不会越出引用',()=>{
 const text='章节\n===\n\n> ## 书摘\n> 引用正文\n\n外部段落\n\n## 结尾\n'
 const h=structure(text).headings
 assert.equal(text.slice(0,h[0].end),'章节\n===')
 assert.equal(text.slice(h[1].end,h[1].until),'\n> 引用正文')
 assert.equal(h[2].parent,0)
})
test('嵌套强调去重，排除普通文本及代码',()=>assert.equal(matches(s,'星页','em',ast).length,3))
test('文本检索不把特殊字符视为正则表达式',()=>{assert.equal(matches(s,'**','text',ast).length,6);assert.equal(matches(s,'星页','text',ast).length,13)})
test('单步循环与十步边界',()=>assert.deepEqual([step(0,-1,4),step(4,10,16),step(14,10,16),step(3,-10,16),step(4,1,5),step(0,10,0)],[3,14,15,0,0,-1]))
test('标记插入、切换和换行',()=>{
 assert.deepEqual(transform('内容',0,2,'bold'),{from:0,to:2,insert:'**内容**',a:2,b:4})
 assert.equal(transform('**内容**',2,4,'bold').insert,'内容')
 assert.equal(transform('# 标题',0,0,'h6').insert,'###### 标题')
 assert.equal(transform('a\nb\nc',0,4,'number').insert,'1. a\n2. b')
 assert.equal(transform('',0,0,'italic').a,1)
})
test('排序与路径',()=>{
 const a=[{path:'C:\\a\\b.md',count:1,last:2},{path:'C:\\a\\a.md',count:4,last:1}]
 assert.equal(base([...a].sort(by('name'))[0].path),'a.md')
 assert.equal([...a].sort(by('count'))[0].count,4)
 assert.equal([...a].sort(by('recent'))[0].last,2)
 assert.equal(parent('C:\\a.md'),'C:\\')
})

const editor=(doc='',anchor=0,head=anchor)=>EditorState.create({doc,selection:{anchor,head},extensions:chinesePairs})
const type=(state,text)=>state.update(pairInput(state,text)??state.replaceSelection(text)).state
test('中文配对，输入右侧时仅移动光标',()=>{
 for(const [open,close] of ['“”','‘’','《》','〈〉','「」','『』','（）','【】','〔〕','［］','｛｝','〖〗','〘〙','〚〛']){
   const started=type(editor('前后',1),open)
   assert.equal(started.doc.toString(),'前'+open+close+'后')
   assert.equal(started.selection.main.head,2)
   const filled=type(started,'第一行\n🪐')
   const done=type(filled,close)
   assert.equal(done.doc,filled.doc)
   assert.equal(done.selection.main.head,done.doc.length-1)
 }
})
test('同类引号嵌套，只依次跳过自动补出的右引号',()=>{
 let state=editor()
 for(const ch of '““书””')state=type(state,ch)
 assert.equal(state.doc.toString(),'““书””')
 assert.equal(state.selection.main.head,5)
 assert.equal(type(editor('”'),'”').doc.toString(),'””')
})
test('光标离开、左符号删除后不再跳过，粘贴内容保持原样',()=>{
 const state=type(editor(),'《')
 const returned=state.update({selection:{anchor:2}}).state.update({selection:{anchor:1}}).state
 assert.equal(pairInput(returned,'》'),null)
 const removed=state.update({changes:{from:0,to:1}}).state
 assert.equal(pairInput(removed,'》'),null)
 const pasted=state.update(state.replaceSelection('《粘贴》'),{userEvent:'input.paste'}).state
 assert.equal(pasted.doc.toString(),'《《粘贴》》')
 assert.equal(type(pasted,'》').selection.main.head,6)
})
test('跨行拖动含表情的文本，前移和后移保持选区',()=>{
 const initial='甲🪐\n乙丙丁'
 const state=editor(initial,5,1)
 const moved=state.update(moveText(state,initial.length)).state
 assert.equal(moved.doc.toString(),'甲丙丁🪐\n乙')
 assert.equal(moved.sliceDoc(moved.selection.main.from,moved.selection.main.to),'🪐\n乙')
 assert.equal(moved.update(moveText(moved,1)).state.doc.toString(),initial)
 for(const to of [null,-1,1,2,5,100])assert.equal(moveText(state,to),null)
})
test('空锚点支持中英文 ID，其他 HTML 和代码示例保持原样',()=>{
 const html=render('[看板](#board)\n\n<a id="board"></a>\n\n<a id=\'中文-1\'></a>\n\n`<a id="code"></a>`\n\n<a id="bad" onclick="bad()"></a>\n\n<script>1</script>')
 assert.ok(html.includes('href="#board"'))
 assert.ok(html.includes('data-md-anchor="board"'))
 assert.ok(html.includes('data-md-anchor="中文-1"'))
 assert.equal(html.match(/data-md-anchor=/g).length,2)
 assert.ok(html.includes('<code>&lt;a id='))
 assert.ok(!html.includes('<script>')&&!html.includes('<a id="bad"'))
 assert.equal(structure('## <a id="board"></a> 看板').headings[0].title,'看板')
 assert.equal(structure('## `<a id="board"></a>`').headings[0].title,'<a id="board"></a>')
})

