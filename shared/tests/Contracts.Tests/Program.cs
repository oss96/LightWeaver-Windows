using LightWeaver;
using LightWeaver.Jellyfin;
using Microsoft.Kiota.Abstractions;

var root = Path.Combine(Path.GetTempPath(), "lw-contracts-" + Guid.NewGuid().ToString("N"));
Environment.SetEnvironmentVariable("LIGHTWEAVER_TEST_APPDATA_ROOT", root);
if (!string.Equals(AppPaths.Root, Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Contract checks require an isolated Debug app-data root.");

var failures = 0;
void Test(string name, Action action)
{
    try { action(); Console.WriteLine("PASS " + name); }
    catch (Exception exception) { failures++; Console.WriteLine($"FAIL {name}: {exception}"); }
}

Test("login failures carry codes and arguments independently of the UI language", () =>
{
    var rejected = JellyfinService.ClassifyLoginFailure(new ApiException { ResponseStatusCode = 401 });
    var unavailable = JellyfinService.ClassifyLoginFailure(new ApiException { ResponseStatusCode = 503 });
    var timeout = JellyfinService.ClassifyLoginFailure(new TaskCanceledException());
    if (rejected != new LoginFailure(LoginFailureCode.InvalidCredentials)
        || unavailable != new LoginFailure(LoginFailureCode.ServerError, 503)
        || timeout != new LoginFailure(LoginFailureCode.TimedOut))
        throw new InvalidOperationException("The login failure lost its code or arguments.");
});
Test("the app's version identifies the client in media requests", () =>
{
    using var service = new JellyfinService("device", "3.2.1");
    if (!service.AuthorizationHeader.Contains("Version=\"3.2.1\"", StringComparison.Ordinal))
        throw new InvalidOperationException("The client version was replaced by the Core assembly version.");
});

Test("migrating shared settings preserves platform fields", () =>
{
    var file = Path.Combine(root, "settings.json");
    Directory.CreateDirectory(root);
    File.WriteAllText(file, """{"SettingsVersion":1,"UiZoom":1.5,"KeyBindings":{"Next":"N"}}""");
    var settings = LightWeaver.Settings.SettingsStore.Load();
    if (settings.SettingsVersion != 2)
        throw new InvalidOperationException("The shared settings migration did not run.");
    using var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
    var fields = document.RootElement;
    if (fields.GetProperty("UiZoom").GetDouble() != 1.5
        || fields.GetProperty("KeyBindings").GetProperty("Next").GetString() != "N")
        throw new InvalidOperationException("The migration discarded platform settings.");
});

failures += await LiveSessionFixture.RunAsync();
failures += await SyncPlayFixture.RunAsync();
Console.WriteLine($"Core contracts: {failures} failures.");
return failures == 0 ? 0 : 1;
