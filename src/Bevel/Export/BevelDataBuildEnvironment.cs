namespace Bevel;

/// <summary>The environment the generated data's build-time code ran under (from <see cref="BevelDataRegistrationAttribute.Environment" />).</summary>
internal sealed record BevelDataBuildEnvironment(string Name);
