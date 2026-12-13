// Compare actual DOM and CodeMirror positions, independently of the saved scroll state.
;(async()=>{
  const p=probe.active,frame=()=>new Promise(done=>requestAnimationFrame(done))
  const settle=async()=>{for(let i=0;i<6;i++)await frame()}
  const cases=window.positionChecks=[]
  const verify=(name,value,tolerance=4)=>{
    cases.push([name,Math.round(value*10)/10])
    if(!Number.isFinite(value)||Math.abs(value)>tolerance)throw Error(name+' differed by '+value)
  }
  const top=()=>p.scroller.getBoundingClientRect().top
  const y=el=>el.getBoundingClientRect().top-top()
  const box=needle=>p.view.lineBlockAt(p.text.indexOf(needle))
  const editorY=needle=>p.view.documentTop+box(needle).top-top()
  const reader=needle=>Array.from(p.article.querySelectorAll('p,h2,tr,pre')).find(e=>e.textContent.trimStart().startsWith(needle))
  const switchTo=async reading=>{probe.mode(reading);await settle()}
  const repeat=Array.from({length:50},(_,i)=>'| 物品'+i+' | 说明 |\n').join('')
  const para='周末旅行计划表'
  const long='长段的第一行。'+'第一列 **关键文字** 与内容，接着是用于自动换行的正文。'.repeat(140)
  const heading='6 日出时刻'
  const src='# 首页\n\n%%\n# 隐藏的标题\n隐藏的段落\n%%\n\n|项目|注释|\n|---|---|\n'+repeat+
    '\n## '+heading+'\n\n'+'第一段，**标题下属的文字**。\n\n'.repeat(14)+para+'，第一行的开头。\n\n'+
    '- 列表\n\n'+long+'\n\n## '+heading+'\n\n'+'下方的正文\n\n'.repeat(75)
  newSource(src)
  await new Promise(done=>setTimeout(done,240))
  await settle()
  const headings=p.structure.headings
  const h=headings.findIndex(h=>h.title===heading)
  document.querySelector('[data-head="'+h+'"]').click()
  await settle()
  const oldY=editorY(heading)
  verify('heading block at viewport start',oldY,48)
  await switchTo(true)
  verify('outline to read',y(reader(heading))-oldY)
  const node=p.article.firstElementChild
  await switchTo(false)
  verify('same heading back',editorY(heading)-oldY)
  p.scroller.scrollTop+=editorY(para)-2
  await settle()
  const before=editorY(para)
  await switchTo(true)
  verify('paragraph to read',y(reader(para))-before)
  verify('warm switch retains nodes',node===p.article.firstElementChild?0:1,0)
  await switchTo(false)
  verify('paragraph to edit',editorY(para)-before)
  p.view.dispatch({changes:{from:p.text.indexOf(para)+para.length,insert:'（新增）'}})
  await settle()
  const newY=editorY(para)
  await switchTo(true)
  verify('edit invalidates preview',reader(para).textContent.includes('新增')?0:1,0)
  verify('edited paragraph',y(reader(para))-newY)
  const wrapped=reader('长段的第一行')
  p.reader.scrollTop+=y(wrapped)+wrapped.getBoundingClientRect().height*.41
  await settle()
  const fraction=-y(wrapped)/wrapped.getBoundingClientRect().height
  await switchTo(false)
  verify('wrapped paragraph percentage points',100*(-editorY('长段的第一行')/box('长段的第一行').height-fraction),2)
  for(let i=0;i<5;i++){probe.mode(true);probe.mode(false)}
  await settle()
  verify('rapid toggles percentage points',100*(-editorY('长段的第一行')/box('长段的第一行').height-fraction),2)
  await switchTo(true)
  const row=reader('物品32')
  p.reader.scrollTop+=y(row)-1
  await settle()
  await switchTo(false)
  verify('table row to editor',editorY('物品32'),5)
  await switchTo(true)
  p.jumpHeading(h+1)
  await settle()
  const secondY=y(p.article.querySelector('[data-idx="'+(h+1)+'"]'))
  await switchTo(false)
  verify('duplicate heading after edit',p.view.documentTop+p.view.lineBlockAt(p.text.lastIndexOf(heading)).top-top()-secondY)
  newSource(savedSource)
  await new Promise(done=>setTimeout(done,240))
  window.positionDone=true
})().catch(e=>{window.positionError=e.message+' '+e.stack})
