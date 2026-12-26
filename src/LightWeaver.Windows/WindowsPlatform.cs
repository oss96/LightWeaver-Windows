using LightWeaver.Diagnostics;
using LightWeaver.Player;
using System.Security.Cryptography;

namespace LightWeaver;

public static class WindowsPlatform
{
    public static string ClientVersion { get; } =
        typeof(WindowsPlatform).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";

    public static void Configure()
    {
        UserDataProtection.Configure(new WindowsDataProtection());
        AppLog.DesktopAdapterNames = () => GpuCapabilities.DesktopAdapterNames;
    }

    private sealed class WindowsDataProtection : IUserDataProtection
    {
        public byte[] Protect(byte[] plaintext) => ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
        public byte[] Unprotect(byte[] sealedData) => ProtectedData.Unprotect(sealedData, null, DataProtectionScope.CurrentUser);
    }
}
