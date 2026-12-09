using CalculatorApi;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

app.MapGet("/calculate/{operation}", IResult (string operation, decimal left, decimal right) =>
{
    try
    {
        return Results.Ok(new { operation, left, right, result = Calculator.Calculate(operation, left, right) });
    }
    catch (ArgumentException)
    {
        return Results.BadRequest(new { error = "Supported operations: add, subtract, multiply, divide." });
    }
    catch (DivideByZeroException)
    {
        return Results.BadRequest(new { error = "Cannot divide by zero." });
    }
    catch (OverflowException)
    {
        return Results.BadRequest(new { error = "The result is outside the supported decimal range." });
    }
});

app.Run();
