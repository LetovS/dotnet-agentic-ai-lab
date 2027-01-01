using System.ComponentModel.DataAnnotations;

using AgenticAI.Api.Contracts.Chat;

using Xunit;

namespace AgenticAI.Api.Tests.Contracts;

public sealed class ConversationRequestDtoTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(19, true)]
    [InlineData(20, true)]
    [InlineData(21, false)]
    public void Validate_WhenMessageCountProvided_ReturnsExpectedResult(
        int count,
        bool expected)
    {
        // Arrange
        var request = new ConversationRequestDto
        {
            Messages = Enumerable.Range(0, count)
                .Select(_ => CreateMessage(ConversationMessageRoles.USER))
                .ToArray()
        };

        // Act
        var isValid = Validate(request);

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData(7_999, true)]
    [InlineData(8_000, true)]
    [InlineData(8_001, false)]
    public void Validate_WhenTotalLengthProvided_ReturnsExpectedResult(
        int totalLength,
        bool expected)
    {
        // Arrange
        var request = new ConversationRequestDto
        {
            Messages = new[]
            {
                CreateMessage(
                    ConversationMessageRoles.USER,
                    new string('a', 4_000)),

                CreateMessage(
                    ConversationMessageRoles.ASSISTANT,
                    "a"),

                CreateMessage(
                    ConversationMessageRoles.USER,
                    new string('a', totalLength - 4_001))
            }
        };

        // Act
        var isValid = Validate(request);

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData("system", "assistant", "user", true)]
    [InlineData("user", "assistant", "user", true)]
    [InlineData("user", "system", "user", false)]
    [InlineData("system", "system", "user", false)]
    [InlineData("system", "user", "assistant", false)]
    [InlineData("user", "assistant", "system", false)]
    public void Validate_WhenRolesProvided_ReturnsExpectedResult(
        string firstRole,
        string secondRole,
        string thirdRole,
        bool expected)
    {
        // Arrange
        var request = new ConversationRequestDto
        {
            Messages = new[]
            {
                CreateMessage(firstRole),
                CreateMessage(secondRole),
                CreateMessage(thirdRole)
            }
        };

        // Act
        var isValid = Validate(request);

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Fact]
    public void Validate_WhenMessagesAreNull_ReturnsValidationError()
    {
        // Arrange
        var request = new ConversationRequestDto
        {
            Messages = null!
        };

        // Act
        var isValid = Validate(request);

        // Assert
        Assert.False(isValid);
    }

    [Fact]
    public void Validate_WhenMessageIsNull_ReturnsValidationError()
    {
        // Arrange
        var request = new ConversationRequestDto
        {
            Messages = new ConversationMessageDto[]
            {
                null!,
                CreateMessage(ConversationMessageRoles.USER)
            }
        };

        // Act
        var isValid = Validate(request);

        // Assert
        Assert.False(isValid);
    }

    [Fact]
    public void Validate_WhenConversationIsValid_ReturnsNoErrors()
    {
        // Arrange
        var request = new ConversationRequestDto
        {
            Messages = new[]
            {
                CreateMessage(ConversationMessageRoles.SYSTEM),
                CreateMessage(ConversationMessageRoles.USER),
                CreateMessage(ConversationMessageRoles.ASSISTANT),
                CreateMessage(ConversationMessageRoles.USER)
            }
        };

        // Act
        var isValid = Validate(request);

        // Assert
        Assert.True(isValid);
    }

    private static ConversationMessageDto CreateMessage(
        string role,
        string content = "Test message")
    {
        return new ConversationMessageDto
        {
            Role = role,
            Content = content
        };
    }

    private static bool Validate(ConversationRequestDto request)
    {
        return Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            new List<ValidationResult>(),
            validateAllProperties: true);
    }
}
