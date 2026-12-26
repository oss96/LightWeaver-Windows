using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using LightWeaver.Localization;

var root = Path.GetFullPath(args.Length > 0 ? args[0] : ".");
var localization = Path.Combine(root, "localization");
var catalog = Read<StringCatalog>(Path.Combine(localization, "catalog.json"));
var failures = new List<string>();
if (catalog is not { Version: 1, SourceLanguage: "en", Strings.Count: > 0 })
    throw new InvalidDataException("Invalid English catalog.");

foreach (var (key, entry) in catalog.Strings)
{
    if (string.IsNullOrWhiteSpace(key) || entry is null || string.IsNullOrWhiteSpace(entry.Text)
        || string.IsNullOrWhiteSpace(entry.Context) || entry.Sources is null
        || entry.Sources.Any(string.IsNullOrWhiteSpace))
        failures.Add($"Invalid catalog entry {key}.");
}

var locales = Directory.GetFiles(Path.Combine(localization, "locales"), "*.json");
foreach (var required in new[] { "ar.json", "de.json" })
{
    if (!locales.Any(path => Path.GetFileName(path) == required))
        failures.Add($"Missing required locale {required}.");
}

foreach (var path in locales)
{
    var file = Read<TranslationFile>(path);
    var name = Path.GetFileNameWithoutExtension(path);
    if (!CatalogJson.TryLanguage(file.Language, out var culture) || culture.Name != name
        || file.Strings is null || file.SourceHashes is null)
    {
        failures.Add($"Invalid locale {name}.");
        continue;
    }

    foreach (var (key, entry) in catalog.Strings)
    {
        if (!file.Strings.TryGetValue(key, out var text) || string.IsNullOrWhiteSpace(text))
            failures.Add($"{name}: missing translation for {key}.");
        else if (entry?.Text is { } source && TranslationRules.Validate(source, text) is { } error)
            failures.Add($"{name}: {key}: {error}");
    }

    foreach (var key in file.Strings.Keys.Except(catalog.Strings.Keys, StringComparer.Ordinal))
        failures.Add($"{name}: unknown translation {key}.");

    foreach (var (key, hash) in file.SourceHashes)
    {
        if (!catalog.Strings.ContainsKey(key) || !file.Strings.ContainsKey(key)
            || hash is null || (hash.Length != 0 && (hash.Length != 64 || hash.Any(c => !char.IsAsciiHexDigitLower(c)))))
            failures.Add($"{name}: invalid source hash for {key}.");
    }
}

foreach (var path in Directory.EnumerateFiles(Path.Combine(root, "src", "LightWeaver.Core"), "*.cs",
    SearchOption.AllDirectories).Where(path => !Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj")))
{
    var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(path), new CSharpParseOptions(LanguageVersion.Preview));
    foreach (var call in syntax.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
    {
        if (call.Expression is not MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "L" } } member
            || member.Name.Identifier.ValueText is not ("Text" or "Format"))
            continue;

        var location = Path.GetRelativePath(root, path) + ":" + (call.GetLocation().GetLineSpan().StartLinePosition.Line + 1);
        if (call.ArgumentList.Arguments.FirstOrDefault()?.Expression is not LiteralExpressionSyntax literal
            || literal.RawKind != (int)SyntaxKind.StringLiteralExpression)
            failures.Add($"{location}: use a literal catalog key.");
        else if (!catalog.Strings.ContainsKey(literal.Token.ValueText))
            failures.Add($"{location}: missing catalog key {literal.Token.ValueText}.");
    }
}

foreach (var path in Directory.EnumerateFiles(Path.Combine(root, "tools", "TranslationEditor", "wwwroot")))
{
    if (Path.GetExtension(path) is not (".js" or ".html")) continue;
    foreach (Match match in Regex.Matches(File.ReadAllText(path), @"TranslationEditor\.[A-Za-z]+"))
    {
        if (!catalog.Strings.ContainsKey(match.Value))
            failures.Add($"{Path.GetRelativePath(root, path)}: missing catalog key {match.Value}.");
    }
}

foreach (var failure in failures)
    Console.WriteLine("FAIL " + failure);
Console.WriteLine($"Catalog audit: {catalog.Strings.Count} strings, {locales.Length} locales, {failures.Count} failures.");
return failures.Count == 0 ? 0 : 1;

static T Read<T>(string path) where T : class
    => JsonSerializer.Deserialize<T>(File.ReadAllText(path), CatalogJson.Options)
        ?? throw new InvalidDataException($"Empty file: {path}.");
