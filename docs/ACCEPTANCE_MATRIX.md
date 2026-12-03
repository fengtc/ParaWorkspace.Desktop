# 验收矩阵

| 项目 | 状态 | 证据 |
|---|---|---|
| 独立 .NET 10 Solution | PASS | `dotnet build ParaWorkspace.Desktop.slnx -c Release` 0 错误 |
| MAUI Blazor Hybrid Windows ARM64 | PASS | `ParaWorkspace.Desktop.Maui.dll` 生成 |
| SQLite 初始化与重启恢复 | PASS | 自定义测试 2/2 |
| 项目目录和文件预览 | PASS | 文件服务测试、路径穿越拒绝 |
| Codex App Server SDK | PASS | 本地 SDK 项目编译，协议适配器已接入 |
| 真实模型对话 | PASS | 本机 Provider 返回高、低推理测试消息，App Server 存档记录模型及档位 |
| 输入区权限、模型和推理 | PASS | Windows 发布版复核四个入口，App Server 存档确认发出的模型、推理及默认权限组合 |
| 命令审批 | PASS | Octop-CC 历史弹窗、命令退出码 0 和随后保存的模型回复 |
| MCP 工具真实联调 | USER_VERIFICATION_REQUIRED | 仍需可用 MCP Server 与真实模型工具调用 |
| Windows 发布目录 | PASS | `artifacts/Windows/ParaWorkspace.Desktop.Composer` |
