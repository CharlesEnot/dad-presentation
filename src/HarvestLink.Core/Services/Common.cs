namespace HarvestLink.Core.Services;

public sealed record OperationResult(bool Success, string Message, int? Id = null)
{
    public static OperationResult Ok(string message, int? id = null) => new(true, message, id);
    public static OperationResult Fail(string message) => new(false, message);
}

public interface IClock { DateTime Today { get; } DateTime Now { get; } }

public class SystemClock : IClock
{
    public DateTime Today => DateTime.Today;
    public DateTime Now => DateTime.Now;
}

/// <summary>
/// Hook called after all changes are saved but before the transaction commits.
/// Production does nothing; tests use it to simulate a failing write.
/// </summary>
public interface IWriteFault { void BeforeCommit(); }

public class NoWriteFault : IWriteFault { public void BeforeCommit() { } }

public static class Rules
{
    public static readonly string[] Grades = { "Grade A", "Grade B", "Grade C" };
    public static readonly string[] PaymentTerms = { "Cash on delivery", "Pay within 3 days", "Pay within 7 days" };

    public static bool IsPositive(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && v > 0;
    public static double Round(double v) => Math.Round(v, 3);
}
