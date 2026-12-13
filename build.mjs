import {build} from 'esbuild'
import fs from 'node:fs'
fs.mkdirSync('build',{recursive:true})
// Embed only the WOFF2 variants, so math works offline in the portable executable.
const mathDir='node_modules/katex/dist/'
const mathCSS=fs.readFileSync(mathDir+'katex.css','utf8').replace(/src:\s*url\((fonts\/KaTeX_[\w-]+\.woff2)\)[^;]*;/g,(_,font)=>
  'src:url(data:font/woff2;base64,'+fs.readFileSync(mathDir+font).toString('base64')+') format("woff2");')
if(!mathCSS.includes('data:font/woff2')||mathCSS.includes('url(fonts/'))throw Error('Missing KaTeX fonts')
fs.writeFileSync('build/app.css',mathCSS+'\n'+fs.readFileSync('ui/app.css','utf8'))
await build({entryPoints:['ui/app.js'],loader:{'.md':'text'},bundle:true,minify:true,target:'chrome123',format:'iife',platform:'browser',outfile:'build/app.js',define:{TESTING:process.argv.includes('--test')?'true':'false'},legalComments:'none'})
let notice='StarMD · Third-party notices\r\n\r\nWebView2 SDK 1.0.3650.58\r\n'+['LICENSE','NOTICE'].map(k=>fs.readFileSync('vendor/'+k+'.txt','utf8')).join('\r\n')
const deps=JSON.parse(fs.readFileSync('package-lock.json','utf8')).packages
for(const [path,meta] of Object.entries(deps)){
  if(!path||meta.dev||!fs.existsSync(path))continue
  const file=fs.readdirSync(path).find(s=>/^(licen[cs]e|copyright)([.-].*)?$/i.test(s))
  notice+='\r\n\r\n'+path.slice(13)+' '+meta.version+' · '+meta.license+'\r\n'+(file?fs.readFileSync(path+'/'+file,'utf8'):'')
  if(!file)console.log('License missing',path)
}
fs.writeFileSync('build/ThirdPartyNotices.txt',notice)


