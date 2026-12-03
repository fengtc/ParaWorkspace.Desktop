# V0.1 产品需求

## 目标

提供一个不依赖企业后端、可在 Windows 本地运行的 Codex AI Coding 客户端。

## P0

- 左侧导航、项目和会话历史，中央聊天工作区，模型、沙箱、审批状态展示。
- Codex 可执行程序发现和 App Server 进程启动。
- SQLite 保存项目、会话、消息、thread ID、Provider、MCP 和 UI 设置。
- 真实 Thread/Turn API、流式通知、命令和文件修改事件、停止操作。
- 受控的项目目录文件预览和路径穿越拒绝。
- Windows ARM64 发布目录和启动脚本。

## V0.1 边界

不包含企业 API、OIDC、PostgreSQL、Docker、DevExpress、企业微信或远程 Worker。
