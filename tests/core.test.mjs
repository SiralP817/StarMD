import {test} from 'node:test'
import assert from 'node:assert/strict'
import {structure,matches,step,transform,by,base,parent,formats} from '../ui/model.js'
import {EditorState,Text} from '@codemirror/state'
import {relative,validAnchor,lastBefore} from '../ui/location.js'
import {chinesePairs,pairInput,moveText} from '../ui/editing.js'
import {render} from '../ui/editor.js'
const s='# 星页\n\n正文 星页 **星页** 和 _星页_ 、***星页***\n\n'+Array.from({length:5},(_,i)=>'#'.repeat(i+2)+' 星页').join('\n')+'\n\n```js\n# 星页 **星页**\n```\n\n星页\n---\n'
const ast=structure(s)
test('阅读视图按原文行号定位标题、段落、列表、提示框、表格、代码与数学块',()=>{
 const src='%%\n隐藏\n%%\n# 标题\n\n二个\n换行\n\n- 第一行\n- 第二行\n\n> [!note] 提示\n> 正文\n\n|甲|乙|\n|--|--|\n|a|b|\n\n~~~\n书\n~~~\n\n$\nx\n$'
 const html=render(src,'test',Text.of(src.split('\n')))
 assert.deepEqual([...html.matchAll(/data-line="(\d+(?::\d+)?)"/g)].map(m=>m[1]),['4','6:7','9','10','12','13','15','17','19:21','23:25'])
 assert.ok(!html.includes('隐藏'))
})
test('屏幕上沿既可处在段落间距，也可处在长段落中间',()=>{
 assert.deepEqual(relative(4,4,30,42),{first:4,last:4,part:0,gap:30})
 assert.deepEqual(relative(12,14,-164,400),{first:12,last:14,part:.41,gap:0})
 const entries=[12,55,78,104]
 assert.deepEqual([1,12,40,55,87,201].map(v=>lastBefore(entries,v,n=>n)),[-1,0,0,1,2,3])
})
test('旧记录、越界行号与无效比例回退到原有滚动位置',()=>{
 const a=relative(12,14,-164,400)
 assert.ok(validAnchor(a,14))
 for(const bad of [null,undefined,{...a,last:101},{...a,first:0},{...a,first:15},{...a,part:-1},{...a,part:NaN},{...a,gap:Infinity}])assert.equal(validAnchor(bad,100),false)
})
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
test('高亮只去掉内侧空白，保留加粗、内链和周围正文',()=>{
 const html=render('甲 == 限时 == 与 ==**重要**==、==[[项目|别名]]==。')
 assert.match(html,/甲 <mark>限时<\/mark> 与 <mark><strong>重要<\/strong><\/mark>、<mark><a [^>]*>别名<\/a><\/mark>。/)
 assert.doesNotMatch(render('==未完成\n\n== ==\n\n\\==原样==\n\n标题\n==='),/<mark>/)
 assert.equal(structure('## ==[[文件|代号]]== `<a id="示例"></a>` <a id="目标"></a>').headings[0].title,'代号 <a id="示例"></a>')
})
test('笔记块支持标题、折叠、列表、嵌套、独立提示，普通引用和链接不受影响',()=>{
 const html=render('> [!NOTE]- **回顾**\n> - 甲\n> - 乙\n>\n> > [!warning]+ 警告\n> > ==重点==\n\n[!tips]\n下一步\n\n> 普通引用\n\n[!tip](https://example.com)')
 assert.match(html,/<details class="callout" data-callout="note"><summary [^>]*>.*<strong>回顾<\/strong>.*<\/summary><ul>/)
 assert.match(html,/<details class="callout" data-callout="warning" open="">/)
 assert.match(html,/<mark>重点<\/mark>/)
 assert.match(html,/<section class="callout" data-callout="tips">.*<span>提示<\/span>.*<p>下一步<\/p>/)
 assert.match(html,/<blockquote>\s*<p>普通引用<\/p>/)
 assert.match(html,/<a href="https:\/\/example.com">!tip<\/a>/)
 assert.match(render('> [!自定义] <script>'),/data-callout="自定义".*&lt;script&gt;/)
})
test('注释在阅读和目录中隐藏，编辑位置与强调查找仍以原文计数',()=>{
 const src='前%%仅编辑%%后\n\n%%\n# 伪标题\n**秘密**\n%%\n\n## 正文\n**秘密**'
 const ast=structure(src),html=render(src)
 assert.deepEqual(ast.headings.map(h=>h.title),['正文'])
 assert.equal(ast.headings[0].start,src.indexOf('## 正文'))
 assert.equal(matches(src,'秘密','em',ast).length,1)
 assert.equal(ast.styles.filter(s=>s.kind==='comment').length,2)
 assert.match(html,/<p>前后<\/p>/)
 assert.doesNotMatch(html,/仅编辑|伪标题|%%/)
 assert.match(render('%%未结束'),/%%未结束/)
 assert.match(render('\\%%原样\\%%'),/%%原样%%/)
 assert.doesNotMatch(render('$$\n公式未完成\n%%隐藏%%'),/隐藏/)
})
test('行首的注释不会让后续文本变成缩进代码，折叠、强调和标记保留原始偏移',()=>{
 const text='%%前言%%## 第一节\n%%注释%%**内容** ==重点==\n\n## 第二节\n原文'
 const ast=structure(text),[first,second]=ast.headings
 assert.deepEqual(ast.headings.map(h=>h.title),['第一节','第二节'])
 assert.equal(first.start,text.indexOf('## 第一节'))
 assert.equal(second.start,text.indexOf('## 第二节'))
 assert.equal(text.slice(first.end,first.until),'\n%%注释%%**内容** ==重点==')
 assert.equal(text.slice(ast.emphasis[0].from,ast.emphasis[0].to),'内容')
 const mark=ast.styles.find(s=>s.kind==='NoteHighlight')
 assert.equal(text.slice(mark.from,mark.to),'==重点==')
 assert.match(render(text),/<strong>内容<\/strong> <mark>重点<\/mark>/)
})
test('代码和转义示例不进入扩展语法',()=>{
 const sample='==甲== [[乙]] ![[图.png]] %%注释%% $x$'
 const text='`'+sample+'`\n\n```md\n> [!note]\n'+sample+'\n$\na+b\n$\n```'
 const html=render(text)
 assert.doesNotMatch(html,/<mark>|data-wiki|<img|class="callout"|class="katex"/)
 assert.equal(html.split(sample).length,3)
 assert.deepEqual(structure(text).styles,[])
})
test('内链按路径和标题编码，别名转义，图片仅接受本地位图',()=>{
 const html=render('[[资料/手记#光线|<别名>]] [[#本节]] ![[图 片/1.png|120x90]] ![[图.webp|50]]','local')
 assert.ok(html.includes('href="'+encodeURIComponent('资料')+'/'+encodeURIComponent('手记')+'.md#'+encodeURIComponent('光线')+'" data-wiki="">&lt;别名&gt;'))
 assert.ok(html.includes('href="#'+encodeURIComponent('本节')+'" data-wiki="">本节'))
 assert.ok(html.includes('/img/local/'+encodeURIComponent('图 片/1.png')))
 assert.match(html,/width="120" height="90"/)
 assert.match(html,/width="50"/)
 const raw='![[图.svg]] ![[文件.md]] ![[https://example.com/a.jpg]] ![[../图.png]] [[../文件]] [[C:\\笔记.md]]'
 assert.equal(render(raw).trim(),'<p>'+raw+'</p>')
})
test('数学块按指定美元符号插入并选中公式，其他兼容语法不增加格式按钮',()=>{
 assert.deepEqual(transform('',0,0,'math'),{from:0,to:0,insert:'$\n\n$',a:2,b:2})
 assert.deepEqual(transform('x^2',0,3,'math'),{from:0,to:3,insert:'$\nx^2\n$',a:2,b:5})
 assert.equal(transform('甲x乙',1,2,'math').insert,'\n$\nx\n$\n')
 assert.ok(formats.some(([id])=>id==='math'))
 assert.ok(!formats.some(([id])=>['highlight','callout','wiki','embed','comment'].includes(id)))
})
test('行内和块级公式分别排版，不把价格或公式内的标题当作标记',()=>{
 const text='行内 $x^2$。\n$\n\\frac{1}{2}\n$\n\n$$a+b$$\n\n$$\n\\alpha\n$$'
 const html=render(text)
 assert.equal(html.match(/class="math-display"/g).length,3)
 assert.equal(html.match(/class="math-inline"/g).length,1)
 assert.match(html,/<mfrac>/)
 assert.doesNotMatch(render('价格 $5 和 $10，\\$x\\$。'),/katex|math-inline/)
 assert.deepEqual(structure('$\n# 不是标题\n$\n\n# 正文').headings.map(h=>h.title),['正文'])
 assert.match(render('$\\unknowncommand{<b>}$'),/class="math-source">\$\\unknowncommand\{&lt;b&gt;\}\$/)
 assert.doesNotMatch(render('$\\href{https://example.com}{a}$'),/<a href=/)
})

