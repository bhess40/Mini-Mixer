using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MiniMixerApp;

public static class ConfigService
{
    private static readonly string ConfigDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MiniMixerApp");

    private static readonly string ConfigPath = Path.Combine(ConfigDirectory, "config.json");

    public static MixerConfig Load()
        => Load(ConfigPath);

    public static MixerConfig Load(string? path)
    {
        try
        {
            string resolvedPath = ResolveProfilePath(path);
            if (!File.Exists(resolvedPath))
            {
                return new MixerConfig();
            }

            var json = File.ReadAllText(resolvedPath);
            return JsonSerializer.Deserialize<MixerConfig>(json, JsonOptions()) ?? new MixerConfig();
        }
        catch
        {
            return new MixerConfig();
        }
    }

    public static void Save(MixerConfig config)
        => Save(config, ConfigPath);

    public static void Save(MixerConfig config, string? path)
    {
        string resolvedPath = ResolveProfilePath(path);
        string? directory = Path.GetDirectoryName(resolvedPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(config, JsonOptions());
        File.WriteAllText(resolvedPath, json);
    }

    public static string GetConfigPath() => ConfigPath;
    public static string GetConfigDirectory() => ConfigDirectory;
    public static string GetDefaultProfilePath() => ConfigPath;
    public static string GetProfileName(string? path) => Path.GetFileNameWithoutExtension(ResolveProfilePath(path));

    public static IReadOnlyList<string> GetProfilePaths()
    {
        Directory.CreateDirectory(ConfigDirectory);
        return Directory.GetFiles(ConfigDirectory, "*.json")
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string SanitizeProfileName(string name)
    {
        string sanitized = new(name
            .Trim()
            .Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)
            .ToArray());

        return string.IsNullOrWhiteSpace(sanitized) ? "New Profile" : sanitized;
    }

    public static string GetProfilePath(string profileName)
    {
        Directory.CreateDirectory(ConfigDirectory);
        string sanitized = SanitizeProfileName(profileName);
        return Path.Combine(ConfigDirectory, $"{sanitized}.json");
    }

    public static string GetUniqueProfilePath(string baseName)
    {
        string sanitized = SanitizeProfileName(baseName);
        string candidate = GetProfilePath(sanitized);
        if (!File.Exists(candidate))
        {
            return candidate;
        }

        for (int suffix = 2; suffix < 10_000; suffix++)
        {
            candidate = GetProfilePath($"{sanitized} {suffix}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }

        return GetProfilePath($"{sanitized} {Guid.NewGuid():N}");
    }

    public static string ResolveProfilePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return ConfigPath;
        }

        return Path.GetFullPath(path);
    }

    private static JsonSerializerOptions JsonOptions() => new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };
}
