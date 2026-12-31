namespace Bevel.Charity.Data;

/// <summary>Fails the build if a restoration program has a non-positive budget or missing summary.</summary>
public sealed class ValidateProgram : IProcessor<RestorationProgram>
{
    public ProcessResult<RestorationProgram> Process(RestorationProgram program)
    {
        if (program.AnnualBudgetDollars <= 0)
            throw new InvalidOperationException($"Program '{program.Slug}' must declare a positive AnnualBudgetDollars.");

        if (string.IsNullOrWhiteSpace(program.Summary))
            throw new InvalidOperationException($"Program '{program.Slug}' is missing a summary.");

        return program;
    }
}
