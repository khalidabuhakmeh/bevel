namespace Bevel.Marketing.Data;

[DataSource("Benchmarks", "./benchmarks.csv", OrderBy = "Order asc")]
public sealed record BenchmarkRow(
    int Order,
    string Tool,
    int ColdBuildMs,
    int WarmDeployMs,
    int ConfigLines,
    string RollbackTime,
    bool IsPlumb);
