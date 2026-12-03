using System.IO.Compression;

internal sealed class SkillHubFixture : HttpMessageHandler, IHttpClientFactory
{
    public Uri? Url { get; private set; }
    public int Downloads { get; private set; }
    public bool InvalidPackage { get; set; }

    public HttpClient CreateClient(string name) => new(this, false) { BaseAddress = new Uri("https://example.test/") };
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Url = request.RequestUri!;
        var response = new HttpResponseMessage();
        if (Url.AbsolutePath == "/api/skills")
        {
            response.Content = new StringContent("""{"code":0,"data":{"total":21,"skills":[{"slug":"fixture","name":"示例","description_zh":"中文说明","version":"1.0","score":99,"namespace":{"handle":"writer"}}]}}""");
        }
        else
        {
            Downloads++;
            using var bytes = new MemoryStream();
            using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, true))
            {
                using (var writer = new StreamWriter(zip.CreateEntry("fixture/SKILL.md").Open()))
                    writer.Write("---\nname: fixture\ndescription: 中文说明\n---\n");
                zip.CreateEntry(InvalidPackage ? "../invalid.txt" : "fixture/references/example.txt");
            }
            response.Content = new ByteArrayContent(bytes.ToArray());
        }
        return Task.FromResult(response);
    }
}
