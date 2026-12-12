using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Backend.Extensions;

public class JsonOrDictionaryModelBinder : IModelBinder {
    private const int MaxFilterCount = 10;
    private const int MaxFilterKeyLength = 64;
    private const int MaxFilterValueLength = 128;

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var valueProviderResult = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (valueProviderResult == ValueProviderResult.None)
            return Task.CompletedTask;

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, valueProviderResult);
        var rawValues = valueProviderResult.Values;
        var parsedEntries = new List<KeyValuePair<string, string>>();

        if (rawValues is [{ Length: > 0 } single] && single.TrimStart().StartsWith('{'))
            try
            {
                using var doc = JsonDocument.Parse(single);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, "Filters must be a JSON object.");
                    return Task.CompletedTask;
                }

                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    {
                        bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, "Nested filter values are not supported.");
                        return Task.CompletedTask;
                    }

                    string val = prop.Value.ValueKind == JsonValueKind.Null ? string.Empty : prop.Value.ToString();
                    parsedEntries.Add(new KeyValuePair<string, string>(prop.Name, val));
                }
            }
            catch (JsonException)
            {
                bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, "Invalid JSON filter format.");
                return Task.CompletedTask;
            }
        else
            foreach (string? item in rawValues)
            {
                if (string.IsNullOrWhiteSpace(item)) continue;

                int separatorIndex = item.IndexOf('=');
                if (separatorIndex <= 0)
                {
                    bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, $"Invalid filter entry '{item}'.");
                    return Task.CompletedTask;
                }

                parsedEntries.Add(new KeyValuePair<string, string>(item[..separatorIndex], item[(separatorIndex + 1)..]));
            }

        if (parsedEntries.Count > MaxFilterCount)
        {
            bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, $"Maximum number of filters ({MaxFilterCount}) exceeded.");
            return Task.CompletedTask;
        }

        var result = new Dictionary<string, string>(parsedEntries.Count, StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string value) in parsedEntries)
        {
            if (key.Length > MaxFilterKeyLength)
            {
                bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, $"Filter key exceeds maximum length of {MaxFilterKeyLength} characters.");
                return Task.CompletedTask;
            }

            if (value.Length > MaxFilterValueLength)
            {
                bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, $"Filter value exceeds maximum length of {MaxFilterValueLength} characters.");
                return Task.CompletedTask;
            }

            result[key] = value;
        }

        bindingContext.Result = ModelBindingResult.Success(result);
        return Task.CompletedTask;
    }
}