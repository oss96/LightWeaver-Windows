namespace LightWeaver;

public interface IUserDataProtection
{
    byte[] Protect(byte[] plaintext);
    byte[] Unprotect(byte[] sealedData);
}

public static class UserDataProtection
{
    private static IUserDataProtection? _provider;

    public static void Configure(IUserDataProtection provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (Interlocked.CompareExchange(ref _provider, provider, null) is not null)
            throw new InvalidOperationException("User data protection is already configured.");
    }

    internal static byte[] Protect(byte[] plaintext) => Provider.Protect(plaintext);
    internal static byte[] Unprotect(byte[] sealedData) => Provider.Unprotect(sealedData);

    private static IUserDataProtection Provider => Volatile.Read(ref _provider)
        ?? throw new InvalidOperationException("Configure user data protection before loading or saving protected data.");
}
