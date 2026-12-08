# ParaWorkspace.Desktop V0.1

ParaWorkspace.Desktop 是一个 C# First、Local First 的 Windows 多 Agent Desktop 客户端。它使用 .NET 10 MAUI Blazor Hybrid、Razor Class Library、EF Core SQLite，并接入本地 Codex App Server 和 Anthropic Messages 通用直连运行时。工作区支持单 Agent、动态比较 TAB、Direct 主目录和 Git Worktree 隔离。

## 构建

Mac 桌面版在 Mac 上运行 Agent，可直接操作本机项目。在 Mac 的源码根目录运行 `bash scripts/publish-mac.sh`。环境准备、应用包位置和本地 Git 验证步骤见 [Mac 部署说明](docs/MACOS.md)。

浏览器版使用 Windows 主机运行 Agent。首次在该主机设置 Web 密码，然后启动服务：

```powershell
.\scripts\run-web.ps1 -SetPassword
.\scripts\run-web.ps1
```

本机入口为 [http://localhost:5268](http://localhost:5268)。详见 [Web 部署与远程访问](docs/WEB.md)。

```powershell
dotnet restore .\ParaWorkspace.Desktop.slnx
dotnet build .\ParaWorkspace.Desktop.slnx -c Release
.\scripts\publish-windows.ps1
```

发布目录位于 `artifacts/Windows/ParaWorkspace.Desktop`。当前发布使用框架依赖模式，需要 Windows ARM64 机器安装 .NET 10 Desktop Runtime。Codex CLI 需要预先安装并可在 PATH 中找到，或在设置页填写路径。

## 运行

执行 `scripts/run-windows.ps1`，首次启动会在本地应用数据目录建立 SQLite 数据库。打开工作区后选择 Codex 原生或通用直连。独立 Worktree 从本地 Git 提交创建。主目录中的未提交修改、暂存内容和未跟踪文件保留在原处。模型端点和密钥由各引擎运行时或平台安全存储管理，客户端不保存明文密钥。

## 验证边界

本地 SQLite 迁移、项目文件访问、Razor UI、Codex/通用直连运行时编译、Messages 工具调用回环测试和 Windows ARM64 Release 构建已验证。模型工具闭环、审批、MCP 和完整 Windows 桌面交互仍需要在受控环境配置运行时和认证后验收，客户端不会伪造成功结果。详细状态见 `docs/multi-agent-acceptance.md`。
