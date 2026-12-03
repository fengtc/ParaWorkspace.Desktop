# 研发进度

## 2026-12-03 撤销运营系统集成

- 按需求移除“运营系统”主菜单、右侧内嵌页面、原生 WebView 面板、登录状态服务和相关宿主代码；保留其他工作区、插件管理、模型商管理和设置功能。
- 历史研发记录中的运营系统条目保留作为变更记录，当前源代码已无该功能引用。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.NoOperations`。

## 2026-12-02 集成运营系统

- 主菜单增加“运营系统”，点击后在 ParaWorkspace 右侧主区域内嵌 `https://oss.paratera.com/Login`，使用 MAUI Blazor WebView 的 iframe 承载传统浏览器应用。
- 页面提供刷新按钮，运营系统的登录状态和交互由内嵌页面自身管理；未改写远程站点内容。
- 远程站点当前返回 HTTP 200，检查响应未发现 `X-Frame-Options` 或 `Content-Security-Policy` 嵌入限制；实际登录和业务操作仍需在目标机器发布版中验证。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.Operations`。

## 2026-12-02 运营系统登录页

- 修正运营系统 iframe 初始地址，从根路径 `/` 改为 `https://oss.paratera.com/Login`。根路径显示欢迎首页，二维码登录页面由 `/Login` 路由提供，因此项目内嵌页面现在与浏览器打开的登录页一致。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.OperationsLogin`。

## 2026-12-02 运营系统扫码登录 Cookie

- Windows MAUI WebView 初始化时关闭 WebView2 跟踪防护，允许运营系统内嵌的企业微信二维码登录 iframe 保存认证 Cookie；保持运营系统在右侧 iframe 内集成显示。
- 此设置针对本地 WebView 容器，不修改运营系统页面和 ParaWorkspace 的模型请求。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.OperationsLoginCookie`。

## 2026-12-02 运营系统原生登录窗口

- 由于企业微信扫码认证要求运营系统作为顶层站点保存 Cookie，新增“独立窗口登录”按钮，使用同一 ParaWorkspace 进程中的 MAUI 原生 WebView 打开 `https://oss.paratera.com/Login`，避免跨站 iframe 登录回调无法进入功能菜单。
- 右侧 iframe 预览继续保留；原生窗口用于扫码登录和完整运营系统操作。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.OperationsNativeLogin`。

## 2026-12-02 运营系统主窗口右侧 WebView

- 将原生运营系统 WebView 从独立窗口改为 ParaWorkspace 主窗口右侧面板，左侧菜单保持可见；运营系统作为顶层原生 WebView 加载，扫码成功后在同一主窗口右侧跳转功能菜单。
- 右侧 iframe 仅作为隐藏回退内容，不再承担登录流程；“在右侧登录”和“刷新页面”均控制主窗口 WebView。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.OperationsRightPanel`。

## 2026-12-02 保留运营系统登录状态

- 运营系统主窗口 WebView 改为固定 Grid 右侧面板，避免覆盖层边界突出页面。
- 切换到其他菜单再返回时保留 WebView 实例、当前功能菜单 URL 和 Cookie，不再自动重置到 `/Login`；只有点击“刷新页面”才重新加载登录地址。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.OperationsRightPanel`。

## 2026-12-02 运营系统单页对齐

- 运营系统原生 WebView 现在占据右侧主区域的完整高度，覆盖 ParaWorkspace 右侧外层标题栏，避免出现两层标题、上下留白和内容错位；左侧 ParaWorkspace 菜单保持可见。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.OperationsSinglePage`。

## 2026-12-03 隐藏运营系统远程头部

- 原生 WebView 导航完成后注入远程页面 DOM 规则，隐藏运营系统 `.gridlayout-header` 所在头部布局项，让功能内容从右侧面板顶部开始显示；通过 MutationObserver 兼容远程 Blazor 页面后续重绘。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.OperationsHideHeader`。

## 2026-12-02 设置与模型商配置边界

- 移除设置页中的“默认模型”输入和“留空跟随 Codex 配置”提示，避免与模型商管理的实际配置重复或产生误导。
- 默认模型、模型名称映射和上下文窗口统一由模型商管理负责；设置页保留 Codex 可执行程序路径、沙箱策略和审批策略。数据库旧 `DefaultModel` 字段保留以兼容历史数据，但不再提供设置页编辑入口，启动和保存运行环境也不再读取它。
- 用户指南同步说明新的配置边界。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.SettingsProviderBoundary`。

## 2026-12-02 设置入口恢复原样式

- “设置”侧栏入口取消按钮默认白色背景、边框和额外的悬停高亮，恢复为原侧栏底部的透明背景与灰色文字；运行状态圆点保持原有颜色。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.SettingsPlain`。

## 2026-12-02 恢复设置页面入口

- 侧栏底部运行状态文案改为可点击的“设置”，不再显示“ParaWorkspace 已就绪”或“需要配置 Codex”。点击后进入恢复的设置页面。
- 新增运行环境设置页，提供 Codex 可执行程序路径、默认模型、沙箱策略和审批策略配置，并通过现有 SQLite 设置存储保存；保存后重新配置 App Server 并刷新运行状态。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.Settings`。

## 2026-12-02 恢复 MCP 管理标题字号

- 将插件管理 MCP 页面“​​MCP 管理”标题从紧凑字号恢复为原页面标题字号 `25px`，保留与“添加服务”按钮的顶部水平布局和居中对齐。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.McpTitleRestored`。

## 2026-12-02 模型商管理文案

- 侧栏“模型供应商”改为“模型商管理”，配置页及空状态、添加、保存、切换、校验提示中的“供应商”统一改为“模型商”。
- `/provider` 命令说明、运行时错误提示和用户指南同步更新，代码中的 Provider 标识、数据模型及持久化接口保持不变。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.ModelMerchant`。

## 2026-12-02 MCP 服务页面文案与配置关闭

- MCP 管理页将用户可见的 `Server` 文案统一改为“服务”，包括服务列表、服务配置、启用服务、添加服务和空状态提示；新建记录默认名称改为“新 MCP 服务”。
- 编辑配置卡片增加右上角关闭按钮。关闭只清除当前编辑状态和提示，不保存未提交的新建或修改内容，便于放弃配置后退出。
- MCP 管理标题使用与插件页签一致的紧凑字号，并让标题与“添加服务”按钮在顶部同一水平线；调整均通过 MCP 专用样式类完成。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；Release 构建 0 错误、11 个现有警告；可执行测试 9/9 通过。
- Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop.McpServices`。

## 2026-11-29

- 完成目标文件读取和原项目 S0 分析。
- 创建 Core、Infrastructure、Agent、UI、MAUI、Tests 和 IntegrationTests 独立工程。
- 复制并锁定 `codex-sdk-csharp` App Server 源码到新项目依赖目录。
- 完成 EF Core SQLite 本地模型、会话与消息恢复、Provider/MCP/设置保存和安全文件服务。
- 完成中文桌面 UI、项目管理、会话历史、聊天输入、停止状态、设置页和 MCP 页。
- 完成 Codex App Server 进程发现、握手、thread start/resume、turn start、通知映射和 interrupt。
- Release Solution build 通过，SQLite/文件测试 2/2 通过，Windows ARM64 发布目录已生成。
- 发布目录中的 Windows 可执行文件已实际启动并保持运行超过 5 秒，随后由测试进程关闭。
- 修复高危 NuGet 漏洞 GHSA-2m69-gcr7-jv3q：在中央版本管理中将 `SQLitePCLRaw.lib.e_sqlite3` 固定为 `3.53.3`，替换 SQLite 依赖图中的受影响 `2.1.11`。
- `dotnet restore` 成功；`dotnet list package --vulnerable --include-transitive` 对解决方案全部 7 个项目均未报告易受攻击包。
- Infrastructure Release 构建成功，仓库自定义测试程序通过 `2/2`。
- 当前完整 Release Solution 构建被 `ChatWorkspace.razor` 中未定义的 `StreamingText`（CS0103）阻断；此错误与 NuGet 版本修复无关。

## 当前限制

- 实际模型请求、审批弹窗和 MCP 工具调用必须由用户提供受控模型凭据后验证。
- 当前 NuGet 源存在 NU1507（中央包管理配置了多个包源）；本次漏洞扫描未发现易受攻击的 NuGet 包。

## 2026-11-30 内置 Runtime
- 已复制本机官方桌面包的 ARM64 codex.exe 到 MAUI runtime 目录，版本检测为 0.171.0-alpha.13.2。
- 已配置构建和发布复制，并优先发现应用目录 runtime/codex.exe。
- 当前属于本机验证产物，公开分发来源、许可证、辅助运行文件和 Provider 隔离配置仍需完成验证。

## 2026-11-30 Windows 发布版对话回归

- 在实际 MAUI 窗口复现旧会话发送后无回复。补齐异常显示后，确认 App Server 恢复旧线程时返回 `no rollout found for thread id`。
- 对已不存在的线程自动开新线程并更新 SQLite 中的关联，保留应用里原有的可见消息。新线程没有原线程的模型上下文。
- 发送时立即显示处理状态。回车和按钮共用送出路径，避免回车插入换行。对话到达新消息时自动滚到底部，向上翻历史时可停止跟随。
- `dotnet restore`、Release build 和 Windows ARM64 publish 均成功，Release build 为 0 错误，SQLite 初始化与重启恢复、文件服务路径隔离测试通过 2/2。
- 用本机已保存的 Provider 在发布版窗口连续两轮收到 `PW-FINAL-ENTER` 和 `PW-FINAL-BUTTON`。发送时观察到处理状态，设置与工作区能正常切换，每轮只有一条用户消息和一条模型回复。
- 发布目录 `artifacts/Windows/ParaWorkspace.Desktop` 的主程序时间为北京时间 2026-11-30 22:30:29。以上为本机配置的对话回归，公开分发、审批弹窗和 MCP 工具调用另需验收。

## 2026-11-30 项目读取与命令审批

- 在内置 App Server 的本机日志中确认，`item/commandExecution/requestApproval` 之后出现 `CreateProcess: Rejected("approval request failed")`。发布版此前未注册命令审批的处理器。
- 新版按设置向 App Server 传递沙箱和审批策略，在窗口显示工作目录、命令及可用的审批原因，支持拒绝或仅允许本次执行。
- Restore、Release build 和 Windows ARM64 publish 成功，Release build 0 错误，本地可执行测试 2/2 通过。发布版主程序时间为北京时间 2026-11-30 22:52:56。
- 在发布版的 `E:\source\Octop-CC` 会话里实际捕获到读取解决方案与 `Program.cs` 的审批弹窗。弹窗已核对至命令可读，等待用户确认；批准后执行、返回读取结果仍待验证。

## 2026-11-30 输入区权限、模型与推理

- 输入区可选择沙箱、审批、模型和推理强度。选择在本次应用运行期间保留，发送时用于该轮请求。设置页管理启动默认值。
- Windows ARM64 实机以 `deepseek-v4.1-flash` 收到 `PW-COMPOSER-HIGH` 和 `PW-COMPOSER-LOW`。App Server 存档分别记录 `high` 和 `low`，两次均记录 `workspace-write` 和 `on-request`。低档使用修正版按回车发送，界面显示连接状态和停止按钮。
- 联调中当前 DeepSeek V4.1 服务对 `medium` 返回 HTTP 400。修正版在此模型的菜单中提供默认、低、高和极高，并在发布版中复查。
- 补核 Octop-CC 历史会话。同一工具调用的结果在北京时间 22:57:40 记录退出码 0，输出含 `LocService`，SQLite 中随后保存了模型的项目分析。MCP 工具调用和其他沙箱、审批组合的本轮实机回归仍待验证。
- `dotnet restore`、Release build 和 Windows ARM64 publish 成功，Release build 0 错误，现有可执行测试通过 2/2。新版发布于 `artifacts/Windows/ParaWorkspace.Desktop.Composer`。构建保留已有 NU1507 与 MAUI CS0618 警告。

## 2026-11-30 同一轮命令审批

- 命令审批弹窗新增“本轮全部允许”。选择后，当前轮中符合现有审批条件的后续命令请求自动放行。下一轮按既有策略重新审批。
- `dotnet restore`、Release build 和 Windows ARM64 publish 成功，Release build 0 错误，现有可执行测试通过 2/2。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.Approvals`，启动检查确认主窗口创建。多条真实命令连续触发审批的回归仍待验证。

## 2026-11-30 侧栏项目入口

- “＋ 项目”与“工作区”共用侧栏导航样式，统一字体、字号、字重和图标间距。已在 Windows ARM64 发布版窗口复核。
- `dotnet restore`、Release build、Windows ARM64 publish 均成功，可执行测试通过 2/2。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.Approvals`。

## 2026-11-30 输入区工具栏布局

- 沙箱与审批、模型与推理分别成组。统一下拉控件高度和间距，支持窄窗口按组换行。
- 已在 Windows ARM64 发布版确认四个控件显示及可访问名称，检查推理“默认”完整显示并打开其下拉菜单。
- `dotnet restore`、Release build、Windows ARM64 publish 均成功，可执行测试通过 2/2。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.Toolbar`。

## 2026-11-30 对话附件

- 输入区“＋”支持多选和逐个移除。每条消息最多 4 个附件，图片支持 PNG、JPEG、WebP（每个 4 MB），文本支持 UTF-8（每个 64 KB）。
- 文本正文和提问随一次 Codex App Server 请求发送，图片使用协议的图片输入。聊天消息的附件元数据保存文件名。
- Windows ARM64 发布版完成文件选择、显示待发送附件、随提问按回车发送及消息显示回归。真实模型返回仅出现在合成文本附件中的 `PW-ATTACHMENT-ROUNDTRIP-1784`。图片识别通过本地测试，视觉模型端到端仍待实测。
- `dotnet restore`、Release build、Windows ARM64 publish 均成功，Release build 0 错误，可执行测试通过 3/3。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.Attachments`。

## 2026-12-01 Git Diff 审阅

- 工作区新增右侧 Diff 抽屉，按已暂存、未暂存和未跟踪列出文件，显示统一格式差异、高亮及新旧行号。支持手动刷新和任务结束后刷新。
- Windows ARM64 发布版在 Octop-GLM 项目中实际打开抽屉、切换文件并通过关闭按钮回到工作区。临时 Git 仓库测试覆盖项目子目录范围、同一文件的暂存区和工作树差异、未跟踪文件与重命名。
- `dotnet restore`、Release build、Windows ARM64 publish 成功，Release build 0 错误，可执行测试 4/4 通过。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.Diff`。

## 2026-12-01 回复中的项目文件链接

- 回复里的项目内文本文件链接在右侧抽屉预览，支持相对路径、绝对路径、`file:` URI 和行号定位。网页链接沿用现有打开方式。
- Windows ARM64 发布版实际点击回复中的 `.gitignore#L3`，确认打开抽屉、定位并高亮第 3 行，点击关闭后留在当前会话。
- `dotnet restore`、Release build、Windows ARM64 publish 成功，构建 0 错误，可执行测试 5/5 通过。新增测试覆盖空格路径、两种行号格式和项目目录越界拒绝。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.FilePreview`。

## 2026-12-01 上下文用量

- 发送按钮旁新增上下文用量面板。使用 App Server 的 `thread/tokenUsage/updated` 通知，展示最近一次模型请求的用量、窗口上限、输入、缓存命中、输出及推理输出。用量在本次应用运行期间按会话保留。
- 当前接入的协议没有报告系统提示词、工具、MCP 或技能的独立 Token 用量。面板使用服务端报告的上下文上限。
- Windows ARM64 发布版实测确认新会话空状态，收到真实模型回复后更新为 16,834 / 258,400 Token（6.5%），关闭按钮可收起面板。
- `dotnet restore`、Release build、Windows ARM64 publish 成功，构建 0 错误，可执行测试 5/5 通过。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.ContextUsage`。

## 2026-12-01 Provider 上下文窗口

- 设置页可保存、回显 Provider 的上下文窗口。正整数通过 App Server 启动参数覆盖 `model_context_window`，留空或 0 使用自动设置。值发生变化后，客户端在该会话下次发送时重新启动 App Server 并尝试恢复原线程。
- SQLite 可执行测试验证保存 `300000`、重启后读回和清回 `0`。隔离的内置 App Server 使用 `config/read` 确认覆盖值为 `300000`，自动模式返回空覆盖。真实 Provider 在更大窗口下的容量仍待验证。
- `dotnet restore`、Release build 和 Windows ARM64 publish 成功，构建 0 错误，可执行测试 5/5 通过。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.ProviderContext`。

## 2026-12-01 对话默认设置

- 模型、沙箱和审批集中在对话输入区。修改后可以选择“设为启动默认”，继续使用原有设置记录。运行环境卡片保留 Codex 可执行程序路径，Provider 卡片保留上下文窗口。
- `dotnet restore`、Release build 和 Windows ARM64 publish 成功，构建 0 错误，可执行测试 5/5 通过。已确认发布版主窗口能启动，设置按钮交互未做实机回归。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.ComposerDefaults`。

## 2026-12-01 模型供应商

- 侧栏“设置”改为“模型供应商”。管理页支持配置多个供应商、选定一个当前供应商、读取或手填模型 ID、设定默认模型及上下文窗口。聊天的模型下拉跟随当前供应商。
- SQLite 启动时补建模型列表存储，兼容原供应商和单模型配置。供应商切换后在下一次发送时为会话启动相应 App Server 并尝试恢复线程，密钥仍由 SecureStorage 管理。
- 可执行测试覆盖旧数据库、单一当前供应商、多模型保存、模型目录请求和接入点凭据隔离。内置 App Server 的 `config/read` 确认两套隔离配置的模型、接入点和鉴权参数生效。Windows ARM64 发布版实际从已配置的接入点读取多个模型，两个真实供应商之间的对话切换仍待实测。
- `dotnet restore`、Release build 和 Windows ARM64 publish 成功，构建 0 错误，可执行测试 6/6 通过。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.ModelProviders`。

## 2026-12-01 移除对话启动默认入口

- 移除“设为启动默认”按钮。启动时模型跟随当前供应商，已有沙箱和审批初始值继续从本地设置读取。
- `dotnet restore`、Release build 和 Windows ARM64 publish 成功，构建 0 错误，可执行测试 6/6 通过。Windows 发布版实测切换模型后无额外保存按钮。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.ProviderDefaults`。

## 2026-12-01 输入区下拉菜单样式

- 统一沙箱、审批、模型和推理菜单的内边距、行高和右侧选中标记，收起时将选项文字与标签垂直对齐。沿用原生选择控件。
- 在 Windows ARM64 发布版检查模型和推理菜单展开效果，并复查最终版收起时的对齐。`dotnet restore`、Release build、Windows ARM64 publish 均成功，构建 0 错误，可执行测试 6/6 通过。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.ComposerMenus`。

## 2026-12-01 直接显示默认模型名称

- 工作区模型下拉直接选中当前供应商的默认模型，列表只显示各模型名称。Windows ARM64 发布版实测启动时显示 `deepseek-v4.1-flash`，展开后该模型只出现一次且已勾选。
- `dotnet restore`、Release build 和 Windows ARM64 publish 成功，构建 0 错误，可执行测试 6/6 通过。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.ModelNames`。

## 2026-12-01 供应商模型名称映射

- 供应商配置按模型 ID 编辑可选的显示名称。供应商默认模型下拉和工作区以显示名称呈现，发送流程继续使用模型 ID。SQLite 独立存储映射，保留旧模型目录格式。
- Windows ARM64 发布版实测映射表及默认模型下拉随输入更新。SQLite 测试验证保存和清空映射，工作区使用别名发送真实请求的场景未做实机回归。
- `dotnet restore`、Release build 和 Windows ARM64 publish 成功，构建 0 错误，可执行测试 6/6 通过。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.ModelAliases`。

## 2026-12-01 移除供应商模型

- 在模型名称映射的每行增加删除按钮。删除会同步更新模型 ID 编辑框和对应映射。删除默认模型时，配置草稿选中剩余的第一项。
- Windows ARM64 发布版实测了草稿删除和默认模型回退。测试草稿已退出，未保存到实际供应商设置。
- `dotnet restore`、Release build 和 Windows ARM64 publish 成功，构建 0 错误，可执行测试 6/6 通过。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.ModelSelection`。

## 2026-12-01 官方 Computer Use 独立接入验证

- 在 Windows ARM64 上启动发布包 `ModelSelection/runtime/codex.exe`（`0.171.0-alpha.13.2`），使用新建的 `CODEX_HOME`，不传入账号凭据。`account/read` 返回空账号，`experimentalFeature/list` 返回 `computer_use` 已启用。`mcpServerStatus/list` 返回 0 个服务，本次 `plugin/list` 未列出 Computer Use。`plugin/share/list` 返回远程共享目录需要 ChatGPT 身份验证。
- 使用仅监听本机的测试供应商接收一次实际 `turn/start` 发出的 Responses 请求。请求工具清单包含命令、图像查看、搜索等工具，没有桌面操作工具。该测试只检查发出的工具定义，未调用真实供应商模型。
- 从官方桌面应用的 ARM64 安装目录就地启动 `node_repl`，使用发布包的 CLI 和隔离配置。按插件说明导入 `@oai/sky` 成功，首次调用 `sky.list_apps()` 返回 `sky requires node_repl; configure NODE_REPL_TRUSTED_SERVICES`。没有选择、截图或操作任何窗口。插件清单标记为 `Proprietary`，截至本次验证，未在所查官方文档中找到第三方独立宿主的可信服务接入说明或随包再分发授权。[官方 Computer Use 文档](https://learn.chatgpt.com/docs/computer-use) · [App Server 文档](https://learn.chatgpt.com/docs/app-server)
- 记事本应用授权、截图、输入、停止和真实供应商兼容性均未通过端到端验证；菜单与对话工具栏的入口暂未开放。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功，Release 构建 0 错误、11 个警告，`ParaWorkspace.Desktop.Tests` 可执行测试 6/6 通过。这 6 项为现有回归测试，不覆盖 Computer Use。

## 2026-12-01 Skills 菜单接入 SkillHub

- Skills 菜单新增「SkillHub 市场」和「已安装」。市场通过站点公开接口按评分降序分页，支持关键词搜索。首次选择下载指定发布者和版本的 ZIP，将完整技能安装到客户端独立的 Codex 技能目录。再次选择会复用本机版本。
- Windows ARM64 发布版实测排行返回 248,249 条记录，每页 20 条；已验证翻页、搜索 `markdown`、从已安装列表选择技能回到对话，以及移除草稿中的技能。最终发布版复查了首页加载和标签选中状态。
- 在隔离目录下载并安装真实 `markdown-table-maker` 后，内置 App Server 的 `skills/list` 返回已启用，使用 `SkillUserInput` 发起回合后，本机 Responses 接收器确认收到所选技能正文。此次验收未调用用户的真实模型供应商。
- restore 成功，Release build 为 0 错误、11 个警告，8/8 项可执行测试通过，包括搜索请求、发布者与版本、完整资源安装、重复使用及无效压缩包清理与重试。Windows ARM64 发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.SkillHub`。

## 2026-12-01 对话署名与就绪状态

- 历史回复与流式回复的署名统一为「ParaWorkspace」，侧栏就绪文案改为「ParaWorkspace 已就绪」。Windows ARM64 发布版窗口实测已显示新的历史回复署名和就绪文案。
- restore、Release build 和 Windows ARM64 publish 成功，构建 0 错误、11 个警告，可执行测试 8/8 通过。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.Branding`。

## 2026-12-01 企业微信 MCP 与模型 503 排查

- 修复了已启用的 MCP 记录只保存在 SQLite、未传入对话 App Server 的问题。修改配置后，现有对话会在下一轮重新连接。HTTP 签名地址的查询部分迁入平台安全存储，客户端通过带临时凭据的回环连接访问该地址。
- Windows ARM64 发布版在「MCP 管理 → 测试已保存配置」实测发现 6 个企业微信工具，包括 `message_send`；重启后复测同样通过。验证范围是握手和工具列表，未调用发送工具。
- 「模型供应商 → 测试模型」单独使用无聊天历史的短请求探测 Responses 接口。现场实测 `deepseek-v4.1-flash` 和 `glm-5.3-flash` 均返回 HTTP 503；同一接入点的 `GLM-5.4-Inner` 成功返回完成事件。默认模型保留为 `deepseek-v4.1-flash`。
- restore、Release build 和 Windows ARM64 publish 成功，0 错误、11 个警告。可执行测试 9/9 通过，新增用例覆盖旧 MCP 记录迁移、凭据更新及跨接入点隔离。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.McpRuntime`。

## 2026-12-02 会话删除按钮可见性

- 会话删除按钮不再依赖鼠标悬停显示，固定保留 28px 操作区域。会话标题继续在按钮前截断，按钮不会被长标题挤出侧栏。
- Windows ARM64 发布版实测 7 个会话行，删除按钮计算样式为 `opacity: 1`、宽度 28px，右边界与会话行一致。
- restore、Release build 和 Windows ARM64 publish 成功，构建 0 错误、11 个警告，现有可执行测试 9/9 通过。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.ConversationDelete`。
- 追加修复侧栏树的内容宽度计算：项目子列表扣除 28px 左缩进后再布局。最终发布版实测侧栏右边界 256px、会话行和删除按钮右边界 244px，按钮完整位于侧栏内。
- 按交互要求调整为悬停显示：项目名称前的「+」新建会话按钮和会话删除按钮默认隐藏，鼠标悬停对应行或键盘聚焦时显示。发布版实测默认透明度为 0，真实鼠标移动后为 1。

## 2026-12-02 输入框斜杠命令

- 输入框支持以 `/` 打开命令菜单，并按命令名筛选。当前提供 `/mcp`、`/skills`、`/provider`、`/diff`、`/new`、`/usage`、`/compact`、`/goal`、`/plan` 和 `/init`。
- `/mcp`、`/skills`、`/provider`、`/diff`、`/new` 会执行客户端操作；`/usage`、`/init` 会回填可编辑的提示词，`/plan` 会为下一轮设置 App Server 原生 `turn/start.collaborationMode=plan`，`/compact` 已改为调用原生协议。鼠标选择、Enter、Tab 和 Esc 均已接入。
- Windows ARM64 发布版实测输入 `/` 显示基础命令菜单，输入 `/m` 只显示 `/mcp`，选择后跳转到 MCP 管理；`/plan` 会回填计划请求并在下一轮使用原生计划模式；Enter、Tab 选择和 Esc 关闭均通过。
- restore、Release build 和 Windows ARM64 publish 成功，构建 0 错误、11 个警告，现有可执行测试 9/9 通过。发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.SlashCommands`。

## 2026-12-02 App Server 原生命令协议

- 核对当前 SDK schema `codex-0.163.0-v2.json` 和生成客户端：App Server 没有统一的 `slashCommand`、`commandPalette`、`thread/slash` 或 `/目标` 文本解析接口；官方客户端的 `/` 菜单属于客户端层，命令需要映射到具体 RPC。
- schema 公开了 `thread/goal/set`、`thread/goal/get`、`thread/goal/clear`、`thread/compact/start` 和 `config/mcpServer/reload`。客户端已将 `/compact` 接到 `thread/compact/start`，按官方语法将 `/goal`、`/goal pause`、`/goal resume`、`/goal clear` 分别接到目标读取、状态设置和清除 RPC，从 MCP 菜单进入时调用 `config/mcpServer/reload`。这些调用与普通 `turn/start` 共用会话锁和当前线程。
- `/mcp`、`/skills`、`/provider`、`/diff`、`/new`、`/usage`、`/init` 仍是客户端功能或提示词回填；`/plan` 没有同名 RPC，但通过 `turn/start.collaborationMode=plan` 复用 App Server 原生计划模式。SDK schema 与实际随包 CLI 版本可能不同，发布前仍需对目标 CLI 实际支持的 RPC 做兼容验证。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功，Release 构建 0 错误、11 个警告，可执行测试 9/9 通过；Windows ARM64 发布成功，发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.NativeCommands`。本次原生命令接口已通过编译，未使用真实模型供应商做 `/goal` 或 `/compact` 端到端验证。

## 2026-12-02 统一插件管理入口

- 侧栏将 MCP 与 Skills 合并为「插件管理」，页面内提供「MCP 服务」和「Skills」两个页签。保留技术名称以区分 MCP 服务连接配置与可安装技能，`/mcp`、`/skills` 命令会进入统一页面并自动选中对应页签。
- `dotnet build ParaWorkspace.Desktop.slnx -c Release --no-restore` 成功，构建 0 错误；可执行测试 9/9 通过。Windows ARM64 发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.PluginManagement`。

## 2026-12-02 技能中文显示

- 插件管理页签名称改为「技能」，斜杠命令说明改为中文。SkillHub 安装时保存接口返回的中文说明到技能目录的 `.paraworkspace-skill.json`，已安装列表优先读取该说明；`SKILL.md` 含 `description_zh` 时也优先使用。
- 对没有中文元数据的本地技能，界面使用已知技能中文说明或中文兜底文案，不再直接显示英文说明。
- `dotnet restore ParaWorkspace.Desktop.slnx`、Release 构建成功，构建 0 错误、11 个警告，可执行测试 9/9 通过；Windows ARM64 发布目录为 `artifacts/Windows/ParaWorkspace.Desktop.SkillChinese`。
