namespace Y4NGZCompany.RoundSetup
{
    // Host-only debug force for one round-setup value. A value set now belongs to the next
    // landing that starts after it is set: that landing uses it, and a one-shot clears when it is
    // used and when that landing's ship leaves, used or not. A sticky value stays until Clear; the
    // ship leaving unbinds it, and each later landing binds it again.
    internal sealed class RoundSetupForce<T>
    {
        internal bool IsSet { get; private set; }
        internal T Value { get; private set; }
        internal bool Sticky { get; private set; }
        // True from the start of a landing while this value is set until that landing's ship leaves.
        internal bool BoundToLanding { get; private set; }

        internal void Set(T value, bool sticky)
        {
            IsSet = true;
            Value = value;
            Sticky = sticky;
            BoundToLanding = false;
        }

        internal void NoteLandingStarted()
        {
            if (IsSet)
                BoundToLanding = true;
        }

        internal bool TryUse(out T value)
        {
            value = default;
            if (!IsSet || !BoundToLanding)
                return false;

            value = Value;
            if (!Sticky)
                Clear();
            return true;
        }

        internal void NoteShipLeft()
        {
            if (!IsSet || !BoundToLanding)
                return;

            if (Sticky)
                BoundToLanding = false;
            else
                Clear();
        }

        internal void Clear()
        {
            IsSet = false;
            Value = default;
            Sticky = false;
            BoundToLanding = false;
        }
    }
}
