# KCL PRO（Klain Craft Launcher Pro）

KCL PRO 是基于 PCL 2.13.0.1 的 WPF 液态玻璃改版启动器：实时 GPU 液态玻璃、6 款默认动态壁纸、3D 皮肤展示、KCL Hub 扩展工具、陶瓦联机、Mod / 整合包 / 资源包管理，以及 **GitHub 自动更新**。

> 当前版本：**V1.3.4**（丝滑启动入场动画 + 全版本自动更新通道）。
> 历史版本（如 `v1.3.1`）的 Release 与安装包永久保留在 [Releases](https://github.com/KAZE17-NL/KCLPro/releases)，不会删除或覆盖。
> V1.3.1 及以上版本会在启动后自动检测最新清单并后台升级；V1.3.0 及更早版本不含内置 GitHub 更新模块，需要手动下载一次 `KCLPro_Setup.exe` 安装，之后即可自动接收后续更新。

## 仓库内容

| 目录 | 说明 |
| --- | --- |
| `src/KclGlass/` | 注入式核心组件 `KclGlass.dll` 的完整 C# 源码（.NET Framework 4.8） |
| `assets/` | 图标、默认壁纸、6 款动态壁纸（3 款 webm + 3 款 mp4）及海报图 |
| `out/Plain Craft Launcher.exe` | 编译 `KclGlass` 所引用的 PCL 2.13.0.1 宿主程序 |
| `installer/Installer.cs` | KCL PRO 安装程序源码（内含 `payload.zip` 解包与校验） |
| `installer/KclUpdater.cs` / `KCLProUpdater.exe` | 后台更新器：等待启动器退出后覆盖安装、备份并清理 |
| `update/manifest.json` | 最新版本清单（版本号、更新日志、payload 地址与 SHA-256） |
| `scripts/build.ps1` | 一键编译更新器、KclGlass、payload 与签名安装包 |

> 代码签名证书的私钥（`.pfx`）不会提交到仓库；仅保留 `.cer` 公钥证书。

## 自动更新机制

`src/KclGlass/KclAutoUpdate.cs` 在每次启动后 3.5 秒于后台线程执行：

1. 请求 `https://github.com/KAZE17-NL/KCLPro/releases/latest/download/manifest.json`（失败时回退到 `raw.githubusercontent.com/.../main/update/manifest.json`）。
2. 将清单中的 `version` 与本地 `PCL\KCLPro.json` 的 `version` 做数字版本比较。
3. **没有新版本**：静默结束，不打扰用户。
4. **有新版本**：后台下载 `payloadUrl` 指向的 `KCLPro_payload.zip` 到 `%LOCALAPPDATA%\KCLPro\updates\`，校验清单中的 `payloadSha256`。
5. 将内嵌的 `KCLProUpdater.exe` 释放到更新目录并启动，等待当前启动器所有进程退出。
6. 用户关闭启动器后，更新器自动备份旧核心文件（`%LOCALAPPDATA%\KCLPro\backup\`）、解压 payload 覆盖安装目录、清理临时文件；下次打开即为新版本。
7. 手动点击「设置 → 关于 → 检查更新」会走同一套 GitHub 检查/下载逻辑，并给出 Toast 提示。

## 构建

环境：Windows、.NET 8 SDK（用于 `dotnet build`）、.NET Framework 4.x `csc.exe`、KCL PRO 签名证书（`Cert:\CurrentUser\My` 中主题包含 `KCL PRO`）。

```powershell
# 1) 编译更新器
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ `
  /out:installer\KCLProUpdater.exe /r:System.dll /r:System.Core.dll `
  /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll installer\KclUpdater.cs

# 2) 编译 KclGlass.dll
dotnet build src\KclGlass\KclGlass.csproj -c Release

# 3) 汇编 payload 与安装包（详见 scripts/build.ps1）
```

## 发布新版本（GitHub Release）

1. 修改 `PCL\KCLPro.json`、`KclProTools.VersionText` 与 `installer\Installer.cs` 中的版本号，例如 `V1.3.4`。
2. 运行 `scripts/build.ps1 -Version V1.3.4` 生成签名的 `KCLPro_安装包.exe`、`payload.zip`（`KCLPro_payload.zip`）并更新 `update/manifest.json`。
3. 创建 tag 为 `v1.3.4` 的**新** GitHub Release（不要删除、覆盖或改成 draft 任何历史版本），上传以下三个资源：
   - `KCLPro_payload.zip`（自动更新下载的覆盖包）
   - `KCLPro_Setup.exe`（新手安装包）
   - `manifest.json`（内容同步提交到 `main` 分支的 `update/manifest.json`）
4. 确认新 Release 为 Latest 且非 prerelease；`releases/latest/download/manifest.json` 与 `main/update/manifest.json` 均指向新版本。
5. 已安装客户端（V1.3.1 及以上）会在下次启动时自动检测并静默完成更新；更新器只改写配置中的 `version`，主题、自定义主色、公告、壁纸与账号配置保持不变。

## 上游与致谢

- 宿主：Plain Craft Launcher 2（PCL 2.13.0.1）
- KCL PRO 二创者：KAZE17（`github.com/KAZE17-NL`）