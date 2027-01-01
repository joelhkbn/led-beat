using LedBeat.SecurityTests;

var tests = new List<(string Name, Action Run)>();
tests.AddRange(HardwareTests.All());
tests.AddRange(ServiceTests.All());
tests.AddRange(PipeTrustTests.All());
tests.AddRange(UpdateTests.All());

int pass = 0, fail = 0;
var failures = new List<string>();
Console.WriteLine($"LED Beat offline security tests — {tests.Count} tests (mock EC/pipe/signing fixtures only)");
foreach (var (name, run) in tests)
{
    try
    {
        run();
        pass++;
        Console.WriteLine("PASS  " + name);
    }
    catch (Exception ex)
    {
        fail++;
        failures.Add(name + ": " + ex);
        Console.WriteLine("FAIL  " + name + " :: " + ex.GetType().Name + ": " + ex.Message);
    }
}
Console.WriteLine($"RESULT: {pass} passed, {fail} failed, {tests.Count} total");
if (fail > 0)
{
    Console.WriteLine("FAILURE DETAILS:");
    foreach (var f in failures) Console.WriteLine(f);
    return 1;
}
return 0;
