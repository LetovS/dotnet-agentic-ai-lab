using System.ComponentModel.DataAnnotations;

using AgenticAI.Api.Contracts.Chat;

using Xunit;

namespace AgenticAI.Api.Tests.Contracts;

public sealed class ConversationMessageDtoTests
{
    [Theory]
    [InlineData("system", true)]
    [InlineData("user", true)]
    [InlineData("assistant", true)]
    [InlineData("tool", false)]
    [InlineData("unknown", false)]
    [InlineData("USER", false)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData(null, false)]
    public void Validate_WhenRoleProvided_ReturnsExpectedResult(
        string? role,
        bool expected)
    {
        // Arrange
        var message = new ConversationMessageDto
        {
            Role = role!,
            Content = "Test message"
        };

        // Act
        var isValid = Validate(message);

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData(" ", false)]
    [InlineData("\t", false)]
    [InlineData("Hello", true)]
    public void Validate_WhenContentProvided_ReturnsExpectedResult(
        string? content,
        bool expected)
    {
        // Arrange
        var message = new ConversationMessageDto
        {
            Role = ConversationMessageRoles.USER,
            Content = content!
        };

        // Act
        var isValid = Validate(message);

        // Assert
        Assert.Equal(expected, isValid);
    }

    [Theory]
    [InlineData(3_999, true)]
    [InlineData(4_000, true)]
    [InlineData(4_001, false)]
    public void Validate_WhenContentLengthProvided_ReturnsExpectedResult(
        int length,
        bool expected)
    {
        // Arrange
        var message = new ConversationMessageDto
        {
            Role = ConversationMessageRoles.USER,
            Content = new string('a', length)
        };

        // Act
        var isValid = Validate(message);

        // Assert
        Assert.Equal(expected, isValid);
    }

    private static bool Validate(ConversationMessageDto message)
    {
        return Validator.TryValidateObject(
            message,
            new ValidationContext(message),
            new List<ValidationResult>(),
            validateAllProperties: true);
    }
}
