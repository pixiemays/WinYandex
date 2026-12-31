int passed = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException($"FAILED: {description}");
    Console.WriteLine($"PASS: {description}");
    passed++;
}

await StorageChecks.RunAsync(Check);
await LibraryRegression.RunAsync(Check);
await SessionChecks.RunAsync(Check);
Console.WriteLine($"{passed} regression checks passed.");
