using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Y4NGZCompany.Core.Pilot
{
    /// <summary>
    /// Y4NGZPerformance#45: the read-only state sections the Y4NGZDebugTools pilot bus embeds
    /// in its <c>status</c> reply, so an agent driving the game can read what each subsystem
    /// believes without a log scrape. Each plugin registers one named section and a provider
    /// that returns a plain value; <see cref="SnapshotJson"/> calls every provider and joins
    /// the results into one JSON object.
    ///
    /// Y4NGZDebugTools never compiles against this type. It binds by reflection,
    /// <c>Type.GetType("Y4NGZCompany.Core.Pilot.PilotState, Y4NGZCore")</c>, calls
    /// <c>public static string SnapshotJson()</c>, parses the string as JSON and embeds it.
    /// That type string and that signature are the whole contract: renaming either silently
    /// empties every status reply.
    ///
    /// The bus calls providers on the Unity main thread. A provider only snapshots data its
    /// subsystem already tracks: no scene searches, no new game objects and no state changes,
    /// so asking twice changes nothing. It runs on whichever peer the bus runs on and reports
    /// that peer's view; it never asks the host.
    /// Registrations live for the process: a provider reads its subsystem's current state, so
    /// a round reset or a late join needs nothing here.
    ///
    /// Guarded registration. Company and LethalCCTV ship separately from Core, so a newer
    /// consumer may run against an older Core that has no <c>PilotState</c>. A consumer never
    /// mentions this type from <c>Awake</c>. It calls <c>XxxPilotSection.TryRegister(log)</c>,
    /// which wraps a call to a <c>[MethodImpl(MethodImplOptions.NoInlining)] static void
    /// RegisterCore()</c> - the only method that mentions <c>PilotState</c> - in
    /// <c>try { } catch (Exception e) when (e is TypeLoadException || e is
    /// MissingMethodException || e is MissingMemberException || e is
    /// System.IO.FileNotFoundException) { log.LogDebug(...); }</c>. The JIT resolves the type
    /// when it compiles <c>RegisterCore</c>, so the exception surfaces at that call, where the
    /// catch can see it, instead of failing the whole plugin's <c>Awake</c>.
    /// </summary>
    public static class PilotState
    {
        /// <summary>
        /// Containers a section value may nest. Deeper throws, which is what turns a
        /// self-referencing value into that section's error instead of a stack overflow.
        /// </summary>
        private const int MaxDepth = 16;

        private static readonly object Gate = new object();
        private static readonly Dictionary<string, Func<object>> Providers =
            new Dictionary<string, Func<object>>(StringComparer.Ordinal);

        private static readonly object ShapeGate = new object();
        private static readonly Dictionary<Type, MemberInfo[]> Shapes = new Dictionary<Type, MemberInfo[]>();

        /// <summary>
        /// Publishes <paramref name="provider"/> under <paramref name="section"/>, replacing a
        /// provider already registered under that exact (ordinal) name.
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="section"/> is null or blank.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="provider"/> is null.</exception>
        public static void Register(string section, Func<object> provider)
        {
            if (string.IsNullOrWhiteSpace(section))
                throw new ArgumentException("A pilot state section needs a non-blank name.", nameof(section));
            if (provider == null)
                throw new ArgumentNullException(nameof(provider));

            lock (Gate)
                Providers[section] = provider;
        }

        /// <summary>Removes <paramref name="section"/>; a no-op when it is absent or null.</summary>
        public static void Unregister(string section)
        {
            if (section == null)
                return;

            lock (Gate)
                Providers.Remove(section);
        }

        /// <summary>
        /// Calls every provider and returns one compact JSON object, sections in ordinal name
        /// order: <c>{"&lt;section&gt;":&lt;value&gt;,...}</c>, or <c>{}</c> with nothing registered.
        /// A provider that throws, or a value that cannot be written, becomes
        /// <c>{"error":"&lt;ExceptionTypeName&gt;: &lt;Message&gt;"}</c> for that section only;
        /// this method never throws.
        ///
        /// Values: null; string and char as strings; bool; an enum as its name; integral types
        /// and decimal as invariant numbers; float and double as numbers, NaN and infinities as
        /// null; <c>Vector3</c> as <c>[x,y,z]</c>; a <c>Y4NGZJsonValue</c> as its own compact
        /// output; a <c>UnityEngine.Object</c> as its name (null once destroyed), never
        /// reflected; <see cref="IDictionary"/> as an object keyed by <c>key.ToString()</c>;
        /// any other <see cref="IEnumerable"/> as an array; anything else (anonymous types,
        /// DTOs) as an object of its public instance readable properties, then its public
        /// instance fields, each in declaration order, base type first. More than
        /// <see cref="MaxDepth"/> nested containers is an error. Structs whose properties return
        /// their own type (<c>Vector2</c>, <c>Quaternion</c>, <c>Color</c>, <c>DateTime</c>)
        /// reflect into that cap, so a provider converts them to numbers or strings first.
        /// </summary>
        public static string SnapshotJson()
        {
            KeyValuePair<string, Func<object>>[] sections;
            lock (Gate)
            {
                sections = new KeyValuePair<string, Func<object>>[Providers.Count];
                int index = 0;
                foreach (KeyValuePair<string, Func<object>> entry in Providers)
                    sections[index++] = entry;
            }

            Array.Sort(sections, (a, b) => string.CompareOrdinal(a.Key, b.Key));

            StringBuilder builder = new StringBuilder(256);
            builder.Append('{');
            for (int i = 0; i < sections.Length; i++)
            {
                if (i > 0)
                    builder.Append(',');
                Y4NGZJson.WriteEscapedString(builder, sections[i].Key);
                builder.Append(':');

                int valueStart = builder.Length;
                try
                {
                    WriteValue(builder, sections[i].Value(), 0);
                }
                catch (Exception ex)
                {
                    // A value that failed halfway has already written part of itself.
                    builder.Length = valueStart;
                    builder.Append("{\"error\":");
                    Y4NGZJson.WriteEscapedString(builder, Describe(ex));
                    builder.Append('}');
                }
            }

            builder.Append('}');
            return builder.ToString();
        }

        private static void WriteValue(StringBuilder builder, object value, int depth)
        {
            if (value == null)
            {
                builder.Append("null");
                return;
            }

            if (value is string text)
            {
                Y4NGZJson.WriteEscapedString(builder, text);
                return;
            }

            // Ahead of every container rule: a Transform is an IEnumerable, and reflecting a
            // live engine object walks into native state the provider never meant to expose.
            if (value is UnityEngine.Object engineObject)
            {
                if (engineObject == null)
                    builder.Append("null");
                else
                    Y4NGZJson.WriteEscapedString(builder, engineObject.name);
                return;
            }

            if (value is Y4NGZJsonValue json)
            {
                EnsureJsonDepth(json, depth);
                json.WriteTo(builder, false, depth);
                return;
            }

            // Ahead of the numeric cases: a boxed enum never matches them, but its name is
            // what a reader of the snapshot wants.
            if (value is Enum)
            {
                Y4NGZJson.WriteEscapedString(builder, value.ToString());
                return;
            }

            switch (value)
            {
                case bool flag:
                    builder.Append(flag ? "true" : "false");
                    return;
                case char character:
                    Y4NGZJson.WriteEscapedString(builder, character.ToString());
                    return;
                case int integer:
                    builder.Append(Y4NGZJson.FormatInt(integer));
                    return;
                case float single:
                    WriteFloat(builder, single);
                    return;
                case double number:
                    if (double.IsNaN(number) || double.IsInfinity(number))
                        builder.Append("null");
                    else
                        builder.Append(number.ToString("R", CultureInfo.InvariantCulture));
                    return;
                case sbyte _:
                case byte _:
                case short _:
                case ushort _:
                case uint _:
                case long _:
                case ulong _:
                case decimal _:
                    builder.Append(((IFormattable)value).ToString(null, CultureInfo.InvariantCulture));
                    return;
                case UnityEngine.Vector3 vector:
                    EnterContainer(depth);
                    builder.Append('[');
                    WriteFloat(builder, vector.x);
                    builder.Append(',');
                    WriteFloat(builder, vector.y);
                    builder.Append(',');
                    WriteFloat(builder, vector.z);
                    builder.Append(']');
                    return;
                case IDictionary dictionary:
                    WriteDictionary(builder, dictionary, depth);
                    return;
                case IEnumerable sequence:
                    WriteSequence(builder, sequence, depth);
                    return;
                default:
                    WriteMembers(builder, value, depth);
                    return;
            }
        }

        /// <summary>
        /// <see cref="Y4NGZJson.FormatFloat"/> writes NaN as 0 so a save file stays readable;
        /// a snapshot says null instead, because a 0 there would read as a real value.
        /// </summary>
        private static void WriteFloat(StringBuilder builder, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                builder.Append("null");
            else
                builder.Append(Y4NGZJson.FormatFloat(value));
        }

        private static void WriteDictionary(StringBuilder builder, IDictionary dictionary, int depth)
        {
            EnterContainer(depth);
            builder.Append('{');
            bool first = true;
            IDictionaryEnumerator entries = dictionary.GetEnumerator();
            try
            {
                while (entries.MoveNext())
                {
                    if (!first)
                        builder.Append(',');
                    first = false;
                    Y4NGZJson.WriteEscapedString(builder, entries.Key.ToString());
                    builder.Append(':');
                    WriteValue(builder, entries.Value, depth + 1);
                }
            }
            finally
            {
                (entries as IDisposable)?.Dispose();
            }

            builder.Append('}');
        }

        private static void WriteSequence(StringBuilder builder, IEnumerable sequence, int depth)
        {
            EnterContainer(depth);
            builder.Append('[');
            bool first = true;
            foreach (object item in sequence)
            {
                if (!first)
                    builder.Append(',');
                first = false;
                WriteValue(builder, item, depth + 1);
            }

            builder.Append(']');
        }

        private static void WriteMembers(StringBuilder builder, object value, int depth)
        {
            EnterContainer(depth);
            MemberInfo[] members = GetShape(value.GetType());
            builder.Append('{');
            for (int i = 0; i < members.Length; i++)
            {
                if (i > 0)
                    builder.Append(',');
                Y4NGZJson.WriteEscapedString(builder, members[i].Name);
                builder.Append(':');
                object memberValue = members[i] is PropertyInfo property
                    ? property.GetValue(value)
                    : ((FieldInfo)members[i]).GetValue(value);
                WriteValue(builder, memberValue, depth + 1);
            }

            builder.Append('}');
        }

        /// <summary>
        /// Readable public instance properties, then public instance fields. Reflection does
        /// not promise an order, so each kind is sorted into declaration order explicitly:
        /// base type first, then by metadata token within a type.
        /// </summary>
        private static MemberInfo[] GetShape(Type type)
        {
            lock (ShapeGate)
            {
                if (Shapes.TryGetValue(type, out MemberInfo[] cached))
                    return cached;
            }

            List<PropertyInfo> properties = new List<PropertyInfo>();
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetGetMethod() != null && property.GetIndexParameters().Length == 0)
                    properties.Add(property);
            }

            FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
            properties.Sort(CompareDeclarationOrder);
            Array.Sort(fields, CompareDeclarationOrder);

            MemberInfo[] shape = new MemberInfo[properties.Count + fields.Length];
            for (int i = 0; i < properties.Count; i++)
                shape[i] = properties[i];
            fields.CopyTo(shape, properties.Count);

            lock (ShapeGate)
                Shapes[type] = shape;
            return shape;
        }

        private static int CompareDeclarationOrder(MemberInfo a, MemberInfo b)
        {
            int byType = InheritanceDepth(a.DeclaringType).CompareTo(InheritanceDepth(b.DeclaringType));
            return byType != 0 ? byType : a.MetadataToken.CompareTo(b.MetadataToken);
        }

        private static int InheritanceDepth(Type type)
        {
            int depth = 0;
            for (Type current = type.BaseType; current != null; current = current.BaseType)
                depth++;
            return depth;
        }

        /// <summary>
        /// A <c>Y4NGZJsonValue</c> writes itself without a depth check, so a tree that
        /// contains itself is measured here, against the same cap, before it is written.
        /// </summary>
        private static void EnsureJsonDepth(Y4NGZJsonValue value, int depth)
        {
            if (value is Y4NGZJsonObject jsonObject)
            {
                EnterContainer(depth);
                IReadOnlyList<string> keys = jsonObject.Keys;
                for (int i = 0; i < keys.Count; i++)
                    EnsureJsonDepth(jsonObject.GetValue(keys[i]), depth + 1);
            }
            else if (value is Y4NGZJsonArray jsonArray)
            {
                EnterContainer(depth);
                for (int i = 0; i < jsonArray.Items.Count; i++)
                    EnsureJsonDepth(jsonArray.Items[i], depth + 1);
            }
        }

        private static void EnterContainer(int depth)
        {
            if (depth >= MaxDepth)
                throw new InvalidOperationException(
                    $"The value nests more than {MaxDepth} containers deep; it may refer to itself.");
        }

        private static string Describe(Exception ex)
        {
            // A getter that threw reaches here wrapped; the wrapper's message names nothing.
            if (ex is TargetInvocationException invocation && invocation.InnerException != null)
                ex = invocation.InnerException;

            string typeName = ex.GetType().Name;
            try
            {
                return typeName + ": " + ex.Message;
            }
            catch
            {
                // An exception whose Message throws must not take the whole snapshot down.
                return typeName;
            }
        }
    }
}
