using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using Y4NGZCore.Diagnostics;

namespace Y4NGZCore.Interop
{
    /// <summary>
    /// What every consumer of the optional Y4NGZInteractions mod needs before it registers a pack:
    /// the API types, its pack files on disk, a callback when an Interactions assembly loads, and
    /// Interactions' own manifest parser. Everything goes through reflection; Core has no compile
    /// reference to Interactions. The consumer keeps its method lookups, registration, retry policy
    /// and log lines.
    /// </summary>
    internal static class InteractionsBridge
    {
        /// <summary>The <see cref="TryResolveApiTypes"/> reason when no Interactions assembly is loaded.</summary>
        internal const string NotLoadedReason = "interactions_not_loaded";

        private const string AssemblyNameFragment = "Y4NGZInteractions";
        private const string ApiNamespace = "Y4NGZInteractions.InteractionAnimationApi.";
        private const string ManifestTypeName = ApiNamespace + "Authoring.InteractionAnimationManifest";

        private static readonly object HookGate = new object();
        private static readonly List<Action> LoadCallbacks = new List<Action>();

        /// <summary>The Interactions API types a consumer reflects over; none is null.</summary>
        internal sealed class ApiTypes
        {
            internal Type Api;
            internal Type PackDefinition;
            internal Type InteractionDefinition;
            internal Type PresentationKind;
            internal Type Request;
            internal Type Handle;
            internal Type StopReason;
        }

        /// <summary>
        /// The manifest fields a consumer checks before it registers. A section is null only when
        /// the manifest sets it to null; an omitted section holds Interactions' empty defaults.
        /// </summary>
        internal sealed class ManifestFields
        {
            internal string InteractionId;
            internal string BundleInternalName;
            internal BodyFields Body;
            internal LocalViewmodelFields LocalViewmodel;

            internal sealed class BodyFields
            {
                internal bool Enabled;
                internal string BundleFileName;
                internal string ControllerAssetName;
            }

            internal sealed class LocalViewmodelFields
            {
                internal string BundleFileName;
                internal string PrefabAssetName;
                internal string ControllerAssetName;
            }
        }

        /// <summary>
        /// Finds the seven Interactions API types. With no Interactions assembly loaded this returns
        /// false with <see cref="NotLoadedReason"/>, never throws, and writes
        /// <paramref name="notLoadedLine"/> at Info through <paramref name="log"/> once per session
        /// for <paramref name="notLoadedLogKey"/>. A loaded Interactions that lacks one of the types
        /// returns false with <c>required_api_types_missing</c> and logs nothing: the caller reports it.
        /// </summary>
        internal static bool TryResolveApiTypes(
            ManualLogSource log,
            string notLoadedLogKey,
            string notLoadedLine,
            out ApiTypes types,
            out string reason)
        {
            types = new ApiTypes
            {
                Api = TypeLookup.Find(ApiNamespace + "LCInteractionAnimationAPI"),
                PackDefinition = TypeLookup.Find(ApiNamespace + "InteractionAnimationPackDefinition"),
                InteractionDefinition = TypeLookup.Find(ApiNamespace + "InteractionAnimationDefinition"),
                PresentationKind = TypeLookup.Find(ApiNamespace + "InteractionAnimationPresentationKind"),
                Request = TypeLookup.Find(ApiNamespace + "InteractionAnimationRequest"),
                Handle = TypeLookup.Find(ApiNamespace + "InteractionAnimationHandle"),
                StopReason = TypeLookup.Find(ApiNamespace + "InteractionAnimationStopReason"),
            };
            if (types.Api != null && types.PackDefinition != null &&
                types.InteractionDefinition != null && types.PresentationKind != null &&
                types.Request != null && types.Handle != null && types.StopReason != null)
            {
                reason = string.Empty;
                return true;
            }

            types = null;
            if (IsInteractionsAssemblyLoaded())
            {
                reason = "required_api_types_missing";
                return false;
            }

            reason = NotLoadedReason;
            if (LogGate.Once(notLoadedLogKey, LogScope.Session))
                log?.LogInfo(notLoadedLine);
            return false;
        }

        /// <summary>
        /// The path of <paramref name="fileName"/> in the first of <paramref name="folders"/> that
        /// holds it. The folders are read in order and only up to that one; a blank folder is
        /// skipped. When no folder holds the file, the path in the first non-blank folder, so the
        /// caller can name where the file belongs; null when every folder is blank.
        /// </summary>
        internal static string ResolvePackageFile(IEnumerable<string> folders, string fileName)
        {
            string firstPath = null;
            foreach (string folder in folders)
            {
                if (string.IsNullOrWhiteSpace(folder))
                    continue;

                string path = Path.Combine(folder, fileName);
                if (File.Exists(path))
                    return path;

                firstPath ??= path;
            }

            return firstPath;
        }

        /// <summary>
        /// Runs <paramref name="callback"/>, on the loading thread, each time an assembly whose simple
        /// name contains "Y4NGZInteractions" loads. AppDomain.AssemblyLoad is subscribed once; adding
        /// the same callback again keeps one copy. A callback must not throw.
        /// </summary>
        internal static void RunWhenInteractionsLoads(Action callback)
        {
            if (callback == null)
                return;

            lock (HookGate)
            {
                if (LoadCallbacks.Contains(callback))
                    return;
                if (LoadCallbacks.Count == 0)
                    AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
                LoadCallbacks.Add(callback);
            }
        }

        /// <summary>
        /// Parses <paramref name="json"/> with Interactions' strict manifest parser
        /// (<c>InteractionAnimationManifest.TryParse</c>) and copies the <see cref="ManifestFields"/>.
        /// False with Interactions' first error code when it rejects the manifest,
        /// <c>manifest_parser_missing</c> when no loaded Interactions has that parser, or
        /// <c>manifest_field_missing:&lt;type&gt;.&lt;field&gt;</c> when its manifest lacks a field.
        /// An exception thrown inside Interactions while parsing, or while reading the parsed
        /// manifest, is reported as <c>manifest_read_exception:&lt;exception type&gt;: &lt;message&gt;</c>,
        /// so the caller sees a failed read rather than an exception.
        /// </summary>
        internal static bool TryReadManifest(string json, out ManifestFields manifest, out string reason)
        {
            manifest = null;
            Type manifestType = TypeLookup.Find(ManifestTypeName);
            MethodInfo tryParse = manifestType?.GetMethod(
                "TryParse",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[] { typeof(string), manifestType.MakeByRefType(), typeof(string).MakeByRefType() },
                null);
            if (tryParse == null)
            {
                reason = "manifest_parser_missing";
                return false;
            }

            object[] args = { json, null, null };
            try
            {
                if (!(bool)tryParse.Invoke(null, args))
                {
                    reason = args[2] as string ?? string.Empty;
                    return false;
                }

                object parsed = args[1];
                string missing = null;
                object body = ReadField(parsed, "body", ref missing);
                object viewmodel = ReadField(parsed, "localViewmodel", ref missing);
                var fields = new ManifestFields
                {
                    InteractionId = ReadField(parsed, "interactionId", ref missing) as string,
                    BundleInternalName = ReadField(parsed, "bundleInternalName", ref missing) as string,
                    Body = body == null ? null : new ManifestFields.BodyFields
                    {
                        Enabled = ReadField(body, "enabled", ref missing) is true,
                        BundleFileName = ReadField(body, "bundleFileName", ref missing) as string,
                        ControllerAssetName = ReadField(body, "controllerAssetName", ref missing) as string,
                    },
                    LocalViewmodel = viewmodel == null ? null : new ManifestFields.LocalViewmodelFields
                    {
                        BundleFileName = ReadField(viewmodel, "bundleFileName", ref missing) as string,
                        PrefabAssetName = ReadField(viewmodel, "prefabAssetName", ref missing) as string,
                        ControllerAssetName = ReadField(viewmodel, "controllerAssetName", ref missing) as string,
                    },
                };
                if (missing != null)
                {
                    reason = "manifest_field_missing:" + missing;
                    return false;
                }

                manifest = fields;
                reason = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                Exception cause = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                manifest = null;
                reason = "manifest_read_exception:" + cause.GetType().Name + ": " + cause.Message;
                return false;
            }
        }

        private static object ReadField(object owner, string fieldName, ref string missing)
        {
            Type ownerType = owner.GetType();
            FieldInfo field = ownerType.GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
            if (field != null)
                return field.GetValue(owner);

            missing ??= ownerType.Name + "." + fieldName;
            return null;
        }

        private static bool IsInteractionsAssemblyLoaded()
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                if (IsInteractionsAssembly(assemblies[i]))
                    return true;
            }

            return false;
        }

        private static bool IsInteractionsAssembly(Assembly assembly)
        {
            string name = assembly?.GetName()?.Name;
            return name != null && name.IndexOf(AssemblyNameFragment, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void OnAssemblyLoad(object sender, AssemblyLoadEventArgs args)
        {
            if (!IsInteractionsAssembly(args?.LoadedAssembly))
                return;

            Action[] callbacks;
            lock (HookGate)
                callbacks = LoadCallbacks.ToArray();
            for (int i = 0; i < callbacks.Length; i++)
                callbacks[i]();
        }
    }
}
