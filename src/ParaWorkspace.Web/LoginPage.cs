using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;

namespace ParaWorkspace.Web;

internal static class LoginPage
{
    public static string Version(string verifier) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(verifier)));

    public static string ReadPassword()
    {
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var input = new StringBuilder();
        for (;;)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); return input.ToString(); }
            if (key.Key == ConsoleKey.Backspace && input.Length != 0) input.Length--;
            if (!char.IsControl(key.KeyChar)) input.Append(key.KeyChar);
        }
    }

    public static IResult Render(HttpContext context, IAntiforgery antiforgery, bool configured,
        string message = "", int status = 200)
    {
        var token = antiforgery.GetAndStoreTokens(context);
        var content = configured
            ? $"""
              <form method="post" action="/login">
              <input type="hidden" name="{WebUtility.HtmlEncode(token.FormFieldName)}" value="{WebUtility.HtmlEncode(token.RequestToken)}">
              <label>Web 登录密码<input type="password" name="password" required maxlength="1024" autocomplete="current-password" autofocus></label>
              <button>登录工作区</button></form>
              """
            : "<p>请先在 Windows 主机的项目目录中运行 <code>scripts/run-web.ps1 -SetPassword</code> 设置密码，再刷新此页。</p>";
        return Results.Content($$"""
            <!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>登录 · ParaWorkspace</title><style>
            *{box-sizing:border-box}body{margin:0;min-height:100dvh;display:grid;place-items:center;padding:20px;background:#f3f5f7;color:#202934;font:16px "Segoe UI",sans-serif}
            main{background:white;border:1px solid #dae1e6;border-radius:12px;padding:28px;width:min(100%,380px)}
            h1{font-size:24px;margin:0 0 22px}input,button{display:block;width:100%;padding:10px;border:1px solid #b6c0c9;border-radius:6px;margin:7px 0;font:inherit}
            button{background:#b84522;color:white;border:0;margin-top:16px;cursor:pointer}p{line-height:1.6}p:empty{display:none}
            </style><main><h1>ParaWorkspace</h1>{{content}}<p role="alert">{{WebUtility.HtmlEncode(message)}}</p></main></html>
            """, "text/html; charset=utf-8", statusCode: status);
    }
}
