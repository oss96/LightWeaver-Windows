using LightWeaver.Localization;

namespace LightWeaver.Jellyfin;

public static class LoginMessages
{
    public static string? For(LoginFailure? failure) => failure?.Code switch
    {
        LoginFailureCode.IncompleteResponse => L.Text("JellyfinService.ServerReturnedAnIncompleteLoginResponse.bec97f62"),
        LoginFailureCode.QuickConnectExpired => L.Text("JellyfinService.TheQuickConnectCodeExpiredTryAgain.b7ac2b2c"),
        LoginFailureCode.InvalidCredentials => L.Text("JellyfinService.WrongUsernameOrPassword.9dca7e44"),
        LoginFailureCode.ServerError => L.Format("JellyfinService.ServerErrorIsThisAJellyfinServer.d3ef45d5", failure.HttpStatus),
        LoginFailureCode.HttpError => L.Format("JellyfinService.LoginFailedHttp.718592ee", failure.HttpStatus),
        LoginFailureCode.ServerNotFound => L.Text("JellyfinService.ServerNotFoundCheckTheUrl.0f8e009f"),
        LoginFailureCode.CannotConnect => L.Text("JellyfinService.CouldNotConnectToTheServer.720e1bea"),
        LoginFailureCode.NetworkError => L.Format("JellyfinService.NetworkError.065e7a0f", failure.Detail),
        LoginFailureCode.TimedOut => L.Text("JellyfinService.ConnectionTimedOut.41c4ae79"),
        LoginFailureCode.Unexpected => L.Format("JellyfinService.LoginFailed.6804c382", failure.Detail),
        _ => null,
    };
}
