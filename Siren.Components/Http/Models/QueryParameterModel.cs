namespace Siren.Components.Http.Models;

public class QueryParameterModel
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string? Key { get; set; }
    public string? Value { get; set; }
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// The name as it is written in the URL, or null for a row that did not come from one.
    /// </summary>
    public string? WrittenKey { get; init; }

    /// <summary>
    /// The value as it is written in the URL, or null when the URL has no = after the name.
    /// </summary>
    public string? WrittenValue { get; init; }
}

public static class QueryParameterModelExtensions
{
    public static List<QueryParameterModel> ToQueryParamViewModels(this Dictionary<string, string>? dictionary)
    {
        if (dictionary == null) return new();
        return dictionary.Select(x => new QueryParameterModel
        {
            Key = x.Key,
            Value = x.Value,
            Enabled = true,
        }).ToList();
    }

    public static Dictionary<string, string> ToSafeDictionary(this IEnumerable<QueryParameterModel> viewModels)
    {
        return viewModels
            .Where(x => !string.IsNullOrWhiteSpace(x.Key) && x.Enabled)
            .ToDictionary(x => x.Key!, x => x.Value ?? "");
    }
}
