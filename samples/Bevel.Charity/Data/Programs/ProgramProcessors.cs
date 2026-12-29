namespace Bevel.Charity.Data;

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
