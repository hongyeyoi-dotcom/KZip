<div align="center">
  <img src="docs/images/kzip.png" alt="KZip" width="92">
  <h1>KZip 压缩管理器</h1>
  <p><strong>像浏览文件夹一样打开压缩包，只解压需要的内容。</strong></p>
  <p>Windows x64 · C# · .NET 9 · Windows Forms · MIT</p>
  <p><a href="#快速开始">快速开始</a> · <a href="#格式支持">格式支持</a> · <a href="docs/engines.md">可选引擎</a> · <a href="CONTRIBUTING.md">参与开发</a> · <a href="README.en.md">English</a></p>
  <p><a href="https://github.com/hongyeyoi-dotcom/KZip/releases/download/v1.6.8/KZip-Setup-1.6.8.0.exe"><strong>下载安装版</strong></a> · <a href="https://github.com/hongyeyoi-dotcom/KZip/releases/download/v1.6.8/KZip-1.6.8-win-x64.zip"><strong>下载便携版</strong></a> · <a href="https://github.com/hongyeyoi-dotcom/KZip/releases/download/v1.6.8/SHA256SUMS.txt"><strong>校验值</strong></a></p>
</div>

![KZip 首页，展示拖放区域、最近打开的压缩包和常用工具](docs/images/home.png)

KZip 是一款面向 Windows 的中文桌面压缩管理器。把压缩包拖进窗口就能查看目录，拖入普通文件或文件夹就能开始打包。浏览大型素材包时，可以从左侧目录树进入子目录，搜索当前目录，再单独提取需要的文件。

## 日常使用

- **智能解压**　如果 `照片.zip` 中只有一个「照片」文件夹，就直接解到压缩包旁边。如果里面散放着多张图片，KZip 会新建「照片」文件夹归拢它们。遇到同名目录会自动编号。
- **浏览与预览**　查看文件大小、压缩后大小、修改时间及压缩方法，选中文本或图片预览内容。按 `Ctrl + F` 搜索当前目录。
- **创建与编辑**　选择压缩级别、按文件分别打包，或向已有 ZIP 添加和删除条目。可选引擎提供加密、分卷和 7Z 自解压功能。
- **检查与修复**　测试压缩包完整性，从 `.001` 开始合并分卷，尝试把受损 ZIP 中仍可读取的内容写入新文件。请保留原件直至确认结果。
- **桌面集成**　在设置中选择资源管理器右键菜单和文件关联。外观提供靛蓝、琥珀、极夜、墨蓝圆润、暮紫、山茶和松石七套主题。

![从目录树进入项目素材压缩包中的品牌设计和应用图标文件夹](docs/images/browser.png)

## 快速开始

[下载 Windows x64 开源版](https://github.com/hongyeyoi-dotcom/KZip/releases/tag/v1.6.8)。安装版带有安装向导。便携版请完整解压，保留文件夹结构，双击其中的 `KZip.exe`。两者均自带 .NET 运行时和 7za，不需要安装 SDK。便携版仍会把设置和最近使用记录保存在 Windows 用户配置目录中。

此版本未做代码签名。请核对下载来源和 SHA-256 校验值。安装或更新前请关闭正在运行的 KZip，使用空文件夹或现有 KZip 安装目录。

### 从源码构建

请在 **Windows x64** 上安装 [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)。可以下载 [main 分支源码包](https://github.com/hongyeyoi-dotcom/KZip/archive/refs/heads/main.zip) 并解压，在含有 `KZip.csproj` 的目录打开 PowerShell，运行以下命令。

```powershell
dotnet run --project KZip.csproj -c Release
```

首次运行会还原 NuGet 依赖。习惯使用 Git 的开发者也可以直接克隆仓库。

```powershell
git clone https://github.com/hongyeyoi-dotcom/KZip.git
cd KZip
dotnet build KZip.csproj -c Release
dotnet run --project tools/SmokeTests -c Release
```

如需生成带 .NET 运行时的本地版本，请运行以下命令，完成后启动 `artifacts\win-x64\KZip.exe`。移动程序时请保留整个输出目录。

```powershell
dotnet publish KZip.csproj -c Release -r win-x64 --self-contained true -o artifacts/win-x64
```

## 格式支持

| 格式 | 基础构建 | 可选扩展 |
| --- | --- | --- |
| ZIP / ZIPX | 浏览、解压、创建普通 ZIP 兼容包，支持编辑 ZIP | 加密 ZIP、分卷需要 7za |
| TAR / GZip | 创建、浏览和解压，GZip 创建时适用于单个文件 | 复合格式可尝试兼容解压 |
| 7Z | 浏览和解压支持的条目 | 创建、编辑和自解压需要 7-Zip 组件 |
| RAR | 浏览和解压支持的条目 | 创建需要本机的 Rar.exe |
| XZ、CAB、ISO、WIM 等 | 需另配引擎 | 兼容解压，镜像等格式需要完整版 7-Zip |
| ZPAQ / BR | 需另配引擎 | 分别使用 ZPAQ 和 Brotli，BR 压缩单个文件 |

同一扩展名下可能存在多种压缩方法，实际兼容性取决于引擎和文件内容。源码仓库不附带第三方可执行文件，发布包另含 7za。[查看组件清单与放置位置](docs/engines.md)。

## 快捷键

| 操作 | 快捷键 | 操作 | 快捷键 |
| --- | --- | --- | --- |
| 打开压缩包 | `Ctrl + O` | 新建压缩包 | `Ctrl + N` |
| 解压到 | `Ctrl + E` | 测试压缩包 | `Ctrl + T` |
| 搜索当前目录 | `Ctrl + F` | 返回首页 | `Ctrl + W` |

## 反馈与许可

欢迎通过 [Issues](https://github.com/hongyeyoi-dotcom/KZip/issues) 反馈可复现的问题或提出建议。提交前请遮盖个人路径和文件名。涉及敏感信息时请先阅读[安全反馈指南](SECURITY.md)。

KZip 的原创代码与项目资源采用 [MIT 许可证](LICENSE)。第三方依赖见[组件说明](docs/engines.md)。
