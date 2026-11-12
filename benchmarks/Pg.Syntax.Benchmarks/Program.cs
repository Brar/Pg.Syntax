using BenchmarkDotNet.Running;

// dotnet run -c Release --project benchmarks/Pg.Syntax.Benchmarks -- --filter '*'
BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
