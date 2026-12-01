using System;
using System.Collections.Generic;
using System.Reflection;
using DunGen;
using Y4NGZCore;
using Y4NGZCore.Diagnostics;
using Y4NGZCore.Interop;

namespace Y4NGZCompany.Facility.Interior.Placement
{
    public readonly struct InteriorPlacementReviewHint
    {
        public readonly bool HasAnyReview;
        public readonly bool ImportantRoom;
        public readonly bool MainframeCandidate;
        public readonly bool CompanyStashCandidate;
        public readonly float ObjectiveScore;
        public readonly float CameraScoreBonus;
        public readonly int PositiveCount;
        public readonly int HardRejectCount;
        public readonly int SkyboxRejectCount;
        public readonly int FurnitureRejectCount;
        public readonly int MainframeRejectCount;
        public readonly int CompanyStashRejectCount;

        internal InteriorPlacementReviewHint(
            bool hasAnyReview,
            bool importantRoom,
            bool mainframeCandidate,
            bool companyStashCandidate,
            float objectiveScore,
            float cameraScoreBonus,
            int positiveCount,
            int hardRejectCount,
            int skyboxRejectCount,
            int furnitureRejectCount,
            int mainframeRejectCount,
            int companyStashRejectCount)
        {
            HasAnyReview = hasAnyReview;
            ImportantRoom = importantRoom;
            MainframeCandidate = mainframeCandidate;
            CompanyStashCandidate = companyStashCandidate;
            ObjectiveScore = objectiveScore;
            CameraScoreBonus = cameraScoreBonus;
            PositiveCount = positiveCount;
            HardRejectCount = hardRejectCount;
            SkyboxRejectCount = skyboxRejectCount;
            FurnitureRejectCount = furnitureRejectCount;
            MainframeRejectCount = mainframeRejectCount;
            CompanyStashRejectCount = companyStashRejectCount;
        }
    }

    internal static class InteriorPlacementReviewHints
    {
        private const string ApiTypeName = "Y4NGZCompany.Facility.Cameras.CctvPlacementReviewApi";
        private const string LethalCctvGuid = "com.y4ngz.company.lethalcctv";
        private static bool _lookupAttempted;
        private static MethodInfo _tryGetMethod;
        private static FieldInfo _hasAnyReviewField;
        private static FieldInfo _importantRoomField;
        private static FieldInfo _mainframeCandidateField;
        private static FieldInfo _companyStashCandidateField;
        private static FieldInfo _objectiveScoreField;
        private static FieldInfo _cameraScoreBonusField;
        private static FieldInfo _positiveCountField;
        private static FieldInfo _hardRejectCountField;
        private static FieldInfo _skyboxRejectCountField;
        private static FieldInfo _furnitureRejectCountField;
        private static FieldInfo _mainframeRejectCountField;
        private static FieldInfo _companyStashRejectCountField;

        internal static bool TryGet(Tile tile, out InteriorPlacementReviewHint hint)
        {
            hint = default;
            if (tile == null) return false;

            try
            {
                if (!EnsureResolved()) return false;

                object[] args = { tile, null };
                object result = _tryGetMethod.Invoke(null, args);
                if (!(bool)result || args[1] == null) return false;

                object sourceHint = args[1];
                hint = new InteriorPlacementReviewHint(
                    GetBool(_hasAnyReviewField, sourceHint),
                    GetBool(_importantRoomField, sourceHint),
                    GetBool(_mainframeCandidateField, sourceHint),
                    GetBool(_companyStashCandidateField, sourceHint),
                    GetFloat(_objectiveScoreField, sourceHint),
                    GetFloat(_cameraScoreBonusField, sourceHint),
                    GetInt(_positiveCountField, sourceHint),
                    GetInt(_hardRejectCountField, sourceHint),
                    GetInt(_skyboxRejectCountField, sourceHint),
                    GetInt(_furnitureRejectCountField, sourceHint),
                    GetInt(_mainframeRejectCountField, sourceHint),
                    GetInt(_companyStashRejectCountField, sourceHint));
                return hint.HasAnyReview;
            }
            catch (Exception ex)
            {
                CallThrew(ex.InnerException ?? ex);
                hint = default;
                return false;
            }
        }

        private static bool EnsureResolved()
        {
            if (_lookupAttempted) return _tryGetMethod != null;
            _lookupAttempted = true;

            // Probe order: LethalCCTV, then every loaded assembly.
            Type apiType = Type.GetType($"{ApiTypeName}, LethalCCTV", throwOnError: false)
                ?? FindLoadedApiType();
            if (apiType == null) return Unresolved(ApiTypeName);

            MethodInfo method = apiType.GetMethod(
                "TryGetTilePlacementHint",
                BindingFlags.Public | BindingFlags.Static);
            if (method == null) return Unresolved("CctvPlacementReviewApi.TryGetTilePlacementHint");

            ParameterInfo[] parameters = method.GetParameters();
            Type hintType = method.ReturnType == typeof(bool) && parameters.Length == 2
                && parameters[0].ParameterType == typeof(object) && parameters[1].IsOut
                ? parameters[1].ParameterType.GetElementType()
                : null;
            if (hintType == null) return Unresolved("bool CctvPlacementReviewApi.TryGetTilePlacementHint(object, out hint)");

            var missing = new List<string>();
            _hasAnyReviewField = Field(hintType, "HasAnyReview", typeof(bool), missing);
            _importantRoomField = Field(hintType, "ImportantRoom", typeof(bool), missing);
            _mainframeCandidateField = Field(hintType, "MainframeCandidate", typeof(bool), missing);
            _companyStashCandidateField = Field(hintType, "CompanyStashCandidate", typeof(bool), missing);
            _objectiveScoreField = Field(hintType, "ObjectiveScore", typeof(float), missing);
            _cameraScoreBonusField = Field(hintType, "CameraScoreBonus", typeof(float), missing);
            _positiveCountField = Field(hintType, "PositiveCount", typeof(int), missing);
            _hardRejectCountField = Field(hintType, "HardRejectCount", typeof(int), missing);
            _skyboxRejectCountField = Field(hintType, "SkyboxRejectCount", typeof(int), missing);
            _furnitureRejectCountField = Field(hintType, "FurnitureRejectCount", typeof(int), missing);
            _mainframeRejectCountField = Field(hintType, "MainframeRejectCount", typeof(int), missing);
            _companyStashRejectCountField = Field(hintType, "CompanyStashRejectCount", typeof(int), missing);
            if (missing.Count != 0) return Unresolved(string.Join(", ", missing));

            _tryGetMethod = method;
            return true;
        }

        private static FieldInfo Field(Type hintType, string name, Type fieldType, List<string> missing)
        {
            FieldInfo field = hintType.GetField(name, BindingFlags.Public | BindingFlags.Instance);
            if (field != null && field.FieldType == fieldType) return field;

            missing.Add($"{hintType.Name}.{name} ({fieldType.Name})");
            return null;
        }

        // The lookup runs once per session, so a miss stays for the session.
        private static bool Unresolved(string member)
        {
            ShapeChanged(member, "interior placement goes without the CCTV camera review for the session");
            return false;
        }

        // One Warning per session while LethalCCTV is loaded; nothing when it is absent.
        private static void ShapeChanged(string member, string effect)
        {
            PluginPresence.WarnShapeChanged(
                CoreDiagnostics.Log,
                "Y4NGZ.InteriorPlacement",
                nameof(InteriorPlacementReviewHints),
                LethalCctvGuid,
                member,
                effect,
                CorePlugin.PluginName,
                CorePlugin.PluginVersion);
        }

        // One Warning and one Debug detail per session. Its own gate key, not the shape-changed one:
        // a shape miss never reaches the call, and a throw is a different fault with different advice.
        // Unlike ShapeChanged it also speaks when LethalCCTV is not a loaded plugin, because a
        // folded-in provider can throw without it.
        private static void CallThrew(Exception cause)
        {
            if (!LogGate.Once("Y4NGZ.InteriorPlacement.reviewApiThrew", LogScope.Session)) return;

            string what = _tryGetMethod != null
                ? "CctvPlacementReviewApi.TryGetTilePlacementHint"
                : "the CctvPlacementReviewApi lookup";
            string cctv = PluginPresence.TryGetVersion(LethalCctvGuid, out string name, out Version version)
                ? $"{name} {version}"
                : "LethalCCTV";

            CoreDiagnostics.Log.LogWarning(
                $"[Y4NGZ.InteriorPlacement] {nameof(InteriorPlacementReviewHints)}: {what} threw {cause.GetType().Name} "
                + $"({cctv}, {CorePlugin.PluginName} {CorePlugin.PluginVersion}); "
                + "interior placement goes without the CCTV camera review where it fails; the full exception is at Debug level.");
            CoreDiagnostics.Log.LogDebug(
                $"[Y4NGZ.InteriorPlacement] {nameof(InteriorPlacementReviewHints)}: {what} threw: {cause}");
        }

        private static Type FindLoadedApiType()
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(ApiTypeName, throwOnError: false);
                if (type != null) return type;
            }
            return null;
        }

        // EnsureResolved accepts only fields of these types, so the unboxing casts cannot fail.
        private static bool GetBool(FieldInfo field, object source) => (bool)field.GetValue(source);

        private static float GetFloat(FieldInfo field, object source) => (float)field.GetValue(source);

        private static int GetInt(FieldInfo field, object source) => (int)field.GetValue(source);
    }
}
