using System.Reflection;
using System.Runtime.CompilerServices;

/// <summary>
/// Standard .NET DOTNET_STARTUP_HOOKS entry point (must be in the global namespace).
/// Zero-intrusion: runs inside Axure RP 11 without modifying any application binaries.
/// </summary>
internal static class StartupHook
{
    private static int _initialized;

    public static void Initialize()
    {
        if (Interlocked.Exchange(ref _initialized, 1) != 0)
        {
            return;
        }

        // Resolve ModelContextProtocol* and Axure assemblies from Axure's own install directory
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            try
            {
                var simpleName = new AssemblyName(args.Name).Name;
                if (string.IsNullOrEmpty(simpleName))
                {
                    return null;
                }

                foreach (var loaded in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (string.Equals(loaded.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase))
                    {
                        return loaded;
                    }
                }

                var candidate = Path.Combine(AppContext.BaseDirectory, simpleName + ".dll");
                if (File.Exists(candidate))
                {
                    return Assembly.LoadFrom(candidate);
                }
            }
            catch
            {
                // Ignore resolution errors and let default binder continue
            }

            return null;
        };

        StartBootstrapBackground();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void StartBootstrapBackground()
    {
        AxureWriteMcp.PluginHost.StartInBackground();
    }
}
