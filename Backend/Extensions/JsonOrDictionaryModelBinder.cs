using System.Globalization;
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

        var resultDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string prefix = bindingContext.FieldName;

        var valueProviderResult = bindingContext.ValueProvider.GetValue(prefix);

        if (valueProviderResult != ValueProviderResult.None && !string.IsNullOrWhiteSpace(valueProviderResult.FirstValue))
        {
            string rawValue = valueProviderResult.FirstValue.Trim();

            // JSON object (e.g. {"title":"C#"})
            if (rawValue.StartsWith('{'))
                try
                {
                    var jsonDict = JsonSerializer.Deserialize<Dictionary<string, string?>>(rawValue);
                    if (jsonDict is null || jsonDict.Any(pair => pair.Value is null))
                        throw new JsonException(Resources.FilterJsonValuesMustBeStrings);

                    foreach ((string key, string? value) in jsonDict)
                        resultDict[key] = value!;

                    bindingContext.Result = ModelBindingResult.Success(resultDict);
                    return Task.CompletedTask;
                }
                catch (JsonException)
                {
                    bindingContext.ModelState.TryAddModelError(prefix, Resources.FiltersMustBeJsonObjectOrKeyValuePairs);
                    bindingContext.Result = ModelBindingResult.Failed();
                    return Task.CompletedTask;
                }

            // Key=Value (e.g. title=C#,description=intro)
            string[] pairs = SplitUnescapedCommas(rawValue);
            foreach (string pair in pairs)
            {
                string[] parts = pair.Split('=', 2);
                if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1]))
                {
                    bindingContext.ModelState.TryAddModelError(prefix, Resources.FiltersMustBeJsonObjectOrKeyValuePairs);
                    bindingContext.Result = ModelBindingResult.Failed();
                    return Task.CompletedTask;
                }

                resultDict[parts[0].Trim()] = parts[1].Replace(@"\,", ",", StringComparison.Ordinal).Trim();
            }
        }

        if (resultDict.Count > MaxFilterCount)
        {
            bindingContext.ModelState.TryAddModelError(bindingContext.ModelName, string.Format(CultureInfo.InvariantCulture, Resources.TooManyFiltersError, MaxFilterCount));
            return Task.CompletedTask;
        }

        foreach ((string key, string? value) in resultDict)
            if (key.Length > MaxFilterKeyLength || (value?.Length ?? 0) > MaxFilterValueLength)
            {
                bindingContext.ModelState.TryAddModelError(
                    bindingContext.ModelName,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        Resources.FilterLengthExceededError,
                        MaxFilterKeyLength,
                        MaxFilterValueLength));
                return Task.CompletedTask;
            }

        bindingContext.Result = ModelBindingResult.Success(resultDict);
        return Task.CompletedTask;
    }

    private static string[] SplitUnescapedCommas(string input)
    {
        List<string> result = [];
        int start = 0;
        for (int i = 0; i < input.Length; i++)
        {
            if (input[i] != ',' || i != 0 && input[i - 1] == '\\')
                continue;

            result.Add(input[start..i]);
            start = i + 1;
        }

        result.Add(input[start..]);
        return [.. result];
    }
}