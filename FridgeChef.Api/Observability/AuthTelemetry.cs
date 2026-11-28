using System.Diagnostics;

namespace FridgeChef.Api.Observability;

public static class AuthTelemetry
{
    public static readonly ActivitySource ActivitySource =
        new("FridgeChef.Api.Auth");
}
