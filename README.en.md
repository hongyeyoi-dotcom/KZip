<div align="center">
  <img src="docs/images/kzip.png" width="88" alt="KZip">
  <h1>KZip</h1>
  <p>A Windows archive manager with a Simplified Chinese interface.</p>
  <p><a href="README.md">简体中文</a> · Windows x64 · C# · .NET 9 · Windows Forms · MIT</p>
  <p><a href="https://github.com/hongyeyoi-dotcom/KZip/releases/download/v1.6.8/KZip-Setup-1.6.8.0.exe"><strong>Installer</strong></a> · <a href="https://github.com/hongyeyoi-dotcom/KZip/releases/download/v1.6.8/KZip-1.6.8-win-x64.zip"><strong>Portable ZIP</strong></a> · <a href="https://github.com/hongyeyoi-dotcom/KZip/releases/download/v1.6.8/SHA256SUMS.txt"><strong>SHA-256</strong></a></p>
</div>

![KZip archive browser showing a nested folder](docs/images/browser.png)

Drop an archive into KZip to browse it, or drop files and folders to create a new archive. Navigate the folder tree, search the current directory with **Ctrl + F**, preview files and extract a selection.

Smart extraction keeps a single top-level item next to the archive. If there are several items, KZip groups them in a new folder and adds a number when the directory name is taken.

KZip also supports ZIP editing, integrity tests, ZIP repair attempts, joining split files, optional Explorer integration and seven built-in themes.

## Windows downloads

The [v1.6.8 release](https://github.com/hongyeyoi-dotcom/KZip/releases/tag/v1.6.8) includes an installer and a portable ZIP. Both are unsigned, include the .NET runtime and 7za, and use the Windows user profile for settings. Check the SHA-256 list before use. For the ZIP, extract the entire folder before launching KZip.exe.

## Build from source

Install the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) on Windows x64 and run the following in PowerShell.

```powershell
git clone https://github.com/hongyeyoi-dotcom/KZip.git
cd KZip
dotnet run --project KZip.csproj -c Release
```

Run the smoke tests or produce a self-contained local build with the commands below. Keep the entire output directory together.

```powershell
dotnet run --project tools/SmokeTests -c Release
dotnet publish KZip.csproj -c Release -r win-x64 --self-contained true -o artifacts/win-x64
```

## Format support

The base build creates ZIP, TAR and single-file GZip archives. It can browse and extract supported ZIP, ZIPX, 7Z, RAR, TAR and GZip files. Support depends on the compression method used.

When building from source, supply optional external tools separately. Put 7za.exe in `third_party/7zip/` before building to enable encrypted ZIP and 7Z creation. Some disk images require the full 7-Zip CLI and its matching DLL. RAR creation requires a local Rar.exe installation. See the [engine reference](docs/engines.md) for paths and other formats.

## Contributing

[Report a bug](https://github.com/hongyeyoi-dotcom/KZip/issues) with a minimal example and your Windows and KZip versions. Remove private filenames and paths. Never upload passwords or personal archives.

KZip is distributed under the [MIT License](LICENSE). Third-party components retain their own licenses.
