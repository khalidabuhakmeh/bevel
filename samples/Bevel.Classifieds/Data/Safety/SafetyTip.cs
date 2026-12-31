namespace Bevel.Classifieds.Data;

[DataSource("SafetyTips", "./safety-tips.jsonl")]
public sealed record SafetyTip(
    string Title,
    string Detail);
