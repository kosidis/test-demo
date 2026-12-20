using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace CustomerService.IntegrationTests.Infrastructure;

internal static class WindowsPodman
{
    private const string DockerHost = "DOCKER_HOST";
    private const string HostOverride = "TESTCONTAINERS_HOST_OVERRIDE";

    public static async Task ConfigureAsync()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var endpoint = Environment.GetEnvironmentVariable(DockerHost);
        const string longPipePrefix = "npipe:////./pipe/";
        const string pipePrefix = "npipe://./pipe/";
        if (endpoint?.StartsWith(longPipePrefix, StringComparison.OrdinalIgnoreCase) == true)
        {
            endpoint = pipePrefix + endpoint[longPipePrefix.Length..];
            // Docker host doesn't need to be set normally in windows with podman desktop, unless explicitly required for the environment.
            //Environment.SetEnvironmentVariable(DockerHost, endpoint);
        }

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(HostOverride)) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DOCKER_CONTEXT")))
            return;

        const string machine = "podman-machine-default";
        if (!string.IsNullOrWhiteSpace(endpoint) &&
            !string.Equals(endpoint, pipePrefix + machine, StringComparison.OrdinalIgnoreCase))
            return;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var pipe = await RunAsync(timeout.Token, "machine", "inspect", "--format",
            "{{if eq .State \"running\"}}{{.ConnectionInfo.PodmanPipe.Path}}{{end}}", machine);
        if (string.IsNullOrWhiteSpace(pipe))
            return;

        var addresses = await RunAsync(timeout.Token, "machine", "ssh", machine, "ip", "-j", "-4", "addr", "show", "eth0");
        if (addresses is null)
            return;

        using var json = JsonDocument.Parse(addresses);
        foreach (var networkInterface in json.RootElement.EnumerateArray())
        {
            foreach (var address in networkInterface.GetProperty("addr_info").EnumerateArray())
            {
                if (address.GetProperty("scope").GetString() != "global")
                    continue;

                Environment.SetEnvironmentVariable(DockerHost, pipePrefix + pipe.Split('\\')[^1]);
                Environment.SetEnvironmentVariable(HostOverride, address.GetProperty("local").GetString());
                return;
            }
        }
    }

    private static async Task<string?> RunAsync(CancellationToken cancellationToken, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("podman")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        try
        {
            using var process = Process.Start(startInfo)!;
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var errors = process.StandardError.ReadToEndAsync(cancellationToken);
            try
            {
                await Task.WhenAll(output, errors, process.WaitForExitAsync(cancellationToken));
                return process.ExitCode == 0 ? (await output).Trim() : null;
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
                return null;
            }
        }
        catch (Win32Exception)
        {
            return null;
        }
    }
}
