using System.Reflection;
using System.Runtime.Loader;

namespace Fonoteca.Plugins.Loading;

/// <summary>
/// A plugin's assemblies, apart from every other plugin's and from the server's own, except
/// <c>Fonoteca.Sdk</c>: that one must be the server's, or the plugin's <c>IPlugin</c> would be another type.
/// </summary>
internal sealed class PluginLoadContext(string mainAssemblyPath) : AssemblyLoadContext(Path.GetFileNameWithoutExtension(mainAssemblyPath))
{
    private const string SdkName = "Fonoteca.Sdk";

    private readonly AssemblyDependencyResolver resolver = new(mainAssemblyPath);

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (assemblyName.Name == SdkName)
        {
            return null;
        }

        return resolver.ResolveAssemblyToPath(assemblyName) is { } path ? LoadFromAssemblyPath(path) : null;
    }
}
