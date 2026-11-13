# 固定 OCR 合成集评估工具

本工具编译链接实际生产 OcrService.cs，使用相同的锁定 RapidOcrNet 依赖和模型；不显示窗口、读取桌面、访问剪贴板或连接网络。源码按项目 GPL-3.0-or-later 提供；字体使用宿主系统已有 Microsoft YaHei、Segoe UI 和 Consolas，不分发字体文件。

冻结数据集位于 docs/evidence/ocr-corpus-v1（8 张）与 ocr-corpus-v2（22 张，含不同字体、小字、倒置、混合方向和纯数字）。评估前校验所有图片哈希，使用同一冻结输入；生成模式拒绝覆盖已有非空目录。报告包含生产 OCR 源码哈希、模型哈希、数据清单哈希、字体哈希、环境、每例实际文本、像素框、置信值、错/漏/多字及行顺序差异。

在项目根目录运行：

```powershell
$env:DOTNET_CLI_HOME='E:\CHATGPT\.dotnet-home'
$env:NUGET_PACKAGES='E:\CHATGPT\.nuget\packages'
$env:NUGET_HTTP_CACHE_PATH='E:\CHATGPT\.nuget\http-cache'
$env:NUGET_PLUGINS_CACHE_PATH='E:\CHATGPT\.nuget\plugins-cache'
$env:NUGET_SCRATCH='E:\Codex\Temp\NuGetScratch'
$env:TEMP='E:\Codex\Temp'
$env:TMP=$env:TEMP
& 'E:\Codex\Programs\dotnet\dotnet.exe' run --project tests/OcrCorpus -c Release -- --evaluate 'E:\CHATGPT\2026-10-28\new-chat-2\outputs\JieTuTie\docs\evidence\ocr-corpus-v1'
```

同一 --evaluate 命令也接受 v2 目录。v2 字体指纹保留为映射，不把多字体误写为单字体；--generate 生成 v1；--generate-v2 在新的 E: 目录生成 22 张 v2；均拒绝覆盖非空目录，旧固定输入保持不变。评估进程以 BelowNormal 优先级运行，耗时不作为应用性能验收。报告另记录 ReadingOrderCorrected，文字差异仍原样保留。

输出写入数据集下新的 UTC 时间命名 runs 子目录，保留以前记录。需要重建自制图片时用 `--generate` 加一个新的 E: 目录，不能覆盖冻结集。不同 Windows/字体栅格化可能得到不同输入像素，比较时应继续使用冻结图片。

CER 按 Unicode NFC、去 Unicode 空白后计算标量编辑距离，保留大小写及标点；每例期望字符数为分母，空白图单独观察误检，CER 可以超过 1。距离回溯以匹配、替换、删除、插入为依次选择规则，同等最小距离可能存在其他错误分解。度量的 6 项自检覆盖错/漏/多字、空串、补充平面字符和 NFC/空白；度量失败、输入校验失败、模型不可用或推理异常返回非零。

识别差异均保留为评估结果，不改写成“全部识别通过”。当前没有根据这组小型合成集建立正式版准确率门槛；不能把程序正常结束等同于逐字识别通过，也不能据此替代真实截图、点击复制或物理断网验收。


同宿主额外重生成曾有一张 Consolas 图片出现 4 个通道值差异，字体指纹和文字区域一致，原因尚未确定；未将字节复现写成通过。版本比较必须使用原始冻结图片及其 SHA-256，不能以重新生成的同名文件替换。记录见 ../../docs/evidence/ocr-corpus-v2-regeneration-0.6.32.json。
