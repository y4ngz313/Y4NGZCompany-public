using BepInEx.Configuration;

namespace Y4NGZCompany.Contracts.ContainmentBreach
{
    internal sealed class ContainmentBalanceConfig
    {
        private readonly RiskConfig _riskC;
        private readonly RiskConfig _riskB;
        private readonly RiskConfig _riskA;
        private readonly RiskConfig _riskS;

        internal ContainmentBalanceConfig(ConfigFile config)
        {
            _riskC = new RiskConfig(config, "41 - Containment Breach - Risk C", 1, 45, 2);
            _riskB = new RiskConfig(config, "42 - Containment Breach - Risk B", 2, 60, 2);
            _riskA = new RiskConfig(config, "43 - Containment Breach - Risk A", 3, 75, 2);
            _riskS = new RiskConfig(config, "44 - Containment Breach - Risk S", 4, 90, 2);
        }

        internal RiskConfig ForRisk(char risk)
        {
            switch (char.ToUpperInvariant(risk))
            {
                case 'S': return _riskS;
                case 'A': return _riskA;
                case 'B': return _riskB;
                default: return _riskC;
            }
        }

        internal sealed class RiskConfig
        {
            internal readonly ConfigEntry<int> WaveCount;
            internal readonly ConfigEntry<int> WaveDurationSeconds;
            internal readonly ConfigEntry<int> EnemiesPerWave;

            internal RiskConfig(
                ConfigFile config,
                string section,
                int waveCount,
                int waveDurationSeconds,
                int enemiesPerWave)
            {
                WaveCount = config.Bind(section, "WaveCount", waveCount,
                    new ConfigDescription("Enemy waves required for this risk level.", new AcceptableValueRange<int>(1, 8)));
                WaveDurationSeconds = config.Bind(section, "WaveDurationSeconds", waveDurationSeconds,
                    new ConfigDescription("Seconds players must survive each wave.", new AcceptableValueRange<int>(15, 300)));
                EnemiesPerWave = config.Bind(section, "EnemiesPerWave", enemiesPerWave,
                    new ConfigDescription("Enemies spawned at the start of each wave.", new AcceptableValueRange<int>(1, 8)));
            }
        }
    }
}
