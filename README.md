# 截图钉 · JieTuTie

[官方产品页 / Official website](https://ideorin.com/software/jietutie/) · [使用教程：把截图钉在旁边，对照抄录两行文字](https://ideorin.com/help/jietutie/)

截图、标注，随手贴。由一念开物 · IDEORIN 出品。

原名截图贴。Windows x64 桌面截图工具，使用 C#、WPF、.NET 10 和 Win32。应用代码按 **GPL-3.0-or-later** 开源，图标与第三方组件的许可分别保留。

当前为 **1.0.0 正式版（单屏）**：已在 Windows 11 x64 26100.1742、1920×1080、100% 缩放的虚拟机单屏配置上完成 M0–M4 验收，双屏与其他缩放尚未验证。截图、标注、贴图、离线 OCR 和纵向长截图已有实现。真实使用、性能、安装及视觉的放行条件见 [发行状态](docs/RELEASE_STATUS.md)。

## 已实现的功能

- 区域与可见窗口截图，选区微调和快捷键冲突反馈。
- 矩形、椭圆、箭头、文字、画笔、编号、高亮、马赛克与实色遮挡；选择、移动、缩放、裁剪和撤销重做。
- PNG/JPEG 保存、图像复制、导入与桌面贴图。
- 可选截图挂架，点击复用当前会话截图，右键贴图或编辑。交互参考 [图绳 PicRope](https://github.com/Renly1994/PicRope)。
- 随完整包提供的本地中英文 OCR 模型；识别结果随图像修订失效。
- 单区域静态内容的纵向长截图、暂停继续、已确认部分保存。

窗口截图读取可见桌面像素。OCR 为文本行粒度。长截图需避开固定栏、动画、多个滚动区和大幅跳动；实际支持的应用名单尚待验收。马赛克是视觉效果，保密内容应使用实色遮挡。

应用核心处理不联网，不含账号、广告、遥测、自动上传或云 OCR。运行时不自动下载模型。开发者恢复 NuGet 或重新获取模型需要网络。

## 从源码开始

需要 Windows x64、PowerShell 7 和固定的 .NET SDK **10.0.402**。当前维护脚本按项目约定将工具、缓存、临时文件和输出放在 **E:**；没有 E: 的环境不在本轮脚本验证范围内。

```powershell
# 在 E: 下解压或克隆本仓库，使用 PowerShell 7。
pwsh -File .\scripts\Test-Contributor.ps1 -Suite Core

# 本地 OCR 与从未显示的 WPF 对象集成检查。
pwsh -File .\scripts\Test-Contributor.ps1 -Suite Full
```

这些命令不启动产品窗口、不采集桌面、不读写系统剪贴板，不执行安装器，也不生成发行包。完整步骤、固定模型和工具说明见 [开源构建说明](docs/BUILD_OPEN_SOURCE.md)。

2026-11-13 已完成同宿主新克隆源码的应用构建及四组后台检查，范围与结果见 [源码检查记录](docs/SOURCE_CHECK_20261113.md)。远程 CI 与干净 Windows 另行验收。

已有便携候选的使用与第一轮实测步骤见 [单屏验收指南](docs/SINGLE_SCREEN_ACCEPTANCE.md)。当前源码树不存放历史二进制、原始桌面截图或私有验收日志。

## 参与开发

先读 [贡献指南](CONTRIBUTING.md)、[项目约定](AGENTS.md) 和 [正式版路线](docs/ROADMAP.md)。优先处理可复现的单屏问题、OCR 首次加载与热态性能、真实源应用长截图、安装生命周期和视觉/可访问性。

[上游调研与复用计划](docs/OPEN_SOURCE_REUSE.md) 记录 ShareX、Greenshot 和 Text Grab 的确切源码快照、可参考模块与边界。引入上游代码时须保留对应许可证、版权和修改说明，并对截图贴自己的样例验证。

[后台检查工作流](.github/workflows/background-checks.yml) 仅供维护者手动触发，需预先配置专用 Windows x64 / E: runner；尚未建立远程成功运行记录。真实桌面验收单独排期。

## 许可与安全问题

- 自有应用代码：[GPL-3.0-or-later](LICENSE)。
- 原图标与规划资产：[CC0 声明](LICENSE-ASSETS.txt)。
- 库、运行时及 OCR 模型：[依赖清单](DEPENDENCIES.md)、[第三方声明](THIRD_PARTY_NOTICES.md)。
- 安全问题与隐私相关报告：[SECURITY.md](SECURITY.md)。

GPL 允许按其条款使用、修改和再分发，包括商业使用。再分发者须履行源码及许可义务。用户截图和识别内容的权利不因应用许可证而改变。

JieTuTie is a local-first Windows screenshot, annotation, pinning and offline OCR utility. Version 1.0.0 passed single-display acceptance (M0–M4) on Windows 11 x64 build 26100.1742 at 1920x1080 and 100% scale in a virtual machine; other displays, scales and multi-monitor setups are not yet validated.
