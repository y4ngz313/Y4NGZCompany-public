namespace Y4NGZCompany.Escalations.BlacksiteRetrieval
{
    // Deliberately internal until the native compatibility matrix completes live UAT.
    // A public modded-enemy opt-in must not freeze private vanilla layouts into an API.
    internal interface IBlacksiteMonsterCombatAdapter
    {
        string Id { get; }
        BlacksiteMonsterSupportLevel SupportLevel { get; }
        bool Matches(EnemyAI enemy);
        bool TryAcquire(EnemyAI enemy, BlacksiteSoldierAI soldier, bool forced);
        void TickPursuit(EnemyAI enemy, BlacksiteSoldierAI soldier);
        bool TryHandleCollision(EnemyAI enemy, BlacksiteSoldierAI soldier, out BlacksiteMonsterAttack attack);
        void Reset(EnemyAI enemy);
    }

    internal readonly struct BlacksiteMonsterAttack
    {
        internal BlacksiteMonsterAttack(
            BlacksiteMonsterAttackPresentation presentation,
            int force,
            float windupSeconds,
            float maximumDistance)
        {
            Presentation = presentation;
            Force = force;
            WindupSeconds = windupSeconds;
            MaximumDistance = maximumDistance;
        }

        internal BlacksiteMonsterAttackPresentation Presentation { get; }
        internal int Force { get; }
        internal float WindupSeconds { get; }
        internal float MaximumDistance { get; }
    }

    internal enum BlacksiteMonsterAttackPresentation : byte
    {
        None = 0,
        CrawlerBite = 1,
        SandSpiderMaul = 2
    }
}
