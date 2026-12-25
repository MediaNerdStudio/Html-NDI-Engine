using HtmlNdiEngine.Models;
using System.IO;
using System.Text.Json;

namespace HtmlNdiEngine.Engine;

public static class ConfigStore
{
    private static readonly string Path =
        System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "converters.json");

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static List<ConverterConfig> Load()
    {
        try
        {
            if (File.Exists(Path))
            {
                return JsonSerializer.Deserialize<List<ConverterConfig>>(
                    File.ReadAllText(Path)) ?? [];
            }
        }
        catch { }

        return [];
    }

    public static void Save(IEnumerable<ConverterConfig> configs)
    {
        File.WriteAllText(Path, JsonSerializer.Serialize(configs.ToList(), Options));
    }
}
