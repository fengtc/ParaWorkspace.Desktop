# 研发进度

## 2026-12-08 对话输入框 Agent 简称

- 输入框下方按钮和单选项显示 Codex、Claude。Edge 回归测试验证 Codex 选中状态、切换后的 Agent（Claude）按钮，以及随后通过 Messages 回环网关执行工具。
- Release 构建、桌面测试 31/31 和 Web 浏览器测试通过，Web 与 Windows ARM64 发布包已更新。

## 2026-12-08 Web Codex 模型商密钥

- 定位到 Web 和桌面共用模型商数据库，但原 Web Production 缺少对应的凭据。现网 Codex 绑定的网关在桌面端使用早期仅含模型商 ID 的 MAUI 凭据格式。
- 桌面初始化将旧模型商密钥绑定到现有接入地址，并导入正式 Web 的 Windows 凭据槽。新版两端对相同模型商和接入地址的保存使用相同的槽。Codex 客户端复用条件加入密钥版本，以便重建持有旧环境变量的子进程。
- 在隔离工作区以 Production 凭据和相同的 Codex App Server 调用 GLM-5.4-Inner，收到预期回复标记和成功终态。Web 服务更新后登录页 HTTP 200；独立浏览器测试通过登录、审批重连、文件写入、流式回复与历史恢复。restore、Release 构建成功，桌面测试 31/31 通过。

## 2026-12-08 MAUI Debug 聊天脚本与 Web 并行运行

- 现场 Debug 宿主页引用共享组件的 chat.js，但 Debug 输出缺少该文件，首屏绑定回复链接时触发 JSInterop 异常。MAUI 现在显式将共享源文件打包为 wwwroot/chat.js 并在 Blazor 启动前加载。
- 已运行的 IDE 调试进程占用普通 Debug 输出中的 DLL，使用独立 Debug 输出构建并启动 MAUI。实测 WebView2 中聊天输入框可见，链接绑定与滚动函数均为 function，同时 5268 端口的 Web 登录页返回 200。现有 Debug 输出中的宿主页和脚本也已同步。
- restore、Release 构建、Windows ARM64 发布成功，发布包脚本与源码哈希相同。桌面可执行测试 30/30 通过。

## Web 设置密码与发布服务的环境一致性

- 设置脚本跳过 IDE 启动配置，默认使用 Production，也支持显式指定环境。设置密码和运行服务使用相同的环境选择逻辑。
- 现场确认同一 Windows 用户的设置脚本写入 Development 凭据槽，5268 端口的发布实例使用 Production。同步已有验证值后，两个已打开的登录页均显示密码输入框及登录按钮。
- 独立测试环境下通过脚本设置测试密码，使用发布版及 Edge 验证登录、审批断线重连和退出。解决方案 restore、Release build 成功，桌面测试 30/30 通过。

## Windows 主机上的 Web 工作区

- 新增 ASP.NET Core 10 Interactive Server 宿主，复用工作区组件、SQLite 仓储、Codex App Server 与 Messages 运行时。项目目录在服务主机上选择。Web 登录和模型商凭据由当前 Windows 账户的凭据管理器承载。
- Release 发布包位于 `artifacts/Web`。本机启动后确认监听 127.0.0.1 和 ::1 的 5268 端口，登录页 HTTP 200，未认证的 Blazor negotiate 请求 HTTP 401。
- 真实 Edge 浏览器使用隔离测试数据库和回环 Messages 网关，验证错误密码、成功登录、跨来源请求拒绝、创建项目、配置模型、等待审批时关闭 WebSocket 后重连、审批后实际写入文件、分段输出、刷新恢复历史、390px 窄屏导航及退出登录。测试未调用外部模型，远程 HTTPS 与手机真机尚未实测。
- 解决方案 restore 和 Release build 成功，桌面可执行测试 30/30 通过。

## 通用直连替代 Claude 原生模式

- 移除 Claude CLI 发现、原生进程、JSONL 协议库、专属测试及解决方案引用。设置与聊天使用“Codex 原生”和“通用直连”，Messages 设置只需绑定模型商。
- 保留 SQLite 的 claude 引擎标识及凭据键。已有会话首次直连时使用同一 ConversationId 回放本地消息，旧进程 session ID 更新为 direct 标识。绑定缺失、协议不匹配或缺少密钥时报告配置错误。
- 解决方案 restore、Release build 成功，桌面测试 30/30 通过，覆盖旧会话身份转换、历史回放、缺密钥、非 Messages 协议和工具回传。Windows ARM64 发布包内 Claude 原生资产计数为 0，deps.json 无旧 SDK 依赖。
- 真实网关探针使用隔离工作区。测试凭据请求 GLM-5.4-Inner 收到 model_not_found。改用 deepseek-v4.1-flash 后收到审批、文件变更、文本及完成事件，文件内容为 STATUS=DONE，RESULT=PASS。

## 2026-12-07 主目录有未提交修改时创建独立 Worktree

- 独立 Worktree 直接从指定基准提交或 HEAD 创建，本地未提交内容保留在原主目录。
- 真实临时 Git 仓库同时包含暂存修改、未暂存修改和未跟踪文件。Codex、Claude 的两个独立 Worktree 均创建成功，基准提交一致，主目录文件、暂存内容及 Git 状态通过断言。
- restore 和 Release 构建成功，桌面测试 31/31，Claude 协议测试 7/7，Windows ARM64 发布成功。

## 2026-12-07 对话工具栏文字截断

- Agent 按钮宽度从最小 150px 调为常规 108px，空间不足时可缩至 78px。工具栏下拉框在收起时对选项文字使用单行省略号。
- 使用 Edge 加载发布所用 CSS 和下拉控件结构，测得 Agent 宽 108px，验证长 Agent 名和长模型名发生截断，完整选项文本及切换后的显示正常。Release 构建成功，桌面测试 31/31，通过 Windows ARM64 发布。

## 2026-12-07 模型推理能力按模型商共享

- 模型商管理可为模型 ID 保存推理兼容规则，配置随模型商存入 SQLite。聊天页依据同一规则提供推理选项，Codex App Server 启动、普通和计划回合、Claude Messages、Claude 原生进程及两类连接测试均通过 ModelReasoning 转换参数。
- 自动模式识别 DeepSeek V4.1 与 GLM-5.4-Inner。未知模型采用服务默认值，可按网关能力显式选择标准档位、低/高/极高或思考预算。模型显示别名不参与匹配。
- 已执行 restore、Release build、桌面测试 31/31、Claude 协议测试 7/7。以 DeepSeek V4.1 默认映射出的 high 分别请求实际网关的 Responses 和 Messages 接口，均收到 HTTP 200、文本和完成事件。自定义模型规则、跨协议映射、SQLite 恢复及工具第二轮参数由本地回归测试验证。

## 2026-12-07 Claude Anthropic Messages 的 DeepSeek V4.1 推理档位

- 本地运行记录中两次 `deepseek-v4.1-flash` 请求收到推理档位 400。Claude 直连原先只使用通用 thinking 预算或省略推理字段。DeepSeek V4.1 改用 `output_config.effort`，默认、高和历史中档使用 high，低使用 low，极高使用 max。
- 对当前网关的 `/v1/messages` 分别发送 high、low、max 三个短请求，三次均返回 HTTP 200、有文本增量并收到 message_stop。此验证通过 HTTP 直接执行。
- 桌面回环测试核对首轮及工具结果回传时的请求体。桌面测试 29/29、Claude 协议测试 7/7 通过，restore、Release build 和 Windows ARM64 发布成功。

## 2026-12-07 模型商、Agent 与对话配置调整

- 模型商管理维护接入点、凭据和模型目录。Agent 设置保留模型商绑定与可执行程序路径。对话页按当前绑定列出模型，发送时使用选定模型 ID、工作区及执行选项，数据库保留原有会话记录。
- 回环 Anthropic 测试将供应商首选模型、旧 Agent 模型和对话选择设为不同值，并断言模型请求使用对话选择的 ID、高推理参数和本轮审批策略。
- 解决方案 restore、Release build、桌面测试 24/24、Claude 协议测试 7/7 通过。Windows ARM64 发布版已实际打开，核对了模型商管理、两个 Agent 设置卡片及对话页六项控件。本轮未调用外部模型服务。

## 2026-12-07 对话审批选项的优先级

- Codex 和 Claude 在初始化会话时优先使用发送时传入的选项。调用方省略选项时才应用 Agent 配置。
- Claude 回环测试保存“按需”、发送时选择“从不”，实际完成工作区写文件，审批回调未触发。解决方案 restore 和 Release build 成功，桌面测试 24/24 通过。
- Codex 独立探针支持 `--never` 检查审批回调次数。本次探针缺少 `CODEX_API_KEY`，未完成真实模型工具调用。Windows ARM64 发布包已更新。

## 2026-12-07 Codex 与 Claude 流式输出修复

- Claude 第三方 Anthropic Messages 路径改为 SSE 流式请求，`text_delta` 逐段进入 UI，`tool_use` 的 JSON 增量在完整后继续工具回合。
- 兼容忽略 `stream=true` 而返回普通 JSON 的模型商。Codex/Claude UI 增量渲染增加帧让位，避免快速事件被 Blazor 合并成一次最终渲染。
- 真实 SSE 工具回合测试已补充，桌面测试 `24/24` 通过，Release 构建 0 错误。

## 2026-12-07 Codex 与 Claude 流式输出修复

- Claude Anthropic 直连改为 `ResponseHeadersRead` + SSE `text_delta` 增量解析，兼容忽略 `stream=true` 的普通 JSON 网关，并继续累积工具调用参数。
- UI 在每个文本增量后让出渲染帧，避免 MAUI Blazor 合并快速事件后只显示最终回复。
- Release 构建通过，桌面测试 `24/24`，Claude 协议测试 `7/7`。

## 2026-12-07 Claude 工具轮数上限调整

- Claude Anthropic 直连工具循环由固定 12 轮改为 `ClaudeRuntimeOptions.MaxToolRounds`，默认 64 轮。
- 单轮超时、取消和最大轮数保护仍保留，超过上限时错误信息会显示实际配置值。

## 2026-12-07 Codex 默认 thinking 参数修复

- Codex App Server 启动配置显式写入 `model_reasoning_effort="medium"`，避免第三方 OpenAI 兼容网关把缺省值解释为 `reasoning_effort=none`。
- 每轮 `TurnStart` 仍按当前 Codex 推理选择发送 `medium`、`low`、`high` 或 `xhigh`，默认值不会关闭 thinking。
- Release 构建通过，桌面测试 `24/24` 通过。

## 2026-12-07 移除 Copilot Agent

- 按当前产品决策停止接入 Copilot，不再注册 Copilot runtime，也不再包含 Copilot SDK、运行时资产、设置卡片、聊天选择项或 Copilot 测试路径。
- Codex 与 Claude 保留原有配置、会话和工具调用能力。旧 SQLite 中的 Copilot 历史记录和枚举值仅用于兼容读取，不会再创建新的 Copilot 会话或配置。
- Release 构建通过，桌面测试 `24/24` 通过。

## 2026-12-06 Agent 切换复用当前会话

- 在同一项目的当前对话中切换 Agent 不再自动创建新 ConversationId，项目、主目录、消息历史和会话标签保持不变。
- 切换 Agent 时清除旧原生 session 绑定，并把当前消息历史注入目标 Agent 的首轮请求，避免复用错误引擎的 thread/session。
- 未切换 Agent 时继续沿用该 Agent 的原生上下文。不同项目通过独立 Run、取消令牌和目录租约并行执行。
- Release 构建和桌面测试 `26/26` 通过。

## 2026-12-06 Agent 切换保持会话上下文与并行项目运行

- 对话框切换 Agent 时复用当前 `ConversationId`、项目、工作目录和消息历史，只更新当前 Agent 绑定并重建目标 Agent 的原生 session。
- Codex、Copilot、Claude 的沙箱、审批和推理默认值从当前选中的 Agent Profile 读取，缺少专属值时回退公共默认值。
- 切换到新 Agent 时，Codex/Copilot 会将已有文本历史作为初始化上下文，Claude 直连继续回放数据库历史。
- 不同项目和会话的 Run 使用独立取消令牌、目录租约和 UI 状态，打开另一个项目后可以并行发送，不会中断原项目运行。
- Release 构建和桌面测试 `26/26` 通过。

## 2026-12-06 WorkspaceShell 并发会话状态隔离

- 修复切换项目后再次发送会清空前一个项目 `activeRuns`、比较组和运行状态的问题。每个发送批次现在只清理自己的 RunId。
- 取消令牌按 RunId 保存，停止当前会话或停止当前比较组不会取消其他项目的 Agent。
- 切换到运行中的历史会话时会从运行协调器恢复对应 Run 状态，原生斜杠命令只清理发起它的会话状态。
- Release 构建 0 错误，桌面测试 `26/26`，Claude 协议测试 `7/7`。

## 2026-12-06 Agent 专属运行默认值

- `AgentProviderProfile` 支持每个 Agent 独立的沙箱、审批和推理默认值，保存到兼容旧数据的 `agent_profiles.OptionsJson`。旧配置缺少字段时使用标准 Agent 默认值，不再读取公共运行默认值。
- 设置页的 Codex、Copilot、Claude 卡片新增三项运行默认值，可分别选择“沿用公共默认值”或专属值。
- 新建会话、运行时会话初始化和 Agent 切换均优先使用当前 Agent 的专属默认值，Codex、Copilot、Claude 保持同一解析规则。
- Release 构建通过，0 错误；桌面测试 `26/26`，Claude 协议测试 `7/7`。

## 2026-12-06 Claude 直连会话上下文回放

- 会话上下文按 `ConversationId` 绑定，Agent 只决定对应的原生会话运行时，不共享不同会话的历史。
- Claude 第三方 Anthropic 直连之前只发送当前 prompt，现改为从同一会话的 SQLite 消息历史回放用户和助手消息，再追加当前问题。
- 新增回归测试，验证“之前的问题/回答”会出现在下一轮 Anthropic 请求中，同时保留工具调用多轮消息。
- 桌面测试 `26/26` 通过。

## 2026-12-06 Codex 第三方模型 thinking 参数兼容

- Codex 使用 `GLM-5.4-Inner` 时，默认推理选项被网关解释为 `reasoning_effort=none`，模型明确拒绝关闭 thinking，返回 HTTP 400。
- Codex runtime 现在把公共默认推理 `Default` 映射为 `medium`，显式低、中、高、极高仍分别映射为 `low`、`medium`、`high`、`xhigh`。
- 新增默认 thinking 回归测试。桌面测试 `26/26` 通过。

## 2026-12-06 Copilot 工具审批状态显示修复

- Copilot 工具调用实际已进入 `WaitingForApproval`，但 UI 将 `AgentEventKind.Approval` 显示成默认的“正在思考”，导致用户以为程序卡死。
- 聊天运行状态现在明确显示“等待审批”，审批弹窗仍由现有命令审批回调处理。数据库事件已确认工具请求和审批事件正常到达。
- Release 构建 0 错误，桌面测试 `25/25` 通过。

## 2026-12-06 Copilot 工具审批后排队修复

- 根因确认，Copilot 工具调用进入 `WaitingForApproval` 后，应用被重启，旧进程留下的 SQLite 工作区租约仍持有原项目目录，后续 Run 因目录租约冲突保持 `Queued`。
- 工作区租约 owner 现在包含进程 ID，启动新进程获取租约时会清理不存在进程留下的旧桌面租约，同时保留真实运行进程之间的互斥。
- 新增旧桌面租约回收测试。桌面测试 `25/25` 通过。

## 2026-12-06 Copilot 最终 assistant 消息补发

- 最新 Copilot Run 已成功完成并收到上下文用量，但界面没有文本。数据库事件确认只有 `ContextUsage` 和 `Completed`，没有 `TextDelta`。
- 根因是运行时只处理 `AssistantMessageDeltaEvent`，漏掉官方 SDK 要求处理的最终 `AssistantMessageEvent`。现在同时处理 delta 和最终消息，并按已输出文本去重。
- Release 构建和桌面测试 `25/25` 通过，发布包将包含该修复。

## 2026-12-06 Copilot SDK 官方接入方式校准

- 对照用户提供的 `awesome-copilot` C# 指南和本机 `Microsoft.Copilot.SDK 2.0.6` 文档，确认链接示例仍是旧版 `GitHub.Copilot.SDK` API，而当前项目使用的是新 `CodingAgent` API。
- 当前实现已按新 SDK 的官方模式切换为 `RuntimeConnection.ForInProcess`，保留 `COPILOT_CLI_PATH`、会话绝对状态目录、工作目录、BYOK inference provider、permission 和工具事件处理。
- 独立 probe 已确认 in-process session 创建成功并取得 native session ID。模型请求已进入网关，当前剩余响应为网关 HTTP 503，说明目录和 spawned tunnel 错误已被绕过。
- 按 SDK 2.0.6 官方 BYOK 示例，将第三方凭据字段从 `BearerToken` 调整为 `NamedProviderConfig.ApiKey`，保持 `Type=openai`、Responses wire API 和绑定模型不变。
- 根据上游日志返回的 `chat.completion.chunk` 和 `reasoning_content`，Copilot 第三方 provider 改用 `completions` wire API。旧数据库中的 `responses` 配置由运行时兼容映射，避免 SDK 按 Responses 解析 Chat Completions 流导致 `Empty or invalid response`。
- 第三方 HTTP 代理使用 SDK 要求的 PAC 格式 `PROXY host:port; DIRECT`。Copilot 内置 Coding Agent 工具和 `ToolExecutionStart/CompleteEvent` 继续由 SDK 处理。

## 2026-12-06 设置页隐藏 Agent 工作目录配置

- 设置页移除公共默认 Agent 工作目录根目录，以及 Codex、Copilot、Claude 配置卡中的目录输入框和选择按钮。
- SQLite 的 `AgentWorkingDirectory`、Agent Profile `WorkingDirectory`、会话 `WorkingDirectory` 和迁移逻辑全部保留，保存模型商配置时继续保留已有 Agent 目录值。
- 聊天页继续显示当前会话实际工作目录，项目目录和 Worktree 解析逻辑不变。
- Release 构建、桌面测试 `25/25`、Claude 协议测试 `7/7` 通过。

## 2026-12-06 Copilot Runtime 状态目录修复

- Copilot 失败原因确认，模型商和项目工作目录均正常，SDK 在 `StateDirectory` 为空时把内部 session 状态目录解析为不存在的 `\\temp`。
- Copilot Runtime 现在始终初始化绝对状态目录，默认使用 `%LOCALAPPDATA%/ParaWorkspace.Desktop/copilot`，运行时选项默认值和启动兜底都设置该目录，并将它统一传给 spawned runtime 的基目录和 session `ConfigDirectory`。独立 probe 已证明 session.create 不再报 `\\temp`。
- Copilot SDK 的第三方模型请求不再把 HTTP 代理 URL 原样返回给 PAC 解析器，`http://host:port` 会转换为 `PROXY host:port; DIRECT`，第三方非 GitHub 接入点优先返回 `DIRECT`，避免代理 tunnel `10106`。
- 最新独立 Copilot probe 已确认 session.create 成功并返回 native session ID。代理修复后的 Release 包已重新发布并启动，等待真实窗口请求复测。
- 新增状态目录规范化测试。桌面测试 `25/25`，Release 构建通过。

## 2026-12-06 Claude Anthropic 直连工具调用

- Claude 的第三方 Anthropic 直连现在声明并处理 `list_files`、`read_file`、`write_file` 和 `run_command` 工具。
- 支持 Anthropic `tool_use`、`tool_result` 多轮消息闭环，最多 12 轮，并把工具开始、完成、文件变更和命令事件回传到现有 Agent Run 事件流。
- 文件和目录路径限制在当前工作区，读写大小受限，写入和命令执行遵循审批回调，只读沙箱拒绝写入和命令。
- 直连路径现在建立运行 Gate、停止取消令牌、审批回调和沙箱状态，停止请求可以取消正在执行的工具。
- 回环测试验证模型声明工具、执行 `write_file`、回传 `tool_result`、第二轮模型回复和实际文件生成。桌面测试 `24/24`，Claude 协议测试 `7/7`。

## 2026-12-06 Claude 第三方 Anthropic 直连修复

- 真实 Release 复现确认，Claude CLI 即使收到 `--model GLM-5.4-Inner`，发送到企业网关后仍可能变成小写模型 ID 并返回 `model_not_found`。
- Claude Agent Profile 的 `wireApi=anthropic` 现在直接调用绑定模型商的 `<baseUrl>/v1/messages`，使用 SecureStorage 凭据和精确模型 ID，绕过 CLI 的内部模型转换；未配置 Anthropic 直连时继续使用 `claude.exe` 原生协议。
- 新增回环 Anthropic 请求测试，确认直连请求模型为 `GLM-5.4-Inner` 并能接收完成事件。原生 CLI 模型参数回归测试仍保留。
- 桌面测试 `24/24`，Claude 协议测试 `7/7`。最终 Release 发布包需重新启动后进行真实网关窗口复测。

## 2026-12-05 Claude 第三方模型参数传递修复

- Claude 原生进程启动时同时传递模型商绑定的精确模型 ID、`--model` 参数和 Claude Code 的 Opus、Sonnet、Haiku、小型快速模型别名，避免 CLI 回退到内置模型或把第三方模型替换为 `claude-haiku-*`。
- 关闭 Claude Code 的非必要流量预检，避免 `/messages/count_tokens` 将大小写敏感的第三方模型 ID 改成小写后提前返回 `model_not_found`。
- 模型解析顺序补齐 Agent 绑定模型、模型商模型、会话模型和运行时默认模型，配置为空时会明确失败，不再让 CLI 自行选择原厂模型。
- 回环抓包验证了 Claude CLI 在完整别名配置下的消息请求使用 `GLM-5.4-Inner`，没有记录真实凭据或完整请求内容。
- Release 构建 0 错误，桌面测试 `23/23`，Claude 协议测试 `7/7`，`git diff --check` 通过。

## 2026-12-05 Agent 工作目录设置与初始化

- 设置页新增默认“Agent 工作目录”，Copilot 和 Claude 配置卡支持各自的专属目录覆盖，并提供目录选择器。
- 保存设置或 Agent 配置时会规范化路径并创建不存在的目录，应用启动时会再次初始化已保存目录。默认根目录未配置专属路径时自动分为 `codex`、`copilot`、`claude` 三个子目录。
- 新建会话优先使用对应 Agent 的专属目录，其次使用默认 Agent 工作目录，未配置时继续使用当前项目目录；已有会话保留已记录的工作目录，Worktree 模式继续使用项目 Git Worktree。
- 聊天工作区简化为单 Agent 发送，移除多主目录模式和一次提问多 Agent 群发。主目录模式下一个项目只对应一个工作目录，Worktree 仍用于隔离副本。
- 三路 Run 在互不重叠的目录完成目录与持久化租约后统一启动 Runtime，避免第一路 Agent 的高频 SQLite 事件写入拖延另外两路。存在同目录或父子目录重叠时保持目录租约串行保护。
- 目录租约等待期间 Run 保持“排队”，取得实际目录后才显示“启动”，避免把同目录保护误显示为引擎启动卡住。
- SQLite 设置迁移升级到版本 2，旧数据库自动补齐 `AgentWorkingDirectory` 列，不覆盖已有用户数据。
- 桌面测试覆盖设置目录持久化、启动恢复、旧库补列和 Copilot/Claude 专属目录初始化。
- 客观验证：`dotnet restore .\ParaWorkspace.Desktop.slnx`、Release 构建 0 错误、桌面测试 `22/22`、Claude 协议测试 `7/7`、`git diff --check` 通过；Windows ARM64 发布成功，发布目录为 `src/ParaWorkspace.Desktop.Maui/bin/Release/net10.0-windows10.0.19041.0/win-arm64/publish`，发布程序启动存活检查 8 秒通过。

## 2026-12-05 设置页统一 Agent 配置与公共默认值

- 设置页新增 Codex 配置卡，与 Copilot、Claude 并列选择模型商、模型和 Agent 工作目录，Codex 可执行程序路径归入 Codex 卡。
- 原运行环境中的沙箱、审批、推理、默认 Agent、默认工作区和默认工作目录调整为公共默认值。新建对话和输入区初始化时读取这些默认值。
- SQLite 设置迁移升级到版本 3，增加默认 Agent、默认工作区和默认推理字段，旧数据库自动补列。
- Release 构建、桌面测试 `22/22`、Claude 协议测试 `7/7` 通过。
- Claude 配置卡新增 Claude 可执行程序路径，Runtime 优先使用该路径，未填写时继续按 PATH 和内置发现逻辑查找 `claude.exe`。
- Copilot 继续使用原生 SDK Runtime。Claude 对 `wireApi=anthropic` 的第三方模型使用 C# Anthropic Messages 工具循环，其他配置继续使用 `claude.exe` 原生协议，避免把第三方模型请求交给会改写模型 ID 的 CLI 路径。
- 启动历史会话后重新应用公共默认 Agent，避免历史单 Agent 覆盖设置中的多选默认值。未选择项目时首次发送会自动按实际工作目录创建项目归属。
- 项目发送不再自动创建项目，必须先在左侧创建或选择项目；项目目录直接作为 Agent 工作目录。
- 修复 Claude 原生 `result/success` 帧被误判为输出关闭，修复 Agent checkbox 状态回写导致未选 Codex 被重新加入的问题。Copilot 原生会话继续使用实际工作目录和 Runtime 配置。

## 2026-12-05 项目与多 Agent 会话历史关联

- 项目侧栏按“项目 → Agent → 会话历史”分组展示，同一项目下的 Codex、Copilot、Claude 会话分别归档。
- 点击项目时按当前 Agent 恢复该项目最近更新的会话，继续使用会话记录的工作目录、模型和原生会话上下文。
- 打开历史会话时同步恢复其项目、Agent、工作区模式和实际工作目录。项目没有当前 Agent 的历史时只切换项目，不自动创建空会话。
- Release 构建和桌面测试 `22/22` 通过。

## 2026-12-05 单 Agent 项目工作区收缩

- 每次提问只允许选择一个 Agent，移除多 Agent 群发和多主目录模式。
- 一个项目只对应一个工作目录，项目侧栏恢复为项目名称展开/收起并直接显示会话历史，不再显示 Agent 名称和目录行。
- 未选择项目时发送会被阻止，不再自动创建项目或根据目录生成项目名称。
- 默认工作目录解析优先使用当前项目目录，Worktree 仍由项目目录创建隔离副本。

## 2026-12-05 对话区与 Agent TAB 视觉调整

- 聊天输入区改为稳定的三段式布局，附件、Agent、工作区、沙箱、审批、推理、停止和发送控件在桌面宽度下保持同一水平线，窄窗口再按断点换行。
- 工作区选择器使用与推理、沙箱、审批一致的灰色控制背景和边框样式。
- Agent 比较 TAB 改为浏览器式标签外观，Agent 名称作为小标签显示，会话标题只显示一次，并增加独立关闭按钮。
- 关闭 TAB 只移除当前展示标签并切换到相邻会话，不删除会话记录。
- Windows ARM64 发布包实际截图检查通过，UI 项目 Release 编译通过。
- Agent 选择器摘要改为显示已选 Agent 名称，选项菜单改为向上展开，避免被底部输入区遮挡。
- Agent 菜单点击外部区域自动收起，发送按钮统一显示“发送”，推理控件缩短并对超长文字使用省略号。

## 2026-12-04 MAUI 静态加载页修复验证

- 实际检查发现发布进程正常运行且窗口响应，但原根组件通过 Router 查找不存在的页面，WebView 只显示 `wwwroot/index.html` 静态加载文本。
- MAUI `Routes.razor` 已改为直接渲染 `MainLayout`，WorkspaceShell 初始化失败或超时会显示错误和重试按钮。
- 重新发布并实际启动 `ParaWorkspace.Desktop.Maui.exe` 8 秒，进程保持响应，窗口句柄正常。
- Release 构建通过，0 错误；桌面测试 `20/20`。

## 2026-12-04 修复 MAUI 启动停留在加载页

- 根因是 MAUI 根组件使用 Router 查找不存在的页面路由，异常时 WebView 只保留 `index.html` 的“正在加载 ParaWorkspace…”静态内容。
- 根组件改为直接渲染 `MainLayout`，WorkspaceShell 初始化增加 20 秒超时、错误信息和重试按钮。
- 数据库或依赖注入初始化失败时现在显示明确错误，不再永久停留在加载页。
- Release 构建通过，0 错误。桌面测试 `20/20`。

## 2026-12-04 设置页模型配置与 Agent 下拉最终调整

- 设置页新增 Copilot、Claude 运行环境配置卡，分别选择模型商和模型，API Key 复用模型商管理中的 SecureStorage 凭据。
- 聊天页移除模型选择，模型完全由设置页 Agent 配置决定。
- Agent 选择改为下拉式展开选择，支持单选或多选 Codex、Copilot、Claude。
- Release 构建通过，桌面测试 `20/20`。

## 2026-12-04 设置页 Agent 运行环境与聊天页 Agent 下拉

- 设置页现在按 Codex 运行环境的形式提供 Copilot、Claude 配置卡，可分别选择模型商和模型。凭据复用模型商管理中的 SecureStorage 记录。
- 聊天页移除模型选择控件，模型由设置页的 Agent 配置决定。
- 聊天页 Agent 选择改为下拉式多选，支持单选或多选 Codex、Copilot、Claude。
- 多 Agent 发送按各自设置的模型和模型商创建会话，不再读取同一个 Codex 模型下拉。
- Release 构建通过，桌面测试 `20/20`。

## 2026-12-04 Claude 单测卡住终态修复

- Claude CLI 在第三方网关错误时可能只发送 assistant 文本 `API Error: ...`，不发送 result。适配器现在将 `API Error`、`model_not_found` 和 `authentication_error` 识别为错误终态，并在 10 分钟无终态时返回超时错误。
- 这避免单测 Claude 时 UI 永久显示“正在思考”。最新桌面测试 `20/20`，Release 构建通过。

## 2026-12-04 Claude 卡住诊断与终态保护

- Claude CLI 在第三方 API 失败时可能把 `API Error: ...` 作为 assistant 文本事件输出而不发送 result。适配器现在把该文本识别为终态错误，不再继续显示“正在思考”。
- Claude 单轮增加 10 分钟超时保护，未收到终态事件时返回明确错误，避免 UI 无限转圈。
- Release 构建通过，桌面测试 `20/20`，Claude 协议测试 `7/7`。

## 2026-12-04 多 Agent 模型选择按 Agent 分离

- 修复聊天页模型下拉只读取 Codex 当前模型商的问题。单选 Agent 时显示该 Agent 的模型，多选 Agent 时显示 Codex、Copilot、Claude 各自绑定的模型摘要。
- 多选发送时每个会话按自身 Agent 绑定的模型创建，不再把 Codex 当前模型传给 Claude 或 Copilot。
- 模型商管理中的 Agent 绑定保留为唯一配置来源，Codex 当前模型商与 Copilot/Claude 绑定模型相互独立。
- Release 构建通过，桌面测试 `20/20`。

## 2026-12-04 Claude CLI 适配器能力补齐

- 保留 `claude.exe` 作为 Claude Agent runtime，由 C# `ParaWorkspace.Sdk.Claude` 负责进程生命周期和 JSONL 协议。
- 独立模型商绑定现在显式传递 `ANTHROPIC_BASE_URL`、`ANTHROPIC_MODEL`、API key，并在初始化请求中使用同一模型 ID，避免 CLI 默认模型覆盖模型商配置。
- Claude CLI 用户消息支持文本附件、图片 base64 内容块和 Skill 文件内容注入，保留流式输出、AskUserQuestion、权限审批、中断和会话 ID 延迟确认。
- MCP 仍使用 Claude CLI 的配置发现机制，应用没有把含敏感凭据的 MCP JSON 写入磁盘。
- Release 构建通过，桌面测试 `20/20`，Claude 协议测试 `7/7`。

## 2026-12-04 Claude 模型来源兼容修复

- Claude Agent 当前通过 `claude` CLI 的 JSONL 原生协议运行，不是直接调用 Anthropic C# SDK。`claude-sonnet-4-5-20250929` 是 Claude CLI 在没有命中有效 Agent 模型绑定时采用的默认模型，因此会触发第三方账户 404。
- 解析器现在兼容升级前缺少 `ModelProviderId` 的 Agent 绑定，只要接入点或模型存在即可继续使用；模型商管理重新保存后会补齐绑定到具体模型商。
- Claude 完全没有有效模型配置时改为明确提示用户在模型商管理中勾选 Claude 并选择模型，不再静默使用 CLI 默认模型。

## 2026-12-04 模型商管理绑定 Agent

- 按用户要求移除设置页中的 Copilot/Claude 独立配置卡，配置入口统一回到“模型商管理”。
- 模型商编辑表单新增“可用于 Agent”选择，可将同一个模型商分别绑定到 Copilot、Claude。Codex 继续使用当前模型商。
- Agent 绑定保存到独立 provider 配置，API Key 仍按 Agent、模型商和接入点隔离写入 SecureStorage。取消绑定会删除对应 Agent 绑定，不影响 Codex 模型商记录。
- Copilot 和 Claude runtime 优先读取其绑定的模型商；没有绑定时才回退到旧的共享 provider。
- Release 构建通过，桌面测试 `20/20`，`git diff --check` 通过。

## 2026-12-04 Copilot、Claude 独立模型商配置

- 根据 Copilot SDK BYOK 官方配置，Copilot 使用独立的 `NamedProviderConfig`，支持 `openai`/`anthropic` provider 类型、`baseUrl`、`bearerToken`、`wireApi` 和显式模型。
- 设置页新增 Copilot 和 Claude 独立模型配置卡。每个 Agent 可单独保存名称、接入点、模型 ID、协议和 API Key，API Key 只进入 SecureStorage。
- 独立配置保存到现有 `agent_profiles` 表，Codex 模型商表继续只服务 Codex。未配置独立 Agent provider 时保留旧的共享 provider 回退行为。
- Claude 配置会使用账户支持的实际模型 ID，避免固定发送 `claude-sonnet-4-5-20250929` 导致第三方账户返回 404。
- 新增独立配置和凭据隔离测试，桌面测试通过 `20/20`。官方参考：[Copilot SDK BYOK](https://docs.github.com/en/copilot/how-tos/copilot-sdk/auth/byok)、[Copilot SDK provider 配置](https://github.com/microsoft/copilot-sdk/blob/main/docs/auth/byok.md)、[Claude 模型生命周期](https://docs.anthropic.com/en/docs/about-claude/models/model-deprecations)。

## 2026-12-04 多 Agent Codex、Claude、Copilot 复测

- Claude 原生 CLI 的真实 `initialize` 响应不带会话 ID，适配器现在允许无恢复目标的新会话使用待确认标识，并在首个带 `session_id` 的事件到达后保存真实 ID。真实 probe 已从“初始化失败”推进到 `STATE=Succeeded`、收到 `TextDelta` 和 `Completed` 事件。
- Claude 恢复已有会话时仍要求原生响应返回真实 ID，避免把新会话误当成旧会话恢复。
- Copilot SDK 随包 runtime 已能建立原生会话，第三方网关请求仍受该 runtime 的网络代理/DNS 栈影响。当前 probe 错误为连接隧道或 DNS 错误，Codex 代理路径不受影响。错误详情已在 UI 中显示。
- Release 构建和桌面测试继续通过，桌面测试 `19/19`，Claude 协议测试 `7/7`。

## 2026-12-04 Codex 第二轮回复重复与转圈修复

- 根据桌面截图确认完整回复已写入消息列表，但 `AgentTabRuntime.Output` 未在终态清理，`SyncActiveTab` 又把同一文本继续作为流式回复渲染，造成第二次重复显示和持续转圈。
- 修复为只有活动 Run 才向输入区提供 `StreamingText` 和处理状态，回复落库后清空临时输出缓冲。完成、失败和取消状态均不会继续显示流式 spinner。
- Release 构建通过，0 错误；桌面测试 `19/19` 通过。

## 2026-12-04 Codex 单 Agent 无回复修复

- 通过 `tools/live-probe` 使用应用自身 `CodexDesktopRuntime`、第三方 provider、审批和 App Server 完成真实 Codex 单 Agent 闭环，结果为 `STATE=Succeeded`、`EVENT_KINDS=Approval,Command,Completed,ContextUsage,Status,TextDelta`、文件修改成功。
- 定位到桌面发布目录 `runtime/codex.exe` 是 Git LFS 指针文本文件（134 字节），而 Codex 可执行文件发现逻辑只检查文件存在，导致 MAUI 优先启动无效指针。新增可执行文件有效性检查，自动跳过 LFS 指针并回退系统安装的真实 Codex。
- Codex 失败事件现在会在主工作区显示具体错误文本，不再只显示“错误”标签，下一次提问会清理上一轮错误。
- 新增 LFS 指针发现回归测试。完整 Release 构建通过，桌面测试在修复后串行复测通过 `19/19`，`git diff --check` 通过。
- 使用仓库中的 LFS 指针路径作为显式 `PW_CODEX_EXE` 再跑真实 probe，运行时自动回退到系统 Codex，结果为 `STATE=Succeeded`、`RESULT=PASS`。
- 继续核对升级前 `~/.codex/config.toml`，发现其中保存了 `CODEX_CLI_PATH`。MAUI 启动回调现在优先读取该旧路径，并在 LFS 指针无效时继续尝试 Windows Codex 包，避免回调提前返回无效 bundled 文件。

## 2026-12-04 启动状态、停止恢复与 Agent 工具栏

- 修复启动进入已有会话时误显示“停止”：历史会话的 UI TAB 初始状态改为完成态，不再把 `Queued` 当作正在运行。
- 修复新建对话继承上一会话运行状态：创建新会话时清理当前运行标记、流式文本、处理状态、错误和比较组引用。
- 修复停止后下一轮提问显示错误：取消/停止产生的引擎取消事件不再作为错误展示，Run 进入 `Cancelled` 或 `StopUnconfirmed` 后清理 TAB 错误提示；下一次发送会重新清空 TAB 的运行状态。
- 将“本次 Agent”选择改为紧凑横向控件，与“工作区”选择处于同一工具栏行，固定 34px 高度，避免撑大其他控制项。
- `dotnet build .\ParaWorkspace.Desktop.slnx -c Release --no-restore` 通过，0 错误、12 个警告；桌面测试 `18/18`、Claude 协议测试 `7/7`；`git diff --check` 通过。

## 2026-12-04 第三方模型商认证接入与完整回归

- 读取并核对用户级 Codex 配置，确认旧版使用自定义 `model_provider`、Responses 网关和 Bearer 凭据。新增 `CodexUserConfig`，仅读取 provider 名称、地址、模型和上下文窗口，并把配置中的令牌迁移到 MAUI `SecureStorage`；令牌不写入源码、SQLite、命令行参数、日志或 Run 快照。
- 新增 `AgentProviderResolver`，Codex、Copilot 和 Claude 首次建立原生会话时共享当前模型商配置。Codex App Server 使用临时 `CODEX_API_KEY`；Copilot 使用 Microsoft Copilot SDK 会话级 BYOK provider，关闭 GitHub/CAPI 原厂登录；Claude 子进程使用 `ANTHROPIC_BASE_URL`、`ANTHROPIC_API_KEY` 和 `ANTHROPIC_AUTH_TOKEN`，不依赖 `/login`。
- SQLite 多实例租约使用 Serializable 事务和 30 秒 busy timeout，运行句柄在关闭事件通道前等待排队的 Run/事件持久化写入，避免第二实例结束后仍占用数据库文件。
- `dotnet restore .\ParaWorkspace.Desktop.slnx` 成功；`dotnet build .\ParaWorkspace.Desktop.slnx -c Release --no-restore` 成功，0 错误、14 个警告（NU1507 多包源和既有 MAUI 弃用警告）。
- `dotnet run --project tests\ParaWorkspace.Desktop.Tests\ParaWorkspace.Desktop.Tests.csproj -c Release --no-restore` 通过 18/18，新增 Codex 第三方 provider 解析测试，多实例共享数据库测试通过。
- `dotnet run --project tests\ParaWorkspace.Sdk.Claude.Tests\ParaWorkspace.Sdk.Claude.Tests.csproj -c Release --no-restore` 通过 7/7。`ParaWorkspace.Desktop.IntegrationTests` 当前是 Library 项目，没有可执行入口，因此 `dotnet run` 不适用，已由解决方案 Release build 验证编译。
- 本轮未宣称三引擎真实模型调用已完成。网关可用性、模型商密钥有效性和 Windows ARM64 发布版端到端交互仍需在目标环境复测。

## 2026-12-03 真实引擎验证工具与 Copilot 认证定位

- 复测发现网络已恢复（`https://api.github.com` 返回 200），`copilot -p` 在命令行可直接返回 `READY`，Copilot CLI 本身已登录。
- 新增 `tools/live-probe` 真实验证工具：经应用自身的 `IAgentRuntime` 与 `AgentRunCoordinator` 驱动一次真实任务（读取 `marker.txt`、改写为 `STATUS=DONE`、返回回复），并输出终态、事件种类、审批次数和文件真实内容。支持 Codex、Copilot、Claude 三个引擎，工作区与数据库均为临时目录。
- 用该工具定位 Copilot 问题：SDK 随包 `copilot-runtime` 与用户安装的 Copilot CLI 是不同二进制，登录态不互通。共享用户 `~/.copilot` 数据目录无效；注入 `gh auth token` 取得的令牌也无效，而同一令牌在 CLI 侧可用。属于外部运行时限制，非代码缺陷。
- 期间验证并纠正了一个错误尝试：把用户 CLI 直接当作 SDK stdio runtime 启动会在 Node 初始化阶段崩溃（`Assertion failed: ncrypto::CSPRNG`），因此恢复为优先使用随包 runtime。
- Copilot runtime 增加按官方支持顺序解析 GitHub 令牌的能力（`COPILOT_GITHUB_TOKEN`/`GH_TOKEN`/`GITHUB_TOKEN`，回退到 `gh auth token`），令牌只注入对应子进程环境，不落盘、不进日志或快照。
- Claude 仍返回 `Invalid API key`；Codex App Server 可建立线程但报告缺少 `CODEX_API_KEY`。三引擎的真实模型调用均受外部认证条件限制。
- `dotnet build ParaWorkspace.Desktop.slnx -c Release` 0 错误；桌面测试 16/16、Claude 协议测试 5/5 通过。
## 2026-12-03 协调器并行、停止与租约的执行证据

- 测试项目新增对 `ParaWorkspace.Desktop.Agent` 的引用，并以可观测的探针运行时补充三项协调器集成测试，替代此前仅凭代码实现标注的验收结论。
- 「三目录并行执行与隔离」：群发生成三个独立 Run，探针记录的峰值并发≥2，三个引擎的文本输出、终态和事件归属互不串联。
- 「停止单个 Run 不影响同组其他 Run」：停止会调用引擎真实 `InterruptAsync`，目标 Run 进入取消终态，同组另一 Run 仍为成功终态。
- 「父子目录写入租约串行化」：父目录与其子目录的两个 Run 峰值并发为 1，租约释放后均正常完成。
- 验收矩阵据此把 A05、A10 调整为 `Partial`（应用层有执行证据，真实模型进程部分仍待认证解除），并新增 `Partial` 状态定义。
- `dotnet build ParaWorkspace.Desktop.slnx -c Release` 0 错误，警告仅为既有 NU1507 多包源提示；桌面测试 16/16、Claude 协议测试 5/5 通过。
- 复测外部认证仍未解除：Claude 返回 `Invalid API key`，`https://api.github.com` SSL 连接失败且未设置任何 GitHub 令牌环境变量。
## 2026-12-03 原生认证继承与 Worktree 真实闭环

- 实测本机 Claude Code 2.0.50 与 GitHub Copilot CLI 1.0.104-3。探测发现客户端为每个会话强制独立配置目录会使原生登录失效、原生会话记录切碎，因此改为默认继承用户配置目录，仅在显式设置状态目录时才隔离。Claude 侧同时把启动参数构建抽为可测方法。
- 新增 Claude 协议测试「默认继承用户 Claude 配置目录」，断言默认启动不注入 `CLAUDE_CONFIG_DIR`、显式配置时才传入隔离目录。
- 新增桌面测试「同基准 Worktree 隔离与未提交修改保护」，使用真实临时 Git 仓库验证：两个参与者使用同一基准提交、各自独立目录与分支、互不串写、主项目目录未被修改，且主项目存在未提交修改时拒绝创建 Worktree 并保留该修改。该测试首次运行即发现断言缺陷并修正，当前稳定通过。
- `dotnet restore` 成功；`dotnet build ParaWorkspace.Desktop.slnx -c Release --no-restore` 0 错误；桌面测试 13/13、Claude 协议测试 5/5 通过；Windows ARM64 发布成功，目录为 `artifacts/Windows/ParaWorkspace.Desktop`。
- 真实三引擎模型闭环仍受外部认证阻塞：Claude 返回 `Invalid API key · Please run /login`，Copilot 因无法访问 `api.github.com` 无法校验令牌。解除动作记录在 `docs/multi-agent-acceptance.md`。
## 2026-12-03 多 Agent 升级基础与工作区模式

- Core 新增 `AgentKind`、Conversation/NativeSession 身份、Run 状态、交互请求、群发 Dispatch、动态 TAB 和 Direct/Worktree 工作区契约。Agent 新增按引擎注册器和协调器，提供全局并发上限、同会话锁、目录父子重叠租约、独立取消、真实 interrupt、停止未确认状态、事件流和 Run/事件持久化。
- 保留现有 Codex App Server。新增官方 `Microsoft.Copilot.SDK` 2.0.6 Coding Agent 适配器，支持 spawned stdio、独立状态目录、session 创建/恢复、文本 delta、工具事件、permission、用户输入和 abort。新增 `ParaWorkspace.Sdk.Claude` 原生 JSONL 协议库与 Claude runtime，协议闭环测试见下文。
- 现有工作区输入区增加 Codex/Copilot/Claude 复选选择、目标 Agent 提示、动态比较 TAB、当前 Run/本组停止和工作区模式选择。多选发送为每个引擎创建独立 Conversation/Run，普通发送默认进入当前 TAB。
- Infrastructure 增加 SQLite 版本化幂等迁移、旧库备份、NativeSessionId 回填、Agent Profile/比较组/Run/事件/租约表和独立 DbContext 持久化。Worktree 服务要求主 Git 目录干净，从同一基准提交创建独立目录和分支，失败不回退主目录。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功。`dotnet build ParaWorkspace.Desktop.slnx -c Release --no-restore` 成功，0 错误，保留 NU1507 双包源和 MAUI 弃用警告。Desktop 测试 12/12、Claude 协议测试 4/4 通过。
- 真实 Copilot/Claude CLI、认证、模型工具闭环、三引擎并行审批/MCP/附件和完整 Windows 桌面交互尚未完成，详见 `docs/multi-agent-acceptance.md`，不能宣称三 Agent 完整验收通过。
- Windows ARM64 发布脚本成功，发布目录为 `artifacts/Windows/ParaWorkspace.Desktop`，产物包含 MAUI 应用、Codex runtime 和 Microsoft Copilot SDK 的 `copilot.exe`/`copilot-runtime.exe` 资产。发布包未捆绑未经验证的 Claude CLI。
- 用户输入请求现在通过公共 `AgentUserInputRequest` 进入 UI 弹窗，审批与提问分别绑定 Run。Claude/Copilot 的回调令牌随 Run 取消，协调器在进程内租约之外使用 SQLite 租约覆盖多实例目录冲突。最新确定性测试仍为 Desktop 12/12、Claude 4/4。

## 2026-12-03 Claude C# 协议适配基础

- 新增 `ParaWorkspace.Sdk.Claude` 独立类库，使用明确的原生进程路径、参数数组、工作目录和专用 `CLAUDE_CONFIG_DIR`，实现 UTF-8 JSONL 标准输出读取、独立标准错误读取、分段帧大小保护、控制请求 ID 匹配、初始化、用户消息、interrupt、控制回复和进程树回收。
- 新增 `ClaudeDesktopRuntime`，将 Claude 原生会话 ID 兼容保存到现有会话字段。恢复未被原生响应确认时明确失败，不静默创建新会话。工具权限请求和 AskUserQuestion 通过独立回调处理，附件、Skills、MCP 和 Goal 未验证能力明确返回失败。
- `dotnet restore`（使用 `https://api.nuget.org/v3/index.json`）成功。协议类库 Release build 0 错误，`ParaWorkspace.Sdk.Claude.Tests` 可执行测试 4/4 通过，覆盖嵌套流式 delta、完整消息、控制请求/响应 ID、异常帧限制，以及临时假进程的真实 stdin/stdout JSONL 初始化、工具控制请求回调、用户消息、终态和 interrupt 闭环。
- `dotnet restore ParaWorkspace.Desktop.slnx` 成功；完整方案 `dotnet build ParaWorkspace.Desktop.slnx -c Release --no-restore` 通过，0 错误、13 个警告（NU1507 双包源和 MAUI `Application.MainPage` 弃用）。`ParaWorkspace.Desktop.Tests` 9/9 与 Claude 协议测试 4/4 通过。真实 Claude CLI、真实模型工具闭环和 Windows 桌面交互仍未在本机完成，不能据此宣称 Claude 生产验收通过。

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

## 2026-12-03 多引擎持久化基础

- SQLite 初始化增加显式 `pw_schema_versions` 版本表和幂等迁移。旧 `conversations` 表保留 `CodexThreadId`，并补齐 `NativeSessionId`、Agent 身份、工作目录和隔离模式列，已有线程会回填为原生会话标识。
- 新增 Agent 配置、比较组参与者、Run、事件和工作区租约表。`IAgentPersistenceStore` 为每次操作创建独立 DbContext，支持部分输出、状态、事件序号去重以及父子目录租约冲突检查。
- 旧数据库迁移、重复初始化、Run/事件持久化和目录租约测试通过。`dotnet restore ParaWorkspace.Desktop.slnx` 成功，`dotnet build ParaWorkspace.Desktop.slnx -c Release --no-restore` 0 错误（11 个 NU1507 多包源警告），`dotnet run --project tests/ParaWorkspace.Desktop.Tests/ParaWorkspace.Desktop.Tests.csproj -c Release --no-build` 通过 9/9。真实三引擎闭环、桌面交互和 Windows ARM64 发布验收仍待完成。

## 2026-12-04 MAUI 启动卡住修复

- 根因是 `WorkspaceShell` 向 `ChatWorkspace` 传入了不存在的 `OnAgentsChanged` 参数。Blazor 在根组件渲染阶段抛出 `InvalidOperationException`，因此窗口只显示静态的“正在加载 ParaWorkspace…”。
- 将调用改为组件已有的 `OnToggleAgent="ToggleAgent"` 参数，保留 Agent 单选和多选行为。移除 MAUI 项目中无法解析 `ErrorBoundary` 的无效组件，并在 UI 项目增加可显示完整异常的启动错误边界，便于后续启动异常定位。
- `dotnet build .\\ParaWorkspace.Desktop.slnx -c Release --no-restore --disable-build-servers -m:1` 成功，0 错误；`dotnet run --project .\\tests\\ParaWorkspace.Desktop.Tests\\ParaWorkspace.Desktop.Tests.csproj -c Release --no-restore` 通过 `20/20`。
- Windows ARM64 发布命令成功：`dotnet publish .\\src\\ParaWorkspace.Desktop.Maui\\ParaWorkspace.Desktop.Maui.csproj -c Release -f net10.0-windows10.0.19041.0 -r win-arm64 --self-contained false --no-restore`。使用最新发布目录启动后，Windows 可访问性树已显示完整侧栏、工作区、聊天输入框、Agent 选择器和发送区，不再显示“正在加载”或全局错误页。

## 2026-12-05 Claude 第三方凭据与 stream-json 修复

- 根因确认：Claude Agent 绑定了“并行企业网关”，但运行时只读取 `agent-provider:*` 独立凭据，没有回退读取该绑定模型商的 `provider:*` SecureStorage 凭据。修复后优先使用 Agent 专属凭据，缺少时复用绑定模型商凭据，不把密钥写入源码、日志或 SQLite。
- Claude CLI 2.0.50 的 `stream-json` 接入改为 `--print --input-format stream-json --output-format stream-json --include-partial-messages --verbose`。移除未被 Claude CLI 公共协议确认的自定义 `initialize` 控制帧，首条用户帧负责创建或恢复会话，系统事件中的会话 ID持久化到本地数据库。
- 实际 Windows ARM64 发布包单独选择 Claude 测试时，`Invalid API key · Please run /login` 已不再出现。原生进程实际使用第三方模型 `glm-5.4-inner`，网关返回 `404 model_not_found`，说明认证路径已经生效，剩余问题是该模型在当前网关账户组未配置支持。旧 Claude 会话的恢复失败也不再被当作认证成功依据。
- Claude 原生协议客户端新增脱敏的 stderr 和协议帧诊断，进程异常时保留终止原因和帧类型，不记录完整请求内容或凭据。
- Release 构建成功，0 错误；桌面回归测试 `20/20`；Claude 协议测试 `7/7`；Windows ARM64 发布成功，发布目录为 `src/ParaWorkspace.Desktop.Maui/bin/Release/net10.0-windows10.0.19041.0/win-arm64/publish`。

## 2026-12-05 Claude Anthropic Messages 直连验收

- 模型商管理中新增“测试 Claude 接口”，使用绑定模型商的 SecureStorage 凭据向 `<baseUrl>/v1/messages` 发送 Anthropic 请求。当前 `GLM-5.4-Inner` 返回 `Anthropic Messages 已返回：OK`，证明模型商后台的模型、凭据和 Anthropic 协议均可用。
- Claude Agent 对配置为 `wireApi=anthropic` 的第三方模型商改走同一 Anthropic Messages 直连路径，保留 `claude.exe` 作为无第三方 Anthropic 配置时的原生回退。实际 Windows ARM64 发布包单独选择 Claude，发送“请只回复 OK”，聊天区收到并保存 `OK`，比较标签显示“Claude · 请只回复 OK 完成”。
- 之前 CLI 返回的 `model_not_found` 来自 Claude Code 内部尝试原厂模型和回退模型，不代表当前网关的 `GLM-5.4-Inner` 不可用。当前直连路径已避开该内部模型回退。
- Release 构建成功，0 错误；桌面回归测试 `20/20`；Claude 协议测试 `7/7`；Windows ARM64 发布成功。

## 2026-12-05 Copilot 第三方 Responses 网络修复

- 根因是 Copilot SDK runtime 在当前 Windows 代理环境中启用 WebSocket Responses 后，通过本地代理建立 tunnel 失败，返回 WinSock `10106`。主机对 `api.blsc.dev` 的 HTTP 请求本身可达。
- Copilot runtime 增加 `COPILOT_CLI_DISABLE_WEBSOCKET_RESPONSES=true` 和 SDK `NetworkConfig.ResolveProxy`。对于配置了第三方 `responses` provider 的 Copilot Agent，应用直接发送 Bearer 鉴权的 Responses SSE 请求，绕过 runtime 的代理 tunnel，保留 Copilot SDK 作为无第三方 provider 时的回退路径。
- Release 构建成功，0 错误；桌面回归测试 `20/20`；Windows ARM64 发布成功。最终发布目录为 `src/ParaWorkspace.Desktop.Maui/bin/Release/net10.0-windows10.0.19041.0/win-arm64/publish`。真实 Copilot 直连回复仍需在该最终发布包中复测。
- 最终包已重新生成，Copilot runtime 同时使用 SDK `NetworkConfig.ResolveProxy` 和 `COPILOT_CLI_DISABLE_WEBSOCKET_RESPONSES=true`。本轮窗口切换时进程被系统回收，尚未取得最终 Copilot 回复文本，因此不把构建结果当作 Copilot 端到端通过。

## 2026-12-08 Mac 本机桌面发布

- MAUI 新增 Mac Catalyst 入口、项目目录选择器、Finder 打开、钥匙串凭据存储及 Codex 搜索路径。Windows 与 Web 继续使用 Kestrel MCP 转发，Mac 的回环监听器复用同一鉴权及请求构造逻辑。
- `scripts/publish-mac.sh` 在 Mac 上生成本机架构的应用，检查 Info.plist、Mach-O 架构和应用签名，再用 ditto 归档。使用步骤及实机验证任务见 `docs/MACOS.md`。
- Windows 主机执行解决方案 restore 和 Release build 成功，桌面可执行回归 32/32 通过，包括 Messages 回环工具实际写文件和执行 Git。源码包解压后分别构建 Mac Catalyst ARM64 和 x64 托管目标，两个构建均为 0 错误。发布脚本通过 Bash 语法检查。
- 上述结果覆盖托管编译和 Windows 回归。Xcode 原生链接、Mac 钥匙串和图形界面中的 Agent 执行需在 Mac 上验收。

### Mac ARM64 实机验收

- 通过 SSH 在 macOS 27.2.1（arm64）校验源码归档和 .NET SDK 10.0.404，Release 编译桌面回归程序，0 警告、0 错误。32/32 在 Mac 上实际通过，覆盖 Messages 工具写文件、运行本机 Git 及独立 Worktree。
- Codex CLI 0.163.0 的 Apple 芯片发行包通过 SHA-256 校验，App Server 的 stdio initialize 成功。其工作区可写沙箱在独立测试仓库创建 mac-agent-check.txt，并调用 Git 看到该新增文件。
- 为 Xcode 27 增加单窗口 UIScene 配置及 SceneDelegate，Mac 目标选用 MAUI 10.0.110。Windows 上复核解决方案 restore、Release build、32/32 回归及 Mac ARM64 托管编译成功。Mac 上 plutil 校验 Info.plist 成功。
- Mac 执行发布脚本时，xcodebuild 报当前开发目录为 CommandLineTools；尚待完整 Xcode 27.2 生成 .app 并验证图形窗口和钥匙串。

- 目标 Mac 已安装 maui-maccatalyst 工作负载集 10.0.404，应用项目按 maccatalyst-arm64 在 Mac 上还原成功。实机的独立构建目录含一次性发布任务，会在 Xcode 安装和首次初始化完成后执行打包、签名校验及启动检查。等待期限为 24 小时。当前应用包交付状态以该目录的 publish-state.txt 和实际归档为准。
