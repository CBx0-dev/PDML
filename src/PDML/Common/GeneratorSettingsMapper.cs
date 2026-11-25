using System.Globalization;
using System.Reflection;
using PDML.Generator.Abstractions;

namespace PDML.Common;

public static class GeneratorSettingsMapper
{
    public static TSettings Map<TSettings>(Dictionary<string, string>? source)
        where TSettings : GeneratorSettings, new()
        => (TSettings)Map(source, typeof(TSettings));

    public static GeneratorSettings Map(
        Dictionary<string, string>? source,
        Type settingsType)
    {
        ArgumentNullException.ThrowIfNull(settingsType);

        if (!typeof(GeneratorSettings).IsAssignableFrom(settingsType))
        {
            throw new ArgumentException($"Type must inherit from '{typeof(GeneratorSettings).FullName}'", nameof(settingsType));
        }

        if (settingsType.IsAbstract ||
            settingsType.GetConstructor(Type.EmptyTypes) is null)
        {
            throw new ArgumentException("Type must be concrete and have a public parameterless constructor", nameof(settingsType));
        }

        source ??= new Dictionary<string, string>();

        GeneratorSettings result =
            (GeneratorSettings)Activator.CreateInstance(settingsType)!;

        PropertyInfo[] properties =
            settingsType.GetProperties(BindingFlags.Public | BindingFlags.Instance);

        NullabilityInfoContext nullability = new();

        foreach (PropertyInfo property in properties)
        {
            if (property.SetMethod is null || !property.SetMethod.IsPublic)
            {
                continue;
            }

            KeyValuePair<string, string>? entry =
                source.FirstOrDefault(x =>
                    string.Equals(
                        x.Key,
                        property.Name,
                        StringComparison.OrdinalIgnoreCase));

            bool hasValue = entry.Value.Key is not null;

            NullabilityInfo nullableInfo = nullability.Create(property);

            bool isNullable =
                Nullable.GetUnderlyingType(property.PropertyType) is not null ||
                (!property.PropertyType.IsValueType &&
                 nullableInfo.WriteState == NullabilityState.Nullable);

            if (!hasValue)
            {
                if (!isNullable)
                {
                    throw new SettingsMappingException($"Required setting '{property.Name}' is missing");
                }

                property.SetValue(result, null);
                continue;
            }

            try
            {
                object? mappedValue = ConvertValue(
                    entry!.Value.Value,
                    property.PropertyType);

                property.SetValue(result, mappedValue);
            }
            catch (Exception ex) when (ex is not SettingsMappingException)
            {
                throw new SettingsMappingException($"Failed to map settings '{property.Name}'.", ex);
            }
        }

        return result;
    }

    private static object? ConvertValue(string? value, Type targetType)
    {
        if (value is null)
        {
            if (!targetType.IsValueType ||
                Nullable.GetUnderlyingType(targetType) is not null)
            {
                return null;
            }

            throw new InvalidOperationException($"Cannot assign null to '{targetType.FullName}'");
        }

        Type effectiveType =
            Nullable.GetUnderlyingType(targetType) ?? targetType;

        if (effectiveType.IsInstanceOfType(value))
        {
            return value;
        }

        if (effectiveType == typeof(string))
        {
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        if (effectiveType.IsEnum)
        {
            return Enum.Parse(effectiveType, value, ignoreCase: true);
        }

        return Convert.ChangeType(
            value,
            effectiveType,
            CultureInfo.InvariantCulture);
    }
}