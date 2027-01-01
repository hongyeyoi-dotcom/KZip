# 压缩引擎与依赖

[返回首页](../README.md)

## 源码构建

`dotnet restore` 从 NuGet 还原以下直接依赖。基础 ZIP、TAR、GZip 的创建和解压无需额外下载命令行工具。

| 包 | 版本 | 项目中的用途 | 包元数据中的许可 |
| --- | --- | --- | --- |
| [SharpCompress](https://www.nuget.org/packages/SharpCompress/0.50.7) | 0.50.7 | 读取压缩包、遍历条目与解压 | MIT |
| [System.Management](https://www.nuget.org/packages/System.Management/9.0.0) | 9.0.0 | Windows 管理接口和可选卷影副本功能 | MIT |

如需核对间接依赖，请运行 `dotnet list KZip.csproj package --include-transitive`。

## 可选组件

按需从各自项目获取 Windows x64 工具。把文件放在下表所示的项目相对路径，再重新生成 KZip。也可以将相同的目录结构放到已生成的 `KZip.exe` 旁边。

| 功能 | 相对路径 | 来源 |
| --- | --- | --- |
| 7Z 创建、加密 ZIP、分卷和常见格式兼容解压 | `third_party/7zip/7za.exe` | [7-Zip Extra](https://www.7-zip.org/download.html) |
| 7Z 精简后备工具 | `third_party/7zip/7zr.exe` | [7-Zip](https://www.7-zip.org/download.html) |
| ISO、WIM 等镜像和其他扩展格式 | `third_party/7zip/7z.exe` 与同版本的 `7z.dll` | [7-Zip 完整版](https://www.7-zip.org/) |
| 7Z 自解压模块 | `third_party/7zip/7z.sfx` | [7-Zip](https://www.7-zip.org/) |
| ZPAQ 归档 | `third_party/zpaq/zpaq64.exe` | [ZPAQ](https://mattmahoney.net/dc/zpaq.html) |
| Brotli 单文件压缩 | `third_party/brotli/brotli.exe` | [Brotli](https://github.com/google/brotli) |
| RAR 创建 | 由 KZip 查找本机安装的 `Rar.exe` | [WinRAR](https://www.rarlab.com/) |

只安装完整版 7-Zip 时，创建加密 ZIP 仍需单独放置 `7za.exe`。如已有对应工具，可以运行 `dotnet run --project tools/SmokeTests -c Release`，检查输出中是否出现 `Encrypted ZIP round trip OK`。

`third_party/` 默认不纳入版本控制。KZip 的 MIT 许可证覆盖项目原创内容。外部工具、依赖和运行时各有自己的许可证。制作分发包前，请核对所用版本的授权条款并保留所需的声明。
