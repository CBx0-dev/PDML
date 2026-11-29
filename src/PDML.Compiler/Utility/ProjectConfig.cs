using System.Text.Json;
using System.Text.Json.Serialization;

namespace PDML.Compiler.Utility;

public sealed class ProjectConfig
{
    private readonly string? _configFile;
    private readonly ConfigData? _config;

    private ProjectConfig(string? configFile, ConfigData? config)
    {
        _configFile = configFile;
        _config = config;
    }

    public string GetProjectRoot(string? overrideWith, bool useStdin)
    {
        if (useStdin)
        {
            return Directory.GetCurrentDirectory();
        }

        if (overrideWith is not null)
        {
            return overrideWith;
        }

        string? directory = Path.GetDirectoryName(_configFile);
        if (directory is null)
        {
            directory = Directory.GetCurrentDirectory();
        }

        if (_config?.SrcDir is null)
        {
            return Path.GetFullPath(directory);
        }

        return Path.GetFullPath(
            Path.Combine(directory, _config.SrcDir)
        );
    }

    public string[] GetDllPaths(string[]? concatWith)
    {
        string[]? dllPaths = _config?.DllPaths;

        if (dllPaths is null)
        {
            if (concatWith is not null)
            {
                return concatWith;
            }

            return [];
        }

        if (concatWith is null)
        {
            return dllPaths;
        }

        return [.. dllPaths, .. concatWith];
    }

    public Dictionary<string, string> GetProperties(string generator, Dictionary<string, string>? overrideWith)
    {
        Dictionary<string, string>? config = null;
        if (
            _config?.Properties is not null &&
            _config.Properties.TryGetValue(generator, out Dictionary<string, string>? props)
        )
        {
            config = props;
        }

        if (config is null)
        {
            if (overrideWith is not null)
            {
                return overrideWith;
            }

            return new Dictionary<string, string>();
        }

        if (overrideWith is null)
        {
            return config;
        }

        foreach ((string key, string value) in overrideWith)
        {
            config[key] = value;
        }

        return config;
    }

    public static ProjectConfig ParseFrom(string projectPath)
    {
        if (!projectPath.EndsWith("pdml.config.json"))
        {
            projectPath = Path.Combine(projectPath, "pdml.config.json");
        }

        string content = File.ReadAllText(projectPath);
        return Parse(projectPath, content);
    }

    public static ProjectConfig Parse(string configFile, string content)
    {
        ConfigData? config = JsonSerializer.Deserialize<ConfigData>(content);
        if (config is null)
        {
            throw new InvalidOperationException("Invalid configuration file");
        }

        return new ProjectConfig(configFile, config);
    }

    public static ProjectConfig FindConfig(string searchRoot)
    {
        DirectoryInfo? directory = new DirectoryInfo(searchRoot);
        while (directory is not null)
        {
            string configPath = Path.Combine(directory.FullName, "pdml.config.json");
            if (File.Exists(configPath))
            {
                return ParseFrom(configPath);
            }

            directory = directory.Parent;
        }

        return new ProjectConfig(null, null);
    }

    private record ConfigData
    {
        [JsonPropertyName("properties")]
        public Dictionary<string, Dictionary<string, string>>? Properties { get; init; }

        [JsonPropertyName("srcDir")]
        public string? SrcDir { get; init; }

        [JsonPropertyName("dllPaths")]
        public string[]? DllPaths { get; init; }
    }
}