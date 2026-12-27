namespace UniConnect.Infrastructure.Services;

public enum ConnectionError
{
    None = 0,
    TargetNotFound = 1,
    CannotConnectToSelf = 2,
    AlreadyConnected = 3,
    RequestAlreadyPending = 4,
    InvalidReason = 5,
    RequestNotFound = 6,
    NotRecipient = 7,
    RequestAlreadyHandled = 8,
    NotSender = 9
}

/// <summary>Outcome of a connection-request operation, with a UI-safe message.</summary>
public sealed record ConnectionResult(
    bool Succeeded,
    ConnectionError Error,
    string Message,
    int RequestId = 0)
{
    public static ConnectionResult Success(string message, int requestId = 0) =>
        new(true, ConnectionError.None, message, requestId);

    public static ConnectionResult Failure(ConnectionError error, string message) =>
        new(false, error, message);
}
