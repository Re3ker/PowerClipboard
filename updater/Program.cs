using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PowerClipboard;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length is not (5 or 6) ||
            !int.TryParse(args[0], out int pid) || !Version.TryParse(args[2], out var version) ||
            version <= UpdateServiceVersion())
            return 1;

        var package = args[1];
        var hash = args[3];
        var signatureText = args[4];
        Localizer.Current.Set(args.Length == 6 ? args[5] : null);
        string? installed = InstalledExecutable();
        bool canRestart = false;
        try
        {
            if (installed is null || !File.Exists(installed))
                throw new InvalidOperationException(Localizer.Get("InstallationMissing"));
            var stagedPackage = Path.Combine(AppContext.BaseDirectory, "update.msi");
            if (!string.Equals(Path.GetFullPath(package), stagedPackage, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(Localizer.Get("StagedUpdateMissing"));

            Process? app = null;
            try { app = Process.GetProcessById(pid); }
            catch (ArgumentException) { } // Already shut down.
            using (app)
            {
                if (app is not null && !app.HasExited)
                {
                    if (!string.Equals(app.MainModule?.FileName, installed, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException(Localizer.Get("UpdateProcessMissing"));
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                    await app.WaitForExitAsync(timeout.Token);
                }
            }
            canRestart = true;

            // Allow Windows Installer to read the verified package while preventing replacement.
            using var readLock = File.OpenRead(stagedPackage);
            await UpdateTrust.CheckPackage(stagedPackage, version, hash, Convert.FromBase64String(signatureText));
            var command = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"))
            {
                UseShellExecute = false
            };
            foreach (var argument in new[] { "/i", stagedPackage, "/passive", "/norestart",
                "/L*v", Path.Combine(AppContext.BaseDirectory, "install.log") })
                command.ArgumentList.Add(argument);
            using var installer = Process.Start(command) ?? throw new InvalidOperationException(Localizer.Get("InstallerStartFailed"));
            await installer.WaitForExitAsync();
            if (installer.ExitCode is 3010 or 1641)
            {
                Notify(Localizer.Get("RestartWindows"));
                return installer.ExitCode;
            }
            if (installer.ExitCode != 0)
                throw new InvalidOperationException(Localizer.Format("InstallerError", installer.ExitCode));
            Restart(InstalledExecutable() ?? installed);
            readLock.Dispose();
            try { File.Delete(stagedPackage); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return 0;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception or OperationCanceledException or FormatException
            or System.Security.Cryptography.CryptographicException)
        {
            if (canRestart && installed is not null && File.Exists(installed))
            {
                try { Restart(installed); }
                catch (Exception restartError) when (restartError is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
            Notify(error.Message);
            return 1;
        }
    }

    private static Version UpdateServiceVersion() =>
        Version.Parse(typeof(Program).Assembly.GetName().Version!.ToString(3));

    private static string? InstalledExecutable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\PowerClipboard\Installer");
        return key?.GetValue("InstallFolder") is string folder && Path.IsPathFullyQualified(folder)
            ? Path.Combine(folder, "PowerClipboard.exe") : null;
    }

    private static void Restart(string executable) =>
        Process.Start(new ProcessStartInfo(executable) { UseShellExecute = true })?.Dispose();

    private static void Notify(string message) => MessageBox(0, message, Localizer.Get("UpdateTitle"), 0x40);

    [DllImport("user32.dll", EntryPoint = "MessageBoxW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBox(nint owner, string message, string caption, uint type);
}
