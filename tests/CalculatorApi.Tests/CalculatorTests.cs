using CalculatorApi;
using Xunit;

namespace CalculatorApi.Tests;

public class CalculatorTests
{
    [Theory]
    [InlineData("add", 10, 4, 14)]
    [InlineData("subtract", 10, 4, 6)]
    [InlineData("multiply", 10, 4, 40)]
    [InlineData("divide", 10, 4, 2.5)]
    [InlineData("ADD", -10, 4, -6)]
    public void Calculate_returns_result_for_supported_operations(
        string operation, decimal left, decimal right, decimal expected)
    {
        Assert.Equal(expected, Calculator.Calculate(operation, left, right));
    }

    [Fact]
    public void Calculate_rejects_division_by_zero()
    {
        Assert.Throws<DivideByZeroException>(() => Calculator.Calculate("divide", 1, 0));
    }

    [Fact]
    public void Calculate_rejects_unsupported_operation()
    {
        Assert.Throws<ArgumentException>(() => Calculator.Calculate("power", 2, 3));
    }

    [Fact]
    public void Calculate_rejects_decimal_overflow()
    {
        Assert.Throws<OverflowException>(() => Calculator.Calculate("add", decimal.MaxValue, 1));
    }
}
