using System.Collections.Immutable;

namespace PDML.Generator.CSharp.Roslyn;

internal sealed record ProjectInfo
{
    public required CSharpGeneratorSettings Settings { get; init; }
    
    public required string ProjectRoot { get; init; }

    public required ImmutableArray<InputFile> Files { get; init; }
}