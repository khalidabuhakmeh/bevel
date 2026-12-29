namespace Bevel.Marketing.Data;

[DataSource("Faq", "./faq.jsonl")]
public sealed record FaqItem(
    string Question,
    string Answer);
