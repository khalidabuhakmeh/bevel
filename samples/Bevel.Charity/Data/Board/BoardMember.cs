namespace Bevel.Charity.Data;

[DataSource("Board", "./board.toml")]
public sealed record BoardFile(IReadOnlyList<BoardMember> Members);

public sealed record BoardMember(
    string Name,
    string Role,
    string Background,
    int TermSince);
