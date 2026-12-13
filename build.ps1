param([switch] $TestBuild)
$ErrorActionPreference="Stop"
Push-Location $PSScriptRoot
try {
    $fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $csc="$fx\csc.exe"
    if($TestBuild){node build.mjs --test}else{node build.mjs}
    if ($LASTEXITCODE) {throw 'UI build failed'}
    & $csc /nologo /utf8output /target:exe /out:build\IconBuilder.exe /r:System.Drawing.dll Icon.cs
    if ($LASTEXITCODE) {throw 'Icon compile failed'}
    & .\build\IconBuilder.exe
    if ($LASTEXITCODE) {throw 'Icon generation failed'}
    $options=@('/nologo','/utf8output','/target:winexe','/optimize+','/platform:x64','/codepage:65001','/win32icon:build\StarMD.ico','/win32manifest:native\manifest.xml',
      '/r:System.Web.Extensions.dll',"/r:$fx\Microsoft.VisualBasic.dll",'/r:vendor\Microsoft.Web.WebView2.Core.dll','/r:vendor\Microsoft.Web.WebView2.WinForms.dll',
      '/resource:ui\index.html,index.html','/resource:build\app.css,app.css','/resource:build\app.js,app.js','/resource:build\icon.png,icon.png','/resource:build\ThirdPartyNotices.txt,ThirdPartyNotices.txt')
    foreach($name in @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll')) {$options+="/resource:vendor\$name,$name"}
    if ($TestBuild) { $options+='/define:TESTING','/out:build\StarMD.Probe.exe','tests\Probe.cs','tests\Benchmark.cs','/resource:tests\benchmark.js,benchmark.js','/resource:tests\position.js,position.js' }
    else { $options+='/out:build\StarMD.exe' }
    & $csc @options 'native\*.cs'
    if ($LASTEXITCODE) {throw 'Desktop build failed'}
} finally {Pop-Location}

