# 在 Mac 本机运行 ParaWorkspace

Mac 桌面版使用 MAUI Blazor Hybrid。项目目录、SQLite 会话、文件工具和 Git 子进程都位于运行应用的 Mac 上。模型请求发往 Agent 所绑定的模型商。

## 构建本机应用

本次构建使用 Xcode 27.2、.NET SDK 10.0.404 和同版本工作负载集。安装完整 Xcode 并完成首次启动后，在包含 `Directory.Packages.props` 的源码根目录执行以下命令。[Apple 工作负载版本说明](https://github.com/dotnet/macios/releases/tag/dotnet-10.0.1xx-xcode27.2.10000)

```sh
xcodebuild -version
dotnet workload install maui-maccatalyst --version 10.0.404
bash scripts/publish-mac.sh
```

脚本按构建进程的架构选择 Apple 芯片或 Intel，验证主程序架构与签名，并显示应用和归档的完整路径。用 Finder 打开输出的 `.app`，或解压 `artifacts/macOS/<rid>/ParaWorkspace-Desktop.zip` 后将其中的应用拖到“应用程序”。这是在自己 Mac 上构建运行的流程。向其他用户分发时需要另外安排 Developer ID 签名及公证。[微软 Mac Catalyst 发布说明](https://learn.microsoft.com/dotnet/maui/mac-catalyst/deployment/publish-outside-app-store?view=net-maui-10.0)

## 配置并验证本地执行

1. 在“模型商管理”添加接入地址、模型和 API Key。Mac 使用自己的钥匙串。随后在 Agent 设置中分别绑定模型商。
2. Codex 需要 Mac 上的 `codex`。终端执行 `command -v codex`，将返回的绝对路径填入 Codex 设置。Claude 使用本项目的 Anthropic Messages 直连工具，无需安装 Claude CLI。
3. 在“项目”中选择 Mac 上的项目文件夹。在对话页选择 Agent、模型和“主目录”。需要修改文件时选择“工作区可写”。
4. 用一个可写的测试 Git 仓库提问：“请运行 pwd 和 git status --short，将当前分支名写入 mac-agent-check.txt，再读回文件。”按当前审批策略确认后，在 Mac 终端进入同一仓库，用 `cat mac-agent-check.txt` 和 `git status --short` 核对实际改动。需要隔离改动时，再选择“独立 Worktree”。
