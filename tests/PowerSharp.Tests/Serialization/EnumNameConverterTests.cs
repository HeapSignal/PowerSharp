// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Serialization;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Serialization;

/// <summary>The small converters of enumerations do what the converter of the platform does, for every enumeration of the contracts (T35.08.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EnumNameConverterTests
{
    private static readonly MethodInfo s_compare = typeof(EnumNameConverterTests).GetMethod(nameof(Compare), BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo s_compareTexts = typeof(EnumNameConverterTests).GetMethod(nameof(CompareTexts), BindingFlags.NonPublic | BindingFlags.Static)!;

    private static IEnumerable<object[]> Converters()
    {
        foreach (Type type in typeof(Presentation).Assembly.GetTypes().Where(static type => !type.IsAbstract && !type.ContainsGenericParameters && typeof(IEnumNameConverter).IsAssignableFrom(type)))
        {
            yield return [type.FullName!];
        }
    }

    [TestMethod]
    [DynamicData(nameof(Converters))]
    public void AConverter_ReadsAndWritesLikeThatOfThePlatform(string name)
    {
        var converter = (JsonConverter)Activator.CreateInstance(typeof(Presentation).Assembly.GetType(name, throwOnError: true)!)!;
        bool isText = converter.Type!.IsGenericType;
        Type type = isText ? converter.Type.GetGenericArguments()[0] : converter.Type;

        Assert.IsNull(type.GetCustomAttribute<FlagsAttribute>(), "Flags need the converter of the platform.");
        (isText ? s_compareTexts : s_compare).MakeGenericMethod(type).Invoke(null, BindingFlags.DoNotWrapExceptions, null, [converter], null);
    }

    [TestMethod]
    public void ThereAreConverters()
    {
        Assert.IsGreaterThan(100, Converters().Count());
    }

    [TestMethod]
    public void AText_IsEqualToOneOfTheSameValue()
    {
        EnumText<DayOfWeek> monday = DayOfWeek.Monday;
        EnumText<DayOfWeek>? none = (DayOfWeek?)null;

        Assert.IsTrue(monday == DayOfWeek.Monday);
        Assert.IsTrue(monday != DayOfWeek.Friday);
        Assert.AreEqual(new EnumText<DayOfWeek>(DayOfWeek.Monday), monday);
        Assert.AreEqual(new EnumText<DayOfWeek>(DayOfWeek.Monday).GetHashCode(), monday.GetHashCode());
        Assert.IsNull(none);
        Assert.IsFalse(none == monday);
        Assert.AreEqual<DayOfWeek>(DayOfWeek.Friday, none ?? DayOfWeek.Friday);
        Assert.AreEqual("Monday", monday.ToString());
        Assert.IsNull((DayOfWeek?)none);
        Assert.AreEqual(DayOfWeek.Monday, (DayOfWeek)monday);
    }

    // The same for the values in contracts that are not public. Their exceptions name another type.
    private static void CompareTexts<T>(JsonConverter own)
        where T : struct, Enum
    {
        JsonSerializerOptions expected = Options(new JsonStringEnumConverter<T>(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        JsonSerializerOptions actual = Options(own);
        foreach (T value in Enum.GetValues<T>().Append((T)Enum.ToObject(typeof(T), 113)))
        {
            Same(() => JsonSerializer.Serialize(value, expected), () => JsonSerializer.Serialize(new EnumText<T>(value), actual), withoutTypes: true);
        }

        IReadOnlyList<string> names = ((IEnumNameConverter)own).Names;
        IEnumerable<string> texts = [.. names, .. Enum.GetNames<T>(), names[0] + "," + names[^1], string.Empty, "0", "nothing"];
        foreach (string token in texts.Select(static text => "[\"" + text + "\"]").Concat(["[0]", "[true]", "[{}]"]))
        {
            Same(() => JsonSerializer.Deserialize<T[]>(token, expected)![0], () => JsonSerializer.Deserialize<EnumText<T>[]>(token, actual)![0].Value, withoutTypes: true);
        }

        if (own is RequiredEnumTextConverter<T>)
        {
            Same(() => JsonSerializer.Deserialize<T[]>("[null]", expected)![0], () => JsonSerializer.Deserialize<EnumText<T>[]>("[null]", actual)![0].Value, withoutTypes: true);
        }
        else
        {
            Same(() => JsonSerializer.Deserialize<T?[]>("[null]", expected)![0], () => (T?)JsonSerializer.Deserialize<EnumText<T>?[]>("[null]", actual)![0]);
        }
    }

    private static void Compare<T>(JsonConverter own)
        where T : struct, Enum
    {
        IReadOnlyList<string> names = ((IEnumNameConverter)own).Names;
        string[] members = Enum.GetNames<T>();
        Assert.HasCount(members.Length, names);
        Assert.HasCount(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), "Names that differ only in case need the converter of the platform.");
        CollectionAssert.AreEqual(
            members.Select(static member => typeof(T).Name == "ImageOrientationMode" && member == "ReencodePixels" ? "reencode" : JsonNamingPolicy.CamelCase.ConvertName(member)).ToArray(),
            names.ToArray());
        var policy = new Names(members.Zip(names).ToDictionary(static pair => pair.First, static pair => pair.Second, StringComparer.Ordinal));
        JsonSerializerOptions expected = Options(new JsonStringEnumConverter<T>(policy, allowIntegerValues: false));
        JsonSerializerOptions actual = Options(own);

        IEnumerable<T> values = Enum.GetValues<T>().Append((T)Enum.ToObject(typeof(T), 113));
        foreach (T value in values)
        {
            Same(() => JsonSerializer.Serialize(value, expected), () => JsonSerializer.Serialize(value, actual));
            Same(() => JsonSerializer.Serialize<T?>(value, expected), () => JsonSerializer.Serialize<T?>(value, actual));
            Same(() => JsonSerializer.Serialize(new Dictionary<T, int> { [value] = 1 }, expected), () => JsonSerializer.Serialize(new Dictionary<T, int> { [value] = 1 }, actual));
        }

        string all = string.Join(", ", names.Take(3));
        string[] texts =
        [
            .. names, .. names.Select(static text => text.ToUpperInvariant()), .. members, "  " + names[0] + "\\t", "\\u00" + ((int)names[0][0]).ToString("x2", System.Globalization.CultureInfo.InvariantCulture) + names[0][1..],
            all, names[0] + ",", names[0] + " ,," + names[0], "," + names[0], ",", names[0] + ";" + names[0], string.Empty, " ", "0", "1", "-1", "nothing", names[0] + "x",
        ];
        foreach (string token in texts.Select(static text => "\"" + text + "\"").Concat(["0", "1", "null", "true", "[]", "{}", "1.5"]))
        {
            Same(() => JsonSerializer.Deserialize<T>(token, expected), () => JsonSerializer.Deserialize<T>(token, actual));
            Same(() => JsonSerializer.Deserialize<T?>(token, expected), () => JsonSerializer.Deserialize<T?>(token, actual));
            Same(() => JsonSerializer.Deserialize<T[]>("[" + token + "]", expected)![0], () => JsonSerializer.Deserialize<T[]>("[" + token + "]", actual)![0]);
            if (token[0] == '"')
            {
                string keyed = "{" + token + ":1}";
                Same(() => JsonSerializer.Deserialize<Dictionary<T, int>>(keyed, expected)!.Single().Key, () => JsonSerializer.Deserialize<Dictionary<T, int>>(keyed, actual)!.Single().Key);
            }
        }
    }

    private static JsonSerializerOptions Options(JsonConverter converter)
    {
        return new JsonSerializerOptions { Converters = { converter } };
    }

    private static void Same<T>(Func<T> expected, Func<T> actual, bool withoutTypes = false)
    {
        Assert.AreEqual(Run(expected), Run(actual));

        string Run(Func<T> action)
        {
            try
            {
                return "value " + action();
            }
            catch (JsonException exception)
            {
                return exception.GetType().Name + " " + (withoutTypes ? exception.Path + exception.LineNumber + exception.BytePositionInLine : exception.Message);
            }
        }
    }

    private sealed class Names(Dictionary<string, string> names) : JsonNamingPolicy
    {
        public override string ConvertName(string name)
        {
            return names[name];
        }
    }
}
