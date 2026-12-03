# 架构

```text
MAUI Host -> Desktop.UI (Razor) -> Desktop.Core interfaces
                         |-> Desktop.Infrastructure (EF Core SQLite, file service)
                         |-> Desktop.Agent (CodexSdk.AppServer)
```

`Desktop.Core` 只包含模型和接口。`Desktop.Infrastructure` 管理本地 SQLite 和项目文件访问。`Desktop.Agent` 通过锁定于原项目已验证 commit `3bccb4650e7292d32f48fbbff94c202a20b2797b` 的 `codex-sdk-csharp` App Server 源码启动 `codex app-server`，使用协议 schema 0.163.0，完成 initialize、thread/start 或 thread/resume、turn/start、通知订阅和 turn/interrupt。`Desktop.UI` 不依赖 MAUI API，项目目录输入通过 `IJSRuntime` 提供，未来可复用于 Web 宿主。`Desktop.Maui` 负责窗口、SecureStorage、依赖注入和 BlazorWebView。

SQLite 数据库默认位于 `%LOCALAPPDATA%\ParaWorkspace.Desktop\workspace.db`。Codex thread ID 写入会话记录，消息和事件按本地时间保存，未把凭据写入任何表。
