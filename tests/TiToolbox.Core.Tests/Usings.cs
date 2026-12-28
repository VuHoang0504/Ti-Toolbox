global using Xunit;

using System.Runtime.CompilerServices;
using TiToolbox.Core.Platform;

namespace TiToolbox.Core.Tests;

internal static class TestSetup
{
    /// <summary>Keeps test output out of the real app's log.</summary>
    [ModuleInitializer]
    internal static void UseTestLog() => Log.FilePath = Path.Combine(AppContext.BaseDirectory, "test.log");
}
