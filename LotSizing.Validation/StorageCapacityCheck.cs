namespace LotSizing.Validation;

public readonly record struct StorageLimitResult(double RequiredAdditional, double Excess);

public static class StorageCapacityCheck
{
    public static StorageLimitResult Evaluate(double load, double regular, double additional)
    {
        var required = Math.Max(0, load - regular);
        return new(required, Math.Max(0, required - additional));
    }
}
