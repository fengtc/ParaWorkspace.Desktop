# 阻塞项

Copilot Agent 已按产品决策移除，不再作为待解决引擎。旧 Copilot 历史记录仅保留数据库兼容读取。

| ID | 状态 | 说明 |
|---|---|---|
| B-CODEX-CREDENTIAL | RESOLVED | 本机已保存的 Provider 通过 Windows 发布版真实对话回归 |
| B-APPROVAL-E2E | RESOLVED | Octop-CC 会话捕获审批弹窗，随后只读命令退出码 0，模型回复已保存 |
| B-MCP-E2E | USER_VERIFICATION_REQUIRED | 需要可用 MCP Server 和模型调用 |
| B-NUGET-SOURCE | OPEN | 配置存在 nuget.org 和 baget 两个源，出现 NU1507 |
| B-SQLITE-ADVISORY | OPEN | SQLitePCLRaw.lib.e_sqlite3 2.1.11 报 NU1903，应在依赖升级后复核 |
| B-THIRD-PARTY-MODEL-E2E | PARTIAL | Claude 的第三方 Anthropic Messages 路径已在 Windows ARM64 发布包真实返回 `OK`。Copilot 已停止接入，不再作为运行时验收项 |
