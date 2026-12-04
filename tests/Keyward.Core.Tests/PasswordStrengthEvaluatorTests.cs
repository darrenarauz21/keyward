using Keyward.Core.Models;
using Keyward.Core.Services;
using Xunit;

namespace Keyward.Core.Tests;

public sealed class PasswordStrengthEvaluatorTests
{
    private readonly PasswordStrengthEvaluator evaluator = new();

    [Fact]
    public void Evaluate_WithEmptyInput_ReportsEmpty()
    {
        Assert.Equal(PasswordStrengthLevel.Empty, evaluator.Evaluate(string.Empty).Level);
        Assert.Equal(PasswordStrengthLevel.Empty, evaluator.Evaluate(null).Level);
    }

    [Fact]
    public void Evaluate_WithLongMixedPassword_ReportsStrong()
    {
        PasswordStrengthResult result = evaluator.Evaluate("7#kQr%2vLm@9Xz!Wp4Td");

        Assert.True(result.Level >= PasswordStrengthLevel.Strong);
        Assert.Empty(result.Weaknesses);
    }

    [Fact]
    public void Evaluate_WithShortPassword_FlagsLength()
    {
        PasswordStrengthResult result = evaluator.Evaluate("Ab3!");

        Assert.Contains(PasswordWeakness.TooShort, result.Weaknesses);
    }

    [Fact]
    public void Evaluate_WithSingleCharacterSet_FlagsIt()
    {
        PasswordStrengthResult result = evaluator.Evaluate("abcdefghijklmnop");

        Assert.Contains(PasswordWeakness.SingleCharacterSet, result.Weaknesses);
    }

    [Fact]
    public void Evaluate_WithRepeatedRun_FlagsIt()
    {
        PasswordStrengthResult result = evaluator.Evaluate("Xy7!aaaQw2#Lm9Pz");

        Assert.Contains(PasswordWeakness.RepeatedCharacters, result.Weaknesses);
    }

    [Fact]
    public void Evaluate_WithSequence_FlagsIt()
    {
        PasswordStrengthResult result = evaluator.Evaluate("Qw!7abcdeZm2#Lp9");

        Assert.Contains(PasswordWeakness.SequentialCharacters, result.Weaknesses);
    }

    [Fact]
    public void Evaluate_WithCommonPattern_ReportsWeak()
    {
        PasswordStrengthResult result = evaluator.Evaluate("MyPassword2024");

        Assert.Contains(PasswordWeakness.CommonPattern, result.Weaknesses);
        Assert.True(result.Level <= PasswordStrengthLevel.Fair);
    }
}
