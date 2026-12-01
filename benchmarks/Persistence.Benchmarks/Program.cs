using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Exporters;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Toolchains.InProcess.Emit;
using CqrsApiExample.Persistence.Benchmarks;

// EF Core vs ADO.NET no mesmo SQL Server, pelas implementações reais de persistência.
//
//   dotnet run -c Release --project benchmarks/Persistence.Benchmarks                     # todos
//   dotnet run -c Release --project benchmarks/Persistence.Benchmarks -- --filter *Read*  # uma parte
//
// Resultados: BenchmarkDotNet.Artifacts/results/*-report-github.md (uma tabela em Markdown).

await using var database = await BenchmarkDatabase.StartAsync();

// No mesmo processo: os benchmarks dividem o banco preparado acima (e nenhum projeto filho é
// gerado, o que herdaria as configurações rígidas de build deste repositório).
var config = ManualConfig.Create(DefaultConfig.Instance)
                         .AddJob(Job.Default.WithToolchain(InProcessEmitToolchain.Instance))
                         .AddDiagnoser(MemoryDiagnoser.Default)
                         .AddColumn(StatisticColumn.P95, CategoriesColumn.Default)
                         .AddExporter(MarkdownExporter.GitHub)
                         .AddLogicalGroupRules(BenchmarkLogicalGroupRule.ByCategory)
                         .HideColumns(Column.Job);

// Sem argumentos, o BenchmarkSwitcher pergunta quais benchmarks rodar; roda todos.
string[] arguments = args.Length > 0 ? args : ["--filter", "*"];
BenchmarkSwitcher.FromAssembly(typeof(ReadBenchmarks).Assembly).Run(arguments, config);
