<p align="center"><img src="docs/icon.png" alt="StarMD" width="88"></p>
<h1 align="center">StarMD</h1>

<p align="center">Windows 上的 Markdown 阅读器与编辑器</p>
<p align="center">
  <a href="https://github.com/SiralP817/StarMD/releases/latest/download/StarMD.exe">下载 StarMD.exe</a> ·
  <a href="https://github.com/SiralP817/StarMD/releases/latest">最新版本</a> ·
  <a href="docs/guide.md">使用说明</a> ·
  <a href="BUILD.md">从源码构建</a>
</p>

直接打开任意目录里的 `.md` 文件，按 `Ctrl+E` 在阅读和编辑之间切换。修改自动保存到原文件。下次打开，StarMD 会记住你读到的位置。

![StarMD 深色编辑界面，左侧为六级标题目录，右侧为 Markdown 原文](docs/editor.png)

## 开始使用

1. 从 [Releases](https://github.com/SiralP817/StarMD/releases/latest) 下载 `StarMD.exe`，放在准备长期使用的位置，双击运行。也可以下载带使用说明和第三方许可的 Windows x64 压缩包。
2. 按 `Ctrl+O` 打开一个或多个文件。只想看排版时，按 `Ctrl+E` 切到阅读模式。
3. 如果希望双击 `.md` 就能打开 StarMD，按 `Ctrl+,` 进入全局设置，点「注册到打开方式」，再到 Windows 默认应用中为 `.md` 选择 StarMD。

适用于 Windows 10 / 11 x64，需要 .NET Framework 4.8 和较新的 Microsoft Edge WebView2 Runtime。程序免安装，可离线编辑本地文件。

## 文件与阅读记录

- **文件留在原位置。** Vault 可以单独记录文件，也可以索引整个文件夹。首页支持按名称、最近打开时间和打开次数排序。分类独立于磁盘目录。
- **移动后继续阅读。** 同一 NTFS 分区内移动或改名时，StarMD 会核对文件标识并更新路径。跨分区移动后可从历史页重新定位。每份文件的 UID 保存在索引中。
- **多文档并排。** 拖动标签可调整顺序，向下拖出可拆成独立窗口，拖回另一个窗口顶部即可合并。
- **查找更精确。** 搜索范围可选全部文本、全部标题、某一级标题，或仅加粗和斜体。编辑区右键菜单会列出格式符号及快捷键。
- **原地保存。** 默认每 2 秒检查修改，可调至 1–5 秒。检测到磁盘内容冲突时会暂停写入，可另存副本。
- **显示设置。** 主窗口默认最大化。字体、字号和配色可以全局调整。六级标题都比正文大，编辑与阅读模式使用同一套比例。

## 常用快捷键

| 按键 | 功能 |
| --- | --- |
| `F9` | 打开或收起历史、目录和文件侧栏 |
| `F11` / `Esc` | 切换全屏 / 退出全屏 |
| `Ctrl+O` / `Ctrl+N` | 打开 / 新建文件 |
| `Ctrl+E` | 切换编辑和阅读 |
| `Ctrl+F` | 在当前文件查找 |
| `↑` / `↓` | 在查找栏中切换上一个或下一个匹配 |
| `Shift+↑` / `Shift+↓` 或 `PgUp` / `PgDn` | 查找时前后跳 10 项。关闭查找后，翻页键恢复正常翻页 |
| `Ctrl+S` / `Ctrl+W` | 立即保存 / 关闭当前标签 |

## 阅读记录同步

默认只在本机保存。需要跨电脑同步时，按 `Ctrl+,` 打开全局设置，在「阅读记录同步」中点击「选择文件夹」，选中 OneDrive 或其他同步服务管理的文件夹，再点「保存设置」。

StarMD 会在所选文件夹及其子目录中查找 `StarMDSync`。找到一个就复用，找到多个会让你选择。没有匹配时，保存设置会在所选文件夹下新建 `StarMDSync`。也可以直接选择现有的 `StarMDSync`。每台电脑各选一次，指向同一个同步目录即可。

**从 v1.0.0 升级**时，请先关闭各台电脑上的旧版，把原来的 `Vault同步` 文件夹改名为 `StarMDSync`，等云盘同步完成后在新版中选中它。已有的本机阅读记录仍保留。

同步索引包含文件绝对路径、UID、内容摘要、分类、打开次数、时间和阅读位置，不含笔记正文。只有两台电脑上的笔记**绝对路径和文件内容的 SHA-256 都相同**时才合并记录。原文由文件所在位置的同步服务管理。可随时在设置中选择「仅本机」停止同步。

更多细节请参阅[使用说明](docs/guide.md)、[构建与测试步骤](BUILD.md)和[第三方许可](ThirdPartyNotices.txt)。
