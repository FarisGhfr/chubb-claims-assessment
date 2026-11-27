using System.Text.Json;

namespace Claims.Application;

public static class TenantFields
{
    private static readonly IReadOnlyDictionary<string, string[]> RequiredFields = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["my"] = ["phoneNumber", "incidentLocation"], ["sg"] = [], ["kh"] = [], ["id"] = [], ["ph"] = [], ["th"] = []
    };

    public static IReadOnlyList<string> RequiredFor(string tenant) => RequiredFields.TryGetValue(tenant, out var fields) ? fields : throw new ArgumentException("Unknown tenant.");

    public static string Validate(string tenant, JsonElement data)
    {
        var fields = RequiredFor(tenant);
        if (data.ValueKind != JsonValueKind.Object) throw new ArgumentException("Extension data must be an object.");
        foreach (var property in data.EnumerateObject())
            if (!fields.Contains(property.Name, StringComparer.Ordinal) || property.Value.ValueKind != JsonValueKind.String || property.Value.GetString()!.Trim().Length is 0 or > 250)
                throw new ArgumentException("Invalid tenant-specific field.");
        foreach (var field in fields)
            if (!data.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
                throw new ArgumentException($"{field} is required.");
        return data.GetRawText();
    }
}
