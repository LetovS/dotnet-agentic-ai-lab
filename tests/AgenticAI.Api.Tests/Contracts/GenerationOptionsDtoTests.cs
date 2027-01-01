using System.ComponentModel.DataAnnotations;

using AgenticAI.Api.Contracts.Chat;

using Xunit;

namespace AgenticAI.Api.Tests.Contracts;

public sealed class GenerationOptionsDtoTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData(-0.01, false)]
    [InlineData(0.0, true)]
    [InlineData(2.0, true)]
    [InlineData(2.01, false)]
    public void Validate_WhenTemperatureProvided_ReturnsExpectedResult(
        double? temperature,
        bool expected)
    {
        // Arrange
        var options = new GenerationOptionsDto
        {
            Temperature = temperature
        };

        // Act
        var errors = Validate(options);

        // Assert
        AssertValidationResult(
            errors,
            expected,
            nameof(GenerationOptionsDto.Temperature));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0.0, false)]
    [InlineData(0.01, true)]
    [InlineData(1.0, true)]
    [InlineData(1.01, false)]
    public void Validate_WhenTopPProvided_ReturnsExpectedResult(
        double? topP,
        bool expected)
    {
        // Arrange
        var options = new GenerationOptionsDto
        {
            TopP = topP
        };

        // Act
        var errors = Validate(options);

        // Assert
        AssertValidationResult(
            errors,
            expected,
            nameof(GenerationOptionsDto.TopP));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Validate_WhenTopKProvided_ReturnsExpectedResult(
        int? topK,
        bool expected)
    {
        // Arrange
        var options = new GenerationOptionsDto
        {
            TopK = topK
        };

        // Act
        var errors = Validate(options);

        // Assert
        AssertValidationResult(
            errors,
            expected,
            nameof(GenerationOptionsDto.TopK));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1024, true)]
    [InlineData(1025, false)]
    public void Validate_WhenMaxOutputTokensProvided_ReturnsExpectedResult(
        int? maxOutputTokens,
        bool expected)
    {
        // Arrange
        var options = new GenerationOptionsDto
        {
            MaxOutputTokens = maxOutputTokens
        };

        // Act
        var errors = Validate(options);

        // Assert
        AssertValidationResult(
            errors,
            expected,
            nameof(GenerationOptionsDto.MaxOutputTokens));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(int.MaxValue, true)]
    public void Validate_WhenSeedProvided_ReturnsExpectedResult(
        int? seed,
        bool expected)
    {
        // Arrange
        var options = new GenerationOptionsDto
        {
            Seed = seed
        };

        // Act
        var errors = Validate(options);

        // Assert
        AssertValidationResult(
            errors,
            expected,
            nameof(GenerationOptionsDto.Seed));
    }

    [Fact]
    public void Validate_WhenAllOptionsAreOmitted_ReturnsNoErrors()
    {
        // Arrange
        var options = new GenerationOptionsDto();

        // Act
        var errors = Validate(options);

        // Assert
        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_WhenAllOptionsAreValid_ReturnsNoErrors()
    {
        // Arrange
        var options = new GenerationOptionsDto
        {
            Temperature = 0.0,
            TopP = 0.9,
            TopK = 40,
            MaxOutputTokens = 256,
            Seed = 0
        };

        // Act
        var errors = Validate(options);

        // Assert
        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_WhenMultipleOptionsAreInvalid_ReturnsAllErrors()
    {
        // Arrange
        var options = new GenerationOptionsDto
        {
            Temperature = -1.0,
            TopP = 1.5,
            TopK = 40,
            MaxOutputTokens = 2048,
            Seed = 42
        };

        // Act
        var errors = Validate(options);

        // Assert
        Assert.Equal(3, errors.Count);

        Assert.Contains(
            errors,
            error => error.MemberNames.Contains(
                nameof(GenerationOptionsDto.Temperature)));

        Assert.Contains(
            errors,
            error => error.MemberNames.Contains(
                nameof(GenerationOptionsDto.TopP)));

        Assert.Contains(
            errors,
            error => error.MemberNames.Contains(
                nameof(GenerationOptionsDto.MaxOutputTokens)));
    }

    private static IReadOnlyList<ValidationResult> Validate(
        GenerationOptionsDto options)
    {
        var errors = new List<ValidationResult>();

        Validator.TryValidateObject(
            options,
            new ValidationContext(options),
            errors,
            validateAllProperties: true);

        return errors;
    }

    private static void AssertValidationResult(
        IReadOnlyList<ValidationResult> errors,
        bool expected,
        string memberName)
    {
        if (expected)
        {
            Assert.Empty(errors);
            return;
        }

        var error = Assert.Single(errors);

        Assert.Contains(memberName, error.MemberNames);
    }
}
