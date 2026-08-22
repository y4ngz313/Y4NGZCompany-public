using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using UnityEngine;

namespace Y4NGZCompany.Core
{
    internal static class NetcodeRuntimeBootstrap
    {
        // Tracked per assembly: each plugin assembly is netcode-patched separately, so
        // initializing one must not make another one look already done.
        private static readonly HashSet<Assembly> Initialized = new HashSet<Assembly>();

        // No convenience overload on purpose: "the current assembly" is Y4NGZCore since
        // the split, which has no netcode and would fail the zero-initializer guard.
        // Every caller must name the assembly it wants scanned.
        internal static void Initialize(ManualLogSource log, Assembly assembly, bool requireInitializers = true)
        {
            if (assembly == null)
                throw new ArgumentNullException(nameof(assembly));

            if (Initialized.Contains(assembly))
                return;

            int initializerCount = 0;

            foreach (Type type in assembly.GetTypes())
            {
                MethodInfo[] methods = type.GetMethods(
                    BindingFlags.Public
                    | BindingFlags.NonPublic
                    | BindingFlags.Static);

                foreach (MethodInfo method in methods)
                {
                    if (method.GetCustomAttributes(
                            typeof(RuntimeInitializeOnLoadMethodAttribute),
                            inherit: false).Length == 0)
                    {
                        continue;
                    }

                    if (method.GetParameters().Length != 0)
                    {
                        throw new InvalidOperationException(
                            $"Runtime initializer {type.FullName}.{method.Name} must be parameterless.");
                    }

                    try
                    {
                        method.Invoke(null, null);
                    }
                    catch (TargetInvocationException exception)
                    {
                        throw new InvalidOperationException(
                            $"Runtime initializer {type.FullName}.{method.Name} failed.",
                            exception.InnerException ?? exception);
                    }

                    initializerCount++;
                }
            }

            if (initializerCount == 0 && requireInitializers)
            {
                throw new InvalidOperationException(
                    $"No NetcodePatcher runtime initializers were found in {assembly.GetName().Name}. Build and deploy the Release-patched assembly.");
            }

            Initialized.Add(assembly);
            log?.LogInfo($"Initialized {initializerCount} NetcodePatcher runtime initializer(s) in {assembly.GetName().Name}.");
        }
    }
}
