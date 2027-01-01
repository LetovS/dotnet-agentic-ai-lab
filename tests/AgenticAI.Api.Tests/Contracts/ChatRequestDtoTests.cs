using System.ComponentModel.DataAnnotations;

using AgenticAI.Api.Contracts.Chat;

using Xunit;

namespace AgenticAI.Api.Tests.Contracts;

public sealed class ChatRequestDtoTests
{
    [Fact]
    public void Validate_WhenMessageProvided_ReturnsNoErrors()
    {
        // Arrange
        var request = new ChatRequestDto
        {
            Message = "Hello, Ollama!"
        };

        var validationResults = new List<ValidationResult>();

        // Act
        var isValid = Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            validationResults,
            validateAllProperties: true);

        // Assert
        Assert.True(isValid);
        Assert.Empty(validationResults);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void Validate_WhenMessageIsInvalid_ReturnsValidationError(string? message)
    {
        // Arrange
        var request = new ChatRequestDto
        {
            Message = message!
        };

        var validationResults = new List<ValidationResult>();

        // Act
        var isValid = Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            validationResults,
            validateAllProperties: true);

        // Assert
        Assert.False(isValid);

        Assert.Contains(
            validationResults,
            result => result.MemberNames.Contains(nameof(ChatRequestDto.Message)));
    }
}
