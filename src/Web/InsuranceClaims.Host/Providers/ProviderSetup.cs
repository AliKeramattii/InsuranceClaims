using InsuranceClaims.Host.Locations;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Doc.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Rpt.Contracts;
using Microsoft.AspNetCore.DataProtection;

namespace InsuranceClaims.Host.Providers;

internal sealed class ProviderSetup : IOptionalFeatureReadiness
{
    private readonly HashSet<string> ready = new(StringComparer.Ordinal);
    public bool IsReady(string feature) => ready.Contains(feature);

    /// <param name="kavenegar">Stands in for <see cref="KavenegarSenders.Register"/> in a test.</param>
    internal static void Add(IServiceCollection services, IConfiguration configuration,
        Action<IServiceCollection, KavenegarOptions>? kavenegar = null)
    {
        var setup = new ProviderSetup();
        services.AddSingleton<IOptionalFeatureReadiness>(setup);
        var credentials = new HashSet<string>(StringComparer.Ordinal);
        bool Approved(string key) => Guid.TryParseExact(configuration[key + ":ApprovalId"], "D", out var id) && id != Guid.Empty;

        if (configuration.GetValue<bool>("Providers:Captcha:Enabled")
            && Gateway.Origin(configuration["Providers:Captcha:FrameOrigin"]) is Uri widget
            && widget == Gateway.Origin(configuration["Neshan:FrameOrigin"]))
            throw new InvalidOperationException("Map and CAPTCHA require distinct origins.");

        bool Register<T>(string name, Func<Gateway, IServiceProvider, T> create) where T : class
        {
            string key = "Providers:" + name;
            if (!configuration.GetValue<bool>(key + ":Enabled")) return false;
            if (!Approved(key) || Gateway.Origin(configuration[key + ":Origin"]) is not Uri origin
                || configuration[key + ":Token"] is not { Length: >= 32 and <= 512 } secret
                || secret.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.'))
                || !credentials.Add(secret)) throw new InvalidOperationException("Invalid or shared provider settings for " + name);
            services.AddHttpClient("private-" + name, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(name is "Storage" or "Scanner" ? 20 : 5);
                client.MaxResponseContentBufferSize = name == "Storage" ? 11 * 1024 * 1024 : 16384;
            }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
                ConnectTimeout = TimeSpan.FromSeconds(3), ActivityHeadersPropagator = null,
            }).RemoveAllLoggers();
            services.AddSingleton<T>(sp => create(new Gateway(name, origin, secret,
                sp.GetRequiredService<IHttpClientFactory>(), sp.GetRequiredService<ILogger<Gateway>>()), sp));
            return true;
        }

        Register<IOtpTransport>("Otp", (g, _) => new OtpTransport(g));
        if (Register<ICaptchaVerifier>("Captcha", (g, sp) =>
            new Captcha(g, sp.GetRequiredService<IHttpContextAccessor>(), sp.GetRequiredService<TimeProvider>()))
            && Gateway.Origin(configuration["Providers:Captcha:FrameOrigin"]) == null)
            throw new InvalidOperationException("Missing CAPTCHA widget origin.");
        Register<IFileScanner>("Scanner", (g, _) => new PrivateScanner(g));
        bool storage = Register<IPrivateFileStore>("Storage", (g, sp) => new PrivateFiles(g, sp.GetRequiredService<IDataProtectionProvider>()));
        if (storage || configuration["KeyRing:Directory"] != null)
        {
            if (configuration["KeyRing:Directory"] is not string folder || !Path.IsPathFullyQualified(folder)
                || !Directory.Exists(folder) || IsInsideApplication(folder)
                || configuration["KeyRing:Thumbprint"] is not { Length: 40 } thumbprint
                || !thumbprint.All(char.IsAsciiHexDigit) || !Approved("KeyRing"))
                throw new InvalidOperationException("A protected persistent key ring is required.");
            services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(folder))
                .ProtectKeysWithCertificate(thumbprint).SetApplicationName("InsuranceClaims");
        }

        bool notices = Register<ISmsGateway>("Sms", (g, _) => new BusinessSms(g));
        notices |= KavenegarSetup.Add(services, configuration, kavenegar ?? KavenegarSenders.Register);
        if (notices && configuration.GetValue<bool>("Outbox:DispatchEnabled"))
            setup.ready.Add(PlatformFeatureActions.SmsNotifications);

        if (NeshanAddressLookup.IsEnabled(configuration) && Approved("Neshan")
            && NeshanAddressLookup.ReadKey(configuration, NeshanAddressLookup.SearchKey) != null
            && NeshanAddressLookup.ReadKey(configuration, NeshanAddressLookup.ReverseKey) != null
            && Gateway.Origin(configuration["Neshan:FrameOrigin"]) != null
            && int.TryParse(configuration["Neshan:RequestsPerDay"], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var limit) && limit > 0)
            setup.ready.Add(PlatformFeatureActions.InteractiveNeshanMap);

        if (Register<IReportReleaseAuthority>("Reports", (g, _) => new ReleaseAuthority(g)))
        {
            if (Approved("Reports:Excel")) setup.ready.Add(PlatformFeatureActions.ExcelReportExport);
            if (Approved("Reports:Pdf"))
            {
                var pdf = new PrivatePdf(configuration);
                services.AddSingleton<IPrivateReportPdf>(pdf);
                setup.ready.Add(PlatformFeatureActions.PdfReportExport);
            }
        }
        if (Approved("Reports:Counts")) setup.ready.Add(PlatformFeatureActions.AdvancedDashboards);
    }

    private static bool IsInsideApplication(string folder)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        return new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() }.Any(root =>
            full.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase));
    }
}
