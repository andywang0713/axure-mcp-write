using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AxureWriteMcp;

public static class PluginHost
{
    public const int DefaultPort = 41515;
    private static IWebHost? _webHost;

    public static string LogFilePath => Path.Combine(GetAxureDataDir(), "mcp-write-server.log");
    public static string DiscoveryFilePath => Path.Combine(GetAxureDataDir(), "mcp-write-server.json");

    public static void Log(string message)
    {
        try
        {
            var dir = Path.GetDirectoryName(LogFilePath)!;
            Directory.CreateDirectory(dir);
            File.AppendAllText(LogFilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Ignore logging failures
        }
    }

    public static string GetAxureDataDir()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(localAppData))
        {
            localAppData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }
        return Path.Combine(localAppData, "Axure");
    }

    public static void StartInBackground()
    {
        var thread = new Thread(BootstrapLoop)
        {
            Name = "AxureWriteMcpBootstrap",
            IsBackground = true
        };
        thread.Start();
    }

    private static void BootstrapLoop()
    {
        var cmdArgs = Environment.GetCommandLineArgs();
        Log("Startup hook loaded. Waiting for Axure assemblies...");

        // Skip Axure's headless helper processes if any
        if (cmdArgs.Any(a => a.Contains("mcp", StringComparison.OrdinalIgnoreCase)))
        {
            Log("Skipping headless MCP front-end helper process.");
            return;
        }

        // Give main process 1.5s to finish static/assembly initialization without touching main UI thread
        Thread.Sleep(1500);

        AxureBridge? bridge = null;
        for (int attempt = 0; attempt < 120; attempt++)
        {
            try
            {
                bridge = AxureBridge.TryCreate();
                if (bridge != null)
                {
                    Log($"AxureBridge bound successfully on attempt {attempt}.");
                    break;
                }
            }
            catch (Exception ex)
            {
                if (attempt % 10 == 0)
                {
                    Log($"Waiting for Axure initialization (attempt {attempt}): {ex.GetType().Name}");
                }
            }
            Thread.Sleep(500);
        }

        if (bridge == null)
        {
            Log("Failed to bind Axure runtime after 60s. Aborting MCP server startup.");
            return;
        }

        int preferredPort = DefaultPort;
        var envPort = Environment.GetEnvironmentVariable("AXURE_WRITE_MCP_PORT");
        if (!string.IsNullOrWhiteSpace(envPort) && int.TryParse(envPort, out var parsedPort) && parsedPort > 0)
        {
            preferredPort = parsedPort;
        }

        try
        {
            StartHttpMcpServer(bridge, preferredPort);
            AppDomain.CurrentDomain.ProcessExit += (_, _) => StopServer();
        }
        catch (Exception ex)
        {
            Log($"Fatal error starting Axure Write MCP server: {ex.GetType().Name}");
        }
    }

    private static void StartHttpMcpServer(AxureBridge bridge, int startPort)
    {
        for (int offset = 0; offset < 20; offset++)
        {
            int port = startPort + offset;
            var host = new WebHostBuilder()
                .ConfigureLogging(logging => logging.ClearProviders())
                .UseKestrel((_, options) =>
                {
                    options.AddServerHeader = false;
                    options.Listen(new IPEndPoint(IPAddress.Loopback, port));
                })
                .ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddSingleton(bridge);

                    // Also register Axure's built-in IDocumentDirectory + RpMcpTools so ONE single MCP URL
                    // provides ALL official read/screenshot tools PLUS all write/edit tools!
                    if (bridge.DocDirectoryInterfaceType != null && bridge.DocDirectoryInstance != null)
                    {
                        services.AddSingleton(bridge.DocDirectoryInterfaceType, bridge.DocDirectoryInstance);
                    }

                    var mcpBuilder = services.AddMcpServer(options =>
                        {
                            options.ServerInfo = new Implementation
                            {
                                Name = "Axure RP Read-Write MCP",
                                Version = "1.0.0"
                            };
                        })
                        .WithHttpTransport(options =>
                        {
                            options.Stateless = true;
                        })
                        .WithTools<AxureWriteTools>();

                    if (bridge.OfficialRpMcpToolsType != null)
                    {
                        var withToolsGeneric = typeof(McpServerBuilderExtensions)
                            .GetMethods(BindingFlags.Public | BindingFlags.Static)
                            .FirstOrDefault(m =>
                                m.Name == "WithTools" &&
                                m.IsGenericMethodDefinition &&
                                m.GetGenericArguments().Length == 1 &&
                                m.GetParameters().Length <= 2);

                        if (withToolsGeneric != null)
                        {
                            var closed = withToolsGeneric.MakeGenericMethod(bridge.OfficialRpMcpToolsType);
                            var pars = closed.GetParameters();
                            var invokeArgs = pars.Length == 1
                                ? new object?[] { mcpBuilder }
                                : new object?[] { mcpBuilder, null };
                            closed.Invoke(null, invokeArgs);
                        }
                    }
                })
                .Configure(app =>
                {
                    app.Use(async (ctx, next) =>
                    {
                        var reqHost = ctx.Request.Host.Host;
                        if (reqHost != "localhost" && reqHost != "127.0.0.1" && reqHost != "[::1]")
                        {
                            ctx.Response.StatusCode = 403;
                            return;
                        }
                        await next();
                    });
                    app.UseRouting();
                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapGet("/health", ctx =>
                        {
                            ctx.Response.ContentType = "application/json";
                            return ctx.Response.WriteAsync(JsonSerializer.Serialize(new
                            {
                                status = "ok",
                                mode = "read-write",
                                url = $"http://127.0.0.1:{port}/mcp"
                            }));
                        });
                        endpoints.MapMcp("/mcp");
                    });
                })
                .Build();

            try
            {
                host.StartAsync().GetAwaiter().GetResult();
                _webHost = host;
                var url = $"http://127.0.0.1:{port}/mcp";
                WriteDiscovery(url, port);
                Log($"Axure Read-Write MCP server listening at {url}");
                return;
            }
            catch (IOException ex) when (ex.InnerException is AddressInUseException)
            {
                host.Dispose();
            }
        }

        throw new InvalidOperationException($"No available loopback port in range {startPort}..{startPort + 19}.");
    }

    private static void WriteDiscovery(string url, int port)
    {
        try
        {
            var dir = Path.GetDirectoryName(DiscoveryFilePath)!;
            Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(new
            {
                url,
                port,
                mode = "read-write"
            }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(DiscoveryFilePath, json);
        }
        catch (Exception ex)
        {
            Log($"Failed to write discovery file: {ex.GetType().Name}");
        }
    }

    private static void StopServer()
    {
        try
        {
            if (File.Exists(DiscoveryFilePath))
            {
                File.Delete(DiscoveryFilePath);
            }
        }
        catch
        {
        }

        try
        {
            _webHost?.StopAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
            _webHost?.Dispose();
            _webHost = null;
        }
        catch
        {
        }
    }
}
