namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    internal enum BlacksiteVoiceEvent
    {
        InitialEntry = 0,
        PlayerContact = 1,
        MonsterContact = 2,
        TacticalAction = 3,
        DriveMissing = 4,
        DriveAcquired = 5,
        CasualtyEscalation = 6,
        KillClear = 7,
        GrenadeWarning = 8,
    }

    internal static class BlacksiteVoiceEventRules
    {
        internal static bool IsCritical(BlacksiteVoiceEvent voiceEvent)
        {
            return voiceEvent == BlacksiteVoiceEvent.PlayerContact
                || voiceEvent == BlacksiteVoiceEvent.MonsterContact
                || voiceEvent == BlacksiteVoiceEvent.DriveMissing
                || voiceEvent == BlacksiteVoiceEvent.DriveAcquired
                || voiceEvent == BlacksiteVoiceEvent.CasualtyEscalation
                || voiceEvent == BlacksiteVoiceEvent.GrenadeWarning;
        }

        internal static bool IsAmbient(BlacksiteVoiceEvent voiceEvent)
        {
            return voiceEvent == BlacksiteVoiceEvent.TacticalAction;
        }
    }
}
