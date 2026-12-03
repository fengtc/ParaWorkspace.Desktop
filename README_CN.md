# ParaWorkspace.Desktop V0.1

ParaWorkspace.Desktop 是一个 C# First、Local First 的 Windows Codex Desktop 客户端。它使用 .NET 10 MAUI Blazor Hybrid、Razor Class Library、EF Core SQLite 和本地 Codex App Server，支持本地项目、会话恢复、真实流式 Agent 事件、命令与文件修改事件、MCP 配置和 Skills 导航。

## 构建

```powershell
dotnet restore .\ParaWorkspace.Desktop.slnx
dotnet build .\ParaWorkspace.Desktop.slnx -c Release
.\scripts\publish-windows.ps1
```

发布目录位于 `artifacts/Windows/ParaWorkspace.Desktop`。当前发布使用框架依赖模式，需要 Windows ARM64 机器安装 .NET 10 Desktop Runtime。Codex CLI 需要预先安装并可在 PATH 中找到，或在设置页填写路径。

## 运行

执行 `scripts/run-windows.ps1`，首次启动会在本地应用数据目录建立 SQLite 数据库。打开设置页检查 Codex 可执行程序，选择项目目录后即可创建真实会话。模型端点和密钥由 Codex CLI 管理，客户端不保存明文密钥。

## 验证边界

本地 SQLite、项目文件访问、Razor UI、Agent SDK 编译和 Windows ARM64 发布已验证。真实模型流式联调、审批回调和 MCP 工具调用需要用户在受控环境配置模型凭据后验收，客户端不会伪造成功结果。
