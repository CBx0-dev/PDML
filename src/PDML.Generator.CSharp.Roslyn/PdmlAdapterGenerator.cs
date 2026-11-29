using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using PDML.Compiler;
using PDML.Compiler.Common;
using PDML.Compiler.Utility;
using PDML.Generator.Abstractions;
using Location = Microsoft.CodeAnalysis.Location;
using PdmlCompilation = PDML.Compiler.Compilation;

namespace PDML.Generator.CSharp.Roslyn;

[Generator]
public sealed class PdmlAdapterGenerator : IIncrementalGenerator
{
    private static readonly DiagnosticDescriptor ConfigError = new DiagnosticDescriptor(
        "PDML001", "Invalid PDML configuration", "{0}", "PDML", DiagnosticSeverity.Error, true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<ProjectPath> projectPath = context.AnalyzerConfigOptionsProvider
            .Select(static (provider, _) =>
            {
                provider.GlobalOptions.TryGetValue("build_property.MSBuildProjectDirectory", out string? directory);
                provider.GlobalOptions.TryGetValue("build_property.MSBuildProjectFullPath", out string? path);
                return new ProjectPath(directory, path);
            });

        IncrementalValueProvider<InputFile[]> configs = context.AdditionalTextsProvider
            .Where(static file => string.Equals(Path.GetFileName(file.Path), "pdml.config.json", StringComparison.Ordinal))
            .Select(static (file, cancellationToken) => new InputFile
            {
                Path = file.Path,
                Content = file.GetText(cancellationToken)?.ToString()
            })
            .Collect()
            .Select(static (files, _) => files.ToArray());

        IncrementalValueProvider<GeneratorInput> project = context.AdditionalTextsProvider
            .Where(static file => file.Path.EndsWith(".pdml"))
            .Select(static (file, cancellationToken) => new InputFile
            {
                Path = file.Path,
                Content = file.GetText(cancellationToken)?.ToString()
            })
            .Collect()
            .CombinedSelect(configs, projectPath, static (files, configFiles, path, _) =>
                new GeneratorInput(files, configFiles, path));

        context.RegisterSourceOutput(
            project,
            static (productionContext, input) =>
            {
                string? directory = input.ProjectPath.Directory;
                string? csproj = input.ProjectPath.Path;
                Location location = string.IsNullOrWhiteSpace(csproj)
                    ? Location.None
                    : Location.Create(csproj!, new TextSpan(0, 0), new LinePositionSpan(new LinePosition(0, 0), new LinePosition(0, 0)));

                if (string.IsNullOrWhiteSpace(directory))
                {
                    productionContext.ReportDiagnostic(Diagnostic.Create(ConfigError, location, "MSBuildProjectDirectory is unavailable."));
                    return;
                }

                string configPath = Path.GetFullPath(Path.Combine(directory!, "pdml.config.json"));
                InputFile? configFile = input.ConfigFiles.FirstOrDefault(file => string.Equals(Path.GetFullPath(file.Path), configPath));
                if (configFile is null)
                {
                    productionContext.ReportDiagnostic(Diagnostic.Create(ConfigError, location, "Missing pdml.config.json beside the project file."));
                    return;
                }

                ProjectInfo project;
                try
                {
                    if (configFile.Content is null)
                    {
                        throw new InvalidOperationException("Unable to read pdml.config.json.");
                    }

                    ProjectConfig config = ProjectConfig.Parse(configFile.Path, configFile.Content);
                    project = new ProjectInfo
                    {
                        Settings = CSharpGeneratorSettingsMapper.Map(config.GetProperties("csharp", null)),
                        ProjectRoot = config.GetProjectRoot(null, false),
                        Files = input.Files
                    };
                }
                catch (Exception exception) when (exception is InvalidOperationException || exception is System.Text.Json.JsonException || exception is ArgumentException)
                {
                    productionContext.ReportDiagnostic(Diagnostic.Create(ConfigError, location, $"Invalid pdml.config.json: {exception.Message}"));
                    return;
                }

                InputFile[] validFiles = project.Files
                    .Where(static file => file.Content is not null)
                    .ToArray();

                if (validFiles.Length == 0)
                {
                    return;
                }

                PdmlCompilation compilation = CompilerService.CompileEntryPoints(
                    new RoslynDiagnosticService(),
                    project.ProjectRoot,
                    validFiles.Select(file => SourceFile.Create(file.Path, file.Content!))
                );

                foreach (Diagnostic diagnostic in (RoslynDiagnosticBag)compilation.Diagnostics)
                {
                    productionContext.ReportDiagnostic(diagnostic);
                }

                if (compilation.HasErrors)
                {
                    return;
                }

                CSharpGenerator generator = new CSharpGenerator(project.Settings);

                OutputBuilder output = generator.Generate(compilation.Modules);
                foreach (OutputFile file in output.GetFiles())
                {
                    productionContext.AddSource(
                        file.LocalName,
                        SourceText.From(file.Content, Encoding.UTF8)
                    );
                }
            }
        );
    }

    private sealed record ProjectPath
    {
        public string? Directory { get; init; }
        public string? Path { get; init; }
        
        public ProjectPath(string? Directory, string? Path)
        {
            this.Directory = Directory;
            this.Path = Path;
        }
    }

    private sealed record GeneratorInput
    {
        public ImmutableArray<InputFile> Files { get; init; }
        public InputFile[] ConfigFiles { get; init; }
        public ProjectPath ProjectPath { get; init; }

        public GeneratorInput(ImmutableArray<InputFile> Files, InputFile[] ConfigFiles, ProjectPath ProjectPath)
        {
            this.Files = Files;
            this.ConfigFiles = ConfigFiles;
            this.ProjectPath = ProjectPath;
        }
    }
}