# 可加速开发的上游参考

核查日期：2026-11-13。以下为读取的上游确切提交，不是“最新版已验证”承诺。它们没有在本机启动，也没有直接替换截图贴的生产模块。当前自有应用代码为 GPL-3.0-or-later；引入任何文件仍须逐文件核对版权与许可。

| 上游 | 读取的确切快照 | 可参考内容 | 本项目决策 |
| --- | --- | --- | --- |
| ShareX | 81507974a3a14cbcd4b7135654599d28f423189e | 滚动捕获、重叠拼接、固定栏忽略和剪贴板格式 | 用于具体反例的实现对照，保留截图贴的手动滚动/暂停与输出遮挡语义 |
| Greenshot | 4637cbc7dc0a22368191bc2df82c07e5926d657f | 截图 OCR 的检测尺寸、原像素识别、内存策略及剪贴板持锁时间 | 优先对照本项目首次加载、检测/识别耗时和资源；本轮不换模型、不添加运行时下载 |
| Text Grab | f0345015dcabf572453568addfcecc64abfc1c16 | OCR 文本行组合，以及后台/实际桌面/安装/显示能力分开验收 | 已采用分开记录证据范围的组织方式，提供自己的手动后台工作流；未接入其交互 runner |

## ShareX：长截图与输出

已读取 [ScrollingCaptureManager.cs](https://github.com/ShareX/ShareX/blob/81507974a3a14cbcd4b7135654599d28f423189e/ShareX.ScreenCaptureLib/ScrollingCaptureManager.cs)、[WindowsClipboard.cs](https://github.com/ShareX/ShareX/blob/81507974a3a14cbcd4b7135654599d28f423189e/ShareX.HelpersLib/Helpers/WindowsClipboard.cs) 和 [PaddleOCREngine.cs](https://github.com/ShareX/ShareX/blob/81507974a3a14cbcd4b7135654599d28f423189e/ShareX.OCR/PaddleOCREngine.cs)。

滚动模块管理前后帧、匹配和结果释放；剪贴板模块明确处理 owner、格式和有限重试。当前读取分支含 Avalonia/Skia 依赖，整体移植会增加适配和回归成本。截图贴已有 WPF 编辑与边界保护，应先把自制反例映射到 ScrollStitcher/ClipboardService，再选取确实需要的实现。上游自动滚动、网络上传等行为不因此加入本项目。

[根许可证](https://github.com/ShareX/ShareX/blob/81507974a3a14cbcd4b7135654599d28f423189e/LICENSE.txt) 为 GPLv3 文本，部分所读文件头另写 GPL 2 或更高版本；直接复用时保留对应文件头并逐项登记，不能只看仓库页面标签。

## Greenshot：OCR 对照的优先方向

已读取 [RapidOCR 设计说明](https://github.com/greenshot/greenshot/blob/4637cbc7dc0a22368191bc2df82c07e5926d657f/docs/vNext/rapid-ocr.md) 与 [ClipboardService.cs](https://github.com/greenshot/greenshot/blob/4637cbc7dc0a22368191bc2df82c07e5926d657f/src/Greenshot.Base/Core/ClipboardService.cs)。

其说明区分检测尺寸和原图识别，并描述截图过度放大、原生缓冲和 ONNX arena 的取舍。这些是上游条件下的结果，不能把其耗时或内存数字套用到截图贴。截图贴仍用已固定的 PP-OCRv5/RapidOcrNet，且保留方向纠正需求。下一步应在同负载、同输入和同模型下分段测量，先记录质量/行框/取消与遮挡，再决定是否修改。

剪贴板实现把编码放在打开之前、解码放在关闭之后。截图贴的图像输出已有 PNG/DIB 路径，仍需目标应用的实际粘贴验收；不能为参考引入上游下载 HTML 图片的网络行为。

[许可证](https://github.com/greenshot/greenshot/blob/4637cbc7dc0a22368191bc2df82c07e5926d657f/LICENSE) 和所读服务文件声明 GPLv3 或更高版本；其 OCR 模型与库分别保留 Apache/MIT 等原许可。

## Text Grab：独立验收与贡献入口

已读取 [OCR 文本组合](https://github.com/TheJoeFin/Text-Grab/blob/f0345015dcabf572453568addfcecc64abfc1c16/Text-Grab.Core.Windows/Utilities/OcrUtilities.cs)、[专用交互验收工作流](https://github.com/TheJoeFin/Text-Grab/blob/f0345015dcabf572453568addfcecc64abfc1c16/.github/workflows/interactive-ui.yml) 及 [MIT 许可证](https://github.com/TheJoeFin/Text-Grab/blob/f0345015dcabf572453568addfcecc64abfc1c16/LICENSE)。

其工作流将普通检查、实际系统交互、显示设备和打包生命周期区分，按 runner 的真实能力决定执行范围。本项目仅提供后台工作流，不假定当前用户电脑是交互 runner，不恢复此前拒绝的 Fixture，也不把后台检查替代实际单屏验收。未来如复用 MIT 代码，必须随拷贝保留版权和许可。

## 本轮落实与下一步

本轮新增公开文件范围、贡献与问题模板、独立源码检查入口及手动工作流，未复制上述上游实现代码。当前没有“引入上游后提速”的对照证据。

将候选变成正式版的直接路径仍是：单屏首轮真实闭环 → 同机 OCR 性能与质量 → 实际源应用长截图 → 干净 Windows 安装生命周期与真实视觉。外部项目的稳定性、测试数和性能不能替代截图贴自己的结果。
