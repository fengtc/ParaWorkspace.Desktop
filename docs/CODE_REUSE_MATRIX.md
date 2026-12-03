# 代码迁移矩阵

| 原始位置 | 原始功能 | 迁移 | 目标位置 | 处理与验证 |
|---|---|---|---|---|
| `ParaWorkspace.Agent/ProcessCodexAppServerRuntime.cs` | App Server 启动、thread、turn、通知、interrupt | 是 | `src/ParaWorkspace.Desktop.Agent/CodexDesktopRuntime.cs` | 精简为单用户本地运行时，Release 编译通过 |
| `ParaWorkspace.Agent/CodexRuntimeOptions.cs` | Codex 路径和默认模型 | 是 | `src/ParaWorkspace.Desktop.Agent/CodexRuntimeOptions.cs` | 改为桌面端选项，编译通过 |
| `ParaWorkspace.Infrastructure/Persistence/WorkspaceDbContext.cs` | EF Core 数据模型 | 否 | `src/ParaWorkspace.Desktop.Infrastructure/DesktopDbContext.cs` | 重新建模为本地项目、会话、消息、Provider、MCP、设置 |
| `ParaWorkspace.Infrastructure/Persistence/EfSessionStore.cs` | 会话和事件持久化 | 部分 | `WorkspaceRepository.cs` | 去除租户授权，保留 thread ID 与消息恢复，SQLite 测试通过 |
| `ParaWorkspace.UI/Components/WorkspaceShell.razor` | Razor 工作区交互参考 | 部分 | `src/ParaWorkspace.Desktop.UI/Components/*` | 重新实现中文桌面布局、真实 Repository/Agent 调用，UI Release 编译通过 |
| `.dependencies/codex-sdk-csharp/src/CodexSdk.AppServer` | 协议、传输、进程桥 | 是 | `.dependencies/codex-sdk-csharp/src/CodexSdk.AppServer` | 锁定原项目已验证源码，SDK 项目编译通过 |
| 原项目企业 API、Worker、MCP Gateway、PostgreSQL | 企业服务 | 否 | 无 | 不属于 V0.1 本地桌面验收范围 |
