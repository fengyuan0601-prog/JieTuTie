# WPF 集成验证

使用项目引用调用实际应用代码。在 STA 中创建应用但不调用启动逻辑；不显示窗口、不注入桌面输入、不读取或改写剪贴板、不读取用户图片。配置检查只写入测试输出目录内的自制 JSON，不接触用户设置。

覆盖文档修改／撤销／重做／裁剪时清空 OCR 与取消在途任务、贴图更新与输出像素、未提交遮挡保护、标注上限、按钮与下拉框按键、长截图完成或直接保存的等待／取消／失败保留与重试。当前断言数以实际运行输出及 dist 下对应版本的验证记录为准。

编辑器故障回归还覆盖待提交文字的容量失败、关闭、删除、撤销重做、当前样式保留，以及异步复制期间暂停编辑、输出异常和重试。复制服务、保存路径选择与写入回调在这些检查中被替换为进程内的故障或像素接收回调；不会操作真实系统剪贴板或原生文件选择器。这些检查验证实际编辑器状态及渲染输出，不能代替桌面交互验收。

配色检查读取深浅主题实际资源及按钮模板，计算正文、次要文字和普通/主要按钮各状态的对比度，并检查悬停/按下不再减淡活动文字、焦点边框连接对应资源。原始数值写在测试输出的 evidence/ui-contrast.json；没有模拟系统悬停或键盘焦点，完整读屏及桌面可访问性仍待测试。

待复制状态检查还验证编辑器/贴图传给生产复制服务的检查回调：文档修订、遮挡、OCR 结果替换、识别文字修订或关闭会让旧请求失效。服务调用被进程内 TaskCompletionSource 替换；公共重试策略的无原生写入测试位于 PlatformSmoke 的合成模式，不能代替真实系统剪贴板占用验收。

名称检查只创建自身未显示控件的 WPF automation peer，读取名称与帮助文本；不会连接外部 UI Automation、调用真实控件的 Invoke/Focus、显示窗口或注册热键。设置表单采用无原生所有者和注入启动项初始状态的构建方式，不读取实际启动项；测试另断言原生窗口句柄仍为零。结果见输出 evidence/accessibility-names.json；真实读屏、键盘焦点和 Tab 顺序仍需实机验收。

在项目根目录使用已经安装的 .NET 10 SDK：

```powershell
$env:DOTNET_CLI_HOME='E:\CHATGPT\.dotnet-home'
$env:NUGET_PACKAGES='E:\CHATGPT\.nuget\packages'
$env:NUGET_HTTP_CACHE_PATH='E:\CHATGPT\.nuget\http-cache'
$env:NUGET_PLUGINS_CACHE_PATH='E:\CHATGPT\.nuget\plugins-cache'
$env:NUGET_SCRATCH='E:\Codex\Temp\NuGetScratch'
$env:TEMP='E:\Codex\Temp'
$env:TMP='E:\Codex\Temp'
& 'E:\Codex\Programs\dotnet\dotnet.exe' run --project tests/JieTuTie.IntegrationTests -c Integration -- docs/evidence/integration-tests.txt
```

`Integration` 配置使用独立输出目录，避免覆盖正在桌面验证的 Release 程序。测试使用反射读取内部 WPF 状态，未替换生产代码或使用假 OCR 推理结果验证识别率；种入旧结果只用于验证修改事件是否删除旧状态。真正的模型推理由另一个 `OcrSmoke` 项目测试。

这些通过结果不代表真实 IME、鼠标、多显示器 DPI、桌面焦点或跨应用粘贴已经验收。

`--render-ui=E:\...\output` 可输出主页、编辑器、紧凑编辑器和设置的深浅内容渲染。固定使用自制图片、真实本地 OCR，以及注入启动项状态的未显示设置表单；以直接 RenderTargetBitmap 渲染保留实际内容边距，包含 96 DPI 下的尺寸说明。这个选项不显示窗口或原生弹出列表，不是桌面截图。适应窗口检查核对实际测量视口、OCR 操作按钮边界、手动比例保留和源像素/遮挡输出；控件检查核对模板的编辑宿主、配色及程序化选择，实际键鼠和 IME 仍需另行验收。

可另加 `--resource-probe=E:\Codex\Temp\jietutie-resources.json`，重复创建和关闭 100 组从不显示的编辑器、贴图与长截图窗，记录弱引用、应用窗口列表、内存和本进程句柄。该检查不捕获桌面，不能替代真实截图压力验收。为排除探针自身 JIT 局部引用，创建批次与释放过程使用独立的方法边界；没有放宽资源断言。

追加第二个参数 `docs/evidence/ui` 可生成深浅色编辑器内容区图。测试使用自制 OCR 图像并调用真实离线识别，设置右侧结果面板后，在进程内将 WPF 内容渲染为 1150×780 PNG。此过程不显示窗口，图片不包含用户桌面，也不覆盖系统标题栏或真实 DPI 验收。
