# 真实引擎验证探针

`tools/live-probe` 使用应用自身的 `IAgentRuntime` 实现和 `AgentRunCoordinator`，
对指定引擎执行一次真实任务闭环：读取工作目录中的 `marker.txt`，将其内容改写为
`STATUS=DONE`，并返回回复文本。退出码 0 表示 Run 进入成功终态且文件已被真实修改。

## 用法

```powershell
dotnet build .\tools\live-probe\ParaWorkspace.LiveProbe.csproj -c Release
dotnet run --project .\tools\live-probe\ParaWorkspace.LiveProbe.csproj -c Release --no-build -- direct
dotnet run --project .\tools\live-probe\ParaWorkspace.LiveProbe.csproj -c Release --no-build -- codex
```

探针在临时目录创建工作区和 SQLite 副本，不触碰用户真实项目或数据库。

## 可选环境变量

- `PW_CODEX_EXE`：Codex 可执行文件路径。

## 输出字段

- `STATE`：Run 终态。
- `EVENT_KINDS`：本次收到的事件种类，用于确认流式与工具事件是否真实产生。
- `APPROVALS`：工具审批回调被触发的次数。
- `FILE_CONTENT`：任务结束后目标文件的真实内容。
- `RESULT`：`PASS` 要求终态成功且文件已写入 `STATUS=DONE`。

## 当前已知的外部前置条件

- 通用直连需要在探针进程的环境中提供 PW_MESSAGES_BASE_URL、PW_MESSAGES_MODEL 和 PW_MESSAGES_API_KEY。探针仅在内存中保存密钥。
- Codex：需要为所选模型商提供密钥（App Server 报告 `Missing environment variable: CODEX_API_KEY`）。
