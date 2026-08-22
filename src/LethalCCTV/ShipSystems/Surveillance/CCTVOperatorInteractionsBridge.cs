using System;
using System.IO;
using System.Reflection;
using GameNetcodeStuff;
using UnityEngine;
using Y4NGZCompany.Bootstrap;

namespace Y4NGZCompany.ShipSystems.Surveillance
{
    /// <summary>
    /// Reflection-only consumer of the optional Y4NGZInteractions live-body API.
    /// The CCTV assembly remains loadable when Interactions is absent; callers
    /// fall back to the existing direct-controller session in that case.
    /// </summary>
    internal static class CCTVOperatorInteractionsBridge
    {
        internal const float EnterClipLengthSeconds = 33f / 30f;
        internal const float EnterPressContactSeconds = 11f / 30f;
        internal const float ExitClipLengthSeconds = 0.87f;

        private const string PackId = "y4ngz.cctv.operator";
        private const string WorldInteractionId = "y4ngz.cctv.operator";
        private const string WorldManifestFileName = "y4ngz-cctv-operator.manifest.json";
        private const string WorldBundleFileName = "y4ngz-cctv-playeranimations.lethalbundle";
        private const string WorldBundleInternalName = "y4ngzcctvplayeranimations";
        private const string WorldControllerName = "Y4NGZ_CCTV_PlayerMetarig";
        private const string ViewmodelInteractionId = "y4ngz.cctv.operator.viewmodel";
        private const string ViewmodelManifestFileName = "y4ngz-cctv-operator-viewmodel.manifest.json";
        private const string ViewmodelBundleFileName = "y4ngz-cctv-viewmodel.animationbundle";
        private const string ViewmodelBundleInternalName = "y4ngzcctvviewmodel";
        private const string ViewmodelPrefabName = "Y4NGZ_CCTV_LocalViewmodel";
        private const string ViewmodelControllerName = "Y4NGZ_CCTV_LocalViewmodel";
        private const float RegistrationRetrySeconds = 5f;

        private static readonly BindingFlags ApiFlags = BindingFlags.Public | BindingFlags.Static;

        private static bool _typesResolved;
        private static bool _packRegistered;
        private static bool _resolutionFailureLogged;
        private static bool _packFailureLogged;
        private static bool _transientRegistrationLogged;
        private static float _nextRegistrationRetryAt;

        private static Type _apiType;
        private static Type _packDefinitionType;
        private static Type _interactionDefinitionType;
        private static Type _presentationKindType;
        private static Type _requestType;
        private static Type _handleType;
        private static Type _stopReasonType;
        private static MethodInfo _tryRegisterInteractionPack;
        private static MethodInfo _tryStartInteraction;
        private static MethodInfo _tryBeginInteractionExit;
        private static MethodInfo _tryStopInteraction;
        private static MethodInfo _isInteractionActive;
        private static MethodInfo _trySetInteractionBool;
        private static MethodInfo _trySetInteractionInt;
        private static MethodInfo _tryFireInteractionTrigger;

        internal static bool ConfigEnabled =>
            SurveillanceBootstrap.Config?.UseInteractionsApiOperatorSession == null ||
            SurveillanceBootstrap.Config.UseInteractionsApiOperatorSession.Value;

        internal static void Initialize()
        {
            if (ConfigEnabled)
                TryRegisterPack(forceRetry: true, out _);
        }

        internal static void Tick()
        {
            if (ConfigEnabled && !_packRegistered)
                TryRegisterPack(forceRetry: false, out _);
        }

        internal static void Shutdown()
        {
            _typesResolved = false;
            _packRegistered = false;
            _resolutionFailureLogged = false;
            _packFailureLogged = false;
            _transientRegistrationLogged = false;
            _nextRegistrationRetryAt = 0f;
            _apiType = null;
            _packDefinitionType = null;
            _interactionDefinitionType = null;
            _presentationKindType = null;
            _requestType = null;
            _handleType = null;
            _stopReasonType = null;
            _tryRegisterInteractionPack = null;
            _tryStartInteraction = null;
            _tryBeginInteractionExit = null;
            _tryStopInteraction = null;
            _isInteractionActive = null;
            _trySetInteractionBool = null;
            _trySetInteractionInt = null;
            _tryFireInteractionTrigger = null;
        }

        internal static bool TryStart(
            PlayerControllerB player,
            bool useDedicatedLocalViewmodel,
            out object handle,
            out string reason)
        {
            handle = null;
            reason = string.Empty;

            if (!ConfigEnabled)
            {
                reason = "kill_switch_disabled";
                return false;
            }
            if (player == null)
            {
                reason = "player_missing";
                return false;
            }
            if (!TryRegisterPack(forceRetry: true, out reason))
                return false;

            try
            {
                object request = Activator.CreateInstance(_requestType);
                SetProperty(request, "Player", player);
                SetProperty(request, "PackId", PackId);
                SetProperty(
                    request,
                    "InteractionId",
                    useDedicatedLocalViewmodel ? ViewmodelInteractionId : WorldInteractionId);

                object[] args = { request, null, null };
                bool started = (bool)_tryStartInteraction.Invoke(null, args);
                handle = args[1];
                reason = args[2] as string ?? string.Empty;
                if (!started || handle == null)
                {
                    handle = null;
                    if (string.IsNullOrWhiteSpace(reason))
                        reason = "interaction_start_rejected";
                    return false;
                }

                if (!TrySetBool(handle, Y4NGZPlayerAnimationBridge.SeatedBool, true))
                {
                    TryStop(handle, "Interrupted");
                    handle = null;
                    reason = "seated_parameter_rejected";
                    return false;
                }

                return true;
            }
            catch (Exception e)
            {
                reason = "interaction_start_exception:" + Unwrap(e);
                handle = null;
                return false;
            }
        }

        internal static bool TryBeginExit(object handle, out string reason)
        {
            reason = string.Empty;
            if (handle == null || !_typesResolved || _tryBeginInteractionExit == null)
            {
                reason = "interaction_exit_api_unavailable";
                return false;
            }

            try
            {
                object[] args = { handle, null };
                bool began = (bool)_tryBeginInteractionExit.Invoke(null, args);
                reason = args[1] as string ?? string.Empty;
                return began;
            }
            catch (Exception e)
            {
                reason = "interaction_exit_exception:" + Unwrap(e);
                return false;
            }
        }

        internal static bool TryStop(object handle, string stopReasonName)
        {
            if (handle == null || !_typesResolved || _tryStopInteraction == null)
                return false;

            try
            {
                object stopReason = Enum.Parse(
                    _stopReasonType,
                    string.IsNullOrWhiteSpace(stopReasonName) ? "Interrupted" : stopReasonName);
                return (bool)_tryStopInteraction.Invoke(null, new[] { handle, stopReason });
            }
            catch (Exception e)
            {
                SurveillanceBootstrap.Log?.LogWarning(
                    $"[LethalCCTV][ApiPort] stop_failed handle={FormatHandle(handle)} reason='{Unwrap(e)}'.");
                return false;
            }
        }

        internal static bool IsActive(object handle)
        {
            if (handle == null || !_typesResolved || _isInteractionActive == null)
                return false;

            try
            {
                return (bool)_isInteractionActive.Invoke(null, new[] { handle });
            }
            catch (Exception e)
            {
                SurveillanceBootstrap.Log?.LogWarning(
                    $"[LethalCCTV][ApiPort] active_check_failed handle={FormatHandle(handle)} reason='{Unwrap(e)}'.");
                return false;
            }
        }

        internal static bool TrySetBool(object handle, string parameterName, bool value)
        {
            return InvokeParameterMethod(
                _trySetInteractionBool,
                handle,
                parameterName,
                value);
        }

        internal static bool TrySetInt(object handle, string parameterName, int value)
        {
            return InvokeParameterMethod(
                _trySetInteractionInt,
                handle,
                parameterName,
                value);
        }

        internal static bool TryFireTrigger(object handle, string parameterName)
        {
            if (handle == null || string.IsNullOrWhiteSpace(parameterName) ||
                !_typesResolved || _tryFireInteractionTrigger == null)
            {
                return false;
            }

            try
            {
                return (bool)_tryFireInteractionTrigger.Invoke(
                    null,
                    new object[] { handle, parameterName });
            }
            catch
            {
                return false;
            }
        }

        internal static string FormatHandle(object handle)
        {
            return handle != null ? handle.ToString() : "<null>";
        }

        private static bool TryRegisterPack(bool forceRetry, out string reason)
        {
            reason = string.Empty;
            if (_packRegistered)
                return true;
            if (!ConfigEnabled)
            {
                reason = "kill_switch_disabled";
                return false;
            }
            if (!forceRetry && Time.realtimeSinceStartup < _nextRegistrationRetryAt)
            {
                reason = "registration_retry_throttled";
                return false;
            }
            if (!TryResolveApi(out reason))
            {
                ScheduleRegistrationRetry();
                return false;
            }

            string assetRootPath = GetPluginDirectory();
            string worldManifestPath = Path.Combine(assetRootPath, WorldManifestFileName);
            string worldBundlePath = Path.Combine(assetRootPath, WorldBundleFileName);
            string viewmodelManifestPath = Path.Combine(assetRootPath, ViewmodelManifestFileName);
            string viewmodelBundlePath = Path.Combine(assetRootPath, ViewmodelBundleFileName);
            string[] requiredFiles =
            {
                worldManifestPath,
                worldBundlePath,
                viewmodelManifestPath,
                viewmodelBundlePath,
            };
            for (int i = 0; i < requiredFiles.Length; i++)
            {
                if (!File.Exists(requiredFiles[i]))
                {
                    reason = "pack_asset_missing:" + requiredFiles[i];
                    LogPackFailureOnce(reason);
                    ScheduleRegistrationRetry();
                    return false;
                }
            }

            try
            {
                string worldManifestJson = File.ReadAllText(worldManifestPath);
                string viewmodelManifestJson = File.ReadAllText(viewmodelManifestPath);
                CctvOperatorManifest worldManifest =
                    JsonUtility.FromJson<CctvOperatorManifest>(worldManifestJson);
                CctvOperatorManifest viewmodelManifest =
                    JsonUtility.FromJson<CctvOperatorManifest>(viewmodelManifestJson);
                if (worldManifest == null ||
                    !string.Equals(worldManifest.interactionId, WorldInteractionId, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(worldManifest.bundleInternalName, WorldBundleInternalName, StringComparison.OrdinalIgnoreCase) ||
                    worldManifest.body == null || !worldManifest.body.enabled ||
                    !string.Equals(worldManifest.body.bundleFileName, WorldBundleFileName, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(worldManifest.body.controllerAssetName, WorldControllerName, StringComparison.Ordinal))
                {
                    reason = "manifest_contract_mismatch:" + worldManifestPath;
                    LogPackFailureOnce(reason);
                    ScheduleRegistrationRetry();
                    return false;
                }
                if (viewmodelManifest == null ||
                    !string.Equals(viewmodelManifest.interactionId, ViewmodelInteractionId, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(viewmodelManifest.bundleInternalName, ViewmodelBundleInternalName, StringComparison.OrdinalIgnoreCase) ||
                    viewmodelManifest.localViewmodel == null ||
                    !string.Equals(viewmodelManifest.localViewmodel.bundleFileName, ViewmodelBundleFileName, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(viewmodelManifest.localViewmodel.prefabAssetName, ViewmodelPrefabName, StringComparison.Ordinal) ||
                    !string.Equals(viewmodelManifest.localViewmodel.controllerAssetName, ViewmodelControllerName, StringComparison.Ordinal))
                {
                    reason = "manifest_contract_mismatch:" + viewmodelManifestPath;
                    LogPackFailureOnce(reason);
                    ScheduleRegistrationRetry();
                    return false;
                }

                object worldInteraction = CreateInteractionDefinition(
                    WorldInteractionId,
                    "BodyWorld",
                    worldManifestJson);
                object viewmodelInteraction = CreateInteractionDefinition(
                    ViewmodelInteractionId,
                    "DedicatedLocalViewmodel",
                    viewmodelManifestJson);

                Array interactions = Array.CreateInstance(_interactionDefinitionType, 2);
                interactions.SetValue(worldInteraction, 0);
                interactions.SetValue(viewmodelInteraction, 1);

                object pack = Activator.CreateInstance(_packDefinitionType);
                SetProperty(pack, "PackId", PackId);
                SetProperty(pack, "Version", SurveillancePluginInfo.PLUGIN_VERSION);
                SetProperty(pack, "AssetRootPath", assetRootPath);
                SetProperty(pack, "Interactions", interactions);

                object[] args = { pack, null };
                bool registered = (bool)_tryRegisterInteractionPack.Invoke(null, args);
                reason = args[1] as string ?? string.Empty;
                if (!registered && string.Equals(reason, "pack_already_registered", StringComparison.OrdinalIgnoreCase))
                    registered = true;

                if (!registered)
                {
                    if (reason.IndexOf("not_initialized", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _nextRegistrationRetryAt = Time.realtimeSinceStartup + RegistrationRetrySeconds;
                        if (!_transientRegistrationLogged)
                        {
                            _transientRegistrationLogged = true;
                            SurveillanceBootstrap.Log?.LogInfo(
                                "[LethalCCTV][ApiPort] pack_registration_deferred reason='" + reason +
                                "'; retrying after Interactions initializes.");
                        }
                        return false;
                    }

                    LogPackFailureOnce("registration_failed:" + reason);
                    ScheduleRegistrationRetry();
                    return false;
                }

                _packRegistered = true;
                SurveillanceBootstrap.Log?.LogInfo(
                    $"[LethalCCTV][ApiPort] pack_registered pack='{PackId}' " +
                    $"worldBundle='{worldBundlePath}' worldController='{WorldControllerName}' " +
                    $"viewmodelBundle='{viewmodelBundlePath}' viewmodelPrefab='{ViewmodelPrefabName}'.");
                return true;
            }
            catch (Exception e)
            {
                reason = "registration_exception:" + Unwrap(e);
                LogPackFailureOnce(reason);
                ScheduleRegistrationRetry();
                return false;
            }
        }

        private static object CreateInteractionDefinition(
            string interactionId,
            string presentationKind,
            string manifestJson)
        {
            object interaction = Activator.CreateInstance(_interactionDefinitionType);
            SetProperty(interaction, "InteractionId", interactionId);
            SetProperty(
                interaction,
                "PresentationKind",
                Enum.Parse(_presentationKindType, presentationKind));
            SetProperty(interaction, "ManifestJson", manifestJson);
            return interaction;
        }

        private static bool TryResolveApi(out string reason)
        {
            reason = string.Empty;
            if (_typesResolved)
                return true;

            try
            {
                _apiType = FindType("Y4NGZInteractions.InteractionAnimationApi.LCInteractionAnimationAPI");
                _packDefinitionType = FindType("Y4NGZInteractions.InteractionAnimationApi.InteractionAnimationPackDefinition");
                _interactionDefinitionType = FindType("Y4NGZInteractions.InteractionAnimationApi.InteractionAnimationDefinition");
                _presentationKindType = FindType("Y4NGZInteractions.InteractionAnimationApi.InteractionAnimationPresentationKind");
                _requestType = FindType("Y4NGZInteractions.InteractionAnimationApi.InteractionAnimationRequest");
                _handleType = FindType("Y4NGZInteractions.InteractionAnimationApi.InteractionAnimationHandle");
                _stopReasonType = FindType("Y4NGZInteractions.InteractionAnimationApi.InteractionAnimationStopReason");

                if (_apiType == null || _packDefinitionType == null ||
                    _interactionDefinitionType == null || _presentationKindType == null ||
                    _requestType == null || _handleType == null || _stopReasonType == null)
                {
                    reason = "required_api_types_missing";
                    LogResolutionFailureOnce(reason);
                    return false;
                }

                _tryRegisterInteractionPack = _apiType.GetMethod(
                    "TryRegisterInteractionPack", ApiFlags, null,
                    new[] { _packDefinitionType, typeof(string).MakeByRefType() }, null);
                _tryStartInteraction = _apiType.GetMethod(
                    "TryStartInteraction", ApiFlags, null,
                    new[] { _requestType, _handleType.MakeByRefType(), typeof(string).MakeByRefType() }, null);
                _tryBeginInteractionExit = _apiType.GetMethod(
                    "TryBeginInteractionExit", ApiFlags, null,
                    new[] { _handleType, typeof(string).MakeByRefType() }, null);
                _tryStopInteraction = _apiType.GetMethod(
                    "TryStopInteraction", ApiFlags, null,
                    new[] { _handleType, _stopReasonType }, null);
                _isInteractionActive = _apiType.GetMethod(
                    "IsInteractionActive", ApiFlags, null,
                    new[] { _handleType }, null);
                _trySetInteractionBool = _apiType.GetMethod(
                    "TrySetInteractionBool", ApiFlags, null,
                    new[] { _handleType, typeof(string), typeof(bool) }, null);
                _trySetInteractionInt = _apiType.GetMethod(
                    "TrySetInteractionInt", ApiFlags, null,
                    new[] { _handleType, typeof(string), typeof(int) }, null);
                _tryFireInteractionTrigger = _apiType.GetMethod(
                    "TryFireInteractionTrigger", ApiFlags, null,
                    new[] { _handleType, typeof(string) }, null);

                if (_tryRegisterInteractionPack == null || _tryStartInteraction == null ||
                    _tryBeginInteractionExit == null || _tryStopInteraction == null ||
                    _isInteractionActive == null || _trySetInteractionBool == null ||
                    _trySetInteractionInt == null || _tryFireInteractionTrigger == null)
                {
                    reason = "required_api_methods_missing";
                    LogResolutionFailureOnce(reason);
                    return false;
                }

                _typesResolved = true;
                return true;
            }
            catch (Exception e)
            {
                reason = "api_resolution_exception:" + Unwrap(e);
                LogResolutionFailureOnce(reason);
                return false;
            }
        }

        private static bool InvokeParameterMethod(
            MethodInfo method,
            object handle,
            string parameterName,
            object value)
        {
            if (handle == null || string.IsNullOrWhiteSpace(parameterName) ||
                !_typesResolved || method == null)
            {
                return false;
            }

            try
            {
                return (bool)method.Invoke(null, new[] { handle, parameterName, value });
            }
            catch
            {
                return false;
            }
        }

        private static void ScheduleRegistrationRetry()
        {
            _nextRegistrationRetryAt = Time.realtimeSinceStartup + RegistrationRetrySeconds;
        }

        private static Type FindType(string fullName)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(fullName, throwOnError: false);
                if (type != null)
                    return type;
            }
            return null;
        }

        private static void SetProperty(object target, string propertyName, object value)
        {
            PropertyInfo property = target?.GetType().GetProperty(
                propertyName,
                BindingFlags.Instance | BindingFlags.Public);
            if (property == null || !property.CanWrite)
                throw new MissingMemberException(target?.GetType().FullName, propertyName);
            property.SetValue(target, value, null);
        }

        private static string GetPluginDirectory()
        {
            string directory = Path.GetDirectoryName(
                typeof(CCTVOperatorInteractionsBridge).Assembly.Location);
            return string.IsNullOrWhiteSpace(directory)
                ? AppDomain.CurrentDomain.BaseDirectory
                : directory;
        }

        private static string Unwrap(Exception e)
        {
            Exception inner = e is TargetInvocationException && e.InnerException != null
                ? e.InnerException
                : e;
            return inner.GetType().Name + ": " + inner.Message;
        }

        private static void LogResolutionFailureOnce(string reason)
        {
            if (_resolutionFailureLogged)
                return;
            _resolutionFailureLogged = true;
            SurveillanceBootstrap.Log?.LogWarning(
                $"[LethalCCTV][ApiPort] api_unavailable reason='{reason}'.");
        }

        private static void LogPackFailureOnce(string reason)
        {
            if (_packFailureLogged)
                return;
            _packFailureLogged = true;
            SurveillanceBootstrap.Log?.LogWarning(
                $"[LethalCCTV][ApiPort] pack_unavailable reason='{reason}'.");
        }

        [Serializable]
        private sealed class CctvOperatorManifest
        {
            public string interactionId = string.Empty;
            public string bundleInternalName = string.Empty;
            public CctvLocalViewmodelManifest localViewmodel = new CctvLocalViewmodelManifest();
            public CctvBodyManifest body = new CctvBodyManifest();
        }

        [Serializable]
        private sealed class CctvLocalViewmodelManifest
        {
            public string bundleFileName = string.Empty;
            public string prefabAssetName = string.Empty;
            public string controllerAssetName = string.Empty;
        }

        [Serializable]
        private sealed class CctvBodyManifest
        {
            public bool enabled = false;
            public string bundleFileName = string.Empty;
            public string controllerAssetName = string.Empty;
        }
    }
}
