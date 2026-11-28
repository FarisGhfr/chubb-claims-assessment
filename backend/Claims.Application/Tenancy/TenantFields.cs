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
        foreach (var field in fields)
        {
            var label = field switch { "phoneNumber" => "Phone number", "incidentLocation" => "Incident location", _ => field };
            if (!data.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString())) throw new ArgumentException($"{label} is required.");
            if (value.GetString()!.Trim().Length > 250) throw new ArgumentException($"{label} must be 250 characters or fewer.");
        }
        foreach (var property in data.EnumerateObject())
            if (!fields.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("An unrecognized tenant-specific field was provided.");
        return data.GetRawText();
    }
}
