using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using AgenticAI.Api.Contracts.Chat;
using AgenticAI.Api.Tests.Infrastructure;
using AgenticAI.Api.Tests.TestData.Chat;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;

using Xunit;

namespace AgenticAI.Api.Tests.Integration;

public sealed class GenerationOptionsApiIntegrationTests
{
    private const string CHAT_ENDPOINT = "/api/chat";

    private const string CONVERSATION_ENDPOINT =
        "/api/chat/conversation";

    private const string TEST_MESSAGE =
        "What is an AI agent?";

    private const string TEST_RESPONSE =
        "An AI agent is an autonomous system.";

    [Theory]
    [InlineData(CHAT_ENDPOINT)]
    [InlineData(CONVERSATION_ENDPOINT)]
    public async Task Post_WhenAllOptionsAreProvided_ForwardsAllOptions(
        string endpoint)
    {
        // Arrange
        await using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();

        var cancellationToken =
            TestContext.Current.CancellationToken;

        const string optionsJson = """
        {
            "temperature": 0.3,
            "topP": 0.9,
            "topK": 40,
            "maxOutputTokens": 256,
            "seed": 42
        }
        """;

        using var content = CreateRequestContent(
            endpoint,
            optionsJson);

        // Act
        using var response = await client.PostAsync(
            endpoint,
            content,
            cancellationToken);

        // Assert
        await AssertSuccessfulResponseAsync(
            response,
            factory,
            1,
            cancellationToken);

        var received = Assert.IsType<ChatOptions>(
            factory.FakeChatClient.ReceivedOptions);

        Assert.Equal(0.3f, received.Temperature);
        Assert.Equal(0.9f, received.TopP);
        Assert.Equal(40, received.TopK);
        Assert.Equal(256, received.MaxOutputTokens);
        Assert.Equal(42L, received.Seed);

        var messages = factory.FakeChatClient.ReceivedMessages;

        Assert.Equal(
            endpoint == CHAT_ENDPOINT ? 1 : 4,
            messages.Count);

        Assert.Equal(ChatRole.User, messages[^1].Role);
        Assert.Equal(TEST_MESSAGE, messages[^1].Text);
    }

    [Theory]
    [InlineData(CHAT_ENDPOINT)]
    [InlineData(CONVERSATION_ENDPOINT)]
    public async Task Post_WhenOptionsArePartiallyProvided_PreservesZeroAndNullValues(
        string endpoint)
    {
        // Arrange
        await using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();

        var cancellationToken =
            TestContext.Current.CancellationToken;

        const string optionsJson = """
        {
            "temperature": 0,
            "seed": 0
        }
        """;

        using var content = CreateRequestContent(
            endpoint,
            optionsJson);

        // Act
        using var response = await client.PostAsync(
            endpoint,
            content,
            cancellationToken);

        // Assert
        await AssertSuccessfulResponseAsync(
            response,
            factory,
            1,
            cancellationToken);

        var received = Assert.IsType<ChatOptions>(
            factory.FakeChatClient.ReceivedOptions);

        Assert.Equal(0.0f, received.Temperature);
        Assert.Equal(0L, received.Seed);

        Assert.Null(received.TopP);
        Assert.Null(received.TopK);
        Assert.Null(received.MaxOutputTokens);
    }

    [Theory]
    [MemberData(nameof(UnsetOptionsCases))]
    public async Task Post_WhenOptionsAreUnset_PreservesProviderDefaults(
        string endpoint,
        string? optionsJson)
    {
        // Arrange
        await using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();

        var cancellationToken =
            TestContext.Current.CancellationToken;

        using var content = CreateRequestContent(
            endpoint,
            optionsJson);

        // Act
        using var response = await client.PostAsync(
            endpoint,
            content,
            cancellationToken);

        // Assert
        await AssertSuccessfulResponseAsync(
            response,
            factory,
            1,
            cancellationToken);

        Assert.Null(factory.FakeChatClient.ReceivedOptions);
    }

    [Theory]
    [ClassData(typeof(InvalidGenerationOptionsRequestData))]
    public async Task Post_WhenOptionsAreInvalid_ReturnsBadRequest(
        string endpoint,
        string optionsJson,
        string expectedErrorKey)
    {
        // Arrange
        await using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();

        var cancellationToken =
            TestContext.Current.CancellationToken;

        using var content = CreateRequestContent(
            endpoint,
            optionsJson);

        // Act
        using var response = await client.PostAsync(
            endpoint,
            content,
            cancellationToken);

        // Assert
        Assert.Equal(
            HttpStatusCode.BadRequest,
            response.StatusCode);

        var problemDetails = await response.Content
            .ReadFromJsonAsync<ValidationProblemDetails>(
                cancellationToken: cancellationToken);

        Assert.NotNull(problemDetails);
        Assert.Equal(400, problemDetails.Status);

        Assert.Contains(
            problemDetails.Errors.Keys,
            key => string.Equals(
                key,
                expectedErrorKey,
                StringComparison.OrdinalIgnoreCase));

        Assert.Equal(
            0,
            factory.FakeChatClient.GetResponseCallCount);
    }

    [Fact]
    public async Task Post_WhenRequestsUseDifferentOptions_IsolatesOptionsBetweenRequests()
    {
        // Arrange
        await using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();

        var cancellationToken =
            TestContext.Current.CancellationToken;

        using var firstContent = CreateRequestContent(
            CHAT_ENDPOINT,
            """{"temperature":0,"seed":42}""");

        using var secondContent = CreateRequestContent(
            CONVERSATION_ENDPOINT,
            """{"temperature":1.2}""");

        using var thirdContent = CreateRequestContent(
            CHAT_ENDPOINT);

        // Act
        using var firstResponse = await client.PostAsync(
            CHAT_ENDPOINT,
            firstContent,
            cancellationToken);

        var firstReceived =
            factory.FakeChatClient.ReceivedOptions;

        using var secondResponse = await client.PostAsync(
            CONVERSATION_ENDPOINT,
            secondContent,
            cancellationToken);

        var secondReceived =
            factory.FakeChatClient.ReceivedOptions;

        using var thirdResponse = await client.PostAsync(
            CHAT_ENDPOINT,
            thirdContent,
            cancellationToken);

        var thirdReceived =
            factory.FakeChatClient.ReceivedOptions;

        // Assert
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, thirdResponse.StatusCode);

        Assert.NotNull(firstReceived);
        Assert.NotNull(secondReceived);

        Assert.NotSame(firstReceived, secondReceived);

        Assert.Equal(0.0f, firstReceived.Temperature);
        Assert.Equal(42L, firstReceived.Seed);

        Assert.Equal(1.2f, secondReceived.Temperature);
        Assert.Null(secondReceived.Seed);

        Assert.Null(thirdReceived);

        Assert.Equal(
            3,
            factory.FakeChatClient.GetResponseCallCount);
    }

    [Fact]
    public async Task Swagger_WhenRequested_ContainsOptionalGenerationOptions()
    {
        // Arrange
        await using var factory = new ChatApiFactory(TEST_RESPONSE);
        using var client = factory.CreateClient();

        var cancellationToken =
            TestContext.Current.CancellationToken;

        // Act
        using var response = await client.GetAsync(
            "/swagger/v1/swagger.json",
            cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var document = await response.Content
            .ReadFromJsonAsync<JsonElement>(
                cancellationToken: cancellationToken);

        var schemas = document
            .GetProperty("components")
            .GetProperty("schemas");

        var chatRequestSchema = schemas.GetProperty(
            nameof(ChatRequestDto));

        var conversationRequestSchema = schemas.GetProperty(
            nameof(ConversationRequestDto));

        AssertOptionalProperty(chatRequestSchema, "options");

        AssertOptionalProperty(
            conversationRequestSchema,
            "options");

        var optionsSchema = schemas.GetProperty(
            nameof(GenerationOptionsDto));

        AssertOptionalProperty(optionsSchema, "temperature");
        AssertOptionalProperty(optionsSchema, "topP");
        AssertOptionalProperty(optionsSchema, "topK");
        AssertOptionalProperty(optionsSchema, "maxOutputTokens");
        AssertOptionalProperty(optionsSchema, "seed");
    }

    private static StringContent CreateRequestContent(
        string endpoint,
        string? optionsJson = null)
    {
        var requestJson = endpoint switch
        {
            CHAT_ENDPOINT => """
            {
                "message": "What is an AI agent?"
            }
            """,

            CONVERSATION_ENDPOINT => """
            {
                "messages": [
                    {
                        "role": "system",
                        "content": "You are a helpful assistant."
                    },
                    {
                        "role": "user",
                        "content": "I am learning AI."
                    },
                    {
                        "role": "assistant",
                        "content": "How can I help?"
                    },
                    {
                        "role": "user",
                        "content": "What is an AI agent?"
                    }
                ]
            }
            """,

            _ => throw new ArgumentOutOfRangeException(
                nameof(endpoint),
                endpoint,
                "Unsupported endpoint.")
        };

        var request = JsonNode.Parse(requestJson)!.AsObject();

        if (optionsJson is not null)
        {
            request["options"] = JsonNode.Parse(optionsJson);
        }

        return new StringContent(
            request.ToJsonString(),
            Encoding.UTF8,
            "application/json");
    }

    private static async Task AssertSuccessfulResponseAsync(
        HttpResponseMessage response,
        ChatApiFactory factory,
        int expectedCallCount,
        CancellationToken cancellationToken)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content
            .ReadFromJsonAsync<ChatResponseDto>(
                cancellationToken: cancellationToken);

        Assert.NotNull(result);
        Assert.Equal(TEST_RESPONSE, result.Response);

        Assert.Equal(
            expectedCallCount,
            factory.FakeChatClient.GetResponseCallCount);
    }

    private static void AssertOptionalProperty(
        JsonElement schema,
        string propertyName)
    {
        var properties = schema.GetProperty("properties");

        Assert.True(
            properties.TryGetProperty(propertyName, out _),
            $"Property '{propertyName}' was not found.");

        if (schema.TryGetProperty("required", out var required))
        {
            Assert.DoesNotContain(
                required.EnumerateArray(),
                property => property.GetString() == propertyName);
        }
    }

    public static TheoryData<string, string?> UnsetOptionsCases
    {
        get
        {
            var data = new TheoryData<string, string?>();

            foreach (var endpoint in new[]
            {
            CHAT_ENDPOINT,
            CONVERSATION_ENDPOINT
        })
            {
                data.Add(endpoint, null);
                data.Add(endpoint, "null");
                data.Add(endpoint, "{}");
            }

            return data;
        }
    }
}
