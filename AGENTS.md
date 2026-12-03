# ParaWorkspace.Desktop 开发约束

- 回复使用中文，代码目标为 .NET 10、C#、.NET MAUI Blazor Hybrid、Razor Class Library、EF Core SQLite。
- 所有修改只发生在本目录。`E:\source\ParaWorkspace` 仅作为只读参考。
- Codex App Server 是唯一 Agent 执行引擎，凭据只能进入 MAUI SecureStorage 或平台安全凭据存储。
- 不把 API Key、PAT、Cookie、JWT 或主机密码写入源码、日志、SQLite、提示词或提交。
- 完成修改后执行 restore、Release build 和可执行测试，并在 `docs/PROGRESS.md` 记录客观证据。
