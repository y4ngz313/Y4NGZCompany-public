using System;
using System.Collections.Generic;
using System.Reflection;

namespace Y4NGZCore.Interop
{
    /// <summary>
    /// Finds a type by full name for code that reaches another mod by reflection. A hit is cached
    /// by name; a miss is not, so a type from an assembly that loads later is found on the next
    /// call. Thread-safe.
    /// </summary>
    internal static class TypeLookup
    {
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Type> Found = new Dictionary<string, Type>(StringComparer.Ordinal);

        /// <summary>
        /// The type named <paramref name="fullName"/>, or null for a blank name or no match. Tries
        /// <see cref="Type.GetType(string, bool)"/> first, then every loaded assembly in AppDomain
        /// order.
        /// </summary>
        internal static Type Find(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName))
                return null;

            lock (Gate)
            {
                if (Found.TryGetValue(fullName, out Type cached))
                    return cached;
            }

            Type type = Type.GetType(fullName, throwOnError: false) ?? FindInLoadedAssemblies(fullName);
            if (type != null)
            {
                lock (Gate)
                    Found[fullName] = type;
            }

            return type;
        }

        private static Type FindInLoadedAssemblies(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    Type type = assemblies[i].GetType(fullName, throwOnError: false);
                    if (type != null)
                        return type;
                }
                catch
                {
                    // An assembly that cannot list its types does not hold this one; the next may.
                }
            }

            return null;
        }
    }
}
