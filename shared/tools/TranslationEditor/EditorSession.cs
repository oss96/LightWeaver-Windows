using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace TranslationEditor;

/// <summary>The editor's per-user session secret. It is stored in the user's local app data, which
/// other users cannot read, and survives restarts so earlier review links keep working.
/// The browser receives it in the URL fragment, keeps it in its per-origin storage and sends it as
/// <see cref="HeaderName"/>; a cookie would also reach any other server on 127.0.0.1, whatever its
/// port.</summary>
public sealed class EditorSession
{
    public const string HeaderName = "X-Translation-Editor-Session";
    public const string FragmentName = "session";
    private const int TokenBytes = 32;
    private const UnixFileMode PrivateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    public EditorSession(string path) => Token = LoadOrCreate(path);

    public string Token { get; }

    public static string DefaultPath
    {
        get
        {
            var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            if (!Path.IsPathFullyQualified(localData))
                throw new InvalidOperationException("The editor could not resolve the local application-data directory.");
            return Path.Combine(localData, "LightWeaver-TranslationEditor", "session-token");
        }
    }

    public bool Matches(string? candidate) => candidate is { Length: > 0 }
        && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(candidate), Encoding.ASCII.GetBytes(Token));

    private static string LoadOrCreate(string path)
    {
        if (File.Exists(path))
        {
            var mayReuse = OperatingSystem.IsWindows() || File.GetUnixFileMode(path) == PrivateMode;
            if (mayReuse && File.ReadAllText(path).Trim() is { Length: > 0 } stored && IsWellFormed(stored))
                return stored;
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(path, PrivateMode);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = PrivateMode;
        using var writer = new StreamWriter(path, Encoding.ASCII, options);
        writer.Write(token);
        return token;
    }

    private static bool IsWellFormed(string token)
        => Base64Url.IsValid(token, out var length) && length == TokenBytes;
}
