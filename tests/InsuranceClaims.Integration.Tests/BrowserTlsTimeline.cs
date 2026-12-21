using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Opt-in event times only. No certificate values, request data or browser profiles.</summary>
internal sealed class BrowserTlsTimeline : IDisposable
{
    private const string Certificates = @"SOFTWARE\Microsoft\SystemCertificates";
    private readonly string path;
    private int writeFailed;
    private readonly List<IDisposable> subscriptions = [];

    private BrowserTlsTimeline()
    {
        var folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "browser-tls"));
        path = Path.Combine(folder.FullName, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.log");
        Mark("host.start");
        if (OperatingSystem.IsWindows())
        {
            Watch(Registry.CurrentUser, "user");
            Watch(Registry.LocalMachine, "machine");
            Watch(Registry.LocalMachine, "authroot-autoupdate", Certificates + @"\AuthRoot\AutoUpdate");
        }
    }

    public static BrowserTlsTimeline? Start(bool enabled) =>
        enabled && Environment.GetEnvironmentVariable("IC_BROWSER_TLS_DIAGNOSTICS") == "1" ? new() : null;

    public void Attach(ProcessStartInfo start, string mount, int? width = null)
    {
        Mark(mount.Length == 0 ? "mount.root" : "mount.prefix");
        if (width != null) Mark($"viewport.width={width}");
        start.Environment["IC_BROWSER_TIMELINE"] = path;
        Mark("node.start");
    }

    public void Mark(string name)
    {
        lock (subscriptions)
        {
            using FileStream stream = new(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            using StreamWriter writer = new(stream);
            writer.WriteLine($"{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()} {name}");
        }
    }

    [SupportedOSPlatform("windows")]
    private void Watch(RegistryKey hive, string label, string branch = Certificates)
    {
        try
        {
            var key = hive.OpenSubKey(branch, writable: false);
            if (key == null) { Mark($"store.{label}.missing"); return; }
            var watcher = new StoreWatcher(key, () =>
            {
                try { Mark($"store.{label}.changed"); }
                catch (IOException) { Interlocked.Exchange(ref writeFailed, 1); }
                catch (UnauthorizedAccessException) { Interlocked.Exchange(ref writeFailed, 1); }
            });
            subscriptions.Add(watcher);
            Mark($"store.{label}.watching");
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            Mark($"store.{label}.unavailable");
        }
    }

    [SupportedOSPlatform("windows")]
    private sealed class StoreWatcher : IDisposable
    {
        private readonly RegistryKey key;
        private readonly EventWaitHandle signal = new(false, EventResetMode.AutoReset);
        private readonly RegisteredWaitHandle registration;

        [DllImport("advapi32.dll")]
        private static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, uint filter,
            SafeWaitHandle signal, bool asynchronous);

        public StoreWatcher(RegistryKey key, Action changed)
        {
            this.key = key;
            // Names and writes in any subkey. Thread-agnostic notification survives async continuations.
            if (RegNotifyChangeKeyValue(key.Handle, true, 0x10000005, signal.SafeWaitHandle, true) != 0)
            {
                key.Dispose();
                signal.Dispose();
                throw new IOException();
            }
            registration = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => changed(), null, Timeout.Infinite, true);
        }

        public void Dispose()
        {
            using ManualResetEvent drained = new(false);
            if (registration.Unregister(drained)) drained.WaitOne();
            key.Dispose();
            signal.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (var watcher in subscriptions) watcher.Dispose();
        if (Volatile.Read(ref writeFailed) != 0) Mark("store.notification-write-failed");
        Mark("host.disposed");
    }
}
