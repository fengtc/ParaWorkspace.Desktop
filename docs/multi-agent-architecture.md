# 多 Agent 架构

当前产品接入的 Agent 为 Codex 原生和通用直连。Copilot 的 runtime、SDK 和 UI 入口已移除。旧数据库中的 Copilot 标识仅保留兼容读取。

## 边界

应用仍是本地优先的 .NET 10 MAUI Blazor Hybrid 客户端。`Desktop.Core` 定义厂商无关的 Agent、Conversation、Run、交互请求和工作区契约。`Desktop.Agent` 注册 Codex 原生和通用直连 两个运行时。`Desktop.Infrastructure` 负责 SQLite 迁移、Run/事件持久化、凭据引用和工作区准备。`Desktop.UI` 只通过公共契约调用运行时。

## 身份关系

`AgentKind` 表示 Codex 或通用直连（存储标识 claude）。旧 Copilot 枚举值只用于读取历史数据。项目由 `ProjectPath` 归属，会话由 `ConversationId` 保持稳定身份。一个项目对应一个 Direct 工作目录，项目下保存该项目的多个会话历史。对话框切换 Agent 时保持当前 `ConversationId`、项目、目录和消息历史，只重置并建立目标 Agent 的原生 session，切换时将已有文本上下文注入新引擎。`WorkingDirectory`、`NativeSessionId` 和模型属于该会话，恢复时继续使用原工作目录和当前 Agent 的厂商原生上下文。不同项目的 Run 使用独立取消令牌、会话锁和目录租约，可以并行执行。一次输入只生成一个 `RunId`，`ComparisonGroupId` 只保留给 Worktree 生命周期和停止控制。

## 事件流

UI 将参与者交给 `AgentRunCoordinator`。互不重叠的多 Agent Run 先取得各自的全局并发许可、会话锁和目录租约，再统一放行 Runtime 启动。运行时事件按 Run 写入内存 Channel 和 SQLite `agent_events`，文本增量追加到该 Run 的部分输出。完成、失败、取消和停止未确认均保存为明确状态。TAB 销毁只影响展示，协调器仍持有活动 Run。

## 运行时

Codex 继续使用锁定的 C# App Server 封装。通用直连由 MessagesDesktopRuntime 通过 Anthropic Messages 请求模型并处理工具循环。两个运行时都复用安全凭据存储，不把密钥放入模型快照、SQLite 或日志。

## 交互

公共审批回调携带 Run 归属，UI 显示 Agent、工作目录和请求内容。通用直连的写入和命令工具按对话选项请求审批。未验证的原生能力返回明确失败，不把普通文本请求标记为原生等价功能。

## 工作区

Direct 模式使用规范化后的项目目录，一个项目只对应一个工作目录和多个会话。Worktree 模式允许主目录存在未提交修改，从同一 `BaseCommitSha` 创建独立 worktree 和分支，记录实际目录、基准和分支。目录租约拒绝相同目录、父子目录和 Windows 大小写等重叠。Worktree 创建失败时不会回退到主目录。结果采用接口只允许在预览和冲突检查后继续，当前版本尚未开放自动合并或自动提交。

## 数据升级

`WorkspaceRepository.InitializeAsync` 在 `EnsureCreatedAsync` 后执行幂等版本迁移。旧库迁移前生成可恢复备份，补齐会话身份列和 Agent 表，并把旧 `CodexThreadId` 回填到 `NativeSessionId`。每个持久化操作使用独立 `DbContext`，避免并行 Run 共享非线程安全上下文。
