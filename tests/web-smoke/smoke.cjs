// Run after publishing the Windows web host to artifacts/Web.
const { chromium } = require("playwright-core");
const assert = require("node:assert/strict");
const { randomUUID } = require("node:crypto");
const { spawn, spawnSync } = require("node:child_process");
const { once } = require("node:events");
const fs = require("node:fs");
const path = require("node:path");
const http = require("node:http");
const os = require("node:os");
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

async function main() {
    const directory = fs.mkdtempSync(path.join(os.tmpdir(), "pw-web-test-"));
    const workspace = path.join(directory, "project");
    fs.mkdirSync(workspace);
    const hostDir = path.resolve(__dirname, "../../artifacts/Web");
    const exe = path.join(hostDir, "ParaWorkspace.Web.exe");
    const scope = "Smoke-" + randomUUID();
    const env = { ...process.env, ASPNETCORE_ENVIRONMENT: scope, Desktop__DatabasePath: path.join(directory, "workspace.db") };
    const password = randomUUID();
    const gateway = http.createServer(async (req, res) => {
        const chunks = [];
        for await (const chunk of req) chunks.push(chunk);
        const body = JSON.parse(Buffer.concat(chunks));
        if (req.url !== "/v1/messages" || body.model !== "fixture" || req.headers["x-api-key"] !== "fixture") {
            res.writeHead(400).end(); return;
        }
        const returnedTool = body.messages.some(m => Array.isArray(m.content) && m.content.some(x => x.type === "tool_result"));
        if (!returnedTool) {
            res.writeHead(200, { "Content-Type": "application/json" });
            res.end(JSON.stringify({ content: [{ type: "tool_use", id: "smoke", name: "write_file",
                input: { path: "marker.txt", content: "approved" } }] }));
            return;
        }
        res.writeHead(200, { "Content-Type": "text/event-stream" });
        const send = data => res.write("data: " + JSON.stringify(data) + "\n\n");
        send({ type: "content_block_start", index: 0, content_block: { type: "text", text: "" } });
        send({ type: "content_block_delta", index: 0, delta: { type: "text_delta", text: "STREAM_FIRST" } });
        await sleep(1500);
        send({ type: "content_block_delta", index: 0, delta: { type: "text_delta", text: "_DONE" } });
        send({ type: "message_stop" }); res.end();
    });
    let host, browser;
    try {
        gateway.listen(0, "127.0.0.1"); await once(gateway, "listening");
        const portProbe = http.createServer().listen(0, "127.0.0.1");
        await once(portProbe, "listening");
        const origin = "http://127.0.0.1:" + portProbe.address().port;
        await new Promise(resolve => portProbe.close(resolve));
        // Exercise the documented setup command against a separately launched published host.
        const script = path.resolve(__dirname, "../../scripts/run-web.ps1");
        const setup = spawnSync("powershell.exe", ["-NoProfile", "-File", script, "-SetPassword", "-Environment", scope],
            { env, input: password + "\n", windowsHide: true });
        assert.equal(setup.status, 0);
        host = spawn(exe, ["--Workspace:Url", origin], { cwd: hostDir, env, windowsHide: true, stdio: "ignore" });
        for (let i = 0; i < 60; i++) {
            if ((await fetch(origin + "/login").catch(() => null))?.ok) break;
            await sleep(250);
        }
        assert.equal((await fetch(origin + "/_blazor/negotiate?negotiateVersion=1", { method: "POST" })).status, 401);
        assert.equal((await fetch(origin + "/login", { method: "POST" })).status, 400);
        browser = await chromium.launch({ channel: "msedge", headless: true });
        const context = await browser.newContext({ viewport: { width: 1440, height: 900 } });
        await context.addInitScript(() => {
            window.workspaceSockets = [];
            window.WebSocket = class extends WebSocket {
                constructor(...args) {
                    super(...args);
                    if (this.url.includes("/_blazor")) window.workspaceSockets.push(this);
                }
            };
        });
        const page = await context.newPage();
        page.setDefaultTimeout(12000);
        await page.goto(origin);
        await page.getByLabel("Web 登录密码").fill("incorrect");
        await page.getByRole("button", { name: "登录工作区" }).click();
        await page.getByRole("alert").getByText("密码无效。").waitFor();
        await page.getByLabel("Web 登录密码").fill(password);
        await page.getByRole("button", { name: "登录工作区" }).click();
        await page.locator(".desktop-shell").waitFor();
        assert.equal((await context.request.post(origin + "/_blazor/negotiate?negotiateVersion=1",
            { headers: { Origin: "http://foreign.invalid" } })).status(), 403);
        console.log("PASS login and authenticated interactive workspace");
        await page.getByRole("button", { name: /模型商管理/ }).click();
        await page.getByLabel("名称", { exact: true }).fill("Smoke Gateway");
        await page.getByLabel("接入点", { exact: true }).fill("http://127.0.0.1:" + gateway.address().port);
        await page.getByLabel("API Key").fill("fixture");
        await page.locator("#provider-model-ids").fill("fixture");
        await page.getByRole("button", { name: "保存模型商" }).click();
        await page.getByText("模型商已保存。").waitFor();
        await page.locator(".settings-trigger").click();
        const card = page.locator(".agent-runtime-card").filter({ hasText: "通用直连" });
        await card.locator("select").selectOption({ label: "Smoke Gateway" });
        await card.getByRole("button").click();
        await page.getByText("通用直连 配置已保存。").waitFor();
        await page.locator('[title="新建项目"]').click();
        await page.getByLabel("项目名称").fill("Web smoke");
        page.once("dialog", dialog => dialog.accept(workspace));
        await page.getByRole("button", { name: "选择文件夹" }).click();
        await page.getByRole("button", { name: "创建项目", exact: true }).click();
        await page.getByRole("button", { name: /工作区/ }).first().click();
        await page.locator(".agent-picker summary").click();
        assert.equal(await page.getByRole("radio", { name: "Codex", exact: true }).isChecked(), true);
        await page.getByRole("radio", { name: "Claude", exact: true }).check();
        await page.waitForFunction(() => document.querySelector(".agent-picker summary")?.textContent.trim() === "Agent（Claude）");
        await page.locator("[data-chat-input]").fill("Write marker.txt then reply.");
        await page.locator("[data-chat-send]").click();
        await page.getByRole("alertdialog").waitFor();
        assert.equal(fs.existsSync(path.join(workspace, "marker.txt")), false);
        const count = await page.evaluate(() => {
            const sockets = window.workspaceSockets;
            sockets.at(-1).close(4001, "smoke disconnect");
            return sockets.length;
        });
        await page.waitForFunction(n => window.workspaceSockets.length > n
            && window.workspaceSockets.at(-1).readyState === WebSocket.OPEN, count, { timeout: 45000 });
        await page.getByRole("button", { name: "允许本次" }).click({ timeout: 30000 });
        await page.locator(".streaming-message").getByText("STREAM_FIRST", { exact: true }).waitFor();
        await page.locator(".from-agent:not(.streaming-message)").getByText("STREAM_FIRST_DONE").waitFor();
        assert.equal(fs.readFileSync(path.join(workspace, "marker.txt"), "utf8"), "approved");
        console.log("PASS host project, websocket reconnect during approval, file write and streamed response");
        await page.reload();
        await page.getByText("STREAM_FIRST_DONE", { exact: true }).waitFor();
        await page.setViewportSize({ width: 390, height: 844 });
        await page.getByRole("button", { name: "项目与导航" }).click();
        await page.locator(".project-link").filter({ hasText: "Web smoke" }).waitFor();
        await page.getByRole("button", { name: "退出登录" }).click();
        await page.getByLabel("Web 登录密码").waitFor();
        assert.equal((await context.request.post(origin + "/_blazor/negotiate?negotiateVersion=1")).status(), 401);
        console.log("PASS persisted history, mobile navigation and logout");
    } finally {
        if (browser) await browser.close();
        if (host && host.exitCode === null) { const exited = once(host, "exit"); host.kill(); await exited; }
        gateway.close();
        const prefix = "ParaWorkspace.Web/" + scope + "/";
        const list = spawnSync("cmdkey.exe", ["/list"], { encoding: "utf8", windowsHide: true }).stdout || "";
        for (const line of list.split(/\r?\n/)) {
            const index = line.indexOf(prefix);
            if (index >= 0) spawnSync("cmdkey.exe", ["/delete:" + line.slice(index).trim()], { windowsHide: true });
        }
        fs.rmSync(directory, { recursive: true, force: true, maxRetries: 5 });
    }
}
main().catch(error => { console.error(error.message); process.exitCode = 1; });
