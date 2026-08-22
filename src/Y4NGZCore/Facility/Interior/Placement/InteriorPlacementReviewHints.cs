using System;
using System.Reflection;
using DunGen;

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
        // Legacy standalone LethalCCTV.dll keeps the pre-#150 type name forever.
        private const string LegacyApiTypeName = "LethalCCTV.Cameras.CctvPlacementReviewApi";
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
                if (!(result is bool ok) || !ok || args[1] == null) return false;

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
            catch
            {
                hint = default;
                return false;
            }
        }

        private static bool EnsureResolved()
        {
            if (_lookupAttempted) return _tryGetMethod != null;
            _lookupAttempted = true;

            // Probe order: the #393 home first, then the folded-in Y4NGZCompany build, then
            // the pre-#150 standalone plugin, then a scan for anything else that provides it.
            Type apiType = Type.GetType($"{ApiTypeName}, LethalCCTV", throwOnError: false)
                ?? Type.GetType($"{ApiTypeName}, Y4NGZCompany", throwOnError: false)
                ?? Type.GetType($"{LegacyApiTypeName}, LethalCCTV", throwOnError: false)
                ?? FindLoadedApiType();
            if (apiType == null) return false;

            MethodInfo method = apiType.GetMethod(
                "TryGetTilePlacementHint",
                BindingFlags.Public | BindingFlags.Static);
            if (method == null) return false;

            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length != 2 || parameters[0].ParameterType != typeof(object) || !parameters[1].IsOut)
                return false;

            Type hintType = parameters[1].ParameterType.GetElementType();
            if (hintType == null) return false;

            _hasAnyReviewField = hintType.GetField("HasAnyReview", BindingFlags.Public | BindingFlags.Instance);
            _importantRoomField = hintType.GetField("ImportantRoom", BindingFlags.Public | BindingFlags.Instance);
            _mainframeCandidateField = hintType.GetField("MainframeCandidate", BindingFlags.Public | BindingFlags.Instance);
            _companyStashCandidateField = hintType.GetField("CompanyStashCandidate", BindingFlags.Public | BindingFlags.Instance);
            _objectiveScoreField = hintType.GetField("ObjectiveScore", BindingFlags.Public | BindingFlags.Instance);
            _cameraScoreBonusField = hintType.GetField("CameraScoreBonus", BindingFlags.Public | BindingFlags.Instance);
            _positiveCountField = hintType.GetField("PositiveCount", BindingFlags.Public | BindingFlags.Instance);
            _hardRejectCountField = hintType.GetField("HardRejectCount", BindingFlags.Public | BindingFlags.Instance);
            _skyboxRejectCountField = hintType.GetField("SkyboxRejectCount", BindingFlags.Public | BindingFlags.Instance);
            _furnitureRejectCountField = hintType.GetField("FurnitureRejectCount", BindingFlags.Public | BindingFlags.Instance);
            _mainframeRejectCountField = hintType.GetField("MainframeRejectCount", BindingFlags.Public | BindingFlags.Instance);
            _companyStashRejectCountField = hintType.GetField("CompanyStashRejectCount", BindingFlags.Public | BindingFlags.Instance);

            if (_hasAnyReviewField == null ||
                _importantRoomField == null ||
                _mainframeCandidateField == null ||
                _companyStashCandidateField == null ||
                _objectiveScoreField == null ||
                _cameraScoreBonusField == null ||
                _positiveCountField == null ||
                _hardRejectCountField == null ||
                _skyboxRejectCountField == null ||
                _furnitureRejectCountField == null ||
                _mainframeRejectCountField == null ||
                _companyStashRejectCountField == null)
            {
                return false;
            }

            _tryGetMethod = method;
            return true;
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

        private static bool GetBool(FieldInfo field, object source)
        {
            object value = field.GetValue(source);
            return value is bool typed && typed;
        }

        private static float GetFloat(FieldInfo field, object source)
        {
            object value = field.GetValue(source);
            return value is float typed ? typed : 0f;
        }

        private static int GetInt(FieldInfo field, object source)
        {
            object value = field.GetValue(source);
            return value is int typed ? typed : 0;
        }
    }
}
