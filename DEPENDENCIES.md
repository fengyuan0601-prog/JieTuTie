# 依赖与来源登记

适用源码基线为 0.6.0-preview.50。自有应用代码使用 GPL-3.0-or-later。第三方文件使用下列各自许可证。此清单对应 Windows x64 自包含包，精确依赖由随源码的锁文件固定。

| 组件 | 精确版本 | 用途及来源 | 许可/声明 |
| --- | --- | --- | --- |
| .NET SDK | 10.0.402 | 仅构建工具；[微软 .NET](https://dotnet.microsoft.com/download/dotnet/10.0)；global.json 固定 | MIT 及第三方声明；不把整个 SDK 分发给用户 |
| .NET Runtime / Windows Desktop | 10.0.13 | 自包含 CoreCLR、WPF、Windows Forms 运行时 | `licenses/dotnet-10.0.13-LICENSE.txt` 与对应 ThirdPartyNotices |
| RapidOcrNet | 4.2.0 | OCR 封装 | Apache-2.0；原始 LICENSE/NOTICE 位于 licenses/OCR |
| ONNX Runtime | 1.29.0 | CPU 离线模型推理，含 Managed 包 | MIT 及完整第三方声明 |
| Clipper2 | 2.0.0 | 检测框几何处理 | BSL-1.0 |
| SkiaSharp / Win32 native assets | 3.119.1 | OCR 图像处理 | MIT 及 Skia 第三方声明 |
| System.Numerics.Tensors | 9.0.0 | OCR 传递依赖；运行时实际文件以发布包清单为准 | MIT 及第三方声明 |
| PP-OCRv5 mobile 检测/中文识别、方向分类、字典 | RapidOCR v3.10.0 注册表固定文件 | 本地模型；每个文件的 URL、大小、SHA-256 见 models/models.lock.json | Apache-2.0，PaddleOCR / RapidOCR 原文保留 |
| Microsoft Visual C++ Runtime（x64，应用本地） | 14.44.35211 | `onnxruntime.dll` 依赖的 msvcp140、msvcp140_1、vcruntime140、vcruntime140_1；取自 Visual Studio Community 2022 17.14.46 的 `VC\Redist\MSVC\14.44.35112\x64\Microsoft.VC143.CRT`，未修改；SHA-256 见 `src/JieTuTie.App/NativeRuntime/vcruntime.lock.json` | Visual Studio 许可的可分发代码条款；`licenses/Runtime/Microsoft-Visual-C++-Runtime-14.44-NOTICE.txt` |
| NSIS | 3.04 | 仅构建安装器；zlib 压缩路径 | `licenses/NSIS-3.04-COPYING.txt` |
| 截图贴图标及原规划文档 | 用户交接包，2026-10-28 | assets/icons；原始校验表保留 docs/HANDOFF_CHECKSUMS.sha256 | CC0-1.0，详见 LICENSE-ASSETS.txt |

OCR 完整包版本、传递依赖、nupkg SHA-256、来源提交、模型来源和转换范围详见 `docs/OCR_DEPENDENCIES.md`、`docs/OCR_PACKAGES.json`、应用 `packages.lock.json`（测试）/ `packages.win-x64.lock.json`（发行）及 `models/models.lock.json`。包内实际文件和哈希见 `PACKAGE_SHA256SUMS.txt`，发行压缩包/安装器哈希见 `dist/SHA256SUMS.txt`。

不打包商业字体，界面及合成文字使用运行环境已有系统字体。Windows 是运行平台，不以本项目许可证重新许可。没有云 OCR、收费截图 SDK、广告、遥测或登录服务依赖。

开源源码构建见 `docs/BUILD_OPEN_SOURCE.md`；公开仓库与远程检查状态见 `docs/OPEN_SOURCE_PUBLICATION.md`。模型、依赖锁文件及第三方原文随源码保留，历史冻结 source.zip 另行保存在维护工作区，不因仓库整理回写。
