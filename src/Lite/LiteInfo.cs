using System.Reflection;

[assembly: AssemblyVersion(AC.Lite.LiteInfo.Version + ".0")]
[assembly: AssemblyFileVersion(AC.Lite.LiteInfo.Version + ".0")]
[assembly: AssemblyCompany("MundoBadi")]
[assembly: AssemblyProduct(AC.Lite.LiteInfo.Name)]
[assembly: AssemblyCopyright("Copyright (c) 2026 MundoBadi, MIT License")]

namespace AC.Lite
{
    /// <summary>Lite has its own version. Keep res/lite.rc the same.</summary>
    static class LiteInfo
    {
        public const string Name = "Autoclicker Lite";
        public const string Version = "1.0.0";
    }
}
