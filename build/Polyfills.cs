// Compiler polyfills so C# 10 features (records, init-only setters) compile against .NET Framework 4.8.
namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit
    {
    }
}
