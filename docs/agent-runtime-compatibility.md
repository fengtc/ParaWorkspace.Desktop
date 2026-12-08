# Agent Runtime 兼容性

| 引擎 | 接入版本/承载 | 已实现 | 尚未验证或限制 |
|---|---|---|---|
| Codex | 本地 `codex app-server`，项目内锁定 schema 0.163.0 | 新建/恢复会话、流式通知、命令和文件事件、审批、interrupt、MCP 配置、Goal/Compact、附件 | 目标机器上的完整三引擎并行和最新 CLI 兼容性仍需实机复核 |
| 通用直连 | Anthropic Messages HTTP/SSE | 流式文本、工具调用与结果回传、审批、中断、SQLite 历史消息 | 需要兼容 Messages 的接入点、模型和 API Key |

Copilot 已停止接入。旧数据库中的 Copilot 历史会话和配置记录保留用于兼容读取，但不会在新版本中启动、选择或保存 Copilot runtime。

## 认证和凭据

Codex 继续使用既有安全存储和 CLI 配置。通用直连使用所绑定模型商的凭据。应用代码只读取安全凭据引用，凭据不进入命令行参数、SQLite、Run 快照、异常或测试输出。

旧 Claude 会话继续从 SQLite 读取消息；首次直连时使用当前会话对应的 direct 标识。

## 平台

解决方案目标为 `net10.0`，MAUI Windows 目标为 `net10.0-windows10.0.19041.0`，当前开发环境实测 RID 为 `win-arm64`。通用直连使用 .NET HTTP 客户端访问模型网关。

## 能力口径

编译通过、SDK 初始化、模型列表或 Fake 协议测试只证明代码路径或协议行为。真实 Agent 工具闭环、认证、模型服务、MCP 和 Windows 桌面交互必须在对应环境单独记录证据。
