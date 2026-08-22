using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

using Y4NGZCompany.Bootstrap;
namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal sealed class BlacksiteSmartPathingBridge : IDisposable
    {
        private const int AllowedLinks = 1 | 2 | 4 | 8;
        private const float RecreateTaskDistance = 4f;
        private const float MinTaskRestartInterval = 0.45f;

        private static readonly HashSet<string> LoggedMissingAdapters =
            new HashSet<string>();
        private static bool _resolved;
        private static bool _available;
        private static bool _loggedAvailable;
        private static Type _taskType;
        private static Type _flagsType;
        private static Type _destinationType;
        private static MethodInfo _registerSmartAgent;
        private static MethodInfo _getPathOrigin;
        private static MethodInfo _startPathTask;
        private static MethodInfo _isResultReady;
        private static MethodInfo _getResult;
        private static MethodInfo _disposeTask;
        private static PropertyInfo _destinationKind;
        private static PropertyInfo _destinationPosition;
        private static PropertyInfo _destinationEntranceTeleport;
        private static PropertyInfo _destinationElevatorFloor;
        private static PropertyInfo _destinationInternalTeleport;
        private static MethodInfo _destinationCanActivate;
        private static PropertyInfo _internalTeleportDestination;

        private object _task;
        private Vector3 _lastRequestedDestination;
        private bool _hasRequestedDestination;
        private float _nextTaskStartAllowedAt;

        internal static bool IsAvailable
        {
            get
            {
                EnsureResolved();
                return _available;
            }
        }

        internal static void TryRegisterSmartAgent(NavMeshAgent agent)
        {
            if (agent == null || !IsAvailable || _registerSmartAgent == null)
                return;

            try
            {
                _registerSmartAgent.Invoke(null, new object[] { agent });
            }
            catch (Exception e)
            {
                LogMissingAdapterOnce(
                    "RegisterSmartAgent invocation",
                    $"Smart path agent registration disabled: {e.Message}");
            }
        }

        internal bool TryGetNextStep(
            NavMeshAgent agent,
            Vector3 finalDestination,
            out BlacksiteSmartPathStep step)
        {
            step = default;
            if (!IsAvailable
                || agent == null
                || !agent.enabled
                || !agent.isOnNavMesh)
            {
                return false;
            }

            try
            {
                bool destinationChanged = _hasRequestedDestination
                    && Vector3.Distance(
                        _lastRequestedDestination,
                        finalDestination) > RecreateTaskDistance;
                if (_task == null || !_hasRequestedDestination || destinationChanged)
                {
                    Restart(agent, finalDestination, forceNew: destinationChanged);
                    return false;
                }

                if (!(_isResultReady.Invoke(_task, new object[] { 0 }) is bool ready)
                    || !ready)
                {
                    return false;
                }

                object nullableResult = _getResult.Invoke(_task, new object[] { 0 });
                object destination = UnwrapNullable(nullableResult);
                if (destination == null)
                {
                    Restart(agent, finalDestination);
                    return false;
                }

                int kind = Convert.ToInt32(_destinationKind.GetValue(destination));
                Vector3 position = (Vector3)_destinationPosition.GetValue(destination);
                bool canActivate = CanActivate(destination, agent.transform.position);
                switch (kind)
                {
                    case 1:
                        if (_destinationInternalTeleport == null
                            || _internalTeleportDestination == null)
                        {
                            LogMissingAdapterOnce(
                                "internal teleport",
                                "PathfindingLib internal-teleport adapter unavailable; using its authored link position only.");
                            step = BlacksiteSmartPathStep.PositionStep(position);
                            return true;
                        }

                        object internalTeleport =
                            _destinationInternalTeleport.GetValue(destination);
                        Transform internalDestination = internalTeleport != null
                            ? _internalTeleportDestination.GetValue(internalTeleport) as Transform
                            : null;
                        if (internalDestination == null)
                        {
                            step = BlacksiteSmartPathStep.PositionStep(position);
                            return true;
                        }
                        step = BlacksiteSmartPathStep.InternalTeleportStep(
                            position,
                            internalDestination,
                            canActivate);
                        return true;

                    case 2:
                        if (_destinationEntranceTeleport == null)
                        {
                            LogMissingAdapterOnce(
                                "entrance",
                                "PathfindingLib entrance adapter unavailable; using its authored link position only.");
                            step = BlacksiteSmartPathStep.PositionStep(position);
                            return true;
                        }
                        EntranceTeleport entrance =
                            _destinationEntranceTeleport.GetValue(destination)
                                as EntranceTeleport;
                        if (entrance == null)
                        {
                            step = BlacksiteSmartPathStep.PositionStep(position);
                            return true;
                        }
                        step = BlacksiteSmartPathStep.EntranceStep(
                            position,
                            entrance,
                            canActivate);
                        return true;

                    case 3:
                        if (_destinationElevatorFloor == null)
                        {
                            LogMissingAdapterOnce(
                                "elevator",
                                "PathfindingLib elevator adapter unavailable; using its authored link position only.");
                            step = BlacksiteSmartPathStep.PositionStep(position);
                            return true;
                        }
                        object elevatorFloor =
                            _destinationElevatorFloor.GetValue(destination);
                        if (elevatorFloor == null)
                        {
                            step = BlacksiteSmartPathStep.PositionStep(position);
                            return true;
                        }
                        step = BlacksiteSmartPathStep.ElevatorStep(
                            position,
                            elevatorFloor,
                            canActivate);
                        return true;

                    default:
                        step = BlacksiteSmartPathStep.PositionStep(position);
                        return true;
                }
            }
            catch (Exception e)
            {
                ContractsBootstrap.Log?.LogDebug(
                    $"[MoonContracts.Blacksite] Smart path step resolution skipped: {e.Message}");
                Restart(agent, finalDestination);
                return false;
            }
        }

        internal void Restart(NavMeshAgent agent, Vector3 finalDestination)
        {
            Restart(agent, finalDestination, forceNew: false);
        }

        // #312 P3.12: mirrors BundySmartPathingBridge's MinTaskRestartInterval. Every watchdog action,
        // task completion, interrupt and >4m goal move calls this, so an unthrottled restart threw the
        // task away before PathfindingLib could ever produce a result -- during a firefight, where the
        // combat interrupt used to fire every think, the soldier had no smart path at all. A material
        // destination change still forces a new task; everything else waits out the interval.
        internal void Restart(NavMeshAgent agent, Vector3 finalDestination, bool forceNew)
        {
            if (!IsAvailable
                || agent == null
                || !agent.enabled
                || !agent.isOnNavMesh)
            {
                return;
            }

            if (!forceNew && Time.time < _nextTaskStartAllowedAt)
                return;

            DisposeTask();
            try
            {
                _task = Activator.CreateInstance(_taskType);
                Vector3 origin = agent.transform.position;
                if (_getPathOrigin != null)
                {
                    try
                    {
                        origin = (Vector3)_getPathOrigin.Invoke(
                            null,
                            new object[] { agent });
                    }
                    catch
                    {
                        origin = agent.transform.position;
                    }
                }

                object flags = Enum.ToObject(_flagsType, AllowedLinks);
                _startPathTask.Invoke(
                    _task,
                    new[] { (object)agent, origin, finalDestination, flags });
                _lastRequestedDestination = finalDestination;
                _hasRequestedDestination = true;
                _nextTaskStartAllowedAt = Time.time + MinTaskRestartInterval;
            }
            catch (Exception e)
            {
                DisposeTask();
                ContractsBootstrap.Log?.LogDebug(
                    $"[MoonContracts.Blacksite] Smart path task restart skipped: {e.Message}");
            }
        }

        public void Dispose()
        {
            DisposeTask();
            _lastRequestedDestination = Vector3.zero;
            _hasRequestedDestination = false;
            _nextTaskStartAllowedAt = 0f;
        }

        private void DisposeTask()
        {
            if (_task == null)
                return;
            try
            {
                _disposeTask?.Invoke(_task, Array.Empty<object>());
            }
            catch
            {
                // PathfindingLib also has a disposer fallback.
            }
            _task = null;
        }

        private static bool CanActivate(object destination, Vector3 actorPosition)
        {
            // #312 P3.13: fail open, matching BundySmartPathingBridge. A missing adapter method is a
            // resolution gap on our side, not a refusal from the link; failing closed vetoed every
            // authored elevator and entrance the moment PathfindingLib's shape drifted.
            if (_destinationCanActivate == null)
                return true;
            try
            {
                return _destinationCanActivate.Invoke(
                    destination,
                    new object[] { actorPosition }) is bool value && value;
            }
            catch
            {
                return false;
            }
        }

        private static object UnwrapNullable(object nullable)
        {
            if (nullable == null)
                return null;
            Type type = nullable.GetType();
            if (!type.IsGenericType
                || type.GetGenericTypeDefinition() != typeof(Nullable<>))
            {
                return nullable;
            }

            PropertyInfo hasValue = type.GetProperty("HasValue");
            if (hasValue == null
                || !(hasValue.GetValue(nullable) is bool value)
                || !value)
            {
                return null;
            }
            return type.GetProperty("Value")?.GetValue(nullable);
        }

        private static void EnsureResolved()
        {
            if (_resolved)
                return;

            _resolved = true;
            try
            {
                Type smartPathfinding = FindType(
                    "PathfindingLib.API.SmartPathfinding.SmartPathfinding");
                Type agentExtensions = FindType(
                    "PathfindingLib.Utilities.AgentExtensions");
                _taskType = FindType(
                    "PathfindingLib.API.SmartPathfinding.SmartPathTask");
                _flagsType = FindType(
                    "PathfindingLib.API.SmartPathfinding.SmartPathfindingLinkFlags");
                _destinationType = FindType(
                    "PathfindingLib.API.SmartPathfinding.SmartPathDestination");
                if (smartPathfinding == null
                    || _taskType == null
                    || _flagsType == null
                    || _destinationType == null)
                {
                    throw new InvalidOperationException(
                        "PathfindingLib smart-path core types are not loaded.");
                }

                const BindingFlags publicStatic = BindingFlags.Public
                    | BindingFlags.Static;
                const BindingFlags publicInstance = BindingFlags.Public
                    | BindingFlags.Instance;
                _registerSmartAgent = smartPathfinding.GetMethod(
                    "RegisterSmartAgent",
                    publicStatic,
                    null,
                    new[] { typeof(NavMeshAgent) },
                    null);
                _getPathOrigin = agentExtensions?.GetMethod(
                    "GetPathOrigin",
                    publicStatic,
                    null,
                    new[] { typeof(NavMeshAgent) },
                    null);
                _startPathTask = _taskType.GetMethod(
                    "StartPathTask",
                    publicInstance,
                    null,
                    new[]
                    {
                        typeof(NavMeshAgent),
                        typeof(Vector3),
                        typeof(Vector3),
                        _flagsType
                    },
                    null);
                _isResultReady = _taskType.GetMethod(
                    "IsResultReady",
                    publicInstance,
                    null,
                    new[] { typeof(int) },
                    null);
                _getResult = _taskType.GetMethod(
                    "GetResult",
                    publicInstance,
                    null,
                    new[] { typeof(int) },
                    null);
                _disposeTask = _taskType.GetMethod("Dispose", publicInstance);
                _destinationKind = _destinationType.GetProperty("Type", publicInstance);
                _destinationPosition = _destinationType.GetProperty(
                    "Position",
                    publicInstance);
                _destinationEntranceTeleport = _destinationType.GetProperty(
                    "EntranceTeleport",
                    publicInstance);
                _destinationElevatorFloor = _destinationType.GetProperty(
                    "ElevatorFloor",
                    publicInstance);
                _destinationInternalTeleport = _destinationType.GetProperty(
                    "InternalTeleport",
                    publicInstance);
                _destinationCanActivate = _destinationType.GetMethod(
                    "CanActivateDestination",
                    publicInstance,
                    null,
                    new[] { typeof(Vector3) },
                    null);

                Type internalTeleportType = FindType(
                    "PathfindingLib.API.SmartPathfinding.IInternalTeleport");
                _internalTeleportDestination = internalTeleportType?.GetProperty(
                    "Destination",
                    publicInstance);

                _available = _startPathTask != null
                    && _isResultReady != null
                    && _getResult != null
                    && _destinationKind != null
                    && _destinationPosition != null;
                if (!_available)
                {
                    throw new MissingMemberException(
                        "PathfindingLib smart-path core methods are unavailable.");
                }
            }
            catch (Exception e)
            {
                _available = false;
                LogMissingAdapterOnce(
                    "smart path core",
                    $"PathfindingLib smart pathing unavailable; using native navigation. {e.Message}");
            }

            if (_available && !_loggedAvailable)
            {
                _loggedAvailable = true;
                ContractsBootstrap.Log?.LogInfo(
                    "[MoonContracts.Blacksite] PathfindingLib smart pathing enabled; " +
                    "authored links feed the Blacksite interaction task coordinator.");
            }
        }

        private static Type FindType(string fullName)
        {
            Type type = Type.GetType(fullName, throwOnError: false);
            if (type != null)
                return type;

            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    type = assemblies[i].GetType(fullName, throwOnError: false);
                    if (type != null)
                        return type;
                }
                catch
                {
                    // Dynamic plugin assemblies may reject type queries.
                }
            }
            return null;
        }

        private static void LogMissingAdapterOnce(string key, string message)
        {
            if (LoggedMissingAdapters.Add(key ?? "<unknown>"))
                ContractsBootstrap.Log?.LogInfo($"[MoonContracts.Blacksite] {message}");
        }
    }
}
