using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Y4NGZCompany.Tests.AudioSurfaceRegression
{
    internal static class Program
    {
        private static int Main()
        {
            string root = FindRepositoryRoot();
            string manager = File.ReadAllText(Path.Combine(
                root,
                "src",
                "Y4NGZAtmosphere",
                "CompanyAudioManager.cs"));

            AssertNotContains(manager, "NightMusic");
            AssertNotContains(manager, "MusicState.Night");
            AssertNotContains(manager, "nighttime + outside");
            AssertNotContains(manager, "Night Music Enabled");
            AssertNotContains(manager, "Night Music Start Time");
            AssertContains(manager, "DiscoverEscalationMusic");
            AssertContains(manager, "EscalationApproachPaths");
            AssertContains(manager, "EscalationLoopPaths");
            AssertContains(manager, "PickEscalationLoopClip");

            ValidateGroundAtmosContainers(root);

            string audioDoc = File.ReadAllText(Path.Combine(root, "docs", "AUDIO_SYSTEM.md"));
            AssertContains(audioDoc, "The outdoor night-music pool was");
            AssertContains(audioDoc, "**26 bindings**");
            AssertContains(audioDoc,
                "`music/nighttime + outside/` and `music/inside/` are gone");

            string configDoc = File.ReadAllText(Path.Combine(
                root,
                "docs",
                "CONFIGURATION_SURFACE.md"));
            AssertContains(configDoc, "retired 2026-08-09 (#350)");

            ValidateBatonContactAudio(root);

            Console.WriteLine("Audio surface regression tests passed.");
            return 0;
        }

        /// <summary>
        /// #929 round 2 (2026-09-15 playtest): the baton hit was inaudible for two independent
        /// reasons, and this suite owns the source-surface half of both. Neither can be seen from
        /// a Unity-free run, so what is pinned is the routing decision itself.
        /// <para>
        /// One: the cue source must take ContractSpatialAudio's NEAR-FIELD entry point. Custom
        /// rolloff is evaluated over distance/maxDistance and ignores minDistance entirely, so the
        /// facility profile had a 15 m cue at 0.50 gain by 1.5 m - the whole melee envelope on the
        /// steepest part of the curve. The plateau must stay derived from the engagement geometry's
        /// own widest reach rather than being a free number, and the LOOP must stay on the facility
        /// profile, which is the difference between a contact sound and a room sound.
        /// </para>
        /// <para>
        /// Two: a bundle that predates a clip resolved to null, cached the null permanently and
        /// said nothing, so a silent cue was indistinguishable from a working one in the host log.
        /// The warning must be per asset NAME, because Cue is reached on every contact.
        /// </para>
        /// </summary>
        private static void ValidateBatonContactAudio(string root)
        {
            string blacksite = Path.Combine(root, "src", "Y4NGZCompany", "Escalations", "BlacksiteRetrieval");

            string effects = File.ReadAllText(Path.Combine(blacksite, "BlacksiteBatonEffects.cs"));
            AssertContains(effects, "_cuePropagation = ContractSpatialAudio.ApplyNearFieldCarryProfile(");
            AssertContains(effects, "BlacksiteAudioPolicy.BatonCueNearFieldPlateau");
            // The loop is deliberately NOT moved: an electric hum is heard across a room.
            AssertContains(effects, "_loopPropagation = ContractSpatialAudio.ApplyFacilityCarryProfile(");

            string policy = File.ReadAllText(Path.Combine(blacksite, "BlacksiteAudioPolicy.cs"));
            AssertContains(policy, "internal const float BatonCueNearFieldPlateau = 3f;");
            AssertContains(policy, "MaxReach 2.97 m");
            AssertContains(policy, "3/15 = 0.20");
            // The fix is the curve, not the gain: the engine ceiling must not have been raised past
            // the derivation that produced it.
            AssertContains(policy, "internal const float BatonCueVolume = 1f;");

            string assets = File.ReadAllText(Path.Combine(blacksite, "BlacksiteEquipmentAssets.cs"));
            AssertContains(assets, "ContractsBootstrap.Log?.LogWarning(");
            AssertContains(assets, "Missing.Add(name)");
            AssertContains(assets, "[Blacksite.Equipment] ");
        }

        private static void ValidateGroundAtmosContainers(string root)
        {
            string audioRoot = Path.Combine(
                root,
                "src",
                "Y4NGZAtmosphere",
                "assets",
                "audio",
                "company");

            ValidateAudioOnlyVorbisLayer(audioRoot, "Ground", expectedCount: 17);
            ValidateAudioOnlyVorbisLayer(audioRoot, "Atmos", expectedCount: 18);
        }

        private static void ValidateAudioOnlyVorbisLayer(
            string audioRoot,
            string layer,
            int expectedCount)
        {
            string layerRoot = Path.Combine(audioRoot, layer);
            string[] paths = Directory.GetFiles(layerRoot, "*.ogg", SearchOption.AllDirectories);
            if (paths.Length != expectedCount)
            {
                throw new InvalidOperationException(
                    $"Expected {expectedCount} {layer} Ogg files, found {paths.Length}.");
            }

            foreach (string path in paths)
            {
                List<string> codecs = ReadBosCodecs(path);
                if (codecs.Count != 1
                    || !string.Equals(codecs[0], "vorbis", StringComparison.Ordinal))
                {
                    string relative = Path.GetRelativePath(audioRoot, path);
                    throw new InvalidOperationException(
                        $"Expected audio-only Vorbis Ogg: {relative} "
                        + $"(streams: {string.Join(", ", codecs)}).");
                }
            }
        }

        private static List<string> ReadBosCodecs(string path)
        {
            List<string> codecs = new List<string>();
            using (FileStream input = File.OpenRead(path))
            {
                byte[] header = new byte[27];
                while (input.Position < input.Length)
                {
                    ReadExactly(input, header, 0, header.Length);
                    if (header[0] != (byte)'O'
                        || header[1] != (byte)'g'
                        || header[2] != (byte)'g'
                        || header[3] != (byte)'S')
                    {
                        throw new InvalidOperationException($"Invalid Ogg page in {path}.");
                    }

                    int segmentCount = header[26];
                    byte[] segments = new byte[segmentCount];
                    ReadExactly(input, segments, 0, segments.Length);

                    int bodyLength = 0;
                    foreach (byte segmentLength in segments)
                        bodyLength += segmentLength;

                    byte[] body = new byte[bodyLength];
                    ReadExactly(input, body, 0, body.Length);

                    const byte BeginningOfStream = 0x02;
                    if ((header[5] & BeginningOfStream) != 0)
                        codecs.Add(IdentifyCodec(body));
                }
            }

            return codecs;
        }

        private static string IdentifyCodec(byte[] packet)
        {
            if (packet.Length >= 7
                && packet[0] == 0x01
                && Encoding.ASCII.GetString(packet, 1, 6) == "vorbis")
                return "vorbis";

            if (packet.Length >= 7
                && packet[0] == 0x80
                && Encoding.ASCII.GetString(packet, 1, 6) == "theora")
                return "theora";

            if (packet.Length >= 8
                && Encoding.ASCII.GetString(packet, 0, 8) == "OpusHead")
                return "opus";

            return "unknown";
        }

        private static void ReadExactly(Stream input, byte[] buffer, int offset, int count)
        {
            while (count > 0)
            {
                int read = input.Read(buffer, offset, count);
                if (read == 0)
                    throw new EndOfStreamException("Unexpected end of Ogg stream.");
                offset += read;
                count -= read;
            }
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(
                    current.FullName,
                    "src",
                    "Y4NGZAtmosphere",
                    "CompanyAudioManager.cs")))
                    return current.FullName;
                current = current.Parent;
            }

            throw new InvalidOperationException("Could not locate the repository root.");
        }

        private static void AssertContains(string value, string expected)
        {
            if (value.IndexOf(expected, StringComparison.Ordinal) < 0)
                throw new InvalidOperationException($"Expected contract text is missing: {expected}");
        }

        private static void AssertNotContains(string value, string forbidden)
        {
            if (value.IndexOf(forbidden, StringComparison.OrdinalIgnoreCase) >= 0)
                throw new InvalidOperationException($"Retired night-music surface returned: {forbidden}");
        }
    }
}
