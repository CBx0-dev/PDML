namespace PDML.Generator.CSharp.Roslyn;

internal static class CSharpGeneratorSettingsMapper
{
    public static CSharpGeneratorSettings Map(Dictionary<string, string> properties)
    {
        string? rootNamespace = properties
            .FirstOrDefault(property => string.Equals(property.Key, "RootNamespace", StringComparison.OrdinalIgnoreCase)).Value;

        if (string.IsNullOrWhiteSpace(rootNamespace))
        {
            throw new InvalidOperationException("The C# RootNamespace setting is required.");
        }

        return new CSharpGeneratorSettings { RootNamespace = rootNamespace! };
    }
}