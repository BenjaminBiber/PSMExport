using System.Collections;
using System.Reflection;
using System.Text;
using System.Text.Json;
using BenjaminBiber.PSM_Api;
using BenjaminBiber.PSM_Api.Data.Clients;
using BenjaminBiber.PSM_Api.Data.Options;
using BenjaminBiber.PSM_Api.Data.Services;
using Microsoft.Extensions.Configuration;
using PSM_Download.Components;
using PSM_Download.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ExportColumnRegistry>();
builder.Services.AddSingleton<CsvBuilder>();
builder.Services.AddSingleton<ApiCsvBuilder>();
builder.Services.AddScoped<IPsmExportService, PsmExportService>();
builder.Services.AddPsmApiClients(options =>
    builder.Configuration.GetSection("PsmApi").Bind(options));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();


app.UseAntiforgery();

app.MapGet("/export", async (string? columns, IPsmExportService exportService, ExportColumnRegistry registry, CancellationToken ct) =>
{
    var columnIds = ParseColumnSelection(columns, registry.DefaultColumnIds);
    var csv = await exportService.BuildCsvAsync(columnIds, ct);
    var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
    return Results.File(encoding.GetBytes(csv), "text/csv; charset=utf-8", "psm-export.csv");
});

app.MapGet("/api-export", async (string? method, IPsmApiClient apiClient, ApiCsvBuilder csvBuilder, IHttpClientFactory httpClientFactory, IConfiguration configuration, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(method))
    {
        return Results.BadRequest("Method is required.");
    }

    if (TryResolveRawApiPath(method, out var rawApiPath))
    {
        var rawItems = await LoadRawItemsAsync(httpClientFactory, configuration, rawApiPath!, ct);
        var rawCsv = csvBuilder.BuildCsv(rawItems);
        var rawEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        var rawFileName = $"{ApiCsvBuilder.ToFileName(method)}.csv";
        return Results.File(rawEncoding.GetBytes(rawCsv), "text/csv; charset=utf-8", rawFileName);
    }

    var methodInfo = typeof(IPsmApiClient).GetMethod(method, BindingFlags.Public | BindingFlags.Instance);
    if (!IsGetAllMethod(methodInfo))
    {
        return Results.BadRequest("Unknown or unsupported method.");
    }

    var task = methodInfo!.Invoke(apiClient, new object?[] { ct }) as Task;
    if (task is null)
    {
        return Results.BadRequest("Invalid method result.");
    }

    await task.ConfigureAwait(false);
    var resultProperty = task.GetType().GetProperty("Result");
    var result = resultProperty?.GetValue(task);
    var csv = csvBuilder.BuildCsv(result as IEnumerable);
    var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
    var fileName = $"{ApiCsvBuilder.ToFileName(method)}.csv";

    return Results.File(encoding.GetBytes(csv), "text/csv; charset=utf-8", fileName);
});

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

static IReadOnlyList<string> ParseColumnSelection(string? raw, IReadOnlyList<string> defaultColumns)
{
    if (string.IsNullOrWhiteSpace(raw))
    {
        return defaultColumns;
    }

    return raw
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .ToList();
}

static bool IsGetAllMethod(MethodInfo? methodInfo)
{
    if (methodInfo is null)
    {
        return false;
    }

    if (!methodInfo.Name.StartsWith("GetAll", StringComparison.Ordinal) ||
        !methodInfo.Name.EndsWith("Async", StringComparison.Ordinal) ||
        string.Equals(methodInfo.Name, "GetAllAsync", StringComparison.Ordinal))
    {
        return false;
    }

    var parameters = methodInfo.GetParameters();
    return parameters.Length == 1 && parameters[0].ParameterType == typeof(CancellationToken);
}

static bool TryResolveRawApiPath(string method, out string? path)
{
    path = method switch
    {
        "GetAllKodeAsync" => "kode/",
        "GetAllKodelisteAsync" => "kodeliste/",
        "GetAllKodelisteFeldnameAsync" => "kodeliste_feldname/",
        _ => null
    };

    return path is not null;
}

static async Task<List<JsonElement>> LoadRawItemsAsync(IHttpClientFactory httpClientFactory, IConfiguration configuration, string apiPath, CancellationToken ct)
{
    const string fallbackBaseUrl = "https://psm-api.bvl.bund.de/ords/psm/api-v1/";
    const int pageSize = 1000;

    var baseUrl = configuration.GetSection("PsmApi").Get<PsmApiOptions>()?.BaseUrl;
    var client = httpClientFactory.CreateClient();
    client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(baseUrl) ? fallbackBaseUrl : baseUrl, UriKind.Absolute);

    var result = new List<JsonElement>();
    var offset = 0;

    while (true)
    {
        var separator = apiPath.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        var requestUri = $"{apiPath}{separator}offset={offset}&limit={pageSize}";

        using var response = await client.GetAsync(requestUri, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);

        if (!json.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            break;
        }

        var count = 0;
        foreach (var item in items.EnumerateArray())
        {
            result.Add(item.Clone());
            count++;
        }

        var hasMore = json.RootElement.TryGetProperty("hasMore", out var hasMoreElement) &&
                      hasMoreElement.ValueKind == JsonValueKind.True;

        if (!hasMore || count == 0)
        {
            break;
        }

        offset += pageSize;
    }

    return result;
}
