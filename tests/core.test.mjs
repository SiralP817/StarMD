import {test} from 'node:test'
import assert from 'node:assert/strict'
import {structure,matches,step,transform,by,base,parent} from '../ui/model.js'
const s='# 星页\n\n正文 星页 **星页** 和 _星页_ 、***星页***\n\n'+Array.from({length:5},(_,i)=>'#'.repeat(i+2)+' 星页').join('\n')+'\n\n```js\n# 星页 **星页**\n```\n\n星页\n---\n'
const ast=structure(s)
test('标题 1 到 6 和 Setext，排除围栏代码',()=>{
 assert.deepEqual(ast.headings.map(x=>x.level),[1,2,3,4,5,6,2])
 assert.equal(matches(s,'星页','heading',ast).length,7)
 assert.equal(matches(s,'星页','h2',ast).length,2)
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

