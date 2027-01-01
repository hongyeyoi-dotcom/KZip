# 参与 KZip

欢迎提交问题、使用建议和 Pull Request。项目使用 C#、Windows Forms 和 .NET 9，在 Windows x64 上开发和测试。首次编译请参考[快速开始](README.md#快速开始)。

## 报告问题

请说明 KZip 版本、Windows 版本、缩放比例、压缩格式、操作步骤、预期结果和实际结果。压缩或解压失败时，请说明是否使用了可选引擎及其版本。请用新建的示例文件复现，截图前遮挡个人目录、最近记录和文件名。

## 从哪里开始

| 想修改的部分 | 建议先读 |
| --- | --- |
| 启动参数与右键菜单 | `Program.cs`、`ShellIntegration.cs` |
| 主窗口与目录导航 | `MainForm.cs`、`ArchiveBrowser.cs`、`ArchiveTreeView.cs` |
| 压缩、解压与数据校验 | `ArchiveService.cs`、`ArchiveSession.cs`、`ArchiveExtractor.cs` |
| 输出替换与冲突处理 | `AtomicOutput.cs`、`SmartExtract.cs` |
| 外观与高 DPI | `ThemeCatalog.cs`、`WindowChrome.cs`、`WindowMetrics.cs` |

## 提交前检查

```powershell
dotnet build KZip.csproj -c Release
dotnet run --project tools/SmokeTests -c Release
git diff --check
```

冒烟测试在自己的输出目录创建临时样本，覆盖 ZIP、TAR、GZip、中文路径、空目录及防覆盖。缺少 7za 时加密 ZIP 测试会明确显示跳过。

- 修改解压逻辑时，请补充覆盖新增行为的样本和内容校验，并确认取消操作不会损坏已有文件。
- 修改界面时，请用浅色和深色主题检查主窗口及弹窗，尝试进入二级目录、返回上级、缩放窗口以及切换显示比例。
- 一次提交聚焦一个问题，在 Pull Request 中说明改动原因、验证步骤和未覆盖的情况。不要提交真实压缩包、凭据、个人设置、构建产物或第三方程序。
