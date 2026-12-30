using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace Pelican4Ever.Framework
{
    /// <summary>
    /// Lets Harmony read the official NITV assembly on the game's .NET 6 runtime.
    /// </summary>
    /// <remarks>
    /// Harmony loads every attribute of a method just to look for <c>DllImport</c>. In the published
    /// Nature In The Valley 1.3.4 (net8) that includes <c>NullableContextAttribute</c>, which .NET 6
    /// does not expose, so reading or patching the method throws <see cref="System.TypeLoadException"/>.
    /// Only P/Invoke methods can carry <c>DllImport</c>, so skipping the rest changes nothing else.
    /// </remarks>
    internal static class HarmonyNativeMethodFix
    {
        private static Assembly? nitv;

        internal static bool IsNeeded(Assembly assembly) =>
            Environment.Version.Major == 6 && assembly.GetReferencedAssemblies()
                .Any(reference => reference.Name == "System.Runtime" && reference.Version?.Major >= 7);

        internal static void Apply(Harmony harmony, Assembly assembly)
        {
            // Other SMAPI ports may ship a different Harmony reader.
            Type? reader = typeof(Harmony).Assembly.GetType("HarmonyLib.MethodBodyReader");
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            MethodInfo? target = reader?.GetMethod("HandleNativeMethod", flags);
            if (target == null || reader?.GetField("method", flags)?.FieldType != typeof(MethodBase))
                throw new MissingMethodException("Harmony no tiene el lector de métodos esperado.");

            nitv = assembly;
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(HarmonyNativeMethodFix), nameof(CheckNativeMethod)));
        }

        // Harmony is shared by every mod. Preserve its normal behavior outside NITV and for P/Invoke.
        private static bool CheckNativeMethod(MethodBase ___method) =>
            ___method.DeclaringType?.Assembly != nitv || (___method.Attributes & MethodAttributes.PinvokeImpl) != 0;
    }
}
