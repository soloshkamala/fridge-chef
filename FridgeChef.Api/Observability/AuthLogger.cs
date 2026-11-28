using Microsoft.Extensions.Logging;

namespace FridgeChef.Api.Observability;

public static partial class AuthLogger
{
    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Information,
        Message = "User login succeeded")]
    public static partial void LoginSucceeded(
        ILogger logger);

    [LoggerMessage(
        EventId = 2002,
        Level = LogLevel.Warning,
        Message = "User login failed")]
    public static partial void LoginFailed(
        ILogger logger);

    [LoggerMessage(
        EventId = 2003,
        Level = LogLevel.Information,
        Message = "New Microsoft user provisioned")]
    public static partial void UserCreated(
        ILogger logger);

    [LoggerMessage(
        EventId = 2004,
        Level = LogLevel.Warning,
        Message = "Required identity claims are missing")]
    public static partial void MissingClaims(
        ILogger logger);

    [LoggerMessage(
        EventId = 2005,
        Level = LogLevel.Warning,
        Message = "User provisioning conflict")]
    public static partial void UserConflict(
        ILogger logger);
}
