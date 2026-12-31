using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace AgenticAI.Api.Tests;

public sealed class HealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public HealthEndpointTests(WebApplicationFactory<Program> factory)
    {
        var developmentFactory = factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Development"));

        _client = developmentFactory.CreateClient();
    }

    [Fact]
    public async Task GetHealth_ReturnsOkAndServiceInformation()
    {
        // Arrange
        const string requestUri = "/api/health";

        // Act
        var response = await _client.GetAsync(requestUri, TestContext.Current.CancellationToken);
        var result = await response.Content.ReadFromJsonAsync<HealthResponse>(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(result);
        Assert.Equal("ok", result.Status);
        Assert.Equal("AgenticAI.Api", result.Service);
    }

    [Fact]
    public async Task GetSwaggerDocument_ReturnsOk()
    {
        // Arrange
        const string requestUri = "/swagger/v1/swagger.json";

        // Act
        var response = await _client.GetAsync(requestUri, TestContext.Current.CancellationToken);
        var content = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Agentic AI Lab API", content);
    }

    private sealed record HealthResponse(string Status, string Service);
}
