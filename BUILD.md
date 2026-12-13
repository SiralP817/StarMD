# StarMD

Windows x64 本地 Markdown 阅读器和编辑器。打开任意位置的 `.md` 文件即可直接编辑。Vault 只维护文件索引，不移动原文，也不在正文中插入 UID。

## 构建

在 Windows 10/11 x64 上使用 .NET Framework 4.8 自带的 C# 编译器、PowerShell 7、Node.js 22.12 或更新版本和 npm。WebView2 SDK 的三项可分发组件随 `vendor` 目录提供，版本为 1.0.3650.58。运行应用需要 WebView2 Runtime。

```powershell
npm ci --ignore-scripts
.\tests\run.ps1
.\build.ps1
```

可分发文件为 `build\StarMD.exe`。图标、界面、许可文本和 WebView2 桥接组件均已嵌入。`build\ThirdPartyNotices.txt` 为随附的第三方许可说明。

`build.mjs` 将 KaTeX 的 WOFF2 字体嵌入 `build/app.css`，并把 `docs/guide.md` 作为文本打包进应用。全局设置中的使用说明与发行包使用同一份文档。

## 真实窗口回归

```powershell
.\build.ps1 -TestBuild
$dir = New-Item -ItemType Directory -Path (Join-Path $PWD ('test-run\' + [guid]::NewGuid().ToString('N')))
Start-Process -FilePath .\build\StarMD.Probe.exe -WindowStyle Hidden -WorkingDirectory $dir.FullName -ArgumentList ('"' + $dir.FullName + '"') -Wait
Get-Content -LiteralPath (Join-Path $dir.FullName 'probe.log')
.\build.ps1
```

测试程序在指定的空目录内生成样本、隔离索引、界面截图和日志。测试包含目录与正文的独立折叠和双向同步、跨模式展开、中文输入法提交、符号配对、鼠标拖动选区、锚点跳转、第二实例传入路径、窗口拆分和合并、字号测量、后台自动保存、阅读位置恢复与退出保存。最后一次发布构建会去除测试接口。

界面测试还会检查提示块和标题折叠、注释、高亮、笔记跳转、图片加载、离线公式排版、文档缩放和内置说明。

## 切换和内存测试

先运行 `.\build.ps1 -TestBuild`。使用空测试目录，避免与普通窗口测试同时运行。

```powershell
$dir = New-Item -ItemType Directory -Path (Join-Path $PWD ('test-run\' + [guid]::NewGuid().ToString('N')))
Start-Process -FilePath .\build\StarMD.Probe.exe -WindowStyle Hidden -WorkingDirectory $dir.FullName -ArgumentList ('"' + $dir.FullName + '" --benchmark') -Wait
Get-Content -LiteralPath (Join-Path $dir.FullName 'probe.log')
```

测试生成六份含表格、提示框和公式的笔记，记录首次排版、12 轮读写切换和切换标签的耗时。计时到同步布局完成，另记两个动画帧的间隔。内存取当前 StarMD 和该测试环境的 WebView2 进程私有工作集之和，依赖支持 PROCESS_MEMORY_COUNTERS_EX2 的 Windows 版本。对比版本时使用同一套测试、窗口尺寸和显示缩放。

## 源码结构

- `native/Vault.cs` 管理文件 ID、UID、编码、移动识别、写入校验与本机索引。
- `native/SyncFolders.cs` 负责查找 `StarMDSync` 和保存本机目录选择。`native/Exchange.cs` 负责每台设备的索引，只有笔记绝对路径和 SHA-256 同时吻合的记录才会合并。
- `native/Shell.cs` 和 `native/Window.cs` 提供桌面窗口、系统打开方式、WebView2 通信和标签移动。
- `ui/model.js` 处理 Markdown 结构、查找、格式和排序。`ui/editor.js` 实现 CodeMirror 6 编辑与 Markdown 阅读。`ui/editing.js` 处理中文符号配对和文字拖动。`ui/app.js` 管理界面和标签状态。
- `ui/folding.js` 处理标题折叠、目录同步和跳转到折叠内容时的自动展开。
- `ui/location.js` 将阅读视图中的块映射回原文行号，用块内比例恢复屏幕上沿附近的位置。
- `ui/notation.js` 识别扩展语法和源码范围。`ui/reader-syntax.js` 在 markdown-it 中处理高亮、提示块、内链、图片、注释和 KaTeX 公式。
- `Icon.cs` 生成多分辨率黑白图标。`tests` 包含原生、前端和集成测试。

发布版支持 `StarMD.exe "D:\path\file.md"`、`--register` 和 `--unregister`。注册仅写入当前用户的应用声明、.md 候选项和打开命令，不写入 Windows 的 UserChoice。

