using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;

namespace InsuranceClaims.Host.Providers;

/// <summary>
/// The one place where the Kavenegar senders plug in. The server team writes them; until they are
/// registered here and configured, no code or notice is sent and sign-in is refused.
/// </summary>
internal static class KavenegarSenders
{
    /// <summary>Called only when Providers:Kavenegar is enabled and complete.</summary>
    internal static void Register(IServiceCollection services, KavenegarOptions options)
    {
        // SERVER TEAM: register your classes here, and nowhere else.
        // One-time codes, required:  services.AddSingleton<IOtpTransport, YourOtpSender>();
        // Business notices, optional: services.AddSingleton<ISmsGateway, YourNoticeSender>();
        // The rules they must follow are in SERVER_TEAM_HANDOFF.md, sections 7-1 and 7-2.
    }
}

/// <summary>
/// The section Providers:Kavenegar; senders take it as IOptions. The key never belongs in the
/// repository. A class rather than a record, so that formatting it cannot print the key.
/// </summary>
internal sealed class KavenegarOptions
{
    internal const string Section = "Providers:Kavenegar";
    internal const int DefaultTimeoutSeconds = 5;

    public bool Enabled { get; set; }

    /// <summary>Secret. Kavenegar takes it inside the address, so the address is secret too.</summary>
    public string ApiKey { get; set; } = "";

    /// <summary>The approved template of the one-time code.</summary>
    public string OtpTemplate { get; set; } = "";

    /// <summary>The line business notices are sent from. Needed only with an ISmsGateway.</summary>
    public string SenderLine { get; set; } = "";

    /// <summary>From 1 to 30; empty means <see cref="DefaultTimeoutSeconds"/>.</summary>
    public int? TimeoutSeconds { get; set; }

    internal TimeSpan Timeout => TimeSpan.FromSeconds(TimeoutSeconds ?? DefaultTimeoutSeconds);
}

/// <summary>Stops the startup when Kavenegar is enabled but incomplete. No message repeats a value.</summary>
internal static class KavenegarSetup
{
    /// <returns>True if business notices go through Kavenegar.</returns>
    internal static bool Add(
        IServiceCollection services, IConfiguration configuration, Action<IServiceCollection, KavenegarOptions> register)
    {
        IConfigurationSection section = configuration.GetSection(KavenegarOptions.Section);
        services.Configure<KavenegarOptions>(section);
        KavenegarOptions options = section.Get<KavenegarOptions>() ?? new();
        if (!options.Enabled) return false;

        if (options.ApiKey.Length == 0 || options.ApiKey.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
            throw Invalid("ApiKey is missing or malformed");
        if (string.IsNullOrWhiteSpace(options.OtpTemplate)) throw Invalid("OtpTemplate is missing");
        if (options.TimeoutSeconds is < 1 or > 30) throw Invalid("TimeoutSeconds must be from 1 to 30");

        int Count<T>() => services.Count(x => x.ServiceType == typeof(T));
        int otherNotices = Count<ISmsGateway>();
        if (Count<IOtpTransport>() != 0) throw Invalid("Providers:Otp is enabled as well");
        register(services, options);
        if (Count<IOtpTransport>() != 1) throw Invalid("exactly one IOtpTransport must be registered in KavenegarSenders.Register");

        int notices = Count<ISmsGateway>() - otherNotices;
        if (notices == 0) return false;
        if (notices + otherNotices != 1) throw Invalid("more than one ISmsGateway is registered");
        if (string.IsNullOrWhiteSpace(options.SenderLine)) throw Invalid("SenderLine is missing");
        return true;
    }

    private static InvalidOperationException Invalid(string reason) => new($"{KavenegarOptions.Section} is enabled, but {reason}.");
}
