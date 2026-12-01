using System.Reflection;
using UnityEngine;
using Y4NGZCompany.Escalations.BlacksiteRetrieval;

namespace Y4NGZUpgrades.Patches
{
    // The matching fake: the contract's five members and protocol 1, at the contract's own full name, so
    // the link's scan of the loaded assemblies finds it. It records what TryDamage was handed and how
    // often each cached member was asked.
    public static class CourierDroneApi
    {
        public const int ProtocolVersion = 1;
        public const int MaxHealth = 30;
        public static readonly Transform Hitbox = new Transform();
        public static readonly EnemyAI Marked = new EnemyAI();
        public static int Health, DroneQueries, TargetableQueries, HitboxQueries, DamageCalls, LastDamage;
        public static EnemyAI LastSource;
        public static bool Throw;

        public static void Reset()
        {
            Health = MaxHealth;
            DroneQueries = TargetableQueries = HitboxQueries = DamageCalls = LastDamage = 0;
            LastSource = null;
            Throw = false;
        }

        public static bool TryGetDrone(out Vector3 position, out bool inside, out int health, out int maxHealth)
        {
            DroneQueries++;
            if (Throw) throw new InvalidOperationException("fake drone query failed");
            position = new Vector3(1f, 2f, 3f);
            inside = true;
            health = Health;
            maxHealth = MaxHealth;
            return Health > 0;
        }

        public static bool IsTargetable()
        {
            TargetableQueries++;
            if (Throw) throw new InvalidOperationException("fake targetable query failed");
            return Health > 0;
        }

        public static bool TryDamage(int damage, EnemyAI source)
        {
            DamageCalls++;
            LastDamage = damage;
            LastSource = source;
            if (Health <= 0 || damage <= 0) return false;
            Health = Math.Max(0, Health - damage);
            return true;
        }

        public static Transform HitboxOrNull()
        {
            HitboxQueries++;
            return Health > 0 ? Hitbox : null;
        }

        public static bool HasRecentlyAttacked(EnemyAI enemy) => ReferenceEquals(enemy, Marked);
    }
}

namespace Fakes
{
    // Stands in for whatever is loaded: an assembly with any simple name that answers the contract's type
    // name with whichever fake a row needs (or with nothing), so one test assembly can hold every variant.
    sealed class FakeAssembly : Assembly
    {
        private readonly string _fullName;
        private readonly Type _api;

        internal FakeAssembly(string simpleName, Type api)
        {
            _fullName = simpleName + ", Version=1.0.0.0, Culture=neutral, PublicKeyToken=null";
            _api = api;
        }

        public override string FullName => _fullName;

        public override Type GetType(string name, bool throwOnError) => GetType(name, throwOnError, false);

        public override Type GetType(string name, bool throwOnError, bool ignoreCase)
            => name == BlacksiteCourierDroneLink.ApiTypeFullName ? _api : null;
    }

    // (b) A pack that changed a member's meaning and said so.
    static class ProtocolTwoApi
    {
        public const int ProtocolVersion = 2;
        public static bool TryGetDrone(out Vector3 position, out bool inside, out int health, out int maxHealth)
        { position = default; inside = false; health = maxHealth = 0; return false; }
        public static bool IsTargetable() => false;
        public static bool TryDamage(int damage, EnemyAI source) => false;
        public static Transform HitboxOrNull() => null;
        public static bool HasRecentlyAttacked(EnemyAI enemy) => false;
    }

    // (b) The protocol is a FIELD; a property of that name is not one the link reads.
    static class PropertyProtocolApi
    {
        public static int ProtocolVersion => 1;
    }

    // (c) Protocol 1 without the hitbox member.
    static class MissingHitboxApi
    {
        public const int ProtocolVersion = 1;
        public static bool TryGetDrone(out Vector3 position, out bool inside, out int health, out int maxHealth)
        { position = default; inside = false; health = maxHealth = 0; return false; }
        public static bool IsTargetable() => false;
        public static bool TryDamage(int damage, EnemyAI source) => false;
        public static bool HasRecentlyAttacked(EnemyAI enemy) => false;
    }

    // (c) Protocol 1 with TryDamage's source widened to object: not the contract's signature.
    static class WideDamageApi
    {
        public const int ProtocolVersion = 1;
        public static bool TryGetDrone(out Vector3 position, out bool inside, out int health, out int maxHealth)
        { position = default; inside = false; health = maxHealth = 0; return false; }
        public static bool IsTargetable() => false;
        public static bool TryDamage(int damage, object source) => false;
        public static Transform HitboxOrNull() => null;
        public static bool HasRecentlyAttacked(EnemyAI enemy) => false;
    }

    // (c) Protocol 1 with IsTargetable answering an int: not the contract's return type.
    static class IntTargetableApi
    {
        public const int ProtocolVersion = 1;
        public static bool TryGetDrone(out Vector3 position, out bool inside, out int health, out int maxHealth)
        { position = default; inside = false; health = maxHealth = 0; return false; }
        public static int IsTargetable() => 0;
        public static bool TryDamage(int damage, EnemyAI source) => false;
        public static Transform HitboxOrNull() => null;
        public static bool HasRecentlyAttacked(EnemyAI enemy) => false;
    }
}
