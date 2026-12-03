# 测试报告

## 自动化测试

命令 `dotnet run --project tests/ParaWorkspace.Desktop.Tests/ParaWorkspace.Desktop.Tests.csproj -c Release --no-restore`。

- SQLite 初始化、项目、会话、消息、Codex thread ID、设置重启恢复：PASS。
- 文本文件读取与路径穿越拒绝：PASS。
- 总计：2/2 PASS。

## 构建与发布

- `dotnet build ParaWorkspace.Desktop.slnx -c Release`：PASS，0 错误。
- `dotnet publish src/ParaWorkspace.Desktop.Maui/ParaWorkspace.Desktop.Maui.csproj -c Release -f net10.0-windows10.0.19041.0 -r win-arm64 --self-contained false`：PASS。
- 已启动发布目录中的 `ParaWorkspace.Desktop.Maui.exe`，进程保持运行超过 5 秒后正常结束验证：PASS。

真实模型、审批和 MCP 联调未伪造，状态为 USER_VERIFICATION_REQUIRED。
