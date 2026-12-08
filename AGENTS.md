# ParaWorkspace.Desktop 开发约束

- 回复使用中文，代码目标为 .NET 10、C#、.NET MAUI Blazor Hybrid、Razor Class Library、EF Core SQLite。
- 所有修改只发生在本目录。`E:\source\ParaWorkspace` 仅作为只读参考。
- Codex App Server 和 Anthropic Messages 通用直连运行时是当前支持的 Agent 执行引擎。旧 Copilot 数据仅保留数据库兼容读取，不再接入运行时。凭据只能进入 MAUI SecureStorage 或平台安全凭据存储。
- 不把 API Key、PAT、Cookie、JWT 或主机密码写入源码、日志、SQLite、提示词或提交。
- 完成修改后执行 restore、Release build 和可执行测试，并在 `docs/PROGRESS.md` 记录客观证据。
