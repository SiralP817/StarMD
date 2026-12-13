// Only embedded in the isolated test executable. Same fixture and timing boundary for both builds.
;(()=>{
  const frame=()=>new Promise(done=>requestAnimationFrame(done))
  const settle=async()=>{await frame();await frame();await frame()}
  const load=async i=>{
    await probe.open({path:files[i]})
    await settle()
    const start=performance.now()
    probe.mode(true)
    void probe.active.scroller.scrollHeight
    const cost=performance.now()-start
    await settle()
    return cost
  }
  const cold=[],edit=[],read=[],frames=[],tabs=[]
  const ms=n=>Math.round(n*10)/10
  const stats=list=>{
    const sorted=[...list].sort((a,b)=>a-b)
    return {median:ms(sorted[sorted.length>>1]),p90:ms(sorted[Math.ceil(sorted.length*.9)-1]),samples:list.map(ms)}
  }
  const go=async()=>{
    cold.push(await load(0))
    window.benchStage='single'
  }
  window.moreTabs=async()=>{
    for(let i=1;i<files.length;i++)cold.push(await load(i))
    window.benchStage='multiple'
  }
  window.switchTest=async()=>{
    const p=probe.active
    const heading=p.structure.headings.findIndex(h=>h.title==='6 日出时刻')
    p.jumpHeading(heading)
    await settle()
    const target=p.structure.headings[heading].start
    const y=()=>Math.round(p.view.lineBlockAt(target).top+p.view.documentTop-p.scroller.getBoundingClientRect().top)
    let drift
    for(let i=0;i<12;i++){
      for(const reading of [false,true]) {
        await frame()
        const start=performance.now()
        probe.mode(reading)
        void p.scroller.scrollHeight
        ;(reading?read:edit).push(performance.now()-start)
        await frame();await frame()
        frames.push(performance.now()-start)
        if(i===0&&!reading)drift=y()
      }
    }
    for(let i=0;i<files.length;i++) {
      const t=performance.now()
      probe.selectPage(probe.pages[i])
      void probe.active.scroller.scrollHeight
      tabs.push(performance.now()-t)
      await settle()
    }
    window.benchResult={cold:stats(cold),edit:stats(edit),read:stats(read),twoFrames:stats(frames),tabs:stats(tabs),headingY:drift}
    window.benchStage='done'
  }
  go()
})()
