using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Backend.IntegrationTests;

internal static partial class DockerApiCompat {
    [GeneratedRegex(@"^\d+\.\d+$")]
    private static partial Regex ApiVersionPattern();

    [ModuleInitializer]
    internal static void Init()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCKER_API_VERSION")))
            return;

        try
        {
            using var process = Process.Start(new ProcessStartInfo {
                FileName = "docker",
                Arguments = "version --format \"{{.Server.APIVersion}}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });

            if (process is null)
                return;

            string version = process.StandardOutput.ReadToEnd().Trim();
            if (!process.WaitForExit(3000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // ignored
                }

                return;
            }

            if (process.ExitCode == 0 && ApiVersionPattern().IsMatch(version))
                Environment.SetEnvironmentVariable("DOCKER_API_VERSION", version);
        }
        catch
        {
            // ignored
        }
    }
}