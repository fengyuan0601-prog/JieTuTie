# 离线 OCR 实现、模型与来源

核实和测试日期：2026-10-28。模块为真实 CPU ONNX 推理，运行过程没有 HTTP 客户端、自动模型下载、图片临时文件或内容日志。

## 已实现

`OcrService.RecognizeAsync(BitmapSource, revision, token)` 接收最终合成像素；使用显式中文 PP-OCRv5 mobile 检测、方向分类、识别和配套字典。未使用 RapidOcrNet 默认 Latin 识别模型。模型按需加载，最多 4 个 CPU 推理线程，任务串行。所有模型和字典在初始化与首次加载前检查 SHA-256。单图最多 2000 万像素、单边 20000 像素；超过限制提示裁剪，不偷偷缩小并宣称全部识别。

返回文本行和源图像素坐标；RapidOcrNet 负责反算检测缩放和 padding。仅提供文本行边界，不宣称字级精确框。结果带文档修订号，调用方必须拒收过时结果并在修改、关闭时取消。`OcrResult.Excluding` 排除与实色遮挡相交的整行，调用方使用裁剪后的坐标。

## 包依赖

精确 NuGet 版本及 nupkg SHA-256 记录在 `OCR_PACKAGES.json`，完整解析图及内容哈希记录在各项目 `packages.lock.json`。恢复时使用 `--locked-mode`。

| 包 | 版本 | 许可 | 发布内容 |
| --- | --- | --- | --- |
| RapidOcrNet | 4.2.0 | Apache-2.0 | RapidOcrNet.dll；源提交 `708cae2fcb88720e1d891a81b5ee3e8b2bcc139e` |
| Microsoft.ML.OnnxRuntime | 1.29.0 | MIT，附完整第三方声明 | win-x64 ONNX Runtime 原生库 |
| Microsoft.ML.OnnxRuntime.Managed | 1.29.0 | MIT，附完整第三方声明 | Microsoft.ML.OnnxRuntime.dll |
| Clipper2 | 2.0.0 | BSL-1.0 | Clipper2Lib.dll |
| SkiaSharp | 3.119.1 | MIT | SkiaSharp.dll |
| SkiaSharp.NativeAssets.Win32 | 3.119.1 | MIT，Skia 等声明见包内文本 | win-x64 libSkiaSharp.dll |
| System.Numerics.Tensors | 9.0.0 | MIT | System.Numerics.Tensors.dll（以实际发布解析为准） |
| SkiaSharp.NativeAssets.macOS / Linux.NoDependencies | 3.119.1 | MIT，附第三方声明 | NuGet 传递依赖；win-x64 发行不需要其原生文件 |

完整许可证和 NOTICE 保留在 `licenses/OCR/`。RapidOcrNet NOTICE 涵盖 RapidOCR、PdfPig、PContour/PContourNet 来源。包缓存中的原始许可证未重写。发布包需包含该目录。

## 模型溯源

模型均来自 [RapidAI 的 v3.10.0 注册表](https://github.com/RapidAI/RapidOCR/blob/v3.10.0/python/rapidocr/default_models.yaml)。注册表快照保存在 `models/rapidocr-registry-v3.10.0.yaml`。三个 ONNX 文件的 SHA-256 与上游登记值一致；字典使用同一版本注册表中中文识别模型列出的地址，下载后单独固定 SHA-256。完整 URL、大小、校验值见 `models/models.lock.json`。

原始模型分别为 [PP-OCRv5_mobile_det](https://huggingface.co/PaddlePaddle/PP-OCRv5_mobile_det)、[PP-OCRv5_mobile_rec](https://huggingface.co/PaddlePaddle/PP-OCRv5_mobile_rec)、[PP-LCNet_x0_25_textline_ori](https://huggingface.co/PaddlePaddle/PP-LCNet_x0_25_textline_ori)，官方模型卡均列出 Apache-2.0。RapidOCR 注册表与 PaddleOCR 的 Apache-2.0 文本已保留。中文识别字典与模型来自同一个版本分发目录，已用中英数字混排实际识别验证，未用不匹配的 Latin 字典。

本项目直接分发 RapidAI 已转换的 ONNX 文件，本轮没有自行转换权重；因此不会把下载过程描述为“本地转换复现”。重取同一文件运行 `scripts/Fetch-OcrModels.ps1`，脚本按哈希验收，默认写 E:。用户使用完整离线包无需执行脚本，也不需要 Python。

如要重新转换而不是获取已审查的转换件，应从同一版本注册表的 `paddle/PP-OCRv5` 路径获取 inference.json、inference.pdiparams、inference.yml 和配套字典，采用 [Paddle2ONNX 官方转换流程](https://github.com/PaddlePaddle/Paddle2ONNX)。需另行记录转换器/Paddle 的版本、完整命令、opset 和新 SHA-256，并重新执行中文、坐标、取消及遮挡测试。上游注册表没有提供本次 ONNX 每个文件的完整转换命令；当前未声称从 Paddle 权重逐字节复现这些 ONNX 哈希。

## 实际验证与边界

`tests/OcrSmoke` 运行 13 项检查，全部通过。证据在 `docs/evidence/ocr/ocr-smoke.txt` 和两张自制样本 PNG：中文、英文数字、修订号关联、源像素行框、padding 回映射、行与遮挡相交排除、真实遮挡后不识别原文、预先取消、真实推理期间取消、尺寸上限、模型缺失、模型损坏。样本没有个人或企业数据。

测试主机 Windows NT 10.0.26340，.NET 10.0.13，20 逻辑处理器。首次执行加载及识别约 4.4 秒；缓存热态重跑同一合成样本约 0.7 秒，不能当作普遍性能或准确率承诺。测试运行使用完整本地模型，应用推理代码没有联网路径；本轮没有断开实体网卡，也没有执行系统级网络抓包，因此严格断网桌面交互仍标为未测试。手写、复杂表格、多栏、低清、旋转照片未组成代表性准确率测试集。
