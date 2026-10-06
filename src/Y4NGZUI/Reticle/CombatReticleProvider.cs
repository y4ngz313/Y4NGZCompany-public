using System;
using System.Reflection;
using GameNetcodeStuff;

namespace Y4NGZUI
{
    public enum VanillaCursorIconMode
    {
        Hide,
        Fade,
        Show,
    }

    /// <summary>
    /// Weapon/gameplay knowledge consumed by the centralized reticle renderer. A compile-time
    /// consumer may implement this interface directly; independently shipped mods can instead
    /// register a duck-typed object through <see cref="CombatReticleProvider.RegisterProvider"/>.
    /// </summary>
    public interface ICombatReticleProvider
    {
        ReticleShape ResolveWeaponShape(PlayerControllerB player);
        float ResolveWeaponRadius(PlayerControllerB player);
        float LatestCommittedLocalShotTime { get; }
        bool ContinuousStreamActive { get; }
        bool FirePulseEnabled { get; }
        bool InteractionReticleEnabled { get; }
        VanillaCursorIconMode VanillaCursorIconMode { get; }
        bool HitMarkerEnabled { get; }
        bool HitSoundEnabled { get; }
    }

    /// <summary>
    /// Single-provider seam used by BetterArmory. The object overload is deliberate: it keeps
    /// BetterArmory standalone and prevents a compile-time Y4NGZUI assembly reference.
    /// </summary>
    public static class CombatReticleProvider
    {
        private interface IAdapter
        {
            object Source { get; }
            ReticleShape ResolveWeaponShape(PlayerControllerB player);
            float ResolveWeaponRadius(PlayerControllerB player);
            float LatestCommittedLocalShotTime { get; }
            bool ContinuousStreamActive { get; }
            bool FirePulseEnabled { get; }
            bool InteractionReticleEnabled { get; }
            VanillaCursorIconMode VanillaCursorIconMode { get; }
            bool HitMarkerEnabled { get; }
            bool HitSoundEnabled { get; }
        }

        private static IAdapter _adapter;

        public static bool IsRegistered => _adapter != null;

        public static bool RegisterProvider(object provider)
        {
            if (provider == null)
                return false;

            IAdapter adapter = provider is ICombatReticleProvider typed
                ? (IAdapter)new DirectAdapter(typed)
                : ReflectionAdapter.TryCreate(provider);
            if (adapter == null)
            {
                UiPlugin.Log?.LogWarning(
                    $"Rejected reticle provider {provider.GetType().FullName}: required methods are missing.");
                return false;
            }

            _adapter = adapter;
            UiPlugin.Log?.LogInfo($"Registered reticle provider {provider.GetType().FullName}.");
            return true;
        }

        public static void UnregisterProvider(object provider)
        {
            if (_adapter != null && ReferenceEquals(_adapter.Source, provider))
                _adapter = null;
        }

        internal static void Reset()
        {
            _adapter = null;
        }

        internal static ReticleShape ResolveWeaponShape(PlayerControllerB player)
        {
            return _adapter?.ResolveWeaponShape(player) ?? ReticleShape.None;
        }

        internal static float ResolveWeaponRadius(PlayerControllerB player)
        {
            return _adapter?.ResolveWeaponRadius(player) ?? -1f;
        }

        internal static float LatestCommittedLocalShotTime =>
            _adapter?.LatestCommittedLocalShotTime ?? float.NegativeInfinity;

        internal static bool ContinuousStreamActive => _adapter?.ContinuousStreamActive == true;
        internal static bool FirePulseEnabled => _adapter?.FirePulseEnabled == true;
        /// <summary>
        /// The interaction cue is weapon-context only (Y4NGZUpgrades#384): the local setting is a
        /// master switch, and a registered provider must also report that it is enabled for the
        /// held item. With no provider there is no weapon context, so the cue never draws.
        /// </summary>
        internal static bool InteractionReticleEnabled =>
            ReticleSettings.InteractionReticleEnabled
            && _adapter != null
            && _adapter.InteractionReticleEnabled;
        internal static VanillaCursorIconMode CursorIconMode =>
            _adapter?.VanillaCursorIconMode ?? ReticleSettings.CursorIconMode;
        internal static bool HitMarkerEnabled => _adapter?.HitMarkerEnabled == true;
        internal static bool HitSoundEnabled => _adapter?.HitSoundEnabled == true;

        private sealed class DirectAdapter : IAdapter
        {
            private readonly ICombatReticleProvider _provider;
            internal DirectAdapter(ICombatReticleProvider provider) { _provider = provider; }
            public object Source => _provider;
            public ReticleShape ResolveWeaponShape(PlayerControllerB player) =>
                _provider.ResolveWeaponShape(player);
            public float ResolveWeaponRadius(PlayerControllerB player) =>
                _provider.ResolveWeaponRadius(player);
            public float LatestCommittedLocalShotTime => _provider.LatestCommittedLocalShotTime;
            public bool ContinuousStreamActive => _provider.ContinuousStreamActive;
            public bool FirePulseEnabled => _provider.FirePulseEnabled;
            public bool InteractionReticleEnabled => _provider.InteractionReticleEnabled;
            public VanillaCursorIconMode VanillaCursorIconMode => _provider.VanillaCursorIconMode;
            public bool HitMarkerEnabled => _provider.HitMarkerEnabled;
            public bool HitSoundEnabled => _provider.HitSoundEnabled;
        }

        private sealed class ReflectionAdapter : IAdapter
        {
            private const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance;

            private readonly object _provider;
            private readonly MethodInfo _resolveWeaponShape;
            private readonly MethodInfo _resolveWeaponRadius;
            // The two resolve methods are invoked on the Unity main thread only and never
            // re-entrantly, so one argument buffer is reused instead of allocating per call.
            private readonly object[] _resolveArgs = new object[1];
            private readonly Func<PlayerControllerB, float> _resolveWeaponRadiusFast;
            private readonly PropertyInfo _latestShotTime;
            private readonly PropertyInfo _continuousStreamActive;
            private readonly PropertyInfo _firePulseEnabled;
            private readonly PropertyInfo _interactionReticleEnabled;
            private readonly PropertyInfo _vanillaCursorIconMode;
            private readonly PropertyInfo _hitMarkerEnabled;
            private readonly PropertyInfo _hitSoundEnabled;
            // Property getters whose return type matches exactly are bound once as typed
            // delegates, so the per-frame reads stop boxing and stop going through the
            // reflection dispatcher. A getter that does not match keeps its PropertyInfo path.
            private readonly Func<float> _latestShotTimeFast;
            private readonly Func<bool> _continuousStreamActiveFast;
            private readonly Func<bool> _firePulseEnabledFast;
            private readonly Func<bool> _interactionReticleEnabledFast;
            private readonly Func<bool> _hitMarkerEnabledFast;
            private readonly Func<bool> _hitSoundEnabledFast;

            private ReflectionAdapter(object provider, MethodInfo shape, MethodInfo radius)
            {
                _provider = provider;
                _resolveWeaponShape = shape;
                _resolveWeaponRadius = radius;
                _resolveWeaponRadiusFast = radius.ReturnType == typeof(float)
                    ? BindMethod<Func<PlayerControllerB, float>>(provider, radius)
                    : null;
                Type type = provider.GetType();
                _latestShotTime = type.GetProperty(nameof(LatestCommittedLocalShotTime), PublicInstance);
                _continuousStreamActive = type.GetProperty(nameof(ContinuousStreamActive), PublicInstance);
                _firePulseEnabled = type.GetProperty(nameof(FirePulseEnabled), PublicInstance);
                _interactionReticleEnabled = type.GetProperty(nameof(InteractionReticleEnabled), PublicInstance);
                _vanillaCursorIconMode = type.GetProperty(nameof(VanillaCursorIconMode), PublicInstance);
                _hitMarkerEnabled = type.GetProperty(nameof(HitMarkerEnabled), PublicInstance);
                _hitSoundEnabled = type.GetProperty(nameof(HitSoundEnabled), PublicInstance);

                _latestShotTimeFast = BindGetter<float>(provider, _latestShotTime);
                _continuousStreamActiveFast = BindGetter<bool>(provider, _continuousStreamActive);
                _firePulseEnabledFast = BindGetter<bool>(provider, _firePulseEnabled);
                _interactionReticleEnabledFast = BindGetter<bool>(provider, _interactionReticleEnabled);
                _hitMarkerEnabledFast = BindGetter<bool>(provider, _hitMarkerEnabled);
                _hitSoundEnabledFast = BindGetter<bool>(provider, _hitSoundEnabled);
            }

            private static Func<T> BindGetter<T>(object provider, PropertyInfo property)
            {
                if (property == null || property.PropertyType != typeof(T))
                    return null;
                MethodInfo getter = property.GetGetMethod(nonPublic: false);
                return getter == null ? null : BindMethod<Func<T>>(provider, getter);
            }

            private static TDelegate BindMethod<TDelegate>(object provider, MethodInfo method)
                where TDelegate : class
            {
                try
                {
                    return Delegate.CreateDelegate(typeof(TDelegate), provider, method, throwOnBindFailure: false)
                        as TDelegate;
                }
                catch
                {
                    return null;
                }
            }

            internal static ReflectionAdapter TryCreate(object provider)
            {
                Type type = provider.GetType();
                Type[] parameters = { typeof(PlayerControllerB) };
                MethodInfo shape = type.GetMethod(
                    nameof(ResolveWeaponShape), PublicInstance, null, parameters, null);
                MethodInfo radius = type.GetMethod(
                    nameof(ResolveWeaponRadius), PublicInstance, null, parameters, null);
                return shape != null && radius != null
                    ? new ReflectionAdapter(provider, shape, radius)
                    : null;
            }

            public object Source => _provider;

            public ReticleShape ResolveWeaponShape(PlayerControllerB player)
            {
                try
                {
                    _resolveArgs[0] = player;
                    int value = Convert.ToInt32(_resolveWeaponShape.Invoke(_provider, _resolveArgs));
                    return value >= (int)ReticleShape.None && value <= (int)ReticleShape.Projectile
                        ? (ReticleShape)value
                        : ReticleShape.None;
                }
                catch { return ReticleShape.None; }
                finally { _resolveArgs[0] = null; }
            }

            public float ResolveWeaponRadius(PlayerControllerB player)
            {
                if (_resolveWeaponRadiusFast != null)
                {
                    try { return _resolveWeaponRadiusFast(player); }
                    catch { return -1f; }
                }

                try
                {
                    _resolveArgs[0] = player;
                    return Convert.ToSingle(_resolveWeaponRadius.Invoke(_provider, _resolveArgs));
                }
                catch { return -1f; }
                finally { _resolveArgs[0] = null; }
            }

            public float LatestCommittedLocalShotTime =>
                ReadFloat(_latestShotTimeFast, _latestShotTime, float.NegativeInfinity);
            public bool ContinuousStreamActive =>
                ReadBool(_continuousStreamActiveFast, _continuousStreamActive, false);
            public bool FirePulseEnabled => ReadBool(_firePulseEnabledFast, _firePulseEnabled, true);
            public bool InteractionReticleEnabled =>
                ReadBool(
                    _interactionReticleEnabledFast,
                    _interactionReticleEnabled,
                    ReticleSettings.InteractionReticleEnabled);
            public VanillaCursorIconMode VanillaCursorIconMode =>
                (VanillaCursorIconMode)ReadInt(
                    _vanillaCursorIconMode, (int)ReticleSettings.CursorIconMode, 0, 2);
            public bool HitMarkerEnabled => ReadBool(_hitMarkerEnabledFast, _hitMarkerEnabled, true);
            public bool HitSoundEnabled => ReadBool(_hitSoundEnabledFast, _hitSoundEnabled, true);

            private bool ReadBool(Func<bool> fast, PropertyInfo property, bool fallback)
            {
                if (fast == null)
                    return ReadBool(property, fallback);
                try { return fast(); }
                catch { return fallback; }
            }

            private float ReadFloat(Func<float> fast, PropertyInfo property, float fallback)
            {
                if (fast == null)
                    return ReadFloat(property, fallback);
                try { return fast(); }
                catch { return fallback; }
            }

            private bool ReadBool(PropertyInfo property, bool fallback)
            {
                try { return property?.GetValue(_provider) is bool value ? value : fallback; }
                catch { return fallback; }
            }

            private float ReadFloat(PropertyInfo property, float fallback)
            {
                try { return property == null ? fallback : Convert.ToSingle(property.GetValue(_provider)); }
                catch { return fallback; }
            }

            private int ReadInt(PropertyInfo property, int fallback, int minimum, int maximum)
            {
                try
                {
                    int value = property == null ? fallback : Convert.ToInt32(property.GetValue(_provider));
                    return value >= minimum && value <= maximum ? value : fallback;
                }
                catch { return fallback; }
            }
        }
    }
}
