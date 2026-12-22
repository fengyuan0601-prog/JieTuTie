# 开源源码的独立构建

## 固定环境

- Windows x64，PowerShell 7。
- .NET SDK 10.0.402；global.json 禁止滚动升级。SDK 默认路径 E:\Codex\Programs\dotnet\dotnet.exe。
- 发布运行时 10.0.13，应用依赖和传递依赖使用仓库 lock 文件。
- 安装器需要 NSIS 3.04，默认路径 E:\Codex\Programs\JieTuTie-NSIS-3.04\nsis-3.04\makensis.exe。后台检查不需要它。
- 工具、仓库、缓存、临时文件及输出位于 E:；本机规则完整保留在 AGENTS.md。

脚本不会安装工具、改系统目录或自动使用 C:/D: 代替 E:。使用其他 E: SDK 路径时传入 -Dotnet。预先准备环境，当前检查没有验证另一套工具链。

## 检查新检出的源码

在 E: 的新目录检出或解压源码后运行：

```powershell
pwsh -File .\scripts\Test-Contributor.ps1 -Suite Core
pwsh -File .\scripts\Test-Contributor.ps1 -Suite Full
```

Core 先检查环境、以锁定依赖构建应用，再运行核心和合成平台检查。Full 再加真实本地模型 OCR 和从未显示的 WPF 对象集成检查。测试是返回非零失败码的实际控制台程序。

脚本按进程设置 .NET 用户目录及 NuGet 全局包、HTTP、插件和临时缓存到 E:。报告与日志默认保存在 E:\Codex\Temp\JieTuTie-contributor-<唯一值>，不会生成产品发行包、启动产品窗口、访问桌面/剪贴板或执行安装器。原生 OCR 可能耗时较长；它的耗时不等于目标性能验收通过。

完整模型随仓库源码保留，models/models.lock.json 固定来源、大小和 SHA-256。如缺失，可由开发者运行 scripts/Fetch-OcrModels.ps1 按已固定地址重新获取；这是显式联网准备步骤，产品运行不会调用它。第三方许可见 DEPENDENCIES.md 与 THIRD_PARTY_NOTICES.md。

## 调试与打包

用 IDE 打开 src/JieTuTie.App/JieTuTie.App.csproj。实际运行会创建窗口并注册托盘/快捷键，使用共享桌面前先安排好实测时段。

发行脚本 scripts/build.ps1 使用测试、锁定还原、自包含发布和可选 NSIS 打包。构建时用 -Version 指定明确的版本。待验收包从选定的 Git 文件构建，工作日志、历史桌面证据和现有发行包留在维护工作区。需要新发行时为实际改动指定新的版本号。

```powershell
# 只在需要新发行时，填入实际新版本号；不是本次开源检查命令。
# pwsh -File .\scripts\build.ps1 -Version <新的预览版本> -SkipInstaller
```

本仓库不包含历史 dist、私有工作日志和实际桌面截图。只保留 tests 引用的自制 OCR/PNG/编码样本。历史冻结报告仍在维护工作区保存，不能由缺失的桌面实测结果推断正式版通过。

## GitHub 后台工作流

.github/workflows/background-checks.yml 只提供 workflow_dispatch，使用维护者预先配置的 self-hosted / Windows / X64 / jietutie-e 专用 runner。仓库及 runner 工作目录必须都在 E:，SDK 已安装。它不安装 runner、不注册服务、不自动执行外部 PR，也不运行桌面或安装验收。

工作流尚未在远程执行。它的成功只证明该次后台检查范围；正式发布仍按 RELEASE_STATUS.md 的实际验收条件。

### 正式发行准备

[1.0.0 已发布](RELEASE_STATUS.md)。以下为当时的 PowerShell 7 构建示例，从项目根目录运行。后续发行请换用新版本号，保留已发布的附件及校验值。

```powershell
./scripts/build.ps1 -Version 1.0.0 -PrepareFormal
```

该入口使用锁定依赖并运行后台检查，生成本地便携包、源码包和安装器，核对安装器版本及便携文件哈希。结果和 SHA-256 清单写入同一个 E 盘构建暂存目录，具体路径见脚本输出。BUILD_INFO.json 将此阶段标识为 release-candidate。1.0.0 放行后保留了这个字段和源码包内较早的文档，核实发行状态请对照发布页的 SHA256SUMS.txt。发行候选仍需按对应二进制和实际机器配置完成 M0–M4。后台构建和同机重建不能替代最终实机放行。准备入口没有自动复制到 dist、公开发布或执行安装器的操作。

### 放行前核对实机记录

完成实机验收后，运行 verify-formal-acceptance.ps1，参数 Artifacts 指向准备入口生成的 artifacts 目录，Acceptance 指向实机 JSON 记录。记录包含数字 version、以三个发版文件名为键的 artifacts SHA-256 字典、configurations 数组。每组配置包含 os（Windows 11 x64）、build（实际构建号）、resolution（例如 1920x1080）、scale（例如 125%），以及 milestones。milestones 的 M0 到 M4 分别记录 status 和 evidence，实测通过后填 passed，并在 evidence 说明测试环境、步骤、结果和未测范围。

从 2.0 起，每阶段还需要一个非空 files 数组。将原始记录放在验收 JSON 同级的 evidence 目录里。每项填写相对路径 path（如 evidence/m1-save.png）和该文件的实际 sha256。仅接受该目录直接包含的非空普通文件，同一阶段不能重复引用同一文件。脚本会核对文件与摘要。维护者还需确认文件内容确实来自当前候选构建，且足以证明该配置下相应的功能通过。1.0 原始记录沿用原格式。

核对脚本只读检查版本、包内发行候选状态、配置、记录完整性和三件产物的哈希。它不会运行安装器、生成实机证据或对外发布。实机证据须由实际操作者记录和核实。
