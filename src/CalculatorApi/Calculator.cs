namespace CalculatorApi;

public static class Calculator
{
    public static decimal Calculate(string operation, decimal left, decimal right) =>
        operation.ToLowerInvariant() switch
        {
            "add" => left + right,
            "subtract" => left - right,
            "multiply" => left * right,
            "divide" => left / right,
            _ => throw new ArgumentException("Unsupported operation.", nameof(operation))
        };
}
