using System;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using UnityEngine.UI;

namespace Y4NGZUI
{
    /// <summary>
    /// #1882 C4: Oxygen's (<c>consequential.Oxygen</c>) oxygen level for the Hairline vitals' bar, read without a
    /// reference to the mod. <c>Oxygen.General.OxygenInit</c> has a public static <c>Percent</c> (its meter's fill with
    /// the accurate-meter mapping undone) and keeps its meter clone in the private static <c>oxygenHUD</c>, which stays
    /// null until Oxygen builds it. Both are bound by name, once per process, on the first question asked after Oxygen's
    /// plugin instance exists; before that nothing is tried and the reader is neither bound nor <see cref="Unbound"/>.
    /// After the one try the answer is fixed. A failed bind logs one warning, and the Oxygen Vitals rule
    /// (<see cref="HudKnownOwnerRegistration.Rules"/>) then hands the vitals to Oxygen, so its own meter shows.
    /// </summary>
    internal sealed class OxygenMeterReader : IHudMeterReader
    {
        internal const string InitTypeName = "Oxygen.General.OxygenInit";
        internal const string PercentMember = "Percent";
        internal const string HudMember = "oxygenHUD";

        private readonly Func<bool> _pluginReady;
        private readonly Func<string, Type> _findType;
        private readonly Func<string> _version;
        private readonly Action<string> _warn;

        private bool _attempted;
        private bool _bound;
        private Func<float> _percent;
        private Func<Image> _hud;

        /// <param name="pluginReady">Whether Oxygen's plugin instance exists; asked until it does, never after.</param>
        /// <param name="findType">A loaded type by full name, or null; asked once, at the bind.</param>
        /// <param name="version">Oxygen's version for the warning, or null when unknown.</param>
        /// <param name="warn">Receives the one bind warning.</param>
        internal OxygenMeterReader(Func<bool> pluginReady, Func<string, Type> findType, Func<string> version, Action<string> warn)
        {
            _pluginReady = pluginReady;
            _findType = findType;
            _version = version;
            _warn = warn;
        }

        /// <summary>
        /// The process's reader, which the Vitals rule and the Hairline vitals ask: ModCompatArbitration creates it once,
        /// the regressions install their own. While none is installed the Vitals rule never holds.
        /// </summary>
        internal static OxygenMeterReader Shared { get; set; }

        /// <summary>#1882 C4: the Oxygen Vitals rule's condition: the shared reader tried to bind and could not.</summary>
        internal static bool SharedUnbound()
        {
            OxygenMeterReader shared = Shared;
            return shared != null && shared.Unbound;
        }

        /// <summary>The bind was tried and failed. False before the try, which waits for Oxygen's plugin instance.</summary>
        internal bool Unbound
        {
            get
            {
                EnsureBound();
                return _attempted && !_bound;
            }
        }

        /// <summary>Oxygen's plugin instance exists and both members are bound.</summary>
        public bool Available
        {
            get
            {
                EnsureBound();
                return _bound;
            }
        }

        /// <summary>False while unbound or while Oxygen has not built its meter (oxygenHUD null): no bar, not an empty one.</summary>
        public bool TryRead(out float fill)
        {
            fill = 0f;
            if (!Available)
                return false;

            try
            {
                Image hud = _hud();
                if (hud == null)
                    return false;

                fill = Mathf.Clamp01(_percent());
                return true;
            }
            catch (Exception)
            {
                // Percent is Oxygen's code; a throw costs that frame its value, never the vitals drive that asks.
                fill = 0f;
                return false;
            }
        }

        // The one bind, tried on the first question after Oxygen's plugin instance exists. Afterwards one bool read.
        private void EnsureBound()
        {
            if (_attempted)
                return;

            bool ready;
            try
            {
                ready = _pluginReady();
            }
            catch (Exception)
            {
                ready = false;
            }
            if (!ready)
                return;

            _attempted = true;
            string failure;
            try
            {
                failure = Bind();
            }
            catch (Exception ex)
            {
                failure = $"binding {InitTypeName} failed ({ex.GetType().Name}: {ex.Message})";
            }

            if (failure == null)
                _bound = true;
            else
                Warn(failure);
        }

        // Null once both members are bound, else what is missing; nothing is kept from a failed bind.
        private string Bind()
        {
            Type type = _findType(InitTypeName);
            if (type == null)
                return InitTypeName + " not found";

            PropertyInfo property = type.GetProperty(PercentMember, BindingFlags.Public | BindingFlags.Static);
            MethodInfo getter = property != null ? property.GetGetMethod() : null;
            if (getter == null || getter.ReturnType != typeof(float))
                return "OxygenInit." + PercentMember + " not found";

            FieldInfo field = type.GetField(HudMember, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            if (field == null || !typeof(Image).IsAssignableFrom(field.FieldType))
                return "OxygenInit." + HudMember + " not found";

            var percent = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), getter);
            Func<Image> hud = StaticFieldGetter(field);
            _percent = percent;
            _hud = hud;
            return null;
        }

        // A one-instruction getter for the private static field: per frame a delegate call, with no reflection or boxing.
        private static Func<Image> StaticFieldGetter(FieldInfo field)
        {
            var method = new DynamicMethod(
                "OxygenMeterReader." + field.Name, typeof(Image), Type.EmptyTypes, field.DeclaringType, true);
            ILGenerator il = method.GetILGenerator();
            il.Emit(OpCodes.Ldsfld, field);
            il.Emit(OpCodes.Ret);
            return (Func<Image>)method.CreateDelegate(typeof(Func<Image>));
        }

        private void Warn(string reason)
        {
            string version = null;
            try
            {
                version = _version?.Invoke();
            }
            catch (Exception)
            {
                // The version only decorates the warning.
            }

            string name = string.IsNullOrEmpty(version) ? "Oxygen" : "Oxygen " + version;
            _warn?.Invoke($"{name}: {reason}; the Hairline vitals step aside so Oxygen's own meter shows.");
        }
    }
}
