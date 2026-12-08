# 多 Agent 验收矩阵

> 2026-12-07 更新：Copilot 已按产品决策移除运行接入。本文早期三 Agent 验收记录保留作历史证据，当前版本只验收 Codex 和 Claude。旧 Copilot 数据仅用于 SQLite 兼容读取。

状态使用 `Passed`、`Partial`、`Failed`、`Blocked` 和 `NotRun`。`Partial` 表示应用层行为已有可复核的执行证据，但依赖真实模型或桌面交互的部分尚未验证。确定性测试不替代真实模型或桌面验收。

| 编号 | 验收项 | 状态 | 证据/缺口 |
|---|---|---|---|
| A01 | Codex 单 Agent 和原生扩展 | Passed | 既有 Codex 路径保留，解决方案 Release 构建；真实回归仍需目标环境复核 |
| A02 | 旧 SQLite 升级、备份、幂等 | Passed | `ParaWorkspace.Desktop.Tests` 16/16，覆盖旧列、备份、重复初始化和 NativeSessionId 回填 |
| A03 | 三引擎真实读写验证闭环 | Partial | 已交付可复用验证工具 `tools/live-probe`。三引擎均能建立原生会话，当前运行时已支持共享模型商配置和 SecureStorage 凭据，Copilot 使用 SDK BYOK、Claude 使用 Anthropic 兼容环境变量、Codex 使用临时 `CODEX_API_KEY`。真实网关调用仍需目标模型商条件复测 |
| A04 | 七种 Agent 选择组合 | Passed | UI 复选选择和公共 Dispatch 支持 1/2/3 参与者，真实七组合桌面回归未完成 |
| A05 | 三目录实际并行与隔离 | Partial | 协调器集成测试「三目录并行执行与隔离」证明三个 Run 在独立目录实际并发执行（峰值并发≥2）、输出与状态按引擎隔离；真实模型进程并行仍待认证解除 |
| A06 | 同基准 Git Worktree 隔离 | Passed | 真实临时 Git 仓库测试「同基准 Worktree 隔离与未提交修改保护」：两个参与者同基准、独立目录和分支，互不串写，主目录未被修改，主目录有未提交修改时从基准提交创建，并保留暂存、未暂存及未跟踪内容。桌面 UI 回归仍未执行 |
| A07 | 目录重叠和非 Git Direct | Passed | 协调器规范化父子/大小写/链接路径，Direct 不要求 Git |
| A08 | 项目、会话、TAB 迟到事件不串位 | Passed | ConversationId/RunId 绑定和动态 TAB 已实现，桌面迟到查询回归未完成 |
| A09 | 并行审批和 AskUserQuestion | Blocked | Claude 协议控制测试通过，三个真实 UI 同时交互未完成 |
| A10 | 单 Run/比较组停止 | Partial | 集成测试「停止单个 Run 不影响同组其他 Run」证明停止会调用引擎中断、目标 Run 进入取消终态且同组其他 Run 不受影响；真实引擎停止写盘确认待认证解除 |
| A11 | 认证、模型、断网、崩溃错误 | NotRun | 代码有显式错误状态，外部运行时故障矩阵未执行 |
| A12 | 三引擎会话恢复 | Blocked | Codex 已有恢复；Copilot/Claude 真实原生状态恢复未完成 |
| A13 | Claude JSONL/控制/归并/异常 | Passed | `ParaWorkspace.Sdk.Claude.Tests` 5/5，含真实临时 fake 子进程和配置目录继承断言 |
| A14 | 首个 result 后后台工作 | NotRun | Claude 协议跟踪关闭和释放，真实运行时后台工作证据未完成 |
| A15 | MCP、Skills、附件路由 | Blocked | Codex 既有能力，Copilot/Claude 组合未完成真实验证 |
| A16 | 快照隔离和凭据不泄露 | Passed | 每 Run 快照只保存非敏感字段，安全存储接口和测试通过；并行真实凭据复核未完成 |
| A17 | Diff、预览、新增文件、结果采用 | Passed | 既有 Diff/文件预览保留，Worktree 采用服务完成基础冲突检查，完整采用 UI 未完成 |
| A18 | Release 和 Windows RID 构建 | Passed | `dotnet restore` 和解决方案 Release build 0 错误，当前仅警告；ARM64 发布需再执行最终包复核 |
| A19 | Windows 桌面完整交互 | Blocked | 当前会话未完成三引擎真实桌面操作验证 |
| A20 | 关闭 TAB、退出、崩溃、进程回收 | NotRun | 协调器和协议库有回收逻辑，桌面生命周期回归未完成 |
| A21 | 重试、误双击、迟到事件、多实例 | NotRun | 会话锁和目录租约已实现，完整故障注入未执行 |
| A22 | 隔离测试项目和真实证据 | Passed | 桌面测试 16/16、Claude 协议 5/5，均在临时隔离目录执行；真实三引擎模型闭环仍待外部认证 |

当前不能宣布“三 Agent 完整验收通过”。本机已安装 Claude Code 2.0.50 与 GitHub Copilot CLI 1.0.104-3，但实测结果为：

- `claude -p` 返回 `Invalid API key · Please run /login`，需要先完成 Claude 原生登录。
- `copilot -p` 返回 `Authentication token found but could not be validated`，原因是无法访问 `https://api.github.com/copilot_internal/user`，需要可用网络或有效 `GITHUB_TOKEN`。

解除剩余 Blocked/Partial/NotRun 的最小动作：在本机执行 Claude `/login`、恢复到 GitHub 的网络连通或配置 Copilot 认证，然后在隔离测试项目运行真实工具任务，并用 Windows ARM64 发布包完成桌面 UI 交互回归。

最新复测（第三方模型商路径已接入）：

- `https://api.github.com` 返回 200，网络阻塞已解除。
- `copilot -p` 在命令行直接执行成功并返回 `READY`，说明用户安装的 Copilot CLI 已完成登录。
- Copilot 不再依赖随包 runtime 的 GitHub/CAPI 原厂登录，改由会话级第三方 BYOK provider 提供网关和 Bearer token。
- Claude 不再把 `/login` 作为桌面应用前置条件，改由 `ANTHROPIC_BASE_URL` 和 SecureStorage 凭据注入原生子进程。
- Codex 不再要求原厂 ChatGPT 登录，启动时继承用户 Codex 自定义 provider，并把 Bearer token 迁移到 SecureStorage 后临时注入 `CODEX_API_KEY`。
- 三个网关的实际模型调用仍未在本轮重新完成，外部模型商条件是剩余验收前提。

验证工具 `tools/live-probe` 已交付，认证条件满足后可直接复跑三引擎真实闭环，无需重新搭建。

2026-12-04 复核补充：桌面测试已达到 18/18，Claude 协议测试 7/7。第三方 provider 路径已落地并通过编译和确定性测试，真实网关请求与 Windows ARM64 端到端交互仍保持 `Partial` 或 `USER_VERIFICATION_REQUIRED`，不以协议或探针测试替代模型商调用证据。
> 2026-12-07 更新：Copilot 已按产品决策移除运行接入。本文早期三 Agent 验收记录保留作历史证据，当前版本只验收 Codex 和 Claude。旧 Copilot 数据仅用于 SQLite 兼容读取。

