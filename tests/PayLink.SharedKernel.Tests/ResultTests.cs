using PayLink.SharedKernel.Results;

namespace PayLink.SharedKernel.Tests;

public sealed class ResultTests
{
    private static readonly Error _insufficientFunds = new("INSUFFICIENT_FUNDS", "Your balance is too low.");

    [Fact]
    public void Success_has_no_error()
    {
        var result = Result.Success();

        Assert.True(result.IsSuccess);
        Assert.False(result.IsFailure);
        Assert.Equal(Error.None, result.Error);
    }

    [Fact]
    public void Failure_carries_its_error()
    {
        var result = Result.Failure(_insufficientFunds);

        Assert.True(result.IsFailure);
        Assert.Equal("INSUFFICIENT_FUNDS", result.Error.Code);
    }

    [Fact]
    public void Failure_without_an_error_is_a_bug()
    {
        Assert.Throws<ArgumentException>(() => Result.Failure(Error.None));
    }

    [Fact]
    public void Successful_value_result_exposes_its_value()
    {
        Result<decimal> result = 352.50m;

        Assert.True(result.IsSuccess);
        Assert.Equal(352.50m, result.Value);
    }

    [Fact]
    public void Reading_the_value_of_a_failure_throws()
    {
        Result<decimal> result = _insufficientFunds;

        Assert.True(result.IsFailure);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }
}
