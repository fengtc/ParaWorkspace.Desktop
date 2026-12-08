# Web 工作区

Web 端使用 .NET 10 Blazor Interactive Server。一个 Windows 用户运行主机服务，已登录的浏览器可以操作该用户有权访问的项目和命令。Codex 原生和 Messages 通用直连都在主机执行。

## 在本机启动

有源码和 .NET 10 SDK 时，在仓库根目录执行：

```powershell
.\scripts\run-web.ps1 -SetPassword
.\scripts\run-web.ps1
```

使用同一 Windows 账户设置密码和运行服务。打开 <http://localhost:5268> 输入 Web 密码。重复执行 `-SetPassword` 可以重设密码。主机使用 Windows 凭据管理器保存密码验证值和 Web 模型商密钥。

脚本默认使用与发布版相同的 `Production` 环境。通过 Visual Studio 启动 `Development` 实例时，使用 `.\scripts\run-web.ps1 -SetPassword -Environment Development` 为该实例设置密码。两个环境独立保存凭据。

## 使用发布包

```powershell
dotnet publish src/ParaWorkspace.Web -c Release -o artifacts/Web
.\artifacts\Web\ParaWorkspace.Web.exe --set-password
.\artifacts\Web\ParaWorkspace.Web.exe
```

部署整份发布目录。目标 Windows 主机需安装对应架构的 ASP.NET Core 10 Runtime。Codex 模式还需本机可执行的 Codex，Worktree 模式需 Git。通用直连使用兼容 Anthropic Messages 的模型商。

## 项目、模型商与会话

- 默认读取该 Windows 账户下的 ParaWorkspace SQLite 数据库，可以打开桌面端已有的项目、模型商绑定和聊天历史。浏览器创建项目时输入**主机上的绝对目录**。
- 同一 Windows 账户下，新版 MAUI 与 Production Web 共享按模型商 ID 和接入地址保存的 API Key。升级后启动一次新版桌面端即可导入已有模型商密钥，也可以直接在网页的模型商管理中保存。其他 Web 环境、Web 登录密码和 MCP 凭据分别存储。可用 `Desktop__DatabasePath` 指向独立的 SQLite 文件，父目录须存在。
- 在对话页选择 Agent、模型和执行权限。审批显示在发起请求的浏览器页面。原标签页短暂断线时，服务器最多保留交互状态 10 分钟；在保留期内可重连并回应原审批。刷新或更换设备后可查看已经保存的历史。服务重启后需重新发起中断的任务。

## 使用 Mac 或手机浏览器

在 Windows 主机配置 Kestrel 的 HTTPS 证书；证书名称需匹配客户端访问的主机名，客户端需信任该证书。可以通过 Windows 证书存储和 Kestrel 配置提供证书。例如，证书已安装在当前账户的 Personal/My 存储并带有私钥时：

```powershell
$env:Kestrel__Certificates__Default__Subject = "workspace.example.com"
$env:Kestrel__Certificates__Default__Store = "My"
$env:Kestrel__Certificates__Default__Location = "CurrentUser"
.\scripts\run-web.ps1 -Url https://workspace.example.com:5268
```

将示例域名替换为主机的真实名称，确保该名称可解析、端口可达。各设备打开同一个 HTTPS 地址登录。Web 端按配置的来源校验请求；默认的本机 HTTP 地址仅供主机上的浏览器使用。当前是单用户工作区，不能用一个实例隔离多个互不信任的用户。

## 回归验证

先生成 `artifacts/Web` 发布包，再在安装了 Microsoft Edge 和 Node.js 的 Windows 主机执行：

```powershell
npm install --prefix tests/web-smoke
npm test --prefix tests/web-smoke
```

测试使用独立的临时项目、SQLite 数据库和凭据前缀。回环网关发起写文件请求，浏览器实测登录、审批中断线重连、文件写入、流式回复、历史恢复、窄屏导航和退出登录。
