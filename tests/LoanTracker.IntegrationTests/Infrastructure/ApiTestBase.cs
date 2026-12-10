namespace LoanTracker.IntegrationTests.Infrastructure;

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LoanTracker.Api.Contracts;

/// <summary>Resets the shared database before each test and offers HTTP helpers.</summary>
[Collection(ApiCollection.Name)]
public abstract class ApiTestBase(ApiFactory factory) : IAsyncLifetime
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private HttpClient? _client;

    protected ApiFactory Factory { get; } = factory;

    protected HttpClient Client => _client ??= Factory.CreateClient();

    protected FakeLoanFileReader Reader => Factory.Reader;

    public virtual Task InitializeAsync() => Factory.ResetAsync();

    public Task DisposeAsync()
    {
        _client?.Dispose();
        return Task.CompletedTask;
    }

    protected async Task<HttpResponseMessage> UploadAsync(string lenderCode, string fileName, string content)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(content));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", fileName);
        form.Add(new StringContent(lenderCode), "lenderCode");
        return await Client.PostAsync(new Uri("/api/imports", UriKind.Relative), form);
    }

    /// <summary>Uploads and asserts the expected status, returning the batch.</summary>
    protected async Task<ImportBatchDto> ImportAsync(string lenderCode, string fileName, string content, HttpStatusCode expected = HttpStatusCode.Created)
    {
        using var response = await UploadAsync(lenderCode, fileName, content);
        Assert.Equal(expected, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ImportBatchDto>(Json))!;
    }

    protected async Task<T> GetAsync<T>(string url)
    {
        using var response = await Client.GetAsync(new Uri(url, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }
}
