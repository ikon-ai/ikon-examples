public partial class Validation
{
    // A P-256 public key in the form a browser subscribes with. validation/validate_standalone.py checks
    // that the run gives it to the page
    internal const string StandaloneWebPushPublicKey = "BEl62iUYgUivxIkv69yViEuiBIa-Ib9-SkvMeAtA3LFgDzkrxZJjSgSnfckjBJuBkr3qBUYIHBQFLXYp5Nksh8U";

    private static bool IsStandaloneRun()
        => Environment.GetEnvironmentVariable("IKON_STANDALONE")?.Trim() is { } standalone && (standalone == "1" || standalone.Equals("true", StringComparison.OrdinalIgnoreCase));

    // In IKON's cloud the backend sends pushes and passing a provider throws, so only a standalone run passes one
    private static bool UseStandalonePushProvider(IApp<SessionIdentity, ClientParams> app)
    {
        if (!IsStandaloneRun())
        {
            return false;
        }

        app.Notifications.UseProvider(new StandalonePushProvider());
        return true;
    }

    // Reports every push as having no registered device, because the battery checks only that a browser is given the key
    private sealed class StandalonePushProvider : IPushProvider
    {
        public string? WebPushPublicKey => StandaloneWebPushPublicKey;

        public Task<SendPushResultDto> SendAsync(SendPushDto request, CancellationToken ct)
            => Task.FromResult(new SendPushResultDto { Outcome = SendPushResultDto.NoRegisteredDeviceOutcome, Devices = 0 });

        public Task RegisterSubscriptionAsync(RegisterPushSubscriptionDto subscription, CancellationToken ct) => Task.CompletedTask;
    }
}
