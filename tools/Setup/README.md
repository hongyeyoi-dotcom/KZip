# Windows 安装器

该工程复用主程序图标和控件。请在仓库根目录使用 PowerShell 7。发布到公开渠道前请准备好许可证、第三方声明和可选引擎，并检查目录中没有测试数据、调试符号或本地配置。

下列命令在全新的输出目录生成自包含版本并制作安装包。安装器使用根目录直接包含 KZip.exe 的 ZIP。

```powershell
dotnet publish KZip.csproj -c Release -r win-x64 --self-contained true -p:DebugType=None -o artifacts/app
Copy-Item -LiteralPath LICENSE -Destination artifacts/app
$payload = Join-Path $PWD 'artifacts/payload.zip'
[IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path artifacts/app).Path, $payload)
dotnet publish tools/Setup/KZipSetup.csproj -c Release -r win-x64 -p:PayloadFile=$payload -p:Version=1.6.8 -p:DebugType=None -o artifacts/setup
$hash = (Get-FileHash -LiteralPath $payload).Hash
$p = Start-Process -FilePath artifacts/setup/KZipSetup.exe -ArgumentList '--verify-payload',$hash -Wait -PassThru -WindowStyle Hidden
if ($p.ExitCode -ne 0) { throw '安装器载荷验证失败' }
```

校验模式会核对安装包内嵌 ZIP 的 SHA-256 并退出，不安装程序、不创建快捷方式、不修改文件关联。
